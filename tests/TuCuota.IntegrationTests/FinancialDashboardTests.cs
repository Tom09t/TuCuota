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
using TuCuota.Modules.Billing.Persistence;
using TuCuota.Modules.Payments.Persistence;
using TuCuota.Modules.Sports.Persistence;
using TuCuota.Worker;

namespace TuCuota.IntegrationTests;

public sealed class FinancialDashboardTests : IAsyncLifetime
{
    private const string Password = "Integration-only-Password-42!";
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18.7-alpine")
        .WithDatabase("tucuota_r5_reporting").WithUsername("postgres").WithPassword("integration-admin-only").Build();

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync();
        await using var access = CreateAccessDb(); await access.Database.MigrateAsync();
        await using var sports = CreateSportsDb(); await sports.Database.MigrateAsync();
    }
    public async ValueTask DisposeAsync() => await _postgres.DisposeAsync();

    [Fact]
    [Trait("SPEC", "SPEC-008")]
    [Trait("AC", "AC-008-03;AC-008-04;AC-008-05;AC-008-06;AC-008-07;AC-008-08;AC-008-10")]
    public async Task DashboardSeparatesOriginsRespectsScopeAndCountsEachOperationOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreateFactory(); using var super = Client(factory); await LoginAsync(super, "admin@example.test", Password, null);
        var club = await CreateClubAsync(super, "Club Reportes", "club-reportes"); await CreateDelegateAsync(super, club.Id, "delegate-reportes@example.test");
        using var clubDelegate = Client(factory); await LoginAsync(clubDelegate, "delegate-reportes@example.test", Password, "club-reportes");
        var futsal = await CreateDisciplineAsync(clubDelegate, "Futsal", "futsal"); var hockey = await CreateDisciplineAsync(clubDelegate, "Hockey", "hockey");
        await CreateFirstAdminAsync(super, club.Id, futsal.Id, "futsal-reportes@example.test"); await CreateFirstAdminAsync(super, club.Id, hockey.Id, "hockey-reportes@example.test");
        using var futsalAdmin = Client(factory); await LoginAsync(futsalAdmin, "futsal-reportes@example.test", Password, "club-reportes");
        using var hockeyAdmin = Client(factory); await LoginAsync(hockeyAdmin, "hockey-reportes@example.test", Password, "club-reportes");

        var primera = await CreateCategoryAsync(futsalAdmin, "Primera"); var reserva = await CreateCategoryAsync(futsalAdmin, "Reserva");
        var damas = await CreateCategoryAsync(hockeyAdmin, "Damas");
        await CreateEnrollmentAsync(futsalAdmin, new CreatePlayerEnrollmentRequest("41000001", "Uno", "Futsal", primera.Id, Email: "jugador41000001@example.test"));
        await CreateEnrollmentAsync(futsalAdmin, new CreatePlayerEnrollmentRequest("41000002", "Dos", "Futsal", reserva.Id, Email: "jugador41000002@example.test"));
        await CreateEnrollmentAsync(hockeyAdmin, new CreatePlayerEnrollmentRequest("41000003", "Tres", "Hockey", damas.Id, Email: "jugador41000003@example.test"));
        foreach (var (admin, category, amount) in new[] { (futsalAdmin, primera.Id, 10000m), (futsalAdmin, reserva.Id, 20000m), (hockeyAdmin, damas.Id, 5000m) })
            Assert.Equal(HttpStatusCode.OK, (await PutAsync(admin, $"/api/billing/categories/{category}/price", new UpdateCategoryPriceRequest(amount))).StatusCode);
        foreach (var admin in new[] { futsalAdmin, hockeyAdmin })
            Assert.Equal(HttpStatusCode.OK, (await PutAsync(admin, "/api/billing/configuration", new UpdateBillingConfigurationRequest(3, 10, 0))).StatusCode);
        var scopes = factory.Services.GetRequiredService<IServiceScopeFactory>();
        await new BillingGenerationCoordinator(scopes, new FixedTimeProvider(new DateTimeOffset(2027, 1, 3, 6, 0, 0, TimeSpan.Zero)), NullLogger<BillingGenerationCoordinator>.Instance).ScanAsync(ct);

        var futsalFees = (await futsalAdmin.GetFromJsonAsync<List<FeeResponse>>("/api/billing/fees", ct))!;
        var primeraFee = futsalFees.Single(x => x.CategoryId == primera.Id); var reservaFee = futsalFees.Single(x => x.CategoryId == reserva.Id);
        await using (var connection = new NpgsqlConnection(_postgres.GetConnectionString()))
        {
            // Fixture: la cuota de Reserva queda vencida respecto de la fecha real de corte.
            await connection.OpenAsync(ct);
            await using var command = new NpgsqlCommand("UPDATE billing.fees SET \"DueDate\" = DATE '2026-11-10' WHERE \"Id\" = @id", connection);
            command.Parameters.AddWithValue("id", reservaFee.Id); Assert.Equal(1, await command.ExecuteNonQueryAsync(ct));
        }
        Assert.Equal(HttpStatusCode.Created, (await PostPaymentAsync(futsalAdmin, "report-key-0001",
            new RegisterExternalPaymentRequest([primeraFee.Id], "Cash", null, new DateOnly(2026, 12, 1), 10000m, null))).StatusCode);

        const string range = "from=2026-12-01&to=2027-01-01";
        // AC-008-03 / AC-008-08: sólo Futsal, recaudación externa separada de la online y comisión no disponible.
        var own = (await futsalAdmin.GetFromJsonAsync<FinancialDashboardResponse>($"/api/reporting/dashboard?{range}", ct))!;
        var discipline = Assert.Single(own.Disciplines); Assert.Equal(futsal.Id, discipline.DisciplineId);
        Assert.Equal(2, own.Totals.ActivePlayers); Assert.Equal(2, own.Totals.FeesIssued); Assert.Equal(30000m, own.Totals.NominalAmount);
        Assert.Equal(1, own.Totals.FeesPaid); Assert.Equal(1, own.Totals.FeesOverdue); Assert.Equal(20000m, own.Totals.OverdueTotal);
        Assert.Equal(10000m, own.Totals.CollectedExternal); Assert.Equal(0m, own.Totals.CollectedOnline);
        Assert.Null(own.Totals.PlatformCommission); Assert.Null(own.Totals.GatewayCost); Assert.Equal(10000m, own.Totals.Net);
        Assert.Equal(10000m, own.Evolution.Single(x => x.Month == new DateOnly(2026, 12, 1)).CollectedExternal);
        Assert.Equal(30000m, own.Evolution.Single(x => x.Month == new DateOnly(2027, 1, 1)).Issued);

        // AC-008-04: el filtro de categoría recalcula todo dentro del mismo ámbito.
        var filtered = (await futsalAdmin.GetFromJsonAsync<FinancialDashboardResponse>($"/api/reporting/dashboard?{range}&categoryId={reserva.Id}", ct))!;
        Assert.Equal(1, filtered.Totals.ActivePlayers); Assert.Equal(1, filtered.Totals.FeesIssued); Assert.Equal(0m, filtered.Totals.CollectedExternal);

        // AC-008-06: otra disciplina se rechaza en el backend.
        Assert.Equal(HttpStatusCode.Forbidden, (await futsalAdmin.GetAsync($"/api/reporting/dashboard?{range}&disciplineId={hockey.Id}", ct)).StatusCode);
        var hockeyOnly = (await hockeyAdmin.GetFromJsonAsync<FinancialDashboardResponse>($"/api/reporting/dashboard?{range}", ct))!;
        Assert.Equal(hockey.Id, Assert.Single(hockeyOnly.Disciplines).DisciplineId); Assert.Equal(0m, hockeyOnly.Totals.CollectedExternal);

        // AC-008-05 / AC-008-10: el delegado ve el consolidado y el detalle; el total es la suma sin duplicar.
        var consolidated = (await clubDelegate.GetFromJsonAsync<FinancialDashboardResponse>($"/api/reporting/dashboard?{range}", ct))!;
        Assert.Equal(2, consolidated.Disciplines.Count); Assert.Equal(3, consolidated.Totals.FeesIssued); Assert.Equal(35000m, consolidated.Totals.NominalAmount);
        Assert.Equal(consolidated.Disciplines.Sum(x => x.Totals.CollectedExternal), consolidated.Totals.CollectedExternal);
        Assert.Equal(10000m, consolidated.Totals.CollectedExternal); Assert.Equal(1, consolidated.Totals.Payments);
        var delegateHockey = (await clubDelegate.GetFromJsonAsync<FinancialDashboardResponse>($"/api/reporting/dashboard?{range}&disciplineId={hockey.Id}", ct))!;
        Assert.Equal(hockey.Id, Assert.Single(delegateHockey.Disciplines).DisciplineId);

        // AC-008-07: el superadministrador usa el dashboard global (fuera de R5); este endpoint no expone métricas comerciales.
        Assert.Equal(HttpStatusCode.Forbidden, (await super.GetAsync($"/api/reporting/dashboard?{range}", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await futsalAdmin.GetAsync("/api/reporting/dashboard?from=2024-01-01&to=2027-01-01", ct)).StatusCode);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private static async Task<HttpResponseMessage> PostPaymentAsync(HttpClient client, string key, RegisterExternalPaymentRequest body)
    {
        var token = await TokenAsync(client); using var request = new HttpRequestMessage(HttpMethod.Post, "/api/payments/external") { Content = JsonContent.Create(body) };
        request.Headers.Add(token.HeaderName, token.Token); request.Headers.Add("Idempotency-Key", key);
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private WebApplicationFactory<Program> CreateFactory() => new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
    {
        builder.UseSetting("ConnectionStrings:PostgreSql", _postgres.GetConnectionString());
        builder.UseSetting("TuCuota:DevelopmentAdministrator:Email", "admin@example.test");
        builder.UseSetting("TuCuota:DevelopmentAdministrator:Password", Password);
        builder.UseSetting("TuCuota:ApplyDevelopmentMigrations", "true"); builder.UseEnvironment("Development");
    });
    private static HttpClient Client(WebApplicationFactory<Program> factory) => factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
    private static async Task LoginAsync(HttpClient client, string email, string password, string? clubSlug)
    {
        var token = await TokenAsync(client); using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/session")
        { Content = JsonContent.Create(new LoginRequest(email, password)) };
        request.Headers.Add(token.HeaderName, token.Token);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(request, TestContext.Current.CancellationToken)).StatusCode);
    }
    private static async Task<ClubResponse> CreateClubAsync(HttpClient client, string name, string slug)
    {
        var token = await TokenAsync(client); using var request = new HttpRequestMessage(HttpMethod.Post, "/api/clubs")
        { Content = JsonContent.Create(new CreateClubRequest(name, slug)) };
        request.Headers.Add(token.HeaderName, token.Token); var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode(); return (await response.Content.ReadFromJsonAsync<ClubResponse>(TestContext.Current.CancellationToken))!;
    }
    private static async Task CreateDelegateAsync(HttpClient client, Guid clubId, string email)
    {
        var token = await TokenAsync(client); using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/clubs/{clubId}/delegates/first")
        { Content = JsonContent.Create(new CreateFirstDelegateRequest(email, Password)) };
        request.Headers.Add(token.HeaderName, token.Token); Assert.Equal(HttpStatusCode.Created, (await client.SendAsync(request, TestContext.Current.CancellationToken)).StatusCode);
    }
    private static async Task<DisciplineResponse> CreateDisciplineAsync(HttpClient client, string name, string slug)
    {
        var token = await TokenAsync(client); using var request = new HttpRequestMessage(HttpMethod.Post, "/api/tenant/disciplines")
        { Content = JsonContent.Create(new CreateDisciplineRequest(name, slug)) };
        request.Headers.Add(token.HeaderName, token.Token); var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode(); return (await response.Content.ReadFromJsonAsync<DisciplineResponse>(TestContext.Current.CancellationToken))!;
    }
    private static async Task CreateFirstAdminAsync(HttpClient client, Guid clubId, Guid disciplineId, string email)
    {
        var token = await TokenAsync(client); using var request = new HttpRequestMessage(HttpMethod.Post,
            $"/api/clubs/{clubId}/disciplines/{disciplineId}/administrators/first")
        { Content = JsonContent.Create(new CreateFirstDisciplineAdministratorRequest(email, Password)) };
        request.Headers.Add(token.HeaderName, token.Token); Assert.Equal(HttpStatusCode.Created, (await client.SendAsync(request, TestContext.Current.CancellationToken)).StatusCode);
    }
    private static async Task<SportsCategoryResponse> CreateCategoryAsync(HttpClient client, string name)
    {
        var token = await TokenAsync(client); using var request = new HttpRequestMessage(HttpMethod.Post, "/api/sports/categories")
        { Content = JsonContent.Create(new CreateSportsCategoryRequest(name)) };
        request.Headers.Add(token.HeaderName, token.Token); var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode(); return (await response.Content.ReadFromJsonAsync<SportsCategoryResponse>(TestContext.Current.CancellationToken))!;
    }
    private static async Task<PlayerEnrollmentResponse> CreateEnrollmentAsync(HttpClient client, CreatePlayerEnrollmentRequest body)
    {
        var token = await TokenAsync(client); using var request = new HttpRequestMessage(HttpMethod.Post, "/api/sports/enrollments") { Content = JsonContent.Create(body) };
        request.Headers.Add(token.HeaderName, token.Token); var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode(); return (await response.Content.ReadFromJsonAsync<PlayerEnrollmentResponse>(TestContext.Current.CancellationToken))!;
    }
    private static async Task<HttpResponseMessage> PutAsync<T>(HttpClient client, string path, T body)
    {
        var token = await TokenAsync(client); using var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(body) };
        request.Headers.Add(token.HeaderName, token.Token); return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }
    private static async Task<AntiforgeryTokenResponse> TokenAsync(HttpClient client) => (await client.GetFromJsonAsync<AntiforgeryTokenResponse>("/api/auth/antiforgery"))!;
    private AccessDbContext CreateAccessDb() => new(new DbContextOptionsBuilder<AccessDbContext>().UseNpgsql(_postgres.GetConnectionString(),
        npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", "access")).Options, TenantContext.Global());
    private SportsDbContext CreateSportsDb() => new(new DbContextOptionsBuilder<SportsDbContext>().UseNpgsql(_postgres.GetConnectionString(),
        npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", "sports")).Options, TenantContext.Global());
}
