using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Billing.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddR4FeeRegularization : Migration
    {
        private static readonly string[] Index0 = ["ClubId", "DisciplineId", "RegularizationId", "EnrollmentId", "Period"];
        private static readonly string[] Index1 = ["ClubId", "DisciplineId"];
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "fee_regularization_items",
                schema: "billing",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    RegularizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    EnrollmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    CategoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    CategoryPriceVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Period = table.Column<DateOnly>(type: "date", nullable: false),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    BaseAmount = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(19,2)", precision: 19, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    BenefitId = table.Column<Guid>(type: "uuid", nullable: true),
                    BenefitKind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    BenefitValue = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: true),
                    ScholarshipRuleVersionId = table.Column<Guid>(type: "uuid", nullable: true),
                    LateChargePolicyVersionId = table.Column<Guid>(type: "uuid", nullable: true),
                    Excluded = table.Column<bool>(type: "boolean", nullable: false),
                    ExclusionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    FeeId = table.Column<Guid>(type: "uuid", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fee_regularization_items", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "fee_regularizations",
                schema: "billing",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ConfirmedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ConfirmedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fee_regularizations", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_fee_regularization_items_ClubId_DisciplineId_Regularization~",
                schema: "billing",
                table: "fee_regularization_items",
                columns: Index0,
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_fee_regularizations_ClubId_DisciplineId",
                schema: "billing",
                table: "fee_regularizations",
                columns: Index1,
                unique: true,
                filter: "\"Status\" = 'Draft'");

            migrationBuilder.Sql("""
                ALTER TABLE billing.fee_regularizations ENABLE ROW LEVEL SECURITY; ALTER TABLE billing.fee_regularizations FORCE ROW LEVEL SECURITY;
                CREATE POLICY billing_fee_regularizations_scope ON billing.fee_regularizations FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid)) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
                ALTER TABLE billing.fee_regularization_items ENABLE ROW LEVEL SECURITY; ALTER TABLE billing.fee_regularization_items FORCE ROW LEVEL SECURITY;
                CREATE POLICY billing_fee_regularization_items_scope ON billing.fee_regularization_items FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid)) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid AND (NULLIF(current_setting('app.discipline_id', true), '') IS NULL OR "DisciplineId" = NULLIF(current_setting('app.discipline_id', true), '')::uuid));
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tucuota_app') THEN
                    GRANT SELECT, INSERT, UPDATE ON billing.fee_regularizations, billing.fee_regularization_items TO tucuota_app;
                END IF; END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "fee_regularization_items",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "fee_regularizations",
                schema: "billing");
        }
    }
}
