using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Commercial.Domain;

namespace TuCuota.Modules.Commercial.Persistence;

public sealed class CommercialDbContext(DbContextOptions<CommercialDbContext> options, TenantContext tenant) : DbContext(options)
{
    public DbSet<CommercialContract> Contracts => Set<CommercialContract>();
    public DbSet<ContractVersion> Versions => Set<ContractVersion>();
    public DbSet<ContractChange> Changes => Set<ContractChange>();
    public DbSet<GraceExemptMonth> GraceExemptions => Set<GraceExemptMonth>();
    public DbSet<CommercialAlert> Alerts => Set<CommercialAlert>();
    public DbSet<CommercialAuditEvent> AuditEvents => Set<CommercialAuditEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("commercial");
        modelBuilder.Entity<CommercialContract>(entity =>
        {
            entity.ToTable("contracts"); entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.ResponsibleName).HasMaxLength(200); entity.Property(x => x.CreatedBy).HasMaxLength(200);
            entity.Property(x => x.Version).IsConcurrencyToken();
            // Un único contrato por responsable: el club (DisciplineId nulo) o cada disciplina.
            entity.HasIndex(x => new { x.ClubId, x.DisciplineId }).IsUnique().AreNullsDistinct(false); Scope(entity);
        });
        modelBuilder.Entity<ContractVersion>(entity =>
        {
            entity.ToTable("contract_versions", table =>
            {
                table.HasCheckConstraint("ck_contract_version_conditions", "\"MinimumPayments\" >= 0 AND \"PenaltyAmount\" >= 0 AND \"PenaltyMode\" IN ('FixedMonthly', 'PerMissingPayment')");
                table.HasCheckConstraint("ck_contract_version_start", "EXTRACT(DAY FROM \"StartMonth\") = 1 AND (\"EndDate\" IS NULL OR \"EndDate\" >= \"StartMonth\")");
            });
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Status).HasMaxLength(30); entity.Property(x => x.PenaltyMode).HasMaxLength(30);
            entity.Property(x => x.PenaltyAmount).HasPrecision(19, 2); entity.Property(x => x.CancellationReason).HasMaxLength(500);
            entity.Property(x => x.ConfirmedBy).HasMaxLength(200); entity.Property(x => x.CancelledBy).HasMaxLength(200);
            entity.Property(x => x.CreatedBy).HasMaxLength(200); entity.Property(x => x.Version).IsConcurrencyToken();
            entity.HasIndex(x => new { x.ClubId, x.ContractId, x.Number }).IsUnique();
            entity.HasIndex(x => new { x.ClubId, x.ContractId, x.StartMonth }).IsUnique().HasFilter("\"Status\" = 'Confirmed'"); Scope(entity);
        });
        modelBuilder.Entity<ContractChange>(entity =>
        {
            entity.ToTable("contract_changes"); entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Kind).HasMaxLength(60); entity.Property(x => x.PreviousValues).HasColumnType("jsonb");
            entity.Property(x => x.NewValues).HasColumnType("jsonb"); entity.Property(x => x.Reason).HasMaxLength(500);
            entity.Property(x => x.ChangedBy).HasMaxLength(200);
            entity.HasIndex(x => new { x.ClubId, x.ContractId, x.ChangedAt }); Scope(entity);
        });
        modelBuilder.Entity<GraceExemptMonth>(entity =>
        {
            entity.ToTable("grace_exempt_months"); entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever(); entity.Property(x => x.RecordedBy).HasMaxLength(200);
            entity.HasIndex(x => new { x.ClubId, x.ContractId, x.Month }).IsUnique(); Scope(entity);
        });
        modelBuilder.Entity<CommercialAlert>(entity =>
        {
            entity.ToTable("alerts"); entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Kind).HasMaxLength(40); entity.Property(x => x.ResponsibleName).HasMaxLength(200);
            entity.HasIndex(x => new { x.ClubId, x.ContractId, x.Kind, x.TargetDate, x.ThresholdDays }).IsUnique(); Scope(entity);
        });
        modelBuilder.Entity<CommercialAuditEvent>(entity =>
        {
            entity.ToTable("audit_events"); entity.HasKey(x => x.AuditId); entity.Property(x => x.AuditId).ValueGeneratedNever();
            entity.Property(x => x.ActorId).HasMaxLength(200); entity.Property(x => x.ActorType).HasMaxLength(100);
            entity.Property(x => x.SessionId).HasMaxLength(200); entity.Property(x => x.Action).HasMaxLength(200);
            entity.Property(x => x.ResourceType).HasMaxLength(100); entity.Property(x => x.ResourceId).HasMaxLength(200);
            entity.Property(x => x.Result).HasMaxLength(100); entity.Property(x => x.PreviousValues).HasColumnType("jsonb");
            entity.Property(x => x.NewValues).HasColumnType("jsonb"); entity.Property(x => x.CorrelationId).HasMaxLength(64);
            entity.HasIndex(x => new { x.ClubId, x.OccurredAt }); Scope(entity);
        });

        void Scope<T>(EntityTypeBuilder<T> entity) where T : class =>
            entity.HasQueryFilter("Tenant", x => EF.Property<Guid>(x, "ClubId") == tenant.ClubId);
    }
}
