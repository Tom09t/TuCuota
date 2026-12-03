using Microsoft.EntityFrameworkCore;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Notifications.Domain;

namespace TuCuota.Modules.Notifications.Persistence;

public sealed class NotificationsDbContext(DbContextOptions<NotificationsDbContext> options, TenantContext tenant) : DbContext(options)
{
    public DbSet<NotificationDelivery> Deliveries => Set<NotificationDelivery>();
    public DbSet<NotificationPreference> Preferences => Set<NotificationPreference>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("notifications");
        modelBuilder.Entity<NotificationDelivery>(entity =>
        {
            entity.ToTable("deliveries", table => table.HasCheckConstraint("ck_delivery_status",
                "\"Status\" IN ('Delivered', 'NotDelivered', 'SkippedByPreference')"));
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Type).HasMaxLength(100); entity.Property(x => x.RecipientMasked).HasMaxLength(320);
            entity.Property(x => x.Channel).HasMaxLength(50); entity.Property(x => x.Status).HasMaxLength(30);
            entity.Property(x => x.RelatedResourceId).HasMaxLength(200);
            entity.HasIndex(x => new { x.ClubId, x.RecipientId, x.CreatedAt });
            entity.HasQueryFilter(x => x.ClubId == tenant.ClubId);
        });
        modelBuilder.Entity<NotificationPreference>(entity =>
        {
            entity.ToTable("preferences");
            entity.HasKey(x => new { x.ClubId, x.RecipientId, x.Type });
            entity.Property(x => x.Type).HasMaxLength(100);
            entity.HasQueryFilter(x => x.ClubId == tenant.ClubId);
        });
    }
}
