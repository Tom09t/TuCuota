using Microsoft.EntityFrameworkCore;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Sports.Guardians;
using TuCuota.Modules.Sports.Auditing;
using TuCuota.Modules.Sports.Importing;
using TuCuota.Modules.Sports.Registry;

namespace TuCuota.Modules.Sports.Persistence;

public sealed class SportsDbContext(DbContextOptions<SportsDbContext> options, TenantContext tenant) : DbContext(options)
{
    public DbSet<Player> Players => Set<Player>();
    public DbSet<ClubPlayerProfile> PlayerProfiles => Set<ClubPlayerProfile>();
    public DbSet<SportsCategory> Categories => Set<SportsCategory>();
    public DbSet<Enrollment> Enrollments => Set<Enrollment>();
    public DbSet<CategoryChange> CategoryChanges => Set<CategoryChange>();
    public DbSet<OccasionalParticipation> OccasionalParticipations => Set<OccasionalParticipation>();
    public DbSet<SportsImportBatch> ImportBatches => Set<SportsImportBatch>();
    public DbSet<SportsImportRow> ImportRows => Set<SportsImportRow>();
    public DbSet<SportsAuditEvent> AuditEvents => Set<SportsAuditEvent>();
    public DbSet<GuardianLink> GuardianLinks => Set<GuardianLink>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("sports");
        modelBuilder.Entity<Player>(entity =>
        {
            entity.ToTable("players"); entity.HasKey(item => item.Id); entity.Property(item => item.Id).ValueGeneratedNever();
            entity.Property(item => item.NormalizedDni).HasMaxLength(32); entity.HasIndex(item => item.NormalizedDni).IsUnique();
        });
        modelBuilder.Entity<ClubPlayerProfile>(entity =>
        {
            entity.ToTable("player_profiles", table => table.HasCheckConstraint("ck_player_profiles_club_id", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid"));
            entity.HasKey(item => item.Id); entity.Property(item => item.Id).ValueGeneratedNever();
            entity.Property(item => item.FirstName).HasMaxLength(200); entity.Property(item => item.LastName).HasMaxLength(200);
            entity.Property(item => item.Phone).HasMaxLength(100); entity.Property(item => item.Email).HasMaxLength(320);
            entity.Property(item => item.GuardianName).HasMaxLength(200);
            entity.HasAlternateKey(item => new { item.ClubId, item.Id });
            entity.HasIndex(item => new { item.ClubId, item.PlayerId }).IsUnique();
            entity.HasOne<Player>().WithMany().HasForeignKey(item => item.PlayerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasQueryFilter("Tenant", item => item.ClubId == tenant.ClubId);
        });
        modelBuilder.Entity<SportsCategory>(entity =>
        {
            entity.ToTable("categories", table => table.HasCheckConstraint("ck_categories_scope", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid AND \"DisciplineId\" <> '00000000-0000-0000-0000-000000000000'::uuid"));
            entity.HasKey(item => item.Id); entity.Property(item => item.Id).ValueGeneratedNever(); entity.Property(item => item.Name).HasMaxLength(200);
            entity.HasAlternateKey(item => new { item.ClubId, item.DisciplineId, item.Id });
            entity.HasIndex(item => new { item.ClubId, item.DisciplineId, item.IsActive });
            entity.HasQueryFilter("Tenant", item => item.ClubId == tenant.ClubId);
            entity.HasQueryFilter("Discipline", item => tenant.DisciplineId == null || item.DisciplineId == tenant.DisciplineId);
        });
        modelBuilder.Entity<GuardianLink>(entity =>
        {
            entity.ToTable("guardian_links", table => table.HasCheckConstraint("ck_guardian_links_scope", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid AND \"DisciplineId\" <> '00000000-0000-0000-0000-000000000000'::uuid"));
            entity.HasKey(item => item.Id); entity.Property(item => item.Id).ValueGeneratedNever();
            entity.Property(item => item.CreatedBy).HasMaxLength(200); entity.Property(item => item.RevokedBy).HasMaxLength(200);
            entity.Property(item => item.RevocationReason).HasMaxLength(500);
            // AC-016-08: un único vínculo activo por responsable, jugador y ámbito.
            entity.HasIndex(item => new { item.ClubId, item.DisciplineId, item.EnrollmentId, item.GuardianId }).IsUnique().HasFilter("\"RevokedAt\" IS NULL");
            entity.HasIndex(item => new { item.ClubId, item.GuardianId });
            entity.HasOne<Enrollment>().WithMany().HasForeignKey(item => new { item.ClubId, item.DisciplineId, item.EnrollmentId })
                .HasPrincipalKey(item => new { item.ClubId, item.DisciplineId, item.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasQueryFilter("Tenant", item => item.ClubId == tenant.ClubId);
            entity.HasQueryFilter("Discipline", item => tenant.DisciplineId == null || item.DisciplineId == tenant.DisciplineId);
        });
        modelBuilder.Entity<Enrollment>(entity =>
        {
            entity.ToTable("enrollments", table => table.HasCheckConstraint("ck_enrollments_scope", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid AND \"DisciplineId\" <> '00000000-0000-0000-0000-000000000000'::uuid"));
            entity.HasKey(item => item.Id); entity.Property(item => item.Id).ValueGeneratedNever();
            entity.HasAlternateKey(item => new { item.ClubId, item.DisciplineId, item.Id });
            entity.HasIndex(item => new { item.ClubId, item.DisciplineId, item.ProfileId }).IsUnique();
            entity.HasOne<ClubPlayerProfile>().WithMany().HasForeignKey(item => new { item.ClubId, item.ProfileId })
                .HasPrincipalKey(item => new { item.ClubId, item.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<SportsCategory>().WithMany().HasForeignKey(item => new { item.ClubId, item.DisciplineId, item.CategoryId })
                .HasPrincipalKey(item => new { item.ClubId, item.DisciplineId, item.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasQueryFilter("Tenant", item => item.ClubId == tenant.ClubId);
            entity.HasQueryFilter("Discipline", item => tenant.DisciplineId == null || item.DisciplineId == tenant.DisciplineId);
        });
        modelBuilder.Entity<CategoryChange>(entity =>
        {
            entity.ToTable("category_changes", table => table.HasCheckConstraint("ck_category_changes_scope", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid AND \"DisciplineId\" <> '00000000-0000-0000-0000-000000000000'::uuid"));
            entity.HasKey(item => item.Id); entity.Property(item => item.Id).ValueGeneratedNever();
            entity.HasIndex(item => new { item.ClubId, item.DisciplineId, item.EnrollmentId, item.ChangedAt });
            entity.HasOne<Enrollment>().WithMany().HasForeignKey(item => new { item.ClubId, item.DisciplineId, item.EnrollmentId })
                .HasPrincipalKey(item => new { item.ClubId, item.DisciplineId, item.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<SportsCategory>().WithMany().HasForeignKey(item => new { item.ClubId, item.DisciplineId, item.PreviousCategoryId })
                .HasPrincipalKey(item => new { item.ClubId, item.DisciplineId, item.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<SportsCategory>().WithMany().HasForeignKey(item => new { item.ClubId, item.DisciplineId, item.NewCategoryId })
                .HasPrincipalKey(item => new { item.ClubId, item.DisciplineId, item.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasQueryFilter("Tenant", item => item.ClubId == tenant.ClubId);
            entity.HasQueryFilter("Discipline", item => tenant.DisciplineId == null || item.DisciplineId == tenant.DisciplineId);
        });
        modelBuilder.Entity<OccasionalParticipation>(entity =>
        {
            entity.ToTable("occasional_participations", table => table.HasCheckConstraint("ck_occasional_participations_scope", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid AND \"DisciplineId\" <> '00000000-0000-0000-0000-000000000000'::uuid"));
            entity.HasKey(item => item.Id); entity.Property(item => item.Id).ValueGeneratedNever();
            entity.HasIndex(item => new { item.ClubId, item.DisciplineId, item.EnrollmentId, item.ParticipationDate });
            entity.HasOne<Enrollment>().WithMany().HasForeignKey(item => new { item.ClubId, item.DisciplineId, item.EnrollmentId })
                .HasPrincipalKey(item => new { item.ClubId, item.DisciplineId, item.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<SportsCategory>().WithMany().HasForeignKey(item => new { item.ClubId, item.DisciplineId, item.CategoryId })
                .HasPrincipalKey(item => new { item.ClubId, item.DisciplineId, item.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasQueryFilter("Tenant", item => item.ClubId == tenant.ClubId);
            entity.HasQueryFilter("Discipline", item => tenant.DisciplineId == null || item.DisciplineId == tenant.DisciplineId);
        });
        modelBuilder.Entity<SportsImportBatch>(entity =>
        {
            entity.ToTable("import_batches", table => table.HasCheckConstraint("ck_import_batches_scope", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid AND \"DisciplineId\" <> '00000000-0000-0000-0000-000000000000'::uuid"));
            entity.HasKey(item => item.Id); entity.Property(item => item.Id).ValueGeneratedNever();
            entity.Property(item => item.FileHash).HasMaxLength(64); entity.Property(item => item.OriginalFileName).HasMaxLength(255); entity.Property(item => item.UploadedBy).HasMaxLength(200);
            entity.Property(item => item.Status).HasMaxLength(20).HasDefaultValue("preview"); entity.Property(item => item.ConfirmedBy).HasMaxLength(200);
            entity.HasAlternateKey(item => new { item.ClubId, item.DisciplineId, item.Id });
            entity.HasIndex(item => new { item.ClubId, item.DisciplineId, item.FileHash }).IsUnique();
            entity.HasQueryFilter("Tenant", item => item.ClubId == tenant.ClubId);
            entity.HasQueryFilter("Discipline", item => tenant.DisciplineId == null || item.DisciplineId == tenant.DisciplineId);
        });
        modelBuilder.Entity<SportsImportRow>(entity =>
        {
            entity.ToTable("import_rows", table => table.HasCheckConstraint("ck_import_rows_scope", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid AND \"DisciplineId\" <> '00000000-0000-0000-0000-000000000000'::uuid"));
            entity.HasKey(item => item.Id); entity.Property(item => item.Id).ValueGeneratedNever();
            entity.Property(item => item.Classification).HasMaxLength(20); entity.Property(item => item.ErrorCode).HasMaxLength(100);
            entity.Property(item => item.NormalizedDni).HasMaxLength(32); entity.Property(item => item.FirstName).HasMaxLength(200); entity.Property(item => item.LastName).HasMaxLength(200); entity.Property(item => item.CategoryName).HasMaxLength(200);
            entity.Property(item => item.Phone).HasMaxLength(100); entity.Property(item => item.Email).HasMaxLength(320); entity.Property(item => item.GuardianName).HasMaxLength(200);
            entity.Property(item => item.ExcludedBy).HasMaxLength(200);
            entity.HasIndex(item => new { item.ClubId, item.DisciplineId, item.BatchId, item.RowNumber }).IsUnique();
            entity.HasOne<SportsImportBatch>().WithMany().HasForeignKey(item => new { item.ClubId, item.DisciplineId, item.BatchId })
                .HasPrincipalKey(item => new { item.ClubId, item.DisciplineId, item.Id }).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<SportsCategory>().WithMany().HasForeignKey(item => new { item.ClubId, item.DisciplineId, item.CategoryId })
                .HasPrincipalKey(item => new { item.ClubId, item.DisciplineId, item.Id }).OnDelete(DeleteBehavior.Restrict);
            entity.HasQueryFilter("Tenant", item => item.ClubId == tenant.ClubId);
            entity.HasQueryFilter("Discipline", item => tenant.DisciplineId == null || item.DisciplineId == tenant.DisciplineId);
        });
        modelBuilder.Entity<SportsAuditEvent>(entity =>
        {
            entity.ToTable("audit_events", table => table.HasCheckConstraint("ck_sports_audit_scope", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid AND \"DisciplineId\" <> '00000000-0000-0000-0000-000000000000'::uuid"));
            entity.HasKey(item => item.AuditId); entity.Property(item => item.AuditId).ValueGeneratedNever();
            entity.Property(item => item.ActorId).HasMaxLength(200); entity.Property(item => item.ActorType).HasMaxLength(100);
            entity.Property(item => item.SessionId).HasMaxLength(200); entity.Property(item => item.Action).HasMaxLength(200);
            entity.Property(item => item.ResourceType).HasMaxLength(100); entity.Property(item => item.ResourceId).HasMaxLength(200);
            entity.Property(item => item.Result).HasMaxLength(100); entity.Property(item => item.NewValues).HasColumnType("jsonb");
            entity.Property(item => item.CorrelationId).HasMaxLength(64); entity.HasIndex(item => new { item.ClubId, item.DisciplineId, item.OccurredAt });
            entity.HasQueryFilter("Tenant", item => item.ClubId == tenant.ClubId);
            entity.HasQueryFilter("Discipline", item => tenant.DisciplineId == null || item.DisciplineId == tenant.DisciplineId);
        });
    }
}
