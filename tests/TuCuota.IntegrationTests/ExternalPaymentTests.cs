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

public sealed class ExternalPaymentTests : IAsyncLifetime
{
    private const string Password = "Integration-only-Password-42!";
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18.7-alpine")
        .WithDatabase("tucuota_r5").WithUsername("postgres").WithPassword("integration-admin-only").Build();

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync();
        await using var access = CreateAccessDb(); await access.Database.MigrateAsync();
        await using var sports = CreateSportsDb(); await sports.Database.MigrateAsync();
    }
    public async ValueTask DisposeAsync() => await _postgres.DisposeAsync();

    [Fact]
    [Trait("SPEC", "SPEC-004")]
    [Trait("AC", "AC-004-01;AC-004-02;AC-004-04;AC-004-07;AC-004-08;AC-004-09;AC-004-10;AC-004-11;AC-004-12")]
    public async Task ExternalPaymentsSettleCompleteSelectedFeesOnceWithinDiscipline()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreateFactory(); using var super = Client(factory); await LoginAsync(super, "admin@example.test", Password, null);
        var club = await CreateClubAsync(super, "Club Pagos", "club-pagos"); await CreateDelegateAsync(super, club.Id, "delegate-pagos@example.test");
        using var clubDelegate = Client(factory); await LoginAsync(clubDelegate, "delegate-pagos@example.test", Password, "club-pagos");
        var futsal = await CreateDisciplineAsync(clubDelegate, "Futsal", "futsal");
        var hockey = await CreateDisciplineAsync(clubDelegate, "Hockey", "hockey");
        await CreateFirstAdminAsync(super, club.Id, futsal.Id, "futsal-pagos@example.test");
        await CreateFirstAdminAsync(super, club.Id, hockey.Id, "hockey-pagos@example.test");
        using var administrator = Client(factory); await LoginAsync(administrator, "futsal-pagos@example.test", Password, "club-pagos");
        using var hockeyAdministrator = Client(factory); await LoginAsync(hockeyAdministrator, "hockey-pagos@example.test", Password, "club-pagos");
        var category = await CreateCategoryAsync(administrator, "Primera");
        await CreateEnrollmentAsync(administrator, new CreatePlayerEnrollmentRequest("40111222", "Pago", "Externo", category.Id, Email: "jugador40111222@example.test"));
        Assert.Equal(HttpStatusCode.OK, (await PutAsync(administrator, "/api/billing/configuration", new UpdateBillingConfigurationRequest(3, 10, 0))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PutAsync(administrator, $"/api/billing/categories/{category.Id}/price", new UpdateCategoryPriceRequest(15000.50m))).StatusCode);

        var scopes = factory.Services.GetRequiredService<IServiceScopeFactory>();
        await new BillingGenerationCoordinator(scopes, new FixedTimeProvider(new DateTimeOffset(2027, 1, 3, 6, 0, 0, TimeSpan.Zero)), NullLogger<BillingGenerationCoordinator>.Instance).ScanAsync(ct);
        await new BillingGenerationCoordinator(scopes, new FixedTimeProvider(new DateTimeOffset(2027, 2, 3, 6, 0, 0, TimeSpan.Zero)), NullLogger<BillingGenerationCoordinator>.Instance).ScanAsync(ct);
        var fees = (await administrator.GetFromJsonAsync<List<FeeResponse>>("/api/billing/fees", ct))!;
        Assert.Equal(2, fees.Count); Assert.All(fees, fee => Assert.Equal("Pending", fee.Status));
        var earlier = fees.Single(x => x.Period == new DateOnly(2027, 1, 1)); var later = fees.Single(x => x.Period == new DateOnly(2027, 2, 1));
        var paidOn = new DateOnly(2026, 12, 1);

        // AC-004-04 / AC-004-09: un importe menor al pendiente completo se rechaza y la cuota sigue pendiente.
        var partial = await PostPaymentAsync(administrator, "partial-key-0001", new RegisterExternalPaymentRequest([later.Id], "Cash", null, paidOn, 15000m, null));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, partial.StatusCode);
        Assert.All((await administrator.GetFromJsonAsync<List<FeeResponse>>("/api/billing/fees", ct))!, fee => Assert.Equal("Pending", fee.Status));

        // AC-004-01 / AC-004-07 / AC-004-08: se cancela una cuota posterior sin comprobante; la anterior permanece pendiente.
        var request = new RegisterExternalPaymentRequest([later.Id], "BankTransfer", "CBU terminado en 1234", paidOn, 15000.50m, null);
        var created = await PostPaymentAsync(administrator, "external-key-0001", request);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var payment = (await created.Content.ReadFromJsonAsync<PaymentResponse>(ct))!;
        Assert.Equal("External", payment.Origin); Assert.Equal(15000.50m, payment.Amount);
        Assert.Equal(later.Id, Assert.Single(payment.Allocations).FeeId); Assert.False(string.IsNullOrWhiteSpace(payment.RegisteredBy));
        fees = (await administrator.GetFromJsonAsync<List<FeeResponse>>("/api/billing/fees", ct))!;
        Assert.Equal("Paid", fees.Single(x => x.Id == later.Id).Status); Assert.Equal("External", fees.Single(x => x.Id == later.Id).SettlementOrigin);
        Assert.Equal("Pending", fees.Single(x => x.Id == earlier.Id).Status);

        // Idempotencia: la misma clave y contenido devuelve el mismo pago; con otro contenido se rechaza.
        var replay = await PostPaymentAsync(administrator, "external-key-0001", request);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode); Assert.Equal(payment.Id, (await replay.Content.ReadFromJsonAsync<PaymentResponse>(ct))!.Id);
        var reused = await PostPaymentAsync(administrator, "external-key-0001", request with { Method = "Cash" });
        Assert.Equal(HttpStatusCode.Conflict, reused.StatusCode);

        // Una cuota pagada no admite una segunda imputación.
        Assert.Equal(HttpStatusCode.Conflict, (await PostPaymentAsync(administrator, "external-key-0002", request)).StatusCode);

        // AC-004-11: otra disciplina no puede registrar ni ver pagos de Futsal.
        var foreign = await PostPaymentAsync(hockeyAdministrator, "hockey-key-0001", new RegisterExternalPaymentRequest([earlier.Id], "Cash", null, paidOn, 15000.50m, null));
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Empty((await hockeyAdministrator.GetFromJsonAsync<List<PaymentResponse>>("/api/payments", ct))!);

        // AC-004-12 / AC-004-10: el delegado consulta con origen identificado pero no registra.
        var visible = Assert.Single((await clubDelegate.GetFromJsonAsync<List<PaymentResponse>>("/api/payments", ct))!);
        Assert.Equal(payment.Id, visible.Id); Assert.Equal("External", visible.Origin);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostPaymentAsync(clubDelegate, "delegate-key-0001",
            new RegisterExternalPaymentRequest([earlier.Id], "Cash", null, paidOn, 15000.50m, null))).StatusCode);

        // Auditoría transaccional en ambos módulos.
        using var scope = scopes.CreateScope();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantContext>(); tenant.SetDiscipline(club.Id, futsal.Id);
        Assert.Single(await scope.ServiceProvider.GetRequiredService<PaymentsDbContext>().AuditEvents.Where(x => x.Action == "payment.external.registered").ToListAsync(ct));
        Assert.Single(await scope.ServiceProvider.GetRequiredService<BillingDbContext>().AuditEvents.Where(x => x.Action == "fee.settled").ToListAsync(ct));

        // 2026-12-04: la cuota pagada por fuera suma al total del mes, base del mínimo porcentual y de la cuota promedio.
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");
        var local = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone);
        await using var paidScope = scopes.CreateAsyncScope(); paidScope.ServiceProvider.GetRequiredService<TenantContext>().SetClub(club.Id);
        var paidFees = await CommercialAlertCoordinator.PaidFeesAsync(paidScope.ServiceProvider.GetRequiredService<BillingDbContext>(), club.Id,
            new DateOnly(local.Year, local.Month, 1), ct);
        var paidFee = Assert.Single(paidFees); Assert.Equal((futsal.Id, 15000.50m), (paidFee.DisciplineId, paidFee.Amount));
    }

    [Fact]
    [Trait("SPEC", "SPEC-004")]
    [Trait("AC", "AC-004-02")]
    public async Task GroupedExternalPaymentKeepsEachFeeIdentityAndRejectsConcurrentDoubleSettlement()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreateFactory(); using var super = Client(factory); await LoginAsync(super, "admin@example.test", Password, null);
        var club = await CreateClubAsync(super, "Club Grupal", "club-grupal"); await CreateDelegateAsync(super, club.Id, "delegate-grupal@example.test");
        using var clubDelegate = Client(factory); await LoginAsync(clubDelegate, "delegate-grupal@example.test", Password, "club-grupal");
        var discipline = await CreateDisciplineAsync(clubDelegate, "Voley", "voley");
        await CreateFirstAdminAsync(super, club.Id, discipline.Id, "voley-grupal@example.test");
        using var administrator = Client(factory); await LoginAsync(administrator, "voley-grupal@example.test", Password, "club-grupal");
        var category = await CreateCategoryAsync(administrator, "Juveniles");
        await CreateEnrollmentAsync(administrator, new CreatePlayerEnrollmentRequest("40333444", "Grupo", "Uno", category.Id, Email: "jugador40333444@example.test"));
        await CreateEnrollmentAsync(administrator, new CreatePlayerEnrollmentRequest("40555666", "Grupo", "Dos", category.Id, Email: "jugador40555666@example.test"));
        Assert.Equal(HttpStatusCode.OK, (await PutAsync(administrator, "/api/billing/configuration", new UpdateBillingConfigurationRequest(3, 10, 0))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PutAsync(administrator, $"/api/billing/categories/{category.Id}/price", new UpdateCategoryPriceRequest(9000m))).StatusCode);
        var scopes = factory.Services.GetRequiredService<IServiceScopeFactory>();
        await new BillingGenerationCoordinator(scopes, new FixedTimeProvider(new DateTimeOffset(2027, 1, 3, 6, 0, 0, TimeSpan.Zero)), NullLogger<BillingGenerationCoordinator>.Instance).ScanAsync(ct);
        var fees = (await administrator.GetFromJsonAsync<List<FeeResponse>>("/api/billing/fees", ct))!;
        Assert.Equal(2, fees.Count);

        var paidOn = new DateOnly(2026, 12, 2);
        var attempts = await Task.WhenAll(Enumerable.Range(0, 4).Select(index => PostPaymentAsync(administrator, $"grouped-key-{index:0000}",
            new RegisterExternalPaymentRequest(fees.Select(x => x.Id).ToList(), "Cash", null, paidOn, 18000m, $"intento {index}"))));
        Assert.Single(attempts, x => x.StatusCode == HttpStatusCode.Created);
        Assert.All(attempts.Where(x => x.StatusCode != HttpStatusCode.Created), x => Assert.Equal(HttpStatusCode.Conflict, x.StatusCode));

        var payment = Assert.Single((await administrator.GetFromJsonAsync<List<PaymentResponse>>("/api/payments", ct))!);
        Assert.Equal(2, payment.Allocations.Count); Assert.All(payment.Allocations, x => Assert.Equal(9000m, x.Amount));
        fees = (await administrator.GetFromJsonAsync<List<FeeResponse>>("/api/billing/fees", ct))!;
        Assert.All(fees, fee => Assert.Equal("Paid", fee.Status));
    }

    [Fact]
    [Trait("SPEC", "SPEC-004;SPEC-003")]
    [Trait("AC", "AC-004-04;AC-004-09;AC-003-06;AC-003-13")]
    public async Task ExternalPaymentChargesHistoricalLateChargeAsOfPaymentDateAndFreezesPaidFee()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreateFactory(); using var super = Client(factory); await LoginAsync(super, "admin@example.test", Password, null);
        var club = await CreateClubAsync(super, "Club Mora", "club-mora"); await CreateDelegateAsync(super, club.Id, "delegate-mora@example.test");
        using var clubDelegate = Client(factory); await LoginAsync(clubDelegate, "delegate-mora@example.test", Password, "club-mora");
        var discipline = await CreateDisciplineAsync(clubDelegate, "Basquet", "basquet");
        await CreateFirstAdminAsync(super, club.Id, discipline.Id, "basquet-mora@example.test");
        using var administrator = Client(factory); await LoginAsync(administrator, "basquet-mora@example.test", Password, "club-mora");
        var category = await CreateCategoryAsync(administrator, "Mayores");
        await CreateEnrollmentAsync(administrator, new CreatePlayerEnrollmentRequest("40777888", "Pago", "Tardío", category.Id, Email: "jugador40777888@example.test"));
        Assert.Equal(HttpStatusCode.OK, (await PutAsync(administrator, "/api/billing/configuration", new UpdateBillingConfigurationRequest(3, 10, 0))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PutAsync(administrator, $"/api/billing/categories/{category.Id}/price", new UpdateCategoryPriceRequest(10000m))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PutAsync(administrator, "/api/billing/late-charge-policy",
            new UpdateLateChargePolicyRequest(true, 5, "Fixed", 750m, null, null, 0))).StatusCode);
        var scopes = factory.Services.GetRequiredService<IServiceScopeFactory>();
        await new BillingGenerationCoordinator(scopes, new FixedTimeProvider(new DateTimeOffset(2027, 1, 3, 6, 0, 0, TimeSpan.Zero)), NullLogger<BillingGenerationCoordinator>.Instance).ScanAsync(ct);
        var fee = Assert.Single((await administrator.GetFromJsonAsync<List<FeeResponse>>("/api/billing/fees", ct))!);

        // Fixture: se adelanta el vencimiento para poder registrar un pago tardío con fecha no futura.
        await using (var connection = new NpgsqlConnection(_postgres.GetConnectionString()))
        {
            await connection.OpenAsync(ct);
            await using var command = new NpgsqlCommand("UPDATE billing.fees SET \"DueDate\" = DATE '2026-11-10' WHERE \"Id\" = @id", connection);
            command.Parameters.AddWithValue("id", fee.Id); Assert.Equal(1, await command.ExecuteNonQueryAsync(ct));
        }
        var paidOn = new DateOnly(2026, 12, 1);
        var due = Assert.Single((await administrator.GetFromJsonAsync<List<FeeAmountDueResponse>>($"/api/billing/fees/amount-due?asOf={paidOn:yyyy-MM-dd}", ct))!);
        Assert.Equal(750m, due.LateCharge); Assert.Equal(10750m, due.TotalDue);

        // Sin el recargo el pago es parcial (AC-004-04 / AC-004-09).
        var partial = await PostPaymentAsync(administrator, "late-key-0001", new RegisterExternalPaymentRequest([fee.Id], "Cash", null, paidOn, 10000m, null));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, partial.StatusCode);

        // Con el mismo cálculo que la consulta, el pago cancela la cuota y registra el recargo cobrado.
        var created = await PostPaymentAsync(administrator, "late-key-0002", new RegisterExternalPaymentRequest([fee.Id], "Cash", null, paidOn, due.TotalDue, null));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var allocation = Assert.Single((await created.Content.ReadFromJsonAsync<PaymentResponse>(ct))!.Allocations);
        Assert.Equal(10000m, allocation.FeeAmount); Assert.Equal(750m, allocation.LateCharge); Assert.Equal(10750m, allocation.Amount);

        // Una cuota pagada no se modifica (AC-003-06).
        await using (var connection = new NpgsqlConnection(_postgres.GetConnectionString()))
        {
            await connection.OpenAsync(ct);
            await using var command = new NpgsqlCommand("UPDATE billing.fees SET \"Amount\" = 1 WHERE \"Id\" = @id", connection);
            command.Parameters.AddWithValue("id", fee.Id);
            await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(ct));
        }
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
