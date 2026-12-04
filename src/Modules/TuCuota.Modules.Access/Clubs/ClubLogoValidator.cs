using System.Text;
using System.Text.RegularExpressions;

namespace TuCuota.Modules.Access.Clubs;

/// <summary>
/// CON-029 — Valida el escudo por su contenido (no por el nombre del archivo): PNG, JPEG o SVG de hasta 512 KB.
/// Un SVG con scripts, eventos, <c>javascript:</c>, entidades, referencias externas u objetos embebidos se rechaza.
/// </summary>
public static partial class ClubLogoValidator
{
    public const int MaximumBytes = 512 * 1024;

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Devuelve el tipo MIME si el contenido es un escudo admitido; <c>null</c> si no.</summary>
    public static string? Detect(byte[] content)
    {
        if (content.Length is 0 or > MaximumBytes) return null;
        if (content.AsSpan().StartsWith(PngSignature)) return "image/png";
        if (content.Length > 3 && content[0] == 0xFF && content[1] == 0xD8 && content[2] == 0xFF) return "image/jpeg";
        return IsSafeSvg(content) ? "image/svg+xml" : null;
    }

    private static bool IsSafeSvg(byte[] content)
    {
        string text;
        try { text = new UTF8Encoding(false, true).GetString(content); }
        catch (DecoderFallbackException) { return false; }
        if (!SvgRoot().IsMatch(text)) return false;
        return !UnsafeSvg().IsMatch(text);
    }

    // La raíz debe ser <svg>, opcionalmente precedida por BOM, declaración XML y comentarios.
    [GeneratedRegex(@"^﻿?\s*(<\?xml[^>]*\?>\s*)?(<!--.*?-->\s*)*<svg[\s>]", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex SvgRoot();

    // <style>, <use> e <image> internos se admiten; lo que ejecuta código o trae recursos externos, no.
    [GeneratedRegex(@"<\s*(script|foreignObject|iframe|embed|object|animate|set|handler|listener)\b|<!(DOCTYPE|ENTITY)|\bon[a-z]+\s*=|javascript:|(xlink:)?href\s*=\s*[""']?\s*(https?:|//|data:(?!image/(png|jpeg|gif|webp);))|url\s*\(\s*[""']?\s*(https?:|//|data:(?!image/(png|jpeg|gif|webp);))|@import",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UnsafeSvg();
}
