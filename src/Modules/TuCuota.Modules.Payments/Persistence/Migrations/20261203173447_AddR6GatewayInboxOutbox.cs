using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Payments.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddR6GatewayInboxOutbox : Migration
    {
        private static readonly string[] ProviderEventKeyColumns = new[] { "Provider", "EventKey" };
        private static readonly string[] StatusNextAttemptAtColumns = new[] { "Status", "NextAttemptAt" };
        private static readonly string[] TypeResourceIdColumns = new[] { "Type", "ResourceId" };

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "gateway_inbox",
                schema: "payments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Provider = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    EventKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Action = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ResourceId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    NextAttemptAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ProcessedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CheckoutId = table.Column<Guid>(type: "uuid", nullable: true),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_gateway_inbox", x => x.Id);
                    table.CheckConstraint("ck_gateway_inbox_status", "\"Status\" IN ('Received', 'Processed', 'Ignored', 'Failed')");
                });

            migrationBuilder.CreateTable(
                name: "outbox",
                schema: "payments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisciplineId = table.Column<Guid>(type: "uuid", nullable: false),
                    ResourceId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    NextAttemptAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DispatchedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outbox", x => x.Id);
                    table.CheckConstraint("ck_payments_outbox_status", "\"Status\" IN ('Pending', 'Dispatched', 'Failed')");
                });

            migrationBuilder.CreateIndex(
                name: "IX_gateway_inbox_Provider_EventKey",
                schema: "payments",
                table: "gateway_inbox",
                columns: ProviderEventKeyColumns,
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_gateway_inbox_Status_NextAttemptAt",
                schema: "payments",
                table: "gateway_inbox",
                columns: StatusNextAttemptAtColumns);

            migrationBuilder.CreateIndex(
                name: "IX_outbox_Status_NextAttemptAt",
                schema: "payments",
                table: "outbox",
                columns: StatusNextAttemptAtColumns);

            migrationBuilder.CreateIndex(
                name: "IX_outbox_Type_ResourceId",
                schema: "payments",
                table: "outbox",
                columns: TypeResourceIdColumns,
                unique: true);

            migrationBuilder.Sql("""
                -- R6.2: inbox y outbox son globales (llegan o se despachan sin club); no guardan datos personales ni el cuerpo del webhook.
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tucuota_app') THEN
                    GRANT SELECT, INSERT, UPDATE ON payments.gateway_inbox TO tucuota_app;
                    GRANT SELECT, INSERT, UPDATE ON payments.outbox TO tucuota_app;
                END IF; END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "gateway_inbox",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "outbox",
                schema: "payments");
        }
    }
}
