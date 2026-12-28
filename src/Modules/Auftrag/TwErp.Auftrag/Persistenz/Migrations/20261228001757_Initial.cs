using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Auftrag.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "auftrag");

            migrationBuilder.CreateTable(
                name: "aenderung",
                schema: "auftrag",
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
                name: "auftrag",
                schema: "auftrag",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    nummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    rahmen = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    rahmenposition = table.Column<int>(type: "integer", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    partner = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    kunde = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    angebot = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    angebotsversion = table.Column<int>(type: "integer", nullable: true),
                    angebot_id = table.Column<Guid>(type: "uuid", nullable: true),
                    bestellart = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bestellnummer = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    bestellschluessel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    doppelgrund = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    bestelldatum = table.Column<DateOnly>(type: "date", nullable: false),
                    eingang = table.Column<DateOnly>(type: "date", nullable: false),
                    zuschlagstag = table.Column<DateOnly>(type: "date", nullable: false),
                    besteller = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    bestelldokument = table.Column<Guid>(type: "uuid", nullable: true),
                    bestelldokumentversion = table.Column<int>(type: "integer", nullable: true),
                    betreuer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    betreuer = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    betreuer_telefon = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    betreuer_e_mail = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    sprache = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    waehrung = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    rechnungsanschrift = table.Column<string>(type: "character varying(807)", maxLength: 807, nullable: false),
                    lieferanschrift = table.Column<string>(type: "character varying(807)", maxLength: 807, nullable: true),
                    ansprechpartner = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ansprechpartner_e_mail = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    zahlungsbedingung = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    zahlungsvorgabe = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    lieferbedingung = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    steuerfall = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    kopftext = table.Column<string>(type: "character varying(6000)", maxLength: 6000, nullable: true),
                    kopftext_eigen = table.Column<bool>(type: "boolean", nullable: false),
                    fusstext = table.Column<string>(type: "character varying(6000)", maxLength: 6000, nullable: true),
                    fusstext_eigen = table.Column<bool>(type: "boolean", nullable: false),
                    laufzeit_von = table.Column<DateOnly>(type: "date", nullable: true),
                    laufzeit_bis = table.Column<DateOnly>(type: "date", nullable: true),
                    halt = table.Column<bool>(type: "boolean", nullable: false),
                    haltgrund = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    steuersatz = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    warenwert = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    netto = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    steuer = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    endbetrag = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    zuschlaege = table.Column<string>(type: "jsonb", nullable: true),
                    freigabepflichtig = table.Column<bool>(type: "boolean", nullable: false),
                    preisbearbeiter = table.Column<string[]>(type: "text[]", nullable: false),
                    freigabe_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    freigabe_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    freigabestand = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    erstellt_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    suche = table.Column<string>(type: "text", nullable: false, computedColumnSql: "lower(translate(coalesce(nummer, '') || E'\\n' || coalesce(kunde, '') || E'\\n' || coalesce(partner, '') || E'\\n' || coalesce(bestellnummer, '') || E'\\n' || coalesce(angebot, ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))", stored: true),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_auftrag", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "ausgang",
                schema: "auftrag",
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
                schema: "auftrag",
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
                schema: "auftrag",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    lieferzeit_zuschnitt = table.Column<int>(type: "integer", nullable: true),
                    lieferzeit_artikel = table.Column<int>(type: "integer", nullable: true),
                    lieferzeit_fertigteil = table.Column<int>(type: "integer", nullable: true),
                    selbst_zuschnitt = table.Column<bool>(type: "boolean", nullable: false),
                    selbst_artikel = table.Column<bool>(type: "boolean", nullable: false),
                    endbetrag_ausweisen = table.Column<bool>(type: "boolean", nullable: false),
                    steuersatz = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_einstellung", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "aenderungsantrag",
                schema: "auftrag",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    auftrag_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nummer = table.Column<int>(type: "integer", nullable: false),
                    ausloeser = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    grund = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    werte = table.Column<string>(type: "jsonb", nullable: false),
                    fertigungsstand = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_aenderungsantrag", x => x.id);
                    table.ForeignKey(
                        name: "fk_aenderungsantrag_auftrag_auftrag_id",
                        column: x => x.auftrag_id,
                        principalSchema: "auftrag",
                        principalTable: "auftrag",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "bestaetigung",
                schema: "auftrag",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    auftrag_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nummer = table.Column<int>(type: "integer", nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    datum = table.Column<DateOnly>(type: "date", nullable: false),
                    abbild = table.Column<string>(type: "jsonb", nullable: false),
                    abweichungen = table.Column<string>(type: "jsonb", nullable: true),
                    aenderungen = table.Column<string>(type: "jsonb", nullable: true),
                    dokument = table.Column<Guid>(type: "uuid", nullable: true),
                    dokumentversion = table.Column<int>(type: "integer", nullable: true),
                    pruefsumme = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    demobeleg = table.Column<bool>(type: "boolean", nullable: false),
                    ausgegeben_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ausgegeben_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    freigabe_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    versandweg = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    versandempfaenger = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    versendet_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    versendet_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_bestaetigung", x => x.id);
                    table.ForeignKey(
                        name: "fk_bestaetigung_auftrag_auftrag_id",
                        column: x => x.auftrag_id,
                        principalSchema: "auftrag",
                        principalTable: "auftrag",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "position",
                schema: "auftrag",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    auftrag_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nummer = table.Column<int>(type: "integer", nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    angebotsposition = table.Column<int>(type: "integer", nullable: true),
                    artikel = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    artikel_index = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    zeichnungsnummer = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    kunden_sachnummer = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    bestellposition = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    bezeichnung = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    bezeichnung_en = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    menge = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    einheit = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    preis = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    preiseinheit = table.Column<int>(type: "integer", nullable: false),
                    wert = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    preisquelle = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    fundpreis = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    preisgrund = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    preisstand = table.Column<string>(type: "jsonb", nullable: true),
                    kalkulation = table.Column<int>(type: "integer", nullable: true),
                    kalkulationsversion = table.Column<int>(type: "integer", nullable: true),
                    zuschnitt = table.Column<string>(type: "jsonb", nullable: true),
                    werkstoff = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    oberflaeche = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    gewicht_kg = table.Column<decimal>(type: "numeric(14,6)", precision: 14, scale: 6, nullable: true),
                    lieferzeit_at = table.Column<int>(type: "integer", nullable: true),
                    beistellung = table.Column<bool>(type: "boolean", nullable: false),
                    materialeingang = table.Column<DateOnly>(type: "date", nullable: true),
                    zeugnis = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    bezug_id = table.Column<Guid>(type: "uuid", nullable: true),
                    eigentum_kunde = table.Column<bool>(type: "boolean", nullable: true),
                    angaben = table.Column<string>(type: "jsonb", nullable: true),
                    halt = table.Column<bool>(type: "boolean", nullable: false),
                    haltgrund = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    stornogrund = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_position", x => x.id);
                    table.ForeignKey(
                        name: "fk_position_auftrag_auftrag_id",
                        column: x => x.auftrag_id,
                        principalSchema: "auftrag",
                        principalTable: "auftrag",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "abweichung",
                schema: "auftrag",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    auftrag_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position_id = table.Column<Guid>(type: "uuid", nullable: true),
                    merkmal = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    laut_bestellung = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    unser_wert = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    entscheidung = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    grund = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_abweichung", x => x.id);
                    table.ForeignKey(
                        name: "fk_abweichung_auftrag_auftrag_id",
                        column: x => x.auftrag_id,
                        principalSchema: "auftrag",
                        principalTable: "auftrag",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_abweichung_position_position_id",
                        column: x => x.position_id,
                        principalSchema: "auftrag",
                        principalTable: "position",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "einteilung",
                schema: "auftrag",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    auftrag_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position_id = table.Column<Guid>(type: "uuid", nullable: false),
                    positionsnummer = table.Column<int>(type: "integer", nullable: false),
                    nummer = table.Column<int>(type: "integer", nullable: false),
                    menge = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    wunschtermin = table.Column<DateOnly>(type: "date", nullable: true),
                    bestaetigter_termin = table.Column<DateOnly>(type: "date", nullable: true),
                    geplanter_termin = table.Column<DateOnly>(type: "date", nullable: true),
                    zugesagt_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    zugesagt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    geliefert = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    berechnet = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    erledigt = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_einteilung", x => x.id);
                    table.ForeignKey(
                        name: "fk_einteilung_auftrag_auftrag_id",
                        column: x => x.auftrag_id,
                        principalSchema: "auftrag",
                        principalTable: "auftrag",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_einteilung_position_position_id",
                        column: x => x.position_id,
                        principalSchema: "auftrag",
                        principalTable: "position",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "klaerungspunkt",
                schema: "auftrag",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    auftrag_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position_id = table.Column<Guid>(type: "uuid", nullable: false),
                    art = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    wert = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    vermerk = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_klaerungspunkt", x => x.id);
                    table.ForeignKey(
                        name: "fk_klaerungspunkt_auftrag_auftrag_id",
                        column: x => x.auftrag_id,
                        principalSchema: "auftrag",
                        principalTable: "auftrag",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_klaerungspunkt_position_position_id",
                        column: x => x.position_id,
                        principalSchema: "auftrag",
                        principalTable: "position",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "liefermeldung",
                schema: "auftrag",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    auftrag_id = table.Column<Guid>(type: "uuid", nullable: false),
                    einteilung_id = table.Column<Guid>(type: "uuid", nullable: false),
                    menge = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    datum = table.Column<DateOnly>(type: "date", nullable: false),
                    quelle = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    beleg = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_liefermeldung", x => x.id);
                    table.ForeignKey(
                        name: "fk_liefermeldung_auftrag_auftrag_id",
                        column: x => x.auftrag_id,
                        principalSchema: "auftrag",
                        principalTable: "auftrag",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_liefermeldung_einteilung_einteilung_id",
                        column: x => x.einteilung_id,
                        principalSchema: "auftrag",
                        principalTable: "einteilung",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "terminhistorie",
                schema: "auftrag",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    auftrag_id = table.Column<Guid>(type: "uuid", nullable: false),
                    einteilung_id = table.Column<Guid>(type: "uuid", nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    alt = table.Column<DateOnly>(type: "date", nullable: true),
                    neu = table.Column<DateOnly>(type: "date", nullable: true),
                    grund = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    quelle = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_terminhistorie", x => x.id);
                    table.ForeignKey(
                        name: "fk_terminhistorie_auftrag_auftrag_id",
                        column: x => x.auftrag_id,
                        principalSchema: "auftrag",
                        principalTable: "auftrag",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_terminhistorie_einteilung_einteilung_id",
                        column: x => x.einteilung_id,
                        principalSchema: "auftrag",
                        principalTable: "einteilung",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_abweichung_auftrag_id",
                schema: "auftrag",
                table: "abweichung",
                column: "auftrag_id");

            migrationBuilder.CreateIndex(
                name: "ix_abweichung_position_id",
                schema: "auftrag",
                table: "abweichung",
                column: "position_id");

            migrationBuilder.CreateIndex(
                name: "ix_aenderung_mandant_nummer_objektart_objektschluessel",
                schema: "auftrag",
                table: "aenderung",
                columns: new[] { "mandant_nummer", "objektart", "objektschluessel" });

            migrationBuilder.CreateIndex(
                name: "ix_aenderung_zeit",
                schema: "auftrag",
                table: "aenderung",
                column: "zeit");

            migrationBuilder.CreateIndex(
                name: "ix_aenderungsantrag_auftrag_id_nummer",
                schema: "auftrag",
                table: "aenderungsantrag",
                columns: new[] { "auftrag_id", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_aenderungsantrag_offen",
                schema: "auftrag",
                table: "aenderungsantrag",
                column: "auftrag_id",
                unique: true,
                filter: "status = 'Offen'");

            migrationBuilder.CreateIndex(
                name: "ix_auftrag_angebot",
                schema: "auftrag",
                table: "auftrag",
                columns: new[] { "mandant_nummer", "angebot" },
                unique: true,
                filter: "angebot IS NOT NULL AND status <> 'Storniert'");

            migrationBuilder.CreateIndex(
                name: "ix_auftrag_mandant_nummer",
                schema: "auftrag",
                table: "auftrag",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_auftrag_mandant_nummer_nummer",
                schema: "auftrag",
                table: "auftrag",
                columns: new[] { "mandant_nummer", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_auftrag_mandant_nummer_partner_bestellschluessel",
                schema: "auftrag",
                table: "auftrag",
                columns: new[] { "mandant_nummer", "partner", "bestellschluessel" });

            migrationBuilder.CreateIndex(
                name: "ix_auftrag_mandant_nummer_rahmen",
                schema: "auftrag",
                table: "auftrag",
                columns: new[] { "mandant_nummer", "rahmen" },
                filter: "rahmen IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_auftrag_offen",
                schema: "auftrag",
                table: "auftrag",
                columns: new[] { "mandant_nummer", "betreuer_id" },
                filter: "status NOT IN ('Abgeschlossen', 'Storniert')");

            migrationBuilder.CreateIndex(
                name: "ix_auftrag_suche",
                schema: "auftrag",
                table: "auftrag",
                column: "suche")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_ausgang_naechster_versuch",
                schema: "auftrag",
                table: "ausgang",
                column: "naechster_versuch",
                filter: "zugestellt_am IS NULL AND NOT tot");

            migrationBuilder.CreateIndex(
                name: "ix_ausgang_zugestellt_am",
                schema: "auftrag",
                table: "ausgang",
                column: "zugestellt_am");

            migrationBuilder.CreateIndex(
                name: "ix_bestaetigung_auftrag_id_nummer",
                schema: "auftrag",
                table: "bestaetigung",
                columns: new[] { "auftrag_id", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_eingang_zeit",
                schema: "auftrag",
                table: "eingang",
                column: "zeit");

            migrationBuilder.CreateIndex(
                name: "ix_einstellung_mandant_nummer",
                schema: "auftrag",
                table: "einstellung",
                column: "mandant_nummer",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_einteilung_auftrag_id",
                schema: "auftrag",
                table: "einteilung",
                column: "auftrag_id");

            migrationBuilder.CreateIndex(
                name: "ix_einteilung_mandant_nummer",
                schema: "auftrag",
                table: "einteilung",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_einteilung_mandant_nummer_bestaetigter_termin",
                schema: "auftrag",
                table: "einteilung",
                columns: new[] { "mandant_nummer", "bestaetigter_termin" },
                filter: "NOT erledigt");

            migrationBuilder.CreateIndex(
                name: "ix_einteilung_position_id_nummer",
                schema: "auftrag",
                table: "einteilung",
                columns: new[] { "position_id", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_klaerungspunkt_auftrag_id",
                schema: "auftrag",
                table: "klaerungspunkt",
                column: "auftrag_id");

            migrationBuilder.CreateIndex(
                name: "ix_klaerungspunkt_position_id_art",
                schema: "auftrag",
                table: "klaerungspunkt",
                columns: new[] { "position_id", "art" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_liefermeldung_auftrag_id",
                schema: "auftrag",
                table: "liefermeldung",
                column: "auftrag_id");

            migrationBuilder.CreateIndex(
                name: "ix_liefermeldung_einteilung_id",
                schema: "auftrag",
                table: "liefermeldung",
                column: "einteilung_id");

            migrationBuilder.CreateIndex(
                name: "ix_liefermeldung_quelle_beleg_einteilung_id",
                schema: "auftrag",
                table: "liefermeldung",
                columns: new[] { "quelle", "beleg", "einteilung_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_position_auftrag_id_nummer",
                schema: "auftrag",
                table: "position",
                columns: new[] { "auftrag_id", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_position_mandant_nummer",
                schema: "auftrag",
                table: "position",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_position_mandant_nummer_artikel_artikel_index",
                schema: "auftrag",
                table: "position",
                columns: new[] { "mandant_nummer", "artikel", "artikel_index" },
                filter: "artikel IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_position_mandant_nummer_status",
                schema: "auftrag",
                table: "position",
                columns: new[] { "mandant_nummer", "status" },
                filter: "status NOT IN ('Berechnet', 'Storniert')");

            migrationBuilder.CreateIndex(
                name: "ix_terminhistorie_auftrag_id",
                schema: "auftrag",
                table: "terminhistorie",
                column: "auftrag_id");

            migrationBuilder.CreateIndex(
                name: "ix_terminhistorie_einteilung_id",
                schema: "auftrag",
                table: "terminhistorie",
                column: "einteilung_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "abweichung",
                schema: "auftrag");

            migrationBuilder.DropTable(
                name: "aenderung",
                schema: "auftrag");

            migrationBuilder.DropTable(
                name: "aenderungsantrag",
                schema: "auftrag");

            migrationBuilder.DropTable(
                name: "ausgang",
                schema: "auftrag");

            migrationBuilder.DropTable(
                name: "bestaetigung",
                schema: "auftrag");

            migrationBuilder.DropTable(
                name: "eingang",
                schema: "auftrag");

            migrationBuilder.DropTable(
                name: "einstellung",
                schema: "auftrag");

            migrationBuilder.DropTable(
                name: "klaerungspunkt",
                schema: "auftrag");

            migrationBuilder.DropTable(
                name: "liefermeldung",
                schema: "auftrag");

            migrationBuilder.DropTable(
                name: "terminhistorie",
                schema: "auftrag");

            migrationBuilder.DropTable(
                name: "einteilung",
                schema: "auftrag");

            migrationBuilder.DropTable(
                name: "position",
                schema: "auftrag");

            migrationBuilder.DropTable(
                name: "auftrag",
                schema: "auftrag");
        }
    }
}
