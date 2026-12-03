using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Sports.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddR5GuardianLinks : Migration
    {
        private static readonly string[] ClubIdDisciplineIdIdColumns = ["ClubId", "DisciplineId", "Id"];
        private static readonly string[] ClubIdDisciplineIdEnrollmentIdGuardianIdColumns = ["ClubId", "DisciplineId", "EnrollmentId", "GuardianId"];
        private static readonly string[] ClubIdGuardianIdColumns = ["ClubId", "GuardianId"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "guardian_links",
                schema: "sports",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    EnrollmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    GuardianId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RevokedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    RevocationReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_guardian_links", x => x.Id);
                    table.CheckConstraint("ck_guardian_links_scope", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid AND \"DisciplineId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.ForeignKey(
                        name: "FK_guardian_links_enrollments_ClubId_DisciplineId_EnrollmentId",
                        columns: x => new { x.ClubId, x.DisciplineId, x.EnrollmentId },
                        principalSchema: "sports",
                        principalTable: "enrollments",
                        principalColumns: ClubIdDisciplineIdIdColumns,
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_guardian_links_ClubId_DisciplineId_EnrollmentId_GuardianId",
                schema: "sports",
                table: "guardian_links",
                columns: ClubIdDisciplineIdEnrollmentIdGuardianIdColumns,
                unique: true,
                filter: "\"RevokedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_guardian_links_ClubId_GuardianId",
                schema: "sports",
                table: "guardian_links",
                columns: ClubIdGuardianIdColumns);

            migrationBuilder.Sql("""
                ALTER TABLE sports.guardian_links ENABLE ROW LEVEL SECURITY; ALTER TABLE sports.guardian_links FORCE ROW LEVEL SECURITY;
                CREATE POLICY sports_guardian_links_scope ON sports.guardian_links FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid)) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
                -- Un vínculo sólo admite una transición: activo -> revocado. Nunca se borra ni se reactiva (AC-016-15).
                CREATE OR REPLACE FUNCTION sports.protect_guardian_link() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'guardian links are never deleted'; END IF;
                    IF OLD."RevokedAt" IS NOT NULL OR NEW."RevokedAt" IS NULL
                       OR NEW."GuardianId" <> OLD."GuardianId" OR NEW."EnrollmentId" <> OLD."EnrollmentId"
                       OR NEW."DisciplineId" <> OLD."DisciplineId" OR NEW."ClubId" <> OLD."ClubId" OR NEW."CreatedAt" <> OLD."CreatedAt" OR NEW."CreatedBy" <> OLD."CreatedBy"
                    THEN RAISE EXCEPTION 'guardian links only allow a single revocation'; END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER sports_guardian_links_protect BEFORE UPDATE OR DELETE ON sports.guardian_links FOR EACH ROW EXECUTE FUNCTION sports.protect_guardian_link();
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tucuota_app') THEN
                    GRANT SELECT, INSERT, UPDATE ON sports.guardian_links TO tucuota_app;
                END IF; END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS sports.protect_guardian_link() CASCADE;");

            migrationBuilder.DropTable(
                name: "guardian_links",
                schema: "sports");
        }
    }
}
