using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Angebot.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Anfang : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "angebot");

            migrationBuilder.CreateTable(
                name: "aenderung",
                schema: "angebot",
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
                name: "angebot",
                schema: "angebot",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    nummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    versionsnummer = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    partner = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    kunde = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    anfrage = table.Column<int>(type: "integer", nullable: true),
                    kundenreferenz = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    betreuer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    betreuer = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    angebotsdatum = table.Column<DateOnly>(type: "date", nullable: false),
                    gueltig_bis = table.Column<DateOnly>(type: "date", nullable: false),
                    sprache = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    waehrung = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    anschrift = table.Column<string>(type: "character varying(807)", maxLength: 807, nullable: false),
                    ansprechpartner = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ansprechpartner_e_mail = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    zahlungsbedingung = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    lieferbedingung = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    steuerfall = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    kopftext = table.Column<string>(type: "character varying(6000)", maxLength: 6000, nullable: true),
                    kopftext_eigen = table.Column<bool>(type: "boolean", nullable: false),
                    fusstext = table.Column<string>(type: "character varying(6000)", maxLength: 6000, nullable: true),
                    fusstext_eigen = table.Column<bool>(type: "boolean", nullable: false),
                    steuersatz = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    netto = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    angebotswert = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    steuer = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    endbetrag = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    dokument = table.Column<Guid>(type: "uuid", nullable: true),
                    dokumentversion = table.Column<int>(type: "integer", nullable: true),
                    demobeleg = table.Column<bool>(type: "boolean", nullable: false),
                    pruefsumme = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ausgegeben_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ausgegeben_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    versandweg = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    versandempfaenger = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    versendet_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    versendet_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    aenderungsgrund = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    verwerfungsgrund = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    erstellt_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    suche = table.Column<string>(type: "text", nullable: false, computedColumnSql: "lower(translate(coalesce(nummer, '') || E'\\n' || coalesce(kunde, '') || E'\\n' || coalesce(partner, '') || E'\\n' || coalesce(kundenreferenz, '') || E'\\n' || coalesce(anfrage::text, ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))", stored: true),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_angebot", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "ausgang",
                schema: "angebot",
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
                schema: "angebot",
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
                schema: "angebot",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    gueltigkeit_tage = table.Column<int>(type: "integer", nullable: false),
                    endbetrag_ausweisen = table.Column<bool>(type: "boolean", nullable: false),
                    steuersatz = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    freigabe_ab_wert = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    freigabe_ab_nachlass = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_einstellung", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "position",
                schema: "angebot",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    angebot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nummer = table.Column<int>(type: "integer", nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    anfrageposition = table.Column<int>(type: "integer", nullable: true),
                    artikel = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    artikel_index = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    zeichnungsnummer = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    kunden_sachnummer = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    bezeichnung = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    artikelart = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    werkstoff = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    oberflaeche = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    gewicht_kg = table.Column<decimal>(type: "numeric(14,6)", precision: 14, scale: 6, nullable: true),
                    text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    lieferzeit_at = table.Column<int>(type: "integer", nullable: true),
                    kalkulation = table.Column<int>(type: "integer", nullable: true),
                    kalkulationsversion = table.Column<int>(type: "integer", nullable: true),
                    preisgrund = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_position", x => x.id);
                    table.ForeignKey(
                        name: "fk_position_angebot_angebot_id",
                        column: x => x.angebot_id,
                        principalSchema: "angebot",
                        principalTable: "angebot",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "mengenzeile",
                schema: "angebot",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    angebot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position_id = table.Column<Guid>(type: "uuid", nullable: false),
                    positionsnummer = table.Column<int>(type: "integer", nullable: false),
                    menge = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    einheit = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    preiseinheit = table.Column<int>(type: "integer", nullable: false),
                    grundpreis = table.Column<decimal>(type: "numeric", nullable: true),
                    ausgangspreis = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    nachlass = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: true),
                    preis = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    wert = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mengenzeile", x => x.id);
                    table.ForeignKey(
                        name: "fk_mengenzeile_angebot_angebot_id",
                        column: x => x.angebot_id,
                        principalSchema: "angebot",
                        principalTable: "angebot",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_mengenzeile_position_position_id",
                        column: x => x.position_id,
                        principalSchema: "angebot",
                        principalTable: "position",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_aenderung_mandant_nummer_objektart_objektschluessel",
                schema: "angebot",
                table: "aenderung",
                columns: new[] { "mandant_nummer", "objektart", "objektschluessel" });

            migrationBuilder.CreateIndex(
                name: "ix_aenderung_zeit",
                schema: "angebot",
                table: "aenderung",
                column: "zeit");

            migrationBuilder.CreateIndex(
                name: "ix_angebot_entwurf",
                schema: "angebot",
                table: "angebot",
                columns: new[] { "mandant_nummer", "nummer" },
                unique: true,
                filter: "status = 'Entwurf'");

            migrationBuilder.CreateIndex(
                name: "ix_angebot_mandant_nummer",
                schema: "angebot",
                table: "angebot",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_angebot_mandant_nummer_anfrage",
                schema: "angebot",
                table: "angebot",
                columns: new[] { "mandant_nummer", "anfrage" });

            migrationBuilder.CreateIndex(
                name: "ix_angebot_mandant_nummer_nummer_versionsnummer",
                schema: "angebot",
                table: "angebot",
                columns: new[] { "mandant_nummer", "nummer", "versionsnummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_angebot_mandant_nummer_partner",
                schema: "angebot",
                table: "angebot",
                columns: new[] { "mandant_nummer", "partner" });

            migrationBuilder.CreateIndex(
                name: "ix_angebot_mandant_nummer_status_gueltig_bis",
                schema: "angebot",
                table: "angebot",
                columns: new[] { "mandant_nummer", "status", "gueltig_bis" });

            migrationBuilder.CreateIndex(
                name: "ix_angebot_suche",
                schema: "angebot",
                table: "angebot",
                column: "suche")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_ausgang_naechster_versuch",
                schema: "angebot",
                table: "ausgang",
                column: "naechster_versuch",
                filter: "zugestellt_am IS NULL AND NOT tot");

            migrationBuilder.CreateIndex(
                name: "ix_ausgang_zugestellt_am",
                schema: "angebot",
                table: "ausgang",
                column: "zugestellt_am");

            migrationBuilder.CreateIndex(
                name: "ix_eingang_zeit",
                schema: "angebot",
                table: "eingang",
                column: "zeit");

            migrationBuilder.CreateIndex(
                name: "ix_einstellung_mandant_nummer",
                schema: "angebot",
                table: "einstellung",
                column: "mandant_nummer",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_mengenzeile_angebot_id",
                schema: "angebot",
                table: "mengenzeile",
                column: "angebot_id");

            migrationBuilder.CreateIndex(
                name: "ix_mengenzeile_position_id",
                schema: "angebot",
                table: "mengenzeile",
                column: "position_id");

            migrationBuilder.CreateIndex(
                name: "ix_position_angebot_id",
                schema: "angebot",
                table: "position",
                column: "angebot_id");

            migrationBuilder.CreateIndex(
                name: "ix_position_artikel_artikel_index",
                schema: "angebot",
                table: "position",
                columns: new[] { "artikel", "artikel_index" },
                filter: "artikel IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_position_kalkulation",
                schema: "angebot",
                table: "position",
                column: "kalkulation",
                filter: "kalkulation IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "aenderung",
                schema: "angebot");

            migrationBuilder.DropTable(
                name: "ausgang",
                schema: "angebot");

            migrationBuilder.DropTable(
                name: "eingang",
                schema: "angebot");

            migrationBuilder.DropTable(
                name: "einstellung",
                schema: "angebot");

            migrationBuilder.DropTable(
                name: "mengenzeile",
                schema: "angebot");

            migrationBuilder.DropTable(
                name: "position",
                schema: "angebot");

            migrationBuilder.DropTable(
                name: "angebot",
                schema: "angebot");
        }
    }
}
