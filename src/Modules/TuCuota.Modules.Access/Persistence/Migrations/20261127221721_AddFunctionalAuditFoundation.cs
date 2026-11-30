using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Access.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFunctionalAuditFoundation : Migration
    {
        private static readonly string[] ClubAndOccurredAtColumns = ["ClubId", "OccurredAt"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "functional_audit_events",
                schema: "access",
                columns: table => new
                {
                    AuditId = table.Column<Guid>(type: "uuid", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: true),
                    ActorId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ActorType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    SessionId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Module = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Action = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ResourceType = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ResourceId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Result = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    PreviousValues = table.Column<string>(type: "jsonb", nullable: true),
                    NewValues = table.Column<string>(type: "jsonb", nullable: true),
                    CorrelationId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CausationId = table.Column<Guid>(type: "uuid", nullable: true),
                    Channel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    SchemaVersion = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_functional_audit_events", x => x.AuditId);
                    table.CheckConstraint("ck_functional_audit_events_club_id", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_functional_audit_events_schema_version", "\"SchemaVersion\" > 0");
                });

            migrationBuilder.CreateIndex(
                name: "IX_functional_audit_events_ClubId_OccurredAt",
                schema: "access",
                table: "functional_audit_events",
                columns: ClubAndOccurredAtColumns);

            migrationBuilder.CreateIndex(
                name: "IX_functional_audit_events_CorrelationId",
                schema: "access",
                table: "functional_audit_events",
                column: "CorrelationId");

            migrationBuilder.Sql("""
                ALTER TABLE access.functional_audit_events ENABLE ROW LEVEL SECURITY;
                ALTER TABLE access.functional_audit_events FORCE ROW LEVEL SECURITY;

                CREATE POLICY functional_audit_events_read ON access.functional_audit_events
                FOR SELECT
                USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid);

                CREATE POLICY functional_audit_events_insert ON access.functional_audit_events
                FOR INSERT
                WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "functional_audit_events",
                schema: "access");
        }
    }
}
