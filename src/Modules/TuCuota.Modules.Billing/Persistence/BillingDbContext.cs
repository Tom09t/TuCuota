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
    public DbSet<ScholarshipType> ScholarshipTypes => Set<ScholarshipType>();
    public DbSet<ScholarshipRuleVersion> ScholarshipRules => Set<ScholarshipRuleVersion>();
    public DbSet<EnrollmentBenefit> Benefits => Set<EnrollmentBenefit>();
    public DbSet<FeeAmountAdjustment> FeeAdjustments => Set<FeeAmountAdjustment>();
    public DbSet<LateChargePolicyVersion> LateChargePolicies => Set<LateChargePolicyVersion>();
    public DbSet<FeeRegularization> Regularizations => Set<FeeRegularization>();
    public DbSet<FeeRegularizationItem> RegularizationItems => Set<FeeRegularizationItem>();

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
            entity.ToTable("fees", table =>
            {
                table.HasCheckConstraint("ck_fee_amounts", "\"BaseAmount\" >= 0 AND \"Amount\" >= 0");
                table.HasCheckConstraint("ck_fee_settlement",
                    "(\"Status\" = 'Paid' AND \"SettledAt\" IS NOT NULL AND \"SettlementId\" IS NOT NULL AND \"SettlementOrigin\" IS NOT NULL) OR (\"Status\" <> 'Paid' AND \"SettledAt\" IS NULL AND \"SettlementId\" IS NULL AND \"SettlementOrigin\" IS NULL)");
            });
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.BaseAmount).HasPrecision(19, 2); entity.Property(x => x.Amount).HasPrecision(19, 2);
            entity.Property(x => x.Currency).HasMaxLength(3); entity.Property(x => x.Status).HasMaxLength(30);
            entity.Property(x => x.BenefitKind).HasMaxLength(30); entity.Property(x => x.BenefitValue).HasPrecision(19, 4);
            entity.Property(x => x.LateChargeMode).HasMaxLength(30); entity.Property(x => x.LateChargeFixedAmount).HasPrecision(19, 2);
            entity.Property(x => x.LateChargePercentage).HasPrecision(9, 4); entity.Property(x => x.LateChargeTiers).HasColumnType("jsonb");
            entity.Property(x => x.Version).IsConcurrencyToken();
            entity.Property(x => x.SettlementOrigin).HasMaxLength(30);
            entity.HasIndex(x => new { x.ClubId, x.DisciplineId, x.EnrollmentId, x.Period }).IsUnique();
            entity.HasIndex(x => new { x.ClubId, x.DisciplineId, x.Period, x.DueDate }); Scope(entity);
        });
        modelBuilder.Entity<ScholarshipType>(entity =>
        {
            entity.ToTable("scholarship_types"); entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Name).HasMaxLength(120); entity.Property(x => x.Version).IsConcurrencyToken();
            entity.HasIndex(x => new { x.ClubId, x.DisciplineId, x.Name }).IsUnique(); Scope(entity);
        });
        modelBuilder.Entity<ScholarshipRuleVersion>(entity =>
        {
            entity.ToTable("scholarship_rule_versions", table => table.HasCheckConstraint("ck_scholarship_rule_value",
                "(\"Kind\" = 'Percentage' AND \"Value\" > 0 AND \"Value\" <= 100) OR (\"Kind\" = 'FixedAmount' AND \"Value\" >= 0)"));
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Kind).HasMaxLength(30); entity.Property(x => x.Value).HasPrecision(19, 4);
            entity.Property(x => x.ChangeScope).HasMaxLength(40); entity.Property(x => x.CreatedBy).HasMaxLength(200);
            entity.HasIndex(x => new { x.ClubId, x.DisciplineId, x.ScholarshipTypeId, x.Number }).IsUnique(); Scope(entity);
        });
        modelBuilder.Entity<EnrollmentBenefit>(entity =>
        {
            entity.ToTable("enrollment_benefits", table =>
            {
                table.HasCheckConstraint("ck_benefit_period", "\"EndPeriod\" IS NULL OR \"EndPeriod\" >= \"StartPeriod\"");
                table.HasCheckConstraint("ck_benefit_kind", "(\"Kind\" = 'Scholarship' AND \"ScholarshipTypeId\" IS NOT NULL AND \"ScholarshipRuleVersionId\" IS NOT NULL AND \"Value\" IS NULL) OR (\"Kind\" = 'Percentage' AND \"Value\" > 0 AND \"Value\" <= 100) OR (\"Kind\" = 'FixedAmount' AND \"Value\" >= 0)");
            });
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Kind).HasMaxLength(30); entity.Property(x => x.Value).HasPrecision(19, 4);
            entity.Property(x => x.Status).HasMaxLength(30); entity.Property(x => x.CreatedBy).HasMaxLength(200);
            entity.Property(x => x.Version).IsConcurrencyToken();
            entity.HasIndex(x => new { x.ClubId, x.DisciplineId, x.EnrollmentId, x.StartPeriod }); Scope(entity);
        });
        modelBuilder.Entity<FeeAmountAdjustment>(entity =>
        {
            entity.ToTable("fee_amount_adjustments"); entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.PreviousAmount).HasPrecision(19, 2); entity.Property(x => x.NewAmount).HasPrecision(19, 2);
            entity.Property(x => x.PreviousLateCharge).HasPrecision(19, 2); entity.Property(x => x.NewLateCharge).HasPrecision(19, 2);
            entity.Property(x => x.Reason).HasMaxLength(60); entity.Property(x => x.ChangedBy).HasMaxLength(200);
            entity.HasIndex(x => new { x.ClubId, x.DisciplineId, x.FeeId, x.ChangedAt }); Scope(entity);
        });
        modelBuilder.Entity<LateChargePolicyVersion>(entity =>
        {
            entity.ToTable("late_charge_policy_versions", table => table.HasCheckConstraint("ck_late_charge_grace", "\"GraceDays\" BETWEEN 0 AND 365"));
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Mode).HasMaxLength(30); entity.Property(x => x.FixedAmount).HasPrecision(19, 2);
            entity.Property(x => x.Percentage).HasPrecision(9, 4); entity.Property(x => x.Tiers).HasColumnType("jsonb");
            entity.Property(x => x.CreatedBy).HasMaxLength(200);
            entity.HasIndex(x => new { x.ClubId, x.DisciplineId, x.Number }).IsUnique(); Scope(entity);
        });
        modelBuilder.Entity<FeeRegularization>(entity =>
        {
            entity.ToTable("fee_regularizations"); entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Status).HasMaxLength(30); entity.Property(x => x.CreatedBy).HasMaxLength(200);
            entity.Property(x => x.ConfirmedBy).HasMaxLength(200); entity.Property(x => x.Version).IsConcurrencyToken();
            entity.HasIndex(x => new { x.ClubId, x.DisciplineId }).IsUnique().HasFilter("\"Status\" = 'Draft'"); Scope(entity);
        });
        modelBuilder.Entity<FeeRegularizationItem>(entity =>
        {
            entity.ToTable("fee_regularization_items"); entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.BaseAmount).HasPrecision(19, 2); entity.Property(x => x.Amount).HasPrecision(19, 2);
            entity.Property(x => x.Currency).HasMaxLength(3); entity.Property(x => x.BenefitKind).HasMaxLength(30);
            entity.Property(x => x.BenefitValue).HasPrecision(19, 4); entity.Property(x => x.ExclusionReason).HasMaxLength(500);
            entity.Property(x => x.Version).IsConcurrencyToken();
            entity.HasIndex(x => new { x.ClubId, x.DisciplineId, x.RegularizationId, x.EnrollmentId, x.Period }).IsUnique(); Scope(entity);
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
