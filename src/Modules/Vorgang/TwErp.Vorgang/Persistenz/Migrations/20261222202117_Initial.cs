using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Vorgang.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "vorgang");

            migrationBuilder.CreateTable(
                name: "aenderung",
                schema: "vorgang",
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
                name: "aufgabe",
                schema: "vorgang",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    typ = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    objektschluessel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    anlass = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    text = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    automatik = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    angelegt_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    rolle = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    zustaendig_id = table.Column<Guid>(type: "uuid", nullable: true),
                    zustaendig = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    frist = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    wiedervorlage_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    eskalationsstufe = table.Column<int>(type: "integer", nullable: false),
                    eskalations_rolle = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    eskaliert_ab = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    erledigt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    erledigt_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    vom_system_abgeschlossen = table.Column<bool>(type: "boolean", nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    suche = table.Column<string>(type: "text", nullable: false, computedColumnSql: "lower(translate(coalesce(objektschluessel, '') || E'\\n' || coalesce(text, '') || E'\\n' || coalesce(zustaendig, ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_aufgabe", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "ausgang",
                schema: "vorgang",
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
                schema: "vorgang",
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
                schema: "vorgang",
                columns: table => new
                {
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    arbeitsbeginn = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    arbeitsende = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_einstellung", x => x.mandant_nummer);
                });

            migrationBuilder.CreateTable(
                name: "waechterlauf",
                schema: "vorgang",
                columns: table => new
                {
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    letzter_lauf = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    letzter_abgleich = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    fehler = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_waechterlauf", x => x.mandant_nummer);
                });

            migrationBuilder.CreateTable(
                name: "verlauf",
                schema: "vorgang",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    aufgabe_id = table.Column<Guid>(type: "uuid", nullable: false),
                    zeit = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    art = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    wer = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    vom_system = table.Column<bool>(type: "boolean", nullable: false),
                    text = table.Column<string>(type: "character varying(1300)", maxLength: 1300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_verlauf", x => x.id);
                    table.ForeignKey(
                        name: "fk_verlauf_aufgabe_aufgabe_id",
                        column: x => x.aufgabe_id,
                        principalSchema: "vorgang",
                        principalTable: "aufgabe",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "eskalation",
                schema: "vorgang",
                columns: table => new
                {
                    mandant_nummer = table.Column<string>(type: "character varying(10)", nullable: false),
                    rolle = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    naechste_rolle = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_eskalation", x => new { x.mandant_nummer, x.rolle });
                    table.ForeignKey(
                        name: "fk_eskalation_einstellung_mandant_nummer",
                        column: x => x.mandant_nummer,
                        principalSchema: "vorgang",
                        principalTable: "einstellung",
                        principalColumn: "mandant_nummer",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "typeinstellung",
                schema: "vorgang",
                columns: table => new
                {
                    mandant_nummer = table.Column<string>(type: "character varying(10)", nullable: false),
                    typ = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    rolle = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    frist_stunden = table.Column<int>(type: "integer", nullable: false),
                    eskalation_stunden = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_typeinstellung", x => new { x.mandant_nummer, x.typ });
                    table.ForeignKey(
                        name: "fk_typeinstellung_einstellung_mandant_nummer",
                        column: x => x.mandant_nummer,
                        principalSchema: "vorgang",
                        principalTable: "einstellung",
                        principalColumn: "mandant_nummer",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_aenderung_mandant_nummer_objektart_objektschluessel",
                schema: "vorgang",
                table: "aenderung",
                columns: new[] { "mandant_nummer", "objektart", "objektschluessel" });

            migrationBuilder.CreateIndex(
                name: "ix_aenderung_zeit",
                schema: "vorgang",
                table: "aenderung",
                column: "zeit");

            migrationBuilder.CreateIndex(
                name: "ix_aufgabe_mandant_nummer",
                schema: "vorgang",
                table: "aufgabe",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_aufgabe_mandant_nummer_eskaliert_ab",
                schema: "vorgang",
                table: "aufgabe",
                columns: new[] { "mandant_nummer", "eskaliert_ab" },
                filter: "eskaliert_ab IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_aufgabe_mandant_nummer_status_frist",
                schema: "vorgang",
                table: "aufgabe",
                columns: new[] { "mandant_nummer", "status", "frist" });

            migrationBuilder.CreateIndex(
                name: "ix_aufgabe_mandant_nummer_typ_objektschluessel_anlass",
                schema: "vorgang",
                table: "aufgabe",
                columns: new[] { "mandant_nummer", "typ", "objektschluessel", "anlass" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_aufgabe_suche",
                schema: "vorgang",
                table: "aufgabe",
                column: "suche")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_ausgang_naechster_versuch",
                schema: "vorgang",
                table: "ausgang",
                column: "naechster_versuch",
                filter: "zugestellt_am IS NULL AND NOT tot");

            migrationBuilder.CreateIndex(
                name: "ix_ausgang_zugestellt_am",
                schema: "vorgang",
                table: "ausgang",
                column: "zugestellt_am");

            migrationBuilder.CreateIndex(
                name: "ix_eingang_zeit",
                schema: "vorgang",
                table: "eingang",
                column: "zeit");

            migrationBuilder.CreateIndex(
                name: "ix_einstellung_mandant_nummer",
                schema: "vorgang",
                table: "einstellung",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_verlauf_aufgabe_id_zeit",
                schema: "vorgang",
                table: "verlauf",
                columns: new[] { "aufgabe_id", "zeit" });

            migrationBuilder.CreateIndex(
                name: "ix_verlauf_mandant_nummer",
                schema: "vorgang",
                table: "verlauf",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_waechterlauf_mandant_nummer",
                schema: "vorgang",
                table: "waechterlauf",
                column: "mandant_nummer");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "aenderung",
                schema: "vorgang");

            migrationBuilder.DropTable(
                name: "ausgang",
                schema: "vorgang");

            migrationBuilder.DropTable(
                name: "eingang",
                schema: "vorgang");

            migrationBuilder.DropTable(
                name: "eskalation",
                schema: "vorgang");

            migrationBuilder.DropTable(
                name: "typeinstellung",
                schema: "vorgang");

            migrationBuilder.DropTable(
                name: "verlauf",
                schema: "vorgang");

            migrationBuilder.DropTable(
                name: "waechterlauf",
                schema: "vorgang");

            migrationBuilder.DropTable(
                name: "einstellung",
                schema: "vorgang");

            migrationBuilder.DropTable(
                name: "aufgabe",
                schema: "vorgang");
        }
    }
}
