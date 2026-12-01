using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Access.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddClubVisualIdentity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CoverImageUrl",
                schema: "access",
                table: "clubs",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DisplayName",
                schema: "access",
                table: "clubs",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "LogoUrl",
                schema: "access",
                table: "clubs",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PrimaryColor",
                schema: "access",
                table: "clubs",
                type: "character varying(7)",
                maxLength: 7,
                nullable: false,
                defaultValue: "#28734F");

            migrationBuilder.AddColumn<string>(
                name: "SecondaryColor",
                schema: "access",
                table: "clubs",
                type: "character varying(7)",
                maxLength: 7,
                nullable: false,
                defaultValue: "#F4F7F5");

            migrationBuilder.Sql("""
                UPDATE access.clubs
                SET "DisplayName" = "Name"
                WHERE "DisplayName" = '';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CoverImageUrl",
                schema: "access",
                table: "clubs");

            migrationBuilder.DropColumn(
                name: "DisplayName",
                schema: "access",
                table: "clubs");

            migrationBuilder.DropColumn(
                name: "LogoUrl",
                schema: "access",
                table: "clubs");

            migrationBuilder.DropColumn(
                name: "PrimaryColor",
                schema: "access",
                table: "clubs");

            migrationBuilder.DropColumn(
                name: "SecondaryColor",
                schema: "access",
                table: "clubs");
        }
    }
}
