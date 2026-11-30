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
        if (string.IsNullOrWhiteSpace(email) && string.IsNullOrWhiteSpace(password)) return;
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            throw new InvalidOperationException("Development administrator email and password must be supplied together.");

        var db = services.GetRequiredService<AccessDbContext>();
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
