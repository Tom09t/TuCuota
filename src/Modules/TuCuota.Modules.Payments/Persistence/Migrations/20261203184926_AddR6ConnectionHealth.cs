using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Payments.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddR6ConnectionHealth : Migration
    {
        private static readonly string[] ProviderSetAtColumns = new[] { "Provider", "SetAt" };

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ConsecutiveFailures",
                schema: "payments",
                table: "connections",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "Health",
                schema: "payments",
                table: "connections",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Operational");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "HealthChangedAt",
                schema: "payments",
                table: "connections",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastCheckError",
                schema: "payments",
                table: "connections",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastCheckedAt",
                schema: "payments",
                table: "connections",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "provider_settings",
                schema: "payments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Provider = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    CatalogEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    GlobalBlock = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    MonitorIntervalMinutes = table.Column<int>(type: "integer", nullable: false),
                    FailureThreshold = table.Column<int>(type: "integer", nullable: false),
                    RevalidateSince = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    SetBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    SetAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_provider_settings", x => x.Id);
                    table.CheckConstraint("ck_provider_setting_block", "\"GlobalBlock\" IN ('None', 'Commercial', 'Operational')");
                    table.CheckConstraint("ck_provider_setting_monitor", "\"MonitorIntervalMinutes\" BETWEEN 5 AND 1440 AND \"FailureThreshold\" BETWEEN 1 AND 10");
                    table.CheckConstraint("ck_provider_setting_provider", "\"Provider\" IN ('Simulator', 'MercadoPago')");
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_connection_health",
                schema: "payments",
                table: "connections",
                sql: "\"Health\" IN ('Operational', 'Suspended', 'Blocked')");

            migrationBuilder.CreateIndex(
                name: "IX_provider_settings_Provider_SetAt",
                schema: "payments",
                table: "provider_settings",
                columns: ProviderSetAtColumns,
                unique: true);
            migrationBuilder.Sql("""
                -- R6.5 (SPEC-018): catálogo, bloqueo global y parámetros de monitoreo por proveedor. Global y de sólo inserción: la historia es la auditoría.
                CREATE TRIGGER payments_provider_settings_immutable BEFORE UPDATE OR DELETE ON payments.provider_settings FOR EACH ROW EXECUTE FUNCTION payments.reject_mutation();
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tucuota_app') THEN
                    GRANT SELECT, INSERT ON payments.provider_settings TO tucuota_app;
                END IF; END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "provider_settings",
                schema: "payments");

            migrationBuilder.DropCheckConstraint(
                name: "ck_connection_health",
                schema: "payments",
                table: "connections");

            migrationBuilder.DropColumn(
                name: "ConsecutiveFailures",
                schema: "payments",
                table: "connections");

            migrationBuilder.DropColumn(
                name: "Health",
                schema: "payments",
                table: "connections");

            migrationBuilder.DropColumn(
                name: "HealthChangedAt",
                schema: "payments",
                table: "connections");

            migrationBuilder.DropColumn(
                name: "LastCheckError",
                schema: "payments",
                table: "connections");

            migrationBuilder.DropColumn(
                name: "LastCheckedAt",
                schema: "payments",
                table: "connections");
        }
    }
}
