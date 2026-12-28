using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Preise.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Vereinbarungsfreigabe : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string[]>(
                name: "bearbeiter",
                schema: "preise",
                table: "vereinbarung",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<string>(
                name: "freigabe",
                schema: "preise",
                table: "vereinbarung",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Bestand");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "freigabe_am",
                schema: "preise",
                table: "vereinbarung",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "freigabe_von",
                schema: "preise",
                table: "vereinbarung",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "rueckgabegrund",
                schema: "preise",
                table: "vereinbarung",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "vergleich",
                schema: "preise",
                table: "vereinbarung",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "freigabe_prozent",
                schema: "preise",
                table: "einstellung",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 5m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "bearbeiter",
                schema: "preise",
                table: "vereinbarung");

            migrationBuilder.DropColumn(
                name: "freigabe",
                schema: "preise",
                table: "vereinbarung");

            migrationBuilder.DropColumn(
                name: "freigabe_am",
                schema: "preise",
                table: "vereinbarung");

            migrationBuilder.DropColumn(
                name: "freigabe_von",
                schema: "preise",
                table: "vereinbarung");

            migrationBuilder.DropColumn(
                name: "rueckgabegrund",
                schema: "preise",
                table: "vereinbarung");

            migrationBuilder.DropColumn(
                name: "vergleich",
                schema: "preise",
                table: "vereinbarung");

            migrationBuilder.DropColumn(
                name: "freigabe_prozent",
                schema: "preise",
                table: "einstellung");
        }
    }
}
