using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Commercial.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddR4CommercialSettlements : Migration
    {
        private static readonly string[] Index0 = ["ClubId", "ContractId", "Month"];
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "counted_payments",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: true),
                    ContractId = table.Column<Guid>(type: "uuid", nullable: false),
                    FeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    FeeDisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    GatewayOperationId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ConfirmedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Month = table.Column<DateOnly>(type: "date", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_counted_payments", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "monthly_closures",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: true),
                    ContractId = table.Column<Guid>(type: "uuid", nullable: false),
                    ContractVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Month = table.Column<DateOnly>(type: "date", nullable: false),
                    CountedPayments = table.Column<int>(type: "integer", nullable: false),
                    MinimumPayments = table.Column<int>(type: "integer", nullable: false),
                    PenaltyMode = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    PenaltyAmount = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    GraceExempt = table.Column<bool>(type: "boolean", nullable: false),
                    Charge = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    SettlementId = table.Column<Guid>(type: "uuid", nullable: true),
                    ClosedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_monthly_closures", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "settlements",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: true),
                    ContractId = table.Column<Guid>(type: "uuid", nullable: false),
                    ClosureId = table.Column<Guid>(type: "uuid", nullable: false),
                    Month = table.Column<DateOnly>(type: "date", nullable: false),
                    ResponsibleName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    OriginalAmount = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    FinalAmount = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: true),
                    Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Decision = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    Justification = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    DecidedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    PaymentMethod = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    PaidOn = table.Column<DateOnly>(type: "date", nullable: true),
                    PaymentRecordedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PaymentRecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    OverdueAlertedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_settlements", x => x.Id);
                    table.CheckConstraint("ck_settlement_amounts", "\"OriginalAmount\" > 0 AND (\"FinalAmount\" IS NULL OR \"FinalAmount\" >= 0)");
                });

            migrationBuilder.CreateTable(
                name: "suspensions",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: true),
                    ContractId = table.Column<Guid>(type: "uuid", nullable: false),
                    SuspendedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    SuspendedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ReactivatedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    ReactivatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    RegularizationEnabled = table.Column<bool>(type: "boolean", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_suspensions", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_counted_payments_ClubId_ContractId_Month",
                schema: "commercial",
                table: "counted_payments",
                columns: Index0);

            migrationBuilder.CreateIndex(
                name: "IX_counted_payments_FeeId",
                schema: "commercial",
                table: "counted_payments",
                column: "FeeId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_monthly_closures_ClubId_ContractId_Month",
                schema: "commercial",
                table: "monthly_closures",
                columns: Index0,
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_settlements_ClubId_ContractId_Month",
                schema: "commercial",
                table: "settlements",
                columns: Index0,
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_suspensions_ContractId",
                schema: "commercial",
                table: "suspensions",
                column: "ContractId",
                unique: true,
                filter: "\"ReactivatedOn\" IS NULL");

            migrationBuilder.Sql("""
                ALTER TABLE commercial.counted_payments ENABLE ROW LEVEL SECURITY; ALTER TABLE commercial.counted_payments FORCE ROW LEVEL SECURITY;
                CREATE POLICY commercial_counted_payments_scope ON commercial.counted_payments FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid);
                ALTER TABLE commercial.monthly_closures ENABLE ROW LEVEL SECURITY; ALTER TABLE commercial.monthly_closures FORCE ROW LEVEL SECURITY;
                CREATE POLICY commercial_monthly_closures_scope ON commercial.monthly_closures FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid);
                ALTER TABLE commercial.settlements ENABLE ROW LEVEL SECURITY; ALTER TABLE commercial.settlements FORCE ROW LEVEL SECURITY;
                CREATE POLICY commercial_settlements_scope ON commercial.settlements FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid);
                ALTER TABLE commercial.suspensions ENABLE ROW LEVEL SECURITY; ALTER TABLE commercial.suspensions FORCE ROW LEVEL SECURITY;
                CREATE POLICY commercial_suspensions_scope ON commercial.suspensions FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid);
                CREATE TRIGGER commercial_counted_payments_immutable BEFORE UPDATE OR DELETE ON commercial.counted_payments FOR EACH ROW EXECUTE FUNCTION commercial.reject_history_mutation();
                CREATE TRIGGER commercial_monthly_closures_immutable BEFORE UPDATE OR DELETE ON commercial.monthly_closures FOR EACH ROW EXECUTE FUNCTION commercial.reject_history_mutation();
                CREATE OR REPLACE FUNCTION commercial.protect_settlement_original() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN IF NEW."OriginalAmount" <> OLD."OriginalAmount" THEN RAISE EXCEPTION 'settlement original amount is immutable'; END IF; RETURN NEW; END $$;
                CREATE TRIGGER commercial_settlement_original_immutable BEFORE UPDATE ON commercial.settlements FOR EACH ROW EXECUTE FUNCTION commercial.protect_settlement_original();
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tucuota_app') THEN
                    GRANT SELECT, INSERT, UPDATE ON commercial.settlements, commercial.suspensions TO tucuota_app;
                    GRANT SELECT, INSERT ON commercial.counted_payments, commercial.monthly_closures TO tucuota_app;
                END IF; END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS commercial.protect_settlement_original() CASCADE;");
            migrationBuilder.DropTable(
                name: "counted_payments",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "monthly_closures",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "settlements",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "suspensions",
                schema: "commercial");
        }
    }
}
