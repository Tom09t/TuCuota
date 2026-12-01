using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Sports.Persistence.Migrations;

public partial class AddR3SportsRegistryLifecycle : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE sports.enrollments ADD COLUMN "UpdatedAt" timestamptz NOT NULL DEFAULT CURRENT_TIMESTAMP;
        ALTER TABLE sports.enrollments ADD CONSTRAINT "AK_enrollments_ClubId_DisciplineId_Id" UNIQUE ("ClubId", "DisciplineId", "Id");
        CREATE TABLE sports.category_changes (
            "Id" uuid PRIMARY KEY, "ClubId" uuid NOT NULL, "DisciplineId" uuid NOT NULL,
            "EnrollmentId" uuid NOT NULL, "PreviousCategoryId" uuid NOT NULL, "NewCategoryId" uuid NOT NULL, "ChangedAt" timestamptz NOT NULL,
            CONSTRAINT ck_category_changes_scope CHECK ("ClubId" <> '00000000-0000-0000-0000-000000000000'::uuid AND "DisciplineId" <> '00000000-0000-0000-0000-000000000000'::uuid),
            CONSTRAINT "FK_category_changes_enrollment_scope" FOREIGN KEY ("ClubId", "DisciplineId", "EnrollmentId") REFERENCES sports.enrollments("ClubId", "DisciplineId", "Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_category_changes_previous_category_scope" FOREIGN KEY ("ClubId", "DisciplineId", "PreviousCategoryId") REFERENCES sports.categories("ClubId", "DisciplineId", "Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_category_changes_new_category_scope" FOREIGN KEY ("ClubId", "DisciplineId", "NewCategoryId") REFERENCES sports.categories("ClubId", "DisciplineId", "Id") ON DELETE RESTRICT);
        CREATE INDEX "IX_category_changes_scope_history" ON sports.category_changes("ClubId", "DisciplineId", "EnrollmentId", "ChangedAt");
        CREATE INDEX "IX_category_changes_previous_category" ON sports.category_changes("ClubId", "DisciplineId", "PreviousCategoryId");
        CREATE INDEX "IX_category_changes_new_category" ON sports.category_changes("ClubId", "DisciplineId", "NewCategoryId");
        ALTER TABLE sports.category_changes ENABLE ROW LEVEL SECURITY; ALTER TABLE sports.category_changes FORCE ROW LEVEL SECURITY;
        CREATE POLICY sports_category_changes_scope ON sports.category_changes
        USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid))
        WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
        DO $$ BEGIN IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tucuota_app') THEN
            GRANT SELECT, INSERT ON sports.category_changes TO tucuota_app;
            GRANT UPDATE ON sports.player_profiles, sports.categories, sports.enrollments TO tucuota_app;
        END IF; END $$;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE sports.category_changes;
        ALTER TABLE sports.enrollments DROP CONSTRAINT "AK_enrollments_ClubId_DisciplineId_Id";
        ALTER TABLE sports.enrollments DROP COLUMN "UpdatedAt";
        """);
}
