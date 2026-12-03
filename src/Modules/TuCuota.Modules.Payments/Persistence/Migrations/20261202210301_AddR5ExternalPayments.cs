using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Payments.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddR5ExternalPayments : Migration
    {
        private static readonly string[] ClubIdDisciplineIdFeeIdColumns = ["ClubId", "DisciplineId", "FeeId"];
        private static readonly string[] PaymentIdFeeIdColumns = ["PaymentId", "FeeId"];
        private static readonly string[] ClubIdDisciplineIdOccurredAtColumns = ["ClubId", "DisciplineId", "OccurredAt"];
        private static readonly string[] ClubIdDisciplineIdIdempotencyKeyColumns = ["ClubId", "DisciplineId", "IdempotencyKey"];
        private static readonly string[] ClubIdDisciplineIdPaidOnColumns = ["ClubId", "DisciplineId", "PaidOn"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "payments");

            migrationBuilder.CreateTable(
                name: "audit_events",
                schema: "payments",
                columns: table => new
                {
                    AuditId = table.Column<Guid>(type: "uuid", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ActorType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    SessionId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Action = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ResourceType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ResourceId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Result = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    PreviousValues = table.Column<string>(type: "jsonb", nullable: true),
                    NewValues = table.Column<string>(type: "jsonb", nullable: true),
                    CorrelationId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SchemaVersion = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_events", x => x.AuditId);
                });

            migrationBuilder.CreateTable(
                name: "payments",
                schema: "payments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    Origin = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Method = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    MethodDetail = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PaidOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    RegisteredBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    RegisteredByRole = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    RegisteredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    IdempotencyKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payments", x => x.Id);
                    table.CheckConstraint("ck_payment_amount", "\"Amount\" > 0");
                    table.CheckConstraint("ck_payment_external_method", "\"Origin\" <> 'External' OR \"Method\" IN ('Cash', 'BankTransfer', 'Other')");
                    table.CheckConstraint("ck_payment_origin", "\"Origin\" IN ('External', 'Gateway')");
                    table.CheckConstraint("ck_payment_scope", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid AND \"DisciplineId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                });

            migrationBuilder.CreateTable(
                name: "allocations",
                schema: "payments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PaymentId = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    FeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    EnrollmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Period = table.Column<DateOnly>(type: "date", nullable: false),
                    FeeAmount = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    LateCharge = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_allocations", x => x.Id);
                    table.CheckConstraint("ck_allocation_amount", "\"FeeAmount\" >= 0 AND \"LateCharge\" >= 0 AND \"Amount\" = \"FeeAmount\" + \"LateCharge\"");
                    table.ForeignKey(
                        name: "FK_allocations_payments_PaymentId",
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
                columns: ClubIdDisciplineIdFeeIdColumns,
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_allocations_PaymentId_FeeId",
                schema: "payments",
                table: "allocations",
                columns: PaymentIdFeeIdColumns,
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_audit_events_ClubId_DisciplineId_OccurredAt",
                schema: "payments",
                table: "audit_events",
                columns: ClubIdDisciplineIdOccurredAtColumns);

            migrationBuilder.CreateIndex(
                name: "IX_payments_ClubId_DisciplineId_IdempotencyKey",
                schema: "payments",
                table: "payments",
                columns: ClubIdDisciplineIdIdempotencyKeyColumns,
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_payments_ClubId_DisciplineId_PaidOn",
                schema: "payments",
                table: "payments",
                columns: ClubIdDisciplineIdPaidOnColumns);

            migrationBuilder.Sql("""
                ALTER TABLE payments.payments ENABLE ROW LEVEL SECURITY; ALTER TABLE payments.payments FORCE ROW LEVEL SECURITY;
                ALTER TABLE payments.allocations ENABLE ROW LEVEL SECURITY; ALTER TABLE payments.allocations FORCE ROW LEVEL SECURITY;
                ALTER TABLE payments.audit_events ENABLE ROW LEVEL SECURITY; ALTER TABLE payments.audit_events FORCE ROW LEVEL SECURITY;
                CREATE POLICY payments_payments_scope ON payments.payments FOR ALL
                USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid))
                WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
                CREATE POLICY payments_allocations_scope ON payments.allocations FOR ALL
                USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid))
                WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
                CREATE POLICY payments_audit_scope ON payments.audit_events
                USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid))
                WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
                CREATE OR REPLACE FUNCTION payments.reject_mutation() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'payments history is append-only'; END $$;
                CREATE TRIGGER payments_payments_immutable BEFORE UPDATE OR DELETE ON payments.payments FOR EACH ROW EXECUTE FUNCTION payments.reject_mutation();
                CREATE TRIGGER payments_allocations_immutable BEFORE UPDATE OR DELETE ON payments.allocations FOR EACH ROW EXECUTE FUNCTION payments.reject_mutation();
                CREATE TRIGGER payments_audit_immutable BEFORE UPDATE OR DELETE ON payments.audit_events FOR EACH ROW EXECUTE FUNCTION payments.reject_mutation();
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tucuota_app') THEN
                    GRANT USAGE ON SCHEMA payments TO tucuota_app;
                    GRANT SELECT, INSERT ON payments.payments, payments.allocations, payments.audit_events TO tucuota_app;
                END IF; END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS payments.reject_mutation() CASCADE;");

            migrationBuilder.DropTable(
                name: "allocations",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "audit_events",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "payments",
                schema: "payments");
        }
    }
}
