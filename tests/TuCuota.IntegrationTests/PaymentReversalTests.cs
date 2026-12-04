using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Testcontainers.PostgreSql;
using TuCuota.Api.Contracts;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Access.Persistence;
using TuCuota.Worker;

namespace TuCuota.IntegrationTests;

/// <summary>R5.6 — Reversión controlada de pagos externos (D4, aprobada 2026-12-03).</summary>
public sealed class PaymentReversalTests : IAsyncLifetime
{
    private const string Password = "Integration-only-Password-42!";
    private static readonly TimeZoneInfo Argentina = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18.7-alpine")
        .WithDatabase("tucuota_reversal").WithUsername("postgres").WithPassword("integration-admin-only").Build();

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync();
        await using var access = new AccessDbContext(new DbContextOptionsBuilder<AccessDbContext>().UseNpgsql(_postgres.GetConnectionString(),
            npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", "access")).Options, TenantContext.Global());
        await access.Database.MigrateAsync();
    }
    public async ValueTask DisposeAsync() => await _postgres.DisposeAsync();

    [Fact]
    [Trait("SPEC", "SPEC-004;SPEC-008")]
    [Trait("AC", "AC-004-10;AC-004-11;AC-008-10")]
    public async Task ReversalReopensFeesKeepsHistoryAndOnlyAuthorizedActorsWithinTheMonth()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreateFactory();
        using var super = Client(factory); await LoginAsync(super, "admin@example.test", null);
        var club = await PostAsync<ClubResponse>(super, "/api/clubs", new CreateClubRequest("Club Reversa", "club-reversa"));
        await SendAsync(super, HttpMethod.Post, $"/api/clubs/{club.Id}/delegates/first", new CreateFirstDelegateRequest("delegate-reversa@example.test", Password), HttpStatusCode.Created);
        using var clubDelegate = Client(factory); await LoginAsync(clubDelegate, "delegate-reversa@example.test", "club-reversa");
        var futsal = await PostAsync<DisciplineResponse>(clubDelegate, "/api/tenant/disciplines", new CreateDisciplineRequest("Futsal", "futsal"));
        var hockey = await PostAsync<DisciplineResponse>(clubDelegate, "/api/tenant/disciplines", new CreateDisciplineRequest("Hockey", "hockey"));
        await SendAsync(super, HttpMethod.Post, $"/api/clubs/{club.Id}/disciplines/{futsal.Id}/administrators/first",
            new CreateFirstDisciplineAdministratorRequest("futsal-reversa@example.test", Password), HttpStatusCode.Created);
        await SendAsync(super, HttpMethod.Post, $"/api/clubs/{club.Id}/disciplines/{hockey.Id}/administrators/first",
            new CreateFirstDisciplineAdministratorRequest("hockey-reversa@example.test", Password), HttpStatusCode.Created);
        using var admin = Client(factory); await LoginAsync(admin, "futsal-reversa@example.test", "club-reversa");
        using var hockeyAdmin = Client(factory); await LoginAsync(hockeyAdmin, "hockey-reversa@example.test", "club-reversa");
        var category = await PostAsync<SportsCategoryResponse>(admin, "/api/sports/categories", new CreateSportsCategoryRequest("Primera"));
        await PostAsync<PlayerEnrollmentResponse>(admin, "/api/sports/enrollments", new CreatePlayerEnrollmentRequest("42111222", "Pago", "Revertido", category.Id, Email: "jugador42111222@example.test"));
        await SendAsync(admin, HttpMethod.Put, "/api/billing/configuration", new UpdateBillingConfigurationRequest(3, 10, 0), HttpStatusCode.OK);
        await SendAsync(admin, HttpMethod.Put, $"/api/billing/categories/{category.Id}/price", new UpdateCategoryPriceRequest(8000m), HttpStatusCode.OK);
        await new BillingGenerationCoordinator(factory.Services.GetRequiredService<IServiceScopeFactory>(),
            new FixedTimeProvider(new DateTimeOffset(2027, 1, 3, 6, 0, 0, TimeSpan.Zero)), NullLogger<BillingGenerationCoordinator>.Instance).ScanAsync(ct);
        var fee = Assert.Single((await admin.GetFromJsonAsync<List<FeeResponse>>("/api/billing/fees", ct))!);
        var paidOn = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Argentina).DateTime);
        var body = new RegisterExternalPaymentRequest([fee.Id], "Cash", null, paidOn, 8000m, null);
        var payment = await PayAsync(admin, "reversal-key-0001", body);

        // Sólo el administrador de la disciplina (o el superadministrador) revierte, con motivo.
        await SendAsync(clubDelegate, HttpMethod.Post, $"/api/payments/{payment.Id}/reverse", new ReversePaymentRequest("delegado"), HttpStatusCode.Forbidden);
        await SendAsync(hockeyAdmin, HttpMethod.Post, $"/api/payments/{payment.Id}/reverse", new ReversePaymentRequest("otra disciplina"), HttpStatusCode.NotFound);
        await SendAsync(admin, HttpMethod.Post, $"/api/payments/{payment.Id}/reverse", new ReversePaymentRequest(" "), HttpStatusCode.BadRequest);

        var reversed = await PostAsync<PaymentResponse>(admin, $"/api/payments/{payment.Id}/reverse", new ReversePaymentRequest("Se cargó al jugador equivocado"), HttpStatusCode.OK);
        Assert.Equal("Reversed", reversed.Status); Assert.Equal("Se cargó al jugador equivocado", reversed.Reversal!.Reason);
        Assert.Equal("Pending", Assert.Single((await admin.GetFromJsonAsync<List<FeeResponse>>("/api/billing/fees", ct))!).Status);
        await SendAsync(admin, HttpMethod.Post, $"/api/payments/{payment.Id}/reverse", new ReversePaymentRequest("de nuevo"), HttpStatusCode.Conflict);

        // El pago y la reversión se conservan; el delegado los ve; la recaudación deja de contarlo.
        var listed = Assert.Single((await clubDelegate.GetFromJsonAsync<List<PaymentResponse>>("/api/payments", ct))!);
        Assert.Equal("Reversed", listed.Status); Assert.NotNull(listed.Reversal); Assert.Single(listed.Allocations);
        var dashboard = (await admin.GetFromJsonAsync<FinancialDashboardResponse>("/api/reporting/dashboard", ct))!;
        Assert.Equal(0m, dashboard.Totals.CollectedExternal); Assert.Equal(0, dashboard.Totals.Payments);

        // La cuota reabierta se puede volver a cobrar; el superadministrador también puede revertir por ruta global.
        var second = await PayAsync(admin, "reversal-key-0002", body);
        Assert.Equal("Paid", Assert.Single((await admin.GetFromJsonAsync<List<FeeResponse>>("/api/billing/fees", ct))!).Status);
        await PostAsync<PaymentResponse>(super, $"/api/clubs/{club.Id}/disciplines/{futsal.Id}/payments/{second.Id}/reverse",
            new ReversePaymentRequest("Corrección del superadministrador"), HttpStatusCode.OK);
        Assert.Equal("Pending", Assert.Single((await admin.GetFromJsonAsync<List<FeeResponse>>("/api/billing/fees", ct))!).Status);

        // Fuera del mes de registro ya no se revierte.
        var third = await PayAsync(admin, "reversal-key-0003", body);
        await using (var fixture = new NpgsqlConnection(_postgres.GetConnectionString()))
        {
            // Fixture: se lleva el registro al mes anterior salteando el trigger append-only (sólo superusuario de pruebas).
            await fixture.OpenAsync(ct);
            await using var backdate = new NpgsqlCommand("""
                SET session_replication_role = replica;
                UPDATE payments.payments SET "RegisteredAt" = "RegisteredAt" - interval '40 days' WHERE "Id" = @id;
                SET session_replication_role = origin;
                """, fixture);
            backdate.Parameters.AddWithValue("id", third.Id);
            await backdate.ExecuteNonQueryAsync(ct);
        }
        await SendAsync(admin, HttpMethod.Post, $"/api/payments/{third.Id}/reverse", new ReversePaymentRequest("tarde"), HttpStatusCode.UnprocessableEntity);
        Assert.Equal(3, (await admin.GetFromJsonAsync<List<PaymentResponse>>("/api/payments", ct))!.Count);

        // La base sólo admite la transición declarada: ni un UPDATE directo ni una reversión de otra liquidación.
        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString());
        await connection.OpenAsync(ct);
        foreach (var settlement in new[] { string.Empty, Guid.NewGuid().ToString() })
        {
            await using var transaction = await connection.BeginTransactionAsync(ct);
            await using (var config = new NpgsqlCommand("SELECT set_config('app.fee_reversal', @value, true)", connection, transaction))
            { config.Parameters.AddWithValue("value", settlement); await config.ExecuteNonQueryAsync(ct); }
            await using var update = new NpgsqlCommand("""
                UPDATE billing.fees SET "Status" = 'Pending', "SettledAt" = NULL, "SettlementId" = NULL, "SettlementOrigin" = NULL, "Version" = "Version" + 1
                WHERE "Id" = @id
                """, connection, transaction);
            update.Parameters.AddWithValue("id", fee.Id);
            await Assert.ThrowsAsync<PostgresException>(() => update.ExecuteNonQueryAsync(ct));
            await transaction.RollbackAsync(ct);
        }
        await using var audits = new NpgsqlCommand("SELECT count(*) FROM payments.audit_events WHERE \"Action\" = 'payment.external.reversed'", connection);
        Assert.Equal(2L, await audits.ExecuteScalarAsync(ct));
    }

    private static async Task<PaymentResponse> PayAsync(HttpClient client, string key, RegisterExternalPaymentRequest body)
    {
        var token = (await client.GetFromJsonAsync<AntiforgeryTokenResponse>("/api/auth/antiforgery", TestContext.Current.CancellationToken))!;
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/payments/external") { Content = JsonContent.Create(body) };
        request.Headers.Add(token.HeaderName, token.Token); request.Headers.Add("Idempotency-Key", key);
        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PaymentResponse>(TestContext.Current.CancellationToken))!;
    }

    private WebApplicationFactory<Program> CreateFactory() => new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
    {
        builder.UseSetting("ConnectionStrings:PostgreSql", _postgres.GetConnectionString());
        builder.UseSetting("TuCuota:DevelopmentAdministrator:Email", "admin@example.test");
        builder.UseSetting("TuCuota:DevelopmentAdministrator:Password", Password);
        builder.UseSetting("TuCuota:ApplyDevelopmentMigrations", "true"); builder.UseEnvironment("Development");
    });
    private static HttpClient Client(WebApplicationFactory<Program> factory) => factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
    private static async Task LoginAsync(HttpClient client, string email, string? clubSlug) =>
        await SendAsync(client, HttpMethod.Post, "/api/auth/session", new LoginRequest(email, Password), HttpStatusCode.OK);

    private static async Task<T> PostAsync<T>(HttpClient client, string path, object body, HttpStatusCode expected = HttpStatusCode.Created)
    {
        var response = await SendAsync(client, HttpMethod.Post, path, body, expected);
        return (await response.Content.ReadFromJsonAsync<T>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, object? body, HttpStatusCode expected)
    {
        var ct = TestContext.Current.CancellationToken;
        var token = (await client.GetFromJsonAsync<AntiforgeryTokenResponse>("/api/auth/antiforgery", ct))!;
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body, body.GetType()) };
        request.Headers.Add(token.HeaderName, token.Token);
        var response = await client.SendAsync(request, ct);
        if (response.StatusCode != expected)
            Assert.Fail($"{method} {path}: expected {expected}, got {response.StatusCode}: {await response.Content.ReadAsStringAsync(ct)}");
        return response;
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
