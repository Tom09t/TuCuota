using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using System.Security.Claims;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.OpenApi;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using System.Text.Json;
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

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi(options => options.OpenApiVersion = OpenApiSpecVersion.OpenApi3_1);
builder.Services.AddAntiforgery(options => options.HeaderName = "X-CSRF-TOKEN");
builder.Services.AddScoped<AdministrativeCookieEvents>();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "__Host-TuCuota.Admin";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.Path = "/";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = false;
        options.EventsType = typeof(AdministrativeCookieEvents);
        options.LoginPath = "/api/auth/session";
    });
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser().Build();
    options.AddPolicy("Superadministrator", policy => policy.RequireClaim(ClaimTypes.Role, "Superadministrator"));
});
builder.Services
    .AddTuCuotaObservability(builder.Configuration, "TuCuota.Api")
    .WithTracing(tracing => tracing.AddAspNetCoreInstrumentation())
    .WithMetrics(metrics => metrics.AddAspNetCoreInstrumentation());
var healthChecks = builder.Services.AddHealthChecks();
builder.Services.AddScoped(_ => TenantContext.ForClub(Guid.Parse("11111111-1111-1111-1111-111111111111")));

var connectionString = builder.Configuration.GetConnectionString("PostgreSql");
builder.Services.AddDbContext<AccessDbContext>(options =>
    options.UseNpgsql(connectionString ?? "Host=localhost;Database=tucuota_unconfigured;Username=unconfigured;Password=unconfigured", npgsql =>
        npgsql.MigrationsHistoryTable("__ef_migrations_history", "access")));
if (!string.IsNullOrWhiteSpace(connectionString))
{
    healthChecks.AddCheck<PostgreSqlReadinessHealthCheck>("postgresql", tags: ["ready"]);
}

var app = builder.Build();

if (builder.Environment.IsDevelopment()
    && builder.Configuration.GetValue<bool>("TuCuota:ApplyDevelopmentMigrations")
    && !string.IsNullOrWhiteSpace(connectionString))
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<AccessDbContext>();
    await db.Database.MigrateAsync();
    await DevelopmentAdministratorBootstrap.ApplyAsync(scope.ServiceProvider, builder.Configuration);
}

app.UseMiddleware<CorrelationMiddleware>();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();
app.MapOpenApi().AllowAnonymous();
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

app.MapPost("/api/auth/session", async (LoginRequest request, HttpContext context, IAntiforgery antiforgery, AccessDbContext db, CancellationToken cancellationToken) =>
{
    try { await antiforgery.ValidateRequestAsync(context); }
    catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    var normalizedEmail = request.Email.Trim().ToUpperInvariant();
    var administrator = await db.PlatformAdministrators.SingleOrDefaultAsync(
        user => user.NormalizedEmail == normalizedEmail && user.IsActive, cancellationToken);
    if (administrator is null || new PasswordHasher<PlatformAdministrator>().VerifyHashedPassword(
            administrator, administrator.PasswordHash, request.Password) == PasswordVerificationResult.Failed)
        return Results.Unauthorized();

    var now = DateTimeOffset.UtcNow;
    var session = new AdministrativeSession
    {
        Id = Guid.NewGuid(), AdministratorId = administrator.Id, SecurityStamp = administrator.SecurityStamp,
        CreatedAt = now, ExpiresAt = now.AddHours(8),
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
    return Results.Ok(new CurrentSessionResponse(true, administrator.Email));
}).AllowAnonymous().WithName("CreateAdministrativeSession").Produces<CurrentSessionResponse>().Produces(400).Produces(401);

app.MapDelete("/api/auth/session", async (HttpContext context, IAntiforgery antiforgery, AccessDbContext db, CancellationToken cancellationToken) =>
{
    try { await antiforgery.ValidateRequestAsync(context); }
    catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    if (Guid.TryParse(context.User.FindFirstValue("session_id"), out var sessionId))
    {
        var session = await db.AdministrativeSessions.SingleOrDefaultAsync(item => item.Id == sessionId, cancellationToken);
        if (session is not null) { session.RevokedAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(cancellationToken); }
    }
    await context.SignOutAsync();
    return Results.NoContent();
}).WithName("DeleteAdministrativeSession").Produces(204).Produces(400);

app.MapGet("/api/auth/session", (ClaimsPrincipal user) => Results.Ok(
    new CurrentSessionResponse(true, user.FindFirstValue(ClaimTypes.Email))))
    .WithName("GetAdministrativeSession").Produces<CurrentSessionResponse>();

var clubs = app.MapGroup("/api/clubs").RequireAuthorization("Superadministrator");
clubs.MapGet("/", async (AccessDbContext db, CancellationToken cancellationToken) =>
    Results.Ok(await db.Clubs.AsNoTracking().OrderBy(club => club.Name)
        .Select(club => new ClubResponse(club.Id, club.Name, club.Slug, club.IsActive, club.CreatedAt, club.UpdatedAt))
        .ToListAsync(cancellationToken)))
    .WithName("ListClubs").Produces<List<ClubResponse>>();
var createClub = clubs.MapPost("/", async (CreateClubRequest request, HttpContext context, IAntiforgery antiforgery, AccessDbContext db, CancellationToken cancellationToken) =>
{
    try { await antiforgery.ValidateRequestAsync(context); }
    catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    var name = request.Name.Trim();
    var slug = request.Slug.Trim().ToLowerInvariant();
    if (name.Length is < 2 or > 200 || slug.Length is < 2 or > 100
        || slug.Any(character => !(char.IsAsciiLetterOrDigit(character) || character == '-')))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["club"] = ["Nombre o slug inválido."] });
    if (await db.Clubs.AnyAsync(club => club.Slug == slug, cancellationToken))
        return Results.Conflict(new { code = "duplicate_slug" });

    var now = DateTimeOffset.UtcNow;
    var club = new Club { Id = Guid.NewGuid(), Name = name, Slug = slug, IsActive = true, CreatedAt = now, UpdatedAt = now };
    db.Clubs.Add(club);
    db.FunctionalAuditEvents.Add(new FunctionalAuditEvent
    {
        AuditId = Guid.NewGuid(), OccurredAt = now, ClubId = club.Id,
        ActorId = context.User.FindFirstValue(ClaimTypes.NameIdentifier)!, ActorType = "superadministrator",
        SessionId = context.User.FindFirstValue("session_id"), Module = "Access", Action = "club.created",
        ResourceType = "Club", ResourceId = club.Id.ToString(), Result = "succeeded",
        NewValues = JsonSerializer.Serialize(new { club.Name, club.Slug, club.IsActive }),
        CorrelationId = context.TraceIdentifier, Channel = "administrative-api", SchemaVersion = 1,
    });
    await db.SaveChangesAsync(cancellationToken);
    return Results.Created($"/api/clubs/{club.Id}", new ClubResponse(club.Id, club.Name, club.Slug, club.IsActive, club.CreatedAt, club.UpdatedAt));
});
createClub.WithName("CreateClub").Produces<ClubResponse>(201).Produces(400).Produces(409).ProducesValidationProblem();

app.Run();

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
