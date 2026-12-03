using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Billing.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddR4BenefitsLateCharges : Migration
    {
        private static readonly string[] BenefitIndex = ["ClubId", "DisciplineId", "EnrollmentId", "StartPeriod"];
        private static readonly string[] AdjustmentIndex = ["ClubId", "DisciplineId", "FeeId", "ChangedAt"];
        private static readonly string[] PolicyIndex = ["ClubId", "DisciplineId", "Number"];
        private static readonly string[] RuleIndex = ["ClubId", "DisciplineId", "ScholarshipTypeId", "Number"];
        private static readonly string[] ScholarshipNameIndex = ["ClubId", "DisciplineId", "Name"];
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "BenefitId",
                schema: "billing",
                table: "fees",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BenefitKind",
                schema: "billing",
                table: "fees",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "BenefitValue",
                schema: "billing",
                table: "fees",
                type: "numeric(19,4)",
                precision: 19,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "LateChargeEnabled",
                schema: "billing",
                table: "fees",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "LateChargeFixedAmount",
                schema: "billing",
                table: "fees",
                type: "numeric(19,2)",
                precision: 19,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LateChargeGraceDays",
                schema: "billing",
                table: "fees",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "LateChargeMode",
                schema: "billing",
                table: "fees",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "LateChargePercentage",
                schema: "billing",
                table: "fees",
                type: "numeric(9,4)",
                precision: 9,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LateChargePolicyVersionId",
                schema: "billing",
                table: "fees",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LateChargeTiers",
                schema: "billing",
                table: "fees",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ScholarshipRuleVersionId",
                schema: "billing",
                table: "fees",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "Version",
                schema: "billing",
                table: "fees",
                type: "bigint",
                nullable: false,
                defaultValue: 1L);

            migrationBuilder.CreateTable(
                name: "enrollment_benefits",
                schema: "billing",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    EnrollmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Value = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: true),
                    ScholarshipTypeId = table.Column<Guid>(type: "uuid", nullable: true),
                    ScholarshipRuleVersionId = table.Column<Guid>(type: "uuid", nullable: true),
                    StartPeriod = table.Column<DateOnly>(type: "date", nullable: false),
                    EndPeriod = table.Column<DateOnly>(type: "date", nullable: true),
                    Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    ReplacedByBenefitId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReplacesBenefitId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_enrollment_benefits", x => x.Id);
                    table.CheckConstraint("ck_benefit_kind", "(\"Kind\" = 'Scholarship' AND \"ScholarshipTypeId\" IS NOT NULL AND \"ScholarshipRuleVersionId\" IS NOT NULL AND \"Value\" IS NULL) OR (\"Kind\" = 'Percentage' AND \"Value\" > 0 AND \"Value\" <= 100) OR (\"Kind\" = 'FixedAmount' AND \"Value\" >= 0)");
                    table.CheckConstraint("ck_benefit_period", "\"EndPeriod\" IS NULL OR \"EndPeriod\" >= \"StartPeriod\"");
                });

            migrationBuilder.CreateTable(
                name: "fee_amount_adjustments",
                schema: "billing",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    FeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    PreviousBenefitId = table.Column<Guid>(type: "uuid", nullable: true),
                    BenefitId = table.Column<Guid>(type: "uuid", nullable: true),
                    PreviousAmount = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    NewAmount = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    PreviousLateCharge = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    NewLateCharge = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    Reason = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    ChangedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ChangedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fee_amount_adjustments", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "late_charge_policy_versions",
                schema: "billing",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    GraceDays = table.Column<int>(type: "integer", nullable: false),
                    Mode = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    FixedAmount = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: true),
                    Percentage = table.Column<decimal>(type: "numeric(9,4)", precision: 9, scale: 4, nullable: true),
                    Tiers = table.Column<string>(type: "jsonb", nullable: true),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_late_charge_policy_versions", x => x.Id);
                    table.CheckConstraint("ck_late_charge_grace", "\"GraceDays\" BETWEEN 0 AND 365");
                });

            migrationBuilder.CreateTable(
                name: "scholarship_rule_versions",
                schema: "billing",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    ScholarshipTypeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Value = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    ChangeScope = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_scholarship_rule_versions", x => x.Id);
                    table.CheckConstraint("ck_scholarship_rule_value", "(\"Kind\" = 'Percentage' AND \"Value\" > 0 AND \"Value\" <= 100) OR (\"Kind\" = 'FixedAmount' AND \"Value\" >= 0)");
                });

            migrationBuilder.CreateTable(
                name: "scholarship_types",
                schema: "billing",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CurrentRuleVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_scholarship_types", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_enrollment_benefits_ClubId_DisciplineId_EnrollmentId_StartP~",
                schema: "billing",
                table: "enrollment_benefits",
                columns: BenefitIndex);

            migrationBuilder.CreateIndex(
                name: "IX_fee_amount_adjustments_ClubId_DisciplineId_FeeId_ChangedAt",
                schema: "billing",
                table: "fee_amount_adjustments",
                columns: AdjustmentIndex);

            migrationBuilder.CreateIndex(
                name: "IX_late_charge_policy_versions_ClubId_DisciplineId_Number",
                schema: "billing",
                table: "late_charge_policy_versions",
                columns: PolicyIndex,
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_scholarship_rule_versions_ClubId_DisciplineId_ScholarshipTy~",
                schema: "billing",
                table: "scholarship_rule_versions",
                columns: RuleIndex,
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_scholarship_types_ClubId_DisciplineId_Name",
                schema: "billing",
                table: "scholarship_types",
                columns: ScholarshipNameIndex,
                unique: true);

            migrationBuilder.Sql("""
                ALTER TABLE billing.scholarship_types ENABLE ROW LEVEL SECURITY; ALTER TABLE billing.scholarship_types FORCE ROW LEVEL SECURITY;
                CREATE POLICY billing_scholarship_types_scope ON billing.scholarship_types FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid)) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
                ALTER TABLE billing.scholarship_rule_versions ENABLE ROW LEVEL SECURITY; ALTER TABLE billing.scholarship_rule_versions FORCE ROW LEVEL SECURITY;
                CREATE POLICY billing_scholarship_rule_versions_scope ON billing.scholarship_rule_versions FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid)) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
                ALTER TABLE billing.enrollment_benefits ENABLE ROW LEVEL SECURITY; ALTER TABLE billing.enrollment_benefits FORCE ROW LEVEL SECURITY;
                CREATE POLICY billing_enrollment_benefits_scope ON billing.enrollment_benefits FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid)) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
                ALTER TABLE billing.fee_amount_adjustments ENABLE ROW LEVEL SECURITY; ALTER TABLE billing.fee_amount_adjustments FORCE ROW LEVEL SECURITY;
                CREATE POLICY billing_fee_amount_adjustments_scope ON billing.fee_amount_adjustments FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid)) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
                ALTER TABLE billing.late_charge_policy_versions ENABLE ROW LEVEL SECURITY; ALTER TABLE billing.late_charge_policy_versions FORCE ROW LEVEL SECURITY;
                CREATE POLICY billing_late_charge_policy_versions_scope ON billing.late_charge_policy_versions FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid)) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
                CREATE OR REPLACE FUNCTION billing.reject_history_mutation() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'billing history rows are append-only'; END $$;
                CREATE TRIGGER billing_scholarship_rule_versions_immutable BEFORE UPDATE OR DELETE ON billing.scholarship_rule_versions FOR EACH ROW EXECUTE FUNCTION billing.reject_history_mutation();
                CREATE TRIGGER billing_fee_amount_adjustments_immutable BEFORE UPDATE OR DELETE ON billing.fee_amount_adjustments FOR EACH ROW EXECUTE FUNCTION billing.reject_history_mutation();
                CREATE TRIGGER billing_late_charge_policy_versions_immutable BEFORE UPDATE OR DELETE ON billing.late_charge_policy_versions FOR EACH ROW EXECUTE FUNCTION billing.reject_history_mutation();
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tucuota_app') THEN
                    GRANT SELECT, INSERT, UPDATE ON billing.scholarship_types, billing.enrollment_benefits TO tucuota_app;
                    GRANT SELECT, INSERT ON billing.scholarship_rule_versions, billing.fee_amount_adjustments, billing.late_charge_policy_versions TO tucuota_app;
                END IF; END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS billing.reject_history_mutation() CASCADE;");
            migrationBuilder.DropTable(
                name: "enrollment_benefits",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "fee_amount_adjustments",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "late_charge_policy_versions",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "scholarship_rule_versions",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "scholarship_types",
                schema: "billing");

            migrationBuilder.DropColumn(
                name: "BenefitId",
                schema: "billing",
                table: "fees");

            migrationBuilder.DropColumn(
                name: "BenefitKind",
                schema: "billing",
                table: "fees");

            migrationBuilder.DropColumn(
                name: "BenefitValue",
                schema: "billing",
                table: "fees");

            migrationBuilder.DropColumn(
                name: "LateChargeEnabled",
                schema: "billing",
                table: "fees");

            migrationBuilder.DropColumn(
                name: "LateChargeFixedAmount",
                schema: "billing",
                table: "fees");

            migrationBuilder.DropColumn(
                name: "LateChargeGraceDays",
                schema: "billing",
                table: "fees");

            migrationBuilder.DropColumn(
                name: "LateChargeMode",
                schema: "billing",
                table: "fees");

            migrationBuilder.DropColumn(
                name: "LateChargePercentage",
                schema: "billing",
                table: "fees");

            migrationBuilder.DropColumn(
                name: "LateChargePolicyVersionId",
                schema: "billing",
                table: "fees");

            migrationBuilder.DropColumn(
                name: "LateChargeTiers",
                schema: "billing",
                table: "fees");

            migrationBuilder.DropColumn(
                name: "ScholarshipRuleVersionId",
                schema: "billing",
                table: "fees");

            migrationBuilder.DropColumn(
                name: "Version",
                schema: "billing",
                table: "fees");
        }
    }
}
