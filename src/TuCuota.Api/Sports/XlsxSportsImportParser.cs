using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace TuCuota.Api.Sports;

internal static class XlsxSportsImportParser
{
    internal sealed record ParsedRow(int RowNumber, IReadOnlyDictionary<string, string> Values);
    internal sealed record ParseResult(IReadOnlyList<ParsedRow> Rows, string? ErrorCode);
    private static readonly string[] RequiredHeaders = ["DNI", "NOMBRE", "APELLIDO", "CATEGORIA"];

    internal static ParseResult Parse(byte[] content)
    {
        try
        {
            using var stream = new MemoryStream(content, false); using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            if (archive.Entries.Count > 200 || archive.Entries.Sum(entry => entry.Length) > 20 * 1024 * 1024) return new([], "xlsx_expansion_limit");
            var workbook = Load(archive, "xl/workbook.xml"); var relationships = Load(archive, "xl/_rels/workbook.xml.rels");
            XNamespace main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            XNamespace rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
            XNamespace packageRel = "http://schemas.openxmlformats.org/package/2006/relationships";
            var firstSheet = workbook.Descendants(main + "sheet").FirstOrDefault(); if (firstSheet is null) return new([], "xlsx_without_sheet");
            var relationshipId = (string?)firstSheet.Attribute(rel + "id");
            var target = relationships.Descendants(packageRel + "Relationship").FirstOrDefault(item => (string?)item.Attribute("Id") == relationshipId)?.Attribute("Target")?.Value;
            if (string.IsNullOrWhiteSpace(target)) return new([], "xlsx_invalid_relationships");
            var worksheetPath = "xl/" + target.Replace("\\", "/").TrimStart('/'); var worksheet = Load(archive, worksheetPath);
            if (worksheet.Descendants(main + "f").Any()) return new([], "xlsx_formulas_not_allowed");
            var shared = ReadSharedStrings(archive, main); var rows = worksheet.Descendants(main + "row").ToList();
            if (rows.Count == 0) return new([], "xlsx_without_rows");
            var headerCells = ReadCells(rows[0], main, shared); var headers = headerCells.ToDictionary(item => item.Key, item => NormalizeHeader(item.Value));
            if (RequiredHeaders.Any(required => !headers.Values.Contains(required, StringComparer.Ordinal))) return new([], "xlsx_missing_required_columns");
            var parsed = new List<ParsedRow>();
            foreach (var row in rows.Skip(1))
            {
                var rowNumber = (int?)row.Attribute("r") ?? parsed.Count + 2; var cells = ReadCells(row, main, shared);
                var values = headers.Where(item => item.Value.Length > 0).ToDictionary(item => item.Value,
                    item => cells.TryGetValue(item.Key, out var value) ? value.Trim() : string.Empty, StringComparer.Ordinal);
                if (values.Values.All(string.IsNullOrWhiteSpace)) continue;
                parsed.Add(new ParsedRow(rowNumber, values)); if (parsed.Count > 5000) return new([], "xlsx_row_limit");
            }
            return parsed.Count == 0 ? new([], "xlsx_without_data") : new(parsed, null);
        }
        catch (InvalidDataException) { return new([], "xlsx_invalid_archive"); }
        catch (System.Xml.XmlException) { return new([], "xlsx_invalid_xml"); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or FormatException or OverflowException)
        { return new([], "xlsx_invalid_structure"); }
    }

    internal static DateOnly? ParseDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (DateOnly.TryParseExact(value.Trim(), ["yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) return date;
        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var serial) && serial is > 0 and < 2958466
            ? DateOnly.FromDateTime(DateTime.FromOADate(serial)) : null;
    }

    private static XDocument Load(ZipArchive archive, string path)
    {
        var entry = archive.GetEntry(path) ?? throw new InvalidDataException(); using var stream = entry.Open();
        return XDocument.Load(stream, LoadOptions.None);
    }
    private static List<string> ReadSharedStrings(ZipArchive archive, XNamespace main)
    {
        var entry = archive.GetEntry("xl/sharedStrings.xml"); if (entry is null) return [];
        using var stream = entry.Open(); var document = XDocument.Load(stream);
        return document.Descendants(main + "si").Select(item => string.Concat(item.Descendants(main + "t").Select(text => text.Value))).ToList();
    }
    private static Dictionary<int, string> ReadCells(XElement row, XNamespace main, List<string> shared)
    {
        var result = new Dictionary<int, string>();
        foreach (var cell in row.Elements(main + "c"))
        {
            var reference = (string?)cell.Attribute("r") ?? string.Empty; var column = ColumnIndex(reference);
            var type = (string?)cell.Attribute("t"); string value;
            if (type == "inlineStr") value = string.Concat(cell.Descendants(main + "t").Select(item => item.Value));
            else { value = cell.Element(main + "v")?.Value ?? string.Empty; if (type == "s" && int.TryParse(value, out var index) && index >= 0 && index < shared.Count) value = shared[index]; }
            result[column] = value;
        }
        return result;
    }
    private static int ColumnIndex(string reference)
    {
        var value = 0; foreach (var character in reference.TakeWhile(char.IsLetter)) value = checked(value * 26 + char.ToUpperInvariant(character) - 'A' + 1);
        return value - 1;
    }
    private static string NormalizeHeader(string value)
    {
        var decomposed = value.Trim().Normalize(NormalizationForm.FormD); var builder = new StringBuilder();
        foreach (var character in decomposed) if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark && !char.IsWhiteSpace(character) && character != '_') builder.Append(char.ToUpperInvariant(character));
        return builder.ToString().Normalize(NormalizationForm.FormC);
    }
}
