using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TuCuota.Modules.Payments.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddR6QrPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "QrAddress",
                schema: "payments",
                table: "connections",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "QrConfiguredAt",
                schema: "payments",
                table: "connections",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "QrConfiguredBy",
                schema: "payments",
                table: "connections",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "QrPosExternalId",
                schema: "payments",
                table: "connections",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "QrStoreId",
                schema: "payments",
                table: "connections",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Channel",
                schema: "payments",
                table: "checkouts",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Redirect");

            migrationBuilder.AddColumn<string>(
                name: "QrData",
                schema: "payments",
                table: "checkouts",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_checkout_channel",
                schema: "payments",
                table: "checkouts",
                sql: "\"Channel\" IN ('Redirect', 'Qr')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_checkout_channel",
                schema: "payments",
                table: "checkouts");

            migrationBuilder.DropColumn(
                name: "QrAddress",
                schema: "payments",
                table: "connections");

            migrationBuilder.DropColumn(
                name: "QrConfiguredAt",
                schema: "payments",
                table: "connections");

            migrationBuilder.DropColumn(
                name: "QrConfiguredBy",
                schema: "payments",
                table: "connections");

            migrationBuilder.DropColumn(
                name: "QrPosExternalId",
                schema: "payments",
                table: "connections");

            migrationBuilder.DropColumn(
                name: "QrStoreId",
                schema: "payments",
                table: "connections");

            migrationBuilder.DropColumn(
                name: "Channel",
                schema: "payments",
                table: "checkouts");

            migrationBuilder.DropColumn(
                name: "QrData",
                schema: "payments",
                table: "checkouts");
        }
    }
}
