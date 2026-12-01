using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Access.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDisciplineFoundation : Migration
    {
        private static readonly string[] DisciplineSlugIndexColumns = ["ClubId", "Slug"];
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "disciplines",
                schema: "access",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ClubId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Slug = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    InactivatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReactivatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_disciplines", x => x.Id);
                    table.CheckConstraint("ck_disciplines_club_id", "\"ClubId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                });

            migrationBuilder.CreateIndex(
                name: "IX_disciplines_ClubId_Slug",
                schema: "access",
                table: "disciplines",
                columns: DisciplineSlugIndexColumns,
                unique: true);

            migrationBuilder.Sql("""
                ALTER TABLE access.disciplines ENABLE ROW LEVEL SECURITY;
                ALTER TABLE access.disciplines FORCE ROW LEVEL SECURITY;
                CREATE POLICY disciplines_tenant ON access.disciplines
                FOR ALL
                USING ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid)
                WITH CHECK ("ClubId" = NULLIF(current_setting('app.club_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "disciplines",
                schema: "access");
        }
    }
}
