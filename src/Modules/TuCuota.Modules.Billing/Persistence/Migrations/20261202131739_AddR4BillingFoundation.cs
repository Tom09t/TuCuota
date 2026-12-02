using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Billing.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddR4BillingFoundation : Migration
    {
        private static readonly string[] AuditScopeIndex = ["ClubId", "DisciplineId", "OccurredAt"];
        private static readonly string[] PriceVersionIndex = ["ClubId", "DisciplineId", "CategoryId", "EffectiveFrom"];
        private static readonly string[] DisciplineScopeIndex = ["ClubId", "DisciplineId"];
        private static readonly string[] FeeIdentityIndex = ["ClubId", "DisciplineId", "EnrollmentId", "Period"];
        private static readonly string[] FeePeriodIndex = ["ClubId", "DisciplineId", "Period", "DueDate"];
        private static readonly string[] RunIdentityIndex = ["ClubId", "DisciplineId", "Period"];
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "billing");

            migrationBuilder.CreateTable(
                name: "audit_events",
                schema: "billing",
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
                name: "category_price_versions",
                schema: "billing",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    CategoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    ChangedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_category_price_versions", x => x.Id);
                    table.CheckConstraint("ck_category_price_amount", "\"Amount\" >= 0");
                });

            migrationBuilder.CreateTable(
                name: "discipline_configurations",
                schema: "billing",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    GenerationDay = table.Column<int>(type: "integer", nullable: false),
                    DueDay = table.Column<int>(type: "integer", nullable: false),
                    TimeZoneId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_discipline_configurations", x => x.Id);
                    table.CheckConstraint("ck_billing_configuration_days", "\"GenerationDay\" BETWEEN 1 AND 31 AND \"DueDay\" BETWEEN 1 AND 31");
                    table.CheckConstraint("ck_billing_configuration_scope", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid AND \"DisciplineId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                });

            migrationBuilder.CreateTable(
                name: "fees",
                schema: "billing",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    EnrollmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    CategoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    CategoryPriceVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    GenerationRunId = table.Column<Guid>(type: "uuid", nullable: false),
                    Period = table.Column<DateOnly>(type: "date", nullable: false),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    BaseAmount = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fees", x => x.Id);
                    table.CheckConstraint("ck_fee_amounts", "\"BaseAmount\" >= 0 AND \"Amount\" >= 0");
                });

            migrationBuilder.CreateTable(
                name: "generation_runs",
                schema: "billing",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    Period = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    ScheduledAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    GeneratedCount = table.Column<int>(type: "integer", nullable: false),
                    ErrorCode = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_generation_runs", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_audit_events_ClubId_DisciplineId_OccurredAt",
                schema: "billing",
                table: "audit_events",
                columns: AuditScopeIndex);

            migrationBuilder.CreateIndex(
                name: "IX_category_price_versions_ClubId_DisciplineId_CategoryId_Effe~",
                schema: "billing",
                table: "category_price_versions",
                columns: PriceVersionIndex,
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_discipline_configurations_ClubId_DisciplineId",
                schema: "billing",
                table: "discipline_configurations",
                columns: DisciplineScopeIndex,
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fees_ClubId_DisciplineId_EnrollmentId_Period",
                schema: "billing",
                table: "fees",
                columns: FeeIdentityIndex,
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fees_ClubId_DisciplineId_Period_DueDate",
                schema: "billing",
                table: "fees",
                columns: FeePeriodIndex);

            migrationBuilder.CreateIndex(
                name: "IX_generation_runs_ClubId_DisciplineId_Period",
                schema: "billing",
                table: "generation_runs",
                columns: RunIdentityIndex,
                unique: true);

            migrationBuilder.Sql("""
                ALTER TABLE billing.discipline_configurations ENABLE ROW LEVEL SECURITY; ALTER TABLE billing.discipline_configurations FORCE ROW LEVEL SECURITY;
                ALTER TABLE billing.category_price_versions ENABLE ROW LEVEL SECURITY; ALTER TABLE billing.category_price_versions FORCE ROW LEVEL SECURITY;
                ALTER TABLE billing.generation_runs ENABLE ROW LEVEL SECURITY; ALTER TABLE billing.generation_runs FORCE ROW LEVEL SECURITY;
                ALTER TABLE billing.fees ENABLE ROW LEVEL SECURITY; ALTER TABLE billing.fees FORCE ROW LEVEL SECURITY;
                ALTER TABLE billing.audit_events ENABLE ROW LEVEL SECURITY; ALTER TABLE billing.audit_events FORCE ROW LEVEL SECURITY;
                CREATE POLICY billing_configurations_scope ON billing.discipline_configurations FOR ALL
                USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid))
                WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
                CREATE POLICY billing_prices_scope ON billing.category_price_versions FOR ALL
                USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid))
                WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
                CREATE POLICY billing_runs_scope ON billing.generation_runs FOR ALL
                USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid))
                WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
                CREATE POLICY billing_fees_scope ON billing.fees FOR ALL
                USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid))
                WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
                CREATE POLICY billing_audit_scope ON billing.audit_events
                USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid))
                WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
                CREATE OR REPLACE FUNCTION billing.reject_audit_mutation() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'billing audit events are append-only'; END $$;
                CREATE TRIGGER billing_audit_immutable BEFORE UPDATE OR DELETE ON billing.audit_events FOR EACH ROW EXECUTE FUNCTION billing.reject_audit_mutation();
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tucuota_app') THEN
                    GRANT USAGE ON SCHEMA billing TO tucuota_app;
                    GRANT SELECT, INSERT, UPDATE ON billing.discipline_configurations, billing.category_price_versions, billing.generation_runs, billing.fees TO tucuota_app;
                    GRANT SELECT, INSERT ON billing.audit_events TO tucuota_app;
                END IF; END $$;
                """);

            migrationBuilder.Sql("""
                CREATE SCHEMA IF NOT EXISTS scheduler;
                CREATE TABLE scheduler.qrtz_job_details (
                    sched_name TEXT NOT NULL, job_name TEXT NOT NULL, job_group TEXT NOT NULL, description TEXT NULL,
                    job_class_name TEXT NOT NULL, is_durable BOOL NOT NULL, is_nonconcurrent BOOL NOT NULL,
                    is_update_data BOOL NOT NULL, requests_recovery BOOL NOT NULL, job_data BYTEA NULL,
                    PRIMARY KEY (sched_name, job_name, job_group));
                CREATE TABLE scheduler.qrtz_triggers (
                    sched_name TEXT NOT NULL, trigger_name TEXT NOT NULL, trigger_group TEXT NOT NULL,
                    job_name TEXT NOT NULL, job_group TEXT NOT NULL, description TEXT NULL, next_fire_time BIGINT NULL,
                    prev_fire_time BIGINT NULL, priority INTEGER NULL, trigger_state TEXT NOT NULL, trigger_type TEXT NOT NULL,
                    start_time BIGINT NOT NULL, end_time BIGINT NULL, calendar_name TEXT NULL, misfire_instr SMALLINT NULL,
                    misfire_orig_fire_time BIGINT NULL, execution_group VARCHAR(200) NULL, preferred_node VARCHAR(200) NULL,
                    preferred_node_auto BOOL NOT NULL DEFAULT FALSE, job_data BYTEA NULL,
                    PRIMARY KEY (sched_name, trigger_name, trigger_group),
                    FOREIGN KEY (sched_name, job_name, job_group) REFERENCES scheduler.qrtz_job_details (sched_name, job_name, job_group));
                CREATE TABLE scheduler.qrtz_simple_triggers (
                    sched_name TEXT NOT NULL, trigger_name TEXT NOT NULL, trigger_group TEXT NOT NULL,
                    repeat_count BIGINT NOT NULL, repeat_interval BIGINT NOT NULL, times_triggered BIGINT NOT NULL,
                    PRIMARY KEY (sched_name, trigger_name, trigger_group),
                    FOREIGN KEY (sched_name, trigger_name, trigger_group) REFERENCES scheduler.qrtz_triggers (sched_name, trigger_name, trigger_group) ON DELETE CASCADE);
                CREATE TABLE scheduler.qrtz_simprop_triggers (
                    sched_name TEXT NOT NULL, trigger_name TEXT NOT NULL, trigger_group TEXT NOT NULL,
                    str_prop_1 TEXT NULL, str_prop_2 TEXT NULL, str_prop_3 TEXT NULL, int_prop_1 INTEGER NULL,
                    int_prop_2 INTEGER NULL, long_prop_1 BIGINT NULL, long_prop_2 BIGINT NULL, dec_prop_1 NUMERIC NULL,
                    dec_prop_2 NUMERIC NULL, bool_prop_1 BOOL NULL, bool_prop_2 BOOL NULL, time_zone_id TEXT NULL,
                    PRIMARY KEY (sched_name, trigger_name, trigger_group),
                    FOREIGN KEY (sched_name, trigger_name, trigger_group) REFERENCES scheduler.qrtz_triggers (sched_name, trigger_name, trigger_group) ON DELETE CASCADE);
                CREATE TABLE scheduler.qrtz_cron_triggers (
                    sched_name TEXT NOT NULL, trigger_name TEXT NOT NULL, trigger_group TEXT NOT NULL,
                    cron_expression TEXT NOT NULL, time_zone_id TEXT,
                    PRIMARY KEY (sched_name, trigger_name, trigger_group),
                    FOREIGN KEY (sched_name, trigger_name, trigger_group) REFERENCES scheduler.qrtz_triggers (sched_name, trigger_name, trigger_group) ON DELETE CASCADE);
                CREATE TABLE scheduler.qrtz_blob_triggers (
                    sched_name TEXT NOT NULL, trigger_name TEXT NOT NULL, trigger_group TEXT NOT NULL, blob_data BYTEA NULL,
                    PRIMARY KEY (sched_name, trigger_name, trigger_group),
                    FOREIGN KEY (sched_name, trigger_name, trigger_group) REFERENCES scheduler.qrtz_triggers (sched_name, trigger_name, trigger_group) ON DELETE CASCADE);
                CREATE TABLE scheduler.qrtz_calendars (
                    sched_name TEXT NOT NULL, calendar_name TEXT NOT NULL, calendar BYTEA NOT NULL,
                    PRIMARY KEY (sched_name, calendar_name));
                CREATE TABLE scheduler.qrtz_paused_trigger_grps (
                    sched_name TEXT NOT NULL, trigger_group TEXT NOT NULL, PRIMARY KEY (sched_name, trigger_group));
                CREATE TABLE scheduler.qrtz_fired_triggers (
                    sched_name TEXT NOT NULL, entry_id TEXT NOT NULL, trigger_name TEXT NOT NULL, trigger_group TEXT NOT NULL,
                    instance_name TEXT NOT NULL, fired_time BIGINT NOT NULL, sched_time BIGINT NOT NULL, priority INTEGER NOT NULL,
                    state TEXT NOT NULL, job_name TEXT NULL, job_group TEXT NULL, is_nonconcurrent BOOL NOT NULL,
                    requests_recovery BOOL NULL, execution_group VARCHAR(200) NULL, PRIMARY KEY (sched_name, entry_id));
                CREATE TABLE scheduler.qrtz_scheduler_state (
                    sched_name TEXT NOT NULL, instance_name TEXT NOT NULL, last_checkin_time BIGINT NOT NULL,
                    checkin_interval BIGINT NOT NULL, PRIMARY KEY (sched_name, instance_name));
                CREATE TABLE scheduler.qrtz_locks (
                    sched_name TEXT NOT NULL, lock_name TEXT NOT NULL, PRIMARY KEY (sched_name, lock_name));
                CREATE INDEX idx_qrtz_j_req_recovery ON scheduler.qrtz_job_details (sched_name, requests_recovery);
                CREATE INDEX idx_qrtz_j_g_n ON scheduler.qrtz_job_details (sched_name, job_group, job_name);
                CREATE INDEX idx_qrtz_t_j ON scheduler.qrtz_triggers (sched_name, job_name, job_group);
                CREATE INDEX idx_qrtz_t_c ON scheduler.qrtz_triggers (sched_name, calendar_name);
                CREATE INDEX idx_qrtz_t_g_n ON scheduler.qrtz_triggers (sched_name, trigger_group, trigger_name);
                CREATE INDEX idx_qrtz_t_next_fire_time ON scheduler.qrtz_triggers (sched_name, next_fire_time);
                CREATE INDEX idx_qrtz_t_nft_st ON scheduler.qrtz_triggers (sched_name, trigger_state, next_fire_time);
                CREATE INDEX idx_qrtz_ft_inst_job_req_rcvry ON scheduler.qrtz_fired_triggers (sched_name, instance_name, requests_recovery);
                CREATE INDEX idx_qrtz_ft_j_g ON scheduler.qrtz_fired_triggers (sched_name, job_name, job_group);
                CREATE INDEX idx_qrtz_ft_t_g ON scheduler.qrtz_fired_triggers (sched_name, trigger_name, trigger_group);
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tucuota_app') THEN
                    GRANT USAGE ON SCHEMA scheduler TO tucuota_app;
                    GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA scheduler TO tucuota_app;
                END IF; END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP SCHEMA IF EXISTS scheduler CASCADE;");
            migrationBuilder.DropTable(
                name: "audit_events",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "category_price_versions",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "discipline_configurations",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "fees",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "generation_runs",
                schema: "billing");
        }
    }
}
