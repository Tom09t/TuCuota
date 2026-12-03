using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Payments.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddR5PaymentReversals : Migration
    {
        private static readonly string[] ClubIdDisciplineIdFeeIdColumns = ["ClubId", "DisciplineId", "FeeId"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_allocations_ClubId_DisciplineId_FeeId",
                schema: "payments",
                table: "allocations");

            migrationBuilder.CreateTable(
                name: "reversals",
                schema: "payments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    PaymentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    ReversedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ReversedByRole = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ReversedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reversals", x => x.Id);
                    table.CheckConstraint("ck_reversal_reason", "length(btrim(\"Reason\")) >= 3");
                    table.ForeignKey(
                        name: "FK_reversals_payments_PaymentId",
                        column: x => x.PaymentId,
                        principalSchema: "payments",
                        principalTable: "payments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_allocations_ClubId_DisciplineId_FeeId",
                schema: "payments",
                table: "allocations",
                columns: ClubIdDisciplineIdFeeIdColumns);

            migrationBuilder.CreateIndex(
                name: "IX_reversals_PaymentId",
                schema: "payments",
                table: "reversals",
                column: "PaymentId",
                unique: true);

            migrationBuilder.Sql("""
                ALTER TABLE payments.reversals ENABLE ROW LEVEL SECURITY; ALTER TABLE payments.reversals FORCE ROW LEVEL SECURITY;
                CREATE POLICY payments_reversals_scope ON payments.reversals FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid)) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
                CREATE TRIGGER payments_reversals_immutable BEFORE UPDATE OR DELETE ON payments.reversals FOR EACH ROW EXECUTE FUNCTION payments.reject_mutation();
                -- D4: una cuota admite una nueva imputación sólo si todas las anteriores pertenecen a pagos revertidos.
                CREATE OR REPLACE FUNCTION payments.ensure_single_active_allocation() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM payments.allocations a
                               WHERE a."ClubId" = NEW."ClubId" AND a."DisciplineId" = NEW."DisciplineId" AND a."FeeId" = NEW."FeeId"
                                 AND a."PaymentId" <> NEW."PaymentId"
                                 AND NOT EXISTS (SELECT 1 FROM payments.reversals r WHERE r."PaymentId" = a."PaymentId")) THEN
                        RAISE EXCEPTION 'fee % already has an active allocation', NEW."FeeId" USING ERRCODE = '23505';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER payments_allocations_single_active BEFORE INSERT ON payments.allocations FOR EACH ROW EXECUTE FUNCTION payments.ensure_single_active_allocation();
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tucuota_app') THEN
                    GRANT SELECT, INSERT ON payments.reversals TO tucuota_app;
                END IF; END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS payments.ensure_single_active_allocation() CASCADE;");
            migrationBuilder.DropTable(
                name: "reversals",
                schema: "payments");

            migrationBuilder.DropIndex(
                name: "IX_allocations_ClubId_DisciplineId_FeeId",
                schema: "payments",
                table: "allocations");

            migrationBuilder.CreateIndex(
                name: "IX_allocations_ClubId_DisciplineId_FeeId",
                schema: "payments",
                table: "allocations",
                columns: ClubIdDisciplineIdFeeIdColumns,
                unique: true);
        }
    }
}
