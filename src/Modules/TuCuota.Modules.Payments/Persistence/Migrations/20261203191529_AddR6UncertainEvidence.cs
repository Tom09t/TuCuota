using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Payments.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddR6UncertainEvidence : Migration
    {
        private static readonly string[] DiscrepancyColumns = new[] { "CheckoutId", "Kind", "ProviderPaymentId" };
        private static readonly string[] EvidenceScopeColumns = new[] { "ClubId", "DisciplineId", "CheckoutId" };
        private static readonly string[] EvidenceVersionColumns = new[] { "RootId", "Version" };

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_checkout_status",
                schema: "payments",
                table: "checkouts");

            migrationBuilder.AddColumn<int>(
                name: "UncertainAlertHours",
                schema: "payments",
                table: "provider_settings",
                type: "integer",
                nullable: false,
                defaultValue: 48);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UncertainAlertedAt",
                schema: "payments",
                table: "checkouts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UncertainSince",
                schema: "payments",
                table: "checkouts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "discrepancies",
                schema: "payments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    CheckoutId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    ProviderPaymentId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: true),
                    Detail = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    DetectedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_discrepancies", x => x.Id);
                    table.CheckConstraint("ck_discrepancy_kind", "\"Kind\" IN ('ApprovedAfterRelease')");
                    table.CheckConstraint("ck_discrepancy_status", "\"Status\" IN ('Open')");
                    table.ForeignKey(
                        name: "FK_discrepancies_checkouts_CheckoutId",
                        column: x => x.CheckoutId,
                        principalSchema: "payments",
                        principalTable: "checkouts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "evidence",
                schema: "payments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    CheckoutId = table.Column<Guid>(type: "uuid", nullable: false),
                    RootId = table.Column<Guid>(type: "uuid", nullable: false),
                    PreviousVersionId = table.Column<Guid>(type: "uuid", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    FileName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    Sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    StorageKey = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    WrappedKey = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    CorrectionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    UploadedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    UploadedByRole = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    UploadedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReplacedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReplacedById = table.Column<Guid>(type: "uuid", nullable: true),
                    FileDeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_evidence", x => x.Id);
                    table.CheckConstraint("ck_evidence_kind", "\"Kind\" IN ('ProviderSupportResponse', 'AccountActivityReport')");
                    table.CheckConstraint("ck_evidence_size", "\"SizeBytes\" > 0 AND \"SizeBytes\" <= 10485760");
                    table.CheckConstraint("ck_evidence_type", "\"ContentType\" IN ('application/pdf', 'image/png', 'image/jpeg')");
                    table.CheckConstraint("ck_evidence_version", "(\"Version\" = 1) = (\"PreviousVersionId\" IS NULL) AND (\"Version\" = 1 OR \"CorrectionReason\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_evidence_checkouts_CheckoutId",
                        column: x => x.CheckoutId,
                        principalSchema: "payments",
                        principalTable: "checkouts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "evidence_retention_settings",
                schema: "payments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Years = table.Column<int>(type: "integer", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    SetBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    SetAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_evidence_retention_settings", x => x.Id);
                    table.CheckConstraint("ck_evidence_retention_years", "\"Years\" BETWEEN 10 AND 30");
                });

            migrationBuilder.CreateTable(
                name: "uncertain_resolutions",
                schema: "payments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    CheckoutId = table.Column<Guid>(type: "uuid", nullable: false),
                    Provider = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    OperationReference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Justification = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    EvidenceIds = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    FeeIds = table.Column<Guid[]>(type: "uuid[]", nullable: false),
                    ProviderStateAtResolution = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ResolvedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    SessionId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ResolvedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    FlaggedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    FlagReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_uncertain_resolutions", x => x.Id);
                    table.CheckConstraint("ck_uncertain_resolution_evidence", "cardinality(\"EvidenceIds\") > 0 AND cardinality(\"FeeIds\") > 0");
                    table.ForeignKey(
                        name: "FK_uncertain_resolutions_checkouts_CheckoutId",
                        column: x => x.CheckoutId,
                        principalSchema: "payments",
                        principalTable: "checkouts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "evidence_access_grants",
                schema: "payments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TokenHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    EvidenceId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Downloads = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_evidence_access_grants", x => x.Id);
                    table.ForeignKey(
                        name: "FK_evidence_access_grants_evidence_EvidenceId",
                        column: x => x.EvidenceId,
                        principalSchema: "payments",
                        principalTable: "evidence",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_provider_setting_uncertain",
                schema: "payments",
                table: "provider_settings",
                sql: "\"UncertainAlertHours\" BETWEEN 1 AND 720");

            migrationBuilder.AddCheckConstraint(
                name: "ck_checkout_status",
                schema: "payments",
                table: "checkouts",
                sql: "\"Status\" IN ('Created', 'Pending', 'Approved', 'Rejected', 'Expired', 'Cancelled', 'Failed', 'Uncertain', 'Released')");

            migrationBuilder.CreateIndex(
                name: "IX_discrepancies_CheckoutId_Kind_ProviderPaymentId",
                schema: "payments",
                table: "discrepancies",
                columns: DiscrepancyColumns,
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "IX_evidence_CheckoutId",
                schema: "payments",
                table: "evidence",
                column: "CheckoutId");

            migrationBuilder.CreateIndex(
                name: "IX_evidence_ClubId_DisciplineId_CheckoutId",
                schema: "payments",
                table: "evidence",
                columns: EvidenceScopeColumns);

            migrationBuilder.CreateIndex(
                name: "IX_evidence_PreviousVersionId",
                schema: "payments",
                table: "evidence",
                column: "PreviousVersionId",
                unique: true,
                filter: "\"PreviousVersionId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_evidence_RootId_Version",
                schema: "payments",
                table: "evidence",
                columns: EvidenceVersionColumns,
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_evidence_StorageKey",
                schema: "payments",
                table: "evidence",
                column: "StorageKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_evidence_access_grants_EvidenceId",
                schema: "payments",
                table: "evidence_access_grants",
                column: "EvidenceId");

            migrationBuilder.CreateIndex(
                name: "IX_evidence_access_grants_TokenHash",
                schema: "payments",
                table: "evidence_access_grants",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_evidence_retention_settings_SetAt",
                schema: "payments",
                table: "evidence_retention_settings",
                column: "SetAt",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_uncertain_resolutions_CheckoutId",
                schema: "payments",
                table: "uncertain_resolutions",
                column: "CheckoutId",
                unique: true);
            migrationBuilder.Sql("""
                ALTER TABLE payments.evidence ENABLE ROW LEVEL SECURITY; ALTER TABLE payments.evidence FORCE ROW LEVEL SECURITY;
                CREATE POLICY payments_evidence_scope ON payments.evidence FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid)) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
                ALTER TABLE payments.uncertain_resolutions ENABLE ROW LEVEL SECURITY; ALTER TABLE payments.uncertain_resolutions FORCE ROW LEVEL SECURITY;
                CREATE POLICY payments_uncertain_resolutions_scope ON payments.uncertain_resolutions FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid)) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
                ALTER TABLE payments.discrepancies ENABLE ROW LEVEL SECURITY; ALTER TABLE payments.discrepancies FORCE ROW LEVEL SECURITY;
                CREATE POLICY payments_discrepancies_scope ON payments.discrepancies FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid)) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
                -- R6.6 (SPEC-020): el contenido de una evidencia nunca cambia; sólo se marca reemplazada una vez y la eliminación del archivo una vez.
                CREATE OR REPLACE FUNCTION payments.guard_evidence_update() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'evidence records are never deleted'; END IF;
                    IF (NEW."Id", NEW."ClubId", NEW."DisciplineId", NEW."CheckoutId", NEW."RootId", NEW."PreviousVersionId", NEW."Version", NEW."Kind",
                        NEW."FileName", NEW."ContentType", NEW."SizeBytes", NEW."Sha256", NEW."StorageKey", NEW."WrappedKey", NEW."CorrectionReason",
                        NEW."UploadedBy", NEW."UploadedByRole", NEW."UploadedAt")
                       IS DISTINCT FROM
                       (OLD."Id", OLD."ClubId", OLD."DisciplineId", OLD."CheckoutId", OLD."RootId", OLD."PreviousVersionId", OLD."Version", OLD."Kind",
                        OLD."FileName", OLD."ContentType", OLD."SizeBytes", OLD."Sha256", OLD."StorageKey", OLD."WrappedKey", OLD."CorrectionReason",
                        OLD."UploadedBy", OLD."UploadedByRole", OLD."UploadedAt")
                       OR (OLD."ReplacedAt" IS NOT NULL AND (NEW."ReplacedAt", NEW."ReplacedById") IS DISTINCT FROM (OLD."ReplacedAt", OLD."ReplacedById"))
                       OR (OLD."FileDeletedAt" IS NOT NULL AND NEW."FileDeletedAt" IS DISTINCT FROM OLD."FileDeletedAt")
                       OR (NEW."ReplacedAt" IS NULL AND OLD."ReplacedAt" IS NOT NULL)
                       OR (NEW."FileDeletedAt" IS NULL AND OLD."FileDeletedAt" IS NOT NULL) THEN
                        RAISE EXCEPTION 'evidence % is immutable', OLD."Id";
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER payments_evidence_guard BEFORE UPDATE OR DELETE ON payments.evidence FOR EACH ROW EXECUTE FUNCTION payments.guard_evidence_update();
                -- SPEC-019: una resolución excepcional no se reescribe; sólo puede señalarse para revisión una vez.
                CREATE OR REPLACE FUNCTION payments.guard_uncertain_resolution() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'resolutions are never deleted'; END IF;
                    IF OLD."FlaggedAt" IS NOT NULL OR NEW."FlaggedAt" IS NULL
                       OR (NEW."Id", NEW."ClubId", NEW."DisciplineId", NEW."CheckoutId", NEW."Provider", NEW."OperationReference", NEW."Justification",
                           NEW."EvidenceIds", NEW."FeeIds", NEW."ProviderStateAtResolution", NEW."ResolvedBy", NEW."SessionId", NEW."ResolvedAt")
                          IS DISTINCT FROM
                          (OLD."Id", OLD."ClubId", OLD."DisciplineId", OLD."CheckoutId", OLD."Provider", OLD."OperationReference", OLD."Justification",
                           OLD."EvidenceIds", OLD."FeeIds", OLD."ProviderStateAtResolution", OLD."ResolvedBy", OLD."SessionId", OLD."ResolvedAt") THEN
                        RAISE EXCEPTION 'resolution % is immutable', OLD."Id";
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER payments_uncertain_resolutions_guard BEFORE UPDATE OR DELETE ON payments.uncertain_resolutions FOR EACH ROW EXECUTE FUNCTION payments.guard_uncertain_resolution();
                -- Los accesos temporales sólo cuentan descargas.
                CREATE OR REPLACE FUNCTION payments.guard_evidence_access_grant() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'evidence access grants are never deleted'; END IF;
                    IF (NEW."Id", NEW."TokenHash", NEW."ClubId", NEW."DisciplineId", NEW."EvidenceId", NEW."ActorId", NEW."CreatedAt", NEW."ExpiresAt")
                       IS DISTINCT FROM (OLD."Id", OLD."TokenHash", OLD."ClubId", OLD."DisciplineId", OLD."EvidenceId", OLD."ActorId", OLD."CreatedAt", OLD."ExpiresAt")
                       OR NEW."Downloads" < OLD."Downloads" THEN
                        RAISE EXCEPTION 'evidence access grant % is immutable', OLD."Id";
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER payments_evidence_access_grants_guard BEFORE UPDATE OR DELETE ON payments.evidence_access_grants FOR EACH ROW EXECUTE FUNCTION payments.guard_evidence_access_grant();
                -- Las discrepancias son historia; sus estados de revisión llegan con R6.7 (E11).
                CREATE TRIGGER payments_discrepancies_immutable BEFORE UPDATE OR DELETE ON payments.discrepancies FOR EACH ROW EXECUTE FUNCTION payments.reject_mutation();
                CREATE TRIGGER payments_evidence_retention_settings_immutable BEFORE UPDATE OR DELETE ON payments.evidence_retention_settings FOR EACH ROW EXECUTE FUNCTION payments.reject_mutation();
                -- SPEC-019: un incierto sólo pasa a liberado por resolución excepcional, y un liberado no cambia de estado.
                CREATE OR REPLACE FUNCTION payments.guard_checkout_update() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'checkouts are never deleted'; END IF;
                    IF OLD."Status" IN ('Approved', 'Rejected', 'Expired', 'Cancelled', 'Failed') THEN
                        RAISE EXCEPTION 'checkout % is final', OLD."Id";
                    END IF;
                    IF (OLD."Status" = 'Uncertain' AND NEW."Status" NOT IN ('Uncertain', 'Released'))
                       OR (OLD."Status" = 'Released' AND NEW."Status" <> 'Released') THEN
                        RAISE EXCEPTION 'checkout % cannot move from % to %', OLD."Id", OLD."Status", NEW."Status";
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
                UPDATE payments.checkouts SET "UncertainSince" = COALESCE("LastSyncedAt", "CreatedAt") WHERE "Status" = 'Uncertain' AND "UncertainSince" IS NULL;
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tucuota_app') THEN
                    GRANT SELECT, INSERT, UPDATE ON payments.evidence TO tucuota_app;
                    GRANT SELECT, INSERT, UPDATE ON payments.evidence_access_grants TO tucuota_app;
                    GRANT SELECT, INSERT, UPDATE ON payments.uncertain_resolutions TO tucuota_app;
                    GRANT SELECT, INSERT ON payments.discrepancies TO tucuota_app;
                    GRANT SELECT, INSERT ON payments.evidence_retention_settings TO tucuota_app;
                END IF; END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS payments.guard_evidence_update() CASCADE; DROP FUNCTION IF EXISTS payments.guard_uncertain_resolution() CASCADE; DROP FUNCTION IF EXISTS payments.guard_evidence_access_grant() CASCADE;");
            migrationBuilder.DropTable(
                name: "discrepancies",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "evidence_access_grants",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "evidence_retention_settings",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "uncertain_resolutions",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "evidence",
                schema: "payments");

            migrationBuilder.DropCheckConstraint(
                name: "ck_provider_setting_uncertain",
                schema: "payments",
                table: "provider_settings");

            migrationBuilder.DropCheckConstraint(
                name: "ck_checkout_status",
                schema: "payments",
                table: "checkouts");

            migrationBuilder.DropColumn(
                name: "UncertainAlertHours",
                schema: "payments",
                table: "provider_settings");

            migrationBuilder.DropColumn(
                name: "UncertainAlertedAt",
                schema: "payments",
                table: "checkouts");

            migrationBuilder.DropColumn(
                name: "UncertainSince",
                schema: "payments",
                table: "checkouts");

            migrationBuilder.AddCheckConstraint(
                name: "ck_checkout_status",
                schema: "payments",
                table: "checkouts",
                sql: "\"Status\" IN ('Created', 'Pending', 'Approved', 'Rejected', 'Expired', 'Cancelled', 'Failed', 'Uncertain')");
        }
    }
}
