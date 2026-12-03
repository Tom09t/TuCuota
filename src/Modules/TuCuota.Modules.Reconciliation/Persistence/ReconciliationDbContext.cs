using Microsoft.EntityFrameworkCore;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Reconciliation.Domain;

namespace TuCuota.Modules.Reconciliation.Persistence;

public sealed class ReconciliationDbContext(DbContextOptions<ReconciliationDbContext> options, TenantContext tenant) : DbContext(options)
{
    public DbSet<Settlement> Settlements => Set<Settlement>();
    public DbSet<ReconciliationDifference> Differences => Set<ReconciliationDifference>();
    public DbSet<ResolutionType> ResolutionTypes => Set<ResolutionType>();
    public DbSet<ResolutionTypeChange> ResolutionTypeChanges => Set<ResolutionTypeChange>();
    public DbSet<ReconciliationSchedule> Schedules => Set<ReconciliationSchedule>();
    public DbSet<ReconciliationRun> Runs => Set<ReconciliationRun>();
    public DbSet<ReconciliationRunItem> RunItems => Set<ReconciliationRunItem>();
    public DbSet<ReconciliationSetting> Settings => Set<ReconciliationSetting>();
    public DbSet<ReconciliationAuditEvent> AuditEvents => Set<ReconciliationAuditEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("reconciliation");
        modelBuilder.Entity<Settlement>(entity =>
        {
            entity.ToTable("settlements", t => t.HasCheckConstraint("ck_settlement_status", "\"Status\" IN ('Pending', 'Settled', 'Missing', 'Reversed')"));
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Provider).HasMaxLength(50); entity.Property(x => x.ExternalReference).HasMaxLength(100);
            entity.Property(x => x.ProviderPaymentId).HasMaxLength(100); entity.Property(x => x.Recipient).HasMaxLength(100);
            entity.Property(x => x.Currency).HasMaxLength(3); entity.Property(x => x.Status).HasMaxLength(20); entity.Property(x => x.LastError).HasMaxLength(200);
            foreach (var p in new[] { nameof(Settlement.ExpectedGross), nameof(Settlement.ExpectedPlatformFee), nameof(Settlement.FeesAmount), nameof(Settlement.SettledGross),
                nameof(Settlement.GatewayFee), nameof(Settlement.PlatformFee), nameof(Settlement.NetAmount) })
                entity.Property(p).HasPrecision(12, 2);
            entity.Property(x => x.Version).IsConcurrencyToken();
            entity.HasIndex(x => x.CheckoutId).IsUnique();
            entity.HasIndex(x => new { x.ClubId, x.DisciplineId, x.Status });
            Scope(entity);
        });
        modelBuilder.Entity<ReconciliationDifference>(entity =>
        {
            entity.ToTable("differences", t =>
            {
                t.HasCheckConstraint("ck_difference_status", "\"Status\" IN ('Detected', 'InReview', 'Resolved')");
                t.HasCheckConstraint("ck_difference_kind", "\"Kind\" IN ('AmountMismatch', 'MissingOperation', 'PendingSettlement', 'Reversed', 'ApprovedAfterRelease')");
                t.HasCheckConstraint("ck_difference_resolution", "\"Status\" <> 'Resolved' OR (\"ResolutionTypeId\" IS NOT NULL AND \"ResolutionReason\" IS NOT NULL AND \"ResolvedBy\" IS NOT NULL AND \"ResolvedAt\" IS NOT NULL)");
                t.HasCheckConstraint("ck_difference_reopen", "\"ReopenedFromId\" IS NULL OR (\"ReopenReason\" IS NOT NULL AND \"ReopenedBy\" IS NOT NULL)");
            });
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Provider).HasMaxLength(50); entity.Property(x => x.Kind).HasMaxLength(40); entity.Property(x => x.Status).HasMaxLength(20);
            entity.Property(x => x.OperationReference).HasMaxLength(100); entity.Property(x => x.Recipient).HasMaxLength(100);
            entity.Property(x => x.Fingerprint).HasMaxLength(200); entity.Property(x => x.Detail).HasMaxLength(500);
            entity.Property(x => x.ReviewStartedBy).HasMaxLength(100); entity.Property(x => x.ResolutionTypeName).HasMaxLength(100);
            entity.Property(x => x.ResolutionTypeDescription).HasMaxLength(500); entity.Property(x => x.ResolutionReason).HasMaxLength(2000);
            entity.Property(x => x.ResolvedBy).HasMaxLength(100); entity.Property(x => x.ResolvedRole).HasMaxLength(50);
            entity.Property(x => x.ReopenReason).HasMaxLength(2000); entity.Property(x => x.ReopenedBy).HasMaxLength(100);
            entity.Property(x => x.ExpectedAmount).HasPrecision(12, 2); entity.Property(x => x.SettledAmount).HasPrecision(12, 2);
            entity.Property(x => x.DifferenceAmount).HasPrecision(12, 2);
            entity.Property(x => x.Version).IsConcurrencyToken();
            // Una sola diferencia abierta por operación y tipo, aun con ejecuciones concurrentes (AC-010-08, AC-010-14).
            entity.HasIndex(x => new { x.CheckoutId, x.Kind }).IsUnique().HasFilter("\"Status\" <> 'Resolved'").HasDatabaseName("ux_difference_open");
            entity.HasIndex(x => x.ReopenedFromId).IsUnique().HasFilter("\"ReopenedFromId\" IS NOT NULL");
            entity.HasIndex(x => new { x.ClubId, x.DisciplineId, x.Status });
            Scope(entity);
        });
        modelBuilder.Entity<ResolutionType>(entity =>
        {
            entity.ToTable("resolution_types");
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Name).HasMaxLength(100); entity.Property(x => x.Description).HasMaxLength(500);
            entity.Property(x => x.Version).IsConcurrencyToken();
            entity.HasIndex(x => x.Name).IsUnique();
        });
        modelBuilder.Entity<ResolutionTypeChange>(entity =>
        {
            entity.ToTable("resolution_type_changes");
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.ChangedBy).HasMaxLength(100);
            entity.HasIndex(x => new { x.ResolutionTypeId, x.ChangedAt });
        });
        modelBuilder.Entity<ReconciliationSchedule>(entity =>
        {
            entity.ToTable("schedules");
            entity.HasKey(x => x.ScheduledFor);
        });
        modelBuilder.Entity<ReconciliationRun>(entity =>
        {
            entity.ToTable("runs", t =>
            {
                t.HasCheckConstraint("ck_run_trigger", "\"Trigger\" IN ('Automatic', 'Manual')");
                t.HasCheckConstraint("ck_run_mode", "\"Mode\" IN ('AllPending', 'DateRange', 'Operation')");
                t.HasCheckConstraint("ck_run_result", "\"Result\" IN ('Running', 'Succeeded', 'PartiallyFailed', 'Failed', 'Skipped')");
            });
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Provider).HasMaxLength(50); entity.Property(x => x.Trigger).HasMaxLength(20); entity.Property(x => x.Mode).HasMaxLength(20);
            entity.Property(x => x.Operation).HasMaxLength(100); entity.Property(x => x.RequestedBy).HasMaxLength(100);
            entity.Property(x => x.RequestedRole).HasMaxLength(50); entity.Property(x => x.CorrelationId).HasMaxLength(100);
            entity.Property(x => x.Result).HasMaxLength(20); entity.Property(x => x.ErrorSummary).HasMaxLength(500);
            // Cada horario automático procesa una disciplina una sola vez.
            entity.HasIndex(x => new { x.ScheduledFor, x.DisciplineId }).IsUnique().HasFilter("\"ScheduledFor\" IS NOT NULL");
            entity.HasIndex(x => new { x.ClubId, x.DisciplineId, x.StartedAt });
            Scope(entity);
        });
        modelBuilder.Entity<ReconciliationRunItem>(entity =>
        {
            entity.ToTable("run_items");
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Outcome).HasMaxLength(20); entity.Property(x => x.Detail).HasMaxLength(200);
            entity.HasIndex(x => x.RunId);
            entity.HasIndex(x => x.CheckoutId);
            Scope(entity);
        });
        modelBuilder.Entity<ReconciliationSetting>(entity =>
        {
            entity.ToTable("settings", t =>
            {
                t.HasCheckConstraint("ck_setting_interval", "\"IntervalHours\" IN (6, 12, 24)");
                t.HasCheckConstraint("ck_setting_alert_days", "\"AlertDays\" BETWEEN 1 AND 30");
            });
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.ChangedBy).HasMaxLength(100); entity.Property(x => x.Reason).HasMaxLength(500);
            entity.HasIndex(x => x.ChangedAt);
        });
        modelBuilder.Entity<ReconciliationAuditEvent>(entity =>
        {
            entity.ToTable("audit_events");
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Action).HasMaxLength(100); entity.Property(x => x.ActorId).HasMaxLength(100); entity.Property(x => x.ActorRole).HasMaxLength(50);
            entity.Property(x => x.ResourceType).HasMaxLength(50); entity.Property(x => x.ResourceId).HasMaxLength(100);
            entity.Property(x => x.CorrelationId).HasMaxLength(100);
            entity.HasIndex(x => new { x.ClubId, x.OccurredAt });
            entity.HasQueryFilter("Tenant", x => x.ClubId == tenant.ClubId);
        });

        void Scope<T>(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<T> entity) where T : class
        {
            entity.HasQueryFilter("Tenant", x => EF.Property<Guid>(x, "ClubId") == tenant.ClubId);
            entity.HasQueryFilter("Discipline", x => tenant.DisciplineId == null || EF.Property<Guid>(x, "DisciplineId") == tenant.DisciplineId);
        }
    }
}
