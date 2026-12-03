using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Testcontainers.PostgreSql;
using TuCuota.Api.Contracts;
using TuCuota.Api.Portal;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Access.Persistence;
using TuCuota.Modules.Sports.Persistence;
using TuCuota.Worker;

namespace TuCuota.IntegrationTests;

public sealed class GuardianPortalTests : IAsyncLifetime
{
    private const string Password = "Integration-only-Password-42!";
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18.7-alpine")
        .WithDatabase("tucuota_portal").WithUsername("postgres").WithPassword("integration-admin-only").Build();
    private readonly MutableTimeProvider _time = new(DateTimeOffset.UtcNow);
    private static readonly string[] ExpectedMasks = ["a***@example.test", "b***@example.test"];
    private static readonly string[] ExpectedDisciplines = ["Futsal", "Hockey"];

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync();
        await using var access = new AccessDbContext(new DbContextOptionsBuilder<AccessDbContext>().UseNpgsql(_postgres.GetConnectionString(),
            npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", "access")).Options, TenantContext.Global());
        await access.Database.MigrateAsync();
    }
    public async ValueTask DisposeAsync() => await _postgres.DisposeAsync();

    [Fact]
    [Trait("SPEC", "SPEC-016;SPEC-004")]
    [Trait("AC", "AC-016-01;AC-016-02;AC-016-03;AC-016-05;AC-016-06;AC-016-07;AC-016-08;AC-016-09;AC-016-10;AC-016-11;AC-016-12;AC-016-13;AC-016-14;AC-016-15;AC-016-16;AC-004-01;AC-004-02;AC-004-03")]
    public async Task GuardianSeesOnlyLinkedFeesAfterOtpAndLosesAccessOnRevocation()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreateFactory();
        var mailbox = (TestGuardianMailbox)factory.Services.GetRequiredService<IGuardianCodeDelivery>();
        using var super = Client(factory); await LoginAsync(super, "admin@example.test", null);
        var club = await PostAsync<ClubResponse>(super, "/api/clubs", new CreateClubRequest("Club Portal", "club-portal"));
        await SendAsync(super, HttpMethod.Post, $"/api/clubs/{club.Id}/delegates/first", new CreateFirstDelegateRequest("delegate-portal@example.test", Password), HttpStatusCode.Created);
        using var clubDelegate = Client(factory); await LoginAsync(clubDelegate, "delegate-portal@example.test", "club-portal");
        var futsal = await PostAsync<DisciplineResponse>(clubDelegate, "/api/tenant/disciplines", new CreateDisciplineRequest("Futsal", "futsal"));
        var hockey = await PostAsync<DisciplineResponse>(clubDelegate, "/api/tenant/disciplines", new CreateDisciplineRequest("Hockey", "hockey"));
        await SendAsync(super, HttpMethod.Post, $"/api/clubs/{club.Id}/disciplines/{futsal.Id}/administrators/first",
            new CreateFirstDisciplineAdministratorRequest("futsal-portal@example.test", Password), HttpStatusCode.Created);
        await SendAsync(super, HttpMethod.Post, $"/api/clubs/{club.Id}/disciplines/{hockey.Id}/administrators/first",
            new CreateFirstDisciplineAdministratorRequest("hockey-portal@example.test", Password), HttpStatusCode.Created);
        using var futsalAdmin = Client(factory); await LoginAsync(futsalAdmin, "futsal-portal@example.test", "club-portal");
        using var hockeyAdmin = Client(factory); await LoginAsync(hockeyAdmin, "hockey-portal@example.test", "club-portal");

        var futsalCategory = await PostAsync<SportsCategoryResponse>(futsalAdmin, "/api/sports/categories", new CreateSportsCategoryRequest("Primera"));
        var hockeyCategory = await PostAsync<SportsCategoryResponse>(hockeyAdmin, "/api/sports/categories", new CreateSportsCategoryRequest("Damas"));
        var sofiaFutsal = await PostAsync<PlayerEnrollmentResponse>(futsalAdmin, "/api/sports/enrollments", new CreatePlayerEnrollmentRequest("40111222", "Sofía", "Pérez", futsalCategory.Id));
        var tomasFutsal = await PostAsync<PlayerEnrollmentResponse>(futsalAdmin, "/api/sports/enrollments", new CreatePlayerEnrollmentRequest("40333444", "Tomás", "Pérez", futsalCategory.Id));
        var otherFutsal = await PostAsync<PlayerEnrollmentResponse>(futsalAdmin, "/api/sports/enrollments", new CreatePlayerEnrollmentRequest("40555666", "Lucía", "Pérez", futsalCategory.Id));
        var sofiaHockey = await PostAsync<PlayerEnrollmentResponse>(hockeyAdmin, "/api/sports/enrollments", new CreatePlayerEnrollmentRequest("40111222", "Sofía", "Pérez", hockeyCategory.Id));
        foreach (var (admin, category) in new[] { (futsalAdmin, futsalCategory), (hockeyAdmin, hockeyCategory) })
        {
            await SendAsync(admin, HttpMethod.Put, "/api/billing/configuration", new UpdateBillingConfigurationRequest(3, 10, 0), HttpStatusCode.OK);
            await SendAsync(admin, HttpMethod.Put, $"/api/billing/categories/{category.Id}/price", new UpdateCategoryPriceRequest(12000m), HttpStatusCode.OK);
        }
        var scopes = factory.Services.GetRequiredService<IServiceScopeFactory>();
        await new BillingGenerationCoordinator(scopes, new FixedTimeProvider(new DateTimeOffset(2027, 1, 3, 6, 0, 0, TimeSpan.Zero)),
            NullLogger<BillingGenerationCoordinator>.Instance).ScanAsync(ct);

        // AC-016-07 / AC-016-06: el administrador activa vínculos al confirmarlos; un responsable con varios jugadores y viceversa.
        var anaSofia = await PostAsync<GuardianLinkResponse>(futsalAdmin, "/api/sports/guardian-links", new CreateGuardianLinkRequest(sofiaFutsal.EnrollmentId, "Ana Pérez", "ana@example.test"));
        Assert.False(anaSofia.GuardianEmailVerified); Assert.Null(anaSofia.RevokedAt);
        var anaTomas = await PostAsync<GuardianLinkResponse>(futsalAdmin, "/api/sports/guardian-links", new CreateGuardianLinkRequest(tomasFutsal.EnrollmentId, "Ana Pérez", "ANA@example.test"));
        Assert.Equal(anaSofia.GuardianId, anaTomas.GuardianId);
        await PostAsync<GuardianLinkResponse>(futsalAdmin, "/api/sports/guardian-links", new CreateGuardianLinkRequest(sofiaFutsal.EnrollmentId, "Beto Pérez", "beto@example.test"));
        var anaHockey = await PostAsync<GuardianLinkResponse>(hockeyAdmin, "/api/sports/guardian-links", new CreateGuardianLinkRequest(sofiaHockey.EnrollmentId, "Ana Pérez", "ana@example.test"));
        Assert.Equal(anaSofia.GuardianId, anaHockey.GuardianId);

        // AC-016-08: no hay dos vínculos activos equivalentes.
        await SendAsync(futsalAdmin, HttpMethod.Post, "/api/sports/guardian-links", new CreateGuardianLinkRequest(sofiaFutsal.EnrollmentId, "Ana", "ana@example.test"), HttpStatusCode.Conflict);
        // AC-016-11: otra disciplina no gestiona vínculos ajenos.
        await SendAsync(hockeyAdmin, HttpMethod.Post, "/api/sports/guardian-links", new CreateGuardianLinkRequest(otherFutsal.EnrollmentId, "Ana", "ana@example.test"), HttpStatusCode.NotFound);
        await SendAsync(hockeyAdmin, HttpMethod.Post, $"/api/sports/guardian-links/{anaTomas.Id}/revoke", new RevokeGuardianLinkRequest("fuera de ámbito"), HttpStatusCode.NotFound);
        Assert.Single((await hockeyAdmin.GetFromJsonAsync<List<GuardianLinkResponse>>("/api/sports/guardian-links", ct))!);
        // AC-016-12: el delegado lee todo el club pero no gestiona.
        Assert.Equal(4, (await clubDelegate.GetFromJsonAsync<List<GuardianLinkResponse>>("/api/sports/guardian-links", ct))!.Count);
        await SendAsync(clubDelegate, HttpMethod.Post, "/api/sports/guardian-links", new CreateGuardianLinkRequest(otherFutsal.EnrollmentId, "Ana", "ana@example.test"), HttpStatusCode.Forbidden);
        await SendAsync(clubDelegate, HttpMethod.Post, $"/api/sports/guardian-links/{anaTomas.Id}/revoke", new RevokeGuardianLinkRequest("delegado"), HttpStatusCode.Forbidden);

        // AC-016-01: sin OTP no hay datos y la respuesta no revela si el DNI existe.
        using var guardian = Client(factory);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guardian.GetAsync("/api/portal/fees", ct)).StatusCode);
        var unknown = await PostAsync<PortalAccessStartResponse>(guardian, "/api/portal/access/start", new PortalAccessStartRequest("club-portal", "99888777"), HttpStatusCode.OK);
        var unknownAgain = await PostAsync<PortalAccessStartResponse>(guardian, "/api/portal/access/start", new PortalAccessStartRequest("club-portal", "99.888.777"), HttpStatusCode.OK);
        Assert.Single(unknown.Destinations); Assert.Equal(unknown.Destinations[0], unknownAgain.Destinations[0]);
        var unknownCode = await SendAsync(guardian, HttpMethod.Post, "/api/portal/access/code", new PortalCodeRequest("club-portal", "99888777", unknown.Destinations[0].Id), HttpStatusCode.Accepted);
        Assert.Empty(mailbox.Messages);
        // AC-016-10: un jugador sin vínculo (mismo apellido) no ofrece destinos reales.
        var unlinked = await PostAsync<PortalAccessStartResponse>(guardian, "/api/portal/access/start", new PortalAccessStartRequest("club-portal", "40555666"), HttpStatusCode.OK);
        await SendAsync(guardian, HttpMethod.Post, "/api/portal/access/code", new PortalCodeRequest("club-portal", "40555666", unlinked.Destinations[0].Id), HttpStatusCode.Accepted);
        Assert.Empty(mailbox.Messages);

        // D3: varios responsables con vínculo vigente se muestran enmascarados y se elige uno.
        var start = await PostAsync<PortalAccessStartResponse>(guardian, "/api/portal/access/start", new PortalAccessStartRequest("club-portal", "40111222"), HttpStatusCode.OK);
        Assert.Equal(ExpectedMasks, start.Destinations.Select(x => x.MaskedEmail).ToArray());
        var challenge = await PostAsync<PortalCodeResponse>(guardian, "/api/portal/access/code",
            new PortalCodeRequest("club-portal", "40111222", start.Destinations[0].Id), HttpStatusCode.Accepted);
        var message = Assert.Single(mailbox.Messages);
        Assert.Equal("ana@example.test", message.To); Assert.Matches("^[0-9]{6}$", message.Code);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guardian.GetAsync("/api/portal/fees", ct)).StatusCode);

        // AC-016-02 / AC-016-03: el código vale una sola vez.
        var wrong = message.Code == "000000" ? "111111" : "000000";
        await SendAsync(guardian, HttpMethod.Post, "/api/portal/access/verify", new PortalVerifyRequest("club-portal", challenge.ChallengeId, wrong), HttpStatusCode.BadRequest);
        var me = await PostAsync<PortalMeResponse>(guardian, "/api/portal/access/verify", new PortalVerifyRequest("club-portal", challenge.ChallengeId, message.Code), HttpStatusCode.OK);
        Assert.Equal("Ana Pérez", me.FullName); Assert.Equal("Club Portal", me.ClubName);
        using var thief = Client(factory);
        await SendAsync(thief, HttpMethod.Post, "/api/portal/access/verify", new PortalVerifyRequest("club-portal", challenge.ChallengeId, message.Code), HttpStatusCode.BadRequest);
        Assert.True((await clubDelegate.GetFromJsonAsync<List<GuardianLinkResponse>>("/api/sports/guardian-links", ct))!
            .Where(x => x.GuardianId == anaSofia.GuardianId).All(x => x.GuardianEmailVerified));

        // AC-016-09: vista unificada; cada cuota conserva jugador y disciplina.
        var view = (await guardian.GetFromJsonAsync<PortalFeesResponse>("/api/portal/fees", ct))!;
        Assert.Equal(3, view.Players.Count);
        Assert.DoesNotContain(view.Players, x => x.EnrollmentId == otherFutsal.EnrollmentId);
        Assert.Equal(ExpectedDisciplines, view.Players.Where(x => x.PlayerName == "Sofía Pérez").Select(x => x.DisciplineName).Order().ToArray());
        Assert.All(view.Players, x => Assert.Equal(12000m, Assert.Single(x.Fees).TotalDue));
        Assert.Equal(36000m, view.TotalDue);

        // AC-004-01..03: selección y detalle previo sin pagar; una cuota ajena no se distingue de una inexistente.
        var selected = view.Players.Where(x => x.PlayerName == "Sofía Pérez").SelectMany(x => x.Fees).Select(x => x.FeeId).ToList();
        var preview = await PostAsync<PortalPaymentPreviewResponse>(guardian, "/api/portal/payment-preview", new PortalPaymentPreviewRequest(selected), HttpStatusCode.OK, portal: true);
        Assert.Equal(2, preview.Items.Count); Assert.Equal(24000m, preview.Total); Assert.False(preview.OnlinePaymentAvailable);
        var foreignFee = (await futsalAdmin.GetFromJsonAsync<List<FeeResponse>>("/api/billing/fees", ct))!.Single(x => x.EnrollmentId == otherFutsal.EnrollmentId);
        await SendAsync(guardian, HttpMethod.Post, "/api/portal/payment-preview", new PortalPaymentPreviewRequest([foreignFee.Id]), HttpStatusCode.UnprocessableEntity, portal: true);

        // AC-016-13: el responsable no gestiona vínculos.
        Assert.Equal(HttpStatusCode.Unauthorized, (await guardian.GetAsync("/api/sports/guardian-links", ct)).StatusCode);

        // AC-016-14 / AC-016-15: la revocación corta el acceso en la sesión activa y conserva el registro.
        var revoked = await PostAsync<GuardianLinkResponse>(futsalAdmin, $"/api/sports/guardian-links/{anaTomas.Id}/revoke", new RevokeGuardianLinkRequest("cambio de responsable"), HttpStatusCode.OK);
        Assert.NotNull(revoked.RevokedAt);
        await SendAsync(futsalAdmin, HttpMethod.Post, $"/api/sports/guardian-links/{anaTomas.Id}/revoke", new RevokeGuardianLinkRequest("otra vez"), HttpStatusCode.Conflict);
        view = (await guardian.GetFromJsonAsync<PortalFeesResponse>("/api/portal/fees", ct))!;
        Assert.DoesNotContain(view.Players, x => x.EnrollmentId == tomasFutsal.EnrollmentId);
        var tomasFee = (await futsalAdmin.GetFromJsonAsync<List<FeeResponse>>("/api/billing/fees", ct))!.Single(x => x.EnrollmentId == tomasFutsal.EnrollmentId);
        await SendAsync(guardian, HttpMethod.Post, "/api/portal/payment-preview", new PortalPaymentPreviewRequest([tomasFee.Id]), HttpStatusCode.UnprocessableEntity, portal: true);
        var history = (await futsalAdmin.GetFromJsonAsync<List<GuardianLinkResponse>>($"/api/sports/guardian-links?enrollmentId={tomasFutsal.EnrollmentId}", ct))!;
        Assert.Equal("cambio de responsable", Assert.Single(history).RevocationReason);
        await using (var connection = new NpgsqlConnection(_postgres.GetConnectionString()))
        {
            await connection.OpenAsync(ct);
            await using var delete = new NpgsqlCommand("DELETE FROM sports.guardian_links WHERE \"Id\" = @id", connection);
            delete.Parameters.AddWithValue("id", anaTomas.Id);
            await Assert.ThrowsAsync<PostgresException>(() => delete.ExecuteNonQueryAsync(ct));
            await using var audits = new NpgsqlCommand("SELECT count(*) FROM sports.audit_events WHERE \"ResourceId\" = @id", connection);
            audits.Parameters.AddWithValue("id", anaTomas.Id.ToString());
            Assert.Equal(2L, await audits.ExecuteScalarAsync(ct));
        }

        // AC-016-16: sin sesión no hay consulta.
        await SendAsync(guardian, HttpMethod.Delete, "/api/portal/session", null, HttpStatusCode.NoContent, portal: true);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guardian.GetAsync("/api/portal/fees", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, unknownCode.StatusCode);
    }

    [Fact]
    [Trait("SPEC", "SPEC-016")]
    [Trait("AC", "AC-016-03;AC-016-04")]
    public async Task OtpAttemptsResendsAndSessionsRespectApprovedLimits()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreateFactory();
        var mailbox = (TestGuardianMailbox)factory.Services.GetRequiredService<IGuardianCodeDelivery>();
        using var super = Client(factory); await LoginAsync(super, "admin@example.test", null);
        var club = await PostAsync<ClubResponse>(super, "/api/clubs", new CreateClubRequest("Club Limites", "club-limites"));
        await SendAsync(super, HttpMethod.Post, $"/api/clubs/{club.Id}/delegates/first", new CreateFirstDelegateRequest("delegate-limites@example.test", Password), HttpStatusCode.Created);
        using var clubDelegate = Client(factory); await LoginAsync(clubDelegate, "delegate-limites@example.test", "club-limites");
        var discipline = await PostAsync<DisciplineResponse>(clubDelegate, "/api/tenant/disciplines", new CreateDisciplineRequest("Voley", "voley"));
        await SendAsync(super, HttpMethod.Post, $"/api/clubs/{club.Id}/disciplines/{discipline.Id}/administrators/first",
            new CreateFirstDisciplineAdministratorRequest("voley-limites@example.test", Password), HttpStatusCode.Created);
        using var admin = Client(factory); await LoginAsync(admin, "voley-limites@example.test", "club-limites");
        var category = await PostAsync<SportsCategoryResponse>(admin, "/api/sports/categories", new CreateSportsCategoryRequest("Sub 16"));
        var enrollment = await PostAsync<PlayerEnrollmentResponse>(admin, "/api/sports/enrollments", new CreatePlayerEnrollmentRequest("41222333", "Juana", "Gómez", category.Id));
        await PostAsync<GuardianLinkResponse>(admin, "/api/sports/guardian-links", new CreateGuardianLinkRequest(enrollment.EnrollmentId, "Marta Gómez", "marta@example.test"));

        using var guardian = Client(factory);
        var destination = (await PostAsync<PortalAccessStartResponse>(guardian, "/api/portal/access/start", new PortalAccessStartRequest("club-limites", "41222333"), HttpStatusCode.OK)).Destinations.Single().Id;
        var request = new PortalCodeRequest("club-limites", "41222333", destination);

        // 5 intentos fallidos bloquean el código aunque después se ingrese el correcto.
        var first = await PostAsync<PortalCodeResponse>(guardian, "/api/portal/access/code", request, HttpStatusCode.Accepted);
        var code = Assert.Single(mailbox.Messages).Code; var wrong = code == "000000" ? "111111" : "000000";
        for (var i = 0; i < 5; i++)
            await SendAsync(guardian, HttpMethod.Post, "/api/portal/access/verify", new PortalVerifyRequest("club-limites", first.ChallengeId, wrong), HttpStatusCode.BadRequest);
        await SendAsync(guardian, HttpMethod.Post, "/api/portal/access/verify", new PortalVerifyRequest("club-limites", first.ChallengeId, code), HttpStatusCode.BadRequest);

        // Reenvío antes de 60 s: mismo desafío y sin nuevo correo... salvo que el anterior quedó bloqueado, en cuyo caso tampoco se emite.
        var again = await PostAsync<PortalCodeResponse>(guardian, "/api/portal/access/code", request, HttpStatusCode.Accepted);
        Assert.NotEqual(first.ChallengeId, again.ChallengeId); Assert.Single(mailbox.Messages);

        // Cada 61 s se puede pedir otro; un código nuevo invalida el anterior; el sexto pedido de la hora no se envía.
        PortalCodeResponse? previous = null;
        for (var i = 0; i < 4; i++)
        {
            _time.Advance(TimeSpan.FromSeconds(61));
            var issued = await PostAsync<PortalCodeResponse>(guardian, "/api/portal/access/code", request, HttpStatusCode.Accepted);
            var resend = await PostAsync<PortalCodeResponse>(guardian, "/api/portal/access/code", request, HttpStatusCode.Accepted);
            Assert.Equal(issued.ChallengeId, resend.ChallengeId);
            if (previous is not null)
            {
                var stale = mailbox.Messages[1].Code;
                await SendAsync(guardian, HttpMethod.Post, "/api/portal/access/verify", new PortalVerifyRequest("club-limites", previous.ChallengeId, stale), HttpStatusCode.BadRequest);
            }
            previous = issued;
        }
        Assert.Equal(5, mailbox.Messages.Count);
        _time.Advance(TimeSpan.FromSeconds(61));
        await SendAsync(guardian, HttpMethod.Post, "/api/portal/access/code", request, HttpStatusCode.Accepted);
        Assert.Equal(5, mailbox.Messages.Count);

        // El último código vigente sigue funcionando; la sesión cae a los 30 min sin actividad.
        await SendAsync(guardian, HttpMethod.Post, "/api/portal/access/verify", new PortalVerifyRequest("club-limites", previous!.ChallengeId, mailbox.Messages[0].Code), HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.OK, (await guardian.GetAsync("/api/portal/fees", ct)).StatusCode);
        _time.Advance(TimeSpan.FromMinutes(29));
        Assert.Equal(HttpStatusCode.OK, (await guardian.GetAsync("/api/portal/me", ct)).StatusCode);
        _time.Advance(TimeSpan.FromMinutes(31));
        Assert.Equal(HttpStatusCode.Unauthorized, (await guardian.GetAsync("/api/portal/me", ct)).StatusCode);

        // Se audita sin guardar el código en claro.
        using var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>().SetClub(club.Id);
        var access = scope.ServiceProvider.GetRequiredService<AccessDbContext>();
        var actions = await access.FunctionalAuditEvents.Where(x => x.Channel == "guardian-portal").Select(x => x.Action).ToListAsync(ct);
        Assert.Contains("guardian.otp.locked", actions); Assert.Contains("guardian.otp.throttled", actions);
        Assert.Contains("guardian.otp.failed", actions); Assert.Contains("guardian.portal.login", actions);
        var hashes = await access.GuardianOtpChallenges.Select(x => x.CodeHash).ToListAsync(ct);
        Assert.All(hashes, hash => Assert.Equal(64, hash.Length));
        Assert.DoesNotContain(mailbox.Messages.Select(x => x.Code), hashes.Contains);
    }

    private WebApplicationFactory<Program> CreateFactory() => new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
    {
        builder.UseSetting("ConnectionStrings:PostgreSql", _postgres.GetConnectionString());
        builder.UseSetting("TuCuota:DevelopmentAdministrator:Email", "admin@example.test");
        builder.UseSetting("TuCuota:DevelopmentAdministrator:Password", Password);
        builder.UseSetting("TuCuota:ApplyDevelopmentMigrations", "true"); builder.UseEnvironment("Development");
        builder.ConfigureTestServices(services => { services.RemoveAll<TimeProvider>(); services.AddSingleton<TimeProvider>(_time); });
    });
    private static HttpClient Client(WebApplicationFactory<Program> factory) => factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    private static async Task LoginAsync(HttpClient client, string email, string? clubSlug) =>
        await SendAsync(client, HttpMethod.Post, "/api/auth/session", new LoginRequest(email, Password, clubSlug), HttpStatusCode.OK);

    private static async Task<T> PostAsync<T>(HttpClient client, string path, object body, HttpStatusCode expected = HttpStatusCode.Created, bool portal = false)
    {
        var response = await SendAsync(client, HttpMethod.Post, path, body, expected, portal);
        return (await response.Content.ReadFromJsonAsync<T>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, object? body, HttpStatusCode expected, bool portal = false)
    {
        var ct = TestContext.Current.CancellationToken;
        var token = (await client.GetFromJsonAsync<AntiforgeryTokenResponse>(portal ? "/api/portal/antiforgery" : "/api/auth/antiforgery", ct))!;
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

    private sealed class MutableTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan by) => _now += by;
    }
}
