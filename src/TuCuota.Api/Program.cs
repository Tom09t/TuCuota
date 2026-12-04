using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;
using System.Security.Claims;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.OpenApi;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using TuCuota.Api.Contracts;
using TuCuota.Api.Health;
using TuCuota.Api.Authentication;
using TuCuota.Api.Observability;
using TuCuota.BuildingBlocks.Observability;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Access.Persistence;
using TuCuota.Modules.Access.Auditing;
using TuCuota.Modules.Access.Clubs;
using TuCuota.Modules.Access.Identity;
using TuCuota.Modules.Access.Reliability;
using TuCuota.Modules.Sports.Persistence;
using TuCuota.Api.Sports;
using TuCuota.Api.Billing;
using TuCuota.Api.Commercial;
using TuCuota.Modules.Commercial.Persistence;
using TuCuota.Modules.Billing.Persistence;
using TuCuota.Modules.Billing.Services;
using TuCuota.Api.Payments;
using TuCuota.Api.Reporting;
using TuCuota.Modules.Payments.Persistence;
using TuCuota.Api.Portal;
using TuCuota.Modules.Notifications.Persistence;

var builder = WebApplication.CreateBuilder(args);

// R6.8: `dotnet TuCuota.Api.dll migrate` aplica el esquema con la conexión administrativa y termina (pre-deploy del entorno de prueba).
if (args.Contains("migrate", StringComparer.Ordinal))
{
    await TuCuota.Api.Hosting.DatabaseMigrator.RunCommandAsync(builder.Configuration, builder.Environment, CancellationToken.None);
    return;
}

builder.Services.AddOpenApi(options => options.OpenApiVersion = OpenApiSpecVersion.OpenApi3_1);
builder.Services.AddAntiforgery(options => options.HeaderName = "X-CSRF-TOKEN");
builder.Services.AddRateLimiter(options => options.AddPolicy("administrative-login", context =>
    RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0,
            AutoReplenishment = true,
        })));
builder.Services.Configure<Microsoft.AspNetCore.RateLimiting.RateLimiterOptions>(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // R6.2: los webhooks de la pasarela son anónimos; se limita el volumen por origen.
    options.AddPolicy(TuCuota.Api.Payments.GatewayWebhookEndpoints.RateLimitPolicy, context =>
        RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 300, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true,
        }));
    options.AddPolicy(GuardianPortalEndpoints.RateLimitPolicy, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 30, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true,
            }));
});
builder.Services.AddScoped<AdministrativeCookieEvents>();
builder.Services.AddScoped<GuardianCookieEvents>();
builder.Services.AddSingleton<GuardianPortalSecurity>();
if (builder.Environment.IsDevelopment() || builder.Configuration.GetValue<bool>("TuCuota:Portal:UseTestMailbox"))
    builder.Services.AddSingleton<IEmailDelivery, TestEmailMailbox>();
else
    builder.Services.AddSingleton<IEmailDelivery, UnconfiguredEmailDelivery>();
builder.Services.AddSingleton<GuardianNotifier>();
builder.Services.AddSingleton<TuCuota.Api.Payments.ExternalPaymentNotifications>();
builder.Services.AddScoped<TuCuota.Api.Reconciliation.IncidentService>();
// R6.1: la pasarela se registra sólo si está configurada. Sin pasarela, el pago online queda deshabilitado (DEC-170).
// El simulador es el valor por defecto en Desarrollo; Mercado Pago (E1) se agrega en R6.4.
builder.Services.Configure<TuCuota.Api.Payments.OnlineCheckoutOptions>(builder.Configuration.GetSection("TuCuota:Payments"));
var gatewayProvider = builder.Configuration["TuCuota:Payments:Gateway"] ?? (builder.Environment.IsDevelopment() ? "Simulator" : null);
if (string.Equals(gatewayProvider, TuCuota.Modules.Payments.Domain.GatewayProviders.Simulator, StringComparison.Ordinal))
{
    var simulatorSecret = builder.Configuration["TuCuota:Payments:WebhookSecret"];
    builder.Services.AddSingleton(sp =>
    {
        var simulator = new TuCuota.Modules.Payments.Gateway.SimulatedPaymentGateway(sp.GetRequiredService<TimeProvider>());
        if (!string.IsNullOrEmpty(simulatorSecret)) simulator.WebhookSecret = simulatorSecret;
        return simulator;
    });
    builder.Services.AddSingleton<TuCuota.Modules.Payments.Gateway.IPaymentGateway>(sp => sp.GetRequiredService<TuCuota.Modules.Payments.Gateway.SimulatedPaymentGateway>());
    AddOnlinePayments(builder);
}
else if (string.Equals(gatewayProvider, TuCuota.Modules.Payments.Domain.GatewayProviders.MercadoPago, StringComparison.Ordinal))
{
    // R6.4: Checkout Pro (API de Orders). Credenciales fuera del repositorio; sin AllowLiveAccounts sólo opera con cuentas de prueba (DEC-170).
    var mercadoPago = builder.Configuration.GetSection("TuCuota:Payments:MercadoPago").Get<TuCuota.Modules.Payments.Gateway.MercadoPagoOptions>()
        ?? new TuCuota.Modules.Payments.Gateway.MercadoPagoOptions();
    mercadoPago.PublicBaseUrl ??= builder.Configuration["TuCuota:Payments:PublicBaseUrl"];
    if (string.IsNullOrWhiteSpace(builder.Configuration["TuCuota:Payments:WebhookSecret"]))
        throw new InvalidOperationException("TuCuota:Payments:WebhookSecret is required for the Mercado Pago gateway.");
    builder.Services.AddSingleton(mercadoPago);
    builder.Services.AddSingleton<TuCuota.Modules.Payments.Gateway.IPaymentGateway>(sp => new TuCuota.Modules.Payments.Gateway.MercadoPagoGateway(
        new HttpClient { BaseAddress = mercadoPago.ApiBaseUrl, Timeout = TimeSpan.FromSeconds(15) }, mercadoPago, sp.GetRequiredService<TimeProvider>()));
    AddOnlinePayments(builder);
}
else if (!string.IsNullOrWhiteSpace(gatewayProvider) && !string.Equals(gatewayProvider, "None", StringComparison.Ordinal))
{
    throw new InvalidOperationException($"Payment gateway '{gatewayProvider}' is not implemented yet.");
}
// Servicios comunes a cualquier pasarela configurada (R6.1–R6.6).
static void AddOnlinePayments(WebApplicationBuilder builder)
{
    builder.Services.AddSingleton<TuCuota.Api.Payments.GatewayTokenProtector>();
    builder.Services.AddScoped<TuCuota.Api.Payments.GatewayConnectionService>();
    builder.Services.AddScoped<TuCuota.Api.Payments.OnlineCheckoutService>();
    builder.Services.AddScoped<TuCuota.Api.Payments.Evidence.PaymentsNotices>();
    builder.Services.AddScoped<TuCuota.Api.Payments.Evidence.UncertainPaymentService>();
    builder.Services.AddScoped<TuCuota.Api.Reconciliation.ReconciliationService>();
    // R6.6 (E10): repositorio privado compatible con S3. Sin configuración no se aceptan evidencias ni resoluciones excepcionales.
    var evidence = builder.Configuration.GetSection("TuCuota:Payments:Evidence").Get<TuCuota.Api.Payments.Evidence.EvidenceStorageOptions>();
    if (evidence is { IsConfigured: true })
    {
        builder.Services.AddSingleton(evidence);
        builder.Services.AddSingleton<TuCuota.Api.Payments.Evidence.IEvidenceStore, TuCuota.Api.Payments.Evidence.S3EvidenceStore>();
        builder.Services.AddSingleton<TuCuota.Api.Payments.Evidence.EvidenceCipher>();
        builder.Services.AddScoped<TuCuota.Api.Payments.Evidence.EvidenceService>();
    }
    builder.Services.AddSingleton<TuCuota.Api.Payments.GatewayProcessor>();
    builder.Services.AddHostedService<TuCuota.Api.Payments.GatewayProcessorService>();
}
// Los nombres __Host- exigen HTTPS. Sólo en Desarrollo y con el indicador explícito se admiten sin prefijo,
// para probar el entorno local por HTTP (compose.yml). Fuera de Desarrollo el indicador se ignora.
var cookiePrefix = builder.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("TuCuota:AllowInsecureDevelopmentCookies")
    ? string.Empty : "__Host-";
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = cookiePrefix + "TuCuota.Admin";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.Path = "/";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = false;
        options.EventsType = typeof(AdministrativeCookieEvents);
        options.LoginPath = "/api/auth/session";
    })
    .AddCookie(GuardianAuthentication.Scheme, options =>
    {
        options.Cookie.Name = cookiePrefix + GuardianAuthentication.CookieName;
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.Path = "/";
        options.ExpireTimeSpan = TuCuota.Modules.Access.Guardians.GuardianPortalPolicy.AbsoluteLifetime;
        options.SlidingExpiration = false;
        options.EventsType = typeof(GuardianCookieEvents);
    });
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser().Build();
    options.AddPolicy("Superadministrator", policy => policy.RequireClaim(ClaimTypes.Role, "Superadministrator"));
    options.AddPolicy("ClubAdministrator", policy => policy.RequireClaim("identity_type", "tenant"));
    options.AddPolicy("Delegate", policy => policy.RequireClaim(ClaimTypes.Role, "Delegate"));
    options.AddPolicy("DisciplineAdministrator", policy => policy.RequireClaim(ClaimTypes.Role, "DisciplineAdministrator"));
    options.AddPolicy(GuardianAuthentication.Policy, policy => policy.AddAuthenticationSchemes(GuardianAuthentication.Scheme)
        .RequireAuthenticatedUser().RequireClaim("identity_type", "guardian"));
});
builder.Services
    .AddTuCuotaObservability(builder.Configuration, "TuCuota.Api")
    .WithTracing(tracing => tracing.AddAspNetCoreInstrumentation())
    .WithMetrics(metrics => metrics.AddAspNetCoreInstrumentation());
var healthChecks = builder.Services.AddHealthChecks();
builder.Services.AddScoped(_ => TenantContext.Global());
builder.Services.AddSingleton(new BillingClock(TimeProvider.System));

var connectionString = builder.Configuration.GetConnectionString("PostgreSql");
TuCuota.Api.Hosting.HostingExtensions.AddTuCuotaDataProtection(builder, connectionString);
builder.Services.AddDbContext<AccessDbContext>(options =>
    options.UseNpgsql(connectionString ?? "Host=localhost;Database=tucuota_unconfigured;Username=unconfigured;Password=unconfigured", npgsql =>
        npgsql.MigrationsHistoryTable("__ef_migrations_history", "access")));
builder.Services.AddDbContext<SportsDbContext>(options =>
    options.UseNpgsql(connectionString ?? "Host=localhost;Database=tucuota_unconfigured;Username=unconfigured;Password=unconfigured", npgsql =>
        npgsql.MigrationsHistoryTable("__ef_migrations_history", "sports")));
builder.Services.AddDbContext<BillingDbContext>(options =>
    options.UseNpgsql(connectionString ?? "Host=localhost;Database=tucuota_unconfigured;Username=unconfigured;Password=unconfigured", npgsql =>
        npgsql.MigrationsHistoryTable("__ef_migrations_history", "billing")));
builder.Services.AddDbContext<CommercialDbContext>(options =>
    options.UseNpgsql(connectionString ?? "Host=localhost;Database=tucuota_unconfigured;Username=unconfigured;Password=unconfigured", npgsql =>
        npgsql.MigrationsHistoryTable("__ef_migrations_history", "commercial")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDbContext<NotificationsDbContext>(options =>
    options.UseNpgsql(connectionString ?? "Host=localhost;Database=tucuota_unconfigured;Username=unconfigured;Password=unconfigured", npgsql =>
        npgsql.MigrationsHistoryTable("__ef_migrations_history", "notifications")));
builder.Services.AddDbContext<PaymentsDbContext>(options =>
    options.UseNpgsql(connectionString ?? "Host=localhost;Database=tucuota_unconfigured;Username=unconfigured;Password=unconfigured", npgsql =>
        npgsql.MigrationsHistoryTable("__ef_migrations_history", "payments")));
builder.Services.AddDbContext<TuCuota.Modules.Reconciliation.Persistence.ReconciliationDbContext>(options =>
    options.UseNpgsql(connectionString ?? "Host=localhost;Database=tucuota_unconfigured;Username=unconfigured;Password=unconfigured", npgsql =>
        npgsql.MigrationsHistoryTable("__ef_migrations_history", "reconciliation")));
if (!string.IsNullOrWhiteSpace(connectionString))
{
    healthChecks.AddCheck<PostgreSqlReadinessHealthCheck>("postgresql", tags: ["ready"]);
}

var app = builder.Build();

if (builder.Environment.IsDevelopment()
    && builder.Configuration.GetValue<bool>("TuCuota:ApplyDevelopmentMigrations")
    && !string.IsNullOrWhiteSpace(connectionString))
{
    // Con PostgreSqlAdmin se migra como administrador y la app usa el rol restringido, igual que en el entorno de prueba (R6.8).
    await TuCuota.Api.Hosting.DatabaseMigrator.ApplyAsync(builder.Configuration.GetConnectionString("PostgreSqlAdmin") ?? connectionString,
        builder.Configuration["TuCuota:Database:AppRolePassword"], CancellationToken.None);
    await using var scope = app.Services.CreateAsyncScope();
    await DevelopmentAdministratorBootstrap.ApplyAsync(scope.ServiceProvider, builder.Configuration);
}
// R6.8: en el entorno de prueba la app no arranca con un usuario de base que saltee RLS.
if (!string.IsNullOrWhiteSpace(connectionString)
    && builder.Configuration.GetValue("TuCuota:Database:RequireRestrictedRole", builder.Environment.IsEnvironment("Testing")))
{
    await TuCuota.Api.Hosting.DatabaseMigrator.EnsureRestrictedRuntimeRoleAsync(connectionString, CancellationToken.None);
}

TuCuota.Api.Hosting.HostingExtensions.UseTuCuotaForwardedHeaders(app);
app.UseMiddleware<CorrelationMiddleware>();
TuCuota.Api.Hosting.HostingExtensions.UseTuCuotaFrontend(app);
app.UseAuthentication();
app.Use(async (context, next) =>
{
    await next();
    var db = context.RequestServices.GetRequiredService<AccessDbContext>();
    if (db.Database.CurrentTransaction is not null)
    {
        if (context.Response.StatusCode < 400) await db.Database.CommitTransactionAsync(context.RequestAborted);
        else await db.Database.RollbackTransactionAsync(context.RequestAborted);
    }
});
app.UseAuthorization();
app.UseCommercialSuspensionGuard();
app.UseAntiforgery();
app.UseRateLimiter();
app.MapOpenApi().AllowAnonymous();
app.MapSportsEndpoints();
app.MapBillingEndpoints();
app.MapBenefitEndpoints();
app.MapCommercialEndpoints();
app.MapSettlementEndpoints();
app.MapRegularizationEndpoints();
app.MapPaymentEndpoints();
app.MapOnlineCheckoutEndpoints();
app.MapGatewayConnectionEndpoints();
TuCuota.Api.Payments.Evidence.UncertainPaymentEndpoints.MapUncertainPaymentEndpoints(app);
app.MapGatewayWebhookEndpoints();
app.MapReportingEndpoints();
TuCuota.Api.Reconciliation.ReconciliationEndpoints.MapReconciliationEndpoints(app);
app.MapGuardianLinkEndpoints();
app.MapGuardianPortalEndpoints();
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false,
    ResponseWriter = WriteHealthResponseAsync,
}).AllowAnonymous();
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
    ResponseWriter = WriteHealthResponseAsync,
}).AllowAnonymous();
app.MapGet("/api/system", () => Results.Ok(new SystemStatusResponse(
        "TuCuota.Api",
        "ready",
        string.IsNullOrWhiteSpace(connectionString) ? "not-configured" : "configured")))
    .WithName("GetSystemStatus")
    .Produces<SystemStatusResponse>().AllowAnonymous();
app.MapGet("/api/system/persistence", async (IServiceProvider services, CancellationToken cancellationToken) =>
{
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        return Results.Ok(new PersistenceStatusResponse("PostgreSQL", "access", false, null));
    }

    var db = services.GetRequiredService<AccessDbContext>();
    var canConnect = await db.Database.CanConnectAsync(cancellationToken);
    return Results.Ok(new PersistenceStatusResponse("PostgreSQL", "access", true, canConnect));
})
    .WithName("GetPersistenceStatus")
    .Produces<PersistenceStatusResponse>().AllowAnonymous();

app.MapGet("/api/auth/antiforgery", (HttpContext context, IAntiforgery antiforgery) =>
{
    var tokens = antiforgery.GetAndStoreTokens(context);
    return Results.Ok(new AntiforgeryTokenResponse(tokens.RequestToken!, tokens.HeaderName!));
}).AllowAnonymous().WithName("GetAntiforgeryToken").Produces<AntiforgeryTokenResponse>();

app.MapPost("/api/auth/password-recovery/request", async (RequestPasswordRecoveryRequest request, HttpContext context,
    IAntiforgery antiforgery, AccessDbContext db, IServiceScopeFactory scopes, CancellationToken cancellationToken) =>
{
    try { await antiforgery.ValidateRequestAsync(context); }
    catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    // Ingreso sin club (2026-12-04): se emite un enlace por cada club activo donde el correo tiene cuenta activa.
    var normalizedEmail = request.Email.Trim().ToUpperInvariant();
    if (normalizedEmail.Length is < 3 or > 320) return Results.Accepted();
    var entries = await db.AdministrativeLoginDirectory.AsNoTracking().Where(item => item.NormalizedEmail == normalizedEmail)
        .ToListAsync(cancellationToken);
    var clubIds = entries.Select(item => item.ClubId).Distinct().ToList();
    var activeClubs = await db.Clubs.AsNoTracking().Where(item => clubIds.Contains(item.Id) && item.IsActive).ToListAsync(cancellationToken);
    foreach (var club in activeClubs)
    {
        // El contexto de club no cambia dentro de una unidad de trabajo: cada club usa su propio alcance.
        await using var scope = scopes.CreateAsyncScope();
        var clubDb = scope.ServiceProvider.GetRequiredService<AccessDbContext>();
        await TenantDatabaseScope.BeginAsync(clubDb, scope.ServiceProvider.GetRequiredService<TenantContext>(), club.Id, cancellationToken);
        var account = await clubDb.AdministrativeAccounts.SingleOrDefaultAsync(
            item => item.NormalizedEmail == normalizedEmail && item.IsActive, cancellationToken);
        if (account is null) continue;
        var now = DateTimeOffset.UtcNow;
        // El club viaja dentro del token para restablecer sin pedirlo; sólo se guarda su hash.
        var rawToken = $"{club.Id:N}.{WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32))}";
        clubDb.PasswordRecoveryTokens.Add(new PasswordRecoveryToken
        {
            Id = Guid.NewGuid(), ClubId = club.Id, AccountId = account.Id, TokenHash = HashRecoveryToken(rawToken),
            CreatedAt = now, ExpiresAt = now.AddMinutes(30),
        });
        clubDb.OutboxMessages.Add(new OutboxMessage
        {
            MessageId = Guid.NewGuid(), ClubId = club.Id, MessageType = "access.password-recovery.requested",
            Payload = JsonSerializer.Serialize(new { account.Email, ClubSlug = club.Slug, ClubName = club.Name, Token = rawToken }),
            OccurredAt = now, AvailableAt = now, CorrelationId = context.TraceIdentifier,
        });
        clubDb.FunctionalAuditEvents.Add(CreateAudit(context, club.Id, account.Id.ToString(), "password-recovery", null,
            "administrative.password-recovery.requested", "AdministrativeAccount", account.Id.ToString(),
            new { account.Email }));
        await clubDb.SaveChangesAsync(cancellationToken);
        await clubDb.Database.CommitTransactionAsync(cancellationToken);
    }
    return Results.Accepted();
}).AllowAnonymous().RequireRateLimiting("administrative-login").WithName("RequestPasswordRecovery")
    .Produces(202).Produces(400).Produces(429);

app.MapPost("/api/auth/password-recovery/reset", async (ResetPasswordRequest request, HttpContext context,
    IAntiforgery antiforgery, AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken) =>
{
    try { await antiforgery.ValidateRequestAsync(context); }
    catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    if (request.NewPassword.Length is < 12 or > 200 || string.IsNullOrWhiteSpace(request.Token))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["password"] = ["Token o contraseña inválidos."] });
    var token = request.Token.Trim();
    var separator = token.IndexOf('.');
    if (separator <= 0 || !Guid.TryParseExact(token[..separator], "N", out var clubId))
        return Results.BadRequest(new { code = "invalid_or_expired_recovery_token" });
    var club = await db.Clubs.AsNoTracking().SingleOrDefaultAsync(item => item.Id == clubId && item.IsActive, cancellationToken);
    if (club is null) return Results.BadRequest(new { code = "invalid_or_expired_recovery_token" });
    await TenantDatabaseScope.BeginAsync(db, tenant, club.Id, cancellationToken);
    var now = DateTimeOffset.UtcNow;
    var tokenHash = HashRecoveryToken(token);
    var recovery = await db.PasswordRecoveryTokens.Include(item => item.Account).SingleOrDefaultAsync(
        item => item.TokenHash == tokenHash && item.UsedAt == null && item.ExpiresAt > now && item.Account.IsActive,
        cancellationToken);
    if (recovery is null) return Results.BadRequest(new { code = "invalid_or_expired_recovery_token" });
    recovery.UsedAt = now;
    recovery.Account.PasswordHash = new PasswordHasher<AdministrativeAccount>().HashPassword(recovery.Account, request.NewPassword);
    recovery.Account.SecurityStamp = Guid.NewGuid().ToString("N");
    recovery.Account.FailedLoginCount = 0;
    recovery.Account.LockoutEnd = null;
    await db.TenantAdministrativeSessions.Where(item => item.AccountId == recovery.AccountId && item.RevokedAt == null)
        .ExecuteUpdateAsync(updates => updates.SetProperty(item => item.RevokedAt, now), cancellationToken);
    db.FunctionalAuditEvents.Add(CreateAudit(context, club.Id, recovery.AccountId.ToString(), "password-recovery", null,
        "administrative.password-recovery.completed", "AdministrativeAccount", recovery.AccountId.ToString(),
        new { recovery.Account.Email }));
    await db.SaveChangesAsync(cancellationToken);
    return Results.NoContent();
}).AllowAnonymous().RequireRateLimiting("administrative-login").WithName("ResetPassword")
    .Produces(204).Produces(400).ProducesValidationProblem().Produces(429);

app.MapPost("/api/auth/session", async (LoginRequest request, HttpContext context, IAntiforgery antiforgery, AccessDbContext db, TenantContext tenant,
    IServiceScopeFactory scopes, CancellationToken cancellationToken) =>
{
    try { await antiforgery.ValidateRequestAsync(context); }
    catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    // Ingreso sin club (2026-12-04): el correo identifica al usuario y su rol. Si la contraseña coincide en más de un
    // ámbito (clubes y/o superadministración), se devuelven las opciones y el cliente repite el pedido con la elegida.
    // Las opciones sólo se revelan después de validar la contraseña.
    var normalizedEmail = request.Email.Trim().ToUpperInvariant();
    if (normalizedEmail.Length is < 3 or > 320 || string.IsNullOrEmpty(request.Password) || request.Password.Length > 200)
        return Results.Unauthorized();
    var choosingClub = request.ClubId is not null; var choosingSuper = request.Superadministrator == true;
    if (choosingClub && choosingSuper) return Results.Unauthorized();

    var administrator = choosingClub ? null : await db.PlatformAdministrators.SingleOrDefaultAsync(
        user => user.NormalizedEmail == normalizedEmail && user.IsActive, cancellationToken);
    var superMatches = administrator is not null && new PasswordHasher<PlatformAdministrator>().VerifyHashedPassword(
        administrator, administrator.PasswordHash, request.Password) != PasswordVerificationResult.Failed;

    var matches = new List<(Club Club, AdministrativeAccount Account, string? DisciplineName)>();
    if (!choosingSuper)
    {
        var entries = await db.AdministrativeLoginDirectory.AsNoTracking()
            .Where(item => item.NormalizedEmail == normalizedEmail && (request.ClubId == null || item.ClubId == request.ClubId))
            .ToListAsync(cancellationToken);
        var clubIds = entries.Select(item => item.ClubId).Distinct().ToList();
        var activeClubs = await db.Clubs.AsNoTracking().Where(item => clubIds.Contains(item.Id) && item.IsActive)
            .OrderBy(item => item.Name).ToListAsync(cancellationToken);
        foreach (var club in activeClubs)
        {
            // El contexto de club no cambia dentro de una unidad de trabajo: cada club se evalúa en su propio alcance.
            await using var scope = scopes.CreateAsyncScope();
            var clubDb = scope.ServiceProvider.GetRequiredService<AccessDbContext>();
            await TenantDatabaseScope.BeginAsync(clubDb, scope.ServiceProvider.GetRequiredService<TenantContext>(), club.Id, cancellationToken);
            var now = DateTimeOffset.UtcNow;
            var account = await clubDb.AdministrativeAccounts.SingleOrDefaultAsync(
                item => item.NormalizedEmail == normalizedEmail && item.IsActive, cancellationToken);
            if (account is null || account.LockoutEnd > now) continue;
            if (new PasswordHasher<AdministrativeAccount>().VerifyHashedPassword(account, account.PasswordHash, request.Password)
                == PasswordVerificationResult.Failed)
            {
                account.FailedLoginCount++;
                if (account.FailedLoginCount >= 5) { account.LockoutEnd = now.AddMinutes(15); account.FailedLoginCount = 0; }
                clubDb.FunctionalAuditEvents.Add(CreateAudit(context, club.Id, account.Id.ToString(), "delegate", null,
                    account.LockoutEnd is null ? "administrative.login.failed" : "administrative.login.locked",
                    "AdministrativeAccount", account.Id.ToString(), new { account.Email }, "rejected"));
                await clubDb.SaveChangesAsync(cancellationToken);
            }
            else
            {
                var disciplineName = account.DisciplineId is Guid disciplineId
                    ? await clubDb.Disciplines.AsNoTracking().Where(item => item.Id == disciplineId).Select(item => item.Name).SingleOrDefaultAsync(cancellationToken)
                    : null;
                matches.Add((club, account, disciplineName));
            }
            await clubDb.Database.CommitTransactionAsync(cancellationToken);
        }
    }

    if (matches.Count + (superMatches ? 1 : 0) > 1)
    {
        var choices = new List<LoginChoice>();
        if (superMatches) choices.Add(new LoginChoice(null, "Tu Cuota", "Superadministrator", null, true));
        choices.AddRange(matches.Select(item => new LoginChoice(item.Club.Id, item.Club.Name, item.Account.Role, item.DisciplineName, false)));
        return Results.Ok(new CurrentSessionResponse(false, null, Choices: choices));
    }

    if (matches.Count == 1)
    {
        var (club, account, _) = matches[0];
        await TenantDatabaseScope.BeginAsync(db, tenant, club.Id, cancellationToken);
        var tenantNow = DateTimeOffset.UtcNow;
        var tracked = await db.AdministrativeAccounts.SingleAsync(item => item.Id == account.Id, cancellationToken);
        tracked.FailedLoginCount = 0; tracked.LockoutEnd = null;
        var tenantSession = new TenantAdministrativeSession
        {
            Id = Guid.NewGuid(), ClubId = club.Id, AccountId = tracked.Id, SecurityStamp = tracked.SecurityStamp,
            CreatedAt = tenantNow, ExpiresAt = tenantNow.AddHours(8),
        };
        db.TenantAdministrativeSessions.Add(tenantSession);
        db.FunctionalAuditEvents.Add(CreateAudit(context, club.Id, tracked.Id.ToString(), "delegate", tenantSession.Id.ToString(),
            "administrative.login", "AdministrativeAccount", tracked.Id.ToString(), new { tracked.Email, tracked.Role }));
        await db.SaveChangesAsync(cancellationToken);
        var tenantIdentity = new ClaimsIdentity(CookieAuthenticationDefaults.AuthenticationScheme);
        tenantIdentity.AddClaim(new Claim(ClaimTypes.NameIdentifier, tracked.Id.ToString()));
        tenantIdentity.AddClaim(new Claim(ClaimTypes.Email, tracked.Email));
        tenantIdentity.AddClaim(new Claim(ClaimTypes.Role, tracked.Role));
        tenantIdentity.AddClaim(new Claim("identity_type", "tenant"));
        tenantIdentity.AddClaim(new Claim("club_id", club.Id.ToString()));
        tenantIdentity.AddClaim(new Claim("club_slug", club.Slug));
        if (tracked.DisciplineId is Guid disciplineId)
            tenantIdentity.AddClaim(new Claim("discipline_id", disciplineId.ToString()));
        tenantIdentity.AddClaim(new Claim("session_id", tenantSession.Id.ToString()));
        await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(tenantIdentity),
            new AuthenticationProperties { IsPersistent = false, ExpiresUtc = tenantSession.ExpiresAt });
        await db.Database.CommitTransactionAsync(cancellationToken);
        return Results.Ok(new CurrentSessionResponse(true, tracked.Email, tracked.Role, club.Id, club.Slug, tracked.DisciplineId));
    }

    if (!superMatches) return Results.Unauthorized();
    var sessionNow = DateTimeOffset.UtcNow;
    var session = new AdministrativeSession
    {
        Id = Guid.NewGuid(), AdministratorId = administrator!.Id, SecurityStamp = administrator.SecurityStamp,
        CreatedAt = sessionNow, ExpiresAt = sessionNow.AddHours(8),
    };
    db.AdministrativeSessions.Add(session);
    await db.SaveChangesAsync(cancellationToken);
    var identity = new ClaimsIdentity(CookieAuthenticationDefaults.AuthenticationScheme);
    identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, administrator.Id.ToString()));
    identity.AddClaim(new Claim(ClaimTypes.Email, administrator.Email));
    identity.AddClaim(new Claim(ClaimTypes.Role, "Superadministrator"));
    identity.AddClaim(new Claim("session_id", session.Id.ToString()));
    await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity),
        new Microsoft.AspNetCore.Authentication.AuthenticationProperties { IsPersistent = false, ExpiresUtc = session.ExpiresAt });
    return Results.Ok(new CurrentSessionResponse(true, administrator.Email, "Superadministrator"));
}).AllowAnonymous().RequireRateLimiting("administrative-login").WithName("CreateAdministrativeSession").Produces<CurrentSessionResponse>().Produces(400).Produces(401).Produces(429);

app.MapDelete("/api/auth/session", async (HttpContext context, IAntiforgery antiforgery, AccessDbContext db, CancellationToken cancellationToken) =>
{
    try { await antiforgery.ValidateRequestAsync(context); }
    catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    if (Guid.TryParse(context.User.FindFirstValue("session_id"), out var sessionId))
    {
        if (context.User.FindFirstValue("identity_type") == "tenant")
        {
            var session = await db.TenantAdministrativeSessions.SingleOrDefaultAsync(item => item.Id == sessionId, cancellationToken);
            if (session is not null) session.RevokedAt = DateTimeOffset.UtcNow;
        }
        else
        {
            var session = await db.AdministrativeSessions.SingleOrDefaultAsync(item => item.Id == sessionId, cancellationToken);
            if (session is not null) session.RevokedAt = DateTimeOffset.UtcNow;
        }
        await db.SaveChangesAsync(cancellationToken);
    }
    await context.SignOutAsync();
    return Results.NoContent();
}).WithName("DeleteAdministrativeSession").Produces(204).Produces(400);

app.MapGet("/api/auth/session", (ClaimsPrincipal user) => Results.Ok(
    new CurrentSessionResponse(true, user.FindFirstValue(ClaimTypes.Email), user.FindFirstValue(ClaimTypes.Role),
        Guid.TryParse(user.FindFirstValue("club_id"), out var clubId) ? clubId : null, user.FindFirstValue("club_slug"),
        Guid.TryParse(user.FindFirstValue("discipline_id"), out var disciplineId) ? disciplineId : null)))
    .WithName("GetAdministrativeSession").Produces<CurrentSessionResponse>();

var clubs = app.MapGroup("/api/clubs").RequireAuthorization("Superadministrator");
clubs.MapGet("/", async (AccessDbContext db, CancellationToken cancellationToken) =>
    Results.Ok(await db.Clubs.AsNoTracking().OrderBy(club => club.Name)
        .Select(club => new ClubResponse(club.Id, club.Name, club.Slug, club.IsActive, club.CreatedAt, club.UpdatedAt,
            club.InactivatedAt, club.ReactivatedAt))
        .ToListAsync(cancellationToken)))
    .WithName("ListClubs").Produces<List<ClubResponse>>();
var createClub = clubs.MapPost("/", async (CreateClubRequest request, HttpContext context, IAntiforgery antiforgery, AccessDbContext db,
    TenantContext tenant, CancellationToken cancellationToken) =>
{
    try { await antiforgery.ValidateRequestAsync(context); }
    catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    var name = request.Name.Trim();
    var slug = request.Slug.Trim().ToLowerInvariant();
    if (name.Length is < 2 or > 200 || slug.Length is < 2 or > 100
        || slug.Any(character => !(char.IsAsciiLetterOrDigit(character) || character == '-')))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["club"] = ["Nombre o slug inválido."] });
    // Alta completa (2026-12-04): el club se crea con sus disciplinas, el administrador del club (delegado general)
    // y el administrador de cada disciplina, todo en una sola transacción.
    var disciplines = new List<(string Name, string Slug, CreateFirstDisciplineAdministratorRequest? Administrator)>();
    foreach (var item in request.Disciplines ?? [])
    {
        if (NormalizeDiscipline(new CreateDisciplineRequest(item.Name, item.Slug)) is not { } normalized)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["disciplines"] = ["Nombre o slug de disciplina inválido."] });
        var candidate = normalized.Slug;
        // Los slugs generados dentro del mismo alta se desambiguan; los explícitos repetidos se rechazan abajo.
        if (!normalized.Explicit)
            for (var suffix = 2; disciplines.Any(existing => existing.Slug == candidate); suffix++) candidate = $"{normalized.Slug}-{suffix}";
        disciplines.Add((normalized.Name, candidate, item.Administrator));
    }
    if (disciplines.Count > 50 || disciplines.Select(item => item.Slug).Distinct().Count() != disciplines.Count)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["disciplines"] = ["Las disciplinas deben tener slugs distintos (hasta 50)."] });
    var credentials = new List<(string Email, string Password)>();
    if (request.ClubAdministrator is { } clubAdministrator) credentials.Add((clubAdministrator.Email.Trim(), clubAdministrator.Password));
    credentials.AddRange(disciplines.Where(item => item.Administrator is not null)
        .Select(item => (item.Administrator!.Email.Trim(), item.Administrator.Password)));
    if (credentials.Any(item => item.Email.Length is < 3 or > 320 || !item.Email.Contains('@') || item.Password.Length is < 12 or > 200))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["administrators"] = ["Correo o contraseña inválidos."] });
    if (credentials.Select(item => item.Email.ToUpperInvariant()).Distinct().Count() != credentials.Count)
        return Results.Conflict(new { code = "duplicate_email" });
    if (await db.Clubs.AnyAsync(club => club.Slug == slug, cancellationToken))
        return Results.Conflict(new { code = "duplicate_slug" });

    var now = DateTimeOffset.UtcNow;
    var actorId = context.User.FindFirstValue(ClaimTypes.NameIdentifier)!; var sessionId = context.User.FindFirstValue("session_id");
    var club = new Club
    {
        Id = Guid.NewGuid(), Name = name, Slug = slug, DisplayName = name, LogoUrl = null,
        PrimaryColor = "#28734F", SecondaryColor = "#F4F7F5", CoverImageUrl = null,
        IsActive = true, CreatedAt = now, UpdatedAt = now,
    };
    await TenantDatabaseScope.BeginAsync(db, tenant, club.Id, cancellationToken);
    db.Clubs.Add(club);
    // R6.8: con el rol restringido el RLS de la auditoría exige el ámbito del club nuevo (antes sólo pasaba como dueño o superusuario).
    await TenantDatabaseScope.BeginAsync(db, tenant, club.Id, cancellationToken);
    db.FunctionalAuditEvents.Add(new FunctionalAuditEvent
    {
        AuditId = Guid.NewGuid(), OccurredAt = now, ClubId = club.Id,
        ActorId = actorId, ActorType = "superadministrator",
        SessionId = sessionId, Module = "Access", Action = "club.created",
        ResourceType = "Club", ResourceId = club.Id.ToString(), Result = "succeeded",
        NewValues = JsonSerializer.Serialize(new { club.Name, club.Slug, club.IsActive }),
        CorrelationId = context.TraceIdentifier, Channel = "administrative-api", SchemaVersion = 1,
    });
    await db.SaveChangesAsync(cancellationToken);
    AdministrativeAccount NewAccount(string email, string password, string role, Guid? disciplineId)
    {
        var account = new AdministrativeAccount
        {
            Id = Guid.NewGuid(), ClubId = club.Id, DisciplineId = disciplineId, Email = email, NormalizedEmail = email.ToUpperInvariant(),
            PasswordHash = string.Empty, SecurityStamp = Guid.NewGuid().ToString("N"), Role = role, IsActive = true, CreatedAt = now,
        };
        account.PasswordHash = new PasswordHasher<AdministrativeAccount>().HashPassword(account, password);
        db.AdministrativeAccounts.Add(account);
        db.FunctionalAuditEvents.Add(CreateAudit(context, club.Id, actorId, "superadministrator", sessionId,
            role == "Delegate" ? "delegate.created" : "discipline-administrator.created", "AdministrativeAccount", account.Id.ToString(),
            new { account.Email, account.Role, account.DisciplineId, account.IsActive }));
        return account;
    }
    if (request.ClubAdministrator is { } delegateRequest) NewAccount(delegateRequest.Email.Trim(), delegateRequest.Password, "Delegate", null);
    foreach (var item in disciplines)
    {
        var discipline = NewDiscipline(club.Id, item.Name, item.Slug);
        db.Disciplines.Add(discipline);
        db.FunctionalAuditEvents.Add(CreateAudit(context, club.Id, actorId, "superadministrator", sessionId, "discipline.created", "Discipline",
            discipline.Id.ToString(), new { discipline.Name, discipline.Slug, discipline.IsActive }));
        await db.SaveChangesAsync(cancellationToken);
        if (item.Administrator is { } administrator)
            NewAccount(administrator.Email.Trim(), administrator.Password, "DisciplineAdministrator", discipline.Id);
    }
    await db.SaveChangesAsync(cancellationToken);
    await db.Database.CommitTransactionAsync(cancellationToken);
    return Results.Created($"/api/clubs/{club.Id}", new ClubResponse(club.Id, club.Name, club.Slug, club.IsActive,
        club.CreatedAt, club.UpdatedAt, club.InactivatedAt, club.ReactivatedAt));
});
createClub.WithName("CreateClub").Produces<ClubResponse>(201).Produces(400).Produces(409).ProducesValidationProblem();

var deactivateClub = clubs.MapPost("/{clubId:guid}/deactivate", async (Guid clubId, ClubStatusRequest request,
    HttpContext context, IAntiforgery antiforgery, AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken) =>
{
    try { await antiforgery.ValidateRequestAsync(context); }
    catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    var reason = request.Reason.Trim();
    if (reason.Length is < 3 or > 500)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = ["El motivo es obligatorio."] });
    var club = await db.Clubs.SingleOrDefaultAsync(item => item.Id == clubId, cancellationToken);
    if (club is null) return Results.NotFound();
    if (!club.IsActive) return Results.Conflict(new { code = "club_already_inactive" });
    await TenantDatabaseScope.BeginAsync(db, tenant, clubId, cancellationToken);
    var now = DateTimeOffset.UtcNow;
    club.IsActive = false; club.InactivatedAt = now; club.UpdatedAt = now;
    await db.TenantAdministrativeSessions.Where(item => item.RevokedAt == null)
        .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.RevokedAt, now), cancellationToken);
    db.FunctionalAuditEvents.Add(CreateAudit(context, clubId, context.User.FindFirstValue(ClaimTypes.NameIdentifier)!,
        "superadministrator", context.User.FindFirstValue("session_id"), "club.deactivated", "Club", clubId.ToString(),
        new { club.IsActive, club.InactivatedAt }, reason: reason));
    await db.SaveChangesAsync(cancellationToken); await db.Database.CommitTransactionAsync(cancellationToken);
    return Results.Ok(new ClubResponse(club.Id, club.Name, club.Slug, club.IsActive, club.CreatedAt, club.UpdatedAt,
        club.InactivatedAt, club.ReactivatedAt));
});
deactivateClub.WithName("DeactivateClub").Produces<ClubResponse>().Produces(400).Produces(404).Produces(409).ProducesValidationProblem();

var reactivateClub = clubs.MapPost("/{clubId:guid}/reactivate", async (Guid clubId, ClubStatusRequest request,
    HttpContext context, IAntiforgery antiforgery, AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken) =>
{
    try { await antiforgery.ValidateRequestAsync(context); }
    catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    var reason = request.Reason.Trim();
    if (reason.Length is < 3 or > 500)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = ["El motivo es obligatorio."] });
    var club = await db.Clubs.SingleOrDefaultAsync(item => item.Id == clubId, cancellationToken);
    if (club is null) return Results.NotFound();
    if (club.IsActive) return Results.Conflict(new { code = "club_already_active" });
    await TenantDatabaseScope.BeginAsync(db, tenant, clubId, cancellationToken);
    var now = DateTimeOffset.UtcNow;
    club.IsActive = true; club.ReactivatedAt = now; club.UpdatedAt = now;
    db.FunctionalAuditEvents.Add(CreateAudit(context, clubId, context.User.FindFirstValue(ClaimTypes.NameIdentifier)!,
        "superadministrator", context.User.FindFirstValue("session_id"), "club.reactivated", "Club", clubId.ToString(),
        new { club.IsActive, club.ReactivatedAt }, reason: reason));
    await db.SaveChangesAsync(cancellationToken); await db.Database.CommitTransactionAsync(cancellationToken);
    return Results.Ok(new ClubResponse(club.Id, club.Name, club.Slug, club.IsActive, club.CreatedAt, club.UpdatedAt,
        club.InactivatedAt, club.ReactivatedAt));
});
reactivateClub.WithName("ReactivateClub").Produces<ClubResponse>().Produces(400).Produces(404).Produces(409).ProducesValidationProblem();

var createFirstDelegate = clubs.MapPost("/{clubId:guid}/delegates/first", async (
    Guid clubId, CreateFirstDelegateRequest request, HttpContext context, IAntiforgery antiforgery,
    AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken) =>
{
    try { await antiforgery.ValidateRequestAsync(context); }
    catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    var club = await db.Clubs.AsNoTracking().SingleOrDefaultAsync(item => item.Id == clubId && item.IsActive, cancellationToken);
    if (club is null) return Results.NotFound();
    var email = request.Email.Trim();
    if (email.Length is < 3 or > 320 || !email.Contains('@') || request.Password.Length is < 12 or > 200)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["delegate"] = ["Correo o contraseña inválidos."] });
    await TenantDatabaseScope.BeginAsync(db, tenant, clubId, cancellationToken);
    if (await db.AdministrativeAccounts.AnyAsync(item => item.Role == "Delegate", cancellationToken))
        return Results.Conflict(new { code = "first_delegate_already_exists" });
    var normalizedEmail = email.ToUpperInvariant();
    if (await db.AdministrativeAccounts.AnyAsync(item => item.NormalizedEmail == normalizedEmail, cancellationToken))
        return Results.Conflict(new { code = "duplicate_email" });
    var now = DateTimeOffset.UtcNow;
    var account = new AdministrativeAccount
    {
        Id = Guid.NewGuid(), ClubId = clubId, Email = email, NormalizedEmail = normalizedEmail,
        PasswordHash = string.Empty, SecurityStamp = Guid.NewGuid().ToString("N"), Role = "Delegate",
        IsActive = true, CreatedAt = now,
    };
    account.PasswordHash = new PasswordHasher<AdministrativeAccount>().HashPassword(account, request.Password);
    db.AdministrativeAccounts.Add(account);
    db.FunctionalAuditEvents.Add(CreateAudit(context, clubId, context.User.FindFirstValue(ClaimTypes.NameIdentifier)!,
        "superadministrator", context.User.FindFirstValue("session_id"), "delegate.created", "AdministrativeAccount",
        account.Id.ToString(), new { account.Email, account.Role, account.IsActive }));
    await db.SaveChangesAsync(cancellationToken);
    await db.Database.CommitTransactionAsync(cancellationToken);
    return Results.Created($"/api/tenant/delegates/{account.Id}",
        new AdministrativeAccountResponse(account.Id, account.ClubId, account.DisciplineId, account.Email, account.Role, account.IsActive, account.CreatedAt));
});
createFirstDelegate.WithName("CreateFirstDelegate").Produces<AdministrativeAccountResponse>(201)
    .Produces(400).Produces(404).Produces(409).ProducesValidationProblem();

var tenantApi = app.MapGroup("/api/tenant").RequireAuthorization("ClubAdministrator", "Delegate");
tenantApi.MapGet("/delegates", async (AccessDbContext db, CancellationToken cancellationToken) =>
    Results.Ok(await db.AdministrativeAccounts.AsNoTracking().Where(item => item.Role == "Delegate")
        .OrderBy(item => item.Email)
        .Select(item => new AdministrativeAccountResponse(item.Id, item.ClubId, item.DisciplineId, item.Email, item.Role, item.IsActive, item.CreatedAt))
        .ToListAsync(cancellationToken)))
    .WithName("ListTenantDelegates").Produces<List<AdministrativeAccountResponse>>();

var createDelegate = tenantApi.MapPost("/delegates", async (CreateFirstDelegateRequest request, HttpContext context,
    IAntiforgery antiforgery, AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken) =>
{
    try { await antiforgery.ValidateRequestAsync(context); }
    catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    var email = request.Email.Trim();
    if (email.Length is < 3 or > 320 || !email.Contains('@') || request.Password.Length is < 12 or > 200)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["delegate"] = ["Correo o contraseña inválidos."] });
    var normalizedEmail = email.ToUpperInvariant();
    if (await db.AdministrativeAccounts.AnyAsync(item => item.NormalizedEmail == normalizedEmail, cancellationToken))
        return Results.Conflict(new { code = "duplicate_email" });
    var now = DateTimeOffset.UtcNow;
    var account = new AdministrativeAccount
    {
        Id = Guid.NewGuid(), ClubId = tenant.ClubId, Email = email, NormalizedEmail = normalizedEmail,
        PasswordHash = string.Empty, SecurityStamp = Guid.NewGuid().ToString("N"), Role = "Delegate",
        IsActive = true, CreatedAt = now,
    };
    account.PasswordHash = new PasswordHasher<AdministrativeAccount>().HashPassword(account, request.Password);
    db.AdministrativeAccounts.Add(account);
    db.FunctionalAuditEvents.Add(CreateAudit(context, tenant.ClubId, context.User.FindFirstValue(ClaimTypes.NameIdentifier)!,
        "delegate", context.User.FindFirstValue("session_id"), "delegate.created", "AdministrativeAccount",
        account.Id.ToString(), new { account.Email, account.Role, account.IsActive }));
    await db.SaveChangesAsync(cancellationToken);
    return Results.Created($"/api/tenant/delegates/{account.Id}",
        new AdministrativeAccountResponse(account.Id, account.ClubId, account.DisciplineId, account.Email, account.Role, account.IsActive, account.CreatedAt));
});
createDelegate.WithName("CreateTenantDelegate").Produces<AdministrativeAccountResponse>(201)
    .Produces(400).Produces(409).ProducesValidationProblem();

var deactivateDelegate = tenantApi.MapPost("/delegates/{accountId:guid}/deactivate", async (Guid accountId,
    DelegateStatusRequest request, HttpContext context, IAntiforgery antiforgery, AccessDbContext db,
    TenantContext tenant, CancellationToken cancellationToken) =>
{
    try { await antiforgery.ValidateRequestAsync(context); }
    catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    var reason = request.Reason.Trim();
    if (reason.Length is < 3 or > 500)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = ["El motivo es obligatorio."] });
    await db.Database.ExecuteSqlRawAsync("LOCK TABLE access.administrative_accounts IN SHARE ROW EXCLUSIVE MODE", cancellationToken);
    var account = await db.AdministrativeAccounts.SingleOrDefaultAsync(item => item.Id == accountId && item.Role == "Delegate", cancellationToken);
    if (account is null) return Results.NotFound();
    if (!account.IsActive) return Results.Conflict(new { code = "delegate_already_inactive" });
    if (await db.AdministrativeAccounts.CountAsync(item => item.Role == "Delegate" && item.IsActive, cancellationToken) <= 1)
        return Results.Conflict(new { code = "last_active_delegate" });
    var now = DateTimeOffset.UtcNow;
    account.IsActive = false; account.SecurityStamp = Guid.NewGuid().ToString("N");
    await db.TenantAdministrativeSessions.Where(item => item.AccountId == account.Id && item.RevokedAt == null)
        .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.RevokedAt, now), cancellationToken);
    db.FunctionalAuditEvents.Add(CreateAudit(context, tenant.ClubId, context.User.FindFirstValue(ClaimTypes.NameIdentifier)!,
        "delegate", context.User.FindFirstValue("session_id"), "delegate.deactivated", "AdministrativeAccount",
        account.Id.ToString(), new { account.Email, account.IsActive }, reason: reason));
    await db.SaveChangesAsync(cancellationToken);
    return Results.NoContent();
});
deactivateDelegate.WithName("DeactivateTenantDelegate").Produces(204).Produces(400).Produces(404).Produces(409).ProducesValidationProblem();

var exceptionalDeactivate = clubs.MapPost("/{clubId:guid}/delegates/{accountId:guid}/deactivate-exception", async (
    Guid clubId, Guid accountId, DelegateStatusRequest request, HttpContext context, IAntiforgery antiforgery,
    AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken) =>
{
    try { await antiforgery.ValidateRequestAsync(context); }
    catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    var reason = request.Reason.Trim();
    if (reason.Length is < 10 or > 500)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = ["La excepción exige un motivo de al menos 10 caracteres."] });
    if (!await db.Clubs.AnyAsync(item => item.Id == clubId, cancellationToken)) return Results.NotFound();
    await TenantDatabaseScope.BeginAsync(db, tenant, clubId, cancellationToken);
    await db.Database.ExecuteSqlRawAsync("LOCK TABLE access.administrative_accounts IN SHARE ROW EXCLUSIVE MODE", cancellationToken);
    var account = await db.AdministrativeAccounts.SingleOrDefaultAsync(item => item.Id == accountId && item.Role == "Delegate", cancellationToken);
    if (account is null) return Results.NotFound();
    if (!account.IsActive) return Results.Conflict(new { code = "delegate_already_inactive" });
    var now = DateTimeOffset.UtcNow;
    account.IsActive = false; account.SecurityStamp = Guid.NewGuid().ToString("N");
    await db.TenantAdministrativeSessions.Where(item => item.AccountId == account.Id && item.RevokedAt == null)
        .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.RevokedAt, now), cancellationToken);
    db.FunctionalAuditEvents.Add(CreateAudit(context, clubId, context.User.FindFirstValue(ClaimTypes.NameIdentifier)!,
        "superadministrator", context.User.FindFirstValue("session_id"), "delegate.deactivated.exception",
        "AdministrativeAccount", account.Id.ToString(), new { account.Email, account.IsActive }, reason: reason));
    await db.SaveChangesAsync(cancellationToken); await db.Database.CommitTransactionAsync(cancellationToken);
    return Results.NoContent();
});
exceptionalDeactivate.WithName("ExceptionallyDeactivateDelegate").Produces(204).Produces(400).Produces(404).Produces(409).ProducesValidationProblem();

var restoreDelegate = clubs.MapPost("/{clubId:guid}/delegates/{accountId:guid}/restore", async (
    Guid clubId, Guid accountId, DelegateStatusRequest request, HttpContext context, IAntiforgery antiforgery,
    AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken) =>
{
    try { await antiforgery.ValidateRequestAsync(context); }
    catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    var reason = request.Reason.Trim();
    if (reason.Length is < 3 or > 500)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = ["El motivo es obligatorio."] });
    if (!await db.Clubs.AnyAsync(item => item.Id == clubId, cancellationToken)) return Results.NotFound();
    await TenantDatabaseScope.BeginAsync(db, tenant, clubId, cancellationToken);
    var account = await db.AdministrativeAccounts.SingleOrDefaultAsync(item => item.Id == accountId && item.Role == "Delegate", cancellationToken);
    if (account is null) return Results.NotFound();
    if (account.IsActive) return Results.Conflict(new { code = "delegate_already_active" });
    account.IsActive = true; account.SecurityStamp = Guid.NewGuid().ToString("N"); account.LockoutEnd = null; account.FailedLoginCount = 0;
    db.FunctionalAuditEvents.Add(CreateAudit(context, clubId, context.User.FindFirstValue(ClaimTypes.NameIdentifier)!,
        "superadministrator", context.User.FindFirstValue("session_id"), "delegate.restored",
        "AdministrativeAccount", account.Id.ToString(), new { account.Email, account.IsActive }, reason: reason));
    await db.SaveChangesAsync(cancellationToken); await db.Database.CommitTransactionAsync(cancellationToken);
    return Results.NoContent();
});
restoreDelegate.WithName("RestoreDelegate").Produces(204).Produces(400).Produces(404).Produces(409).ProducesValidationProblem();

tenantApi.MapGet("/disciplines", async (AccessDbContext db, CancellationToken cancellationToken) =>
    Results.Ok(await db.Disciplines.AsNoTracking().OrderBy(item => item.Name)
        .Select(item => new DisciplineResponse(item.Id, item.ClubId, item.Name, item.Slug, item.IsActive,
            item.CreatedAt, item.UpdatedAt, item.InactivatedAt, item.ReactivatedAt)).ToListAsync(cancellationToken)))
    .WithName("ListTenantDisciplines").Produces<List<DisciplineResponse>>();

var createTenantDiscipline = tenantApi.MapPost("/disciplines", async (CreateDisciplineRequest request,
    HttpContext context, IAntiforgery antiforgery, AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken) =>
{
    try { await antiforgery.ValidateRequestAsync(context); }
    catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    var normalized = NormalizeDiscipline(request);
    if (normalized is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["discipline"] = ["Nombre o slug inválido."] });
    var (name, requestedSlug, explicitSlug) = normalized.Value;
    if (await AvailableDisciplineSlugAsync(db, requestedSlug, explicitSlug, cancellationToken) is not { } slug)
        return Results.Conflict(new { code = "duplicate_discipline_slug" });
    var discipline = NewDiscipline(tenant.ClubId, name, slug);
    db.Disciplines.Add(discipline);
    db.FunctionalAuditEvents.Add(CreateAudit(context, tenant.ClubId, context.User.FindFirstValue(ClaimTypes.NameIdentifier)!,
        "delegate", context.User.FindFirstValue("session_id"), "discipline.created", "Discipline", discipline.Id.ToString(),
        new { discipline.Name, discipline.Slug, discipline.IsActive }));
    await db.SaveChangesAsync(cancellationToken);
    return Results.Created($"/api/tenant/disciplines/{discipline.Id}", ToDisciplineResponse(discipline));
});
createTenantDiscipline.WithName("CreateTenantDiscipline").Produces<DisciplineResponse>(201).Produces(400).Produces(409).ProducesValidationProblem();

clubs.MapGet("/{clubId:guid}/disciplines", async (Guid clubId, AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken) =>
{
    if (!await db.Clubs.AnyAsync(item => item.Id == clubId, cancellationToken)) return Results.NotFound();
    await TenantDatabaseScope.BeginAsync(db, tenant, clubId, cancellationToken);
    var values = await db.Disciplines.AsNoTracking().OrderBy(item => item.Name)
        .Select(item => new DisciplineResponse(item.Id, item.ClubId, item.Name, item.Slug, item.IsActive,
            item.CreatedAt, item.UpdatedAt, item.InactivatedAt, item.ReactivatedAt)).ToListAsync(cancellationToken);
    await db.Database.CommitTransactionAsync(cancellationToken);
    return Results.Ok(values);
}).WithName("ListClubDisciplines").Produces<List<DisciplineResponse>>().Produces(404);

var createGlobalDiscipline = clubs.MapPost("/{clubId:guid}/disciplines", async (Guid clubId, CreateDisciplineRequest request,
    HttpContext context, IAntiforgery antiforgery, AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken) =>
{
    try { await antiforgery.ValidateRequestAsync(context); }
    catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    if (!await db.Clubs.AnyAsync(item => item.Id == clubId && item.IsActive, cancellationToken)) return Results.NotFound();
    var normalized = NormalizeDiscipline(request);
    if (normalized is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["discipline"] = ["Nombre o slug inválido."] });
    await TenantDatabaseScope.BeginAsync(db, tenant, clubId, cancellationToken);
    var (name, requestedSlug, explicitSlug) = normalized.Value;
    if (await AvailableDisciplineSlugAsync(db, requestedSlug, explicitSlug, cancellationToken) is not { } slug)
        return Results.Conflict(new { code = "duplicate_discipline_slug" });
    var discipline = NewDiscipline(clubId, name, slug);
    db.Disciplines.Add(discipline);
    db.FunctionalAuditEvents.Add(CreateAudit(context, clubId, context.User.FindFirstValue(ClaimTypes.NameIdentifier)!,
        "superadministrator", context.User.FindFirstValue("session_id"), "discipline.created", "Discipline",
        discipline.Id.ToString(), new { discipline.Name, discipline.Slug, discipline.IsActive }));
    await db.SaveChangesAsync(cancellationToken); await db.Database.CommitTransactionAsync(cancellationToken);
    return Results.Created($"/api/clubs/{clubId}/disciplines/{discipline.Id}", ToDisciplineResponse(discipline));
});
createGlobalDiscipline.WithName("CreateClubDiscipline").Produces<DisciplineResponse>(201).Produces(400).Produces(404).Produces(409).ProducesValidationProblem();

var changeDisciplineStatus = async (Guid clubId, Guid disciplineId, bool activate, DisciplineStatusRequest request,
    HttpContext context, IAntiforgery antiforgery, AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken) =>
{
    try { await antiforgery.ValidateRequestAsync(context); }
    catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    var reason = request.Reason.Trim();
    if (reason.Length is < 3 or > 500)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = ["El motivo es obligatorio."] });
    if (!await db.Clubs.AnyAsync(item => item.Id == clubId, cancellationToken)) return Results.NotFound();
    await TenantDatabaseScope.BeginAsync(db, tenant, clubId, cancellationToken);
    var discipline = await db.Disciplines.SingleOrDefaultAsync(item => item.Id == disciplineId, cancellationToken);
    if (discipline is null) return Results.NotFound();
    if (discipline.IsActive == activate) return Results.Conflict(new { code = activate ? "discipline_already_active" : "discipline_already_inactive" });
    var now = DateTimeOffset.UtcNow;
    discipline.IsActive = activate; discipline.UpdatedAt = now;
    if (activate) discipline.ReactivatedAt = now; else discipline.InactivatedAt = now;
    db.FunctionalAuditEvents.Add(CreateAudit(context, clubId, context.User.FindFirstValue(ClaimTypes.NameIdentifier)!,
        "superadministrator", context.User.FindFirstValue("session_id"), activate ? "discipline.reactivated" : "discipline.deactivated",
        "Discipline", discipline.Id.ToString(), new { discipline.Name, discipline.IsActive }, reason: reason));
    await db.SaveChangesAsync(cancellationToken); await db.Database.CommitTransactionAsync(cancellationToken);
    return Results.Ok(ToDisciplineResponse(discipline));
};

clubs.MapPost("/{clubId:guid}/disciplines/{disciplineId:guid}/deactivate", (Guid clubId, Guid disciplineId,
    DisciplineStatusRequest request, HttpContext context, IAntiforgery antiforgery, AccessDbContext db,
    TenantContext tenant, CancellationToken cancellationToken) => changeDisciplineStatus(clubId, disciplineId, false,
        request, context, antiforgery, db, tenant, cancellationToken))
    .WithName("DeactivateDiscipline").Produces<DisciplineResponse>().Produces(400).Produces(404).Produces(409).ProducesValidationProblem();
clubs.MapPost("/{clubId:guid}/disciplines/{disciplineId:guid}/reactivate", (Guid clubId, Guid disciplineId,
    DisciplineStatusRequest request, HttpContext context, IAntiforgery antiforgery, AccessDbContext db,
    TenantContext tenant, CancellationToken cancellationToken) => changeDisciplineStatus(clubId, disciplineId, true,
        request, context, antiforgery, db, tenant, cancellationToken))
    .WithName("ReactivateDiscipline").Produces<DisciplineResponse>().Produces(400).Produces(404).Produces(409).ProducesValidationProblem();

var createFirstDisciplineAdministrator = clubs.MapPost(
    "/{clubId:guid}/disciplines/{disciplineId:guid}/administrators/first", async (Guid clubId, Guid disciplineId,
    CreateFirstDisciplineAdministratorRequest request, HttpContext context, IAntiforgery antiforgery,
    AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken) =>
{
    try { await antiforgery.ValidateRequestAsync(context); }
    catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    if (!await db.Clubs.AnyAsync(item => item.Id == clubId && item.IsActive, cancellationToken)) return Results.NotFound();
    var email = request.Email.Trim();
    if (email.Length is < 3 or > 320 || !email.Contains('@') || request.Password.Length is < 12 or > 200)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["administrator"] = ["Correo o contraseña inválidos."] });
    await TenantDatabaseScope.BeginAsync(db, tenant, clubId, cancellationToken); tenant.SetDiscipline(clubId, disciplineId);
    if (!await db.Disciplines.AnyAsync(item => item.Id == disciplineId && item.IsActive, cancellationToken)) return Results.NotFound();
    if (await db.AdministrativeAccounts.AnyAsync(item => item.Role == "DisciplineAdministrator" && item.DisciplineId == disciplineId, cancellationToken))
        return Results.Conflict(new { code = "first_discipline_administrator_already_exists" });
    var normalizedEmail = email.ToUpperInvariant();
    if (await db.AdministrativeAccounts.AnyAsync(item => item.NormalizedEmail == normalizedEmail, cancellationToken))
        return Results.Conflict(new { code = "duplicate_email" });
    var account = new AdministrativeAccount
    {
        Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = disciplineId, Email = email, NormalizedEmail = normalizedEmail,
        PasswordHash = string.Empty, SecurityStamp = Guid.NewGuid().ToString("N"), Role = "DisciplineAdministrator",
        IsActive = true, CreatedAt = DateTimeOffset.UtcNow,
    };
    account.PasswordHash = new PasswordHasher<AdministrativeAccount>().HashPassword(account, request.Password);
    db.AdministrativeAccounts.Add(account);
    db.FunctionalAuditEvents.Add(CreateAudit(context, clubId, context.User.FindFirstValue(ClaimTypes.NameIdentifier)!,
        "superadministrator", context.User.FindFirstValue("session_id"), "discipline-administrator.created",
        "AdministrativeAccount", account.Id.ToString(), new { account.Email, account.Role, account.DisciplineId }));
    await db.SaveChangesAsync(cancellationToken); await db.Database.CommitTransactionAsync(cancellationToken);
    return Results.Created($"/api/discipline/administrators/{account.Id}",
        new AdministrativeAccountResponse(account.Id, account.ClubId, account.DisciplineId, account.Email,
            account.Role, account.IsActive, account.CreatedAt));
});
createFirstDisciplineAdministrator.WithName("CreateFirstDisciplineAdministrator")
    .Produces<AdministrativeAccountResponse>(201).Produces(400).Produces(404).Produces(409).ProducesValidationProblem();

var disciplineApi = app.MapGroup("/api/discipline").RequireAuthorization("ClubAdministrator", "DisciplineAdministrator");
disciplineApi.MapGet("/current", async (AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken) =>
{
    if (tenant.DisciplineId is not Guid disciplineId) return Results.Forbid();
    var discipline = await db.Disciplines.AsNoTracking().SingleOrDefaultAsync(item => item.Id == disciplineId, cancellationToken);
    return discipline is null ? Results.NotFound() : Results.Ok(ToDisciplineResponse(discipline));
}).WithName("GetCurrentDiscipline").Produces<DisciplineResponse>().Produces(403).Produces(404);

disciplineApi.MapGet("/administrators", async (AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken) =>
    Results.Ok(await db.AdministrativeAccounts.AsNoTracking()
        .Where(item => item.Role == "DisciplineAdministrator" && item.DisciplineId == tenant.DisciplineId)
        .OrderBy(item => item.Email)
        .Select(item => new AdministrativeAccountResponse(item.Id, item.ClubId, item.DisciplineId, item.Email,
            item.Role, item.IsActive, item.CreatedAt)).ToListAsync(cancellationToken)))
    .WithName("ListDisciplineAdministrators").Produces<List<AdministrativeAccountResponse>>();

tenantApi.MapPost("/disciplines/{disciplineId:guid}/administrators", (Guid disciplineId,
    CreateFirstDisciplineAdministratorRequest request, HttpContext context, IAntiforgery antiforgery,
    AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken) =>
    CreateAdditionalDisciplineAdministratorAsync(disciplineId, request, "delegate", context, antiforgery, db, tenant, cancellationToken))
    .WithName("CreateDisciplineAdministratorAsDelegate").Produces<AdministrativeAccountResponse>(201)
    .Produces(400).Produces(404).Produces(409).ProducesValidationProblem();

tenantApi.MapGet("/disciplines/{disciplineId:guid}/administrators", async (Guid disciplineId,
    AccessDbContext db, CancellationToken cancellationToken) =>
    Results.Ok(await db.AdministrativeAccounts.AsNoTracking()
        .Where(item => item.Role == "DisciplineAdministrator" && item.DisciplineId == disciplineId)
        .OrderBy(item => item.Email)
        .Select(item => new AdministrativeAccountResponse(item.Id, item.ClubId, item.DisciplineId, item.Email,
            item.Role, item.IsActive, item.CreatedAt)).ToListAsync(cancellationToken)))
    .WithName("ListDisciplineAdministratorsAsDelegate").Produces<List<AdministrativeAccountResponse>>();

disciplineApi.MapPost("/administrators", (CreateFirstDisciplineAdministratorRequest request, HttpContext context,
    IAntiforgery antiforgery, AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken) =>
    tenant.DisciplineId is Guid disciplineId
        ? CreateAdditionalDisciplineAdministratorAsync(disciplineId, request, "discipline-administrator", context,
            antiforgery, db, tenant, cancellationToken)
        : Task.FromResult<IResult>(Results.Forbid()))
    .WithName("CreateDisciplineAdministratorAsAdministrator").Produces<AdministrativeAccountResponse>(201)
    .Produces(400).Produces(403).Produces(404).Produces(409).ProducesValidationProblem();

tenantApi.MapPost("/disciplines/{disciplineId:guid}/administrators/{accountId:guid}/deactivate", (Guid disciplineId,
    Guid accountId, DelegateStatusRequest request, HttpContext context, IAntiforgery antiforgery, AccessDbContext db,
    TenantContext tenant, CancellationToken cancellationToken) => DeactivateDisciplineAdministratorAsync(disciplineId,
        accountId, request, "delegate", context, antiforgery, db, tenant, cancellationToken))
    .WithName("DeactivateDisciplineAdministratorAsDelegate").Produces(204).Produces(400).Produces(404).Produces(409).ProducesValidationProblem();

disciplineApi.MapPost("/administrators/{accountId:guid}/deactivate", (Guid accountId, DelegateStatusRequest request,
    HttpContext context, IAntiforgery antiforgery, AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken) =>
    tenant.DisciplineId is Guid disciplineId
        ? DeactivateDisciplineAdministratorAsync(disciplineId, accountId, request, "discipline-administrator", context,
            antiforgery, db, tenant, cancellationToken)
        : Task.FromResult<IResult>(Results.Forbid()))
    .WithName("DeactivateDisciplineAdministratorAsAdministrator").Produces(204).Produces(400).Produces(403).Produces(404).Produces(409).ProducesValidationProblem();

var exceptionalDisciplineAdministratorDeactivate = clubs.MapPost(
    "/{clubId:guid}/disciplines/{disciplineId:guid}/administrators/{accountId:guid}/deactivate-exception", async (
    Guid clubId, Guid disciplineId, Guid accountId, DelegateStatusRequest request, HttpContext context,
    IAntiforgery antiforgery, AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken) =>
{
    try { await antiforgery.ValidateRequestAsync(context); }
    catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    var reason = request.Reason.Trim();
    if (reason.Length is < 10 or > 500)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = ["La excepción exige un motivo de al menos 10 caracteres."] });
    if (!await db.Clubs.AnyAsync(item => item.Id == clubId, cancellationToken)) return Results.NotFound();
    await TenantDatabaseScope.BeginAsync(db, tenant, clubId, cancellationToken); tenant.SetDiscipline(clubId, disciplineId);
    await db.Database.ExecuteSqlRawAsync("LOCK TABLE access.administrative_accounts IN SHARE ROW EXCLUSIVE MODE", cancellationToken);
    var account = await db.AdministrativeAccounts.SingleOrDefaultAsync(item => item.Id == accountId
        && item.Role == "DisciplineAdministrator" && item.DisciplineId == disciplineId, cancellationToken);
    if (account is null) return Results.NotFound();
    if (!account.IsActive) return Results.Conflict(new { code = "administrator_already_inactive" });
    var now = DateTimeOffset.UtcNow;
    account.IsActive = false; account.SecurityStamp = Guid.NewGuid().ToString("N");
    await db.TenantAdministrativeSessions.Where(item => item.AccountId == account.Id && item.RevokedAt == null)
        .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.RevokedAt, now), cancellationToken);
    db.FunctionalAuditEvents.Add(CreateAudit(context, clubId, context.User.FindFirstValue(ClaimTypes.NameIdentifier)!,
        "superadministrator", context.User.FindFirstValue("session_id"), "discipline-administrator.deactivated.exception",
        "AdministrativeAccount", account.Id.ToString(), new { account.Email, account.DisciplineId, account.IsActive }, reason: reason));
    await db.SaveChangesAsync(cancellationToken); await db.Database.CommitTransactionAsync(cancellationToken);
    return Results.NoContent();
});
exceptionalDisciplineAdministratorDeactivate.WithName("ExceptionallyDeactivateDisciplineAdministrator")
    .Produces(204).Produces(400).Produces(404).Produces(409).ProducesValidationProblem();

var restoreDisciplineAdministrator = clubs.MapPost(
    "/{clubId:guid}/disciplines/{disciplineId:guid}/administrators/{accountId:guid}/restore", async (
    Guid clubId, Guid disciplineId, Guid accountId, DelegateStatusRequest request, HttpContext context,
    IAntiforgery antiforgery, AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken) =>
{
    try { await antiforgery.ValidateRequestAsync(context); }
    catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    var reason = request.Reason.Trim();
    if (reason.Length is < 3 or > 500)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = ["El motivo es obligatorio."] });
    if (!await db.Clubs.AnyAsync(item => item.Id == clubId, cancellationToken)) return Results.NotFound();
    await TenantDatabaseScope.BeginAsync(db, tenant, clubId, cancellationToken); tenant.SetDiscipline(clubId, disciplineId);
    var account = await db.AdministrativeAccounts.SingleOrDefaultAsync(item => item.Id == accountId
        && item.Role == "DisciplineAdministrator" && item.DisciplineId == disciplineId, cancellationToken);
    if (account is null) return Results.NotFound();
    if (account.IsActive) return Results.Conflict(new { code = "administrator_already_active" });
    account.IsActive = true; account.SecurityStamp = Guid.NewGuid().ToString("N"); account.LockoutEnd = null; account.FailedLoginCount = 0;
    db.FunctionalAuditEvents.Add(CreateAudit(context, clubId, context.User.FindFirstValue(ClaimTypes.NameIdentifier)!,
        "superadministrator", context.User.FindFirstValue("session_id"), "discipline-administrator.restored",
        "AdministrativeAccount", account.Id.ToString(), new { account.Email, account.DisciplineId, account.IsActive }, reason: reason));
    await db.SaveChangesAsync(cancellationToken); await db.Database.CommitTransactionAsync(cancellationToken);
    return Results.NoContent();
});
restoreDisciplineAdministrator.WithName("RestoreDisciplineAdministrator")
    .Produces(204).Produces(400).Produces(404).Produces(409).ProducesValidationProblem();

// Gestión de administradores desde superadministración (2026-12-04): ver todos los de club y disciplina,
// agregar en cualquier momento (no sólo el primero), restablecer contraseña, desactivar y reactivar con motivo auditado.
clubs.MapGet("/administrators", async (AccessDbContext db, IServiceScopeFactory scopes, CancellationToken cancellationToken) =>
{
    var clubList = await db.Clubs.AsNoTracking().OrderBy(item => item.Name).ToListAsync(cancellationToken);
    var result = new List<ClubAdministratorResponse>();
    foreach (var club in clubList)
    {
        await using var scope = scopes.CreateAsyncScope();
        var clubDb = scope.ServiceProvider.GetRequiredService<AccessDbContext>();
        await TenantDatabaseScope.BeginAsync(clubDb, scope.ServiceProvider.GetRequiredService<TenantContext>(), club.Id, cancellationToken);
        result.AddRange(await ListClubAdministratorsAsync(clubDb, club, cancellationToken));
        await clubDb.Database.CommitTransactionAsync(cancellationToken);
    }
    return Results.Ok(result);
}).WithName("ListAllAdministrators").Produces<List<ClubAdministratorResponse>>();

clubs.MapGet("/{clubId:guid}/administrators", async (Guid clubId, AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken) =>
{
    var club = await db.Clubs.AsNoTracking().SingleOrDefaultAsync(item => item.Id == clubId, cancellationToken);
    if (club is null) return Results.NotFound();
    await TenantDatabaseScope.BeginAsync(db, tenant, clubId, cancellationToken);
    var result = await ListClubAdministratorsAsync(db, club, cancellationToken);
    await db.Database.CommitTransactionAsync(cancellationToken);
    return Results.Ok(result);
}).WithName("ListClubAdministrators").Produces<List<ClubAdministratorResponse>>().Produces(404);

var addClubAdministrator = clubs.MapPost("/{clubId:guid}/administrators", async (Guid clubId, AddClubAdministratorRequest request,
    HttpContext context, IAntiforgery antiforgery, AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken) =>
{
    try { await antiforgery.ValidateRequestAsync(context); }
    catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    var club = await db.Clubs.AsNoTracking().SingleOrDefaultAsync(item => item.Id == clubId && item.IsActive, cancellationToken);
    if (club is null) return Results.NotFound();
    var email = request.Email.Trim();
    if (email.Length is < 3 or > 320 || !email.Contains('@') || request.Password.Length is < 12 or > 200)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["administrator"] = ["Correo o contraseña inválidos."] });
    await TenantDatabaseScope.BeginAsync(db, tenant, clubId, cancellationToken);
    string? disciplineName = null;
    if (request.DisciplineId is Guid disciplineId)
    {
        disciplineName = await db.Disciplines.Where(item => item.Id == disciplineId && item.IsActive).Select(item => item.Name).SingleOrDefaultAsync(cancellationToken);
        if (disciplineName is null) return Results.NotFound();
    }
    var normalizedEmail = email.ToUpperInvariant();
    if (await db.AdministrativeAccounts.AnyAsync(item => item.NormalizedEmail == normalizedEmail, cancellationToken))
        return Results.Conflict(new { code = "duplicate_email" });
    var role = request.DisciplineId is null ? "Delegate" : "DisciplineAdministrator";
    var account = new AdministrativeAccount
    {
        Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = request.DisciplineId, Email = email, NormalizedEmail = normalizedEmail,
        PasswordHash = string.Empty, SecurityStamp = Guid.NewGuid().ToString("N"), Role = role, IsActive = true, CreatedAt = DateTimeOffset.UtcNow,
    };
    account.PasswordHash = new PasswordHasher<AdministrativeAccount>().HashPassword(account, request.Password);
    db.AdministrativeAccounts.Add(account);
    db.FunctionalAuditEvents.Add(CreateAudit(context, clubId, context.User.FindFirstValue(ClaimTypes.NameIdentifier)!,
        "superadministrator", context.User.FindFirstValue("session_id"), role == "Delegate" ? "delegate.created" : "discipline-administrator.created",
        "AdministrativeAccount", account.Id.ToString(), new { account.Email, account.Role, account.DisciplineId, account.IsActive }));
    await db.SaveChangesAsync(cancellationToken); await db.Database.CommitTransactionAsync(cancellationToken);
    return Results.Created($"/api/clubs/{clubId}/administrators/{account.Id}", new ClubAdministratorResponse(account.Id, club.Id, club.Name,
        account.DisciplineId, disciplineName, account.Email, account.Role, account.IsActive, account.CreatedAt, null));
});
addClubAdministrator.WithName("AddClubAdministrator").Produces<ClubAdministratorResponse>(201).Produces(400).Produces(404).Produces(409).ProducesValidationProblem();

var changeAdministrator = async (Guid clubId, Guid accountId, string operation, AdministratorChangeRequest request, HttpContext context,
    IAntiforgery antiforgery, AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken) =>
{
    try { await antiforgery.ValidateRequestAsync(context); }
    catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    var reason = request.Reason?.Trim() ?? string.Empty;
    if (reason.Length is < 3 or > 500)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = ["El motivo es obligatorio (3 a 500 caracteres)."] });
    if (operation == "password" && (request.NewPassword is null || request.NewPassword.Length is < 12 or > 200))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["password"] = ["La contraseña temporal debe tener entre 12 y 200 caracteres."] });
    if (!await db.Clubs.AnyAsync(item => item.Id == clubId, cancellationToken)) return Results.NotFound();
    await TenantDatabaseScope.BeginAsync(db, tenant, clubId, cancellationToken);
    var account = await db.AdministrativeAccounts.SingleOrDefaultAsync(item => item.Id == accountId, cancellationToken);
    if (account is null) return Results.NotFound();
    var now = DateTimeOffset.UtcNow;
    var prefix = account.Role == "Delegate" ? "delegate" : "discipline-administrator";
    string action;
    switch (operation)
    {
        case "deactivate":
            if (!account.IsActive) return Results.Conflict(new { code = "administrator_already_inactive" });
            account.IsActive = false; action = $"{prefix}.deactivated.superadministrator"; break;
        case "reactivate":
            if (account.IsActive) return Results.Conflict(new { code = "administrator_already_active" });
            account.IsActive = true; account.LockoutEnd = null; account.FailedLoginCount = 0; action = $"{prefix}.restored"; break;
        default:
            account.PasswordHash = new PasswordHasher<AdministrativeAccount>().HashPassword(account, request.NewPassword!);
            account.LockoutEnd = null; account.FailedLoginCount = 0; action = $"{prefix}.password-reset.superadministrator"; break;
    }
    account.SecurityStamp = Guid.NewGuid().ToString("N");
    await db.TenantAdministrativeSessions.Where(item => item.AccountId == account.Id && item.RevokedAt == null)
        .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.RevokedAt, now), cancellationToken);
    db.FunctionalAuditEvents.Add(CreateAudit(context, clubId, context.User.FindFirstValue(ClaimTypes.NameIdentifier)!,
        "superadministrator", context.User.FindFirstValue("session_id"), action, "AdministrativeAccount", account.Id.ToString(),
        new { account.Email, account.Role, account.DisciplineId, account.IsActive }, reason: reason));
    await db.SaveChangesAsync(cancellationToken); await db.Database.CommitTransactionAsync(cancellationToken);
    return Results.NoContent();
};
foreach (var (operation, name) in new[] { ("deactivate", "DeactivateClubAdministrator"), ("reactivate", "ReactivateClubAdministrator"), ("password", "ResetClubAdministratorPassword") })
    clubs.MapPost($"/{{clubId:guid}}/administrators/{{accountId:guid}}/{operation}", (Guid clubId, Guid accountId, AdministratorChangeRequest request,
        HttpContext context, IAntiforgery antiforgery, AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken) =>
        changeAdministrator(clubId, accountId, operation, request, context, antiforgery, db, tenant, cancellationToken))
        .WithName(name).Produces(204).Produces(400).Produces(404).Produces(409).ProducesValidationProblem();

app.MapGet("/api/public/clubs/{slug}/identity", async (string slug, AccessDbContext db, CancellationToken cancellationToken) =>
{
    var normalizedSlug = slug.Trim().ToLowerInvariant();
    var club = await db.Clubs.AsNoTracking().SingleOrDefaultAsync(item => item.Slug == normalizedSlug && item.IsActive, cancellationToken);
    return club is null ? Results.NotFound() : Results.Ok(await IdentityResponseAsync(db, club, cancellationToken));
}).AllowAnonymous().WithName("GetPublicClubIdentity").Produces<ClubIdentityResponse>().Produces(404);

tenantApi.MapGet("/identity", async (AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken) =>
{
    var club = await db.Clubs.AsNoTracking().SingleOrDefaultAsync(item => item.Id == tenant.ClubId, cancellationToken);
    return club is null ? Results.NotFound() : Results.Ok(await IdentityResponseAsync(db, club, cancellationToken));
}).WithName("GetTenantClubIdentity").Produces<ClubIdentityResponse>().Produces(404);

tenantApi.MapPut("/identity", (UpdateClubIdentityRequest request, HttpContext context, IAntiforgery antiforgery,
    AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken) =>
    UpdateClubIdentityAsync(tenant.ClubId, request, "delegate", context, antiforgery, db, cancellationToken))
    .WithName("UpdateTenantClubIdentity").Produces<ClubIdentityResponse>().Produces(400).Produces(404).ProducesValidationProblem();

var updateGlobalClubIdentity = clubs.MapPut("/{clubId:guid}/identity", async (Guid clubId,
    UpdateClubIdentityRequest request, HttpContext context, IAntiforgery antiforgery, AccessDbContext db,
    TenantContext tenant, CancellationToken cancellationToken) =>
{
    if (!await db.Clubs.AnyAsync(item => item.Id == clubId && item.IsActive, cancellationToken)) return Results.NotFound();
    await TenantDatabaseScope.BeginAsync(db, tenant, clubId, cancellationToken);
    var result = await UpdateClubIdentityAsync(clubId, request, "superadministrator", context, antiforgery, db, cancellationToken);
    if (context.Response.StatusCode < 400) await db.Database.CommitTransactionAsync(cancellationToken);
    return result;
});
updateGlobalClubIdentity.WithName("UpdateGlobalClubIdentity").Produces<ClubIdentityResponse>()
    .Produces(400).Produces(404).ProducesValidationProblem();

// CON-029 — Subir, quitar y publicar el escudo del club.
app.MapGet("/api/public/clubs/{slug}/logo", async (string slug, HttpContext context, AccessDbContext db, CancellationToken cancellationToken) =>
{
    var normalizedSlug = slug.Trim().ToLowerInvariant();
    var logo = await (from club in db.Clubs.AsNoTracking()
                      join item in db.ClubLogos.AsNoTracking() on club.Id equals item.ClubId
                      where club.Slug == normalizedSlug && club.IsActive
                      select item).SingleOrDefaultAsync(cancellationToken);
    if (logo is null) return Results.NotFound();
    var headers = context.Response.Headers;
    headers.XContentTypeOptions = "nosniff";
    headers.ContentSecurityPolicy = "default-src 'none'; style-src 'unsafe-inline'; img-src data:; sandbox";
    headers.CacheControl = "public, max-age=86400";
    return Results.File(logo.Content, logo.ContentType, entityTag: new Microsoft.Net.Http.Headers.EntityTagHeaderValue($"\"{logo.Sha256}\""));
}).AllowAnonymous().WithName("GetPublicClubLogo").Produces(200).Produces(404);

tenantApi.MapPut("/identity/logo", (IFormFile? file, HttpContext context, IAntiforgery antiforgery,
    AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken) =>
    UploadClubLogoAsync(tenant.ClubId, file, "delegate", context, antiforgery, db, cancellationToken))
    .WithName("UploadTenantClubLogo").WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(1024 * 1024))
    .Accepts<IFormFile>("multipart/form-data").Produces<ClubIdentityResponse>().Produces(400).Produces(404);
tenantApi.MapDelete("/identity/logo", (HttpContext context, IAntiforgery antiforgery, AccessDbContext db, TenantContext tenant,
    CancellationToken cancellationToken) => RemoveClubLogoAsync(tenant.ClubId, "delegate", context, antiforgery, db, cancellationToken))
    .WithName("RemoveTenantClubLogo").Produces<ClubIdentityResponse>().Produces(400).Produces(404);

clubs.MapPut("/{clubId:guid}/identity/logo", async (Guid clubId, IFormFile? file, HttpContext context, IAntiforgery antiforgery,
    AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken) =>
{
    if (!await db.Clubs.AnyAsync(item => item.Id == clubId && item.IsActive, cancellationToken)) return Results.NotFound();
    await TenantDatabaseScope.BeginAsync(db, tenant, clubId, cancellationToken);
    var result = await UploadClubLogoAsync(clubId, file, "superadministrator", context, antiforgery, db, cancellationToken);
    if (context.Response.StatusCode < 400) await db.Database.CommitTransactionAsync(cancellationToken);
    return result;
}).WithName("UploadGlobalClubLogo").WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(1024 * 1024))
    .Accepts<IFormFile>("multipart/form-data").Produces<ClubIdentityResponse>().Produces(400).Produces(404);
clubs.MapDelete("/{clubId:guid}/identity/logo", async (Guid clubId, HttpContext context, IAntiforgery antiforgery,
    AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken) =>
{
    if (!await db.Clubs.AnyAsync(item => item.Id == clubId && item.IsActive, cancellationToken)) return Results.NotFound();
    await TenantDatabaseScope.BeginAsync(db, tenant, clubId, cancellationToken);
    var result = await RemoveClubLogoAsync(clubId, "superadministrator", context, antiforgery, db, cancellationToken);
    if (context.Response.StatusCode < 400) await db.Database.CommitTransactionAsync(cancellationToken);
    return result;
}).WithName("RemoveGlobalClubLogo").Produces<ClubIdentityResponse>().Produces(400).Produces(404);

app.Run();

static async Task<IResult> UpdateClubIdentityAsync(Guid clubId, UpdateClubIdentityRequest request, string actorType,
    HttpContext context, IAntiforgery antiforgery, AccessDbContext db, CancellationToken cancellationToken)
{
    try { await antiforgery.ValidateRequestAsync(context); }
    catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    var displayName = request.DisplayName.Trim();
    var primaryColor = request.PrimaryColor.Trim().ToUpperInvariant();
    var secondaryColor = request.SecondaryColor.Trim().ToUpperInvariant();
    var coverImageUrl = NormalizeHttpsUrl(request.CoverImageUrl);
    if (displayName.Length is < 2 or > 200 || !IsHexColor(primaryColor) || !IsHexColor(secondaryColor)
        || coverImageUrl.Invalid)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["identity"] = ["Nombre, colores o URLs inválidos."] });
    var club = await db.Clubs.SingleOrDefaultAsync(item => item.Id == clubId && item.IsActive, cancellationToken);
    if (club is null) return Results.NotFound();
    var previous = new { club.DisplayName, club.PrimaryColor, club.SecondaryColor, club.CoverImageUrl };
    club.DisplayName = displayName; club.PrimaryColor = primaryColor;
    club.SecondaryColor = secondaryColor; club.CoverImageUrl = coverImageUrl.Value; club.UpdatedAt = DateTimeOffset.UtcNow;
    db.FunctionalAuditEvents.Add(CreateAudit(context, clubId, context.User.FindFirstValue(ClaimTypes.NameIdentifier)!,
        actorType, context.User.FindFirstValue("session_id"), "club.identity.updated", "Club", club.Id.ToString(),
        new { club.DisplayName, club.PrimaryColor, club.SecondaryColor, club.CoverImageUrl }, previousValues: previous));
    await db.SaveChangesAsync(cancellationToken);
    return Results.Ok(await IdentityResponseAsync(db, club, cancellationToken));
}

// CON-029 — Escudo subido como archivo. El logotipo publicado es la ruta pública versionada por su huella.
static async Task<ClubIdentityResponse> IdentityResponseAsync(AccessDbContext db, Club club, CancellationToken cancellationToken)
{
    var sha = await db.ClubLogos.AsNoTracking().Where(item => item.ClubId == club.Id).Select(item => item.Sha256).SingleOrDefaultAsync(cancellationToken);
    var logoUrl = sha is null ? null : $"/api/public/clubs/{club.Slug}/logo?v={sha[..12]}";
    return new ClubIdentityResponse(club.Id, club.Slug, club.DisplayName, logoUrl, club.PrimaryColor, club.SecondaryColor, club.CoverImageUrl, club.UpdatedAt);
}

static async Task<IResult> UploadClubLogoAsync(Guid clubId, IFormFile? file, string actorType, HttpContext context,
    IAntiforgery antiforgery, AccessDbContext db, CancellationToken cancellationToken)
{
    try { await antiforgery.ValidateRequestAsync(context); }
    catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    if (file is null || file.Length is <= 0 or > ClubLogoValidator.MaximumBytes) return Results.BadRequest(new { code = "invalid_logo_file" });
    byte[] content; await using (var input = file.OpenReadStream()) { using var memory = new MemoryStream(); await input.CopyToAsync(memory, cancellationToken); content = memory.ToArray(); }
    var contentType = ClubLogoValidator.Detect(content);
    if (contentType is null) return Results.BadRequest(new { code = "invalid_logo_file" });
    var club = await db.Clubs.SingleOrDefaultAsync(item => item.Id == clubId && item.IsActive, cancellationToken);
    if (club is null) return Results.NotFound();
    var sha = Convert.ToHexStringLower(SHA256.HashData(content));
    var actorId = context.User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    var logo = await db.ClubLogos.SingleOrDefaultAsync(item => item.ClubId == clubId, cancellationToken);
    var previous = logo is null ? null : new { logo.Sha256, logo.ContentType };
    if (logo is null) db.ClubLogos.Add(logo = new ClubLogo { ClubId = clubId, ContentType = contentType, Content = content, Sha256 = sha, UploadedAt = DateTimeOffset.UtcNow, UploadedBy = actorId });
    else { logo.ContentType = contentType; logo.Content = content; logo.Sha256 = sha; logo.UploadedAt = DateTimeOffset.UtcNow; logo.UploadedBy = actorId; }
    club.UpdatedAt = DateTimeOffset.UtcNow;
    db.FunctionalAuditEvents.Add(CreateAudit(context, clubId, actorId, actorType, context.User.FindFirstValue("session_id"),
        "club.identity.logo-uploaded", "Club", club.Id.ToString(), new { Sha256 = sha, ContentType = contentType, Bytes = content.Length }, previousValues: previous));
    await db.SaveChangesAsync(cancellationToken);
    return Results.Ok(await IdentityResponseAsync(db, club, cancellationToken));
}

static async Task<IResult> RemoveClubLogoAsync(Guid clubId, string actorType, HttpContext context,
    IAntiforgery antiforgery, AccessDbContext db, CancellationToken cancellationToken)
{
    try { await antiforgery.ValidateRequestAsync(context); }
    catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    var club = await db.Clubs.SingleOrDefaultAsync(item => item.Id == clubId && item.IsActive, cancellationToken);
    if (club is null) return Results.NotFound();
    var logo = await db.ClubLogos.SingleOrDefaultAsync(item => item.ClubId == clubId, cancellationToken);
    if (logo is not null)
    {
        db.ClubLogos.Remove(logo); club.UpdatedAt = DateTimeOffset.UtcNow;
        db.FunctionalAuditEvents.Add(CreateAudit(context, clubId, context.User.FindFirstValue(ClaimTypes.NameIdentifier)!, actorType,
            context.User.FindFirstValue("session_id"), "club.identity.logo-removed", "Club", club.Id.ToString(), new { Sha256 = (string?)null },
            previousValues: new { logo.Sha256, logo.ContentType }));
        await db.SaveChangesAsync(cancellationToken);
    }
    return Results.Ok(await IdentityResponseAsync(db, club, cancellationToken));
}

static async Task<IResult> CreateAdditionalDisciplineAdministratorAsync(Guid disciplineId,
    CreateFirstDisciplineAdministratorRequest request, string actorType, HttpContext context,
    IAntiforgery antiforgery, AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken)
{
    try { await antiforgery.ValidateRequestAsync(context); }
    catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    var email = request.Email.Trim();
    if (email.Length is < 3 or > 320 || !email.Contains('@') || request.Password.Length is < 12 or > 200)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["administrator"] = ["Correo o contraseña inválidos."] });
    if (!await db.Disciplines.AnyAsync(item => item.Id == disciplineId && item.IsActive, cancellationToken)) return Results.NotFound();
    var normalizedEmail = email.ToUpperInvariant();
    if (await db.AdministrativeAccounts.AnyAsync(item => item.NormalizedEmail == normalizedEmail, cancellationToken))
        return Results.Conflict(new { code = "duplicate_email" });
    var account = new AdministrativeAccount
    {
        Id = Guid.NewGuid(), ClubId = tenant.ClubId, DisciplineId = disciplineId, Email = email,
        NormalizedEmail = normalizedEmail, PasswordHash = string.Empty, SecurityStamp = Guid.NewGuid().ToString("N"),
        Role = "DisciplineAdministrator", IsActive = true, CreatedAt = DateTimeOffset.UtcNow,
    };
    account.PasswordHash = new PasswordHasher<AdministrativeAccount>().HashPassword(account, request.Password);
    db.AdministrativeAccounts.Add(account);
    db.FunctionalAuditEvents.Add(CreateAudit(context, tenant.ClubId, context.User.FindFirstValue(ClaimTypes.NameIdentifier)!,
        actorType, context.User.FindFirstValue("session_id"), "discipline-administrator.created", "AdministrativeAccount",
        account.Id.ToString(), new { account.Email, account.DisciplineId, account.IsActive }));
    await db.SaveChangesAsync(cancellationToken);
    return Results.Created($"/api/discipline/administrators/{account.Id}",
        new AdministrativeAccountResponse(account.Id, account.ClubId, account.DisciplineId, account.Email,
            account.Role, account.IsActive, account.CreatedAt));
}

static async Task<IResult> DeactivateDisciplineAdministratorAsync(Guid disciplineId, Guid accountId,
    DelegateStatusRequest request, string actorType, HttpContext context, IAntiforgery antiforgery,
    AccessDbContext db, TenantContext tenant, CancellationToken cancellationToken)
{
    try { await antiforgery.ValidateRequestAsync(context); }
    catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    var reason = request.Reason.Trim();
    if (reason.Length is < 3 or > 500)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = ["El motivo es obligatorio."] });
    await db.Database.ExecuteSqlRawAsync("LOCK TABLE access.administrative_accounts IN SHARE ROW EXCLUSIVE MODE", cancellationToken);
    var account = await db.AdministrativeAccounts.SingleOrDefaultAsync(item => item.Id == accountId
        && item.Role == "DisciplineAdministrator" && item.DisciplineId == disciplineId, cancellationToken);
    if (account is null) return Results.NotFound();
    if (!account.IsActive) return Results.Conflict(new { code = "administrator_already_inactive" });
    if (await db.AdministrativeAccounts.CountAsync(item => item.Role == "DisciplineAdministrator"
        && item.DisciplineId == disciplineId && item.IsActive, cancellationToken) <= 1)
        return Results.Conflict(new { code = "last_active_discipline_administrator" });
    var now = DateTimeOffset.UtcNow;
    account.IsActive = false; account.SecurityStamp = Guid.NewGuid().ToString("N");
    await db.TenantAdministrativeSessions.Where(item => item.AccountId == account.Id && item.RevokedAt == null)
        .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.RevokedAt, now), cancellationToken);
    db.FunctionalAuditEvents.Add(CreateAudit(context, tenant.ClubId, context.User.FindFirstValue(ClaimTypes.NameIdentifier)!,
        actorType, context.User.FindFirstValue("session_id"), "discipline-administrator.deactivated",
        "AdministrativeAccount", account.Id.ToString(), new { account.Email, account.DisciplineId, account.IsActive }, reason: reason));
    await db.SaveChangesAsync(cancellationToken);
    return Results.NoContent();
}

static FunctionalAuditEvent CreateAudit(HttpContext context, Guid clubId, string actorId, string actorType,
    string? sessionId, string action, string resourceType, string resourceId, object newValues,
    string result = "succeeded", string? reason = null, object? previousValues = null) => new()
{
    AuditId = Guid.NewGuid(), OccurredAt = DateTimeOffset.UtcNow, ClubId = clubId,
    ActorId = actorId, ActorType = actorType, SessionId = sessionId, Module = "Access", Action = action,
    ResourceType = resourceType, ResourceId = resourceId, Result = result, Reason = reason,
    PreviousValues = previousValues is null ? null : JsonSerializer.Serialize(previousValues),
    NewValues = JsonSerializer.Serialize(newValues), CorrelationId = context.TraceIdentifier,
    Channel = "administrative-api", SchemaVersion = 1,
};

static (string? Value, bool Invalid) NormalizeHttpsUrl(string? value)
{
    if (string.IsNullOrWhiteSpace(value)) return (null, false);
    var trimmed = value.Trim();
    return trimmed.Length <= 2048 && Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.UserInfo)
        ? (trimmed, false) : (null, true);
}

static string HashRecoveryToken(string token) =>
    Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

static bool IsHexColor(string value) => value.Length == 7 && value[0] == '#'
    && value[1..].All(character => char.IsAsciiHexDigit(character));

// Slug automático (2026-12-04): si no se indica, se genera desde el nombre; quien administra no necesita conocerlo.
static (string Name, string Slug, bool Explicit)? NormalizeDiscipline(CreateDisciplineRequest request)
{
    var name = request.Name.Trim();
    var explicitSlug = !string.IsNullOrWhiteSpace(request.Slug);
    var slug = explicitSlug ? request.Slug!.Trim().ToLowerInvariant() : Slugify(name);
    if (!explicitSlug && slug.Length < 2) slug = "disciplina";
    if (name.Length is < 2 or > 200 || slug.Length is < 2 or > 100
        || slug.Any(character => !(char.IsAsciiLetterOrDigit(character) || character == '-'))) return null;
    return (name, slug, explicitSlug);
}

static async Task<List<ClubAdministratorResponse>> ListClubAdministratorsAsync(AccessDbContext db, Club club, CancellationToken cancellationToken)
{
    var disciplines = await db.Disciplines.AsNoTracking().ToDictionaryAsync(item => item.Id, item => item.Name, cancellationToken);
    var now = DateTimeOffset.UtcNow;
    return (await db.AdministrativeAccounts.AsNoTracking().OrderBy(item => item.Role).ThenBy(item => item.Email).ToListAsync(cancellationToken))
        .Select(item => new ClubAdministratorResponse(item.Id, club.Id, club.Name, item.DisciplineId,
            item.DisciplineId is Guid id && disciplines.TryGetValue(id, out var name) ? name : null, item.Email, item.Role, item.IsActive, item.CreatedAt,
            item.LockoutEnd > now ? item.LockoutEnd : null))
        .ToList();
}

static string Slugify(string value)
{
    var builder = new StringBuilder();
    foreach (var character in value.Normalize(NormalizationForm.FormD))
    {
        if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(character) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
        var lower = char.ToLowerInvariant(character);
        if (char.IsAsciiLetterOrDigit(lower)) builder.Append(lower);
        else if (builder.Length > 0 && builder[^1] != '-') builder.Append('-');
    }
    var slug = builder.ToString().Trim('-');
    return slug.Length > 90 ? slug[..90].Trim('-') : slug;
}

// Un slug generado se desambigua con sufijo (-2, -3…); uno indicado explícitamente y repetido es un conflicto.
static async Task<string?> AvailableDisciplineSlugAsync(AccessDbContext db, string slug, bool explicitSlug, CancellationToken cancellationToken)
{
    var taken = await db.Disciplines.Where(item => item.Slug == slug || item.Slug.StartsWith(slug + "-"))
        .Select(item => item.Slug).ToListAsync(cancellationToken);
    if (!taken.Contains(slug)) return slug;
    if (explicitSlug) return null;
    for (var suffix = 2; ; suffix++) if (!taken.Contains($"{slug}-{suffix}")) return $"{slug}-{suffix}";
}

static Discipline NewDiscipline(Guid clubId, string name, string slug)
{
    var now = DateTimeOffset.UtcNow;
    return new Discipline { Id = Guid.NewGuid(), ClubId = clubId, Name = name, Slug = slug, IsActive = true, CreatedAt = now, UpdatedAt = now };
}

static DisciplineResponse ToDisciplineResponse(Discipline discipline) => new(discipline.Id, discipline.ClubId,
    discipline.Name, discipline.Slug, discipline.IsActive, discipline.CreatedAt, discipline.UpdatedAt,
    discipline.InactivatedAt, discipline.ReactivatedAt);

static Task WriteHealthResponseAsync(HttpContext context, Microsoft.Extensions.Diagnostics.HealthChecks.HealthReport report)
{
    context.Response.ContentType = "application/json";
    var response = new HealthStatusResponse(
        report.Status.ToString().ToLowerInvariant(),
        report.Entries.ToDictionary(
            entry => entry.Key,
            entry => entry.Value.Status.ToString().ToLowerInvariant()));
    return context.Response.WriteAsync(JsonSerializer.Serialize(response, JsonSerializerOptions.Web));
}

public partial class Program;
