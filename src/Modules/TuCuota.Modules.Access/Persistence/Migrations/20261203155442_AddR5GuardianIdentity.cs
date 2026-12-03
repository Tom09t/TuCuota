using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Access.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddR5GuardianIdentity : Migration
    {
        private static readonly string[] ClubIdIdColumns = ["ClubId", "Id"];
        private static readonly string[] ClubIdDniHashCreatedAtColumns = ["ClubId", "DniHash", "CreatedAt"];
        private static readonly string[] ClubIdGuardianIdCreatedAtColumns = ["ClubId", "GuardianId", "CreatedAt"];
        private static readonly string[] ClubIdGuardianIdExpiresAtColumns = ["ClubId", "GuardianId", "ExpiresAt"];
        private static readonly string[] ClubIdNormalizedEmailColumns = ["ClubId", "NormalizedEmail"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "guardians",
                schema: "access",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    FullName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    NormalizedEmail = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    EmailVerifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_guardians", x => x.Id);
                    table.UniqueConstraint("AK_guardians_ClubId_Id", x => new { x.ClubId, x.Id });
                    table.CheckConstraint("ck_guardians_club_id", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                });

            migrationBuilder.CreateTable(
                name: "guardian_otp_challenges",
                schema: "access",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    GuardianId = table.Column<Guid>(type: "uuid", nullable: false),
                    DniHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CodeHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    FailedAttempts = table.Column<int>(type: "integer", nullable: false),
                    ConsumedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    InvalidatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_guardian_otp_challenges", x => x.Id);
                    table.CheckConstraint("ck_guardian_otp_attempts", "\"FailedAttempts\" >= 0");
                    table.CheckConstraint("ck_guardian_otp_club_id", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.ForeignKey(
                        name: "FK_guardian_otp_challenges_guardians_ClubId_GuardianId",
                        columns: x => new { x.ClubId, x.GuardianId },
                        principalSchema: "access",
                        principalTable: "guardians",
                        principalColumns: ClubIdIdColumns,
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "guardian_sessions",
                schema: "access",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    GuardianId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastSeenAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_guardian_sessions", x => x.Id);
                    table.CheckConstraint("ck_guardian_sessions_club_id", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.ForeignKey(
                        name: "FK_guardian_sessions_guardians_ClubId_GuardianId",
                        columns: x => new { x.ClubId, x.GuardianId },
                        principalSchema: "access",
                        principalTable: "guardians",
                        principalColumns: ClubIdIdColumns,
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_guardian_otp_challenges_ClubId_DniHash_CreatedAt",
                schema: "access",
                table: "guardian_otp_challenges",
                columns: ClubIdDniHashCreatedAtColumns);

            migrationBuilder.CreateIndex(
                name: "IX_guardian_otp_challenges_ClubId_GuardianId_CreatedAt",
                schema: "access",
                table: "guardian_otp_challenges",
                columns: ClubIdGuardianIdCreatedAtColumns);

            migrationBuilder.CreateIndex(
                name: "IX_guardian_sessions_ClubId_GuardianId_ExpiresAt",
                schema: "access",
                table: "guardian_sessions",
                columns: ClubIdGuardianIdExpiresAtColumns);

            migrationBuilder.CreateIndex(
                name: "IX_guardians_ClubId_NormalizedEmail",
                schema: "access",
                table: "guardians",
                columns: ClubIdNormalizedEmailColumns,
                unique: true);

            migrationBuilder.Sql("""
                ALTER TABLE access.guardians ENABLE ROW LEVEL SECURITY; ALTER TABLE access.guardians FORCE ROW LEVEL SECURITY;
                CREATE POLICY guardians_tenant ON access.guardians FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid);
                ALTER TABLE access.guardian_otp_challenges ENABLE ROW LEVEL SECURITY; ALTER TABLE access.guardian_otp_challenges FORCE ROW LEVEL SECURITY;
                CREATE POLICY guardian_otp_challenges_tenant ON access.guardian_otp_challenges FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid);
                ALTER TABLE access.guardian_sessions ENABLE ROW LEVEL SECURITY; ALTER TABLE access.guardian_sessions FORCE ROW LEVEL SECURITY;
                CREATE POLICY guardian_sessions_tenant ON access.guardian_sessions FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid);
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tucuota_app') THEN
                    GRANT SELECT, INSERT, UPDATE ON access.guardians, access.guardian_otp_challenges, access.guardian_sessions TO tucuota_app;
                END IF; END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

            migrationBuilder.DropTable(
                name: "guardian_otp_challenges",
                schema: "access");

            migrationBuilder.DropTable(
                name: "guardian_sessions",
                schema: "access");

            migrationBuilder.DropTable(
                name: "guardians",
                schema: "access");
        }
    }
}
