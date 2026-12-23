using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Preise.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Anfang : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "preise");

            migrationBuilder.CreateTable(
                name: "aenderung",
                schema: "preise",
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
                schema: "preise",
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
                schema: "preise",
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
                schema: "preise",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    abgelaufenes_kundenblatt = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    freigabe_durch_andere = table.Column<bool>(type: "boolean", nullable: false),
                    basisvorgabe = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_einstellung", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "preisliste",
                schema: "preise",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    nummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    versionsnummer = table.Column<int>(type: "integer", nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    preisart = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    kunde = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    kundenname = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    waehrung = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    gueltig_ab = table.Column<DateOnly>(type: "date", nullable: false),
                    gueltig_bis = table.Column<DateOnly>(type: "date", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bemerkung = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    erstellt_von_id = table.Column<Guid>(type: "uuid", nullable: true),
                    erstellt_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    geaendert_von_id = table.Column<Guid>(type: "uuid", nullable: true),
                    geaendert_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    freigegeben_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    freigegeben_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    rueckzugsgrund = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    suche = table.Column<string>(type: "text", nullable: false, computedColumnSql: "lower(translate(coalesce(nummer, '') || E'\\n' || coalesce(bezeichnung, '') || E'\\n' || coalesce(kunde, '') || E'\\n' || coalesce(kundenname, ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))", stored: true),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_preisliste", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "preiszeile",
                schema: "preise",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    liste_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nr = table.Column<int>(type: "integer", nullable: false),
                    artikel = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    artikel_index = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    werkstoff = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    sorte = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    form = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    farbe = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    oberflaeche = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    dicke_von = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    dicke_bis = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    basis = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    preismenge = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    staffel = table.Column<string>(type: "jsonb", nullable: false),
                    bemerkung = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_preiszeile", x => x.id);
                    table.ForeignKey(
                        name: "fk_preiszeile_preisliste_liste_id",
                        column: x => x.liste_id,
                        principalSchema: "preise",
                        principalTable: "preisliste",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_aenderung_mandant_nummer_objektart_objektschluessel",
                schema: "preise",
                table: "aenderung",
                columns: new[] { "mandant_nummer", "objektart", "objektschluessel" });

            migrationBuilder.CreateIndex(
                name: "ix_aenderung_zeit",
                schema: "preise",
                table: "aenderung",
                column: "zeit");

            migrationBuilder.CreateIndex(
                name: "ix_ausgang_naechster_versuch",
                schema: "preise",
                table: "ausgang",
                column: "naechster_versuch",
                filter: "zugestellt_am IS NULL AND NOT tot");

            migrationBuilder.CreateIndex(
                name: "ix_ausgang_zugestellt_am",
                schema: "preise",
                table: "ausgang",
                column: "zugestellt_am");

            migrationBuilder.CreateIndex(
                name: "ix_eingang_zeit",
                schema: "preise",
                table: "eingang",
                column: "zeit");

            migrationBuilder.CreateIndex(
                name: "ix_einstellung_mandant_nummer",
                schema: "preise",
                table: "einstellung",
                column: "mandant_nummer",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_preisliste_entwurf",
                schema: "preise",
                table: "preisliste",
                columns: new[] { "mandant_nummer", "nummer" },
                unique: true,
                filter: "status = 'Entwurf'");

            migrationBuilder.CreateIndex(
                name: "ix_preisliste_mandant_nummer",
                schema: "preise",
                table: "preisliste",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_preisliste_mandant_nummer_kunde",
                schema: "preise",
                table: "preisliste",
                columns: new[] { "mandant_nummer", "kunde" });

            migrationBuilder.CreateIndex(
                name: "ix_preisliste_mandant_nummer_nummer_versionsnummer",
                schema: "preise",
                table: "preisliste",
                columns: new[] { "mandant_nummer", "nummer", "versionsnummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_preisliste_suche",
                schema: "preise",
                table: "preisliste",
                column: "suche")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_preiszeile_artikel",
                schema: "preise",
                table: "preiszeile",
                column: "artikel",
                filter: "artikel IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_preiszeile_liste_id_artikel",
                schema: "preise",
                table: "preiszeile",
                columns: new[] { "liste_id", "artikel" });

            migrationBuilder.CreateIndex(
                name: "ix_preiszeile_liste_id_werkstoff_form",
                schema: "preise",
                table: "preiszeile",
                columns: new[] { "liste_id", "werkstoff", "form" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "aenderung",
                schema: "preise");

            migrationBuilder.DropTable(
                name: "ausgang",
                schema: "preise");

            migrationBuilder.DropTable(
                name: "eingang",
                schema: "preise");

            migrationBuilder.DropTable(
                name: "einstellung",
                schema: "preise");

            migrationBuilder.DropTable(
                name: "preiszeile",
                schema: "preise");

            migrationBuilder.DropTable(
                name: "preisliste",
                schema: "preise");
        }
    }
}
