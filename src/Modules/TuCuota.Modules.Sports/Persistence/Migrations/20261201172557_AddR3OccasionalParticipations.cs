using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
#pragma warning disable CA1861

namespace TuCuota.Modules.Sports.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddR3OccasionalParticipations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "occasional_participations",
                schema: "sports",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    EnrollmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    CategoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    ParticipationDate = table.Column<DateOnly>(type: "date", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_occasional_participations", x => x.Id);
                    table.CheckConstraint("ck_occasional_participations_scope", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid AND \"DisciplineId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.ForeignKey(
                        name: "FK_occasional_participations_categories_ClubId_DisciplineId_Ca~",
                        columns: x => new { x.ClubId, x.DisciplineId, x.CategoryId },
                        principalSchema: "sports",
                        principalTable: "categories",
                        principalColumns: new[] { "ClubId", "DisciplineId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_occasional_participations_enrollments_ClubId_DisciplineId_E~",
                        columns: x => new { x.ClubId, x.DisciplineId, x.EnrollmentId },
                        principalSchema: "sports",
                        principalTable: "enrollments",
                        principalColumns: new[] { "ClubId", "DisciplineId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_occasional_participations_ClubId_DisciplineId_CategoryId",
                schema: "sports",
                table: "occasional_participations",
                columns: new[] { "ClubId", "DisciplineId", "CategoryId" });

            migrationBuilder.CreateIndex(
                name: "IX_occasional_participations_ClubId_DisciplineId_EnrollmentId_~",
                schema: "sports",
                table: "occasional_participations",
                columns: new[] { "ClubId", "DisciplineId", "EnrollmentId", "ParticipationDate" });

            migrationBuilder.Sql("""
                ALTER TABLE sports.occasional_participations ENABLE ROW LEVEL SECURITY;
                ALTER TABLE sports.occasional_participations FORCE ROW LEVEL SECURITY;
                CREATE POLICY sports_occasional_participations_scope ON sports.occasional_participations
                USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid))
                WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tucuota_app') THEN
                    GRANT SELECT, INSERT ON sports.occasional_participations TO tucuota_app;
                END IF; END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "occasional_participations",
                schema: "sports");
        }
    }
}
