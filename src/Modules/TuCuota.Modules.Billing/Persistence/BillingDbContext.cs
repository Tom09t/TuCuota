using Microsoft.EntityFrameworkCore;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Billing.Domain;

namespace TuCuota.Modules.Billing.Persistence;

public sealed class BillingDbContext(DbContextOptions<BillingDbContext> options, TenantContext tenant) : DbContext(options)
{
    public DbSet<DisciplineBillingConfiguration> Configurations => Set<DisciplineBillingConfiguration>();
    public DbSet<CategoryPriceVersion> CategoryPrices => Set<CategoryPriceVersion>();
    public DbSet<FeeGenerationRun> GenerationRuns => Set<FeeGenerationRun>();
    public DbSet<Fee> Fees => Set<Fee>();
    public DbSet<BillingAuditEvent> AuditEvents => Set<BillingAuditEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("billing");
        modelBuilder.Entity<DisciplineBillingConfiguration>(entity =>
        {
            entity.ToTable("discipline_configurations", table =>
            {
                table.HasCheckConstraint("ck_billing_configuration_scope", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid AND \"DisciplineId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                table.HasCheckConstraint("ck_billing_configuration_days", "\"GenerationDay\" BETWEEN 1 AND 31 AND \"DueDay\" BETWEEN 1 AND 31");
            });
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.TimeZoneId).HasMaxLength(100); entity.Property(x => x.Version).IsConcurrencyToken();
            entity.HasIndex(x => new { x.ClubId, x.DisciplineId }).IsUnique(); Scope(entity);
        });
        modelBuilder.Entity<CategoryPriceVersion>(entity =>
        {
            entity.ToTable("category_price_versions", table => table.HasCheckConstraint("ck_category_price_amount", "\"Amount\" >= 0"));
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Amount).HasPrecision(19, 2); entity.Property(x => x.Currency).HasMaxLength(3);
            entity.Property(x => x.ChangedBy).HasMaxLength(200);
            entity.HasIndex(x => new { x.ClubId, x.DisciplineId, x.CategoryId, x.EffectiveFrom }).IsUnique(); Scope(entity);
        });
        modelBuilder.Entity<FeeGenerationRun>(entity =>
        {
            entity.ToTable("generation_runs"); entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Status).HasMaxLength(30); entity.Property(x => x.ErrorCode).HasMaxLength(100);
            entity.HasIndex(x => new { x.ClubId, x.DisciplineId, x.Period }).IsUnique(); Scope(entity);
        });
        modelBuilder.Entity<Fee>(entity =>
        {
            entity.ToTable("fees", table => table.HasCheckConstraint("ck_fee_amounts", "\"BaseAmount\" >= 0 AND \"Amount\" >= 0"));
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.BaseAmount).HasPrecision(19, 2); entity.Property(x => x.Amount).HasPrecision(19, 2);
            entity.Property(x => x.Currency).HasMaxLength(3); entity.Property(x => x.Status).HasMaxLength(30);
            entity.HasIndex(x => new { x.ClubId, x.DisciplineId, x.EnrollmentId, x.Period }).IsUnique();
            entity.HasIndex(x => new { x.ClubId, x.DisciplineId, x.Period, x.DueDate }); Scope(entity);
        });
        modelBuilder.Entity<BillingAuditEvent>(entity =>
        {
            entity.ToTable("audit_events"); entity.HasKey(x => x.AuditId); entity.Property(x => x.AuditId).ValueGeneratedNever();
            entity.Property(x => x.ActorId).HasMaxLength(200); entity.Property(x => x.ActorType).HasMaxLength(100);
            entity.Property(x => x.SessionId).HasMaxLength(200); entity.Property(x => x.Action).HasMaxLength(200);
            entity.Property(x => x.ResourceType).HasMaxLength(100); entity.Property(x => x.ResourceId).HasMaxLength(200);
            entity.Property(x => x.Result).HasMaxLength(100); entity.Property(x => x.PreviousValues).HasColumnType("jsonb");
            entity.Property(x => x.NewValues).HasColumnType("jsonb"); entity.Property(x => x.CorrelationId).HasMaxLength(64);
            entity.HasIndex(x => new { x.ClubId, x.DisciplineId, x.OccurredAt }); Scope(entity);
        });

        void Scope<T>(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<T> entity) where T : class
        {
            entity.HasQueryFilter("Tenant", x => EF.Property<Guid>(x, "ClubId") == tenant.ClubId);
            entity.HasQueryFilter("Discipline", x => tenant.DisciplineId == null || EF.Property<Guid>(x, "DisciplineId") == tenant.DisciplineId);
        }
    }
}
