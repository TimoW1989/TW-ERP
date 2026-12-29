using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Pruefmittel.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "pruefmittel");

            migrationBuilder.CreateTable(
                name: "aenderung",
                schema: "pruefmittel",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    zeit = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    benutzer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    benutzer_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    objektart = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    objektschluessel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    aktion = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    aenderungen = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_aenderung", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "ausgang",
                schema: "pruefmittel",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    art = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    zeit = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ausloeser = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    daten = table.Column<string>(type: "jsonb", nullable: false),
                    zugestellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    versuche = table.Column<int>(type: "integer", nullable: false),
                    naechster_versuch = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    fehler = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    tot = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ausgang", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "eingang",
                schema: "pruefmittel",
                columns: table => new
                {
                    ereignis_id = table.Column<Guid>(type: "uuid", nullable: false),
                    behandler = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    zeit = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_eingang", x => new { x.ereignis_id, x.behandler });
                });

            migrationBuilder.CreateTable(
                name: "einstellung",
                schema: "pruefmittel",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    vorlauf_tage = table.Column<int>(type: "integer", nullable: false),
                    uebersteuern_tage = table.Column<int>(type: "integer", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_einstellung", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "pruefmittel",
                schema: "pruefmittel",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    nummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    typ = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    klasse = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    sperrtext = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    hersteller = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    modell = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    seriennummer = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    messbereich_von = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    messbereich_bis = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    einheit = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    aufloesung = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    fehlergrenze_fest = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    fehlergrenze_je_laenge = table.Column<decimal>(type: "numeric(18,9)", precision: 18, scale: 9, nullable: true),
                    einschraenkung = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    arbeitsplatz = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    standort = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    eigentum = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    kunde = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    mitarbeiter = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    partner = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    partner_lauf = table.Column<Guid>(type: "uuid", nullable: true),
                    fremdkennzeichnung = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    angeschafft_am = table.Column<DateOnly>(type: "date", nullable: true),
                    anschaffungswert_euro = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true),
                    bemerkung = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    weg = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    intervall_monate = table.Column<int>(type: "integer", nullable: true),
                    labor = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    faellig_am = table.Column<DateOnly>(type: "date", nullable: true),
                    uebernommene_frist = table.Column<DateOnly>(type: "date", nullable: true),
                    umgezogen = table.Column<bool>(type: "boolean", nullable: false),
                    uebersteuert_bis = table.Column<DateOnly>(type: "date", nullable: true),
                    uebersteuert_seit = table.Column<DateOnly>(type: "date", nullable: true),
                    uebersteuert_grund = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    uebersteuert_von = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    erstellt_von = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    suche = table.Column<string>(type: "text", nullable: false, computedColumnSql: "lower(translate(coalesce(nummer, '') || E'\\n' || coalesce(bezeichnung, '') || E'\\n' || coalesce(seriennummer, '') || E'\\n' || coalesce(hersteller, '') || E'\\n' || coalesce(modell, '') || E'\\n' || coalesce(arbeitsplatz, '') || E'\\n' || coalesce(standort, ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pruefmittel", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "pruefmitteltyp",
                schema: "pruefmittel",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    schluessel = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    messgroesse = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    klasse = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    weg = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    intervall_monate = table.Column<int>(type: "integer", nullable: true),
                    einheit = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    messbereich_von = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    messbereich_bis = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    aufloesung = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    fehlergrenze_fest = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    fehlergrenze_je_laenge = table.Column<decimal>(type: "numeric(18,9)", precision: 18, scale: 9, nullable: true),
                    vor_einsatz = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    richtlinie = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    gesperrt = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pruefmitteltyp", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "kalibriervorgang",
                schema: "pruefmittel",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    pruefmittel_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    weg = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    datum = table.Column<DateOnly>(type: "date", nullable: false),
                    pruefer = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    zeugnisnummer = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    vorgefunden = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    hinterlassen = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    groesste_abweichung = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    einheit = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    fehlergrenze = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    rueckwirkung = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    kosten_euro = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true),
                    bemerkung = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    naechste_faelligkeit = table.Column<DateOnly>(type: "date", nullable: true),
                    erfasst_von = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    erfasst_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    abgeschlossen_von = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    abgeschlossen_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    stornogrund = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    storniert_von = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    storniert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kalibriervorgang", x => x.id);
                    table.ForeignKey(
                        name: "fk_kalibriervorgang_pruefmittel_pruefmittel_id",
                        column: x => x.pruefmittel_id,
                        principalSchema: "pruefmittel",
                        principalTable: "pruefmittel",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "meldung",
                schema: "pruefmittel",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    pruefmittel_id = table.Column<Guid>(type: "uuid", nullable: false),
                    grund = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    text = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    bezug = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    tag = table.Column<DateOnly>(type: "date", nullable: false),
                    zeit = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    von = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    erledigt_durch = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    freigegeben_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_meldung", x => x.id);
                    table.ForeignKey(
                        name: "fk_meldung_pruefmittel_pruefmittel_id",
                        column: x => x.pruefmittel_id,
                        principalSchema: "pruefmittel",
                        principalTable: "pruefmittel",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_aenderung_mandant_nummer_objektart_objektschluessel",
                schema: "pruefmittel",
                table: "aenderung",
                columns: new[] { "mandant_nummer", "objektart", "objektschluessel" });

            migrationBuilder.CreateIndex(
                name: "ix_aenderung_zeit",
                schema: "pruefmittel",
                table: "aenderung",
                column: "zeit");

            migrationBuilder.CreateIndex(
                name: "ix_ausgang_naechster_versuch",
                schema: "pruefmittel",
                table: "ausgang",
                column: "naechster_versuch",
                filter: "zugestellt_am IS NULL AND NOT tot");

            migrationBuilder.CreateIndex(
                name: "ix_ausgang_zugestellt_am",
                schema: "pruefmittel",
                table: "ausgang",
                column: "zugestellt_am");

            migrationBuilder.CreateIndex(
                name: "ix_eingang_zeit",
                schema: "pruefmittel",
                table: "eingang",
                column: "zeit");

            migrationBuilder.CreateIndex(
                name: "ix_einstellung_mandant_nummer",
                schema: "pruefmittel",
                table: "einstellung",
                column: "mandant_nummer",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_kalibriervorgang_erfasst",
                schema: "pruefmittel",
                table: "kalibriervorgang",
                column: "mandant_nummer",
                filter: "status = 'Erfasst'");

            migrationBuilder.CreateIndex(
                name: "ix_kalibriervorgang_mandant_nummer_nummer",
                schema: "pruefmittel",
                table: "kalibriervorgang",
                columns: new[] { "mandant_nummer", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_kalibriervorgang_pruefmittel_id",
                schema: "pruefmittel",
                table: "kalibriervorgang",
                column: "pruefmittel_id");

            migrationBuilder.CreateIndex(
                name: "ix_meldung_mandant_nummer",
                schema: "pruefmittel",
                table: "meldung",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_meldung_pruefmittel_id",
                schema: "pruefmittel",
                table: "meldung",
                column: "pruefmittel_id");

            migrationBuilder.CreateIndex(
                name: "ix_meldung_pruefmittel_id_bezug",
                schema: "pruefmittel",
                table: "meldung",
                columns: new[] { "pruefmittel_id", "bezug" },
                unique: true,
                filter: "bezug IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_pruefmittel_arbeitsplatz",
                schema: "pruefmittel",
                table: "pruefmittel",
                columns: new[] { "mandant_nummer", "arbeitsplatz" },
                filter: "arbeitsplatz IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_pruefmittel_faellig",
                schema: "pruefmittel",
                table: "pruefmittel",
                columns: new[] { "mandant_nummer", "faellig_am" },
                filter: "status <> 'Ausgemustert'");

            migrationBuilder.CreateIndex(
                name: "ix_pruefmittel_mandant_nummer",
                schema: "pruefmittel",
                table: "pruefmittel",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_pruefmittel_mandant_nummer_nummer",
                schema: "pruefmittel",
                table: "pruefmittel",
                columns: new[] { "mandant_nummer", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_pruefmittel_partner",
                schema: "pruefmittel",
                table: "pruefmittel",
                columns: new[] { "mandant_nummer", "partner" },
                filter: "partner IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_pruefmittel_status",
                schema: "pruefmittel",
                table: "pruefmittel",
                columns: new[] { "mandant_nummer", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_pruefmittel_suche",
                schema: "pruefmittel",
                table: "pruefmittel",
                column: "suche")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_pruefmitteltyp_mandant_nummer",
                schema: "pruefmittel",
                table: "pruefmitteltyp",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_pruefmitteltyp_mandant_nummer_schluessel",
                schema: "pruefmittel",
                table: "pruefmitteltyp",
                columns: new[] { "mandant_nummer", "schluessel" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "aenderung",
                schema: "pruefmittel");

            migrationBuilder.DropTable(
                name: "ausgang",
                schema: "pruefmittel");

            migrationBuilder.DropTable(
                name: "eingang",
                schema: "pruefmittel");

            migrationBuilder.DropTable(
                name: "einstellung",
                schema: "pruefmittel");

            migrationBuilder.DropTable(
                name: "kalibriervorgang",
                schema: "pruefmittel");

            migrationBuilder.DropTable(
                name: "meldung",
                schema: "pruefmittel");

            migrationBuilder.DropTable(
                name: "pruefmitteltyp",
                schema: "pruefmittel");

            migrationBuilder.DropTable(
                name: "pruefmittel",
                schema: "pruefmittel");
        }
    }
}
