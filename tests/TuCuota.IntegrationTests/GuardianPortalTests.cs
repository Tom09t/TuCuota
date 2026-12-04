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
        var mailbox = (TestEmailMailbox)factory.Services.GetRequiredService<IEmailDelivery>();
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
        var sofiaFutsal = await PostAsync<PlayerEnrollmentResponse>(futsalAdmin, "/api/sports/enrollments", new CreatePlayerEnrollmentRequest("40111222", "Sofía", "Pérez", futsalCategory.Id, Guardians: [new EnrollmentGuardianRequest("Ana Pérez", "ana@example.test")]));
        var tomasFutsal = await PostAsync<PlayerEnrollmentResponse>(futsalAdmin, "/api/sports/enrollments", new CreatePlayerEnrollmentRequest("40333444", "Tomás", "Pérez", futsalCategory.Id, Guardians: [new EnrollmentGuardianRequest("Ana Pérez", "ANA@example.test"), new EnrollmentGuardianRequest("Beto Pérez", "beto@example.test")]));
        var otherFutsal = await PostAsync<PlayerEnrollmentResponse>(futsalAdmin, "/api/sports/enrollments", new CreatePlayerEnrollmentRequest("40555666", "Lucía", "Pérez", futsalCategory.Id, Email: "jugador40555666@example.test"));
        var sofiaHockey = await PostAsync<PlayerEnrollmentResponse>(hockeyAdmin, "/api/sports/enrollments", new CreatePlayerEnrollmentRequest("40111222", "Sofía", "Pérez", hockeyCategory.Id, Guardians: [new EnrollmentGuardianRequest("Ana Pérez", "ana@example.test")]));
        foreach (var (admin, category) in new[] { (futsalAdmin, futsalCategory), (hockeyAdmin, hockeyCategory) })
        {
            await SendAsync(admin, HttpMethod.Put, "/api/billing/configuration", new UpdateBillingConfigurationRequest(3, 10, 0), HttpStatusCode.OK);
            await SendAsync(admin, HttpMethod.Put, $"/api/billing/categories/{category.Id}/price", new UpdateCategoryPriceRequest(12000m), HttpStatusCode.OK);
        }
        var scopes = factory.Services.GetRequiredService<IServiceScopeFactory>();
        await new BillingGenerationCoordinator(scopes, new FixedTimeProvider(new DateTimeOffset(2027, 1, 3, 6, 0, 0, TimeSpan.Zero)),
            NullLogger<BillingGenerationCoordinator>.Instance).ScanAsync(ct);

        // AC-016-07 / AC-016-06: el administrador activa vínculos al confirmarlos; un responsable con varios jugadores y viceversa.
        var futsalLinks = (await futsalAdmin.GetFromJsonAsync<List<GuardianLinkResponse>>("/api/sports/guardian-links", ct))!;
        var anaSofia = futsalLinks.Single(x => x.EnrollmentId == sofiaFutsal.EnrollmentId && x.GuardianEmail == "ana@example.test");
        Assert.False(anaSofia.GuardianEmailVerified); Assert.Null(anaSofia.RevokedAt);
        var anaTomas = futsalLinks.Single(x => x.EnrollmentId == tomasFutsal.EnrollmentId && x.GuardianFullName == "Ana Pérez");
        Assert.Equal(anaSofia.GuardianId, anaTomas.GuardianId);
        await PostAsync<GuardianLinkResponse>(futsalAdmin, "/api/sports/guardian-links", new CreateGuardianLinkRequest(sofiaFutsal.EnrollmentId, "Beto Pérez", "beto@example.test"));
        var anaHockey = Assert.Single((await hockeyAdmin.GetFromJsonAsync<List<GuardianLinkResponse>>("/api/sports/guardian-links", ct))!);
        Assert.Equal(anaSofia.GuardianId, anaHockey.GuardianId);
        // AC-016-08: no hay dos vínculos activos equivalentes.
        await SendAsync(futsalAdmin, HttpMethod.Post, "/api/sports/guardian-links", new CreateGuardianLinkRequest(sofiaFutsal.EnrollmentId, "Ana", "ana@example.test"), HttpStatusCode.Conflict);
        // AC-016-11: otra disciplina no gestiona vínculos ajenos.
        await SendAsync(hockeyAdmin, HttpMethod.Post, "/api/sports/guardian-links", new CreateGuardianLinkRequest(otherFutsal.EnrollmentId, "Ana", "ana@example.test"), HttpStatusCode.NotFound);
        await SendAsync(hockeyAdmin, HttpMethod.Post, $"/api/sports/guardian-links/{anaTomas.Id}/revoke", new RevokeGuardianLinkRequest("fuera de ámbito"), HttpStatusCode.NotFound);
        Assert.Single((await hockeyAdmin.GetFromJsonAsync<List<GuardianLinkResponse>>("/api/sports/guardian-links", ct))!);
        // AC-016-12: el delegado lee todo el club pero no gestiona.
        Assert.Equal(6, (await clubDelegate.GetFromJsonAsync<List<GuardianLinkResponse>>("/api/sports/guardian-links", ct))!.Count);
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
        // AC-016-10: Lucía (mismo apellido) tiene su propio correo como contacto; la vista de Ana no la incluye (ver AC-016-09).

        // D3: varios responsables con vínculo vigente se muestran enmascarados y se elige uno.
        var start = await PostAsync<PortalAccessStartResponse>(guardian, "/api/portal/access/start", new PortalAccessStartRequest("club-portal", "40111222"), HttpStatusCode.OK);
        Assert.Equal(ExpectedMasks, start.Destinations.Select(x => x.MaskedEmail).ToArray());
        var challenge = await PostAsync<PortalCodeResponse>(guardian, "/api/portal/access/code",
            new PortalCodeRequest("club-portal", "40111222", start.Destinations[0].Id), HttpStatusCode.Accepted);
        var message = Assert.Single(mailbox.Messages);
        Assert.Equal("ana@example.test", message.To); Assert.Matches("^[0-9]{6}$", message.Code!);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guardian.GetAsync("/api/portal/fees", ct)).StatusCode);

        // AC-016-02 / AC-016-03: el código vale una sola vez.
        var wrong = message.Code! == "000000" ? "111111" : "000000";
        await SendAsync(guardian, HttpMethod.Post, "/api/portal/access/verify", new PortalVerifyRequest("club-portal", challenge.ChallengeId, wrong), HttpStatusCode.BadRequest);
        var me = await PostAsync<PortalMeResponse>(guardian, "/api/portal/access/verify", new PortalVerifyRequest("club-portal", challenge.ChallengeId, message.Code!), HttpStatusCode.OK);
        Assert.Equal("Ana Pérez", me.FullName); Assert.Equal("Club Portal", me.ClubName); Assert.Equal("club-portal", me.ClubSlug);
        using var thief = Client(factory);
        await SendAsync(thief, HttpMethod.Post, "/api/portal/access/verify", new PortalVerifyRequest("club-portal", challenge.ChallengeId, message.Code!), HttpStatusCode.BadRequest);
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
        Assert.Equal(2, preview.Items.Count); Assert.Equal(24000m, preview.Total); Assert.True(preview.OnlinePaymentAvailable); Assert.False(preview.SingleDiscipline);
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
        Assert.Equal("cambio de responsable", Assert.Single(history, x => x.RevokedAt is not null).RevocationReason);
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
        var mailbox = (TestEmailMailbox)factory.Services.GetRequiredService<IEmailDelivery>();
        using var super = Client(factory); await LoginAsync(super, "admin@example.test", null);
        var club = await PostAsync<ClubResponse>(super, "/api/clubs", new CreateClubRequest("Club Limites", "club-limites"));
        await SendAsync(super, HttpMethod.Post, $"/api/clubs/{club.Id}/delegates/first", new CreateFirstDelegateRequest("delegate-limites@example.test", Password), HttpStatusCode.Created);
        using var clubDelegate = Client(factory); await LoginAsync(clubDelegate, "delegate-limites@example.test", "club-limites");
        var discipline = await PostAsync<DisciplineResponse>(clubDelegate, "/api/tenant/disciplines", new CreateDisciplineRequest("Voley", "voley"));
        await SendAsync(super, HttpMethod.Post, $"/api/clubs/{club.Id}/disciplines/{discipline.Id}/administrators/first",
            new CreateFirstDisciplineAdministratorRequest("voley-limites@example.test", Password), HttpStatusCode.Created);
        using var admin = Client(factory); await LoginAsync(admin, "voley-limites@example.test", "club-limites");
        var category = await PostAsync<SportsCategoryResponse>(admin, "/api/sports/categories", new CreateSportsCategoryRequest("Sub 16"));
        var enrollment = await PostAsync<PlayerEnrollmentResponse>(admin, "/api/sports/enrollments", new CreatePlayerEnrollmentRequest("41222333", "Juana", "Gómez", category.Id, Guardians: [new EnrollmentGuardianRequest("Marta Gómez", "marta@example.test")]));

        using var guardian = Client(factory);
        var destination = (await PostAsync<PortalAccessStartResponse>(guardian, "/api/portal/access/start", new PortalAccessStartRequest("club-limites", "41222333"), HttpStatusCode.OK)).Destinations.Single().Id;
        var request = new PortalCodeRequest("club-limites", "41222333", destination);

        // 5 intentos fallidos bloquean el código aunque después se ingrese el correcto.
        var first = await PostAsync<PortalCodeResponse>(guardian, "/api/portal/access/code", request, HttpStatusCode.Accepted);
        var code = Assert.Single(mailbox.Messages).Code!; var wrong = code == "000000" ? "111111" : "000000";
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
                var stale = mailbox.Messages[1].Code!;
                await SendAsync(guardian, HttpMethod.Post, "/api/portal/access/verify", new PortalVerifyRequest("club-limites", previous.ChallengeId, stale), HttpStatusCode.BadRequest);
            }
            previous = issued;
        }
        Assert.Equal(5, mailbox.Messages.Count);
        _time.Advance(TimeSpan.FromSeconds(61));
        await SendAsync(guardian, HttpMethod.Post, "/api/portal/access/code", request, HttpStatusCode.Accepted);
        Assert.Equal(5, mailbox.Messages.Count);

        // El último código vigente sigue funcionando; la sesión cae a los 30 min sin actividad.
        await SendAsync(guardian, HttpMethod.Post, "/api/portal/access/verify", new PortalVerifyRequest("club-limites", previous!.ChallengeId, mailbox.Messages[0].Code!), HttpStatusCode.OK);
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
        Assert.DoesNotContain(mailbox.Messages.Select(x => x.Code!), hashes.Contains);
    }

    [Fact]
    [Trait("SPEC", "SPEC-013;SPEC-016")]
    [Trait("AC", "AC-016-02;AC-016-04")]
    public async Task MinimalNotificationsRespectCatalogVerificationAndPreferences()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreateFactory();
        var mailbox = (TestEmailMailbox)factory.Services.GetRequiredService<IEmailDelivery>();
        using var super = Client(factory); await LoginAsync(super, "admin@example.test", null);
        var club = await PostAsync<ClubResponse>(super, "/api/clubs", new CreateClubRequest("Club Avisos", "club-avisos"));
        await SendAsync(super, HttpMethod.Post, $"/api/clubs/{club.Id}/delegates/first", new CreateFirstDelegateRequest("delegate-avisos@example.test", Password), HttpStatusCode.Created);
        using var clubDelegate = Client(factory); await LoginAsync(clubDelegate, "delegate-avisos@example.test", "club-avisos");
        var discipline = await PostAsync<DisciplineResponse>(clubDelegate, "/api/tenant/disciplines", new CreateDisciplineRequest("Rugby", "rugby"));
        await SendAsync(super, HttpMethod.Post, $"/api/clubs/{club.Id}/disciplines/{discipline.Id}/administrators/first",
            new CreateFirstDisciplineAdministratorRequest("rugby-avisos@example.test", Password), HttpStatusCode.Created);
        using var admin = Client(factory); await LoginAsync(admin, "rugby-avisos@example.test", "club-avisos");
        var category = await PostAsync<SportsCategoryResponse>(admin, "/api/sports/categories", new CreateSportsCategoryRequest("M15"));
        var enrollment = await PostAsync<PlayerEnrollmentResponse>(admin, "/api/sports/enrollments", new CreatePlayerEnrollmentRequest("43111222", "Bruno", "Díaz", category.Id, Guardians: [new EnrollmentGuardianRequest("Ana Díaz", "ana.avisos@example.test"), new EnrollmentGuardianRequest("Beto Díaz", "beto.avisos@example.test")]));
        await SendAsync(admin, HttpMethod.Put, "/api/billing/configuration", new UpdateBillingConfigurationRequest(3, 10, 0), HttpStatusCode.OK);
        await SendAsync(admin, HttpMethod.Put, $"/api/billing/categories/{category.Id}/price", new UpdateCategoryPriceRequest(5000m), HttpStatusCode.OK);
        await new BillingGenerationCoordinator(factory.Services.GetRequiredService<IServiceScopeFactory>(),
            new FixedTimeProvider(new DateTimeOffset(2027, 1, 3, 6, 0, 0, TimeSpan.Zero)), NullLogger<BillingGenerationCoordinator>.Instance).ScanAsync(ct);
        var fee = Assert.Single((await admin.GetFromJsonAsync<List<FeeResponse>>("/api/billing/fees", ct))!);
        var ana = (await admin.GetFromJsonAsync<List<GuardianLinkResponse>>("/api/sports/guardian-links", ct))!.Single(x => x.GuardianEmail == "ana.avisos@example.test");

        // Código de acceso: crítico, siempre se envía y no se puede desactivar.
        using var guardian = Client(factory);
        var start = await PostAsync<PortalAccessStartResponse>(guardian, "/api/portal/access/start", new PortalAccessStartRequest("club-avisos", "43111222"), HttpStatusCode.OK);
        var challenge = await PostAsync<PortalCodeResponse>(guardian, "/api/portal/access/code",
            new PortalCodeRequest("club-avisos", "43111222", start.Destinations.First(x => x.MaskedEmail.StartsWith('a')).Id), HttpStatusCode.Accepted);
        var access = Assert.Single(mailbox.Messages);
        Assert.Equal("guardian.access-code", access.Type); Assert.Contains(access.Code!, access.Body, StringComparison.Ordinal);
        await PostAsync<PortalMeResponse>(guardian, "/api/portal/access/verify", new PortalVerifyRequest("club-avisos", challenge.ChallengeId, access.Code!), HttpStatusCode.OK);
        var preferences = (await guardian.GetFromJsonAsync<List<PortalNotificationPreferenceResponse>>("/api/portal/notification-preferences", ct))!;
        Assert.Equal(3, preferences.Count); Assert.False(preferences.Single(x => x.Type == "payment.online.approved").Critical); Assert.True(preferences.Single(x => x.Type == "guardian.access-code").Critical);
        await SendAsync(guardian, HttpMethod.Put, "/api/portal/notification-preferences", new UpdatePortalNotificationPreferenceRequest("guardian.access-code", false), HttpStatusCode.UnprocessableEntity, portal: true);

        // Pago externo registrado: informativo, sólo a correos verificados (Beto nunca verificó el suyo).
        var paidOn = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires")).DateTime);
        var payment = await PayAsync(admin, "notice-key-0001", new RegisterExternalPaymentRequest([fee.Id], "Cash", null, paidOn, 5000m, null));
        var notice = mailbox.Messages[0];
        Assert.Equal("payment.external.registered", notice.Type); Assert.Equal("ana.avisos@example.test", notice.To);
        Assert.Contains("Bruno Díaz", notice.Body, StringComparison.Ordinal); Assert.Null(notice.Code);
        Assert.Equal(2, mailbox.Messages.Count);

        // El responsable desactiva el aviso informativo: el siguiente se omite y queda registrado como omitido.
        var updated = await PostOrPutAsync(guardian, new UpdatePortalNotificationPreferenceRequest("payment.external.registered", false));
        Assert.False(updated.Single(x => x.Type == "payment.external.registered").Enabled);
        await SendAsync(admin, HttpMethod.Post, $"/api/payments/{payment.Id}/reverse", new ReversePaymentRequest("Carga duplicada"), HttpStatusCode.OK);
        await PayAsync(admin, "notice-key-0002", new RegisterExternalPaymentRequest([fee.Id], "Cash", null, paidOn, 5000m, null));
        Assert.Equal(2, mailbox.Messages.Count);

        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString());
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("""SELECT "Type" || ':' || "Status" FROM notifications.deliveries WHERE "RecipientId" = @id ORDER BY "CreatedAt" """, connection);
        command.Parameters.AddWithValue("id", ana.GuardianId);
        var rows = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync(ct)) while (await reader.ReadAsync(ct)) rows.Add(reader.GetString(0));
        Assert.Equal(ExpectedDeliveries, rows);
    }

    [Fact]
    [Trait("SPEC", "SPEC-002;SPEC-003;SPEC-004;SPEC-008;SPEC-013;SPEC-016")]
    [Trait("Gate", "R5")]
    public async Task R5ClosureFlowFromRosterToFeeToPortalToExternalPaymentToReport()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreateFactory();
        var mailbox = (TestEmailMailbox)factory.Services.GetRequiredService<IEmailDelivery>();
        using var super = Client(factory); await LoginAsync(super, "admin@example.test", null);
        var club = await PostAsync<ClubResponse>(super, "/api/clubs", new CreateClubRequest("Club Piloto", "club-piloto"));
        await SendAsync(super, HttpMethod.Post, $"/api/clubs/{club.Id}/delegates/first", new CreateFirstDelegateRequest("delegate-piloto@example.test", Password), HttpStatusCode.Created);
        using var clubDelegate = Client(factory); await LoginAsync(clubDelegate, "delegate-piloto@example.test", "club-piloto");
        var discipline = await PostAsync<DisciplineResponse>(clubDelegate, "/api/tenant/disciplines", new CreateDisciplineRequest("Básquet", "basquet"));
        await SendAsync(super, HttpMethod.Post, $"/api/clubs/{club.Id}/disciplines/{discipline.Id}/administrators/first",
            new CreateFirstDisciplineAdministratorRequest("basquet-piloto@example.test", Password), HttpStatusCode.Created);
        using var admin = Client(factory); await LoginAsync(admin, "basquet-piloto@example.test", "club-piloto");

        // 1. Padrón.
        var category = await PostAsync<SportsCategoryResponse>(admin, "/api/sports/categories", new CreateSportsCategoryRequest("U17"));
        var enrollment = await PostAsync<PlayerEnrollmentResponse>(admin, "/api/sports/enrollments", new CreatePlayerEnrollmentRequest("44111222", "Valentina", "Ruiz", category.Id, Email: "jugador44111222@example.test"));
        // 2. Cuota automática.
        await SendAsync(admin, HttpMethod.Put, "/api/billing/configuration", new UpdateBillingConfigurationRequest(3, 10, 0), HttpStatusCode.OK);
        await SendAsync(admin, HttpMethod.Put, $"/api/billing/categories/{category.Id}/price", new UpdateCategoryPriceRequest(9500m), HttpStatusCode.OK);
        await new BillingGenerationCoordinator(factory.Services.GetRequiredService<IServiceScopeFactory>(),
            new FixedTimeProvider(new DateTimeOffset(2027, 1, 3, 6, 0, 0, TimeSpan.Zero)), NullLogger<BillingGenerationCoordinator>.Instance).ScanAsync(ct);
        var fee = Assert.Single((await admin.GetFromJsonAsync<List<FeeResponse>>("/api/billing/fees", ct))!);

        // 3. Consulta del responsable por DNI + OTP.
        using var guardian = Client(factory);
        var start = await PostAsync<PortalAccessStartResponse>(guardian, "/api/portal/access/start", new PortalAccessStartRequest("club-piloto", "44.111.222"), HttpStatusCode.OK);
        var challenge = await PostAsync<PortalCodeResponse>(guardian, "/api/portal/access/code", new PortalCodeRequest("club-piloto", "44111222", start.Destinations.Single().Id), HttpStatusCode.Accepted);
        await PostAsync<PortalMeResponse>(guardian, "/api/portal/access/verify", new PortalVerifyRequest("club-piloto", challenge.ChallengeId, mailbox.Messages[0].Code!), HttpStatusCode.OK);
        var debt = (await guardian.GetFromJsonAsync<PortalFeesResponse>("/api/portal/fees", ct))!;
        Assert.Equal(9500m, debt.TotalDue);
        var preview = await PostAsync<PortalPaymentPreviewResponse>(guardian, "/api/portal/payment-preview", new PortalPaymentPreviewRequest([fee.Id]), HttpStatusCode.OK, portal: true);
        Assert.Equal(9500m, preview.Total);

        // 4. Pago externo registrado por el club, con aviso al responsable.
        var paidOn = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires")).DateTime);
        var payment = await PayAsync(admin, "closure-key-0001", new RegisterExternalPaymentRequest([fee.Id], "BankTransfer", "CBU 1234", paidOn, preview.Total, null));
        Assert.Equal("payment.external.registered", mailbox.Messages[0].Type);
        debt = (await guardian.GetFromJsonAsync<PortalFeesResponse>("/api/portal/fees", ct))!;
        Assert.Equal(0m, debt.TotalDue); Assert.Equal("Paid", Assert.Single(Assert.Single(debt.Players).Fees).Status);
        // CON-030: el perfil muestra el DNI del jugador y el pago aparece en "Mis facturas".
        Assert.Equal("44111222", Assert.Single(debt.Players).Dni);
        var receipt = Assert.Single((await guardian.GetFromJsonAsync<List<PortalReceiptResponse>>("/api/portal/receipts", ct))!);
        Assert.Equal(payment.Id, receipt.PaymentId); Assert.Equal("BankTransfer", receipt.Method); Assert.Equal("External", receipt.Origin);
        Assert.Equal(9500m, receipt.Total); Assert.Equal(0m, receipt.ServiceCharge); Assert.Equal(fee.Id, Assert.Single(receipt.Items).FeeId);

        // 5. Reporte: la recaudación externa aparece en el tablero de la disciplina y en el consolidado del delegado.
        var dashboard = (await clubDelegate.GetFromJsonAsync<FinancialDashboardResponse>("/api/reporting/dashboard", ct))!;
        Assert.Equal(9500m, dashboard.Totals.CollectedExternal); Assert.Equal(0m, dashboard.Totals.CollectedOnline);

        // Corrección: una reversión reabre la deuda y retira la recaudación, conservando la historia.
        await SendAsync(admin, HttpMethod.Post, $"/api/payments/{payment.Id}/reverse", new ReversePaymentRequest("Transferencia rechazada"), HttpStatusCode.OK);
        Assert.Equal(9500m, (await guardian.GetFromJsonAsync<PortalFeesResponse>("/api/portal/fees", ct))!.TotalDue);
        Assert.Empty((await guardian.GetFromJsonAsync<List<PortalReceiptResponse>>("/api/portal/receipts", ct))!);
        Assert.Equal(0m, (await clubDelegate.GetFromJsonAsync<FinancialDashboardResponse>("/api/reporting/dashboard", ct))!.Totals.CollectedExternal);
        Assert.Equal("Reversed", Assert.Single((await clubDelegate.GetFromJsonAsync<List<PaymentResponse>>("/api/payments", ct))!).Status);
    }

    private static readonly string[] ExpectedDeliveries =
        ["guardian.access-code:Delivered", "payment.external.registered:Delivered", "payment.external.registered:SkippedByPreference"];

    private static async Task<List<PortalNotificationPreferenceResponse>> PostOrPutAsync(HttpClient guardian, UpdatePortalNotificationPreferenceRequest body)
    {
        var response = await SendAsync(guardian, HttpMethod.Put, "/api/portal/notification-preferences", body, HttpStatusCode.OK, portal: true);
        return (await response.Content.ReadFromJsonAsync<List<PortalNotificationPreferenceResponse>>(TestContext.Current.CancellationToken))!;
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
        builder.ConfigureTestServices(services => { services.RemoveAll<TimeProvider>(); services.AddSingleton<TimeProvider>(_time); });
    });
    private static HttpClient Client(WebApplicationFactory<Program> factory) => factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    private static async Task LoginAsync(HttpClient client, string email, string? clubSlug) =>
        await SendAsync(client, HttpMethod.Post, "/api/auth/session", new LoginRequest(email, Password), HttpStatusCode.OK);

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
