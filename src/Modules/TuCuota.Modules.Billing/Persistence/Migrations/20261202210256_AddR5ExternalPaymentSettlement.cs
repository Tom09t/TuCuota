using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Billing.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddR5ExternalPaymentSettlement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SettledAt",
                schema: "billing",
                table: "fees",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SettlementId",
                schema: "billing",
                table: "fees",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SettlementOrigin",
                schema: "billing",
                table: "fees",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_fee_settlement",
                schema: "billing",
                table: "fees",
                sql: "(\"Status\" = 'Paid' AND \"SettledAt\" IS NOT NULL AND \"SettlementId\" IS NOT NULL AND \"SettlementOrigin\" IS NOT NULL) OR (\"Status\" <> 'Paid' AND \"SettledAt\" IS NULL AND \"SettlementId\" IS NULL AND \"SettlementOrigin\" IS NULL)");

            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION billing.protect_settled_fee() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF OLD."Status" = 'Paid' THEN RAISE EXCEPTION 'settled fees are immutable until a controlled reversal exists'; END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER billing_settled_fee_immutable BEFORE UPDATE OR DELETE ON billing.fees FOR EACH ROW EXECUTE FUNCTION billing.protect_settled_fee();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS billing.protect_settled_fee() CASCADE;");

            migrationBuilder.DropCheckConstraint(
                name: "ck_fee_settlement",
                schema: "billing",
                table: "fees");

            migrationBuilder.DropColumn(
                name: "SettledAt",
                schema: "billing",
                table: "fees");

            migrationBuilder.DropColumn(
                name: "SettlementId",
                schema: "billing",
                table: "fees");

            migrationBuilder.DropColumn(
                name: "SettlementOrigin",
                schema: "billing",
                table: "fees");
        }
    }
}
