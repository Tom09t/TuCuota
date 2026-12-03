using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Commercial.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddR4CommercialContracts : Migration
    {
        private static readonly string[] Index0 = ["ClubId", "ContractId", "Kind", "TargetDate", "ThresholdDays"];
        private static readonly string[] Index1 = ["ClubId", "OccurredAt"];
        private static readonly string[] Index2 = ["ClubId", "ContractId", "ChangedAt"];
        private static readonly string[] Index3 = ["ClubId", "ContractId", "Number"];
        private static readonly string[] Index4 = ["ClubId", "ContractId", "StartMonth"];
        private static readonly string[] Index5 = ["ClubId", "DisciplineId"];
        private static readonly string[] Index6 = ["ClubId", "ContractId", "Month"];
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "commercial");

            migrationBuilder.CreateTable(
                name: "alerts",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: true),
                    ContractId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    TargetDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ThresholdDays = table.Column<int>(type: "integer", nullable: false),
                    ResponsibleName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ResolvedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_alerts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "audit_events",
                schema: "commercial",
                columns: table => new
                {
                    AuditId = table.Column<Guid>(type: "uuid", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: true),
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
                name: "contract_changes",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: true),
                    ContractId = table.Column<Guid>(type: "uuid", nullable: false),
                    ContractVersionId = table.Column<Guid>(type: "uuid", nullable: true),
                    Kind = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    PreviousValues = table.Column<string>(type: "jsonb", nullable: true),
                    NewValues = table.Column<string>(type: "jsonb", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ChangedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ChangedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_contract_changes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "contract_versions",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: true),
                    ContractId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    StartMonth = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: true),
                    MinimumPayments = table.Column<int>(type: "integer", nullable: false),
                    PenaltyMode = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    PenaltyAmount = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    CopiedFromVersionId = table.Column<Guid>(type: "uuid", nullable: true),
                    CancellationReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ConfirmedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ConfirmedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CancelledBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CancelledAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_contract_versions", x => x.Id);
                    table.CheckConstraint("ck_contract_version_conditions", "\"MinimumPayments\" >= 0 AND \"PenaltyAmount\" >= 0 AND \"PenaltyMode\" IN ('FixedMonthly', 'PerMissingPayment')");
                    table.CheckConstraint("ck_contract_version_start", "EXTRACT(DAY FROM \"StartMonth\") = 1 AND (\"EndDate\" IS NULL OR \"EndDate\" >= \"StartMonth\")");
                });

            migrationBuilder.CreateTable(
                name: "contracts",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: true),
                    ResponsibleName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    GraceEndMonth = table.Column<DateOnly>(type: "date", nullable: true),
                    ContinuityUntil = table.Column<DateOnly>(type: "date", nullable: true),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_contracts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "grace_exempt_months",
                schema: "commercial",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: true),
                    ContractId = table.Column<Guid>(type: "uuid", nullable: false),
                    Month = table.Column<DateOnly>(type: "date", nullable: false),
                    RecordedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_grace_exempt_months", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_alerts_ClubId_ContractId_Kind_TargetDate_ThresholdDays",
                schema: "commercial",
                table: "alerts",
                columns: Index0,
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_audit_events_ClubId_OccurredAt",
                schema: "commercial",
                table: "audit_events",
                columns: Index1);

            migrationBuilder.CreateIndex(
                name: "IX_contract_changes_ClubId_ContractId_ChangedAt",
                schema: "commercial",
                table: "contract_changes",
                columns: Index2);

            migrationBuilder.CreateIndex(
                name: "IX_contract_versions_ClubId_ContractId_Number",
                schema: "commercial",
                table: "contract_versions",
                columns: Index3,
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_contract_versions_ClubId_ContractId_StartMonth",
                schema: "commercial",
                table: "contract_versions",
                columns: Index4,
                unique: true,
                filter: "\"Status\" = 'Confirmed'");

            migrationBuilder.CreateIndex(
                name: "IX_contracts_ClubId_DisciplineId",
                schema: "commercial",
                table: "contracts",
                columns: Index5,
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "IX_grace_exempt_months_ClubId_ContractId_Month",
                schema: "commercial",
                table: "grace_exempt_months",
                columns: Index6,
                unique: true);

            migrationBuilder.Sql("""
                ALTER TABLE commercial.contracts ENABLE ROW LEVEL SECURITY; ALTER TABLE commercial.contracts FORCE ROW LEVEL SECURITY;
                CREATE POLICY commercial_contracts_scope ON commercial.contracts FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid);
                ALTER TABLE commercial.contract_versions ENABLE ROW LEVEL SECURITY; ALTER TABLE commercial.contract_versions FORCE ROW LEVEL SECURITY;
                CREATE POLICY commercial_contract_versions_scope ON commercial.contract_versions FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid);
                ALTER TABLE commercial.contract_changes ENABLE ROW LEVEL SECURITY; ALTER TABLE commercial.contract_changes FORCE ROW LEVEL SECURITY;
                CREATE POLICY commercial_contract_changes_scope ON commercial.contract_changes FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid);
                ALTER TABLE commercial.grace_exempt_months ENABLE ROW LEVEL SECURITY; ALTER TABLE commercial.grace_exempt_months FORCE ROW LEVEL SECURITY;
                CREATE POLICY commercial_grace_exempt_months_scope ON commercial.grace_exempt_months FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid);
                ALTER TABLE commercial.alerts ENABLE ROW LEVEL SECURITY; ALTER TABLE commercial.alerts FORCE ROW LEVEL SECURITY;
                CREATE POLICY commercial_alerts_scope ON commercial.alerts FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid);
                ALTER TABLE commercial.audit_events ENABLE ROW LEVEL SECURITY; ALTER TABLE commercial.audit_events FORCE ROW LEVEL SECURITY;
                CREATE POLICY commercial_audit_events_scope ON commercial.audit_events FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid);
                CREATE OR REPLACE FUNCTION commercial.reject_history_mutation() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'commercial history rows are append-only'; END $$;
                CREATE TRIGGER commercial_contract_changes_immutable BEFORE UPDATE OR DELETE ON commercial.contract_changes FOR EACH ROW EXECUTE FUNCTION commercial.reject_history_mutation();
                CREATE TRIGGER commercial_grace_exempt_months_immutable BEFORE UPDATE OR DELETE ON commercial.grace_exempt_months FOR EACH ROW EXECUTE FUNCTION commercial.reject_history_mutation();
                CREATE TRIGGER commercial_audit_events_immutable BEFORE UPDATE OR DELETE ON commercial.audit_events FOR EACH ROW EXECUTE FUNCTION commercial.reject_history_mutation();
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tucuota_app') THEN
                    GRANT USAGE ON SCHEMA commercial TO tucuota_app;
                    GRANT SELECT, INSERT, UPDATE ON commercial.contracts, commercial.contract_versions, commercial.alerts TO tucuota_app;
                    GRANT SELECT, INSERT ON commercial.contract_changes, commercial.grace_exempt_months, commercial.audit_events TO tucuota_app;
                END IF; END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS commercial.reject_history_mutation() CASCADE;");
            migrationBuilder.DropTable(
                name: "alerts",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "audit_events",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "contract_changes",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "contract_versions",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "contracts",
                schema: "commercial");

            migrationBuilder.DropTable(
                name: "grace_exempt_months",
                schema: "commercial");
        }
    }
}
