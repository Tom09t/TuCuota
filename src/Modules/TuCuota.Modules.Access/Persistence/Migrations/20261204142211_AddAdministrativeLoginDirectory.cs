using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Access.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAdministrativeLoginDirectory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "administrative_login_directory",
                schema: "access",
                columns: table => new
                {
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    NormalizedEmail = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_administrative_login_directory", x => x.AccountId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_administrative_login_directory_NormalizedEmail",
                schema: "access",
                table: "administrative_login_directory",
                column: "NormalizedEmail");

            // Ingreso sin club (2026-12-04): el índice se mantiene con un disparador para que ningún alta lo omita.
            // La carga inicial recorre los clubes fijando app.club_id, porque las cuentas tienen RLS forzada.
            migrationBuilder.Sql("""
                CREATE FUNCTION access.register_administrative_login() RETURNS trigger LANGUAGE plpgsql AS $fn$
                BEGIN
                    INSERT INTO access.administrative_login_directory ("AccountId", "ClubId", "NormalizedEmail")
                    VALUES (NEW."Id", NEW."ClubId", NEW."NormalizedEmail")
                    ON CONFLICT ("AccountId") DO NOTHING;
                    RETURN NEW;
                END $fn$;
                CREATE TRIGGER administrative_accounts_login_directory AFTER INSERT ON access.administrative_accounts
                FOR EACH ROW EXECUTE FUNCTION access.register_administrative_login();
                DO $$ DECLARE club uuid; BEGIN
                    FOR club IN SELECT "Id" FROM access.clubs LOOP
                        PERFORM set_config('app.club_id', club::text, true);
                        INSERT INTO access.administrative_login_directory ("AccountId", "ClubId", "NormalizedEmail")
                        SELECT "Id", "ClubId", "NormalizedEmail" FROM access.administrative_accounts
                        ON CONFLICT ("AccountId") DO NOTHING;
                    END LOOP;
                    PERFORM set_config('app.club_id', '', true);
                END $$;
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'tucuota_app') THEN
                    GRANT SELECT, INSERT ON access.administrative_login_directory TO tucuota_app;
                END IF; END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS administrative_accounts_login_directory ON access.administrative_accounts;
                DROP FUNCTION IF EXISTS access.register_administrative_login();
                """);
            migrationBuilder.DropTable(
                name: "administrative_login_directory",
                schema: "access");
        }
    }
}
