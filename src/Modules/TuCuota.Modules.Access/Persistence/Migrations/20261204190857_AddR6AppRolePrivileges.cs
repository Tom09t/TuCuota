using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Access.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddR6AppRolePrivileges : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // R6.8: anillo de claves de Data Protection compartido entre reinicios (sin RLS: no pertenece a ningún club).
            migrationBuilder.Sql("""
                CREATE TABLE access.data_protection_keys (
                    "Id" bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
                    "FriendlyName" character varying(200) NOT NULL,
                    "Xml" text NOT NULL,
                    "CreatedAt" timestamp with time zone NOT NULL);
                """);
            // R6.8: las tablas de acceso de R1–R2 se crearon antes de que existiera el rol restringido. Se completan sus permisos para que la
            // aplicación funcione sin ser dueña de las tablas (RLS forzado también para ella). Sin DELETE salvo donde el código lo necesita.
            migrationBuilder.Sql("""
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tucuota_app') THEN
                    GRANT USAGE ON SCHEMA access TO tucuota_app;
                    GRANT SELECT, INSERT, UPDATE ON access.clubs, access.disciplines, access.platform_administrators, access.administrative_accounts,
                        access.administrative_sessions, access.tenant_administrative_sessions, access.password_recovery_tokens,
                        access.idempotency_records, access.inbox_messages, access.outbox_messages TO tucuota_app;
                    GRANT SELECT, INSERT ON access.functional_audit_events, access.tenant_boundary_probes, access.data_protection_keys TO tucuota_app;
                    GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA access TO tucuota_app;
                END IF; END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TABLE access.data_protection_keys;");
        }
    }
}
