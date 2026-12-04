using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Testcontainers.PostgreSql;
using TuCuota.Api.Contracts;
using TuCuota.Api.Hosting;

namespace TuCuota.IntegrationTests;

/// <summary>
/// R6.8 — Entorno de prueba publicado: migración con conexión administrativa, aplicación con rol restringido (RLS efectivo), claves de
/// Data Protection persistentes, encabezados del proxy y SPA servida por la API. Nunca Producción (DEC-170).
/// </summary>
public sealed class TestEnvironmentHostingTests : IAsyncLifetime
{
    private const string AdminEmail = "superadmin@example.test";
    private const string AdminPassword = "Integration-only-Password-42!";
    private const string AppPassword = "integration-only-app-role-1";
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18.7-alpine")
        .WithDatabase("tucuota_testing").WithUsername("postgres").WithPassword("integration-admin-only").Build();
    private readonly string _webRoot = Directory.CreateTempSubdirectory("tucuota-web-").FullName;

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync();
        await File.WriteAllTextAsync(Path.Combine(_webRoot, "index.html"), "<!doctype html><title>TuCuota</title><div id=\"root\"></div>");
        Directory.CreateDirectory(Path.Combine(_webRoot, "assets"));
        await File.WriteAllTextAsync(Path.Combine(_webRoot, "assets", "app.js"), "console.log('tucuota');");
    }

    public async ValueTask DisposeAsync()
    {
        await _postgres.DisposeAsync();
        Directory.Delete(_webRoot, recursive: true);
    }

    [Fact]
    [Trait("DEC", "DEC-170")]
    [Trait("SPEC", "SPEC-010")]
    public async Task MigrateCommandLeavesARestrictedRoleWithPrivilegesOnEveryTable()
    {
        var ct = TestContext.Current.CancellationToken;
        // Producción no está habilitada y los secretos cortos se rechazan antes de tocar la base.
        await Assert.ThrowsAsync<InvalidOperationException>(() => DatabaseMigrator.RunCommandAsync(Config(AppPassword), Env(Environments.Production), ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() => DatabaseMigrator.RunCommandAsync(Config("short"), Env("Testing"), ct));

        await DatabaseMigrator.RunCommandAsync(Config(AppPassword), Env("Testing"), ct);
        // Idempotente: una segunda ejecución rota la contraseña del rol sin duplicar el superadministrador.
        await DatabaseMigrator.RunCommandAsync(Config(AppPassword + "-rotated"), Env("Testing"), ct);

        await using var admin = new NpgsqlConnection(_postgres.GetConnectionString());
        await admin.OpenAsync(ct);
        Assert.False(await ScalarAsync<bool>(admin, "SELECT rolsuper OR rolbypassrls OR rolcreaterole OR rolcreatedb FROM pg_roles WHERE rolname = 'tucuota_app'", ct));
        Assert.Equal(1L, await ScalarAsync<long>(admin, "SELECT count(*) FROM access.platform_administrators", ct));
        var missing = await ScalarAsync<string?>(admin, """
            SELECT string_agg(n.nspname || '.' || c.relname, ', ' ORDER BY 1)
            FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE c.relkind IN ('r', 'p') AND c.relname <> '__ef_migrations_history'
              AND n.nspname IN ('access', 'sports', 'billing', 'commercial', 'payments', 'notifications', 'reconciliation', 'scheduler')
              AND NOT has_table_privilege('tucuota_app', c.oid, 'SELECT, INSERT')
            """, ct);
        Assert.Null(missing);
        // El rol nunca es dueño: no puede quitar el RLS forzado.
        await using var app = new NpgsqlConnection(AppConnectionString(AppPassword + "-rotated"));
        await app.OpenAsync(ct);
        await Assert.ThrowsAsync<PostgresException>(() => new NpgsqlCommand("ALTER TABLE access.disciplines NO FORCE ROW LEVEL SECURITY", app).ExecuteNonQueryAsync(ct));
        await Assert.ThrowsAsync<PostgresException>(() => new NpgsqlCommand("DELETE FROM access.functional_audit_events", app).ExecuteNonQueryAsync(ct));
    }

    [Fact]
    [Trait("DEC", "DEC-170")]
    [Trait("ADR", "ADR-0009")]
    public async Task TestingHostServesTheSpaBehindTheProxyAndKeepsSessionsAcrossRestarts()
    {
        var ct = TestContext.Current.CancellationToken;
        await DatabaseMigrator.RunCommandAsync(Config(AppPassword), Env("Testing"), ct);

        // Con el usuario administrador (salta RLS) el entorno de prueba no arranca.
        await using (var unsafeFactory = CreateFactory(_postgres.GetConnectionString()))
            Assert.Throws<InvalidOperationException>(() => unsafeFactory.CreateClient());

        string cookie;
        await using (var first = CreateFactory(AppConnectionString(AppPassword)))
        {
            using var client = first.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("http://localhost"), HandleCookies = false });
            // SPA: rutas del cliente devuelven el index; las de API nunca.
            foreach (var path in new[] { "/", "/portal/club-x", "/simulador-pago/sim-1" })
            {
                using var page = await client.GetAsync(path, ct);
                Assert.Equal(HttpStatusCode.OK, page.StatusCode);
                Assert.Contains("<div id=\"root\">", await page.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
            }
            using (var asset = await client.GetAsync("/assets/app.js", ct)) Assert.Equal("text/javascript", asset.Content.Headers.ContentType?.MediaType);
            using (var unknown = await client.GetAsync("/api/no-existe", ct)) Assert.NotEqual("text/html", unknown.Content.Headers.ContentType?.MediaType);
            using (var missing = await client.GetAsync("/assets/no-existe.js", ct)) Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
            using (var ready = await client.GetAsync("/health/ready", ct)) Assert.Equal(HttpStatusCode.OK, ready.StatusCode);

            // Detrás del proxy cada cliente conserva su IP (último salto de X-Forwarded-For): el límite de intentos de login no es global.
            for (var i = 0; i < 10; i++)
                Assert.Equal(HttpStatusCode.BadRequest, (await PostLoginWithoutTokenAsync(client, "203.0.113.10", ct)).StatusCode);
            Assert.Equal(HttpStatusCode.TooManyRequests, (await PostLoginWithoutTokenAsync(client, "203.0.113.10", ct)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await PostLoginWithoutTokenAsync(client, "198.51.100.7, 203.0.113.11", ct)).StatusCode);

            using var tokenResponse = await client.GetAsync("/api/auth/antiforgery", ct);
            var antiforgeryCookie = Assert.Single(tokenResponse.Headers.GetValues("Set-Cookie"));
            var token = (await tokenResponse.Content.ReadFromJsonAsync<AntiforgeryTokenResponse>(ct))!;
            using var login = new HttpRequestMessage(HttpMethod.Post, "/api/auth/session") { Content = JsonContent.Create(new LoginRequest(AdminEmail, AdminPassword)) };
            login.Headers.Add("X-Forwarded-Proto", "https");
            login.Headers.Add("X-Forwarded-For", "203.0.113.20");
            login.Headers.Add(token.HeaderName, token.Token);
            login.Headers.Add("Cookie", antiforgeryCookie.Split(';')[0]);
            using var session = await client.SendAsync(login, ct);
            Assert.Equal(HttpStatusCode.OK, session.StatusCode);
            var adminCookie = session.Headers.GetValues("Set-Cookie").Single(x => x.StartsWith("__Host-TuCuota.Admin=", StringComparison.Ordinal));
            Assert.Contains("secure", adminCookie, StringComparison.OrdinalIgnoreCase);
            cookie = adminCookie.Split(';')[0];
        }

        await using var admin = new NpgsqlConnection(_postgres.GetConnectionString());
        await admin.OpenAsync(ct);
        Assert.True(await ScalarAsync<long>(admin, "SELECT count(*) FROM access.data_protection_keys", ct) >= 1);

        // Un proceso nuevo (reinicio o nueva versión) lee el mismo anillo de claves: la sesión sigue siendo válida.
        await using var second = CreateFactory(AppConnectionString(AppPassword));
        using var restarted = second.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        using var me = new HttpRequestMessage(HttpMethod.Get, "/api/auth/session");
        me.Headers.Add("Cookie", cookie);
        Assert.Equal(HttpStatusCode.OK, (await restarted.SendAsync(me, ct)).StatusCode);

        // Con RLS efectivo el alta de club audita dentro del ámbito del club nuevo (antes sólo funcionaba como dueño de las tablas).
        using var antiforgery = new HttpRequestMessage(HttpMethod.Get, "/api/auth/antiforgery");
        antiforgery.Headers.Add("Cookie", cookie);
        using var antiforgeryResponse = await restarted.SendAsync(antiforgery, ct);
        var formToken = (await antiforgeryResponse.Content.ReadFromJsonAsync<AntiforgeryTokenResponse>(ct))!;
        var formCookie = antiforgeryResponse.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        using var createClub = new HttpRequestMessage(HttpMethod.Post, "/api/clubs") { Content = JsonContent.Create(new CreateClubRequest("Club de prueba", "club-prueba")) };
        createClub.Headers.Add("Cookie", $"{cookie}; {formCookie}");
        createClub.Headers.Add(formToken.HeaderName, formToken.Token);
        Assert.Equal(HttpStatusCode.Created, (await restarted.SendAsync(createClub, ct)).StatusCode);
        Assert.Equal(1L, await ScalarAsync<long>(admin, "SELECT count(*) FROM access.functional_audit_events WHERE \"Action\" = 'club.created'", ct));
    }

    private static Task<HttpResponseMessage> PostLoginWithoutTokenAsync(HttpClient client, string forwardedFor, CancellationToken ct)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/session") { Content = JsonContent.Create(new LoginRequest(AdminEmail, "x")) };
        request.Headers.Add("X-Forwarded-For", forwardedFor);
        request.Headers.Add("X-Forwarded-Proto", "https");
        return client.SendAsync(request, ct);
    }

    private WebApplicationFactory<Program> CreateFactory(string connectionString) => new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:PostgreSql", connectionString);
        builder.UseSetting("TuCuota:DataProtection:PersistToDatabase", "true");
        builder.UseSetting("TuCuota:Proxy:TrustForwardedHeaders", "true");
        builder.UseSetting("TuCuota:Web:Root", _webRoot);
        builder.UseSetting("TuCuota:Portal:UseTestMailbox", "true");
        builder.UseSetting("TuCuota:Payments:Gateway", "Simulator");
    });

    private IConfiguration Config(string appPassword) => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["ConnectionStrings:PostgreSqlAdmin"] = _postgres.GetConnectionString(),
        ["TuCuota:Database:AppRolePassword"] = appPassword,
        ["TuCuota:BootstrapAdministrator:Email"] = AdminEmail,
        ["TuCuota:BootstrapAdministrator:Password"] = AdminPassword,
    }).Build();

    private string AppConnectionString(string password) =>
        new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString()) { Username = DatabaseMigrator.AppRole, Password = password }.ToString();

    private static TestHostEnvironment Env(string name) => new() { EnvironmentName = name };

    private static async Task<T> ScalarAsync<T>(NpgsqlConnection connection, string sql, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        var value = await command.ExecuteScalarAsync(ct);
        return value is DBNull ? default! : (T)value!;
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "TuCuota.Api";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
