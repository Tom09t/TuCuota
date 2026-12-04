using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Commercial.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PercentageCommercialMinimum : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_contract_version_conditions",
                schema: "commercial",
                table: "contract_versions");

            migrationBuilder.DropColumn(
                name: "PenaltyMode",
                schema: "commercial",
                table: "monthly_closures");

            migrationBuilder.DropColumn(
                name: "MinimumPayments",
                schema: "commercial",
                table: "contract_versions");

            migrationBuilder.DropColumn(
                name: "PenaltyAmount",
                schema: "commercial",
                table: "contract_versions");

            migrationBuilder.DropColumn(
                name: "PenaltyMode",
                schema: "commercial",
                table: "contract_versions");

            // 2026-12-04: el mínimo pasa a porcentaje y el cargo a faltantes × cuota promedio × tasa. Sin datos reales (DEC-170),
            // las versiones existentes quedan con 0% de mínimo y 5% de cargo hasta que el superadministrador las edite.
            migrationBuilder.DropColumn(
                name: "PenaltyAmount",
                schema: "commercial",
                table: "monthly_closures");

            migrationBuilder.AddColumn<decimal>(
                name: "AverageFeeAmount",
                schema: "commercial",
                table: "monthly_closures",
                type: "numeric(19,2)",
                precision: 19,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "MinimumPercentage",
                schema: "commercial",
                table: "monthly_closures",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "MissingPayments",
                schema: "commercial",
                table: "monthly_closures",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "PenaltyRate",
                schema: "commercial",
                table: "monthly_closures",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "TotalPaidFees",
                schema: "commercial",
                table: "monthly_closures",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "MinimumPercentage",
                schema: "commercial",
                table: "contract_versions",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "PenaltyRate",
                schema: "commercial",
                table: "contract_versions",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 5m);

            migrationBuilder.AddCheckConstraint(
                name: "ck_contract_version_conditions",
                schema: "commercial",
                table: "contract_versions",
                sql: "\"MinimumPercentage\" BETWEEN 0 AND 100 AND \"PenaltyRate\" BETWEEN 0 AND 100");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_contract_version_conditions",
                schema: "commercial",
                table: "contract_versions");

            migrationBuilder.DropColumn(
                name: "MinimumPercentage",
                schema: "commercial",
                table: "monthly_closures");

            migrationBuilder.DropColumn(
                name: "MissingPayments",
                schema: "commercial",
                table: "monthly_closures");

            migrationBuilder.DropColumn(
                name: "PenaltyRate",
                schema: "commercial",
                table: "monthly_closures");

            migrationBuilder.DropColumn(
                name: "TotalPaidFees",
                schema: "commercial",
                table: "monthly_closures");

            migrationBuilder.DropColumn(
                name: "MinimumPercentage",
                schema: "commercial",
                table: "contract_versions");

            migrationBuilder.DropColumn(
                name: "PenaltyRate",
                schema: "commercial",
                table: "contract_versions");

            migrationBuilder.DropColumn(
                name: "AverageFeeAmount",
                schema: "commercial",
                table: "monthly_closures");

            migrationBuilder.AddColumn<decimal>(
                name: "PenaltyAmount",
                schema: "commercial",
                table: "monthly_closures",
                type: "numeric(19,2)",
                precision: 19,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "PenaltyMode",
                schema: "commercial",
                table: "monthly_closures",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "MinimumPayments",
                schema: "commercial",
                table: "contract_versions",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "PenaltyAmount",
                schema: "commercial",
                table: "contract_versions",
                type: "numeric(19,2)",
                precision: 19,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "PenaltyMode",
                schema: "commercial",
                table: "contract_versions",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddCheckConstraint(
                name: "ck_contract_version_conditions",
                schema: "commercial",
                table: "contract_versions",
                sql: "\"MinimumPayments\" >= 0 AND \"PenaltyAmount\" >= 0 AND \"PenaltyMode\" IN ('FixedMonthly', 'PerMissingPayment')");
        }
    }
}
