using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Angebot.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Zuschnitt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ausgangsdicke_mm",
                schema: "angebot",
                table: "position",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "breite_mm",
                schema: "angebot",
                table: "position",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "dickentoleranz_minus_mm",
                schema: "angebot",
                table: "position",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "dickentoleranz_mm",
                schema: "angebot",
                table: "position",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "farbe",
                schema: "angebot",
                table: "position",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "kante",
                schema: "angebot",
                table: "position",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "laenge_mm",
                schema: "angebot",
                table: "position",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "masstoleranz_mm",
                schema: "angebot",
                table: "position",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "rezyklat",
                schema: "angebot",
                table: "position",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "sorte",
                schema: "angebot",
                table: "position",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "staerke_mm",
                schema: "angebot",
                table: "position",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "zaehlweise",
                schema: "angebot",
                table: "position",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Normal");

            migrationBuilder.AddColumn<string>(
                name: "preisstand",
                schema: "angebot",
                table: "mengenzeile",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "zuschlaege",
                schema: "angebot",
                table: "angebot",
                type: "jsonb",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ausgangsdicke_mm",
                schema: "angebot",
                table: "position");

            migrationBuilder.DropColumn(
                name: "breite_mm",
                schema: "angebot",
                table: "position");

            migrationBuilder.DropColumn(
                name: "dickentoleranz_minus_mm",
                schema: "angebot",
                table: "position");

            migrationBuilder.DropColumn(
                name: "dickentoleranz_mm",
                schema: "angebot",
                table: "position");

            migrationBuilder.DropColumn(
                name: "farbe",
                schema: "angebot",
                table: "position");

            migrationBuilder.DropColumn(
                name: "kante",
                schema: "angebot",
                table: "position");

            migrationBuilder.DropColumn(
                name: "laenge_mm",
                schema: "angebot",
                table: "position");

            migrationBuilder.DropColumn(
                name: "masstoleranz_mm",
                schema: "angebot",
                table: "position");

            migrationBuilder.DropColumn(
                name: "rezyklat",
                schema: "angebot",
                table: "position");

            migrationBuilder.DropColumn(
                name: "sorte",
                schema: "angebot",
                table: "position");

            migrationBuilder.DropColumn(
                name: "staerke_mm",
                schema: "angebot",
                table: "position");

            migrationBuilder.DropColumn(
                name: "zaehlweise",
                schema: "angebot",
                table: "position");

            migrationBuilder.DropColumn(
                name: "preisstand",
                schema: "angebot",
                table: "mengenzeile");

            migrationBuilder.DropColumn(
                name: "zuschlaege",
                schema: "angebot",
                table: "angebot");
        }
    }
}
