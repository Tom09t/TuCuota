using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Payments.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddR6GatewayConnections : Migration
    {
        private static readonly string[] ChallengeLookupColumns = ["ClubId", "DisciplineId", "AdministratorId", "CreatedAt"];
        private static readonly string[] ProviderSellerColumns = ["Provider", "SellerAccountId"];
        private static readonly string[] ClubDisciplineColumns = ["ClubId", "DisciplineId"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ConnectionId",
                schema: "payments",
                table: "checkouts",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "connection_challenges",
                schema: "payments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdministratorId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Provider = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    CodeHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    VerifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    StateHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    StateExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ConsumedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Result = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_connection_challenges", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "connections",
                schema: "payments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    Provider = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    SellerAccountId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    SellerLabel = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    EncryptedAccessToken = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    EncryptedRefreshToken = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    TokenExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastRefreshedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ActivatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ActivatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    EndedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EndedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    EndReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_connections", x => x.Id);
                    table.CheckConstraint("ck_connection_end", "(\"Status\" = 'Active') = (\"EndedAt\" IS NULL)");
                    table.CheckConstraint("ck_connection_provider", "\"Provider\" IN ('Simulator', 'MercadoPago')");
                    table.CheckConstraint("ck_connection_status", "\"Status\" IN ('Active', 'Replaced', 'Revoked', 'Expired')");
                });

            migrationBuilder.CreateIndex(
                name: "IX_checkouts_ConnectionId",
                schema: "payments",
                table: "checkouts",
                column: "ConnectionId");

            migrationBuilder.CreateIndex(
                name: "IX_connection_challenges_ClubId_DisciplineId_AdministratorId_C~",
                schema: "payments",
                table: "connection_challenges",
                columns: ChallengeLookupColumns);

            migrationBuilder.CreateIndex(
                name: "IX_connection_challenges_StateHash",
                schema: "payments",
                table: "connection_challenges",
                column: "StateHash",
                unique: true,
                filter: "\"StateHash\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_connections_Provider_SellerAccountId",
                schema: "payments",
                table: "connections",
                columns: ProviderSellerColumns);

            migrationBuilder.CreateIndex(
                name: "ux_connections_active",
                schema: "payments",
                table: "connections",
                columns: ClubDisciplineColumns,
                unique: true,
                filter: "\"Status\" = 'Active'");

            migrationBuilder.AddForeignKey(
                name: "FK_checkouts_connections_ConnectionId",
                schema: "payments",
                table: "checkouts",
                column: "ConnectionId",
                principalSchema: "payments",
                principalTable: "connections",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
            migrationBuilder.Sql("""
                ALTER TABLE payments.connections ENABLE ROW LEVEL SECURITY; ALTER TABLE payments.connections FORCE ROW LEVEL SECURITY;
                ALTER TABLE payments.connection_challenges ENABLE ROW LEVEL SECURITY; ALTER TABLE payments.connection_challenges FORCE ROW LEVEL SECURITY;
                CREATE POLICY payments_connections_scope ON payments.connections FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid)) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
                CREATE POLICY payments_connection_challenges_scope ON payments.connection_challenges FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid)) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
                -- R6.3: la identidad de una conexión no cambia; una conexión terminada es historia inmutable. Sólo se renuevan tokens de la vigente.
                CREATE OR REPLACE FUNCTION payments.guard_connection_update() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'gateway connections are never deleted'; END IF;
                    IF OLD."Status" <> 'Active' THEN RAISE EXCEPTION 'gateway connection % is no longer active', OLD."Id"; END IF;
                    IF (NEW."ClubId", NEW."DisciplineId", NEW."Provider", NEW."SellerAccountId", NEW."SellerLabel", NEW."ActivatedAt", NEW."ActivatedBy")
                       IS DISTINCT FROM (OLD."ClubId", OLD."DisciplineId", OLD."Provider", OLD."SellerAccountId", OLD."SellerLabel", OLD."ActivatedAt", OLD."ActivatedBy") THEN
                        RAISE EXCEPTION 'gateway connection % identity is immutable', OLD."Id";
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER payments_connections_guard BEFORE UPDATE OR DELETE ON payments.connections FOR EACH ROW EXECUTE FUNCTION payments.guard_connection_update();
                CREATE OR REPLACE FUNCTION payments.guard_connection_challenge() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'connection challenges are never deleted'; END IF;
                    IF (NEW."ClubId", NEW."DisciplineId", NEW."AdministratorId", NEW."CodeHash", NEW."CreatedAt", NEW."ExpiresAt")
                       IS DISTINCT FROM (OLD."ClubId", OLD."DisciplineId", OLD."AdministratorId", OLD."CodeHash", OLD."CreatedAt", OLD."ExpiresAt")
                       OR (OLD."StateHash" IS NOT NULL AND NEW."StateHash" IS DISTINCT FROM OLD."StateHash")
                       OR (OLD."ConsumedAt" IS NOT NULL AND NEW."ConsumedAt" IS DISTINCT FROM OLD."ConsumedAt") THEN
                        RAISE EXCEPTION 'connection challenge % cannot be reused', OLD."Id";
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER payments_connection_challenges_guard BEFORE UPDATE OR DELETE ON payments.connection_challenges FOR EACH ROW EXECUTE FUNCTION payments.guard_connection_challenge();
                -- SPEC-017: la cuenta con la que se creó un checkout tampoco cambia.
                CREATE OR REPLACE FUNCTION payments.guard_checkout_update() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'checkouts are never deleted'; END IF;
                    IF OLD."Status" IN ('Approved', 'Rejected', 'Expired', 'Cancelled', 'Failed') THEN
                        RAISE EXCEPTION 'checkout % is final', OLD."Id";
                    END IF;
                    IF (NEW."ClubId", NEW."DisciplineId", NEW."GuardianId", NEW."Provider", NEW."Currency", NEW."FeesTotal", NEW."ServiceCharge",
                        NEW."ServiceChargeRate", NEW."Total", NEW."PricedOn", NEW."CreatedAt", NEW."ExpiresAt", NEW."IdempotencyKey", NEW."RequestHash", NEW."ConnectionId")
                       IS DISTINCT FROM
                       (OLD."ClubId", OLD."DisciplineId", OLD."GuardianId", OLD."Provider", OLD."Currency", OLD."FeesTotal", OLD."ServiceCharge",
                        OLD."ServiceChargeRate", OLD."Total", OLD."PricedOn", OLD."CreatedAt", OLD."ExpiresAt", OLD."IdempotencyKey", OLD."RequestHash", OLD."ConnectionId") THEN
                        RAISE EXCEPTION 'checkout % amounts and identity are immutable', OLD."Id";
                    END IF;
                    RETURN NEW;
                END $$;
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tucuota_app') THEN
                    GRANT SELECT, INSERT, UPDATE ON payments.connections TO tucuota_app;
                    GRANT SELECT, INSERT, UPDATE ON payments.connection_challenges TO tucuota_app;
                END IF; END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS payments.guard_connection_update() CASCADE; DROP FUNCTION IF EXISTS payments.guard_connection_challenge() CASCADE;");
            migrationBuilder.DropForeignKey(
                name: "FK_checkouts_connections_ConnectionId",
                schema: "payments",
                table: "checkouts");

            migrationBuilder.DropTable(
                name: "connection_challenges",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "connections",
                schema: "payments");

            migrationBuilder.DropIndex(
                name: "IX_checkouts_ConnectionId",
                schema: "payments",
                table: "checkouts");

            migrationBuilder.DropColumn(
                name: "ConnectionId",
                schema: "payments",
                table: "checkouts");
            migrationBuilder.Sql("""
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
                """);
        }
    }
}
