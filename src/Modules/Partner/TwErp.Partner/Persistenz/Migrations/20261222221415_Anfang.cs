using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Partner.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Anfang : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "partner");

            migrationBuilder.CreateTable(
                name: "aenderung",
                schema: "partner",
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
                schema: "partner",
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
                name: "bedingung",
                schema: "partner",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    schluessel = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    tage_netto = table.Column<int>(type: "integer", nullable: true),
                    skonto_prozent = table.Column<decimal>(type: "numeric(4,2)", precision: 4, scale: 2, nullable: true),
                    skonto_tage = table.Column<int>(type: "integer", nullable: true),
                    ort = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    belegtext = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    belegtext_en = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    vorgabe = table.Column<bool>(type: "boolean", nullable: false),
                    gesperrt = table.Column<bool>(type: "boolean", nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_bedingung", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "eingang",
                schema: "partner",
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
                name: "partner",
                schema: "partner",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    name2 = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    kurzname = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    land = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    sprache = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    waehrung = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    betreuer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    betreuer = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    telefon = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    e_mail = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    ust_id_nr = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: true),
                    steuernummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    steuerfall = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    debitorennummer = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: true),
                    kreditorennummer = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: true),
                    bemerkung = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    dublettengrund = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ersetzt_durch = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    plz = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: true),
                    ort = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    ortschluessel = table.Column<string>(type: "text", nullable: true),
                    namensschluessel = table.Column<string>(type: "text", nullable: false),
                    suchbegriffe = table.Column<string>(type: "text", nullable: false),
                    telefonschluessel = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    e_mail_domaene = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    adresszaehler = table.Column<int>(type: "integer", nullable: false),
                    personenzaehler = table.Column<int>(type: "integer", nullable: false),
                    suche = table.Column<string>(type: "text", nullable: false, computedColumnSql: "lower(translate(coalesce(nummer, '') || E'\\n' || coalesce(name, '') || E'\\n' || coalesce(name2, '') || E'\\n' || coalesce(kurzname, '') || E'\\n' || coalesce(plz, '') || E'\\n' || coalesce(ort, '') || E'\\n' || coalesce(suchbegriffe, '') || E'\\n' || coalesce(ortschluessel, ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))", stored: true),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_partner", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "adresse",
                schema: "partner",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    partner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    nummer = table.Column<int>(type: "integer", nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    vorgabe = table.Column<bool>(type: "boolean", nullable: false),
                    nicht_mehr_verwenden = table.Column<bool>(type: "boolean", nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    empfaenger = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    strasse = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    zusatz = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    plz = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: true),
                    ort = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    land = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    anlieferzeiten = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    fahrerhinweis = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    rechnungs_e_mail = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    e_rechnung_kennung = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_adresse", x => x.id);
                    table.ForeignKey(
                        name: "fk_adresse_partner_partner_id",
                        column: x => x.partner_id,
                        principalSchema: "partner",
                        principalTable: "partner",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ansprechpartner",
                schema: "partner",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    partner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    nummer = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    aufgaben = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    telefon = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    mobil = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    e_mail = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    sprache = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    adresse = table.Column<int>(type: "integer", nullable: true),
                    vorgabe_fuer = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    bemerkung = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    inaktiv = table.Column<bool>(type: "boolean", nullable: false),
                    anonymisiert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    telefonschluessel = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    mobilschluessel = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    e_mail_domaene = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ansprechpartner", x => x.id);
                    table.ForeignKey(
                        name: "fk_ansprechpartner_partner_partner_id",
                        column: x => x.partner_id,
                        principalSchema: "partner",
                        principalTable: "partner",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "rolle",
                schema: "partner",
                columns: table => new
                {
                    partner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rolle = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    zahlungsbedingung = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    lieferbedingung = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    versandart = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    regelspediteur = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    unsere_kundennummer = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    mindestbestellwert_euro = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    regel_lieferzeit_tage = table.Column<int>(type: "integer", nullable: true),
                    verfahren = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rolle", x => new { x.partner_id, x.rolle });
                    table.ForeignKey(
                        name: "fk_rolle_partner_partner_id",
                        column: x => x.partner_id,
                        principalSchema: "partner",
                        principalTable: "partner",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "sperre",
                schema: "partner",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    partner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    sperrgrund = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    sperrtext = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    bis = table.Column<DateOnly>(type: "date", nullable: true),
                    gesetzt_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    aufgehoben_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    aufgehoben_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    aufhebungsgrund = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sperre", x => x.id);
                    table.ForeignKey(
                        name: "fk_sperre_partner_partner_id",
                        column: x => x.partner_id,
                        principalSchema: "partner",
                        principalTable: "partner",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "vorgabe",
                schema: "partner",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    partner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    partner_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    wert = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    zusatz = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    lieferadresse = table.Column<int>(type: "integer", nullable: true),
                    artikel = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    gueltig_ab = table.Column<DateOnly>(type: "date", nullable: false),
                    quelle = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    geaendert_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vorgabe", x => x.id);
                    table.ForeignKey(
                        name: "fk_vorgabe_partner_partner_id",
                        column: x => x.partner_id,
                        principalSchema: "partner",
                        principalTable: "partner",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_adresse_mandant_nummer",
                schema: "partner",
                table: "adresse",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_adresse_partner_id_nummer",
                schema: "partner",
                table: "adresse",
                columns: new[] { "partner_id", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_adresse_vorgabe",
                schema: "partner",
                table: "adresse",
                columns: new[] { "partner_id", "art" },
                unique: true,
                filter: "vorgabe");

            migrationBuilder.CreateIndex(
                name: "ix_aenderung_mandant_nummer_objektart_objektschluessel",
                schema: "partner",
                table: "aenderung",
                columns: new[] { "mandant_nummer", "objektart", "objektschluessel" });

            migrationBuilder.CreateIndex(
                name: "ix_aenderung_zeit",
                schema: "partner",
                table: "aenderung",
                column: "zeit");

            migrationBuilder.CreateIndex(
                name: "ix_ansprechpartner_mandant_nummer",
                schema: "partner",
                table: "ansprechpartner",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_ansprechpartner_partner_id_nummer",
                schema: "partner",
                table: "ansprechpartner",
                columns: new[] { "partner_id", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_ausgang_naechster_versuch",
                schema: "partner",
                table: "ausgang",
                column: "naechster_versuch",
                filter: "zugestellt_am IS NULL AND NOT tot");

            migrationBuilder.CreateIndex(
                name: "ix_ausgang_zugestellt_am",
                schema: "partner",
                table: "ausgang",
                column: "zugestellt_am");

            migrationBuilder.CreateIndex(
                name: "ix_bedingung_mandant_nummer",
                schema: "partner",
                table: "bedingung",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_bedingung_mandant_nummer_art",
                schema: "partner",
                table: "bedingung",
                columns: new[] { "mandant_nummer", "art" },
                unique: true,
                filter: "vorgabe");

            migrationBuilder.CreateIndex(
                name: "ix_bedingung_mandant_nummer_art_schluessel",
                schema: "partner",
                table: "bedingung",
                columns: new[] { "mandant_nummer", "art", "schluessel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_eingang_zeit",
                schema: "partner",
                table: "eingang",
                column: "zeit");

            migrationBuilder.CreateIndex(
                name: "ix_partner_debitorennummer",
                schema: "partner",
                table: "partner",
                columns: new[] { "mandant_nummer", "debitorennummer" },
                unique: true,
                filter: "debitorennummer IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_partner_kreditorennummer",
                schema: "partner",
                table: "partner",
                columns: new[] { "mandant_nummer", "kreditorennummer" },
                unique: true,
                filter: "kreditorennummer IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_partner_mandant_nummer",
                schema: "partner",
                table: "partner",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_partner_mandant_nummer_namensschluessel",
                schema: "partner",
                table: "partner",
                columns: new[] { "mandant_nummer", "namensschluessel" });

            migrationBuilder.CreateIndex(
                name: "ix_partner_mandant_nummer_nummer",
                schema: "partner",
                table: "partner",
                columns: new[] { "mandant_nummer", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_partner_mandant_nummer_ust_id_nr",
                schema: "partner",
                table: "partner",
                columns: new[] { "mandant_nummer", "ust_id_nr" });

            migrationBuilder.CreateIndex(
                name: "ix_partner_suche",
                schema: "partner",
                table: "partner",
                column: "suche")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_sperre_aktiv",
                schema: "partner",
                table: "sperre",
                columns: new[] { "partner_id", "art" },
                unique: true,
                filter: "aufgehoben_am IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_sperre_mandant_nummer",
                schema: "partner",
                table: "sperre",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_vorgabe_mandant_nummer",
                schema: "partner",
                table: "vorgabe",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_vorgabe_partner_id_art_lieferadresse_artikel_gueltig_ab",
                schema: "partner",
                table: "vorgabe",
                columns: new[] { "partner_id", "art", "lieferadresse", "artikel", "gueltig_ab" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "adresse",
                schema: "partner");

            migrationBuilder.DropTable(
                name: "aenderung",
                schema: "partner");

            migrationBuilder.DropTable(
                name: "ansprechpartner",
                schema: "partner");

            migrationBuilder.DropTable(
                name: "ausgang",
                schema: "partner");

            migrationBuilder.DropTable(
                name: "bedingung",
                schema: "partner");

            migrationBuilder.DropTable(
                name: "eingang",
                schema: "partner");

            migrationBuilder.DropTable(
                name: "rolle",
                schema: "partner");

            migrationBuilder.DropTable(
                name: "sperre",
                schema: "partner");

            migrationBuilder.DropTable(
                name: "vorgabe",
                schema: "partner");

            migrationBuilder.DropTable(
                name: "partner",
                schema: "partner");
        }
    }
}
