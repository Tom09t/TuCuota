using System.Net;
using System.Net.Http.Json;
using System.IO.Compression;
using System.Security;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Testcontainers.PostgreSql;
using TuCuota.Api.Contracts;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Access.Persistence;
using TuCuota.Modules.Billing.Services;
using TuCuota.Modules.Sports.Persistence;
using TuCuota.Worker;

namespace TuCuota.IntegrationTests;

public sealed class SportsRegistryTests : IAsyncLifetime
{
    private const string Password = "Integration-only-Password-42!";
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18.7-alpine")
        .WithDatabase("tucuota_r3").WithUsername("postgres").WithPassword("integration-admin-only").Build();

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync();
        await using var access = CreateAccessDb(); await access.Database.MigrateAsync();
        await using var sports = CreateSportsDb(); await sports.Database.MigrateAsync();
    }
    public async ValueTask DisposeAsync() => await _postgres.DisposeAsync();

    [Fact]
    [Trait("SPEC", "SPEC-002;SPEC-003")]
    [Trait("AC", "AC-002-09;AC-002-11;AC-003-01;AC-003-09;AC-003-10;AC-003-12;AC-003-18")]
    public async Task WorkerUsesPreviousCategoryForCurrentPeriodAndPreservesFeesAfterInactivation()
    {
        var clock = new MutableTimeProvider(new DateTimeOffset(2026, 12, 2, 15, 0, 0, TimeSpan.Zero));
        await using var factory = CreateFactory(clock); using var super = Client(factory); await LoginAsync(super, "admin@example.test", Password, null);
        var club = await CreateClubAsync(super, "Club Billing", "club-billing"); await CreateDelegateAsync(super, club.Id, "delegate-billing@example.test");
        using var clubDelegate = Client(factory); await LoginAsync(clubDelegate, "delegate-billing@example.test", Password, "club-billing");
        var discipline = await CreateDisciplineAsync(clubDelegate, "Futsal", "futsal");
        await CreateFirstAdminAsync(super, club.Id, discipline.Id, "futsal-billing@example.test");
        using var administrator = Client(factory); await LoginAsync(administrator, "futsal-billing@example.test", Password, "club-billing");
        var initialCategory = await CreateCategoryAsync(administrator, "Inicial"); var nextCategory = await CreateCategoryAsync(administrator, "Siguiente");
        var enrollment = await CreateEnrollmentAsync(administrator, new CreatePlayerEnrollmentRequest("77888999", "Cuota", "Determinística", initialCategory.Id, Email: "jugador77888999@example.test"));
        Assert.Equal(HttpStatusCode.BadRequest, (await PutAsync(administrator, "/api/billing/configuration", new UpdateBillingConfigurationRequest(10, 5, 0))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PutAsync(administrator, "/api/billing/configuration", new UpdateBillingConfigurationRequest(3, 10, 0))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PutAsync(administrator, $"/api/billing/categories/{initialCategory.Id}/price", new UpdateCategoryPriceRequest(10000m))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PutAsync(administrator, $"/api/billing/categories/{nextCategory.Id}/price", new UpdateCategoryPriceRequest(20000m))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PutAsync(administrator, $"/api/sports/enrollments/{enrollment.EnrollmentId}/category", new ChangeEnrollmentCategoryRequest(nextCategory.Id))).StatusCode);
        await SetSportsTimestampsAsync(enrollment.EnrollmentId, createdAt: new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero),
            changedAt: new DateTimeOffset(2026, 12, 2, 12, 30, 0, TimeSpan.Zero), inactivatedAt: null);

        var scopes = factory.Services.GetRequiredService<IServiceScopeFactory>();
        await Coordinator(scopes, new DateTimeOffset(2026, 12, 3, 6, 0, 0, TimeSpan.Zero)).ScanAsync(TestContext.Current.CancellationToken);
        var december = Assert.Single((await administrator.GetFromJsonAsync<List<FeeResponse>>("/api/billing/fees", TestContext.Current.CancellationToken))!);
        Assert.Equal(initialCategory.Id, december.CategoryId); Assert.Equal(10000m, december.Amount);

        // 31/12 22:00 en Buenos Aires ya es 01/01 en UTC: el cambio debe regir desde enero, no desde febrero.
        clock.UtcNow = new DateTimeOffset(2027, 1, 1, 1, 0, 0, TimeSpan.Zero);
        var priceChange = await PutAsync(administrator, $"/api/billing/categories/{nextCategory.Id}/price", new UpdateCategoryPriceRequest(25000m));
        Assert.Equal(HttpStatusCode.OK, priceChange.StatusCode);
        var scheduled = (await priceChange.Content.ReadFromJsonAsync<CategoryPriceResponse>(TestContext.Current.CancellationToken))!;
        Assert.Equal(new DateOnly(2027, 1, 1), scheduled.EffectiveFrom);
        // Una versión programada y todavía no aplicada se corrige en lugar de devolver conflicto.
        var correction = await PutAsync(administrator, $"/api/billing/categories/{nextCategory.Id}/price", new UpdateCategoryPriceRequest(26000m));
        Assert.Equal(HttpStatusCode.OK, correction.StatusCode);
        var corrected = (await correction.Content.ReadFromJsonAsync<CategoryPriceResponse>(TestContext.Current.CancellationToken))!;
        Assert.Equal(scheduled.Id, corrected.Id); Assert.Equal(26000m, corrected.Amount);

        // El día de generación (3) se perdió: la ejecución del 5 recupera el período y la del 6 no duplica.
        await Coordinator(scopes, new DateTimeOffset(2027, 1, 5, 6, 0, 0, TimeSpan.Zero)).ScanAsync(TestContext.Current.CancellationToken);
        await Coordinator(scopes, new DateTimeOffset(2027, 1, 6, 6, 0, 0, TimeSpan.Zero)).ScanAsync(TestContext.Current.CancellationToken);
        var generated = (await administrator.GetFromJsonAsync<List<FeeResponse>>("/api/billing/fees", TestContext.Current.CancellationToken))!;
        Assert.Equal(2, generated.Count); Assert.Contains(generated, fee => fee.Period == new DateOnly(2027, 1, 1) && fee.CategoryId == nextCategory.Id && fee.Amount == 26000m);
        Assert.Equal(HttpStatusCode.Conflict, (await PutAsync(administrator, $"/api/billing/categories/{nextCategory.Id}/price", new UpdateCategoryPriceRequest(27000m))).StatusCode);
        var runs = (await administrator.GetFromJsonAsync<List<FeeGenerationRunResponse>>("/api/billing/generation-runs", TestContext.Current.CancellationToken))!;
        Assert.All(runs, run => Assert.Equal("Completed", run.Status)); Assert.Equal(2, runs.Count);

        Assert.Equal(HttpStatusCode.NoContent, (await PutAsync(administrator, $"/api/sports/enrollments/{enrollment.EnrollmentId}/status", new UpdateEnrollmentStatusRequest(false))).StatusCode);
        await SetSportsTimestampsAsync(enrollment.EnrollmentId, createdAt: null, changedAt: null, inactivatedAt: new DateTimeOffset(2027, 1, 10, 12, 0, 0, TimeSpan.Zero));
        await Coordinator(scopes, new DateTimeOffset(2027, 2, 3, 6, 0, 0, TimeSpan.Zero)).ScanAsync(TestContext.Current.CancellationToken);
        generated = (await administrator.GetFromJsonAsync<List<FeeResponse>>("/api/billing/fees", TestContext.Current.CancellationToken))!;
        Assert.Equal(2, generated.Count);
        Assert.Equal(HttpStatusCode.Forbidden, (await PutAsync(clubDelegate, "/api/billing/configuration", new UpdateBillingConfigurationRequest(4, 11, 1))).StatusCode);
        Assert.NotEmpty((await clubDelegate.GetFromJsonAsync<List<FeeResponse>>("/api/billing/fees", TestContext.Current.CancellationToken))!);
        Assert.Equal(3, (await clubDelegate.GetFromJsonAsync<List<FeeGenerationRunResponse>>("/api/billing/generation-runs", TestContext.Current.CancellationToken))!.Count);
    }

    [Fact]
    [Trait("SPEC", "SPEC-003")]
    [Trait("AC", "AC-003-02;AC-003-03;AC-003-04;AC-003-14;AC-003-15;AC-003-17;AC-003-18")]
    public async Task BenefitAndLateChargeApiEnforcesScopeAndRecalculatesCurrentFee()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreateFactory(new MutableTimeProvider(new DateTimeOffset(2026, 12, 15, 15, 0, 0, TimeSpan.Zero)));
        using var super = Client(factory); await LoginAsync(super, "admin@example.test", Password, null);
        var club = await CreateClubAsync(super, "Club Beneficios", "club-beneficios"); await CreateDelegateAsync(super, club.Id, "delegate-benefits@example.test");
        using var clubDelegate = Client(factory); await LoginAsync(clubDelegate, "delegate-benefits@example.test", Password, "club-beneficios");
        var discipline = await CreateDisciplineAsync(clubDelegate, "Hockey", "hockey");
        await CreateFirstAdminAsync(super, club.Id, discipline.Id, "hockey-benefits@example.test");
        using var administrator = Client(factory); await LoginAsync(administrator, "hockey-benefits@example.test", Password, "club-beneficios");
        var category = await CreateCategoryAsync(administrator, "Primera");
        var enrollment = await CreateEnrollmentAsync(administrator, new CreatePlayerEnrollmentRequest("66777888", "Beca", "Vigente", category.Id, Email: "jugador66777888@example.test"));
        // La inscripción toma la hora real; se fija antes del día de generación simulado para no depender de la fecha de ejecución.
        await SetSportsTimestampsAsync(enrollment.EnrollmentId, new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero), null, null);
        Assert.Equal(HttpStatusCode.OK, (await PutAsync(administrator, "/api/billing/configuration", new UpdateBillingConfigurationRequest(3, 10, 0))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PutAsync(administrator, $"/api/billing/categories/{category.Id}/price", new UpdateCategoryPriceRequest(10000m))).StatusCode);
        var policy = new UpdateLateChargePolicyRequest(true, 2, "Percentage", null, 10m, null, 0);
        Assert.Equal(HttpStatusCode.Forbidden, (await PutAsync(clubDelegate, "/api/billing/late-charge-policy", policy)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PutAsync(administrator, "/api/billing/late-charge-policy", policy)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PutAsync(administrator, "/api/billing/late-charge-policy", policy)).StatusCode);

        await Coordinator(factory.Services.GetRequiredService<IServiceScopeFactory>(), new DateTimeOffset(2026, 12, 3, 6, 0, 0, TimeSpan.Zero)).ScanAsync(ct);
        var due = Assert.Single((await clubDelegate.GetFromJsonAsync<List<FeeAmountDueResponse>>("/api/billing/fees/amount-due?asOf=2026-12-12", ct))!);
        Assert.True(due.InGracePeriod); Assert.Equal(0m, due.LateCharge);
        due = Assert.Single((await administrator.GetFromJsonAsync<List<FeeAmountDueResponse>>("/api/billing/fees/amount-due", ct))!);
        Assert.Equal(5, due.DaysOverdue); Assert.Equal(1000m, due.LateCharge); Assert.Equal(11000m, due.TotalDue);

        var benefit = new AssignBenefitRequest(enrollment.EnrollmentId, "Percentage", 50m, null, new DateOnly(2026, 12, 1), null);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(clubDelegate, "/api/billing/benefits", benefit)).StatusCode);
        var created = await PostAsync(administrator, "/api/billing/benefits", benefit);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var mutation = (await created.Content.ReadFromJsonAsync<BenefitMutationResponse>(ct))!;
        Assert.Equal(5000m, mutation.CurrentFeeAdjustment!.NewAmount); Assert.Equal(500m, mutation.CurrentFeeAdjustment.NewLateCharge);
        var overlap = await PostAsync(administrator, "/api/billing/benefits", benefit with { Kind = "FixedAmount", Value = 1000m });
        Assert.Equal(HttpStatusCode.Conflict, overlap.StatusCode);
        Assert.Equal("benefit_overlap", (await overlap.Content.ReadFromJsonAsync<BenefitConflictResponse>(ct))!.Code);
        due = Assert.Single((await clubDelegate.GetFromJsonAsync<List<FeeAmountDueResponse>>("/api/billing/fees/amount-due", ct))!);
        Assert.Equal(5000m, due.Amount); Assert.Equal(500m, due.LateCharge); Assert.Equal(new DateOnly(2026, 12, 10), due.DueDate);
        Assert.Single((await clubDelegate.GetFromJsonAsync<List<FeeAdjustmentResponse>>($"/api/billing/fees/{due.Id}/adjustments", ct))!);

        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(clubDelegate, "/api/billing/scholarship-types", new CreateScholarshipTypeRequest("Mérito", "Percentage", 25m))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await PostAsync(administrator, "/api/billing/scholarship-types", new CreateScholarshipTypeRequest("Mérito", "Percentage", 25m))).StatusCode);
        Assert.Single((await clubDelegate.GetFromJsonAsync<List<ScholarshipTypeResponse>>("/api/billing/scholarship-types", ct))!);
        Assert.Single((await clubDelegate.GetFromJsonAsync<List<BenefitResponse>>("/api/billing/benefits", ct))!);
        Assert.Single((await super.GetFromJsonAsync<List<BenefitResponse>>($"/api/clubs/{club.Id}/disciplines/{discipline.Id}/billing/benefits", ct))!);
        Assert.Equal(HttpStatusCode.NotFound, (await super.GetAsync($"/api/clubs/{club.Id}/disciplines/{Guid.NewGuid()}/billing/benefits", ct)).StatusCode);
    }

    [Fact]
    [Trait("SPEC", "SPEC-005;SPEC-007")]
    [Trait("AC", "AC-005-01;AC-005-02;AC-007-03;AC-007-05")]
    public async Task OnlySuperadministratorManagesCommercialContracts()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreateFactory(new MutableTimeProvider(new DateTimeOffset(2026, 12, 15, 15, 0, 0, TimeSpan.Zero)));
        using var super = Client(factory); await LoginAsync(super, "admin@example.test", Password, null);
        var club = await CreateClubAsync(super, "Club Comercial", "club-comercial"); await CreateDelegateAsync(super, club.Id, "delegate-commercial@example.test");
        using var clubDelegate = Client(factory); await LoginAsync(clubDelegate, "delegate-commercial@example.test", Password, "club-comercial");
        var discipline = await CreateDisciplineAsync(clubDelegate, "Vóley", "voley");
        var request = new CreateCommercialContractRequest(discipline.Id, "Vóley independiente", new DateOnly(2026, 12, 1), new DateOnly(2027, 6, 30),
            new ContractConditionsDto(40m), new DateOnly(2027, 1, 1));
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(clubDelegate, $"/api/clubs/{club.Id}/commercial/contracts", request)).StatusCode);
        var created = await PostAsync(super, $"/api/clubs/{club.Id}/commercial/contracts", request);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var contract = (await created.Content.ReadFromJsonAsync<CommercialContractResponse>(ct))!;
        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync(super, $"/api/clubs/{club.Id}/commercial/contracts", request)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(super, $"/api/clubs/{club.Id}/commercial/contracts", request with { DisciplineId = Guid.NewGuid() })).StatusCode);
        var renewal = await PostAsync(super, $"/api/clubs/{club.Id}/commercial/contracts/{contract.Id}/renewals");
        Assert.Equal(HttpStatusCode.Created, renewal.StatusCode);
        var draft = (await renewal.Content.ReadFromJsonAsync<CommercialContractResponse>(ct))!.Versions.Single(x => x.Status == "Draft");
        Assert.Equal(new DateOnly(2027, 7, 1), draft.StartMonth); Assert.Equal(40m, draft.MinimumPercentage);
        var edited = await PutAsync(super, $"/api/clubs/{club.Id}/commercial/contracts/{contract.Id}/versions/{draft.Id}",
            new EditContractVersionRequest(new DateOnly(2027, 6, 1), null, new ContractConditionsDto(60m), draft.Version));
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        var overlapping = (await edited.Content.ReadFromJsonAsync<CommercialContractResponse>(ct))!.Versions.Single(x => x.Id == draft.Id);
        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync(super, $"/api/clubs/{club.Id}/commercial/contracts/{contract.Id}/versions/{draft.Id}/confirm",
            new ConfirmContractVersionRequest(overlapping.Version))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await clubDelegate.GetAsync($"/api/clubs/{club.Id}/commercial/contracts", ct)).StatusCode);
        Assert.Single((await super.GetFromJsonAsync<List<CommercialContractResponse>>($"/api/clubs/{club.Id}/commercial/contracts", ct))!);
        Assert.NotEmpty((await super.GetFromJsonAsync<List<ContractChangeResponse>>($"/api/clubs/{club.Id}/commercial/contracts/{contract.Id}/changes", ct))!);
    }

    [Fact]
    [Trait("SPEC", "SPEC-005;SPEC-006")]
    [Trait("AC", "AC-005-14;AC-005-15;AC-005-16;AC-005-17;AC-005-18;AC-005-19;AC-006-05")]
    public async Task SuspensionBlocksOperationAndRegularizationPublishesReviewedFees()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new MutableTimeProvider(new DateTimeOffset(2026, 12, 15, 15, 0, 0, TimeSpan.Zero));
        await using var factory = CreateFactory(clock); var scopes = factory.Services.GetRequiredService<IServiceScopeFactory>();
        using var super = Client(factory); await LoginAsync(super, "admin@example.test", Password, null);
        var club = await CreateClubAsync(super, "Club Suspensión", "club-suspension"); await CreateDelegateAsync(super, club.Id, "delegate-suspension@example.test");
        using var clubDelegate = Client(factory); await LoginAsync(clubDelegate, "delegate-suspension@example.test", Password, "club-suspension");
        var discipline = await CreateDisciplineAsync(clubDelegate, "Handball", "handball"); var other = await CreateDisciplineAsync(clubDelegate, "Tenis", "tenis");
        await CreateFirstAdminAsync(super, club.Id, discipline.Id, "handball-admin@example.test"); await CreateFirstAdminAsync(super, club.Id, other.Id, "tenis-admin@example.test");
        using var administrator = Client(factory); await LoginAsync(administrator, "handball-admin@example.test", Password, "club-suspension");
        using var otherAdministrator = Client(factory); await LoginAsync(otherAdministrator, "tenis-admin@example.test", Password, "club-suspension");
        var category = await CreateCategoryAsync(administrator, "Mayores");
        var first = await CreateEnrollmentAsync(administrator, new CreatePlayerEnrollmentRequest("55111222", "Primera", "Jugadora", category.Id, Email: "jugador55111222@example.test"));
        var second = await CreateEnrollmentAsync(administrator, new CreatePlayerEnrollmentRequest("55111333", "Segunda", "Jugadora", category.Id, Email: "jugador55111333@example.test"));
        Assert.Equal(HttpStatusCode.OK, (await PutAsync(administrator, "/api/billing/configuration", new UpdateBillingConfigurationRequest(3, 10, 0))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PutAsync(administrator, $"/api/billing/categories/{category.Id}/price", new UpdateCategoryPriceRequest(8000m))).StatusCode);
        await SetSportsTimestampsAsync(first.EnrollmentId, new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero), null, null);
        await SetSportsTimestampsAsync(second.EnrollmentId, new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero), null, null);
        var created = await PostAsync(super, $"/api/clubs/{club.Id}/commercial/contracts", new CreateCommercialContractRequest(discipline.Id, "Handball independiente",
            new DateOnly(2026, 12, 1), null, new ContractConditionsDto(10m), null));
        var contract = (await created.Content.ReadFromJsonAsync<CommercialContractResponse>(ct))!;

        // AC-005-14/15: la suspensión bloquea altas, generación y modificaciones; las consultas siguen y otras disciplinas no se afectan.
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(super, $"/api/clubs/{club.Id}/commercial/contracts/{contract.Id}/suspension", new SuspendResponsibleRequest("Deuda vencida"))).StatusCode);
        Assert.Equal((HttpStatusCode)423, (await PostAsync(administrator, "/api/sports/categories", new CreateSportsCategoryRequest("Nueva"))).StatusCode);
        Assert.Equal((HttpStatusCode)423, (await PutAsync(administrator, $"/api/billing/categories/{category.Id}/price", new UpdateCategoryPriceRequest(9000m))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await administrator.GetAsync("/api/billing/fees", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await PostAsync(otherAdministrator, "/api/sports/categories", new CreateSportsCategoryRequest("Libre"))).StatusCode);
        await Coordinator(scopes, new DateTimeOffset(2026, 12, 16, 6, 0, 0, TimeSpan.Zero)).ScanAsync(ct);
        Assert.Empty((await administrator.GetFromJsonAsync<List<FeeResponse>>("/api/billing/fees", ct))!);

        // AC-005-16/17/19: reactivación con regularización; la generación vigente continúa en paralelo y los borradores no son cobrables.
        clock.UtcNow = new DateTimeOffset(2027, 1, 20, 15, 0, 0, TimeSpan.Zero);
        var reactivated = await PostAsync(super, $"/api/clubs/{club.Id}/commercial/contracts/{contract.Id}/reactivation", new ReactivateResponsibleRequest(true));
        Assert.Equal([new DateOnly(2026, 12, 1)], (await reactivated.Content.ReadFromJsonAsync<SuspensionResponse>(ct))!.RegularizableMonths);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(clubDelegate, "/api/billing/regularizations", new { })).StatusCode);
        var prepared = await PostAsync(administrator, "/api/billing/regularizations", new { });
        Assert.True(prepared.StatusCode == HttpStatusCode.Created, await prepared.Content.ReadAsStringAsync(ct));
        var proposal = (await prepared.Content.ReadFromJsonAsync<FeeRegularizationResponse>(ct))!;
        Assert.Equal(2, proposal.Items.Count); Assert.All(proposal.Items, item => Assert.Equal(new DateOnly(2026, 12, 1), item.Period));
        await Coordinator(scopes, new DateTimeOffset(2027, 1, 20, 6, 0, 0, TimeSpan.Zero)).ScanAsync(ct);
        var fees = (await administrator.GetFromJsonAsync<List<FeeResponse>>("/api/billing/fees", ct))!;
        Assert.Equal(2, fees.Count); Assert.All(fees, fee => Assert.Equal(new DateOnly(2027, 1, 1), fee.Period));

        // AC-005-18: revisión (pago externo del período y vencimiento) y confirmación explícita sin duplicados.
        var excluded = proposal.Items.Single(x => x.EnrollmentId == first.EnrollmentId); var kept = proposal.Items.Single(x => x.EnrollmentId == second.EnrollmentId);
        Assert.Equal(HttpStatusCode.OK, (await PutAsync(administrator, $"/api/billing/regularizations/items/{excluded.Id}",
            new ReviewRegularizationItemRequest(excluded.DueDate, true, "Pagó en efectivo en diciembre", excluded.Version))).StatusCode);
        var reviewed = await PutAsync(administrator, $"/api/billing/regularizations/items/{kept.Id}", new ReviewRegularizationItemRequest(new DateOnly(2027, 2, 10), false, null, kept.Version));
        var confirmed = await PostAsync(administrator, $"/api/billing/regularizations/{proposal.Id}/confirm",
            new ConfirmRegularizationRequest((await reviewed.Content.ReadFromJsonAsync<FeeRegularizationResponse>(ct))!.Version));
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync(administrator, $"/api/billing/regularizations/{proposal.Id}/confirm", new ConfirmRegularizationRequest(99))).StatusCode);
        fees = (await administrator.GetFromJsonAsync<List<FeeResponse>>("/api/billing/fees", ct))!;
        Assert.Equal(3, fees.Count);
        var december = Assert.Single(fees, fee => fee.Period == new DateOnly(2026, 12, 1));
        Assert.Equal((second.EnrollmentId, new DateOnly(2027, 2, 10), 8000m), (december.EnrollmentId, december.DueDate, december.Amount));

        // AC-006-05: cada responsable consulta sólo sus liquidaciones.
        Assert.Empty((await administrator.GetFromJsonAsync<List<SettlementResponse>>("/api/commercial/settlements", ct))!);
        Assert.Equal(HttpStatusCode.Forbidden, (await administrator.GetAsync($"/api/clubs/{club.Id}/commercial/settlements", ct)).StatusCode);
    }

    private static BillingGenerationCoordinator Coordinator(IServiceScopeFactory scopes, DateTimeOffset utcNow) =>
        new(scopes, new MutableTimeProvider(utcNow), NullLogger<BillingGenerationCoordinator>.Instance);

    private async Task SetSportsTimestampsAsync(Guid enrollmentId, DateTimeOffset? createdAt, DateTimeOffset? changedAt, DateTimeOffset? inactivatedAt)
    {
        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString()); await connection.OpenAsync(TestContext.Current.CancellationToken);
        if (createdAt is not null) await Execute(connection, "UPDATE sports.enrollments SET \"CreatedAt\" = @value WHERE \"Id\" = @id", enrollmentId, createdAt.Value);
        if (changedAt is not null) await Execute(connection, "UPDATE sports.category_changes SET \"ChangedAt\" = @value WHERE \"EnrollmentId\" = @id", enrollmentId, changedAt.Value);
        if (inactivatedAt is not null) await Execute(connection, "UPDATE sports.enrollments SET \"InactivatedAt\" = @value WHERE \"Id\" = @id", enrollmentId, inactivatedAt.Value);
        static async Task Execute(NpgsqlConnection connection, string sql, Guid id, DateTimeOffset value)
        {
            await using var command = new NpgsqlCommand(sql, connection);
            command.Parameters.AddWithValue("id", id); command.Parameters.AddWithValue("value", value);
            Assert.Equal(1, await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
        }
    }

    private sealed class MutableTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = utcNow;
        public override DateTimeOffset GetUtcNow() => UtcNow;
    }

    [Fact]
    [Trait("ADR", "ADR-0007")]
    [Trait("AC", "AC-002-03;AC-002-06")]
    public async Task PostgreSqlRlsDeniesCrossClubAndCrossDisciplineAccess()
    {
        const string role = "tucuota_sports_test"; const string password = "integration-r3-role-only";
        await using (var admin = new NpgsqlConnection(_postgres.GetConnectionString()))
        {
            await admin.OpenAsync(TestContext.Current.CancellationToken);
            await using var command = admin.CreateCommand();
            command.CommandText = $$"""
                DO $body$ BEGIN IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{{role}}') THEN
                    CREATE ROLE {{role}} LOGIN PASSWORD '{{password}}' NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT;
                END IF; END $body$;
                GRANT USAGE ON SCHEMA sports TO {{role}};
                GRANT SELECT, INSERT ON sports.players, sports.player_profiles, sports.categories, sports.enrollments, sports.audit_events TO {{role}};
                """;
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }
        var builder = new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString()) { Username = role, Password = password };
        var clubA = Guid.NewGuid(); var clubB = Guid.NewGuid(); var disciplineA = Guid.NewGuid(); var disciplineB = Guid.NewGuid();
        await using var connection = new NpgsqlConnection(builder.ConnectionString); await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using (var transaction = await connection.BeginTransactionAsync(TestContext.Current.CancellationToken))
        {
            await SetScopeAsync(connection, transaction, clubA, disciplineA);
            await using var insert = new NpgsqlCommand("INSERT INTO sports.categories (\"Id\", \"ClubId\", \"DisciplineId\", \"Name\", \"IsActive\", \"CreatedAt\", \"UpdatedAt\") VALUES ($1,$2,$3,'A',true,CURRENT_TIMESTAMP,CURRENT_TIMESTAMP)", connection, transaction);
            insert.Parameters.AddWithValue(Guid.NewGuid()); insert.Parameters.AddWithValue(clubA); insert.Parameters.AddWithValue(disciplineA);
            await insert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken); await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }
        await using (var transaction = await connection.BeginTransactionAsync(TestContext.Current.CancellationToken))
        {
            await SetScopeAsync(connection, transaction, clubB, disciplineB);
            await using var count = new NpgsqlCommand("SELECT count(*) FROM sports.categories", connection, transaction);
            Assert.Equal(0L, (long)(await count.ExecuteScalarAsync(TestContext.Current.CancellationToken))!);
            await using var crossInsert = new NpgsqlCommand("INSERT INTO sports.categories (\"Id\", \"ClubId\", \"DisciplineId\", \"Name\", \"IsActive\", \"CreatedAt\", \"UpdatedAt\") VALUES ($1,$2,$3,'Cross',true,CURRENT_TIMESTAMP,CURRENT_TIMESTAMP)", connection, transaction);
            crossInsert.Parameters.AddWithValue(Guid.NewGuid()); crossInsert.Parameters.AddWithValue(clubA); crossInsert.Parameters.AddWithValue(disciplineA);
            await Assert.ThrowsAsync<PostgresException>(() => crossInsert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    [Trait("SPEC", "SPEC-002")]
    [Trait("AC", "AC-002-01;AC-002-02;AC-002-04;AC-002-07;AC-002-08;AC-002-13")]
    public async Task RegistryReusesGlobalPlayerWithoutSharingClubProfileAndDelegateRemainsReadOnly()
    {
        await using var factory = CreateFactory(); using var super = Client(factory); await LoginAsync(super, "admin@example.test", Password, null);
        var clubA = await CreateClubAsync(super, "Club A", "club-a"); var clubB = await CreateClubAsync(super, "Club B", "club-b");
        await CreateDelegateAsync(super, clubA.Id, "delegate-a@example.test"); await CreateDelegateAsync(super, clubB.Id, "delegate-b@example.test");
        using var delegateA = Client(factory); using var delegateB = Client(factory);
        await LoginAsync(delegateA, "delegate-a@example.test", Password, "club-a");
        await LoginAsync(delegateB, "delegate-b@example.test", Password, "club-b");
        var disciplineA = await CreateDisciplineAsync(delegateA, "Futsal", "futsal");
        var disciplineB = await CreateDisciplineAsync(delegateB, "Hockey", "hockey");
        await CreateFirstAdminAsync(super, clubA.Id, disciplineA.Id, "sports-a@example.test");
        await CreateFirstAdminAsync(super, clubB.Id, disciplineB.Id, "sports-b@example.test");
        using var adminA = Client(factory); using var adminB = Client(factory);
        await LoginAsync(adminA, "sports-a@example.test", Password, "club-a");
        await LoginAsync(adminB, "sports-b@example.test", Password, "club-b");

        var categoryA = await CreateCategoryAsync(adminA, "2012"); var categoryB = await CreateCategoryAsync(adminB, "Sub 14");
        var crossScopeToken = await TokenAsync(adminA);
        using (var crossScope = new HttpRequestMessage(HttpMethod.Post, "/api/sports/enrollments")
        { Content = JsonContent.Create(new CreatePlayerEnrollmentRequest("99888777", "Fuera", "Ámbito", categoryB.Id, Email: "jugador99888777@example.test")) })
        {
            crossScope.Headers.Add(crossScopeToken.HeaderName, crossScopeToken.Token);
            Assert.Equal(HttpStatusCode.NotFound, (await adminA.SendAsync(crossScope, TestContext.Current.CancellationToken)).StatusCode);
        }
        var enrollmentA = await CreateEnrollmentAsync(adminA, new CreatePlayerEnrollmentRequest(
            "12.345.678", "Ana", "Pérez", categoryA.Id, Email: "jugador12345678@example.test"));
        var enrollmentB = await CreateEnrollmentAsync(adminB, new CreatePlayerEnrollmentRequest(
            "12345678", "Ana B", "Pérez B", categoryB.Id, Phone: "+54 11 5555-5555", Email: "jugador12345678@example.test"));
        Assert.Equal(enrollmentA.PlayerId, enrollmentB.PlayerId);
        Assert.NotEqual(enrollmentA.ProfileId, enrollmentB.ProfileId);

        var duplicateToken = await TokenAsync(adminA);
        using var duplicate = new HttpRequestMessage(HttpMethod.Post, "/api/sports/enrollments")
        { Content = JsonContent.Create(new CreatePlayerEnrollmentRequest("12345678", "Ana", "Pérez", categoryA.Id, Email: "jugador12345678@example.test")) };
        duplicate.Headers.Add(duplicateToken.HeaderName, duplicateToken.Token);
        Assert.Equal(HttpStatusCode.Conflict, (await adminA.SendAsync(duplicate, TestContext.Current.CancellationToken)).StatusCode);

        var delegateResponse = await delegateA.GetAsync("/api/sports/enrollments", TestContext.Current.CancellationToken);
        var delegateBody = await delegateResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(delegateResponse.IsSuccessStatusCode, delegateBody);
        var visibleToDelegate = JsonSerializer.Deserialize<List<PlayerEnrollmentResponse>>(delegateBody, JsonSerializerOptions.Web);
        Assert.Single(visibleToDelegate!); Assert.Equal("Ana", visibleToDelegate![0].FirstName);
        var forbiddenToken = await TokenAsync(delegateA);
        using var forbidden = new HttpRequestMessage(HttpMethod.Post, "/api/sports/categories")
        { Content = JsonContent.Create(new CreateSportsCategoryRequest("No autorizada")) };
        forbidden.Headers.Add(forbiddenToken.HeaderName, forbiddenToken.Token);
        Assert.Equal(HttpStatusCode.Forbidden, (await delegateA.SendAsync(forbidden, TestContext.Current.CancellationToken)).StatusCode);

        await using var sports = CreateSportsDb();
        Assert.Equal(1, await sports.Players.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(2, await sports.PlayerProfiles.IgnoreQueryFilters().CountAsync(TestContext.Current.CancellationToken));
        // 2 categorías + 2 inscripciones + 2 vínculos del propio jugador como contacto del portal (CON-026).
        Assert.Equal(6, await sports.AuditEvents.IgnoreQueryFilters().CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(2, await sports.GuardianLinks.IgnoreQueryFilters().CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    [Trait("SPEC", "SPEC-002;SPEC-003;SPEC-016")]
    [Trait("AC", "AC-002-16;AC-003-19;AC-016-17")]
    public async Task ReactivationGeneratesCurrentFeeAndDeletionRequiresNoFees()
    {
        var ct = TestContext.Current.CancellationToken;
        var clock = new MutableTimeProvider(new DateTimeOffset(2026, 12, 2, 15, 0, 0, TimeSpan.Zero));
        await using var factory = CreateFactory(clock); using var super = Client(factory); await LoginAsync(super, "admin@example.test", Password, null);
        var club = await CreateClubAsync(super, "Club Bajas", "club-bajas"); await CreateDelegateAsync(super, club.Id, "delegate-bajas@example.test");
        using var clubDelegate = Client(factory); await LoginAsync(clubDelegate, "delegate-bajas@example.test", Password, "club-bajas");
        var discipline = await CreateDisciplineAsync(clubDelegate, "Vóley", "voley");
        await CreateFirstAdminAsync(super, club.Id, discipline.Id, "voley-bajas@example.test");
        using var admin = Client(factory); await LoginAsync(admin, "voley-bajas@example.test", Password, "club-bajas");
        var category = await CreateCategoryAsync(admin, "Mayores");
        Assert.Equal(HttpStatusCode.OK, (await PutAsync(admin, "/api/billing/configuration", new UpdateBillingConfigurationRequest(3, 10, 0))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PutAsync(admin, $"/api/billing/categories/{category.Id}/price", new UpdateCategoryPriceRequest(10000m))).StatusCode);
        var enrollment = await CreateEnrollmentAsync(admin, new CreatePlayerEnrollmentRequest("51222333", "Ana", "Baja", category.Id, Email: "ana.baja@example.test"));
        Assert.Equal(HttpStatusCode.NoContent, (await PutAsync(admin, $"/api/sports/enrollments/{enrollment.EnrollmentId}/status", new UpdateEnrollmentStatusRequest(false))).StatusCode);

        // La generación de diciembre corre con la inscripción inactiva: no hay cuota.
        var scopes = factory.Services.GetRequiredService<IServiceScopeFactory>();
        await Coordinator(scopes, new DateTimeOffset(2026, 12, 3, 6, 0, 0, TimeSpan.Zero)).ScanAsync(ct);
        Assert.Empty((await admin.GetFromJsonAsync<List<FeeResponse>>("/api/billing/fees", ct))!);

        // AC-003-19: al reactivarla en diciembre se genera la cuota de diciembre, una sola vez.
        clock.UtcNow = new DateTimeOffset(2026, 12, 5, 15, 0, 0, TimeSpan.Zero);
        Assert.Equal(HttpStatusCode.NoContent, (await PutAsync(admin, $"/api/sports/enrollments/{enrollment.EnrollmentId}/status", new UpdateEnrollmentStatusRequest(true))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PutAsync(admin, $"/api/sports/enrollments/{enrollment.EnrollmentId}/status", new UpdateEnrollmentStatusRequest(false))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PutAsync(admin, $"/api/sports/enrollments/{enrollment.EnrollmentId}/status", new UpdateEnrollmentStatusRequest(true))).StatusCode);
        var fee = Assert.Single((await admin.GetFromJsonAsync<List<FeeResponse>>("/api/billing/fees", ct))!);
        Assert.Equal(new DateOnly(2026, 12, 1), fee.Period); Assert.Equal(10000m, fee.Amount); Assert.Equal(enrollment.EnrollmentId, fee.EnrollmentId);

        // AC-016-17: editar el nombre conserva el vínculo; cambiar el correo lo reemplaza.
        var own = Assert.Single((await admin.GetFromJsonAsync<List<GuardianLinkResponse>>("/api/sports/guardian-links", ct))!);
        var renamed = (await (await PutAsync(admin, $"/api/sports/guardian-links/{own.Id}", new UpdateGuardianLinkRequest("Ana B.", "ana.baja@example.test"))).Content.ReadFromJsonAsync<GuardianLinkResponse>(ct))!;
        Assert.Equal(own.Id, renamed.Id); Assert.Equal("Ana B.", renamed.GuardianFullName);
        var replaced = (await (await PutAsync(admin, $"/api/sports/guardian-links/{own.Id}", new UpdateGuardianLinkRequest("Mamá de Ana", "mama.ana@example.test"))).Content.ReadFromJsonAsync<GuardianLinkResponse>(ct))!;
        Assert.NotEqual(own.Id, replaced.Id); Assert.Equal("mama.ana@example.test", replaced.GuardianEmail);
        var links = (await admin.GetFromJsonAsync<List<GuardianLinkResponse>>("/api/sports/guardian-links", ct))!;
        Assert.Single(links, x => x.RevokedAt is null); Assert.Single(links, x => x.RevokedAt is not null);

        // AC-002-16: con cuotas no se elimina (se ofrece inactivar); sin cuotas sí, y volver a inscribirlo lo recupera.
        async Task<HttpStatusCode> DeleteAsync(Guid enrollmentId)
        {
            using var delete = new HttpRequestMessage(HttpMethod.Delete, $"/api/sports/enrollments/{enrollmentId}");
            var token = await TokenAsync(admin); delete.Headers.Add(token.HeaderName, token.Token);
            return (await admin.SendAsync(delete, ct)).StatusCode;
        }
        Assert.Equal(HttpStatusCode.Conflict, await DeleteAsync(enrollment.EnrollmentId));
        var fresh = await CreateEnrollmentAsync(admin, new CreatePlayerEnrollmentRequest("51444555", "Beto", "Nuevo", category.Id, Email: "beto.nuevo@example.test"));
        Assert.Equal(HttpStatusCode.NoContent, await DeleteAsync(fresh.EnrollmentId));
        Assert.DoesNotContain((await admin.GetFromJsonAsync<List<PlayerEnrollmentResponse>>("/api/sports/enrollments", ct))!, x => x.EnrollmentId == fresh.EnrollmentId);
        Assert.DoesNotContain((await admin.GetFromJsonAsync<List<GuardianLinkResponse>>("/api/sports/guardian-links", ct))!, x => x.EnrollmentId == fresh.EnrollmentId);
        Assert.Equal(HttpStatusCode.NotFound, (await PutAsync(admin, $"/api/sports/enrollments/{fresh.EnrollmentId}/status", new UpdateEnrollmentStatusRequest(true))).StatusCode);
        Assert.Single((await admin.GetFromJsonAsync<List<FeeResponse>>("/api/billing/fees", ct))!);
        var restored = await CreateEnrollmentAsync(admin, new CreatePlayerEnrollmentRequest("51444555", "Beto", "Nuevo", category.Id, Email: "beto.nuevo@example.test"));
        Assert.Equal(fresh.EnrollmentId, restored.EnrollmentId);
    }

    [Fact]
    [Trait("SPEC", "SPEC-002;SPEC-016")]
    [Trait("AC", "AC-002-14;AC-002-15")]
    public async Task EnrollmentCreatesGuardiansAtomicallyAndRequiresPlayerEmailWithoutThem()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreateFactory(); using var super = Client(factory); await LoginAsync(super, "admin@example.test", Password, null);
        var club = await CreateClubAsync(super, "Club Altas", "club-altas"); await CreateDelegateAsync(super, club.Id, "delegate-altas@example.test");
        using var clubDelegate = Client(factory); await LoginAsync(clubDelegate, "delegate-altas@example.test", Password, "club-altas");
        var discipline = await CreateDisciplineAsync(clubDelegate, "Básquet", "basquet");
        await CreateFirstAdminAsync(super, club.Id, discipline.Id, "basquet-altas@example.test");
        using var admin = Client(factory); await LoginAsync(admin, "basquet-altas@example.test", Password, "club-altas");
        var category = await CreateCategoryAsync(admin, "U13");

        // AC-002-15: sin responsables, el correo del jugador es obligatorio.
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(admin, "/api/sports/enrollments",
            new CreatePlayerEnrollmentRequest("50111222", "Sin", "Contacto", category.Id))).StatusCode);
        // AC-002-14: un responsable inválido no deja nada creado.
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(admin, "/api/sports/enrollments",
            new CreatePlayerEnrollmentRequest("50111222", "Sin", "Contacto", category.Id, Guardians: [new EnrollmentGuardianRequest("Mamá", "no-es-correo")]))).StatusCode);
        Assert.Empty((await admin.GetFromJsonAsync<List<PlayerEnrollmentResponse>>("/api/sports/enrollments", ct))!);

        var withGuardians = await CreateEnrollmentAsync(admin, new CreatePlayerEnrollmentRequest("50111222", "Con", "Responsables", category.Id,
            Guardians: [new EnrollmentGuardianRequest("Mamá Responsable", "mama@example.test"), new EnrollmentGuardianRequest("Papá Responsable", "papa@example.test")]));
        var ownContact = await CreateEnrollmentAsync(admin, new CreatePlayerEnrollmentRequest("50333444", "Jugadora", "Mayor", category.Id, Email: "jugadora@example.test"));
        var links = (await admin.GetFromJsonAsync<List<GuardianLinkResponse>>("/api/sports/guardian-links", ct))!;
        Assert.Equal(2, links.Count(x => x.EnrollmentId == withGuardians.EnrollmentId));
        var own = Assert.Single(links, x => x.EnrollmentId == ownContact.EnrollmentId);
        Assert.Equal("jugadora@example.test", own.GuardianEmail); Assert.Equal("Jugadora Mayor", own.GuardianFullName);

        // CON-027: se puede eliminar (revocar) incluso el último vínculo; queda el registro.
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(admin, $"/api/sports/guardian-links/{own.Id}/revoke", new RevokeGuardianLinkRequest("Eliminado por el administrador"))).StatusCode);
    }

    [Fact]
    [Trait("SPEC", "SPEC-002")]
    [Trait("AC", "AC-002-03;AC-002-05;AC-002-06;AC-002-09;AC-002-10;AC-002-11;AC-002-12;AC-002-13;AC-033-08;AC-033-09;AC-033-10;AC-033-11;AC-033-12;AC-033-13;AC-033-14")]
    public async Task DisciplineLifecyclePreservesIndependentEnrollmentAndCategoryHistory()
    {
        await using var factory = CreateFactory(); using var super = Client(factory); await LoginAsync(super, "admin@example.test", Password, null);
        var club = await CreateClubAsync(super, "Club Lifecycle", "club-lifecycle"); await CreateDelegateAsync(super, club.Id, "delegate-lifecycle@example.test");
        using var clubDelegate = Client(factory); await LoginAsync(clubDelegate, "delegate-lifecycle@example.test", Password, "club-lifecycle");
        var futsal = await CreateDisciplineAsync(clubDelegate, "Futsal", "futsal"); var hockey = await CreateDisciplineAsync(clubDelegate, "Hockey", "hockey");
        await CreateFirstAdminAsync(super, club.Id, futsal.Id, "futsal-lifecycle@example.test"); await CreateFirstAdminAsync(super, club.Id, hockey.Id, "hockey-lifecycle@example.test");
        using var futsalAdmin = Client(factory); using var hockeyAdmin = Client(factory);
        await LoginAsync(futsalAdmin, "futsal-lifecycle@example.test", Password, "club-lifecycle"); await LoginAsync(hockeyAdmin, "hockey-lifecycle@example.test", Password, "club-lifecycle");
        var sub12 = await CreateCategoryAsync(futsalAdmin, "Sub 12"); var sub14 = await CreateCategoryAsync(futsalAdmin, "Sub 14"); var hockeyCategory = await CreateCategoryAsync(hockeyAdmin, "Hockey 2012");
        var futsalEnrollment = await CreateEnrollmentAsync(futsalAdmin, new CreatePlayerEnrollmentRequest("33444555", "Lara", "Gómez", sub12.Id, Email: "jugador33444555@example.test"));
        var hockeyEnrollment = await CreateEnrollmentAsync(hockeyAdmin, new CreatePlayerEnrollmentRequest("33444555", "Lara", "Gómez", hockeyCategory.Id, Email: "jugador33444555@example.test"));
        Assert.Equal(futsalEnrollment.ProfileId, hockeyEnrollment.ProfileId);

        // CON-026: no hay participaciones ocasionales; el jugador queda en su única categoría.
        Assert.Equal(HttpStatusCode.NotFound, (await futsalAdmin.GetAsync(
            $"/api/sports/occasional-participations?enrollmentId={futsalEnrollment.EnrollmentId}", TestContext.Current.CancellationToken)).StatusCode);
        var enrollmentAfterCreation = await futsalAdmin.GetFromJsonAsync<List<PlayerEnrollmentResponse>>("/api/sports/enrollments", TestContext.Current.CancellationToken);
        Assert.Equal(sub12.Id, Assert.Single(enrollmentAfterCreation!).CategoryId);

        var workbook = CreateXlsx([
            ["DNI", "Nombre", "Apellido", "Categoria"],
            ["33444555", "Lara", "Gómez", "Sub 12"],
            ["44555666", "Mora", "Díaz", "Sub 14"],
            ["55666777", "Uno", "Repetido", "Sub 12"],
            ["55666777", "Dos", "Repetido", "Sub 14"],
            ["66777888", "Categoría", "Inválida", "Hockey 2012"]]);
        var preview = await PreviewImportAsync(futsalAdmin, workbook, "jugadores.xlsx");
        Assert.Equal(5, preview.TotalRows); Assert.Equal(1, preview.ValidRows); Assert.Equal(3, preview.DuplicateRows); Assert.Equal(1, preview.ErrorRows);
        Assert.Contains(preview.Rows, row => row.ErrorCode == "enrollment_already_exists");
        Assert.Contains(preview.Rows, row => row.ErrorCode == "duplicate_dni_in_file");
        Assert.Contains(preview.Rows, row => row.ErrorCode == "category_not_found_or_ambiguous");
        var repeatedPreview = await PreviewImportAsync(futsalAdmin, workbook, "renombrado.xlsx", HttpStatusCode.OK);
        Assert.Equal(preview.Id, repeatedPreview.Id);
        var delegatedBatches = await clubDelegate.GetFromJsonAsync<List<SportsImportBatchResponse>>("/api/sports/imports", TestContext.Current.CancellationToken);
        Assert.Contains(delegatedBatches!, batch => batch.Id == preview.Id);
        var otherDisciplineBatches = await hockeyAdmin.GetFromJsonAsync<List<SportsImportBatchResponse>>("/api/sports/imports", TestContext.Current.CancellationToken);
        Assert.Empty(otherDisciplineBatches!);
        Assert.Equal(HttpStatusCode.Forbidden, (await PreviewImportResponseAsync(clubDelegate, workbook, "delegado.xlsx")).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync(futsalAdmin, $"/api/sports/imports/{preview.Id}/confirm")).StatusCode);
        var errorRow = Assert.Single(preview.Rows, row => row.Classification == "error");
        var exclusion = await PutAsync(futsalAdmin, $"/api/sports/imports/{preview.Id}/rows/{errorRow.RowNumber}/exclusion",
            new UpdateSportsImportRowExclusionRequest(true));
        Assert.Equal(HttpStatusCode.OK, exclusion.StatusCode);
        Assert.True(Assert.Single((await exclusion.Content.ReadFromJsonAsync<SportsImportBatchResponse>(TestContext.Current.CancellationToken))!.Rows,
            row => row.RowNumber == errorRow.RowNumber).IsExcluded);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(clubDelegate, $"/api/sports/imports/{preview.Id}/confirm")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(hockeyAdmin, $"/api/sports/imports/{preview.Id}/confirm")).StatusCode);

        var confirmedResponse = await PostAsync(futsalAdmin, $"/api/sports/imports/{preview.Id}/confirm");
        Assert.Equal(HttpStatusCode.OK, confirmedResponse.StatusCode);
        var confirmed = (await confirmedResponse.Content.ReadFromJsonAsync<SportsImportBatchResponse>(TestContext.Current.CancellationToken))!;
        Assert.Equal("confirmed", confirmed.Status); Assert.Equal(1, confirmed.ImportedRows); Assert.NotNull(confirmed.ConfirmedAt);
        var repeatedConfirmation = await PostAsync(futsalAdmin, $"/api/sports/imports/{preview.Id}/confirm");
        Assert.Equal(HttpStatusCode.OK, repeatedConfirmation.StatusCode);
        Assert.Equal(confirmed.Id, (await repeatedConfirmation.Content.ReadFromJsonAsync<SportsImportBatchResponse>(TestContext.Current.CancellationToken))!.Id);
        Assert.Equal(HttpStatusCode.Conflict, (await PutAsync(futsalAdmin,
            $"/api/sports/imports/{preview.Id}/rows/{errorRow.RowNumber}/exclusion", new UpdateSportsImportRowExclusionRequest(false))).StatusCode);
        var importedEnrollments = await futsalAdmin.GetFromJsonAsync<List<PlayerEnrollmentResponse>>("/api/sports/enrollments", TestContext.Current.CancellationToken);
        Assert.Equal(2, importedEnrollments!.Count); Assert.Single(importedEnrollments, item => item.Dni == "44555666");

        Assert.Equal(HttpStatusCode.NoContent, (await PutAsync(futsalAdmin, $"/api/sports/profiles/{futsalEnrollment.ProfileId}", new UpdatePlayerProfileRequest("Lara", "Gómez Editada"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PutAsync(futsalAdmin, $"/api/sports/enrollments/{futsalEnrollment.EnrollmentId}/category", new ChangeEnrollmentCategoryRequest(sub14.Id))).StatusCode);
        var history = await futsalAdmin.GetFromJsonAsync<List<CategoryChangeResponse>>($"/api/sports/enrollments/{futsalEnrollment.EnrollmentId}/category-history", TestContext.Current.CancellationToken);
        var change = Assert.Single(history!); Assert.Equal(sub12.Id, change.PreviousCategoryId); Assert.Equal(sub14.Id, change.NewCategoryId);
        Assert.Equal(HttpStatusCode.NoContent, (await PutAsync(futsalAdmin, $"/api/sports/enrollments/{futsalEnrollment.EnrollmentId}/status", new UpdateEnrollmentStatusRequest(false))).StatusCode);
        var hockeyVisible = await hockeyAdmin.GetFromJsonAsync<List<PlayerEnrollmentResponse>>("/api/sports/enrollments", TestContext.Current.CancellationToken);
        Assert.True(Assert.Single(hockeyVisible!).IsActive);

        Assert.Equal(HttpStatusCode.OK, (await PutAsync(futsalAdmin, $"/api/sports/categories/{sub12.Id}/status", new UpdateSportsCategoryStatusRequest(false))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PutAsync(futsalAdmin, $"/api/sports/enrollments/{futsalEnrollment.EnrollmentId}/category", new ChangeEnrollmentCategoryRequest(sub12.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PutAsync(clubDelegate, $"/api/sports/enrollments/{futsalEnrollment.EnrollmentId}/status", new UpdateEnrollmentStatusRequest(true))).StatusCode);
    }

    private WebApplicationFactory<Program> CreateFactory(TimeProvider? clock = null) => new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
    {
        if (clock is not null) builder.ConfigureTestServices(services => services.AddSingleton(new BillingClock(clock)));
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
    private static async Task<HttpResponseMessage> PostAsync<T>(HttpClient client, string path, T body)
    {
        var token = await TokenAsync(client); using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add(token.HeaderName, token.Token); return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }
    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string path)
    {
        var token = await TokenAsync(client); using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add(token.HeaderName, token.Token); return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }
    private static async Task<SportsImportBatchResponse> PreviewImportAsync(HttpClient client, byte[] workbook, string fileName,
        HttpStatusCode expected = HttpStatusCode.Created)
    {
        using var response = await PreviewImportResponseAsync(client, workbook, fileName); Assert.Equal(expected, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SportsImportBatchResponse>(TestContext.Current.CancellationToken))!;
    }
    private static async Task<HttpResponseMessage> PreviewImportResponseAsync(HttpClient client, byte[] workbook, string fileName)
    {
        var token = await TokenAsync(client); using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(workbook); file.Headers.ContentType = new("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"); content.Add(file, "file", fileName);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/sports/imports/preview") { Content = content };
        request.Headers.Add(token.HeaderName, token.Token); return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }
    private static byte[] CreateXlsx(IReadOnlyList<string[]> rows)
    {
        using var memory = new MemoryStream(); using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, true))
        {
            WriteZip(archive, "[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/></Types>");
            WriteZip(archive, "_rels/.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            WriteZip(archive, "xl/workbook.xml", "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"Jugadores\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            WriteZip(archive, "xl/_rels/workbook.xml.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/></Relationships>");
            var xmlRows = string.Concat(rows.Select((row, rowIndex) => $"<row r=\"{rowIndex + 1}\">{string.Concat(row.Select((value, columnIndex) => $"<c r=\"{ColumnName(columnIndex)}{rowIndex + 1}\" t=\"inlineStr\"><is><t>{SecurityElement.Escape(value)}</t></is></c>"))}</row>"));
            WriteZip(archive, "xl/worksheets/sheet1.xml", $"<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>{xmlRows}</sheetData></worksheet>");
        }
        return memory.ToArray();
    }
    private static void WriteZip(ZipArchive archive, string name, string value) { using var writer = new StreamWriter(archive.CreateEntry(name).Open()); writer.Write(value); }
    private static string ColumnName(int index) { var result = string.Empty; for (var value = index + 1; value > 0; value = (value - 1) / 26) result = (char)('A' + (value - 1) % 26) + result; return result; }
    private static async Task<AntiforgeryTokenResponse> TokenAsync(HttpClient client) => (await client.GetFromJsonAsync<AntiforgeryTokenResponse>("/api/auth/antiforgery"))!;
    private AccessDbContext CreateAccessDb() => new(new DbContextOptionsBuilder<AccessDbContext>().UseNpgsql(_postgres.GetConnectionString(),
        npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", "access")).Options, TenantContext.Global());
    private SportsDbContext CreateSportsDb() => new(new DbContextOptionsBuilder<SportsDbContext>().UseNpgsql(_postgres.GetConnectionString(),
        npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", "sports")).Options, TenantContext.Global());
    private static async Task SetScopeAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid clubId, Guid disciplineId)
    {
        await using var command = new NpgsqlCommand("SELECT set_config('app.club_id', $1, true), set_config('app.discipline_id', $2, true)", connection, transaction);
        command.Parameters.AddWithValue(clubId.ToString()); command.Parameters.AddWithValue(disciplineId.ToString());
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }
}
