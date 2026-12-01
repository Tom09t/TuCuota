using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Access.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDisciplineAdministratorBootstrap : Migration
    {
        private static readonly string[] DisciplineAlternateKeyColumns = ["ClubId", "Id"];
        private static readonly string[] AccountDisciplineIndexColumns = ["ClubId", "DisciplineId"];
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DisciplineId",
                schema: "access",
                table: "administrative_accounts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_disciplines_ClubId_Id",
                schema: "access",
                table: "disciplines",
                columns: DisciplineAlternateKeyColumns);

            migrationBuilder.CreateIndex(
                name: "IX_administrative_accounts_ClubId_DisciplineId",
                schema: "access",
                table: "administrative_accounts",
                columns: AccountDisciplineIndexColumns);

            migrationBuilder.AddCheckConstraint(
                name: "ck_administrative_accounts_role_scope",
                schema: "access",
                table: "administrative_accounts",
                sql: "(\"Role\" = 'Delegate' AND \"DisciplineId\" IS NULL) OR (\"Role\" = 'DisciplineAdministrator' AND \"DisciplineId\" IS NOT NULL)");

            migrationBuilder.AddForeignKey(
                name: "FK_administrative_accounts_disciplines_ClubId_DisciplineId",
                schema: "access",
                table: "administrative_accounts",
                columns: AccountDisciplineIndexColumns,
                principalSchema: "access",
                principalTable: "disciplines",
                principalColumns: DisciplineAlternateKeyColumns,
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_administrative_accounts_disciplines_ClubId_DisciplineId",
                schema: "access",
                table: "administrative_accounts");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_disciplines_ClubId_Id",
                schema: "access",
                table: "disciplines");

            migrationBuilder.DropIndex(
                name: "IX_administrative_accounts_ClubId_DisciplineId",
                schema: "access",
                table: "administrative_accounts");

            migrationBuilder.DropCheckConstraint(
                name: "ck_administrative_accounts_role_scope",
                schema: "access",
                table: "administrative_accounts");

            migrationBuilder.DropColumn(
                name: "DisciplineId",
                schema: "access",
                table: "administrative_accounts");
        }
    }
}
