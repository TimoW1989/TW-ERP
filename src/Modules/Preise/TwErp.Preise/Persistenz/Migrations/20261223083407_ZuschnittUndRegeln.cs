using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Preise.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class ZuschnittUndRegeln : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "mindestpreis",
                schema: "preise",
                table: "preiszeile",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            // Bestehende Einstellungen behalten, wie bisher gerechnet wurde: auf Cent, Mindestauftragswert auffüllen.
            migrationBuilder.AddColumn<string>(
                name: "mindermenge",
                schema: "preise",
                table: "einstellung",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Auffuellen");

            migrationBuilder.AddColumn<decimal>(
                name: "mindermengenpauschale",
                schema: "preise",
                table: "einstellung",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "rundung",
                schema: "preise",
                table: "einstellung",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Cent");

            migrationBuilder.CreateTable(
                name: "regel",
                schema: "preise",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bezug = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    wert = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    kunde = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    kundenname = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    werkstoff = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    sorte = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    form = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    farbe = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    oberflaeche = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    dicke_von = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    dicke_bis = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    gueltig_ab = table.Column<DateOnly>(type: "date", nullable: false),
                    gueltig_bis = table.Column<DateOnly>(type: "date", nullable: true),
                    im_beleg = table.Column<bool>(type: "boolean", nullable: false),
                    belegtext = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    bemerkung = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    schluessel = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_regel", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_regel_mandant_nummer",
                schema: "preise",
                table: "regel",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_regel_mandant_nummer_schluessel",
                schema: "preise",
                table: "regel",
                columns: new[] { "mandant_nummer", "schluessel" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "regel",
                schema: "preise");

            migrationBuilder.DropColumn(
                name: "mindestpreis",
                schema: "preise",
                table: "preiszeile");

            migrationBuilder.DropColumn(
                name: "mindermenge",
                schema: "preise",
                table: "einstellung");

            migrationBuilder.DropColumn(
                name: "mindermengenpauschale",
                schema: "preise",
                table: "einstellung");

            migrationBuilder.DropColumn(
                name: "rundung",
                schema: "preise",
                table: "einstellung");
        }
    }
}
