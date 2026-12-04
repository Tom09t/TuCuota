using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.FileProviders;
using Npgsql;

namespace TuCuota.Api.Hosting;

/// <summary>
/// R6.8 — Anillo de claves de Data Protection en PostgreSQL (<c>access.data_protection_keys</c>). Sin esto, cada reinicio del contenedor
/// genera claves nuevas: se pierden las sesiones y los tokens de pasarela cifrados (R6.3) quedan ilegibles.
/// Las claves se guardan sin cifrado adicional: suficiente para el entorno de prueba; Producción exige protegerlas con KMS o certificado.
/// </summary>
public sealed class PostgreSqlXmlRepository(string connectionString) : IXmlRepository
{
    public IReadOnlyCollection<XElement> GetAllElements()
    {
        using var connection = new NpgsqlConnection(connectionString);
        connection.Open();
        using var command = new NpgsqlCommand("SELECT \"Xml\" FROM access.data_protection_keys ORDER BY \"Id\"", connection);
        using var reader = command.ExecuteReader();
        var elements = new List<XElement>();
        while (reader.Read()) elements.Add(XElement.Parse(reader.GetString(0)));
        return elements;
    }

    public void StoreElement(XElement element, string friendlyName)
    {
        using var connection = new NpgsqlConnection(connectionString);
        connection.Open();
        using var command = new NpgsqlCommand(
            "INSERT INTO access.data_protection_keys (\"FriendlyName\", \"Xml\", \"CreatedAt\") VALUES (@name, @xml, now())", connection);
        command.Parameters.AddWithValue("name", friendlyName);
        command.Parameters.AddWithValue("xml", element.ToString(SaveOptions.DisableFormatting));
        command.ExecuteNonQuery();
    }
}

public static class HostingExtensions
{
    public const string ApplicationName = "TuCuota";

    /// <summary>Claves compartidas entre reinicios y réplicas cuando <c>TuCuota:DataProtection:PersistToDatabase</c> está activo.</summary>
    public static void AddTuCuotaDataProtection(this WebApplicationBuilder builder, string? connectionString)
    {
        var dataProtection = builder.Services.AddDataProtection().SetApplicationName(ApplicationName);
        if (!builder.Configuration.GetValue<bool>("TuCuota:DataProtection:PersistToDatabase")) return;
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("TuCuota:DataProtection:PersistToDatabase requires ConnectionStrings:PostgreSql.");
        builder.Services.Configure<Microsoft.AspNetCore.DataProtection.KeyManagement.KeyManagementOptions>(options =>
            options.XmlRepository = new PostgreSqlXmlRepository(connectionString));
    }

    /// <summary>
    /// Detrás del proxy de la plataforma (Railway) el esquema real llega en X-Forwarded-Proto. Se toma sólo el último salto, que agrega el
    /// proxy, para que las cookies <c>Secure</c> y las URL públicas funcionen sin confiar en encabezados que mande el cliente.
    /// </summary>
    public static void UseTuCuotaForwardedHeaders(this WebApplication app)
    {
        if (!app.Configuration.GetValue<bool>("TuCuota:Proxy:TrustForwardedHeaders")) return;
        var options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
            ForwardLimit = 1,
        };
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
        app.UseForwardedHeaders(options);
    }

    /// <summary>
    /// Entorno de prueba en un solo servicio: la API sirve la SPA compilada desde <c>TuCuota:Web:Root</c>. Las rutas de API, salud y OpenAPI
    /// nunca caen en el index.html.
    /// </summary>
    public static void UseTuCuotaFrontend(this WebApplication app)
    {
        var root = app.Configuration["TuCuota:Web:Root"];
        if (string.IsNullOrWhiteSpace(root)) return;
        var path = Path.GetFullPath(root, app.Environment.ContentRootPath);
        if (!File.Exists(Path.Combine(path, "index.html")))
            throw new InvalidOperationException($"TuCuota:Web:Root ({path}) does not contain index.html.");
        var files = new PhysicalFileProvider(path);
        app.UseStaticFiles(new StaticFileOptions { FileProvider = files });
        // Los archivos se sirven antes de elegir endpoint: si no, el fallback de la SPA los taparía.
        app.UseRouting();
        app.MapFallback("{*path}", async context =>
        {
            var path = context.Request.Path;
            if (path.StartsWithSegments("/api") || path.StartsWithSegments("/health") || path.StartsWithSegments("/openapi")
                || Path.HasExtension(path.Value))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }
            context.Response.ContentType = "text/html; charset=utf-8";
            context.Response.Headers.CacheControl = "no-cache";
            await context.Response.SendFileAsync(files.GetFileInfo("index.html"), context.RequestAborted);
        }).AllowAnonymous();
    }
}
