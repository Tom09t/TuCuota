using Microsoft.EntityFrameworkCore;
using Npgsql;
using TuCuota.Api.Authentication;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Access.Persistence;
using TuCuota.Modules.Billing.Persistence;
using TuCuota.Modules.Commercial.Persistence;
using TuCuota.Modules.Notifications.Persistence;
using TuCuota.Modules.Payments.Persistence;
using TuCuota.Modules.Reconciliation.Persistence;
using TuCuota.Modules.Sports.Persistence;

namespace TuCuota.Api.Hosting;

/// <summary>
/// R6.8 — Aplica el esquema con una conexión administrativa y deja la aplicación con un rol restringido.
/// <para>
/// El rol <see cref="AppRole"/> se crea (o se le rota la contraseña) <b>antes</b> de migrar, para que los permisos que otorga cada migración
/// lo alcancen. Ese rol no es dueño de las tablas, no es superusuario y no puede saltear RLS: así el aislamiento por club y disciplina lo
/// aplica la base de datos también fuera de Desarrollo (ADR de RLS, SPEC-010).
/// </para>
/// </summary>
public static class DatabaseMigrator
{
    public const string AppRole = "tucuota_app";
    public const int MinimumSecretLength = 16;

    /// <summary>Ejecuta el comando <c>migrate</c>: rol de aplicación, migraciones de todos los módulos y superadministrador inicial.</summary>
    public static async Task RunCommandAsync(IConfiguration configuration, IHostEnvironment environment, CancellationToken ct)
    {
        // DEC-170: Producción no está habilitada. El entorno debe nombrarse explícitamente (Testing o Development).
        if (environment.IsProduction())
            throw new InvalidOperationException("The migrate command is not enabled for Production (DEC-170). Set ASPNETCORE_ENVIRONMENT=Testing.");
        var admin = configuration.GetConnectionString("PostgreSqlAdmin");
        if (string.IsNullOrWhiteSpace(admin))
            throw new InvalidOperationException("ConnectionStrings:PostgreSqlAdmin is required by the migrate command.");
        var appPassword = configuration["TuCuota:Database:AppRolePassword"];
        if (string.IsNullOrWhiteSpace(appPassword) || appPassword.Length < MinimumSecretLength)
            throw new InvalidOperationException($"TuCuota:Database:AppRolePassword is required and must have at least {MinimumSecretLength} characters.");
        await ApplyAsync(admin, appPassword, ct);
        await using var access = Create<AccessDbContext>(admin, "access", (o, t) => new AccessDbContext(o, t));
        await DevelopmentAdministratorBootstrap.ApplyAsync(access, configuration["TuCuota:BootstrapAdministrator:Email"],
            configuration["TuCuota:BootstrapAdministrator:Password"], 12, ct);
    }

    /// <summary>Crea o actualiza el rol restringido (si se indica contraseña) y aplica las migraciones de todos los módulos.</summary>
    public static async Task ApplyAsync(string adminConnectionString, string? appRolePassword, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(appRolePassword)) await EnsureAppRoleAsync(adminConnectionString, appRolePassword, ct);
        await MigrateAsync(Create<AccessDbContext>(adminConnectionString, "access", (o, t) => new AccessDbContext(o, t)), ct);
        await MigrateAsync(Create<SportsDbContext>(adminConnectionString, "sports", (o, t) => new SportsDbContext(o, t)), ct);
        await MigrateAsync(Create<BillingDbContext>(adminConnectionString, "billing", (o, t) => new BillingDbContext(o, t)), ct);
        await MigrateAsync(Create<CommercialDbContext>(adminConnectionString, "commercial", (o, t) => new CommercialDbContext(o, t)), ct);
        await MigrateAsync(Create<PaymentsDbContext>(adminConnectionString, "payments", (o, t) => new PaymentsDbContext(o, t)), ct);
        await MigrateAsync(Create<NotificationsDbContext>(adminConnectionString, "notifications", (o, t) => new NotificationsDbContext(o, t)), ct);
        await MigrateAsync(Create<ReconciliationDbContext>(adminConnectionString, "reconciliation", (o, t) => new ReconciliationDbContext(o, t)), ct);
    }

    /// <summary>
    /// Fuera de Desarrollo la aplicación no arranca si su usuario de base de datos puede saltear RLS (superusuario o BYPASSRLS): sería un
    /// aislamiento sólo aparente.
    /// </summary>
    public static async Task EnsureRestrictedRuntimeRoleAsync(string connectionString, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand("SELECT rolsuper OR rolbypassrls FROM pg_roles WHERE rolname = current_user", connection);
        if (await command.ExecuteScalarAsync(ct) is not false)
            throw new InvalidOperationException("The application database user must not be a superuser nor bypass row level security.");
    }

    private static async Task EnsureAppRoleAsync(string adminConnectionString, string password, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(adminConnectionString);
        await connection.OpenAsync(ct);
        bool exists;
        await using (var check = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = @role)", connection))
        {
            check.Parameters.AddWithValue("role", AppRole);
            exists = (bool)(await check.ExecuteScalarAsync(ct))!;
        }
        // Las sentencias de roles no aceptan parámetros: se arman con format(%I/%L) en el servidor para citar nombre y contraseña.
        var template = exists ? "ALTER ROLE %I WITH LOGIN PASSWORD %L" : "CREATE ROLE %I WITH LOGIN PASSWORD %L";
        await ExecuteFormattedAsync(connection, "SELECT format(@t, @a, @b)", template, AppRole, password, ct);
        await ExecuteFormattedAsync(connection, "SELECT format(@t, current_database(), @b)", "GRANT CONNECT ON DATABASE %I TO %I", null, AppRole, ct);
        await using var verify = new NpgsqlCommand("SELECT rolsuper OR rolbypassrls FROM pg_roles WHERE rolname = @role", connection);
        verify.Parameters.AddWithValue("role", AppRole);
        if (await verify.ExecuteScalarAsync(ct) is not false)
            throw new InvalidOperationException($"Role {AppRole} must not be a superuser nor bypass row level security.");
    }

    private static async Task ExecuteFormattedAsync(NpgsqlConnection connection, string formatQuery, string template, string? first, string second,
        CancellationToken ct)
    {
        await using var format = new NpgsqlCommand(formatQuery, connection);
        format.Parameters.AddWithValue("t", template);
        if (first is not null) format.Parameters.AddWithValue("a", first);
        format.Parameters.AddWithValue("b", second);
        var statement = (string)(await format.ExecuteScalarAsync(ct))!;
        await using var execute = new NpgsqlCommand(statement, connection);
        await execute.ExecuteNonQueryAsync(ct);
    }

    private static async Task MigrateAsync(DbContext context, CancellationToken ct)
    {
        await using (context) await context.Database.MigrateAsync(ct);
    }

    private static T Create<T>(string connectionString, string schema, Func<DbContextOptions<T>, TenantContext, T> factory) where T : DbContext =>
        factory(new DbContextOptionsBuilder<T>().UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", schema)).Options,
            TenantContext.Global());
}
