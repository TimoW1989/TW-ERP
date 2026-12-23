using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Kalkulation.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Anfragemappe : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "anfrage",
                schema: "kalkulation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    nummer = table.Column<int>(type: "integer", nullable: false),
                    kunde = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    partner = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    kundenreferenz = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    eingang = table.Column<DateOnly>(type: "date", nullable: false),
                    angebotsfrist = table.Column<DateOnly>(type: "date", nullable: true),
                    wunschtermin = table.Column<DateOnly>(type: "date", nullable: true),
                    vertrieb_id = table.Column<Guid>(type: "uuid", nullable: true),
                    vertrieb = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    kalkulator_id = table.Column<Guid>(type: "uuid", nullable: true),
                    kalkulator = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    bemerkung = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    staffelmengen = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    hauptmenge = table.Column<int>(type: "integer", nullable: false),
                    preiseinheit = table.Column<int>(type: "integer", nullable: false),
                    schema_kennung = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    schema_version = table.Column<int>(type: "integer", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    abschlussgrund = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    abschlusstext = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    abgeschlossen_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    suche = table.Column<string>(type: "text", nullable: false, computedColumnSql: "lower(translate(coalesce(nummer::text, '') || E'\\n' || coalesce(kunde, '') || E'\\n' || coalesce(kundenreferenz, '') || E'\\n' || coalesce(partner, ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_anfrage", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "anfrageposition",
                schema: "kalkulation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    anfrage_id = table.Column<Guid>(type: "uuid", nullable: false),
                    anfrage = table.Column<int>(type: "integer", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    kennung = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    artikel = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    zeichnungsnummer = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    zeichnungsindex = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    werkstoff = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    oberflaeche = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    gewicht_kg = table.Column<decimal>(type: "numeric(14,6)", precision: 14, scale: 6, nullable: true),
                    verfahren = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    kunden_sachnummer = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    bemerkung = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    staffelmengen = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    hauptmenge = table.Column<int>(type: "integer", nullable: true),
                    preiseinheit = table.Column<int>(type: "integer", nullable: true),
                    schema_kennung = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    schema_version = table.Column<int>(type: "integer", nullable: true),
                    wunschtermin = table.Column<DateOnly>(type: "date", nullable: true),
                    lieferzeit_at = table.Column<int>(type: "integer", nullable: true),
                    stand = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    rueckfrage_offen = table.Column<bool>(type: "boolean", nullable: false),
                    rueckfragegrund = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    rueckfrage = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    rueckfrage_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    rueckfrage_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    rueckfrage_von_id = table.Column<Guid>(type: "uuid", nullable: true),
                    antwort = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    antwort_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    antwort_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    antwort_neu = table.Column<bool>(type: "boolean", nullable: false),
                    ablehnungsgrund = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    ablehnungstext = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    bearbeiter_id = table.Column<Guid>(type: "uuid", nullable: true),
                    bearbeiter = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    kalkulation = table.Column<int>(type: "integer", nullable: true),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_anfrageposition", x => x.id);
                    table.ForeignKey(
                        name: "fk_anfrageposition_anfrage_anfrage_id",
                        column: x => x.anfrage_id,
                        principalSchema: "kalkulation",
                        principalTable: "anfrage",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_anfrage_mandant_nummer",
                schema: "kalkulation",
                table: "anfrage",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_anfrage_mandant_nummer_nummer",
                schema: "kalkulation",
                table: "anfrage",
                columns: new[] { "mandant_nummer", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_anfrage_mandant_nummer_status_angebotsfrist",
                schema: "kalkulation",
                table: "anfrage",
                columns: new[] { "mandant_nummer", "status", "angebotsfrist" });

            migrationBuilder.CreateIndex(
                name: "ix_anfrage_suche",
                schema: "kalkulation",
                table: "anfrage",
                column: "suche")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_anfrageposition_anfrage_id_artikel_zeichnungsindex",
                schema: "kalkulation",
                table: "anfrageposition",
                columns: new[] { "anfrage_id", "artikel", "zeichnungsindex" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_anfrageposition_anfrage_id_position",
                schema: "kalkulation",
                table: "anfrageposition",
                columns: new[] { "anfrage_id", "position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_anfrageposition_mandant_nummer",
                schema: "kalkulation",
                table: "anfrageposition",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_anfrageposition_mandant_nummer_anfrage",
                schema: "kalkulation",
                table: "anfrageposition",
                columns: new[] { "mandant_nummer", "anfrage" });

            migrationBuilder.CreateIndex(
                name: "ix_anfrageposition_mandant_nummer_artikel",
                schema: "kalkulation",
                table: "anfrageposition",
                columns: new[] { "mandant_nummer", "artikel" });

            migrationBuilder.CreateIndex(
                name: "ix_anfrageposition_mandant_nummer_kalkulation",
                schema: "kalkulation",
                table: "anfrageposition",
                columns: new[] { "mandant_nummer", "kalkulation" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "anfrageposition",
                schema: "kalkulation");

            migrationBuilder.DropTable(
                name: "anfrage",
                schema: "kalkulation");
        }
    }
}
