using Microsoft.EntityFrameworkCore;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Payments.Domain;

namespace TuCuota.Modules.Payments.Persistence;

public sealed class PaymentsDbContext(DbContextOptions<PaymentsDbContext> options, TenantContext tenant) : DbContext(options)
{
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentAllocation> Allocations => Set<PaymentAllocation>();
    public DbSet<PaymentReversal> Reversals => Set<PaymentReversal>();
    public DbSet<PaymentsAuditEvent> AuditEvents => Set<PaymentsAuditEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("payments");
        modelBuilder.Entity<Payment>(entity =>
        {
            entity.ToTable("payments", table =>
            {
                table.HasCheckConstraint("ck_payment_scope", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid AND \"DisciplineId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                table.HasCheckConstraint("ck_payment_amount", "\"Amount\" > 0");
                table.HasCheckConstraint("ck_payment_origin", "\"Origin\" IN ('External', 'Gateway')");
                table.HasCheckConstraint("ck_payment_external_method", "\"Origin\" <> 'External' OR \"Method\" IN ('Cash', 'BankTransfer', 'Other')");
            });
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Origin).HasMaxLength(30); entity.Property(x => x.Method).HasMaxLength(30);
            entity.Property(x => x.MethodDetail).HasMaxLength(200); entity.Property(x => x.Amount).HasPrecision(19, 2);
            entity.Property(x => x.Currency).HasMaxLength(3); entity.Property(x => x.Status).HasMaxLength(30);
            entity.Property(x => x.RegisteredBy).HasMaxLength(200); entity.Property(x => x.RegisteredByRole).HasMaxLength(100);
            entity.Property(x => x.IdempotencyKey).HasMaxLength(100); entity.Property(x => x.RequestHash).HasMaxLength(64);
            entity.Property(x => x.Notes).HasMaxLength(500);
            entity.HasIndex(x => new { x.ClubId, x.DisciplineId, x.IdempotencyKey }).IsUnique();
            entity.HasIndex(x => new { x.ClubId, x.DisciplineId, x.PaidOn });
            Scope(entity);
        });
        modelBuilder.Entity<PaymentAllocation>(entity =>
        {
            entity.ToTable("allocations", table => table.HasCheckConstraint("ck_allocation_amount",
                "\"FeeAmount\" >= 0 AND \"LateCharge\" >= 0 AND \"Amount\" = \"FeeAmount\" + \"LateCharge\""));
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Amount).HasPrecision(19, 2); entity.Property(x => x.Currency).HasMaxLength(3);
            entity.Property(x => x.FeeAmount).HasPrecision(19, 2); entity.Property(x => x.LateCharge).HasPrecision(19, 2);
            entity.HasOne<Payment>().WithMany().HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
            // Una cuota tiene a lo sumo una imputación vigente (sin reversión); lo garantiza el trigger
            // payments.ensure_single_active_allocation, además del bloqueo de la cuota en Billing.
            entity.HasIndex(x => new { x.ClubId, x.DisciplineId, x.FeeId });
            entity.HasIndex(x => new { x.PaymentId, x.FeeId }).IsUnique();
            Scope(entity);
        });
        modelBuilder.Entity<PaymentReversal>(entity =>
        {
            entity.ToTable("reversals", table => table.HasCheckConstraint("ck_reversal_reason", "length(btrim(\"Reason\")) >= 3"));
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Reason).HasMaxLength(500); entity.Property(x => x.ReversedBy).HasMaxLength(200);
            entity.Property(x => x.ReversedByRole).HasMaxLength(100);
            entity.HasOne<Payment>().WithMany().HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => x.PaymentId).IsUnique();
            Scope(entity);
        });
        modelBuilder.Entity<PaymentsAuditEvent>(entity =>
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
