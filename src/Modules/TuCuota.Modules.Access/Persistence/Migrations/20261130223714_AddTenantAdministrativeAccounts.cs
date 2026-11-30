using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Access.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTenantAdministrativeAccounts : Migration
    {
        private static readonly string[] AccountAlternateKeyColumns = ["ClubId", "Id"];
        private static readonly string[] AccountEmailIndexColumns = ["ClubId", "NormalizedEmail"];
        private static readonly string[] SessionIndexColumns = ["ClubId", "AccountId", "ExpiresAt"];
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "administrative_accounts",
                schema: "access",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    Email = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    NormalizedEmail = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    PasswordHash = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    SecurityStamp = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Role = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    FailedLoginCount = table.Column<int>(type: "integer", nullable: false),
                    LockoutEnd = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_administrative_accounts", x => x.Id);
                    table.UniqueConstraint("AK_administrative_accounts_ClubId_Id", x => new { x.ClubId, x.Id });
                    table.CheckConstraint("ck_administrative_accounts_club_id", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                });

            migrationBuilder.CreateTable(
                name: "tenant_administrative_sessions",
                schema: "access",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    SecurityStamp = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tenant_administrative_sessions", x => x.Id);
                    table.CheckConstraint("ck_tenant_administrative_sessions_club_id", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.ForeignKey(
                        name: "FK_tenant_administrative_sessions_administrative_accounts_Club~",
                        columns: x => new { x.ClubId, x.AccountId },
                        principalSchema: "access",
                        principalTable: "administrative_accounts",
                        principalColumns: AccountAlternateKeyColumns,
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_administrative_accounts_ClubId_NormalizedEmail",
                schema: "access",
                table: "administrative_accounts",
                columns: AccountEmailIndexColumns,
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_tenant_administrative_sessions_ClubId_AccountId_ExpiresAt",
                schema: "access",
                table: "tenant_administrative_sessions",
                columns: SessionIndexColumns);

            migrationBuilder.Sql("""
                ALTER TABLE access.administrative_accounts ENABLE ROW LEVEL SECURITY;
                ALTER TABLE access.administrative_accounts FORCE ROW LEVEL SECURITY;
                CREATE POLICY administrative_accounts_tenant ON access.administrative_accounts
                FOR ALL
                USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid)
                WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid);

                ALTER TABLE access.tenant_administrative_sessions ENABLE ROW LEVEL SECURITY;
                ALTER TABLE access.tenant_administrative_sessions FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_administrative_sessions_tenant ON access.tenant_administrative_sessions
                FOR ALL
                USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid)
                WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tenant_administrative_sessions",
                schema: "access");

            migrationBuilder.DropTable(
                name: "administrative_accounts",
                schema: "access");
        }
    }
}
