using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Notifications.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddR6Reconciliation : Migration
    {
        private static readonly string[] ClubIdDisciplineIdProviderTypeColumns = ["ClubId", "DisciplineId", "Provider", "Type"];
        private static readonly string[] ClubIdRecipientIdUpdatedAtColumns = ["ClubId", "RecipientId", "UpdatedAt"];
        private static readonly string[] IncidentIdRecipientIdColumns = ["IncidentId", "RecipientId"];
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "incidents",
                schema: "notifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    Provider = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Detail = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Occurrences = table.Column<int>(type: "integer", nullable: false),
                    OpenedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastOccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ResolvedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ResolvedBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ResolutionSource = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    ResolutionNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_incidents", x => x.Id);
                    table.CheckConstraint("ck_incident_status", "\"Status\" IN ('Open', 'Resolved')");
                });

            migrationBuilder.CreateTable(
                name: "internal_notifications",
                schema: "notifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    IncidentId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecipientId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecipientRole = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Detail = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReadAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ResolvedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_internal_notifications", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "ux_incident_open",
                schema: "notifications",
                table: "incidents",
                columns: ClubIdDisciplineIdProviderTypeColumns,
                unique: true,
                filter: "\"Status\" = 'Open'");

            migrationBuilder.CreateIndex(
                name: "IX_internal_notifications_ClubId_RecipientId_UpdatedAt",
                schema: "notifications",
                table: "internal_notifications",
                columns: ClubIdRecipientIdUpdatedAtColumns);

            migrationBuilder.CreateIndex(
                name: "IX_internal_notifications_IncidentId_RecipientId",
                schema: "notifications",
                table: "internal_notifications",
                columns: IncidentIdRecipientIdColumns,
                unique: true);
            migrationBuilder.Sql("""
                ALTER TABLE notifications.incidents ENABLE ROW LEVEL SECURITY; ALTER TABLE notifications.incidents FORCE ROW LEVEL SECURITY;
                ALTER TABLE notifications.internal_notifications ENABLE ROW LEVEL SECURITY; ALTER TABLE notifications.internal_notifications FORCE ROW LEVEL SECURITY;
                CREATE POLICY notifications_incidents_tenant ON notifications.incidents FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid);
                CREATE POLICY notifications_internal_tenant ON notifications.internal_notifications FOR ALL USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid) WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid);
                CREATE OR REPLACE FUNCTION notifications.guard_incident() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'incidents are never deleted'; END IF;
                    IF OLD."Status" = 'Resolved' THEN RAISE EXCEPTION 'resolved incidents are immutable'; END IF;
                    IF NEW."Id" <> OLD."Id" OR NEW."ClubId" <> OLD."ClubId" OR NEW."DisciplineId" <> OLD."DisciplineId" OR NEW."Type" <> OLD."Type"
                        OR NEW."Provider" <> OLD."Provider" OR NEW."OpenedAt" <> OLD."OpenedAt" OR NEW."Occurrences" < OLD."Occurrences" THEN
                        RAISE EXCEPTION 'incident identity is immutable';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER notifications_incidents_guard BEFORE UPDATE OR DELETE ON notifications.incidents FOR EACH ROW EXECUTE FUNCTION notifications.guard_incident();
                CREATE OR REPLACE FUNCTION notifications.guard_internal_notification() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'internal notifications are kept until retention'; END IF;
                    IF NEW."IncidentId" <> OLD."IncidentId" OR NEW."RecipientId" <> OLD."RecipientId" OR NEW."ClubId" <> OLD."ClubId"
                        OR (OLD."ReadAt" IS NOT NULL AND NEW."ReadAt" IS DISTINCT FROM OLD."ReadAt")
                        OR (OLD."ResolvedAt" IS NOT NULL AND NEW."ResolvedAt" IS DISTINCT FROM OLD."ResolvedAt") THEN
                        RAISE EXCEPTION 'internal notification history is immutable';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER notifications_internal_guard BEFORE UPDATE OR DELETE ON notifications.internal_notifications FOR EACH ROW EXECUTE FUNCTION notifications.guard_internal_notification();
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tucuota_app') THEN
                    GRANT SELECT, INSERT, UPDATE ON notifications.incidents, notifications.internal_notifications TO tucuota_app;
                END IF; END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS notifications.guard_incident() CASCADE; DROP FUNCTION IF EXISTS notifications.guard_internal_notification() CASCADE;");
            migrationBuilder.DropTable(
                name: "incidents",
                schema: "notifications");

            migrationBuilder.DropTable(
                name: "internal_notifications",
                schema: "notifications");
        }
    }
}
