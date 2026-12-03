using Microsoft.EntityFrameworkCore;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Notifications.Domain;

namespace TuCuota.Modules.Notifications.Persistence;

public sealed class NotificationsDbContext(DbContextOptions<NotificationsDbContext> options, TenantContext tenant) : DbContext(options)
{
    public DbSet<NotificationDelivery> Deliveries => Set<NotificationDelivery>();
    public DbSet<NotificationPreference> Preferences => Set<NotificationPreference>();
    public DbSet<Incident> Incidents => Set<Incident>();
    public DbSet<InternalNotification> InternalNotifications => Set<InternalNotification>();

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
        modelBuilder.Entity<Incident>(entity =>
        {
            entity.ToTable("incidents", table => table.HasCheckConstraint("ck_incident_status", "\"Status\" IN ('Open', 'Resolved')"));
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Provider).HasMaxLength(50); entity.Property(x => x.Type).HasMaxLength(100); entity.Property(x => x.Status).HasMaxLength(20);
            entity.Property(x => x.Title).HasMaxLength(200); entity.Property(x => x.Detail).HasMaxLength(1000);
            entity.Property(x => x.ResolvedBy).HasMaxLength(100); entity.Property(x => x.ResolutionSource).HasMaxLength(30);
            entity.Property(x => x.ResolutionNote).HasMaxLength(500);
            entity.Property(x => x.Version).IsConcurrencyToken();
            // E13: un único incidente abierto por tipo + disciplina + proveedor, aun con concurrencia.
            entity.HasIndex(x => new { x.ClubId, x.DisciplineId, x.Provider, x.Type }).IsUnique().HasFilter("\"Status\" = 'Open'").HasDatabaseName("ux_incident_open");
            entity.HasQueryFilter(x => x.ClubId == tenant.ClubId);
        });
        modelBuilder.Entity<InternalNotification>(entity =>
        {
            entity.ToTable("internal_notifications");
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.RecipientRole).HasMaxLength(50); entity.Property(x => x.Type).HasMaxLength(100);
            entity.Property(x => x.Title).HasMaxLength(200); entity.Property(x => x.Detail).HasMaxLength(1000);
            // SPEC-014: como máximo una notificación por incidente y destinatario.
            entity.HasIndex(x => new { x.IncidentId, x.RecipientId }).IsUnique();
            entity.HasIndex(x => new { x.ClubId, x.RecipientId, x.UpdatedAt });
            entity.HasQueryFilter(x => x.ClubId == tenant.ClubId);
        });
    }
}
