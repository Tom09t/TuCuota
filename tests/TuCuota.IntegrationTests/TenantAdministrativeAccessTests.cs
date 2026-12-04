using System.Text;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using TuCuota.Api.Contracts;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Access.Persistence;

namespace TuCuota.IntegrationTests;

public sealed class TenantAdministrativeAccessTests : IAsyncLifetime
{
    private const string Password = "Integration-only-Delegate-42!";
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18.7-alpine")
        .WithDatabase("tucuota_tenant_access").WithUsername("postgres").WithPassword("integration-admin-only").Build();

    public async ValueTask InitializeAsync() { await _postgres.StartAsync(); await using var db = CreateDbContext(); await db.Database.MigrateAsync(); }
    public async ValueTask DisposeAsync() => await _postgres.DisposeAsync();

    [Fact]
    [Trait("SPEC", "SPEC-001")]
    [Trait("AC", "AC-001-02")]
    [Trait("AC", "AC-001-07")]
    [Trait("AC", "AC-001-12")]
    [Trait("AC", "AC-001-13")]
    public async Task SameEmailCreatesIndependentAccountsAndEachSessionOnlyReadsItsClub()
    {
        await using var factory = CreateFactory();
        using var super = CreateClient(factory);
        await LoginAsync(super, "admin@example.test", "Integration-only-Password-42!", null);
        var clubA = await CreateClubAsync(super, "Club A", "club-a");
        var clubB = await CreateClubAsync(super, "Club B", "club-b");
        await CreateDelegateAsync(super, clubA.Id, "delegate@example.test");
        await CreateDelegateAsync(super, clubB.Id, "delegate@example.test");

        using var clientA = CreateClient(factory);
        using var clientB = CreateClient(factory);
        // Ingreso sin club: con la contraseña correcta, el mismo correo recibe la lista de clubes para elegir.
        var choices = await SendLoginForSessionAsync(clientA, new LoginRequest("delegate@example.test", Password));
        Assert.False(choices.Authenticated);
        Assert.Equal(new[] { clubA.Id, clubB.Id }.Order(), choices.Choices!.Select(item => item.ClubId!.Value).Order());
        Assert.All(choices.Choices!, item => Assert.Equal("Delegate", item.Role));
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendLoginForStatusAsync(clientA, new LoginRequest("delegate@example.test", "wrong-password-123"))));
        var sessionA = await SendLoginForSessionAsync(clientA, new LoginRequest("delegate@example.test", Password, clubA.Id));
        Assert.True(sessionA.Authenticated); Assert.Equal(clubA.Id, sessionA.ClubId);
        Assert.True((await SendLoginForSessionAsync(clientB, new LoginRequest("delegate@example.test", Password, clubB.Id))).Authenticated);

        var delegatesA = await clientA.GetFromJsonAsync<List<AdministrativeAccountResponse>>("/api/tenant/delegates", TestContext.Current.CancellationToken);
        var delegatesB = await clientB.GetFromJsonAsync<List<AdministrativeAccountResponse>>("/api/tenant/delegates", TestContext.Current.CancellationToken);
        Assert.Single(delegatesA!); Assert.Equal(clubA.Id, delegatesA![0].ClubId);
        Assert.Single(delegatesB!); Assert.Equal(clubB.Id, delegatesB![0].ClubId);
        Assert.NotEqual(delegatesA[0].Id, delegatesB[0].Id);
        Assert.Equal(HttpStatusCode.Forbidden, (await clientA.GetAsync("/api/clubs", TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    [Trait("SPEC", "SPEC-001")]
    [Trait("AC", "AC-001-13")]
    [Trait("AC", "AC-001-14")]
    public async Task ClubIsCreatedWithDisciplinesAndSeparateClubAndDisciplineAdministrators()
    {
        await using var factory = CreateFactory(); using var super = CreateClient(factory);
        await LoginAsync(super, "admin@example.test", "Integration-only-Password-42!", null);
        var token = await GetTokenAsync(super);
        using (var invalid = new HttpRequestMessage(HttpMethod.Post, "/api/clubs") { Content = JsonContent.Create(new CreateClubRequest("Club Repetido", "club-repetido",
            new CreateFirstDelegateRequest("same@example.test", Password),
            [new CreateClubDisciplineRequest("Fútbol", "futbol", new CreateFirstDisciplineAdministratorRequest("same@example.test", Password))])) })
        {
            invalid.Headers.Add(token.HeaderName, token.Token);
            Assert.Equal(HttpStatusCode.Conflict, (await super.SendAsync(invalid, TestContext.Current.CancellationToken)).StatusCode);
        }
        Assert.DoesNotContain(await super.GetFromJsonAsync<List<ClubResponse>>("/api/clubs", TestContext.Current.CancellationToken) ?? [],
            item => item.Slug == "club-repetido");

        token = await GetTokenAsync(super);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/clubs") { Content = JsonContent.Create(new CreateClubRequest("Club Completo", "club-completo",
            new CreateFirstDelegateRequest("club-admin@example.test", Password),
            [new CreateClubDisciplineRequest("Fútbol", "futbol", new CreateFirstDisciplineAdministratorRequest("futbol-admin@example.test", Password)),
             new CreateClubDisciplineRequest("Vóley", "voley")])) };
        request.Headers.Add(token.HeaderName, token.Token);
        using var response = await super.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var club = (await response.Content.ReadFromJsonAsync<ClubResponse>(TestContext.Current.CancellationToken))!;
        var disciplines = await super.GetFromJsonAsync<List<DisciplineResponse>>($"/api/clubs/{club.Id}/disciplines", TestContext.Current.CancellationToken);
        Assert.Equal(["Fútbol", "Vóley"], disciplines!.Select(item => item.Name).Order().ToArray());

        // Ingreso sin club: el correo alcanza para saber el club y el rol de cada cuenta.
        using var clubAdmin = CreateClient(factory); using var disciplineAdmin = CreateClient(factory);
        var clubSession = await SendLoginForSessionAsync(clubAdmin, new LoginRequest("club-admin@example.test", Password));
        Assert.True(clubSession.Authenticated); Assert.Equal("Delegate", clubSession.Role); Assert.Equal(club.Id, clubSession.ClubId);
        var disciplineSession = await SendLoginForSessionAsync(disciplineAdmin, new LoginRequest("futbol-admin@example.test", Password));
        Assert.True(disciplineSession.Authenticated); Assert.Equal("DisciplineAdministrator", disciplineSession.Role);
        Assert.Equal(disciplines!.Single(item => item.Slug == "futbol").Id, disciplineSession.DisciplineId);
    }

    [Fact]
    [Trait("SPEC", "SPEC-001")]
    [Trait("AC", "AC-001-15")]
    [Trait("AC", "AC-001-16")]
    public async Task SuperadministratorManagesEveryAdministratorAndDisciplineSlugsAreGenerated()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreateFactory(); using var super = CreateClient(factory);
        await LoginAsync(super, "admin@example.test", "Integration-only-Password-42!", null);
        var club = await PostAsync<ClubResponse>(super, "/api/clubs", new CreateClubRequest("Club Gestión", "club-gestion",
            new CreateFirstDelegateRequest("primero@example.test", Password), [new CreateClubDisciplineRequest("Hockey Césped")]));
        var hockey = Assert.Single((await super.GetFromJsonAsync<List<DisciplineResponse>>($"/api/clubs/{club.Id}/disciplines", ct))!);
        Assert.Equal("hockey-cesped", hockey.Slug);

        // Se agregan administradores en cualquier momento, no sólo el primero.
        var second = await PostAsync<ClubAdministratorResponse>(super, $"/api/clubs/{club.Id}/administrators", new AddClubAdministratorRequest("segundo@example.test", Password));
        var hockeyAdmin = await PostAsync<ClubAdministratorResponse>(super, $"/api/clubs/{club.Id}/administrators", new AddClubAdministratorRequest("hockey1@example.test", Password, hockey.Id));
        await PostAsync<ClubAdministratorResponse>(super, $"/api/clubs/{club.Id}/administrators", new AddClubAdministratorRequest("hockey2@example.test", Password, hockey.Id));
        Assert.Equal(("Delegate", "DisciplineAdministrator", "Hockey Césped"), (second.Role, hockeyAdmin.Role, hockeyAdmin.DisciplineName!));
        var all = (await super.GetFromJsonAsync<List<ClubAdministratorResponse>>("/api/clubs/administrators", ct))!.Where(item => item.ClubId == club.Id).ToList();
        Assert.Equal(4, all.Count); Assert.Equal(2, all.Count(item => item.Role == "Delegate"));

        // Restablecer contraseña y desactivar cierran sesiones; reactivar devuelve el acceso.
        using var hockeyClient = CreateClient(factory); await LoginAsync(hockeyClient, "hockey1@example.test", Password, null);
        Assert.Equal(HttpStatusCode.NoContent, await PostStatusAsync(super, $"/api/clubs/{club.Id}/administrators/{hockeyAdmin.Id}/password",
            new AdministratorChangeRequest("Olvidó la clave", "Nueva-clave-temporal-99")));
        Assert.Equal(HttpStatusCode.Unauthorized, (await hockeyClient.GetAsync("/api/discipline/current", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await SendLoginAsync(CreateClient(factory), "hockey1@example.test", Password, null));
        await LoginAsync(CreateClient(factory), "hockey1@example.test", "Nueva-clave-temporal-99", null);
        Assert.Equal(HttpStatusCode.NoContent, await PostStatusAsync(super, $"/api/clubs/{club.Id}/administrators/{second.Id}/deactivate", new AdministratorChangeRequest("Dejó el club")));
        Assert.Equal(HttpStatusCode.Unauthorized, await SendLoginAsync(CreateClient(factory), "segundo@example.test", Password, null));
        Assert.Equal(HttpStatusCode.NoContent, await PostStatusAsync(super, $"/api/clubs/{club.Id}/administrators/{second.Id}/reactivate", new AdministratorChangeRequest("Volvió")));
        await LoginAsync(CreateClient(factory), "segundo@example.test", Password, null);

        // El administrador del club crea disciplinas sin escribir el identificador; los repetidos se desambiguan.
        using var clubAdmin = CreateClient(factory); await LoginAsync(clubAdmin, "primero@example.test", Password, null);
        var futbol = await PostAsync<DisciplineResponse>(clubAdmin, "/api/tenant/disciplines", new CreateDisciplineRequest("Fútbol"));
        var futbol2 = await PostAsync<DisciplineResponse>(clubAdmin, "/api/tenant/disciplines", new CreateDisciplineRequest("Fútbol"));
        Assert.Equal(("futbol", "futbol-2"), (futbol.Slug, futbol2.Slug));

        // Sólo el superadministrador gestiona administradores.
        Assert.Equal(HttpStatusCode.Forbidden, (await clubAdmin.GetAsync("/api/clubs/administrators", ct)).StatusCode);
    }

    [Fact]
    [Trait("ADR", "ADR-0009")]
    public async Task FiveFailedPasswordsTemporarilyLockTheTenantAccount()
    {
        await using var factory = CreateFactory(); using var super = CreateClient(factory);
        await LoginAsync(super, "admin@example.test", "Integration-only-Password-42!", null);
        var club = await CreateClubAsync(super, "Club Lock", "club-lock");
        await CreateDelegateAsync(super, club.Id, "locked@example.test");
        using var tenant = CreateClient(factory);
        for (var attempt = 0; attempt < 5; attempt++)
            Assert.Equal(HttpStatusCode.Unauthorized, await SendLoginAsync(tenant, "locked@example.test", "wrong-password", "club-lock"));
        Assert.Equal(HttpStatusCode.Unauthorized, await SendLoginAsync(tenant, "locked@example.test", Password, "club-lock"));
    }

    [Fact]
    [Trait("SPEC", "SPEC-001")]
    [Trait("AC", "AC-001-10")]
    public async Task LastDelegateRequiresAuditedSuperadministratorExceptionAndOnlySuperadministratorRestoresIt()
    {
        await using var factory = CreateFactory(); using var super = CreateClient(factory);
        await LoginAsync(super, "admin@example.test", "Integration-only-Password-42!", null);
        var club = await CreateClubAsync(super, "Club Continuity", "club-continuity");
        await CreateDelegateAsync(super, club.Id, "first@example.test");
        using var tenant = CreateClient(factory);
        await LoginAsync(tenant, "first@example.test", Password, "club-continuity");

        var createToken = await GetTokenAsync(tenant);
        using (var create = new HttpRequestMessage(HttpMethod.Post, "/api/tenant/delegates") { Content = JsonContent.Create(new CreateFirstDelegateRequest("second@example.test", Password)) })
        {
            create.Headers.Add(createToken.HeaderName, createToken.Token);
            Assert.Equal(HttpStatusCode.Created, (await tenant.SendAsync(create, TestContext.Current.CancellationToken)).StatusCode);
        }
        var delegates = (await tenant.GetFromJsonAsync<List<AdministrativeAccountResponse>>("/api/tenant/delegates", TestContext.Current.CancellationToken))!;
        var first = delegates.Single(item => item.Email == "first@example.test");
        var second = delegates.Single(item => item.Email == "second@example.test");
        Assert.Equal(HttpStatusCode.NoContent, await ChangeTenantDelegateAsync(tenant, second.Id, "deactivate", "Rotación administrativa"));
        Assert.Equal(HttpStatusCode.Conflict, await ChangeTenantDelegateAsync(tenant, first.Id, "deactivate", "No debe quedar sin delegado"));

        Assert.Equal(HttpStatusCode.NoContent, await ChangeGlobalDelegateAsync(super, club.Id, first.Id, "deactivate-exception", "Cierre excepcional autorizado para prueba"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await tenant.GetAsync("/api/tenant/delegates", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, await ChangeGlobalDelegateAsync(super, club.Id, first.Id, "restore", "Restaurar continuidad"));
        using var restored = CreateClient(factory);
        await LoginAsync(restored, "first@example.test", Password, "club-continuity");

        await using var db = CreateDbContext();
        var actions = await db.FunctionalAuditEvents.IgnoreQueryFilters().Where(item => item.ClubId == club.Id)
            .Select(item => item.Action).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Contains("delegate.deactivated", actions);
        Assert.Contains("delegate.deactivated.exception", actions);
        Assert.Contains("delegate.restored", actions);
    }

    [Fact]
    [Trait("SPEC", "SPEC-001")]
    [Trait("AC", "AC-001-03")]
    [Trait("AC", "AC-001-04")]
    public async Task ClubLifecycleRevokesTenantSessionsPreservesAccountsAndAllowsProspectiveAccessAfterReactivation()
    {
        await using var factory = CreateFactory(); using var super = CreateClient(factory);
        await LoginAsync(super, "admin@example.test", "Integration-only-Password-42!", null);
        var club = await CreateClubAsync(super, "Club Lifecycle", "club-lifecycle");
        await CreateDelegateAsync(super, club.Id, "lifecycle@example.test");
        using var tenant = CreateClient(factory);
        await LoginAsync(tenant, "lifecycle@example.test", Password, "club-lifecycle");

        var deactivated = await ChangeClubAsync(super, club.Id, "deactivate", "Pausa operativa aprobada");
        Assert.False(deactivated.IsActive); Assert.NotNull(deactivated.InactivatedAt);
        Assert.Equal(HttpStatusCode.Unauthorized, (await tenant.GetAsync("/api/tenant/delegates", TestContext.Current.CancellationToken)).StatusCode);
        using var blockedLogin = CreateClient(factory);
        Assert.Equal(HttpStatusCode.Unauthorized, await SendLoginAsync(blockedLogin, "lifecycle@example.test", Password, "club-lifecycle"));

        await using (var db = CreateDbContext())
            Assert.True(await db.AdministrativeAccounts.IgnoreQueryFilters().AnyAsync(item => item.ClubId == club.Id && item.IsActive, TestContext.Current.CancellationToken));

        var reactivated = await ChangeClubAsync(super, club.Id, "reactivate", "Reanudación aprobada");
        Assert.True(reactivated.IsActive); Assert.NotNull(reactivated.ReactivatedAt);
        Assert.True(reactivated.ReactivatedAt >= reactivated.InactivatedAt);
        using var restoredLogin = CreateClient(factory);
        await LoginAsync(restoredLogin, "lifecycle@example.test", Password, "club-lifecycle");

        await using var auditDb = CreateDbContext();
        var actions = await auditDb.FunctionalAuditEvents.IgnoreQueryFilters().Where(item => item.ClubId == club.Id)
            .Select(item => item.Action).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Contains("club.deactivated", actions); Assert.Contains("club.reactivated", actions);
    }

    [Fact]
    [Trait("SPEC", "SPEC-001")]
    [Trait("AC", "AC-001-05")]
    [Trait("AC", "AC-001-06")]
    [Trait("AC", "AC-001-12")]
    public async Task DisciplinesAllowTenantLocalSlugsAndRemainIsolatedThroughLifecycleChanges()
    {
        await using var factory = CreateFactory(); using var super = CreateClient(factory);
        await LoginAsync(super, "admin@example.test", "Integration-only-Password-42!", null);
        var clubA = await CreateClubAsync(super, "Discipline A", "discipline-a");
        var clubB = await CreateClubAsync(super, "Discipline B", "discipline-b");
        await CreateDelegateAsync(super, clubA.Id, "sports-a@example.test");
        await CreateDelegateAsync(super, clubB.Id, "sports-b@example.test");
        using var tenantA = CreateClient(factory); using var tenantB = CreateClient(factory);
        await LoginAsync(tenantA, "sports-a@example.test", Password, "discipline-a");
        await LoginAsync(tenantB, "sports-b@example.test", Password, "discipline-b");

        var disciplineA = await CreateTenantDisciplineAsync(tenantA, "Fútbol", "futbol");
        var disciplineB = await CreateTenantDisciplineAsync(tenantB, "Fútbol", "futbol");
        Assert.NotEqual(disciplineA.Id, disciplineB.Id);
        var listA = (await tenantA.GetFromJsonAsync<List<DisciplineResponse>>("/api/tenant/disciplines", TestContext.Current.CancellationToken))!;
        var listB = (await tenantB.GetFromJsonAsync<List<DisciplineResponse>>("/api/tenant/disciplines", TestContext.Current.CancellationToken))!;
        Assert.Single(listA); Assert.Equal(clubA.Id, listA[0].ClubId);
        Assert.Single(listB); Assert.Equal(clubB.Id, listB[0].ClubId);

        var inactive = await ChangeDisciplineAsync(super, clubA.Id, disciplineA.Id, "deactivate", "Pausa de la disciplina");
        Assert.False(inactive.IsActive); Assert.NotNull(inactive.InactivatedAt);
        Assert.True((await tenantB.GetFromJsonAsync<List<DisciplineResponse>>("/api/tenant/disciplines", TestContext.Current.CancellationToken))![0].IsActive);
        var active = await ChangeDisciplineAsync(super, clubA.Id, disciplineA.Id, "reactivate", "Reanudar disciplina");
        Assert.True(active.IsActive); Assert.NotNull(active.ReactivatedAt);
    }

    [Fact]
    [Trait("SPEC", "SPEC-001")]
    [Trait("AC", "AC-001-12")]
    public async Task DisciplineAdministratorSessionIsBoundToOneActiveDiscipline()
    {
        await using var factory = CreateFactory(); using var super = CreateClient(factory);
        await LoginAsync(super, "admin@example.test", "Integration-only-Password-42!", null);
        var club = await CreateClubAsync(super, "Scoped Sports", "scoped-sports");
        await CreateDelegateAsync(super, club.Id, "scoped-delegate@example.test");
        using var tenant = CreateClient(factory); await LoginAsync(tenant, "scoped-delegate@example.test", Password, "scoped-sports");
        var football = await CreateTenantDisciplineAsync(tenant, "Fútbol", "futbol");
        var hockey = await CreateTenantDisciplineAsync(tenant, "Hockey", "hockey");
        await CreateFirstDisciplineAdministratorAsync(super, club.Id, football.Id, "football-admin@example.test");
        await CreateFirstDisciplineAdministratorAsync(super, club.Id, hockey.Id, "hockey-admin@example.test");

        using var footballClient = CreateClient(factory); using var hockeyClient = CreateClient(factory);
        await LoginAsync(footballClient, "football-admin@example.test", Password, "scoped-sports");
        await LoginAsync(hockeyClient, "hockey-admin@example.test", Password, "scoped-sports");
        var footballScope = await footballClient.GetFromJsonAsync<DisciplineResponse>("/api/discipline/current", TestContext.Current.CancellationToken);
        var hockeyScope = await hockeyClient.GetFromJsonAsync<DisciplineResponse>("/api/discipline/current", TestContext.Current.CancellationToken);
        Assert.Equal(football.Id, footballScope!.Id); Assert.Equal(hockey.Id, hockeyScope!.Id);
        Assert.Equal(HttpStatusCode.Forbidden, (await footballClient.GetAsync("/api/tenant/disciplines", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Single((await footballClient.GetFromJsonAsync<List<AdministrativeAccountResponse>>("/api/discipline/administrators", TestContext.Current.CancellationToken))!);

        await ChangeDisciplineAsync(super, club.Id, football.Id, "deactivate", "Pausa de fútbol");
        Assert.Equal(HttpStatusCode.Unauthorized, (await footballClient.GetAsync("/api/discipline/current", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await hockeyClient.GetAsync("/api/discipline/current", TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    [Trait("SPEC", "SPEC-001")]
    [Trait("AC", "AC-001-09")]
    public async Task LastDisciplineAdministratorRequiresGlobalExceptionAndOnlySuperadministratorRestoresIt()
    {
        await using var factory = CreateFactory(); using var super = CreateClient(factory);
        await LoginAsync(super, "admin@example.test", "Integration-only-Password-42!", null);
        var club = await CreateClubAsync(super, "Admin Continuity", "admin-continuity");
        await CreateDelegateAsync(super, club.Id, "continuity-delegate@example.test");
        using var tenant = CreateClient(factory); await LoginAsync(tenant, "continuity-delegate@example.test", Password, "admin-continuity");
        var discipline = await CreateTenantDisciplineAsync(tenant, "Basket", "basket");
        await CreateFirstDisciplineAdministratorAsync(super, club.Id, discipline.Id, "first-basket@example.test");
        using var firstClient = CreateClient(factory); await LoginAsync(firstClient, "first-basket@example.test", Password, "admin-continuity");

        var createToken = await GetTokenAsync(firstClient);
        using (var create = new HttpRequestMessage(HttpMethod.Post, "/api/discipline/administrators") { Content = JsonContent.Create(new CreateFirstDisciplineAdministratorRequest("second-basket@example.test", Password)) })
        {
            create.Headers.Add(createToken.HeaderName, createToken.Token);
            Assert.Equal(HttpStatusCode.Created, (await firstClient.SendAsync(create, TestContext.Current.CancellationToken)).StatusCode);
        }
        var administrators = (await firstClient.GetFromJsonAsync<List<AdministrativeAccountResponse>>("/api/discipline/administrators", TestContext.Current.CancellationToken))!;
        var first = administrators.Single(item => item.Email == "first-basket@example.test");
        var second = administrators.Single(item => item.Email == "second-basket@example.test");
        Assert.Equal(HttpStatusCode.NoContent, await ChangeLocalDisciplineAdministratorAsync(firstClient, second.Id, "Rotación del equipo"));
        Assert.Equal(HttpStatusCode.Conflict, await ChangeLocalDisciplineAdministratorAsync(firstClient, first.Id, "No debe quedar vacío"));

        Assert.Equal(HttpStatusCode.NoContent, await ChangeGlobalDisciplineAdministratorAsync(super, club.Id, discipline.Id,
            first.Id, "deactivate-exception", "Excepción global autorizada para continuidad"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await firstClient.GetAsync("/api/discipline/current", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, await ChangeGlobalDisciplineAdministratorAsync(super, club.Id, discipline.Id,
            first.Id, "restore", "Restaurar administración"));
        using var restored = CreateClient(factory); await LoginAsync(restored, "first-basket@example.test", Password, "admin-continuity");

        await using var db = CreateDbContext();
        var actions = await db.FunctionalAuditEvents.IgnoreQueryFilters().Where(item => item.ClubId == club.Id)
            .Select(item => item.Action).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Contains("discipline-administrator.deactivated", actions);
        Assert.Contains("discipline-administrator.deactivated.exception", actions);
        Assert.Contains("discipline-administrator.restored", actions);
    }

    [Fact]
    [Trait("SPEC", "SPEC-001")]
    [Trait("AC", "AC-001-11")]
    public async Task DelegateAndSuperadministratorUpdateIdentityWhileDisciplineAdministratorIsRejected()
    {
        await using var factory = CreateFactory(); using var super = CreateClient(factory);
        await LoginAsync(super, "admin@example.test", "Integration-only-Password-42!", null);
        var club = await CreateClubAsync(super, "Visual Club", "visual-club");
        using var anonymous = CreateClient(factory);
        var defaults = await anonymous.GetFromJsonAsync<ClubIdentityResponse>("/api/public/clubs/visual-club/identity", TestContext.Current.CancellationToken);
        Assert.Equal("Visual Club", defaults!.DisplayName); Assert.Equal("#28734F", defaults.PrimaryColor);

        await CreateDelegateAsync(super, club.Id, "visual-delegate@example.test");
        using var tenant = CreateClient(factory); await LoginAsync(tenant, "visual-delegate@example.test", Password, "visual-club");
        var delegated = await UpdateIdentityAsync(tenant, "/api/tenant/identity", new UpdateClubIdentityRequest(
            "Visual Club Renovado", "#112233", "#AABBCC", "https://assets.example.test/cover.jpg"));
        Assert.Equal("#112233", delegated.PrimaryColor);
        var publicIdentity = await anonymous.GetFromJsonAsync<ClubIdentityResponse>("/api/public/clubs/visual-club/identity", TestContext.Current.CancellationToken);
        Assert.Equal("Visual Club Renovado", publicIdentity!.DisplayName); Assert.Equal(delegated.LogoUrl, publicIdentity.LogoUrl);

        var discipline = await CreateTenantDisciplineAsync(tenant, "Visual Sport", "visual-sport");
        await CreateFirstDisciplineAdministratorAsync(super, club.Id, discipline.Id, "visual-admin@example.test");
        using var disciplineAdmin = CreateClient(factory); await LoginAsync(disciplineAdmin, "visual-admin@example.test", Password, "visual-club");
        Assert.Equal(HttpStatusCode.Forbidden, await SendIdentityUpdateAsync(disciplineAdmin, "/api/tenant/identity",
            new UpdateClubIdentityRequest("Forbidden", "#000000", "#FFFFFF", null)));

        var global = await UpdateIdentityAsync(super, $"/api/clubs/{club.Id}/identity", new UpdateClubIdentityRequest(
            "Visual Club Global", "#445566", "#DDEEFF", null));
        Assert.Equal("Visual Club Global", global.DisplayName);
        await using var db = CreateDbContext();
        var audit = await db.FunctionalAuditEvents.IgnoreQueryFilters().Where(item => item.ClubId == club.Id
            && item.Action == "club.identity.updated").ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, audit.Count); Assert.All(audit, item => Assert.NotNull(item.PreviousValues));
    }

    [Fact]
    [Trait("SPEC", "SPEC-001")]
    [Trait("AC", "AC-001-11c")]
    public async Task DelegateUploadsValidatedLogoServedSafelyAndDisciplineAdministratorIsRejected()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreateFactory(); using var super = CreateClient(factory);
        await LoginAsync(super, "admin@example.test", "Integration-only-Password-42!", null);
        var club = await CreateClubAsync(super, "Escudo Club", "escudo-club");
        await CreateDelegateAsync(super, club.Id, "escudo-delegate@example.test");
        using var tenant = CreateClient(factory); await LoginAsync(tenant, "escudo-delegate@example.test", Password, "escudo-club");
        using var anonymous = CreateClient(factory);

        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52];
        var (status, uploaded) = await UploadLogoAsync(tenant, "/api/tenant/identity/logo", png, "escudo.png");
        Assert.Equal(HttpStatusCode.OK, status); Assert.StartsWith("/api/public/clubs/escudo-club/logo?v=", uploaded!.LogoUrl);
        var publicIdentity = await anonymous.GetFromJsonAsync<ClubIdentityResponse>("/api/public/clubs/escudo-club/identity", ct);
        Assert.Equal(uploaded.LogoUrl, publicIdentity!.LogoUrl);
        using (var served = await anonymous.GetAsync(uploaded.LogoUrl, ct))
        {
            Assert.Equal(HttpStatusCode.OK, served.StatusCode); Assert.Equal("image/png", served.Content.Headers.ContentType!.MediaType);
            Assert.Equal(png, await served.Content.ReadAsByteArrayAsync(ct));
            Assert.Contains("nosniff", served.Headers.GetValues("X-Content-Type-Options"));
            Assert.Contains("sandbox", string.Join(' ', served.Headers.GetValues("Content-Security-Policy")));
        }

        var safeSvg = Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><style>.a{fill:#123}</style><circle class=\"a\" cx=\"5\" cy=\"5\" r=\"4\"/></svg>");
        var (svgStatus, svgIdentity) = await UploadLogoAsync(tenant, "/api/tenant/identity/logo", safeSvg, "escudo.svg");
        Assert.Equal(HttpStatusCode.OK, svgStatus); Assert.NotEqual(uploaded.LogoUrl, svgIdentity!.LogoUrl);

        foreach (var unsafeSvg in new[]
        {
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\" onload=\"alert(1)\"></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><image href=\"https://tracker.example.test/x.png\"/></svg>",
            "<!DOCTYPE svg [<!ENTITY x \"y\">]><svg xmlns=\"http://www.w3.org/2000/svg\"></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><a href=\"javascript:alert(1)\"><text>x</text></a></svg>",
        })
            Assert.Equal(HttpStatusCode.BadRequest, (await UploadLogoAsync(tenant, "/api/tenant/identity/logo", Encoding.UTF8.GetBytes(unsafeSvg), "escudo.svg")).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await UploadLogoAsync(tenant, "/api/tenant/identity/logo", Encoding.UTF8.GetBytes("GIF89a"), "escudo.png")).Status);
        var oversized = new byte[512 * 1024 + 1]; png.CopyTo(oversized, 0);
        Assert.Equal(HttpStatusCode.BadRequest, (await UploadLogoAsync(tenant, "/api/tenant/identity/logo", oversized, "escudo.png")).Status);

        var discipline = await CreateTenantDisciplineAsync(tenant, "Escudo Sport", "escudo-sport");
        await CreateFirstDisciplineAdministratorAsync(super, club.Id, discipline.Id, "escudo-admin@example.test");
        using var disciplineAdmin = CreateClient(factory); await LoginAsync(disciplineAdmin, "escudo-admin@example.test", Password, "escudo-club");
        Assert.Equal(HttpStatusCode.Forbidden, (await UploadLogoAsync(disciplineAdmin, "/api/tenant/identity/logo", png, "escudo.png")).Status);

        var token = await GetTokenAsync(tenant);
        using (var remove = new HttpRequestMessage(HttpMethod.Delete, "/api/tenant/identity/logo"))
        {
            remove.Headers.Add(token.HeaderName, token.Token);
            var removed = await tenant.SendAsync(remove, ct); removed.EnsureSuccessStatusCode();
            Assert.Null((await removed.Content.ReadFromJsonAsync<ClubIdentityResponse>(ct))!.LogoUrl);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync("/api/public/clubs/escudo-club/logo", ct)).StatusCode);

        await using var db = CreateDbContext();
        var actions = await db.FunctionalAuditEvents.IgnoreQueryFilters().Where(item => item.ClubId == club.Id && item.Action.StartsWith("club.identity.logo"))
            .Select(item => item.Action).ToListAsync(ct);
        Assert.Equal(2, actions.Count(item => item == "club.identity.logo-uploaded")); Assert.Single(actions, "club.identity.logo-removed");
    }

    private static async Task<(HttpStatusCode Status, ClubIdentityResponse? Identity)> UploadLogoAsync(HttpClient client, string path, byte[] content, string fileName)
    {
        var token = await GetTokenAsync(client);
        using var form = new MultipartFormDataContent { { new ByteArrayContent(content), "file", fileName } };
        using var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = form };
        request.Headers.Add(token.HeaderName, token.Token);
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        return (response.StatusCode, response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<ClubIdentityResponse>(TestContext.Current.CancellationToken) : null);
    }

    [Fact]
    [Trait("SPEC", "SPEC-001")]
    [Trait("AC", "AC-001-07")]
    [Trait("AC", "AC-001-12")]
    public async Task PasswordRecoveryIsSingleUseTenantScopedAndRevokesExistingSessions()
    {
        const string newPassword = "Recovered-only-Password-73!";
        await using var factory = CreateFactory(); using var super = CreateClient(factory);
        await LoginAsync(super, "admin@example.test", "Integration-only-Password-42!", null);
        var club = await CreateClubAsync(super, "Recovery Club", "recovery-club");
        await CreateDelegateAsync(super, club.Id, "recover@example.test");
        using var activeSession = CreateClient(factory);
        await LoginAsync(activeSession, "recover@example.test", Password, "recovery-club");

        using var anonymous = CreateClient(factory);
        var requestToken = await GetTokenAsync(anonymous);
        using (var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/password-recovery/request")
        { Content = JsonContent.Create(new RequestPasswordRecoveryRequest("recover@example.test")) })
        {
            request.Headers.Add(requestToken.HeaderName, requestToken.Token);
            Assert.Equal(HttpStatusCode.Accepted, (await anonymous.SendAsync(request, TestContext.Current.CancellationToken)).StatusCode);
        }

        string rawToken;
        await using (var db = CreateDbContext(club.Id))
        {
            var message = await db.OutboxMessages.SingleAsync(item => item.MessageType == "access.password-recovery.requested",
                TestContext.Current.CancellationToken);
            using var payload = JsonDocument.Parse(message.Payload);
            rawToken = payload.RootElement.GetProperty("Token").GetString()!;
            var stored = await db.PasswordRecoveryTokens.SingleAsync(TestContext.Current.CancellationToken);
            Assert.NotEqual(rawToken, stored.TokenHash);
        }

        var resetToken = await GetTokenAsync(anonymous);
        using (var reset = new HttpRequestMessage(HttpMethod.Post, "/api/auth/password-recovery/reset")
        { Content = JsonContent.Create(new ResetPasswordRequest(rawToken, newPassword)) })
        {
            reset.Headers.Add(resetToken.HeaderName, resetToken.Token);
            Assert.Equal(HttpStatusCode.NoContent, (await anonymous.SendAsync(reset, TestContext.Current.CancellationToken)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await activeSession.GetAsync("/api/tenant/delegates", TestContext.Current.CancellationToken)).StatusCode);
        using var oldPassword = CreateClient(factory); using var newPasswordClient = CreateClient(factory);
        Assert.Equal(HttpStatusCode.Unauthorized, await SendLoginAsync(oldPassword, "recover@example.test", Password, "recovery-club"));
        await LoginAsync(newPasswordClient, "recover@example.test", newPassword, "recovery-club");

        var replayToken = await GetTokenAsync(anonymous);
        using var replay = new HttpRequestMessage(HttpMethod.Post, "/api/auth/password-recovery/reset")
        { Content = JsonContent.Create(new ResetPasswordRequest(rawToken, newPassword)) };
        replay.Headers.Add(replayToken.HeaderName, replayToken.Token);
        Assert.Equal(HttpStatusCode.BadRequest, (await anonymous.SendAsync(replay, TestContext.Current.CancellationToken)).StatusCode);
    }

    private WebApplicationFactory<Program> CreateFactory() => new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
    {
        builder.UseSetting("ConnectionStrings:PostgreSql", _postgres.GetConnectionString());
        builder.UseSetting("TuCuota:DevelopmentAdministrator:Email", "admin@example.test");
        builder.UseSetting("TuCuota:DevelopmentAdministrator:Password", "Integration-only-Password-42!");
        builder.UseSetting("TuCuota:ApplyDevelopmentMigrations", "true"); builder.UseEnvironment("Development");
    });
    private static HttpClient CreateClient(WebApplicationFactory<Program> factory) => factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
    private static async Task LoginAsync(HttpClient client, string email, string password, string? clubSlug) =>
        Assert.Equal(HttpStatusCode.OK, await SendLoginAsync(client, email, password, clubSlug));
    private static async Task<HttpStatusCode> SendLoginAsync(HttpClient client, string email, string password, string? clubSlug)
    {
        var token = await GetTokenAsync(client);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/session") { Content = JsonContent.Create(new LoginRequest(email, password)) };
        request.Headers.Add(token.HeaderName, token.Token);
        return (await client.SendAsync(request, TestContext.Current.CancellationToken)).StatusCode;
    }
    private static async Task<T> PostAsync<T>(HttpClient client, string path, object body)
    {
        var token = await GetTokenAsync(client);
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add(token.HeaderName, token.Token);
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>(TestContext.Current.CancellationToken))!;
    }
    private static async Task<HttpStatusCode> PostStatusAsync(HttpClient client, string path, object body)
    {
        var token = await GetTokenAsync(client);
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add(token.HeaderName, token.Token);
        return (await client.SendAsync(request, TestContext.Current.CancellationToken)).StatusCode;
    }
    private static async Task<HttpStatusCode> SendLoginForStatusAsync(HttpClient client, LoginRequest login)
    {
        var token = await GetTokenAsync(client);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/session") { Content = JsonContent.Create(login) };
        request.Headers.Add(token.HeaderName, token.Token);
        return (await client.SendAsync(request, TestContext.Current.CancellationToken)).StatusCode;
    }
    private static async Task<CurrentSessionResponse> SendLoginForSessionAsync(HttpClient client, LoginRequest login)
    {
        var token = await GetTokenAsync(client);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/session") { Content = JsonContent.Create(login) };
        request.Headers.Add(token.HeaderName, token.Token);
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CurrentSessionResponse>(TestContext.Current.CancellationToken))!;
    }
    private static async Task<ClubResponse> CreateClubAsync(HttpClient client, string name, string slug)
    {
        var token = await GetTokenAsync(client); using var request = new HttpRequestMessage(HttpMethod.Post, "/api/clubs") { Content = JsonContent.Create(new CreateClubRequest(name, slug)) };
        request.Headers.Add(token.HeaderName, token.Token); var response = await client.SendAsync(request, TestContext.Current.CancellationToken); response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ClubResponse>(TestContext.Current.CancellationToken))!;
    }
    private static async Task CreateDelegateAsync(HttpClient client, Guid clubId, string email)
    {
        var token = await GetTokenAsync(client); using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/clubs/{clubId}/delegates/first") { Content = JsonContent.Create(new CreateFirstDelegateRequest(email, Password)) };
        request.Headers.Add(token.HeaderName, token.Token); Assert.Equal(HttpStatusCode.Created, (await client.SendAsync(request, TestContext.Current.CancellationToken)).StatusCode);
    }
    private static async Task<HttpStatusCode> ChangeTenantDelegateAsync(HttpClient client, Guid accountId, string action, string reason)
    {
        var token = await GetTokenAsync(client); using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/tenant/delegates/{accountId}/{action}") { Content = JsonContent.Create(new DelegateStatusRequest(reason)) };
        request.Headers.Add(token.HeaderName, token.Token); return (await client.SendAsync(request, TestContext.Current.CancellationToken)).StatusCode;
    }
    private static async Task<HttpStatusCode> ChangeGlobalDelegateAsync(HttpClient client, Guid clubId, Guid accountId, string action, string reason)
    {
        var token = await GetTokenAsync(client); using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/clubs/{clubId}/delegates/{accountId}/{action}") { Content = JsonContent.Create(new DelegateStatusRequest(reason)) };
        request.Headers.Add(token.HeaderName, token.Token); return (await client.SendAsync(request, TestContext.Current.CancellationToken)).StatusCode;
    }
    private static async Task<ClubResponse> ChangeClubAsync(HttpClient client, Guid clubId, string action, string reason)
    {
        var token = await GetTokenAsync(client); using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/clubs/{clubId}/{action}") { Content = JsonContent.Create(new ClubStatusRequest(reason)) };
        request.Headers.Add(token.HeaderName, token.Token); var response = await client.SendAsync(request, TestContext.Current.CancellationToken); response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ClubResponse>(TestContext.Current.CancellationToken))!;
    }
    private static async Task<DisciplineResponse> CreateTenantDisciplineAsync(HttpClient client, string name, string slug)
    {
        var token = await GetTokenAsync(client); using var request = new HttpRequestMessage(HttpMethod.Post, "/api/tenant/disciplines") { Content = JsonContent.Create(new CreateDisciplineRequest(name, slug)) };
        request.Headers.Add(token.HeaderName, token.Token); var response = await client.SendAsync(request, TestContext.Current.CancellationToken); response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<DisciplineResponse>(TestContext.Current.CancellationToken))!;
    }
    private static async Task<DisciplineResponse> ChangeDisciplineAsync(HttpClient client, Guid clubId, Guid disciplineId, string action, string reason)
    {
        var token = await GetTokenAsync(client); using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/clubs/{clubId}/disciplines/{disciplineId}/{action}") { Content = JsonContent.Create(new DisciplineStatusRequest(reason)) };
        request.Headers.Add(token.HeaderName, token.Token); var response = await client.SendAsync(request, TestContext.Current.CancellationToken); response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<DisciplineResponse>(TestContext.Current.CancellationToken))!;
    }
    private static async Task CreateFirstDisciplineAdministratorAsync(HttpClient client, Guid clubId, Guid disciplineId, string email)
    {
        var token = await GetTokenAsync(client); using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/clubs/{clubId}/disciplines/{disciplineId}/administrators/first") { Content = JsonContent.Create(new CreateFirstDisciplineAdministratorRequest(email, Password)) };
        request.Headers.Add(token.HeaderName, token.Token); Assert.Equal(HttpStatusCode.Created, (await client.SendAsync(request, TestContext.Current.CancellationToken)).StatusCode);
    }
    private static async Task<HttpStatusCode> ChangeLocalDisciplineAdministratorAsync(HttpClient client, Guid accountId, string reason)
    {
        var token = await GetTokenAsync(client); using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/discipline/administrators/{accountId}/deactivate") { Content = JsonContent.Create(new DelegateStatusRequest(reason)) };
        request.Headers.Add(token.HeaderName, token.Token); return (await client.SendAsync(request, TestContext.Current.CancellationToken)).StatusCode;
    }
    private static async Task<HttpStatusCode> ChangeGlobalDisciplineAdministratorAsync(HttpClient client, Guid clubId,
        Guid disciplineId, Guid accountId, string action, string reason)
    {
        var token = await GetTokenAsync(client); using var request = new HttpRequestMessage(HttpMethod.Post,
            $"/api/clubs/{clubId}/disciplines/{disciplineId}/administrators/{accountId}/{action}")
            { Content = JsonContent.Create(new DelegateStatusRequest(reason)) };
        request.Headers.Add(token.HeaderName, token.Token); return (await client.SendAsync(request, TestContext.Current.CancellationToken)).StatusCode;
    }
    private static async Task<ClubIdentityResponse> UpdateIdentityAsync(HttpClient client, string path, UpdateClubIdentityRequest identity)
    {
        var token = await GetTokenAsync(client); using var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(identity) };
        request.Headers.Add(token.HeaderName, token.Token); var response = await client.SendAsync(request, TestContext.Current.CancellationToken); response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ClubIdentityResponse>(TestContext.Current.CancellationToken))!;
    }
    private static async Task<HttpStatusCode> SendIdentityUpdateAsync(HttpClient client, string path, UpdateClubIdentityRequest identity)
    {
        var token = await GetTokenAsync(client); using var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(identity) };
        request.Headers.Add(token.HeaderName, token.Token); return (await client.SendAsync(request, TestContext.Current.CancellationToken)).StatusCode;
    }
    private static async Task<AntiforgeryTokenResponse> GetTokenAsync(HttpClient client) => (await client.GetFromJsonAsync<AntiforgeryTokenResponse>("/api/auth/antiforgery"))!;
    private AccessDbContext CreateDbContext(Guid? clubId = null)
    {
        var options = new DbContextOptionsBuilder<AccessDbContext>().UseNpgsql(_postgres.GetConnectionString(), npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", "access")).Options;
        return new AccessDbContext(options, TenantContext.ForClub(clubId ?? Guid.Parse("11111111-1111-1111-1111-111111111111")));
    }
}
