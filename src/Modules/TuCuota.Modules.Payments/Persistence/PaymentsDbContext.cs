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
    public DbSet<OnlineCheckout> Checkouts => Set<OnlineCheckout>();
    public DbSet<OnlineCheckoutItem> CheckoutItems => Set<OnlineCheckoutItem>();
    /// <summary>Configuración global del superadministrador: sin columnas de club ni filtros de tenant.</summary>
    public DbSet<GatewayCostRate> GatewayCostRates => Set<GatewayCostRate>();
    /// <summary>Global: las notificaciones llegan sin club y se enrutan después de la consulta autoritativa.</summary>
    public DbSet<GatewayInboxEvent> Inbox => Set<GatewayInboxEvent>();
    public DbSet<GatewayConnection> Connections => Set<GatewayConnection>();
    public DbSet<GatewayProviderSetting> ProviderSettings => Set<GatewayProviderSetting>();
    public DbSet<GatewayConnectionChallenge> ConnectionChallenges => Set<GatewayConnectionChallenge>();
    /// <summary>Global: el despachador recorre todos los clubes; cada mensaje conserva club y disciplina.</summary>
    public DbSet<PaymentsOutboxMessage> Outbox => Set<PaymentsOutboxMessage>();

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
        modelBuilder.Entity<OnlineCheckout>(entity =>
        {
            entity.ToTable("checkouts", table =>
            {
                table.HasCheckConstraint("ck_checkout_status", "\"Status\" IN ('Created', 'Pending', 'Approved', 'Rejected', 'Expired', 'Cancelled', 'Failed', 'Uncertain')");
                table.HasCheckConstraint("ck_checkout_provider", "\"Provider\" IN ('Simulator', 'MercadoPago')");
                table.HasCheckConstraint("ck_checkout_amounts", "\"FeesTotal\" > 0 AND \"ServiceCharge\" >= 0 AND \"Total\" = \"FeesTotal\" + \"ServiceCharge\"");
                table.HasCheckConstraint("ck_checkout_expiry", "\"ExpiresAt\" > \"CreatedAt\"");
                table.HasCheckConstraint("ck_checkout_payment", "(\"Status\" = 'Approved') = (\"PaymentId\" IS NOT NULL)");
            });
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Provider).HasMaxLength(30); entity.Property(x => x.Status).HasMaxLength(30);
            entity.Property(x => x.Currency).HasMaxLength(3);
            entity.Property(x => x.FeesTotal).HasPrecision(19, 2); entity.Property(x => x.ServiceCharge).HasPrecision(19, 2);
            entity.Property(x => x.ServiceChargeRate).HasPrecision(6, 4); entity.Property(x => x.Total).HasPrecision(19, 2);
            entity.Property(x => x.ProviderReference).HasMaxLength(200); entity.Property(x => x.RedirectUrl).HasMaxLength(1000);
            entity.Property(x => x.ProviderPaymentId).HasMaxLength(200); entity.Property(x => x.LastSyncError).HasMaxLength(500);
            entity.Property(x => x.StatusDetail).HasMaxLength(200);
            entity.Property(x => x.IdempotencyKey).HasMaxLength(100); entity.Property(x => x.RequestHash).HasMaxLength(64);
            entity.Property(x => x.Version).IsConcurrencyToken();
            entity.HasIndex(x => new { x.ClubId, x.GuardianId, x.IdempotencyKey }).IsUnique();
            entity.HasIndex(x => new { x.Provider, x.ProviderReference }).IsUnique().HasFilter("\"ProviderReference\" IS NOT NULL");
            entity.HasIndex(x => new { x.ClubId, x.DisciplineId, x.Status });
            entity.HasIndex(x => x.PaymentId).IsUnique().HasFilter("\"PaymentId\" IS NOT NULL");
            entity.HasOne<GatewayConnection>().WithMany().HasForeignKey(x => x.ConnectionId).OnDelete(DeleteBehavior.Restrict);
            Scope(entity);
        });
        modelBuilder.Entity<OnlineCheckoutItem>(entity =>
        {
            entity.ToTable("checkout_items", table => table.HasCheckConstraint("ck_checkout_item_amount",
                "\"FeeAmount\" >= 0 AND \"LateCharge\" >= 0 AND \"Amount\" = \"FeeAmount\" + \"LateCharge\" AND \"ServiceCharge\" >= 0"));
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.FeeAmount).HasPrecision(19, 2); entity.Property(x => x.LateCharge).HasPrecision(19, 2);
            entity.Property(x => x.Amount).HasPrecision(19, 2); entity.Property(x => x.ServiceCharge).HasPrecision(19, 2);
            entity.HasOne<OnlineCheckout>().WithMany().HasForeignKey(x => x.CheckoutId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => new { x.CheckoutId, x.FeeId }).IsUnique();
            // SPEC-019: una cuota protegida por un checkout abierto no entra en otro.
            entity.HasIndex(x => x.FeeId).IsUnique().HasFilter("\"HoldActive\"").HasDatabaseName("ux_checkout_items_active_hold");
            Scope(entity);
        });
        modelBuilder.Entity<GatewayCostRate>(entity =>
        {
            entity.ToTable("gateway_cost_rates", table =>
            {
                table.HasCheckConstraint("ck_gateway_cost_rate", "\"Rate\" >= 0 AND \"Rate\" < 0.5");
                table.HasCheckConstraint("ck_gateway_cost_rate_provider", "\"Provider\" IN ('Simulator', 'MercadoPago')");
            });
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Provider).HasMaxLength(30); entity.Property(x => x.Rate).HasPrecision(6, 4);
            entity.Property(x => x.SetBy).HasMaxLength(200); entity.Property(x => x.Notes).HasMaxLength(500);
            entity.HasIndex(x => new { x.Provider, x.EffectiveFrom }).IsUnique();
        });
        modelBuilder.Entity<GatewayConnection>(entity =>
        {
            entity.ToTable("connections", table =>
            {
                table.HasCheckConstraint("ck_connection_status", "\"Status\" IN ('Active', 'Replaced', 'Revoked', 'Expired')");
                table.HasCheckConstraint("ck_connection_provider", "\"Provider\" IN ('Simulator', 'MercadoPago')");
                table.HasCheckConstraint("ck_connection_end", "(\"Status\" = 'Active') = (\"EndedAt\" IS NULL)");
                table.HasCheckConstraint("ck_connection_health", "\"Health\" IN ('Operational', 'Suspended', 'Blocked')");
            });
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Provider).HasMaxLength(30); entity.Property(x => x.Status).HasMaxLength(30);
            entity.Property(x => x.SellerAccountId).HasMaxLength(100); entity.Property(x => x.SellerLabel).HasMaxLength(200);
            entity.Property(x => x.EncryptedAccessToken).HasMaxLength(4000); entity.Property(x => x.EncryptedRefreshToken).HasMaxLength(4000);
            entity.Property(x => x.ActivatedBy).HasMaxLength(200); entity.Property(x => x.EndedBy).HasMaxLength(200);
            entity.Property(x => x.EndReason).HasMaxLength(500); entity.Property(x => x.Version).IsConcurrencyToken();
            entity.Property(x => x.Health).HasMaxLength(30).HasDefaultValue(ConnectionHealth.Operational);
            entity.Property(x => x.LastCheckError).HasMaxLength(200);
            // SPEC-017: una única cuenta receptora vigente por disciplina.
            entity.HasIndex(x => new { x.ClubId, x.DisciplineId }).IsUnique().HasFilter("\"Status\" = 'Active'").HasDatabaseName("ux_connections_active");
            entity.HasIndex(x => new { x.Provider, x.SellerAccountId });
            Scope(entity);
        });
        modelBuilder.Entity<GatewayProviderSetting>(entity =>
        {
            entity.ToTable("provider_settings", table =>
            {
                table.HasCheckConstraint("ck_provider_setting_provider", "\"Provider\" IN ('Simulator', 'MercadoPago')");
                table.HasCheckConstraint("ck_provider_setting_block", "\"GlobalBlock\" IN ('None', 'Commercial', 'Operational')");
                table.HasCheckConstraint("ck_provider_setting_monitor", "\"MonitorIntervalMinutes\" BETWEEN 5 AND 1440 AND \"FailureThreshold\" BETWEEN 1 AND 10");
            });
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Provider).HasMaxLength(30); entity.Property(x => x.GlobalBlock).HasMaxLength(30);
            entity.Property(x => x.Reason).HasMaxLength(500); entity.Property(x => x.SetBy).HasMaxLength(200);
            entity.HasIndex(x => new { x.Provider, x.SetAt }).IsUnique();
        });
        modelBuilder.Entity<GatewayConnectionChallenge>(entity =>
        {
            entity.ToTable("connection_challenges");
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.AdministratorId).HasMaxLength(200); entity.Property(x => x.Provider).HasMaxLength(30);
            entity.Property(x => x.CodeHash).HasMaxLength(64); entity.Property(x => x.StateHash).HasMaxLength(64);
            entity.Property(x => x.Result).HasMaxLength(100);
            entity.HasIndex(x => x.StateHash).IsUnique().HasFilter("\"StateHash\" IS NOT NULL");
            entity.HasIndex(x => new { x.ClubId, x.DisciplineId, x.AdministratorId, x.CreatedAt });
            Scope(entity);
        });
        modelBuilder.Entity<GatewayInboxEvent>(entity =>
        {
            entity.ToTable("gateway_inbox", table =>
                table.HasCheckConstraint("ck_gateway_inbox_status", "\"Status\" IN ('Received', 'Processed', 'Ignored', 'Failed')"));
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Provider).HasMaxLength(30); entity.Property(x => x.EventKey).HasMaxLength(200);
            entity.Property(x => x.Type).HasMaxLength(100); entity.Property(x => x.Action).HasMaxLength(100);
            entity.Property(x => x.ResourceId).HasMaxLength(200); entity.Property(x => x.Status).HasMaxLength(30);
            entity.Property(x => x.LastError).HasMaxLength(500);
            entity.HasIndex(x => new { x.Provider, x.EventKey }).IsUnique();
            entity.HasIndex(x => new { x.Status, x.NextAttemptAt });
        });
        modelBuilder.Entity<PaymentsOutboxMessage>(entity =>
        {
            entity.ToTable("outbox", table =>
                table.HasCheckConstraint("ck_payments_outbox_status", "\"Status\" IN ('Pending', 'Dispatched', 'Failed')"));
            entity.HasKey(x => x.Id); entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Type).HasMaxLength(100); entity.Property(x => x.Status).HasMaxLength(30);
            entity.Property(x => x.LastError).HasMaxLength(500);
            entity.HasIndex(x => new { x.Type, x.ResourceId }).IsUnique();
            entity.HasIndex(x => new { x.Status, x.NextAttemptAt });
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
