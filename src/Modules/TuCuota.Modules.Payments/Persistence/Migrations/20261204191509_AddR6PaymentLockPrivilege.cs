using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Payments.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddR6PaymentLockPrivilege : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // R6.8: la reversión bloquea el pago con SELECT ... FOR UPDATE, que exige permiso UPDATE. Se otorga sólo sobre la clave; el
            // disparador payments_payments_immutable sigue rechazando toda modificación (historial append-only).
            migrationBuilder.Sql("""
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tucuota_app') THEN
                    GRANT UPDATE ("Id") ON payments.payments TO tucuota_app;
                END IF; END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tucuota_app') THEN
                    REVOKE UPDATE ("Id") ON payments.payments FROM tucuota_app;
                END IF; END $$;
                """);
        }
    }
}
