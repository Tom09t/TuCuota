using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Billing.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddR5FeeSettlementReversal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // D4: una cuota pagada sólo cambia por una reversión controlada: vuelve a pendiente, limpia la liquidación,
            // incrementa la versión y no altera ningún otro dato. La transacción debe declarar la liquidación que revierte.
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION billing.protect_settled_fee() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE
                    volatile_columns text[] := ARRAY['Status', 'SettledAt', 'SettlementId', 'SettlementOrigin', 'Version'];
                BEGIN
                    IF OLD."Status" = 'Paid' THEN
                        IF TG_OP = 'UPDATE' AND NEW."Status" = 'Pending' AND NEW."SettledAt" IS NULL AND NEW."SettlementId" IS NULL
                           AND NEW."SettlementOrigin" IS NULL AND NEW."Version" = OLD."Version" + 1
                           AND current_setting('app.fee_reversal', true) = OLD."SettlementId"::text
                           AND (to_jsonb(NEW) - volatile_columns) = (to_jsonb(OLD) - volatile_columns) THEN
                            RETURN NEW;
                        END IF;
                        RAISE EXCEPTION 'settled fees change only through a controlled reversal';
                    END IF;
                    RETURN NEW;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION billing.protect_settled_fee() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF OLD."Status" = 'Paid' THEN RAISE EXCEPTION 'settled fees are immutable until a controlled reversal exists'; END IF;
                    RETURN NEW;
                END $$;
                """);
        }
    }
}
