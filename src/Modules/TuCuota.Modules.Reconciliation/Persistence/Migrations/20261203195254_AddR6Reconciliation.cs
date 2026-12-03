using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Reconciliation.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddR6Reconciliation : Migration
    {
        private static readonly string[] ClubIdOccurredAtColumns = ["ClubId", "OccurredAt"];
        private static readonly string[] ClubIdDisciplineIdStatusColumns = ["ClubId", "DisciplineId", "Status"];
        private static readonly string[] CheckoutIdKindColumns = ["CheckoutId", "Kind"];
        private static readonly string[] ResolutionTypeIdChangedAtColumns = ["ResolutionTypeId", "ChangedAt"];
        private static readonly string[] ClubIdDisciplineIdStartedAtColumns = ["ClubId", "DisciplineId", "StartedAt"];
        private static readonly string[] ScheduledForDisciplineIdColumns = ["ScheduledFor", "DisciplineId"];
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "reconciliation");

            migrationBuilder.CreateTable(
                name: "audit_events",
                schema: "reconciliation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: true),
                    Action = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ActorId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ActorRole = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    ResourceType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    ResourceId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Before = table.Column<string>(type: "text", nullable: true),
                    After = table.Column<string>(type: "text", nullable: true),
                    CorrelationId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_events", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "differences",
                schema: "reconciliation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    Provider = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    CheckoutId = table.Column<Guid>(type: "uuid", nullable: false),
                    PaymentId = table.Column<Guid>(type: "uuid", nullable: true),
                    SettlementId = table.Column<Guid>(type: "uuid", nullable: true),
                    OperationReference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Recipient = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ExpectedAmount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    SettledAmount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    DifferenceAmount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Fingerprint = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Detail = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    DetectedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DetectedByRunId = table.Column<Guid>(type: "uuid", nullable: true),
                    LastSeenAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ClearedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AlertedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReviewStartedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ReviewStartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ResolutionTypeId = table.Column<Guid>(type: "uuid", nullable: true),
                    ResolutionTypeName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ResolutionTypeDescription = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ResolutionReason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    ResolvedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ResolvedRole = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    ResolvedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReopenedFromId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReopenReason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    ReopenedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ReopenedById = table.Column<Guid>(type: "uuid", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_differences", x => x.Id);
                    table.CheckConstraint("ck_difference_kind", "\"Kind\" IN ('AmountMismatch', 'MissingOperation', 'PendingSettlement', 'Reversed', 'ApprovedAfterRelease')");
                    table.CheckConstraint("ck_difference_reopen", "\"ReopenedFromId\" IS NULL OR (\"ReopenReason\" IS NOT NULL AND \"ReopenedBy\" IS NOT NULL)");
                    table.CheckConstraint("ck_difference_resolution", "\"Status\" <> 'Resolved' OR (\"ResolutionTypeId\" IS NOT NULL AND \"ResolutionReason\" IS NOT NULL AND \"ResolvedBy\" IS NOT NULL AND \"ResolvedAt\" IS NOT NULL)");
                    table.CheckConstraint("ck_difference_status", "\"Status\" IN ('Detected', 'InReview', 'Resolved')");
                });

            migrationBuilder.CreateTable(
                name: "resolution_type_changes",
                schema: "reconciliation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ResolutionTypeId = table.Column<Guid>(type: "uuid", nullable: false),
                    ChangedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ChangedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Before = table.Column<string>(type: "text", nullable: true),
                    After = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_resolution_type_changes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "resolution_types",
                schema: "reconciliation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_resolution_types", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "run_items",
                schema: "reconciliation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RunId = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    CheckoutId = table.Column<Guid>(type: "uuid", nullable: false),
                    Outcome = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Detail = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CheckedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_run_items", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "runs",
                schema: "reconciliation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    Provider = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Trigger = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ScheduledFor = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    From = table.Column<DateOnly>(type: "date", nullable: true),
                    To = table.Column<DateOnly>(type: "date", nullable: true),
                    Operation = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    RequestedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    RequestedRole = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    CorrelationId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    FinishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Result = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Processed = table.Column<int>(type: "integer", nullable: false),
                    Settled = table.Column<int>(type: "integer", nullable: false),
                    Pending = table.Column<int>(type: "integer", nullable: false),
                    Missing = table.Column<int>(type: "integer", nullable: false),
                    Reversed = table.Column<int>(type: "integer", nullable: false),
                    Errors = table.Column<int>(type: "integer", nullable: false),
                    DifferencesCreated = table.Column<int>(type: "integer", nullable: false),
                    DifferencesUpdated = table.Column<int>(type: "integer", nullable: false),
                    ErrorSummary = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_runs", x => x.Id);
                    table.CheckConstraint("ck_run_mode", "\"Mode\" IN ('AllPending', 'DateRange', 'Operation')");
                    table.CheckConstraint("ck_run_result", "\"Result\" IN ('Running', 'Succeeded', 'PartiallyFailed', 'Failed', 'Skipped')");
                    table.CheckConstraint("ck_run_trigger", "\"Trigger\" IN ('Automatic', 'Manual')");
                });

            migrationBuilder.CreateTable(
                name: "schedules",
                schema: "reconciliation",
                columns: table => new
                {
                    ScheduledFor = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    FinishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Disciplines = table.Column<int>(type: "integer", nullable: false),
                    Failures = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_schedules", x => x.ScheduledFor);
                });

            migrationBuilder.CreateTable(
                name: "settings",
                schema: "reconciliation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    IntervalHours = table.Column<int>(type: "integer", nullable: false),
                    AlertDays = table.Column<int>(type: "integer", nullable: false),
                    ChangedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ChangedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_settings", x => x.Id);
                    table.CheckConstraint("ck_setting_alert_days", "\"AlertDays\" BETWEEN 1 AND 30");
                    table.CheckConstraint("ck_setting_interval", "\"IntervalHours\" IN (6, 12, 24)");
                });

            migrationBuilder.CreateTable(
                name: "settlements",
                schema: "reconciliation",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    CheckoutId = table.Column<Guid>(type: "uuid", nullable: false),
                    PaymentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Provider = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    ExternalReference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ProviderPaymentId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Recipient = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PaidOn = table.Column<DateOnly>(type: "date", nullable: false),
                    ExpectedGross = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    ExpectedPlatformFee = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    FeesAmount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    SettledGross = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    GatewayFee = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    PlatformFee = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    NetAmount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    ExpectedReleaseAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SettledAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastCheckedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastRunId = table.Column<Guid>(type: "uuid", nullable: true),
                    LastError = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_settlements", x => x.Id);
                    table.CheckConstraint("ck_settlement_status", "\"Status\" IN ('Pending', 'Settled', 'Missing', 'Reversed')");
                });

            migrationBuilder.CreateIndex(
                name: "IX_audit_events_ClubId_OccurredAt",
                schema: "reconciliation",
                table: "audit_events",
                columns: ClubIdOccurredAtColumns);

            migrationBuilder.CreateIndex(
                name: "IX_differences_ClubId_DisciplineId_Status",
                schema: "reconciliation",
                table: "differences",
                columns: ClubIdDisciplineIdStatusColumns);

            migrationBuilder.CreateIndex(
                name: "IX_differences_ReopenedFromId",
                schema: "reconciliation",
                table: "differences",
                column: "ReopenedFromId",
                unique: true,
                filter: "\"ReopenedFromId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_difference_open",
                schema: "reconciliation",
                table: "differences",
                columns: CheckoutIdKindColumns,
                unique: true,
                filter: "\"Status\" <> 'Resolved'");

            migrationBuilder.CreateIndex(
                name: "IX_resolution_type_changes_ResolutionTypeId_ChangedAt",
                schema: "reconciliation",
                table: "resolution_type_changes",
                columns: ResolutionTypeIdChangedAtColumns);

            migrationBuilder.CreateIndex(
                name: "IX_resolution_types_Name",
                schema: "reconciliation",
                table: "resolution_types",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_run_items_CheckoutId",
                schema: "reconciliation",
                table: "run_items",
                column: "CheckoutId");

            migrationBuilder.CreateIndex(
                name: "IX_run_items_RunId",
                schema: "reconciliation",
                table: "run_items",
                column: "RunId");

            migrationBuilder.CreateIndex(
                name: "IX_runs_ClubId_DisciplineId_StartedAt",
                schema: "reconciliation",
                table: "runs",
                columns: ClubIdDisciplineIdStartedAtColumns);

            migrationBuilder.CreateIndex(
                name: "IX_runs_ScheduledFor_DisciplineId",
                schema: "reconciliation",
                table: "runs",
                columns: ScheduledForDisciplineIdColumns,
                unique: true,
                filter: "\"ScheduledFor\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_settings_ChangedAt",
                schema: "reconciliation",
                table: "settings",
                column: "ChangedAt");

            migrationBuilder.CreateIndex(
                name: "IX_settlements_CheckoutId",
                schema: "reconciliation",
                table: "settlements",
                column: "CheckoutId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_settlements_ClubId_DisciplineId_Status",
                schema: "reconciliation",
                table: "settlements",
                columns: ClubIdDisciplineIdStatusColumns);
            migrationBuilder.Sql("""
                ALTER TABLE reconciliation.settlements ENABLE ROW LEVEL SECURITY; ALTER TABLE reconciliation.settlements FORCE ROW LEVEL SECURITY;
                CREATE POLICY reconciliation_settlements_scope ON reconciliation.settlements FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid)) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
                ALTER TABLE reconciliation.differences ENABLE ROW LEVEL SECURITY; ALTER TABLE reconciliation.differences FORCE ROW LEVEL SECURITY;
                CREATE POLICY reconciliation_differences_scope ON reconciliation.differences FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid)) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
                ALTER TABLE reconciliation.runs ENABLE ROW LEVEL SECURITY; ALTER TABLE reconciliation.runs FORCE ROW LEVEL SECURITY;
                CREATE POLICY reconciliation_runs_scope ON reconciliation.runs FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid)) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
                ALTER TABLE reconciliation.run_items ENABLE ROW LEVEL SECURITY; ALTER TABLE reconciliation.run_items FORCE ROW LEVEL SECURITY;
                CREATE POLICY reconciliation_run_items_scope ON reconciliation.run_items FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid)) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
                ALTER TABLE reconciliation.audit_events ENABLE ROW LEVEL SECURITY; ALTER TABLE reconciliation.audit_events FORCE ROW LEVEL SECURITY;
                CREATE POLICY reconciliation_audit_events_tenant ON reconciliation.audit_events FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid);
                CREATE OR REPLACE FUNCTION reconciliation.reject_mutation() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION '% is append-only', TG_TABLE_NAME; END $$;
                CREATE TRIGGER reconciliation_run_items_immutable BEFORE UPDATE OR DELETE ON reconciliation.run_items FOR EACH ROW EXECUTE FUNCTION reconciliation.reject_mutation();
                CREATE TRIGGER reconciliation_audit_events_immutable BEFORE UPDATE OR DELETE ON reconciliation.audit_events FOR EACH ROW EXECUTE FUNCTION reconciliation.reject_mutation();
                CREATE TRIGGER reconciliation_settings_immutable BEFORE UPDATE OR DELETE ON reconciliation.settings FOR EACH ROW EXECUTE FUNCTION reconciliation.reject_mutation();
                CREATE TRIGGER reconciliation_resolution_type_changes_immutable BEFORE UPDATE OR DELETE ON reconciliation.resolution_type_changes FOR EACH ROW EXECUTE FUNCTION reconciliation.reject_mutation();
                CREATE TRIGGER reconciliation_resolution_types_kept BEFORE DELETE ON reconciliation.resolution_types FOR EACH ROW EXECUTE FUNCTION reconciliation.reject_mutation();
                CREATE TRIGGER reconciliation_settlements_kept BEFORE DELETE ON reconciliation.settlements FOR EACH ROW EXECUTE FUNCTION reconciliation.reject_mutation();
                CREATE TRIGGER reconciliation_runs_kept BEFORE DELETE ON reconciliation.runs FOR EACH ROW EXECUTE FUNCTION reconciliation.reject_mutation();
                CREATE OR REPLACE FUNCTION reconciliation.guard_difference() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'reconciliation differences are never deleted'; END IF;
                    IF NEW."Id" <> OLD."Id" OR NEW."ClubId" <> OLD."ClubId" OR NEW."DisciplineId" <> OLD."DisciplineId" OR NEW."Kind" <> OLD."Kind"
                        OR NEW."CheckoutId" <> OLD."CheckoutId" OR NEW."DetectedAt" <> OLD."DetectedAt" OR NEW."Provider" <> OLD."Provider"
                        OR NEW."ReopenedFromId" IS DISTINCT FROM OLD."ReopenedFromId" OR NEW."ReopenReason" IS DISTINCT FROM OLD."ReopenReason"
                        OR NEW."ReopenedBy" IS DISTINCT FROM OLD."ReopenedBy" THEN
                        RAISE EXCEPTION 'difference identity is immutable';
                    END IF;
                    IF OLD."Status" = 'Resolved' THEN
                        -- E11: una resuelta sólo registra, una vez, el registro nuevo que la reabre.
                        IF OLD."ReopenedById" IS NULL AND NEW."ReopenedById" IS NOT NULL
                            AND (to_jsonb(NEW) - 'ReopenedById' - 'Version') = (to_jsonb(OLD) - 'ReopenedById' - 'Version') THEN RETURN NEW; END IF;
                        RAISE EXCEPTION 'resolved differences are immutable';
                    END IF;
                    IF NOT (OLD."Status" = NEW."Status" OR (OLD."Status" = 'Detected' AND NEW."Status" = 'InReview')
                        OR (OLD."Status" = 'InReview' AND NEW."Status" = 'Resolved')) THEN
                        RAISE EXCEPTION 'invalid difference transition % -> %', OLD."Status", NEW."Status";
                    END IF;
                    IF NEW."Status" <> 'Resolved' AND (NEW."ResolutionTypeId" IS NOT NULL OR NEW."ResolvedAt" IS NOT NULL) THEN
                        RAISE EXCEPTION 'resolution data requires the Resolved status';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER reconciliation_differences_guard BEFORE UPDATE OR DELETE ON reconciliation.differences FOR EACH ROW EXECUTE FUNCTION reconciliation.guard_difference();
                INSERT INTO reconciliation.resolution_types ("Id", "Name", "Description", "IsActive", "CreatedAt", "UpdatedAt", "Version") VALUES ('8d1f6a52-3c0e-4f61-9a55-0c7b1e3d2a01', 'Costo de pasarela distinto al previsto', 'La pasarela aplicó un costo o retención distinto del esperado.', true, '2026-12-03T00:00:00Z', '2026-12-03T00:00:00Z', 0);
                INSERT INTO reconciliation.resolution_type_changes ("Id", "ResolutionTypeId", "ChangedBy", "ChangedAt", "Before", "After") VALUES (gen_random_uuid(), '8d1f6a52-3c0e-4f61-9a55-0c7b1e3d2a01', 'system:seed', '2026-12-03T00:00:00Z', NULL, json_build_object('Name', 'Costo de pasarela distinto al previsto', 'Description', 'La pasarela aplicó un costo o retención distinto del esperado.', 'IsActive', true)::text);
                INSERT INTO reconciliation.resolution_types ("Id", "Name", "Description", "IsActive", "CreatedAt", "UpdatedAt", "Version") VALUES ('8d1f6a52-3c0e-4f61-9a55-0c7b1e3d2a02', 'Liquidación acreditada fuera de plazo', 'El dinero se liberó después de la fecha prevista.', true, '2026-12-03T00:00:00Z', '2026-12-03T00:00:00Z', 0);
                INSERT INTO reconciliation.resolution_type_changes ("Id", "ResolutionTypeId", "ChangedBy", "ChangedAt", "Before", "After") VALUES (gen_random_uuid(), '8d1f6a52-3c0e-4f61-9a55-0c7b1e3d2a02', 'system:seed', '2026-12-03T00:00:00Z', NULL, json_build_object('Name', 'Liquidación acreditada fuera de plazo', 'Description', 'El dinero se liberó después de la fecha prevista.', 'IsActive', true)::text);
                INSERT INTO reconciliation.resolution_types ("Id", "Name", "Description", "IsActive", "CreatedAt", "UpdatedAt", "Version") VALUES ('8d1f6a52-3c0e-4f61-9a55-0c7b1e3d2a03', 'Devolución o contracargo', 'El cobro fue devuelto o desconocido por el pagador.', true, '2026-12-03T00:00:00Z', '2026-12-03T00:00:00Z', 0);
                INSERT INTO reconciliation.resolution_type_changes ("Id", "ResolutionTypeId", "ChangedBy", "ChangedAt", "Before", "After") VALUES (gen_random_uuid(), '8d1f6a52-3c0e-4f61-9a55-0c7b1e3d2a03', 'system:seed', '2026-12-03T00:00:00Z', NULL, json_build_object('Name', 'Devolución o contracargo', 'Description', 'El cobro fue devuelto o desconocido por el pagador.', 'IsActive', true)::text);
                INSERT INTO reconciliation.resolution_types ("Id", "Name", "Description", "IsActive", "CreatedAt", "UpdatedAt", "Version") VALUES ('8d1f6a52-3c0e-4f61-9a55-0c7b1e3d2a04', 'Error de la pasarela confirmado por soporte', 'El soporte de la pasarela confirmó un error de su lado.', true, '2026-12-03T00:00:00Z', '2026-12-03T00:00:00Z', 0);
                INSERT INTO reconciliation.resolution_type_changes ("Id", "ResolutionTypeId", "ChangedBy", "ChangedAt", "Before", "After") VALUES (gen_random_uuid(), '8d1f6a52-3c0e-4f61-9a55-0c7b1e3d2a04', 'system:seed', '2026-12-03T00:00:00Z', NULL, json_build_object('Name', 'Error de la pasarela confirmado por soporte', 'Description', 'El soporte de la pasarela confirmó un error de su lado.', 'IsActive', true)::text);
                INSERT INTO reconciliation.resolution_types ("Id", "Name", "Description", "IsActive", "CreatedAt", "UpdatedAt", "Version") VALUES ('8d1f6a52-3c0e-4f61-9a55-0c7b1e3d2a05', 'Otro', 'Situación no prevista; el motivo explica el detalle.', true, '2026-12-03T00:00:00Z', '2026-12-03T00:00:00Z', 0);
                INSERT INTO reconciliation.resolution_type_changes ("Id", "ResolutionTypeId", "ChangedBy", "ChangedAt", "Before", "After") VALUES (gen_random_uuid(), '8d1f6a52-3c0e-4f61-9a55-0c7b1e3d2a05', 'system:seed', '2026-12-03T00:00:00Z', NULL, json_build_object('Name', 'Otro', 'Description', 'Situación no prevista; el motivo explica el detalle.', 'IsActive', true)::text);
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tucuota_app') THEN
                    GRANT USAGE ON SCHEMA reconciliation TO tucuota_app;
                    GRANT SELECT, INSERT, UPDATE ON reconciliation.settlements, reconciliation.differences, reconciliation.resolution_types, reconciliation.runs, reconciliation.schedules TO tucuota_app;
                    GRANT SELECT, INSERT ON reconciliation.run_items, reconciliation.audit_events, reconciliation.settings, reconciliation.resolution_type_changes TO tucuota_app;
                END IF; END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS reconciliation.guard_difference() CASCADE; DROP FUNCTION IF EXISTS reconciliation.reject_mutation() CASCADE;");
            migrationBuilder.DropTable(
                name: "audit_events",
                schema: "reconciliation");

            migrationBuilder.DropTable(
                name: "differences",
                schema: "reconciliation");

            migrationBuilder.DropTable(
                name: "resolution_type_changes",
                schema: "reconciliation");

            migrationBuilder.DropTable(
                name: "resolution_types",
                schema: "reconciliation");

            migrationBuilder.DropTable(
                name: "run_items",
                schema: "reconciliation");

            migrationBuilder.DropTable(
                name: "runs",
                schema: "reconciliation");

            migrationBuilder.DropTable(
                name: "schedules",
                schema: "reconciliation");

            migrationBuilder.DropTable(
                name: "settings",
                schema: "reconciliation");

            migrationBuilder.DropTable(
                name: "settlements",
                schema: "reconciliation");
        }
    }
}
