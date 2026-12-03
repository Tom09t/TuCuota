using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Payments.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddR6OnlineCheckouts : Migration
    {
        private static readonly string[] CheckoutIdFeeIdColumns = new[] { "CheckoutId", "FeeId" };
        private static readonly string[] ClubIdDisciplineIdStatusColumns = new[] { "ClubId", "DisciplineId", "Status" };
        private static readonly string[] ClubIdGuardianIdIdempotencyKeyColumns = new[] { "ClubId", "GuardianId", "IdempotencyKey" };
        private static readonly string[] ProviderProviderReferenceColumns = new[] { "Provider", "ProviderReference" };
        private static readonly string[] ProviderEffectiveFromColumns = new[] { "Provider", "EffectiveFrom" };

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "checkouts",
                schema: "payments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    GuardianId = table.Column<Guid>(type: "uuid", nullable: false),
                    Provider = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    FeesTotal = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    ServiceCharge = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    ServiceChargeRate = table.Column<decimal>(type: "numeric(6,4)", precision: 6, scale: 4, nullable: false),
                    Total = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    PricedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ProviderReference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    RedirectUrl = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ProviderPaymentId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PaymentId = table.Column<Guid>(type: "uuid", nullable: true),
                    ResolvedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastSyncedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastSyncError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    StatusDetail = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    IdempotencyKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_checkouts", x => x.Id);
                    table.CheckConstraint("ck_checkout_amounts", "\"FeesTotal\" > 0 AND \"ServiceCharge\" >= 0 AND \"Total\" = \"FeesTotal\" + \"ServiceCharge\"");
                    table.CheckConstraint("ck_checkout_expiry", "\"ExpiresAt\" > \"CreatedAt\"");
                    table.CheckConstraint("ck_checkout_payment", "(\"Status\" = 'Approved') = (\"PaymentId\" IS NOT NULL)");
                    table.CheckConstraint("ck_checkout_provider", "\"Provider\" IN ('Simulator', 'MercadoPago')");
                    table.CheckConstraint("ck_checkout_status", "\"Status\" IN ('Created', 'Pending', 'Approved', 'Rejected', 'Expired', 'Cancelled', 'Failed', 'Uncertain')");
                });

            migrationBuilder.CreateTable(
                name: "gateway_cost_rates",
                schema: "payments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Provider = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Rate = table.Column<decimal>(type: "numeric(6,4)", precision: 6, scale: 4, nullable: false),
                    EffectiveFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SetBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    SetAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gateway_cost_rates", x => x.Id);
                    table.CheckConstraint("ck_gateway_cost_rate", "\"Rate\" >= 0 AND \"Rate\" < 0.5");
                    table.CheckConstraint("ck_gateway_cost_rate_provider", "\"Provider\" IN ('Simulator', 'MercadoPago')");
                });

            migrationBuilder.CreateTable(
                name: "checkout_items",
                schema: "payments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CheckoutId = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    FeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    EnrollmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Period = table.Column<DateOnly>(type: "date", nullable: false),
                    FeeAmount = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    LateCharge = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    ServiceCharge = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    HoldActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_checkout_items", x => x.Id);
                    table.CheckConstraint("ck_checkout_item_amount", "\"FeeAmount\" >= 0 AND \"LateCharge\" >= 0 AND \"Amount\" = \"FeeAmount\" + \"LateCharge\" AND \"ServiceCharge\" >= 0");
                    table.ForeignKey(
                        name: "FK_checkout_items_checkouts_CheckoutId",
                        column: x => x.CheckoutId,
                        principalSchema: "payments",
                        principalTable: "checkouts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_checkout_items_CheckoutId_FeeId",
                schema: "payments",
                table: "checkout_items",
                columns: CheckoutIdFeeIdColumns,
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_checkout_items_active_hold",
                schema: "payments",
                table: "checkout_items",
                column: "FeeId",
                unique: true,
                filter: "\"HoldActive\"");

            migrationBuilder.CreateIndex(
                name: "IX_checkouts_ClubId_DisciplineId_Status",
                schema: "payments",
                table: "checkouts",
                columns: ClubIdDisciplineIdStatusColumns);

            migrationBuilder.CreateIndex(
                name: "IX_checkouts_ClubId_GuardianId_IdempotencyKey",
                schema: "payments",
                table: "checkouts",
                columns: ClubIdGuardianIdIdempotencyKeyColumns,
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_checkouts_PaymentId",
                schema: "payments",
                table: "checkouts",
                column: "PaymentId",
                unique: true,
                filter: "\"PaymentId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_checkouts_Provider_ProviderReference",
                schema: "payments",
                table: "checkouts",
                columns: ProviderProviderReferenceColumns,
                unique: true,
                filter: "\"ProviderReference\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_gateway_cost_rates_Provider_EffectiveFrom",
                schema: "payments",
                table: "gateway_cost_rates",
                columns: ProviderEffectiveFromColumns,
                unique: true);

            migrationBuilder.Sql("""
                ALTER TABLE payments.checkouts ENABLE ROW LEVEL SECURITY; ALTER TABLE payments.checkouts FORCE ROW LEVEL SECURITY;
                ALTER TABLE payments.checkout_items ENABLE ROW LEVEL SECURITY; ALTER TABLE payments.checkout_items FORCE ROW LEVEL SECURITY;
                CREATE POLICY payments_checkouts_scope ON payments.checkouts FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid)) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
                CREATE POLICY payments_checkout_items_scope ON payments.checkout_items FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid)) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
                -- R6.1: importes congelados (E3) e identidad del checkout inmutables; un estado final no vuelve a cambiar.
                CREATE OR REPLACE FUNCTION payments.guard_checkout_update() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'checkouts are never deleted'; END IF;
                    IF OLD."Status" IN ('Approved', 'Rejected', 'Expired', 'Cancelled', 'Failed') THEN
                        RAISE EXCEPTION 'checkout % is final', OLD."Id";
                    END IF;
                    IF (NEW."ClubId", NEW."DisciplineId", NEW."GuardianId", NEW."Provider", NEW."Currency", NEW."FeesTotal", NEW."ServiceCharge",
                        NEW."ServiceChargeRate", NEW."Total", NEW."PricedOn", NEW."CreatedAt", NEW."ExpiresAt", NEW."IdempotencyKey", NEW."RequestHash")
                       IS DISTINCT FROM
                       (OLD."ClubId", OLD."DisciplineId", OLD."GuardianId", OLD."Provider", OLD."Currency", OLD."FeesTotal", OLD."ServiceCharge",
                        OLD."ServiceChargeRate", OLD."Total", OLD."PricedOn", OLD."CreatedAt", OLD."ExpiresAt", OLD."IdempotencyKey", OLD."RequestHash") THEN
                        RAISE EXCEPTION 'checkout % amounts and identity are immutable', OLD."Id";
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER payments_checkouts_guard BEFORE UPDATE OR DELETE ON payments.checkouts FOR EACH ROW EXECUTE FUNCTION payments.guard_checkout_update();
                -- Un ítem sólo puede liberar su protección; nunca recuperarla ni cambiar importes.
                CREATE OR REPLACE FUNCTION payments.guard_checkout_item_update() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'checkout items are never deleted'; END IF;
                    IF NOT (OLD."HoldActive" AND NOT NEW."HoldActive")
                       OR (to_jsonb(NEW) - 'HoldActive') IS DISTINCT FROM (to_jsonb(OLD) - 'HoldActive') THEN
                        RAISE EXCEPTION 'checkout item % only allows releasing its hold', OLD."Id";
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER payments_checkout_items_guard BEFORE UPDATE OR DELETE ON payments.checkout_items FOR EACH ROW EXECUTE FUNCTION payments.guard_checkout_item_update();
                -- E2: tasas de costo de pasarela; configuración global de sólo inserción (la historia es la auditoría).
                CREATE TRIGGER payments_gateway_cost_rates_immutable BEFORE UPDATE OR DELETE ON payments.gateway_cost_rates FOR EACH ROW EXECUTE FUNCTION payments.reject_mutation();
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tucuota_app') THEN
                    GRANT SELECT, INSERT, UPDATE ON payments.checkouts TO tucuota_app;
                    GRANT SELECT, INSERT, UPDATE ON payments.checkout_items TO tucuota_app;
                    GRANT SELECT, INSERT ON payments.gateway_cost_rates TO tucuota_app;
                END IF; END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS payments.guard_checkout_update() CASCADE; DROP FUNCTION IF EXISTS payments.guard_checkout_item_update() CASCADE;");
            migrationBuilder.DropTable(
                name: "checkout_items",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "gateway_cost_rates",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "checkouts",
                schema: "payments");
        }
    }
}
