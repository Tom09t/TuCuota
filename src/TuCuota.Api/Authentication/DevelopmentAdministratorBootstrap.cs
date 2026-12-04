using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TuCuota.Modules.Access.Identity;
using TuCuota.Modules.Access.Persistence;

namespace TuCuota.Api.Authentication;

public static class DevelopmentAdministratorBootstrap
{
    public static async Task ApplyAsync(IServiceProvider services, IConfiguration configuration, CancellationToken cancellationToken = default)
    {
        var email = configuration["TuCuota:DevelopmentAdministrator:Email"];
        var password = configuration["TuCuota:DevelopmentAdministrator:Password"];
        await ApplyAsync(services.GetRequiredService<AccessDbContext>(), email, password, 1, cancellationToken);
    }

    /// <summary>
    /// Crea el superadministrador inicial si todavía no existe. Nunca cambia la contraseña de uno existente. Se usa en Desarrollo y en el
    /// comando <c>migrate</c> del entorno de prueba (R6.8), con la contraseña tomada de un secreto del entorno, nunca del repositorio.
    /// </summary>
    public static async Task ApplyAsync(AccessDbContext db, string? email, string? password, int minimumPasswordLength,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email) && string.IsNullOrWhiteSpace(password)) return;
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            throw new InvalidOperationException("Administrator email and password must be supplied together.");
        if (password.Length < minimumPasswordLength)
            throw new InvalidOperationException($"The bootstrap administrator password must have at least {minimumPasswordLength} characters.");

        var normalizedEmail = email.Trim().ToUpperInvariant();
        if (await db.PlatformAdministrators.AnyAsync(user => user.NormalizedEmail == normalizedEmail, cancellationToken)) return;

        var administrator = new PlatformAdministrator
        {
            Id = Guid.NewGuid(), Email = email.Trim(), NormalizedEmail = normalizedEmail,
            PasswordHash = string.Empty, SecurityStamp = Guid.NewGuid().ToString("N"),
            IsActive = true, CreatedAt = DateTimeOffset.UtcNow,
        };
        administrator.PasswordHash = new PasswordHasher<PlatformAdministrator>().HashPassword(administrator, password);
        db.PlatformAdministrators.Add(administrator);
        await db.SaveChangesAsync(cancellationToken);
    }
}
