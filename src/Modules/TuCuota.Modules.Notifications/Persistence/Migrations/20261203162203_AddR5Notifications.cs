using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Notifications.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddR5Notifications : Migration
    {
        private static readonly string[] ClubIdRecipientIdCreatedAtColumns = ["ClubId", "RecipientId", "CreatedAt"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "notifications");

            migrationBuilder.CreateTable(
                name: "deliveries",
                schema: "notifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    RecipientId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecipientMasked = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    Channel = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    RelatedResourceId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_deliveries", x => x.Id);
                    table.CheckConstraint("ck_delivery_status", "\"Status\" IN ('Delivered', 'NotDelivered', 'SkippedByPreference')");
                });

            migrationBuilder.CreateTable(
                name: "preferences",
                schema: "notifications",
                columns: table => new
                {
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecipientId = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_preferences", x => new { x.ClubId, x.RecipientId, x.Type });
                });

            migrationBuilder.CreateIndex(
                name: "IX_deliveries_ClubId_RecipientId_CreatedAt",
                schema: "notifications",
                table: "deliveries",
                columns: ClubIdRecipientIdCreatedAtColumns);

            migrationBuilder.Sql("""
                ALTER TABLE notifications.deliveries ENABLE ROW LEVEL SECURITY; ALTER TABLE notifications.deliveries FORCE ROW LEVEL SECURITY;
                ALTER TABLE notifications.preferences ENABLE ROW LEVEL SECURITY; ALTER TABLE notifications.preferences FORCE ROW LEVEL SECURITY;
                CREATE POLICY notifications_deliveries_tenant ON notifications.deliveries FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid);
                CREATE POLICY notifications_preferences_tenant ON notifications.preferences FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid);
                CREATE OR REPLACE FUNCTION notifications.reject_mutation() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'notification deliveries are append-only'; END $$;
                CREATE TRIGGER notifications_deliveries_immutable BEFORE UPDATE OR DELETE ON notifications.deliveries FOR EACH ROW EXECUTE FUNCTION notifications.reject_mutation();
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tucuota_app') THEN
                    GRANT USAGE ON SCHEMA notifications TO tucuota_app;
                    GRANT SELECT, INSERT ON notifications.deliveries TO tucuota_app;
                    GRANT SELECT, INSERT, UPDATE ON notifications.preferences TO tucuota_app;
                END IF; END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS notifications.reject_mutation() CASCADE;");
            migrationBuilder.DropTable(
                name: "deliveries",
                schema: "notifications");

            migrationBuilder.DropTable(
                name: "preferences",
                schema: "notifications");
        }
    }
}
