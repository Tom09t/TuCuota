using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;
using TuCuota.Api.Contracts;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Access.Persistence;
using TuCuota.Modules.Sports.Persistence;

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
        { Content = JsonContent.Create(new CreatePlayerEnrollmentRequest("99888777", "Fuera", "Ámbito", categoryB.Id)) })
        {
            crossScope.Headers.Add(crossScopeToken.HeaderName, crossScopeToken.Token);
            Assert.Equal(HttpStatusCode.NotFound, (await adminA.SendAsync(crossScope, TestContext.Current.CancellationToken)).StatusCode);
        }
        var enrollmentA = await CreateEnrollmentAsync(adminA, new CreatePlayerEnrollmentRequest(
            "12.345.678", "Ana", "Pérez", categoryA.Id));
        var enrollmentB = await CreateEnrollmentAsync(adminB, new CreatePlayerEnrollmentRequest(
            "12345678", "Ana B", "Pérez B", categoryB.Id, Phone: "+54 11 5555-5555"));
        Assert.Equal(enrollmentA.PlayerId, enrollmentB.PlayerId);
        Assert.NotEqual(enrollmentA.ProfileId, enrollmentB.ProfileId);

        var duplicateToken = await TokenAsync(adminA);
        using var duplicate = new HttpRequestMessage(HttpMethod.Post, "/api/sports/enrollments")
        { Content = JsonContent.Create(new CreatePlayerEnrollmentRequest("12345678", "Ana", "Pérez", categoryA.Id)) };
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
        Assert.Equal(4, await sports.AuditEvents.IgnoreQueryFilters().CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    [Trait("SPEC", "SPEC-002")]
    [Trait("AC", "AC-002-05;AC-002-06;AC-002-09;AC-002-10;AC-002-11;AC-002-12;AC-002-13")]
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
        var futsalEnrollment = await CreateEnrollmentAsync(futsalAdmin, new CreatePlayerEnrollmentRequest("33444555", "Lara", "Gómez", sub12.Id));
        var hockeyEnrollment = await CreateEnrollmentAsync(hockeyAdmin, new CreatePlayerEnrollmentRequest("33444555", "Lara", "Gómez", hockeyCategory.Id));
        Assert.Equal(futsalEnrollment.ProfileId, hockeyEnrollment.ProfileId);

        var participationResponse = await PostAsync(futsalAdmin, $"/api/sports/enrollments/{futsalEnrollment.EnrollmentId}/occasional-participations",
            new CreateOccasionalParticipationRequest(sub14.Id, new DateOnly(2026, 12, 1)));
        Assert.Equal(HttpStatusCode.Created, participationResponse.StatusCode);
        var participations = await futsalAdmin.GetFromJsonAsync<List<OccasionalParticipationResponse>>(
            $"/api/sports/occasional-participations?enrollmentId={futsalEnrollment.EnrollmentId}", TestContext.Current.CancellationToken);
        Assert.Equal(sub14.Id, Assert.Single(participations!).CategoryId);
        var enrollmentAfterParticipation = await futsalAdmin.GetFromJsonAsync<List<PlayerEnrollmentResponse>>("/api/sports/enrollments", TestContext.Current.CancellationToken);
        Assert.Equal(sub12.Id, Assert.Single(enrollmentAfterParticipation!).CategoryId);
        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync(futsalAdmin, $"/api/sports/enrollments/{futsalEnrollment.EnrollmentId}/occasional-participations",
            new CreateOccasionalParticipationRequest(sub12.Id, new DateOnly(2026, 12, 2)))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(futsalAdmin, $"/api/sports/enrollments/{futsalEnrollment.EnrollmentId}/occasional-participations",
            new CreateOccasionalParticipationRequest(hockeyCategory.Id, new DateOnly(2026, 12, 2)))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(clubDelegate, $"/api/sports/enrollments/{futsalEnrollment.EnrollmentId}/occasional-participations",
            new CreateOccasionalParticipationRequest(sub14.Id, new DateOnly(2026, 12, 2)))).StatusCode);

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
        { Content = JsonContent.Create(new LoginRequest(email, password, clubSlug)) };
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
