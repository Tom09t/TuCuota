using Microsoft.EntityFrameworkCore;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Access.Auditing;
using TuCuota.Modules.Access.Clubs;
using TuCuota.Modules.Access.Guardians;
using TuCuota.Modules.Access.Identity;
using TuCuota.Modules.Access.Reliability;

namespace TuCuota.Modules.Access.Persistence;

public sealed class AccessDbContext(DbContextOptions<AccessDbContext> options, TenantContext tenant)
    : DbContext(options)
{
    public DbSet<TenantBoundaryProbe> TenantBoundaryProbes => Set<TenantBoundaryProbe>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<InboxMessage> InboxMessages => Set<InboxMessage>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();
    public DbSet<FunctionalAuditEvent> FunctionalAuditEvents => Set<FunctionalAuditEvent>();
    public DbSet<Club> Clubs => Set<Club>();
    public DbSet<ClubLogo> ClubLogos => Set<ClubLogo>();
    public DbSet<Discipline> Disciplines => Set<Discipline>();
    public DbSet<PlatformAdministrator> PlatformAdministrators => Set<PlatformAdministrator>();
    public DbSet<AdministrativeSession> AdministrativeSessions => Set<AdministrativeSession>();
    public DbSet<AdministrativeAccount> AdministrativeAccounts => Set<AdministrativeAccount>();
    public DbSet<AdministrativeLoginEntry> AdministrativeLoginDirectory => Set<AdministrativeLoginEntry>();
    public DbSet<TenantAdministrativeSession> TenantAdministrativeSessions => Set<TenantAdministrativeSession>();
    public DbSet<PasswordRecoveryToken> PasswordRecoveryTokens => Set<PasswordRecoveryToken>();
    public DbSet<Guardian> Guardians => Set<Guardian>();
    public DbSet<GuardianOtpChallenge> GuardianOtpChallenges => Set<GuardianOtpChallenge>();
    public DbSet<GuardianSession> GuardianSessions => Set<GuardianSession>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("access");
        modelBuilder.Entity<ClubLogo>(entity =>
        {
            entity.ToTable("club_logos");
            entity.HasKey(logo => logo.ClubId);
            entity.Property(logo => logo.ContentType).HasMaxLength(40);
            entity.Property(logo => logo.Sha256).HasMaxLength(64);
            entity.Property(logo => logo.UploadedBy).HasMaxLength(200);
            entity.HasOne<Club>().WithOne().HasForeignKey<ClubLogo>(logo => logo.ClubId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Club>(entity =>
        {
            entity.ToTable("clubs");
            entity.HasKey(club => club.Id);
            entity.Property(club => club.Id).ValueGeneratedNever();
            entity.Property(club => club.Name).HasMaxLength(200);
            entity.Property(club => club.Slug).HasMaxLength(100);
            entity.Property(club => club.DisplayName).HasMaxLength(200);
            entity.Property(club => club.LogoUrl).HasMaxLength(2048);
            entity.Property(club => club.PrimaryColor).HasMaxLength(7);
            entity.Property(club => club.SecondaryColor).HasMaxLength(7);
            entity.Property(club => club.CoverImageUrl).HasMaxLength(2048);
            entity.HasIndex(club => club.Slug).IsUnique();
        });
        modelBuilder.Entity<Discipline>(entity =>
        {
            entity.ToTable("disciplines", table => table.HasCheckConstraint(
                "ck_disciplines_club_id", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid"));
            entity.HasKey(discipline => discipline.Id);
            entity.HasAlternateKey(discipline => new { discipline.ClubId, discipline.Id });
            entity.Property(discipline => discipline.Id).ValueGeneratedNever();
            entity.Property(discipline => discipline.Name).HasMaxLength(200);
            entity.Property(discipline => discipline.Slug).HasMaxLength(100);
            entity.HasIndex(discipline => new { discipline.ClubId, discipline.Slug }).IsUnique();
            entity.HasQueryFilter("Tenant", discipline => discipline.ClubId == tenant.ClubId);
        });
        modelBuilder.Entity<PlatformAdministrator>(entity =>
        {
            entity.ToTable("platform_administrators");
            entity.HasKey(user => user.Id);
            entity.Property(user => user.Id).ValueGeneratedNever();
            entity.Property(user => user.Email).HasMaxLength(320);
            entity.Property(user => user.NormalizedEmail).HasMaxLength(320);
            entity.Property(user => user.PasswordHash).HasMaxLength(1000);
            entity.Property(user => user.SecurityStamp).HasMaxLength(64);
            entity.HasIndex(user => user.NormalizedEmail).IsUnique();
        });
        modelBuilder.Entity<AdministrativeSession>(entity =>
        {
            entity.ToTable("administrative_sessions");
            entity.HasKey(session => session.Id);
            entity.Property(session => session.Id).ValueGeneratedNever();
            entity.Property(session => session.SecurityStamp).HasMaxLength(64);
            entity.HasIndex(session => new { session.AdministratorId, session.ExpiresAt });
            entity.HasOne(session => session.Administrator)
                .WithMany().HasForeignKey(session => session.AdministratorId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<AdministrativeLoginEntry>(entity =>
        {
            entity.ToTable("administrative_login_directory");
            entity.HasKey(item => item.AccountId);
            entity.Property(item => item.AccountId).ValueGeneratedNever();
            entity.Property(item => item.NormalizedEmail).HasMaxLength(320);
            entity.HasIndex(item => item.NormalizedEmail);
        });
        modelBuilder.Entity<AdministrativeAccount>(entity =>
        {
            entity.ToTable("administrative_accounts", table =>
            {
                table.HasCheckConstraint("ck_administrative_accounts_club_id", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                table.HasCheckConstraint("ck_administrative_accounts_role_scope",
                    "(\"Role\" = 'Delegate' AND \"DisciplineId\" IS NULL) OR (\"Role\" = 'DisciplineAdministrator' AND \"DisciplineId\" IS NOT NULL)");
            });
            entity.HasKey(account => account.Id);
            entity.Property(account => account.Id).ValueGeneratedNever();
            entity.Property(account => account.Email).HasMaxLength(320);
            entity.Property(account => account.NormalizedEmail).HasMaxLength(320);
            entity.Property(account => account.PasswordHash).HasMaxLength(1000);
            entity.Property(account => account.SecurityStamp).HasMaxLength(64);
            entity.Property(account => account.Role).HasMaxLength(64);
            entity.HasAlternateKey(account => new { account.ClubId, account.Id });
            entity.HasIndex(account => new { account.ClubId, account.NormalizedEmail }).IsUnique();
            entity.HasOne<Discipline>().WithMany().HasForeignKey(account => new { account.ClubId, account.DisciplineId })
                .HasPrincipalKey(discipline => new { discipline.ClubId, discipline.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasQueryFilter("Tenant", account => account.ClubId == tenant.ClubId);
        });
        modelBuilder.Entity<TenantAdministrativeSession>(entity =>
        {
            entity.ToTable("tenant_administrative_sessions", table => table.HasCheckConstraint(
                "ck_tenant_administrative_sessions_club_id", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid"));
            entity.HasKey(session => session.Id);
            entity.Property(session => session.Id).ValueGeneratedNever();
            entity.Property(session => session.SecurityStamp).HasMaxLength(64);
            entity.HasIndex(session => new { session.ClubId, session.AccountId, session.ExpiresAt });
            entity.HasOne(session => session.Account).WithMany()
                .HasForeignKey(session => new { session.ClubId, session.AccountId })
                .HasPrincipalKey(account => new { account.ClubId, account.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasQueryFilter("Tenant", session => session.ClubId == tenant.ClubId);
        });
        modelBuilder.Entity<PasswordRecoveryToken>(entity =>
        {
            entity.ToTable("password_recovery_tokens", table => table.HasCheckConstraint(
                "ck_password_recovery_tokens_club_id", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid"));
            entity.HasKey(token => token.Id);
            entity.Property(token => token.Id).ValueGeneratedNever();
            entity.Property(token => token.TokenHash).HasMaxLength(64);
            entity.HasIndex(token => token.TokenHash).IsUnique();
            entity.HasIndex(token => new { token.ClubId, token.AccountId, token.ExpiresAt });
            entity.HasOne(token => token.Account).WithMany()
                .HasForeignKey(token => new { token.ClubId, token.AccountId })
                .HasPrincipalKey(account => new { account.ClubId, account.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasQueryFilter("Tenant", token => token.ClubId == tenant.ClubId);
        });
        modelBuilder.Entity<Guardian>(entity =>
        {
            entity.ToTable("guardians", table => table.HasCheckConstraint("ck_guardians_club_id", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid"));
            entity.HasKey(item => item.Id); entity.Property(item => item.Id).ValueGeneratedNever();
            entity.Property(item => item.FullName).HasMaxLength(200); entity.Property(item => item.Email).HasMaxLength(320);
            entity.Property(item => item.NormalizedEmail).HasMaxLength(320); entity.Property(item => item.CreatedBy).HasMaxLength(200);
            entity.HasAlternateKey(item => new { item.ClubId, item.Id });
            entity.HasIndex(item => new { item.ClubId, item.NormalizedEmail }).IsUnique();
            entity.HasQueryFilter("Tenant", item => item.ClubId == tenant.ClubId);
        });
        modelBuilder.Entity<GuardianOtpChallenge>(entity =>
        {
            entity.ToTable("guardian_otp_challenges", table =>
            {
                table.HasCheckConstraint("ck_guardian_otp_club_id", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                table.HasCheckConstraint("ck_guardian_otp_attempts", "\"FailedAttempts\" >= 0");
            });
            entity.HasKey(item => item.Id); entity.Property(item => item.Id).ValueGeneratedNever();
            entity.Property(item => item.DniHash).HasMaxLength(64); entity.Property(item => item.CodeHash).HasMaxLength(64);
            entity.HasIndex(item => new { item.ClubId, item.DniHash, item.CreatedAt });
            entity.HasIndex(item => new { item.ClubId, item.GuardianId, item.CreatedAt });
            entity.HasOne<Guardian>().WithMany().HasForeignKey(item => new { item.ClubId, item.GuardianId })
                .HasPrincipalKey(item => new { item.ClubId, item.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasQueryFilter("Tenant", item => item.ClubId == tenant.ClubId);
        });
        modelBuilder.Entity<GuardianSession>(entity =>
        {
            entity.ToTable("guardian_sessions", table => table.HasCheckConstraint("ck_guardian_sessions_club_id", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid"));
            entity.HasKey(item => item.Id); entity.Property(item => item.Id).ValueGeneratedNever();
            entity.HasIndex(item => new { item.ClubId, item.GuardianId, item.ExpiresAt });
            entity.HasOne<Guardian>().WithMany().HasForeignKey(item => new { item.ClubId, item.GuardianId })
                .HasPrincipalKey(item => new { item.ClubId, item.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasQueryFilter("Tenant", item => item.ClubId == tenant.ClubId);
        });
        modelBuilder.Entity<TenantBoundaryProbe>(entity =>
        {
            entity.ToTable("tenant_boundary_probes", table => table.HasCheckConstraint(
                "ck_tenant_boundary_probes_club_id",
                "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid"));
            entity.HasKey(probe => probe.Id);
            entity.Property(probe => probe.Id).ValueGeneratedNever();
            entity.Property(probe => probe.ClubId).IsRequired();
            entity.Property(probe => probe.CreatedAt).IsRequired();
            entity.Property(probe => probe.Version).HasDefaultValue(1L).IsConcurrencyToken();
            entity.HasIndex(probe => new { probe.ClubId, probe.CreatedAt });
            entity.HasQueryFilter("Tenant", probe => probe.ClubId == tenant.ClubId);
        });

        modelBuilder.Entity<OutboxMessage>(entity =>
        {
            entity.ToTable("outbox_messages", table =>
            {
                table.HasCheckConstraint("ck_outbox_messages_club_id", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                table.HasCheckConstraint("ck_outbox_messages_attempt_count", "\"AttemptCount\" >= 0");
                table.HasCheckConstraint(
                    "ck_outbox_messages_lease",
                    "(\"LeaseOwner\" IS NULL) = (\"LeaseExpiresAt\" IS NULL)");
            });
            entity.HasKey(message => message.MessageId);
            entity.Property(message => message.MessageId).ValueGeneratedNever();
            entity.Property(message => message.MessageType).HasMaxLength(200);
            entity.Property(message => message.Payload).HasColumnType("jsonb");
            entity.Property(message => message.CorrelationId).HasMaxLength(64);
            entity.Property(message => message.LeaseOwner).HasMaxLength(100);
            entity.HasIndex(message => new { message.ClubId, message.AvailableAt, message.ProcessedAt });
            entity.HasQueryFilter("Tenant", message => message.ClubId == tenant.ClubId);
        });

        modelBuilder.Entity<InboxMessage>(entity =>
        {
            entity.ToTable("inbox_messages", table =>
            {
                table.HasCheckConstraint("ck_inbox_messages_club_id", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                table.HasCheckConstraint("ck_inbox_messages_attempt_count", "\"AttemptCount\" >= 0");
            });
            entity.HasKey(message => new { message.Consumer, message.MessageId });
            entity.Property(message => message.Consumer).HasMaxLength(200);
            entity.Property(message => message.PayloadHash).HasMaxLength(64);
            entity.Property(message => message.CorrelationId).HasMaxLength(64);
            entity.Property(message => message.ResultReference).HasMaxLength(500);
            entity.HasIndex(message => new { message.ClubId, message.ReceivedAt });
            entity.HasQueryFilter("Tenant", message => message.ClubId == tenant.ClubId);
        });

        modelBuilder.Entity<IdempotencyRecord>(entity =>
        {
            entity.ToTable("idempotency_records", table =>
            {
                table.HasCheckConstraint("ck_idempotency_records_club_id", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                table.HasCheckConstraint("ck_idempotency_records_expiration", "\"ExpiresAt\" >= \"CreatedAt\"");
            });
            entity.HasKey(record => record.Id);
            entity.Property(record => record.Id).ValueGeneratedNever();
            entity.Property(record => record.OperationScope).HasMaxLength(200);
            entity.Property(record => record.Key).HasMaxLength(200);
            entity.Property(record => record.RequestHash).HasMaxLength(64);
            entity.Property(record => record.Status).HasMaxLength(32);
            entity.Property(record => record.ResourceReference).HasMaxLength(500);
            entity.Property(record => record.ResponseReference).HasMaxLength(500);
            entity.Property(record => record.CorrelationId).HasMaxLength(64);
            entity.HasIndex(record => new { record.ClubId, record.OperationScope, record.Key }).IsUnique();
            entity.HasQueryFilter("Tenant", record => record.ClubId == tenant.ClubId);
        });

        modelBuilder.Entity<FunctionalAuditEvent>(entity =>
        {
            entity.ToTable("functional_audit_events", table =>
            {
                table.HasCheckConstraint("ck_functional_audit_events_club_id", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                table.HasCheckConstraint("ck_functional_audit_events_schema_version", "\"SchemaVersion\" > 0");
            });
            entity.HasKey(audit => audit.AuditId);
            entity.Property(audit => audit.AuditId).ValueGeneratedNever();
            entity.Property(audit => audit.ActorId).HasMaxLength(200);
            entity.Property(audit => audit.ActorType).HasMaxLength(100);
            entity.Property(audit => audit.SessionId).HasMaxLength(200);
            entity.Property(audit => audit.Module).HasMaxLength(100);
            entity.Property(audit => audit.Action).HasMaxLength(200);
            entity.Property(audit => audit.ResourceType).HasMaxLength(200);
            entity.Property(audit => audit.ResourceId).HasMaxLength(200);
            entity.Property(audit => audit.Result).HasMaxLength(100);
            entity.Property(audit => audit.Reason).HasMaxLength(500);
            entity.Property(audit => audit.PreviousValues).HasColumnType("jsonb");
            entity.Property(audit => audit.NewValues).HasColumnType("jsonb");
            entity.Property(audit => audit.CorrelationId).HasMaxLength(64);
            entity.Property(audit => audit.Channel).HasMaxLength(100);
            entity.HasIndex(audit => new { audit.ClubId, audit.OccurredAt });
            entity.HasIndex(audit => audit.CorrelationId);
            entity.HasQueryFilter("Tenant", audit => audit.ClubId == tenant.ClubId);
        });
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        AdvanceConcurrencyVersions();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        AdvanceConcurrencyVersions();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void AdvanceConcurrencyVersions()
    {
        foreach (var entry in ChangeTracker.Entries<TenantBoundaryProbe>())
        {
            if (entry.State == EntityState.Modified)
            {
                entry.Property(probe => probe.Version).CurrentValue =
                    entry.Property(probe => probe.Version).OriginalValue + 1;
            }
        }
    }
}
