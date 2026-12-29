using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Werkzeuge.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "werkzeuge");

            migrationBuilder.CreateTable(
                name: "aenderung",
                schema: "werkzeuge",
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
                schema: "werkzeuge",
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
                schema: "werkzeuge",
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
                schema: "werkzeuge",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    verbrauch_tage = table.Column<int>(type: "integer", nullable: false),
                    lieferzeit_tage = table.Column<int>(type: "integer", nullable: false),
                    sicherheit_tage = table.Column<int>(type: "integer", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_einstellung", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "komplettwerkzeug",
                schema: "werkzeuge",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    nummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    klasse = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    laenge_mm = table.Column<decimal>(type: "numeric(9,3)", precision: 9, scale: 3, nullable: true),
                    laenge_toleranz_mm = table.Column<decimal>(type: "numeric(9,3)", precision: 9, scale: 3, nullable: true),
                    durchmesser_mm = table.Column<decimal>(type: "numeric(9,3)", precision: 9, scale: 3, nullable: true),
                    durchmesser_toleranz_mm = table.Column<decimal>(type: "numeric(9,3)", precision: 9, scale: 3, nullable: true),
                    auskraglaenge_mm = table.Column<decimal>(type: "numeric(9,3)", precision: 9, scale: 3, nullable: true),
                    auskraglaenge_toleranz_mm = table.Column<decimal>(type: "numeric(9,3)", precision: 9, scale: 3, nullable: true),
                    schneiden = table.Column<int>(type: "integer", nullable: true),
                    standgroesse = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    aufnahme = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    bemerkung = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    gesperrt = table.Column<bool>(type: "boolean", nullable: false),
                    erstellt_von = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    suche = table.Column<string>(type: "text", nullable: false, computedColumnSql: "lower(translate(coalesce(nummer, '') || E'\\n' || coalesce(bezeichnung, '') || E'\\n' || coalesce(aufnahme, '') || E'\\n' || coalesce(bemerkung, ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_komplettwerkzeug", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "komponente",
                schema: "werkzeuge",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    nummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    klasse = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    schneidstoff = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    schneiden = table.Column<int>(type: "integer", nullable: true),
                    hersteller = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    bestellnummer = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    lieferant = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    partner = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    preis_euro = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true),
                    packung = table.Column<int>(type: "integer", nullable: false),
                    standgroesse = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    standgroesse_nach_schliff = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    hoechste_nachschliffe = table.Column<int>(type: "integer", nullable: true),
                    meldebestand = table.Column<int>(type: "integer", nullable: true),
                    hoechstbestand = table.Column<int>(type: "integer", nullable: true),
                    bestellmenge = table.Column<int>(type: "integer", nullable: true),
                    lieferzeit_tage = table.Column<int>(type: "integer", nullable: true),
                    bemerkung = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    gesperrt = table.Column<bool>(type: "boolean", nullable: false),
                    bestellt = table.Column<int>(type: "integer", nullable: false),
                    bestellt_am = table.Column<DateOnly>(type: "date", nullable: true),
                    bestellt_von = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    bestand_neu = table.Column<int>(type: "integer", nullable: false),
                    kurztext = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    erstellt_von = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    suche = table.Column<string>(type: "text", nullable: false, computedColumnSql: "lower(translate(coalesce(nummer, '') || E'\\n' || coalesce(bezeichnung, '') || E'\\n' || coalesce(hersteller, '') || E'\\n' || coalesce(bestellnummer, '') || E'\\n' || coalesce(schneidstoff, '') || E'\\n' || coalesce(kurztext, ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))", stored: true),
                    bestellkennung = table.Column<string>(type: "text", nullable: true, computedColumnSql: "lower(bestellnummer || E'\\n' || coalesce(hersteller, ''))", stored: true),
                    suche_einkauf = table.Column<string>(type: "text", nullable: false, computedColumnSql: "lower(translate(coalesce(nummer, '') || E'\\n' || coalesce(bezeichnung, '') || E'\\n' || coalesce(hersteller, '') || E'\\n' || coalesce(bestellnummer, '') || E'\\n' || coalesce(schneidstoff, '') || E'\\n' || coalesce(lieferant, '') || E'\\n' || coalesce(kurztext, ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_komponente", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lagerort",
                schema: "werkzeuge",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    eltern_id = table.Column<Guid>(type: "uuid", nullable: true),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    pfad = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    arbeitsplatz = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    gesperrt = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lagerort", x => x.id);
                    table.ForeignKey(
                        name: "fk_lagerort_lagerort_eltern_id",
                        column: x => x.eltern_id,
                        principalSchema: "werkzeuge",
                        principalTable: "lagerort",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "werkzeugklasse",
                schema: "werkzeuge",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    schluessel = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    standgroessenart = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    standgroesse = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    merkmale = table.Column<string>(type: "jsonb", nullable: false),
                    gesperrt = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_werkzeugklasse", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "werkzeugliste",
                schema: "werkzeuge",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    nummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    arbeitsplatz = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    programm = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    programmschluessel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    gesperrt = table.Column<bool>(type: "boolean", nullable: false),
                    erstellt_von = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    suche = table.Column<string>(type: "text", nullable: false, computedColumnSql: "lower(translate(coalesce(nummer, '') || E'\\n' || coalesce(arbeitsplatz, '') || E'\\n' || coalesce(programm, ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_werkzeugliste", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "passende_maschine",
                schema: "werkzeuge",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    komplettwerkzeug_id = table.Column<Guid>(type: "uuid", nullable: false),
                    arbeitsplatz = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_passende_maschine", x => x.id);
                    table.ForeignKey(
                        name: "fk_passende_maschine_komplettwerkzeug_komplettwerkzeug_id",
                        column: x => x.komplettwerkzeug_id,
                        principalSchema: "werkzeuge",
                        principalTable: "komplettwerkzeug",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "schnittwert",
                schema: "werkzeuge",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    komplettwerkzeug_id = table.Column<Guid>(type: "uuid", nullable: false),
                    gruppe = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    vc = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: true),
                    vorschub = table.Column<decimal>(type: "numeric(8,4)", precision: 8, scale: 4, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_schnittwert", x => x.id);
                    table.ForeignKey(
                        name: "fk_schnittwert_komplettwerkzeug_komplettwerkzeug_id",
                        column: x => x.komplettwerkzeug_id,
                        principalSchema: "werkzeuge",
                        principalTable: "komplettwerkzeug",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "merkmal",
                schema: "werkzeuge",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    komponente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kuerzel = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    zahl = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: true),
                    text = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_merkmal", x => x.id);
                    table.ForeignKey(
                        name: "fk_merkmal_komponente_komponente_id",
                        column: x => x.komponente_id,
                        principalSchema: "werkzeuge",
                        principalTable: "komponente",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "stuecklistenzeile",
                schema: "werkzeuge",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    komplettwerkzeug_id = table.Column<Guid>(type: "uuid", nullable: false),
                    komponente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    komponente = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    menge = table.Column<int>(type: "integer", nullable: false),
                    reihenfolge = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stuecklistenzeile", x => x.id);
                    table.ForeignKey(
                        name: "fk_stuecklistenzeile_komplettwerkzeug_komplettwerkzeug_id",
                        column: x => x.komplettwerkzeug_id,
                        principalSchema: "werkzeuge",
                        principalTable: "komplettwerkzeug",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_stuecklistenzeile_komponente_komponente_id",
                        column: x => x.komponente_id,
                        principalSchema: "werkzeuge",
                        principalTable: "komponente",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "bestand",
                schema: "werkzeuge",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    komponente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lagerort_id = table.Column<Guid>(type: "uuid", nullable: false),
                    zustand = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    menge = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_bestand", x => x.id);
                    table.CheckConstraint("ck_bestand_menge", "menge > 0");
                    table.ForeignKey(
                        name: "fk_bestand_komponente_komponente_id",
                        column: x => x.komponente_id,
                        principalSchema: "werkzeuge",
                        principalTable: "komponente",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_bestand_lagerort_lagerort_id",
                        column: x => x.lagerort_id,
                        principalSchema: "werkzeuge",
                        principalTable: "lagerort",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "buchung",
                schema: "werkzeuge",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    komponente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    schluessel = table.Column<Guid>(type: "uuid", nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    menge = table.Column<int>(type: "integer", nullable: false),
                    von_lagerort_id = table.Column<Guid>(type: "uuid", nullable: true),
                    von_zustand = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    nach_lagerort_id = table.Column<Guid>(type: "uuid", nullable: true),
                    nach_zustand = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    verbrauch = table.Column<int>(type: "integer", nullable: false),
                    von_bestellung = table.Column<int>(type: "integer", nullable: false),
                    bemerkung = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    bezug_modul = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    bezug_objektart = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    bezug_schluessel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    storno_zu_id = table.Column<Guid>(type: "uuid", nullable: true),
                    zeit = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tag = table.Column<DateOnly>(type: "date", nullable: false),
                    von = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_buchung", x => x.id);
                    table.ForeignKey(
                        name: "fk_buchung_buchung_storno_zu_id",
                        column: x => x.storno_zu_id,
                        principalSchema: "werkzeuge",
                        principalTable: "buchung",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_buchung_komponente_komponente_id",
                        column: x => x.komponente_id,
                        principalSchema: "werkzeuge",
                        principalTable: "komponente",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_buchung_lagerort_nach_lagerort_id",
                        column: x => x.nach_lagerort_id,
                        principalSchema: "werkzeuge",
                        principalTable: "lagerort",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_buchung_lagerort_von_lagerort_id",
                        column: x => x.von_lagerort_id,
                        principalSchema: "werkzeuge",
                        principalTable: "lagerort",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "werkzeuglistenversion",
                schema: "werkzeuge",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    werkzeugliste_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    versionsnummer = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    artikel = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    artikel_index = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    arbeitsgang = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    freigegeben_von = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    freigegeben_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    erstellt_von = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    suche = table.Column<string>(type: "text", nullable: false, computedColumnSql: "lower(translate(coalesce(bezeichnung, '') || E'\\n' || coalesce(artikel, ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_werkzeuglistenversion", x => x.id);
                    table.ForeignKey(
                        name: "fk_werkzeuglistenversion_werkzeugliste_werkzeugliste_id",
                        column: x => x.werkzeugliste_id,
                        principalSchema: "werkzeuge",
                        principalTable: "werkzeugliste",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "werkzeuglistenzeile",
                schema: "werkzeuge",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    listenversion_id = table.Column<Guid>(type: "uuid", nullable: false),
                    zeile = table.Column<int>(type: "integer", nullable: false),
                    platz = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    komplettwerkzeug_id = table.Column<Guid>(type: "uuid", nullable: true),
                    komplettwerkzeug = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    betriebsmittel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    eingriff_je_teil = table.Column<decimal>(type: "numeric(10,3)", precision: 10, scale: 3, nullable: true),
                    bemerkung = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_werkzeuglistenzeile", x => x.id);
                    table.CheckConstraint("ck_werkzeuglistenzeile_eines", "(komplettwerkzeug IS NULL) <> (betriebsmittel IS NULL)");
                    table.ForeignKey(
                        name: "fk_werkzeuglistenzeile_komplettwerkzeug_komplettwerkzeug_id",
                        column: x => x.komplettwerkzeug_id,
                        principalSchema: "werkzeuge",
                        principalTable: "komplettwerkzeug",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_werkzeuglistenzeile_werkzeuglistenversion_listenversion_id",
                        column: x => x.listenversion_id,
                        principalSchema: "werkzeuge",
                        principalTable: "werkzeuglistenversion",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_aenderung_mandant_nummer_objektart_objektschluessel",
                schema: "werkzeuge",
                table: "aenderung",
                columns: new[] { "mandant_nummer", "objektart", "objektschluessel" });

            migrationBuilder.CreateIndex(
                name: "ix_aenderung_zeit",
                schema: "werkzeuge",
                table: "aenderung",
                column: "zeit");

            migrationBuilder.CreateIndex(
                name: "ix_ausgang_naechster_versuch",
                schema: "werkzeuge",
                table: "ausgang",
                column: "naechster_versuch",
                filter: "zugestellt_am IS NULL AND NOT tot");

            migrationBuilder.CreateIndex(
                name: "ix_ausgang_zugestellt_am",
                schema: "werkzeuge",
                table: "ausgang",
                column: "zugestellt_am");

            migrationBuilder.CreateIndex(
                name: "ix_bestand_komponente_id_lagerort_id_zustand",
                schema: "werkzeuge",
                table: "bestand",
                columns: new[] { "komponente_id", "lagerort_id", "zustand" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_bestand_lagerort_id",
                schema: "werkzeuge",
                table: "bestand",
                column: "lagerort_id");

            migrationBuilder.CreateIndex(
                name: "ix_bestand_mandant_nummer",
                schema: "werkzeuge",
                table: "bestand",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_buchung_komponente_id_zeit",
                schema: "werkzeuge",
                table: "buchung",
                columns: new[] { "komponente_id", "zeit" });

            migrationBuilder.CreateIndex(
                name: "ix_buchung_mandant_nummer",
                schema: "werkzeuge",
                table: "buchung",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_buchung_nach_lagerort_id",
                schema: "werkzeuge",
                table: "buchung",
                column: "nach_lagerort_id");

            migrationBuilder.CreateIndex(
                name: "ix_buchung_schluessel",
                schema: "werkzeuge",
                table: "buchung",
                columns: new[] { "mandant_nummer", "schluessel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_buchung_storno_zu_id",
                schema: "werkzeuge",
                table: "buchung",
                column: "storno_zu_id",
                unique: true,
                filter: "storno_zu_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_buchung_von_lagerort_id",
                schema: "werkzeuge",
                table: "buchung",
                column: "von_lagerort_id");

            migrationBuilder.CreateIndex(
                name: "ix_eingang_zeit",
                schema: "werkzeuge",
                table: "eingang",
                column: "zeit");

            migrationBuilder.CreateIndex(
                name: "ix_einstellung_mandant_nummer",
                schema: "werkzeuge",
                table: "einstellung",
                column: "mandant_nummer",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_komplettwerkzeug_mandant_nummer",
                schema: "werkzeuge",
                table: "komplettwerkzeug",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_komplettwerkzeug_mandant_nummer_nummer",
                schema: "werkzeuge",
                table: "komplettwerkzeug",
                columns: new[] { "mandant_nummer", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_komplettwerkzeug_suche",
                schema: "werkzeuge",
                table: "komplettwerkzeug",
                column: "suche")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_komponente_bestellkennung",
                schema: "werkzeuge",
                table: "komponente",
                columns: new[] { "mandant_nummer", "bestellkennung" },
                unique: true,
                filter: "bestellkennung IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_komponente_klasse",
                schema: "werkzeuge",
                table: "komponente",
                columns: new[] { "mandant_nummer", "klasse" });

            migrationBuilder.CreateIndex(
                name: "ix_komponente_mandant_nummer_nummer",
                schema: "werkzeuge",
                table: "komponente",
                columns: new[] { "mandant_nummer", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_komponente_melden",
                schema: "werkzeuge",
                table: "komponente",
                column: "mandant_nummer",
                filter: "NOT gesperrt AND meldebestand IS NOT NULL AND bestand_neu + bestellt <= meldebestand");

            migrationBuilder.CreateIndex(
                name: "ix_komponente_partner",
                schema: "werkzeuge",
                table: "komponente",
                columns: new[] { "mandant_nummer", "partner" },
                filter: "partner IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_komponente_suche",
                schema: "werkzeuge",
                table: "komponente",
                column: "suche")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_komponente_suche_einkauf",
                schema: "werkzeuge",
                table: "komponente",
                column: "suche_einkauf")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_lagerort_eltern_id",
                schema: "werkzeuge",
                table: "lagerort",
                column: "eltern_id");

            migrationBuilder.CreateIndex(
                name: "ix_lagerort_mandant_nummer",
                schema: "werkzeuge",
                table: "lagerort",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_lagerort_pfad",
                schema: "werkzeuge",
                table: "lagerort",
                columns: new[] { "mandant_nummer", "pfad" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_merkmal_komponente_id_kuerzel",
                schema: "werkzeuge",
                table: "merkmal",
                columns: new[] { "komponente_id", "kuerzel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_merkmal_mandant_nummer",
                schema: "werkzeuge",
                table: "merkmal",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_merkmal_zahl",
                schema: "werkzeuge",
                table: "merkmal",
                columns: new[] { "mandant_nummer", "kuerzel", "zahl" },
                filter: "zahl IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_passende_maschine_arbeitsplatz",
                schema: "werkzeuge",
                table: "passende_maschine",
                columns: new[] { "mandant_nummer", "arbeitsplatz" });

            migrationBuilder.CreateIndex(
                name: "ix_passende_maschine_komplettwerkzeug_id_arbeitsplatz",
                schema: "werkzeuge",
                table: "passende_maschine",
                columns: new[] { "komplettwerkzeug_id", "arbeitsplatz" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_passende_maschine_mandant_nummer",
                schema: "werkzeuge",
                table: "passende_maschine",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_schnittwert_komplettwerkzeug_id_gruppe",
                schema: "werkzeuge",
                table: "schnittwert",
                columns: new[] { "komplettwerkzeug_id", "gruppe" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_schnittwert_mandant_nummer",
                schema: "werkzeuge",
                table: "schnittwert",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_stuecklistenzeile_komplettwerkzeug_id_komponente_id",
                schema: "werkzeuge",
                table: "stuecklistenzeile",
                columns: new[] { "komplettwerkzeug_id", "komponente_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_stuecklistenzeile_komponente_id",
                schema: "werkzeuge",
                table: "stuecklistenzeile",
                column: "komponente_id");

            migrationBuilder.CreateIndex(
                name: "ix_stuecklistenzeile_mandant_nummer",
                schema: "werkzeuge",
                table: "stuecklistenzeile",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_werkzeugklasse_mandant_nummer",
                schema: "werkzeuge",
                table: "werkzeugklasse",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_werkzeugklasse_mandant_nummer_schluessel",
                schema: "werkzeuge",
                table: "werkzeugklasse",
                columns: new[] { "mandant_nummer", "schluessel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_werkzeugliste_mandant_nummer",
                schema: "werkzeuge",
                table: "werkzeugliste",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_werkzeugliste_mandant_nummer_nummer",
                schema: "werkzeuge",
                table: "werkzeugliste",
                columns: new[] { "mandant_nummer", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_werkzeugliste_programm",
                schema: "werkzeuge",
                table: "werkzeugliste",
                columns: new[] { "mandant_nummer", "arbeitsplatz", "programmschluessel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_werkzeugliste_suche",
                schema: "werkzeuge",
                table: "werkzeugliste",
                column: "suche")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_werkzeuglistenversion_artikel",
                schema: "werkzeuge",
                table: "werkzeuglistenversion",
                columns: new[] { "mandant_nummer", "artikel" },
                filter: "artikel IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_werkzeuglistenversion_in_arbeit",
                schema: "werkzeuge",
                table: "werkzeuglistenversion",
                column: "werkzeugliste_id",
                unique: true,
                filter: "status = 'InArbeit'");

            migrationBuilder.CreateIndex(
                name: "ix_werkzeuglistenversion_mandant_nummer",
                schema: "werkzeuge",
                table: "werkzeuglistenversion",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_werkzeuglistenversion_suche",
                schema: "werkzeuge",
                table: "werkzeuglistenversion",
                column: "suche")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_werkzeuglistenversion_werkzeugliste_id_versionsnummer",
                schema: "werkzeuge",
                table: "werkzeuglistenversion",
                columns: new[] { "werkzeugliste_id", "versionsnummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_werkzeuglistenzeile_komplettwerkzeug_id",
                schema: "werkzeuge",
                table: "werkzeuglistenzeile",
                column: "komplettwerkzeug_id");

            migrationBuilder.CreateIndex(
                name: "ix_werkzeuglistenzeile_listenversion_id_zeile",
                schema: "werkzeuge",
                table: "werkzeuglistenzeile",
                columns: new[] { "listenversion_id", "zeile" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_werkzeuglistenzeile_mandant_nummer",
                schema: "werkzeuge",
                table: "werkzeuglistenzeile",
                column: "mandant_nummer");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "aenderung",
                schema: "werkzeuge");

            migrationBuilder.DropTable(
                name: "ausgang",
                schema: "werkzeuge");

            migrationBuilder.DropTable(
                name: "bestand",
                schema: "werkzeuge");

            migrationBuilder.DropTable(
                name: "buchung",
                schema: "werkzeuge");

            migrationBuilder.DropTable(
                name: "eingang",
                schema: "werkzeuge");

            migrationBuilder.DropTable(
                name: "einstellung",
                schema: "werkzeuge");

            migrationBuilder.DropTable(
                name: "merkmal",
                schema: "werkzeuge");

            migrationBuilder.DropTable(
                name: "passende_maschine",
                schema: "werkzeuge");

            migrationBuilder.DropTable(
                name: "schnittwert",
                schema: "werkzeuge");

            migrationBuilder.DropTable(
                name: "stuecklistenzeile",
                schema: "werkzeuge");

            migrationBuilder.DropTable(
                name: "werkzeugklasse",
                schema: "werkzeuge");

            migrationBuilder.DropTable(
                name: "werkzeuglistenzeile",
                schema: "werkzeuge");

            migrationBuilder.DropTable(
                name: "lagerort",
                schema: "werkzeuge");

            migrationBuilder.DropTable(
                name: "komponente",
                schema: "werkzeuge");

            migrationBuilder.DropTable(
                name: "komplettwerkzeug",
                schema: "werkzeuge");

            migrationBuilder.DropTable(
                name: "werkzeuglistenversion",
                schema: "werkzeuge");

            migrationBuilder.DropTable(
                name: "werkzeugliste",
                schema: "werkzeuge");
        }
    }
}
