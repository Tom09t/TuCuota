using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Sports.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddR3SportsImportConfirmation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ExcludedAt",
                schema: "sports",
                table: "import_rows",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExcludedBy",
                schema: "sports",
                table: "import_rows",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsExcluded",
                schema: "sports",
                table: "import_rows",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ConfirmedAt",
                schema: "sports",
                table: "import_batches",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ConfirmedBy",
                schema: "sports",
                table: "import_batches",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ImportedRows",
                schema: "sports",
                table: "import_batches",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "Status",
                schema: "sports",
                table: "import_batches",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "preview");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ExcludedAt",
                schema: "sports",
                table: "import_rows");

            migrationBuilder.DropColumn(
                name: "ExcludedBy",
                schema: "sports",
                table: "import_rows");

            migrationBuilder.DropColumn(
                name: "IsExcluded",
                schema: "sports",
                table: "import_rows");

            migrationBuilder.DropColumn(
                name: "ConfirmedAt",
                schema: "sports",
                table: "import_batches");

            migrationBuilder.DropColumn(
                name: "ConfirmedBy",
                schema: "sports",
                table: "import_batches");

            migrationBuilder.DropColumn(
                name: "ImportedRows",
                schema: "sports",
                table: "import_batches");

            migrationBuilder.DropColumn(
                name: "Status",
                schema: "sports",
                table: "import_batches");
        }
    }
}
