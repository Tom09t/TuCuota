using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Access.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPasswordRecovery : Migration
    {
        private static readonly string[] AccountKeyColumns = ["ClubId", "Id"];
        private static readonly string[] TokenLookupColumns = ["ClubId", "AccountId", "ExpiresAt"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "password_recovery_tokens",
                schema: "access",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    TokenHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UsedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_password_recovery_tokens", x => x.Id);
                    table.CheckConstraint("ck_password_recovery_tokens_club_id", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.ForeignKey(
                        name: "FK_password_recovery_tokens_administrative_accounts_ClubId_Acc~",
                        columns: x => new { x.ClubId, x.AccountId },
                        principalSchema: "access",
                        principalTable: "administrative_accounts",
                        principalColumns: AccountKeyColumns,
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_password_recovery_tokens_ClubId_AccountId_ExpiresAt",
                schema: "access",
                table: "password_recovery_tokens",
                columns: TokenLookupColumns);

            migrationBuilder.CreateIndex(
                name: "IX_password_recovery_tokens_TokenHash",
                schema: "access",
                table: "password_recovery_tokens",
                column: "TokenHash",
                unique: true);

            migrationBuilder.Sql("""
                ALTER TABLE access.password_recovery_tokens ENABLE ROW LEVEL SECURITY;
                ALTER TABLE access.password_recovery_tokens FORCE ROW LEVEL SECURITY;
                CREATE POLICY password_recovery_tokens_tenant ON access.password_recovery_tokens
                FOR ALL
                USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid)
                WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "password_recovery_tokens",
                schema: "access");
        }
    }
}
