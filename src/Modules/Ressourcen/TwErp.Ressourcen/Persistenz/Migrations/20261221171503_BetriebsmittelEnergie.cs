using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Ressourcen.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class BetriebsmittelEnergie : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "energiebedarf",
                schema: "ressourcen",
                table: "arbeitsplatz",
                type: "jsonb",
                nullable: true);

            // Bestehende Arbeitsplätze: kein Energiebedarf, Energie steckt wie bisher im Maschinenstundensatz.
            migrationBuilder.Sql("UPDATE \"ressourcen\".arbeitsplatz SET energiebedarf = '[]' WHERE energiebedarf IS NULL;");

            migrationBuilder.CreateTable(
                name: "betriebsmittel",
                schema: "ressourcen",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    nummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    eigentum = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    kunde = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    kundenkennzeichnung = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    arbeitsplatz_nummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    standort = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    faellig_am = table.Column<DateOnly>(type: "date", nullable: true),
                    standmenge_wert = table.Column<decimal>(type: "numeric(14,3)", precision: 14, scale: 3, nullable: true),
                    standmenge_einheit = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    anschaffungswert_euro = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true),
                    bemerkung = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_betriebsmittel", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "energiepreis",
                schema: "ressourcen",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    energieart = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    gueltig_ab = table.Column<DateOnly>(type: "date", nullable: false),
                    energiepreis_euro = table.Column<decimal>(type: "numeric(12,6)", precision: 12, scale: 6, nullable: false),
                    preismenge = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: false),
                    preiseinheit = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_energiepreis", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_betriebsmittel_mandant_nummer",
                schema: "ressourcen",
                table: "betriebsmittel",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_betriebsmittel_mandant_nummer_arbeitsplatz_nummer",
                schema: "ressourcen",
                table: "betriebsmittel",
                columns: new[] { "mandant_nummer", "arbeitsplatz_nummer" });

            migrationBuilder.CreateIndex(
                name: "ix_betriebsmittel_mandant_nummer_nummer",
                schema: "ressourcen",
                table: "betriebsmittel",
                columns: new[] { "mandant_nummer", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_energiepreis_mandant_nummer",
                schema: "ressourcen",
                table: "energiepreis",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_energiepreis_mandant_nummer_energieart_gueltig_ab",
                schema: "ressourcen",
                table: "energiepreis",
                columns: new[] { "mandant_nummer", "energieart", "gueltig_ab" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "betriebsmittel",
                schema: "ressourcen");

            migrationBuilder.DropTable(
                name: "energiepreis",
                schema: "ressourcen");

            migrationBuilder.DropColumn(
                name: "energiebedarf",
                schema: "ressourcen",
                table: "arbeitsplatz");
        }
    }
}
