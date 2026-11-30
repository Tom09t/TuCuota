using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using TuCuota.Api.Contracts;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Access.Persistence;

namespace TuCuota.IntegrationTests;

public sealed class ClubBootstrapTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18.7-alpine")
        .WithDatabase("tucuota_r2").WithUsername("postgres").WithPassword("integration-admin-only").Build();

    public async ValueTask InitializeAsync() { await _postgres.StartAsync(); await using var db = CreateDbContext(); await db.Database.MigrateAsync(); }
    public async ValueTask DisposeAsync() => await _postgres.DisposeAsync();

    [Fact]
    [Trait("SPEC", "SPEC-001")]
    [Trait("AC", "AC-001-01")]
    public async Task SuperadministratorCreatesAndListsAClubWithAudit()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        await LoginAsync(client);
        var token = await GetTokenAsync(client);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/clubs") { Content = JsonContent.Create(new CreateClubRequest("Obras Mendoza", "obras-mendoza")) };
        request.Headers.Add(token.HeaderName, token.Token);
        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var clubs = await client.GetFromJsonAsync<List<ClubResponse>>("/api/clubs", TestContext.Current.CancellationToken);
        var clubList = Assert.IsType<List<ClubResponse>>(clubs);
        Assert.Single(clubList); Assert.Equal("obras-mendoza", clubList[0].Slug);
        await using var db = CreateDbContext();
        Assert.Equal(1, await db.FunctionalAuditEvents.IgnoreQueryFilters().CountAsync(audit => audit.Action == "club.created", TestContext.Current.CancellationToken));
    }

    [Fact]
    [Trait("AC", "AC-001-02")]
    [Trait("AC", "AC-001-12")]
    public async Task AnonymousMissingAntiforgeryAndDuplicateSlugAreRejected()
    {
        await using var factory = CreateFactory();
        using var anonymous = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/clubs", TestContext.Current.CancellationToken)).StatusCode);
        await LoginAsync(anonymous);
        Assert.Equal(HttpStatusCode.BadRequest, (await anonymous.PostAsJsonAsync("/api/clubs", new CreateClubRequest("Club A", "club-a"), TestContext.Current.CancellationToken)).StatusCode);
        var token = await GetTokenAsync(anonymous);
        Assert.Equal(HttpStatusCode.Created, (await PostClubAsync(anonymous, token, "Club A", "club-a")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PostClubAsync(anonymous, token, "Club B", "club-a")).StatusCode);
    }

    [Fact]
    [Trait("ADR", "ADR-0009")]
    public async Task RevokedServerSessionInvalidatesTheCookieImmediately()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        await LoginAsync(client);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/session", TestContext.Current.CancellationToken)).StatusCode);
        await using (var db = CreateDbContext())
        {
            var session = await db.AdministrativeSessions.SingleAsync(TestContext.Current.CancellationToken);
            session.RevokedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/session", TestContext.Current.CancellationToken)).StatusCode);
    }

    private WebApplicationFactory<Program> CreateFactory() => new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
    {
        builder.UseSetting("ConnectionStrings:PostgreSql", _postgres.GetConnectionString());
        builder.UseSetting("TuCuota:DevelopmentAdministrator:Email", "admin@example.test");
        builder.UseSetting("TuCuota:DevelopmentAdministrator:Password", "Integration-only-Password-42!");
        builder.UseSetting("TuCuota:ApplyDevelopmentMigrations", "true");
        builder.UseEnvironment("Development");
    });
    private static async Task LoginAsync(HttpClient client)
    {
        var token = await GetTokenAsync(client);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/session") { Content = JsonContent.Create(new LoginRequest("admin@example.test", "Integration-only-Password-42!")) };
        request.Headers.Add(token.HeaderName, token.Token);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(request, TestContext.Current.CancellationToken)).StatusCode);
    }
    private static async Task<AntiforgeryTokenResponse> GetTokenAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<AntiforgeryTokenResponse>("/api/auth/antiforgery"))!;
    private static Task<HttpResponseMessage> PostClubAsync(HttpClient client, AntiforgeryTokenResponse token, string name, string slug)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/clubs") { Content = JsonContent.Create(new CreateClubRequest(name, slug)) };
        request.Headers.Add(token.HeaderName, token.Token); return client.SendAsync(request);
    }
    private AccessDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AccessDbContext>().UseNpgsql(_postgres.GetConnectionString(), npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", "access")).Options;
        return new AccessDbContext(options, TenantContext.ForClub(Guid.Parse("11111111-1111-1111-1111-111111111111")));
    }
}
