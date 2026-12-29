using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Fertigung.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "fertigung");

            migrationBuilder.CreateTable(
                name: "aenderung",
                schema: "fertigung",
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
                schema: "fertigung",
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
                schema: "fertigung",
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
                schema: "fertigung",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    nur_fertig = table.Column<string[]>(type: "text[]", nullable: false),
                    mit_person = table.Column<string[]>(type: "text[]", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_einstellung", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "fertigungsauftrag",
                schema: "fertigung",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    nummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    artikel = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    artikel_index = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    zeichnungsnummer = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    bezeichnung = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    werkstoff = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    masse = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    oberflaeche = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    menge = table.Column<int>(type: "integer", nullable: false),
                    einstellteile = table.Column<int>(type: "integer", nullable: false),
                    ausschuss_prozent = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: false),
                    fertigungsmenge = table.Column<int>(type: "integer", nullable: false),
                    endtermin = table.Column<DateOnly>(type: "date", nullable: true),
                    partner = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    kunde = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    bestellnummer = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    auftrag = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    auftragsposition = table.Column<int>(type: "integer", nullable: true),
                    einteilung = table.Column<int>(type: "integer", nullable: true),
                    selbsttaetig = table.Column<bool>(type: "boolean", nullable: false),
                    kalkulation = table.Column<int>(type: "integer", nullable: true),
                    kalkulationsversion = table.Column<int>(type: "integer", nullable: true),
                    beistellung = table.Column<bool>(type: "boolean", nullable: false),
                    erstmuster = table.Column<bool>(type: "boolean", nullable: false),
                    zeugnis = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    forderungen = table.Column<string>(type: "jsonb", nullable: false),
                    wunsch = table.Column<string>(type: "jsonb", nullable: true),
                    kundenstand = table.Column<string>(type: "jsonb", nullable: true),
                    bemerkung = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    kartenstand = table.Column<int>(type: "integer", nullable: false),
                    freigegeben_von = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    freigegeben_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    beendet_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    abbruchgrund = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    erstellt_von = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    suche = table.Column<string>(type: "text", nullable: false, computedColumnSql: "lower(translate(coalesce(nummer, '') || E'\\n' || coalesce(artikel, '') || E'\\n' || coalesce(zeichnungsnummer, '') || E'\\n' || coalesce(bezeichnung, '') || E'\\n' || coalesce(werkstoff, ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))", stored: true),
                    kundensuche = table.Column<string>(type: "text", nullable: false, computedColumnSql: "lower(translate(coalesce(auftrag, '') || E'\\n' || coalesce(kunde, '') || E'\\n' || coalesce(bestellnummer, ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_fertigungsauftrag", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "grund",
                schema: "fertigung",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    schluessel = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    gesperrt = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_grund", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "arbeitsgang",
                schema: "fertigung",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    fertigungsauftrag_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nummer = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    folge = table.Column<int>(type: "integer", nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    arbeitsplatz = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    gruppe = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    ruestzeit_min = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    stueckzeit_min = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    teile_je_einheit = table.Column<int>(type: "integer", nullable: false),
                    bedienanteil = table.Column<decimal>(type: "numeric(5,3)", precision: 5, scale: 3, nullable: false),
                    fremd = table.Column<bool>(type: "boolean", nullable: false),
                    lieferzeit_at = table.Column<int>(type: "integer", nullable: true),
                    kalkulationszeile = table.Column<int>(type: "integer", nullable: true),
                    programm = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    werkzeugliste = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    werkzeuglistenversion = table.Column<int>(type: "integer", nullable: true),
                    werkzeuge = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    pruefmitteltyp = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    person_erfassen = table.Column<bool>(type: "boolean", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    phase = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    laeuft_seit = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    geruestet = table.Column<bool>(type: "boolean", nullable: false),
                    gut = table.Column<int>(type: "integer", nullable: false),
                    ausschuss = table.Column<int>(type: "integer", nullable: false),
                    nacharbeit = table.Column<int>(type: "integer", nullable: false),
                    klaerung = table.Column<int>(type: "integer", nullable: false),
                    ist_ruesten_min = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    ist_fertigen_min = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    ist_ungetrennt_min = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_arbeitsgang", x => x.id);
                    table.ForeignKey(
                        name: "fk_arbeitsgang_fertigungsauftrag_fertigungsauftrag_id",
                        column: x => x.fertigungsauftrag_id,
                        principalSchema: "fertigung",
                        principalTable: "fertigungsauftrag",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "halt",
                schema: "fertigung",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    fertigungsauftrag_id = table.Column<Guid>(type: "uuid", nullable: false),
                    modul = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    objektart = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    schluessel = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    grund = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    seit = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_halt", x => x.id);
                    table.ForeignKey(
                        name: "fk_halt_fertigungsauftrag_fertigungsauftrag_id",
                        column: x => x.fertigungsauftrag_id,
                        principalSchema: "fertigung",
                        principalTable: "fertigungsauftrag",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "karte",
                schema: "fertigung",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    fertigungsauftrag_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nummer = table.Column<int>(type: "integer", nullable: false),
                    stand = table.Column<int>(type: "integer", nullable: false),
                    behaelter = table.Column<int>(type: "integer", nullable: false),
                    von = table.Column<int>(type: "integer", nullable: false),
                    gedruckt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ersetzt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_karte", x => x.id);
                    table.ForeignKey(
                        name: "fk_karte_fertigungsauftrag_fertigungsauftrag_id",
                        column: x => x.fertigungsauftrag_id,
                        principalSchema: "fertigung",
                        principalTable: "fertigungsauftrag",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "materialposition",
                schema: "fertigung",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    fertigungsauftrag_id = table.Column<Guid>(type: "uuid", nullable: false),
                    zeile = table.Column<int>(type: "integer", nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    artikel = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    artikel_index = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    werkstoff = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    masse = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    teile_je_zuschnitt = table.Column<int>(type: "integer", nullable: true),
                    kg_je_zuschnitt = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    menge_je_teil = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    einheit = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    verschnitt_prozent = table.Column<decimal>(type: "numeric(6,3)", precision: 6, scale: 3, nullable: false),
                    beigestellt = table.Column<bool>(type: "boolean", nullable: false),
                    unterteil = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_materialposition", x => x.id);
                    table.ForeignKey(
                        name: "fk_materialposition_fertigungsauftrag_fertigungsauftrag_id",
                        column: x => x.fertigungsauftrag_id,
                        principalSchema: "fertigung",
                        principalTable: "fertigungsauftrag",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "pruefpflicht",
                schema: "fertigung",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    arbeitsgang_id = table.Column<Guid>(type: "uuid", nullable: false),
                    art = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    pflicht = table.Column<bool>(type: "boolean", nullable: false),
                    herkunft = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pruefpflicht", x => x.id);
                    table.ForeignKey(
                        name: "fk_pruefpflicht_arbeitsgang_arbeitsgang_id",
                        column: x => x.arbeitsgang_id,
                        principalSchema: "fertigung",
                        principalTable: "arbeitsgang",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "rueckmeldung",
                schema: "fertigung",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    schluessel = table.Column<Guid>(type: "uuid", nullable: false),
                    fertigungsauftrag_id = table.Column<Guid>(type: "uuid", nullable: false),
                    arbeitsgang_id = table.Column<Guid>(type: "uuid", nullable: false),
                    stand = table.Column<int>(type: "integer", nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    zeit = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    quelle = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    melder = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    person = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    phase = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    zeit_von = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    dauer_min = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    grund = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    begruendung = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    bemerkung = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    sammelgang = table.Column<Guid>(type: "uuid", nullable: true),
                    karte = table.Column<int>(type: "integer", nullable: true),
                    storniert = table.Column<Guid>(type: "uuid", nullable: true),
                    vorstand = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rueckmeldung", x => x.id);
                    table.ForeignKey(
                        name: "fk_rueckmeldung_arbeitsgang_arbeitsgang_id",
                        column: x => x.arbeitsgang_id,
                        principalSchema: "fertigung",
                        principalTable: "arbeitsgang",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_rueckmeldung_fertigungsauftrag_fertigungsauftrag_id",
                        column: x => x.fertigungsauftrag_id,
                        principalSchema: "fertigung",
                        principalTable: "fertigungsauftrag",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "rueckmeldung_zeile",
                schema: "fertigung",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    rueckmeldung_id = table.Column<Guid>(type: "uuid", nullable: false),
                    topf = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    menge = table.Column<int>(type: "integer", nullable: false),
                    grund = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rueckmeldung_zeile", x => x.id);
                    table.ForeignKey(
                        name: "fk_rueckmeldung_zeile_rueckmeldung_rueckmeldung_id",
                        column: x => x.rueckmeldung_id,
                        principalSchema: "fertigung",
                        principalTable: "rueckmeldung",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_aenderung_mandant_nummer_objektart_objektschluessel",
                schema: "fertigung",
                table: "aenderung",
                columns: new[] { "mandant_nummer", "objektart", "objektschluessel" });

            migrationBuilder.CreateIndex(
                name: "ix_aenderung_zeit",
                schema: "fertigung",
                table: "aenderung",
                column: "zeit");

            migrationBuilder.CreateIndex(
                name: "ix_arbeitsgang_fertigungsauftrag_id_nummer",
                schema: "fertigung",
                table: "arbeitsgang",
                columns: new[] { "fertigungsauftrag_id", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_arbeitsgang_mandant_nummer",
                schema: "fertigung",
                table: "arbeitsgang",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_arbeitsgang_vorrat",
                schema: "fertigung",
                table: "arbeitsgang",
                columns: new[] { "mandant_nummer", "arbeitsplatz" },
                filter: "status IN ('Offen', 'Laeuft', 'Unterbrochen')");

            migrationBuilder.CreateIndex(
                name: "ix_ausgang_naechster_versuch",
                schema: "fertigung",
                table: "ausgang",
                column: "naechster_versuch",
                filter: "zugestellt_am IS NULL AND NOT tot");

            migrationBuilder.CreateIndex(
                name: "ix_ausgang_zugestellt_am",
                schema: "fertigung",
                table: "ausgang",
                column: "zugestellt_am");

            migrationBuilder.CreateIndex(
                name: "ix_eingang_zeit",
                schema: "fertigung",
                table: "eingang",
                column: "zeit");

            migrationBuilder.CreateIndex(
                name: "ix_einstellung_mandant_nummer",
                schema: "fertigung",
                table: "einstellung",
                column: "mandant_nummer",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_fertigungsauftrag_artikel",
                schema: "fertigung",
                table: "fertigungsauftrag",
                columns: new[] { "mandant_nummer", "artikel", "artikel_index" },
                filter: "artikel IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_fertigungsauftrag_einteilung",
                schema: "fertigung",
                table: "fertigungsauftrag",
                columns: new[] { "mandant_nummer", "auftrag", "auftragsposition", "einteilung" },
                unique: true,
                filter: "selbsttaetig AND status <> 'Abgeschlossen'");

            migrationBuilder.CreateIndex(
                name: "ix_fertigungsauftrag_kundenauftrag",
                schema: "fertigung",
                table: "fertigungsauftrag",
                columns: new[] { "mandant_nummer", "auftrag" },
                filter: "auftrag IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_fertigungsauftrag_kundensuche",
                schema: "fertigung",
                table: "fertigungsauftrag",
                column: "kundensuche")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_fertigungsauftrag_mandant_nummer",
                schema: "fertigung",
                table: "fertigungsauftrag",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_fertigungsauftrag_mandant_nummer_nummer",
                schema: "fertigung",
                table: "fertigungsauftrag",
                columns: new[] { "mandant_nummer", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_fertigungsauftrag_offen",
                schema: "fertigung",
                table: "fertigungsauftrag",
                columns: new[] { "mandant_nummer", "status", "endtermin" },
                filter: "status NOT IN ('Abgeschlossen', 'Abgebrochen')");

            migrationBuilder.CreateIndex(
                name: "ix_fertigungsauftrag_partner",
                schema: "fertigung",
                table: "fertigungsauftrag",
                columns: new[] { "mandant_nummer", "partner" },
                filter: "partner IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_fertigungsauftrag_suche",
                schema: "fertigung",
                table: "fertigungsauftrag",
                column: "suche")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_grund_mandant_nummer",
                schema: "fertigung",
                table: "grund",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_grund_mandant_nummer_schluessel",
                schema: "fertigung",
                table: "grund",
                columns: new[] { "mandant_nummer", "schluessel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_halt_fertigungsauftrag_id_modul_objektart_schluessel",
                schema: "fertigung",
                table: "halt",
                columns: new[] { "fertigungsauftrag_id", "modul", "objektart", "schluessel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_halt_mandant_nummer",
                schema: "fertigung",
                table: "halt",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_karte_fertigungsauftrag_id_nummer",
                schema: "fertigung",
                table: "karte",
                columns: new[] { "fertigungsauftrag_id", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_karte_mandant_nummer",
                schema: "fertigung",
                table: "karte",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_materialposition_fertigungsauftrag_id_zeile",
                schema: "fertigung",
                table: "materialposition",
                columns: new[] { "fertigungsauftrag_id", "zeile" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_materialposition_mandant_nummer",
                schema: "fertigung",
                table: "materialposition",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_pruefpflicht_arbeitsgang_id_art",
                schema: "fertigung",
                table: "pruefpflicht",
                columns: new[] { "arbeitsgang_id", "art" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_pruefpflicht_mandant_nummer",
                schema: "fertigung",
                table: "pruefpflicht",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_rueckmeldung_arbeitsgang_id_stand",
                schema: "fertigung",
                table: "rueckmeldung",
                columns: new[] { "arbeitsgang_id", "stand" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_rueckmeldung_fertigungsauftrag_id",
                schema: "fertigung",
                table: "rueckmeldung",
                column: "fertigungsauftrag_id");

            migrationBuilder.CreateIndex(
                name: "ix_rueckmeldung_mandant_nummer",
                schema: "fertigung",
                table: "rueckmeldung",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_rueckmeldung_mandant_nummer_schluessel",
                schema: "fertigung",
                table: "rueckmeldung",
                columns: new[] { "mandant_nummer", "schluessel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_rueckmeldung_storniert",
                schema: "fertigung",
                table: "rueckmeldung",
                column: "storniert",
                unique: true,
                filter: "storniert IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_rueckmeldung_zeile_mandant_nummer",
                schema: "fertigung",
                table: "rueckmeldung_zeile",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_rueckmeldung_zeile_rueckmeldung_id",
                schema: "fertigung",
                table: "rueckmeldung_zeile",
                column: "rueckmeldung_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "aenderung",
                schema: "fertigung");

            migrationBuilder.DropTable(
                name: "ausgang",
                schema: "fertigung");

            migrationBuilder.DropTable(
                name: "eingang",
                schema: "fertigung");

            migrationBuilder.DropTable(
                name: "einstellung",
                schema: "fertigung");

            migrationBuilder.DropTable(
                name: "grund",
                schema: "fertigung");

            migrationBuilder.DropTable(
                name: "halt",
                schema: "fertigung");

            migrationBuilder.DropTable(
                name: "karte",
                schema: "fertigung");

            migrationBuilder.DropTable(
                name: "materialposition",
                schema: "fertigung");

            migrationBuilder.DropTable(
                name: "pruefpflicht",
                schema: "fertigung");

            migrationBuilder.DropTable(
                name: "rueckmeldung_zeile",
                schema: "fertigung");

            migrationBuilder.DropTable(
                name: "rueckmeldung",
                schema: "fertigung");

            migrationBuilder.DropTable(
                name: "arbeitsgang",
                schema: "fertigung");

            migrationBuilder.DropTable(
                name: "fertigungsauftrag",
                schema: "fertigung");
        }
    }
}
