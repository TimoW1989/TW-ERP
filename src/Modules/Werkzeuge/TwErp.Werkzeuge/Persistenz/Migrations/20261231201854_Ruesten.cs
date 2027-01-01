using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Werkzeuge.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Ruesten : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "exemplarbewegung_id",
                schema: "werkzeuge",
                table: "buchung",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "exemplar",
                schema: "werkzeuge",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    kennzeichen = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    zustand = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    komplettwerkzeug_id = table.Column<Guid>(type: "uuid", nullable: true),
                    komplettwerkzeug = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    lagerort_id = table.Column<Guid>(type: "uuid", nullable: true),
                    arbeitsplatz = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    platz = table.Column<int>(type: "integer", nullable: true),
                    laenge_mm = table.Column<decimal>(type: "numeric(9,3)", precision: 9, scale: 3, nullable: true),
                    radius_mm = table.Column<decimal>(type: "numeric(9,3)", precision: 9, scale: 3, nullable: true),
                    gemessen_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    messquelle = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    rest = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    rest_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    eingetragen = table.Column<bool>(type: "boolean", nullable: false),
                    fest = table.Column<bool>(type: "boolean", nullable: false),
                    statt = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    statt_fuer = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    statt_geklaert = table.Column<bool>(type: "boolean", nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    suche = table.Column<string>(type: "text", nullable: false, computedColumnSql: "lower(translate(coalesce(kennzeichen, '') || E'\\n' || coalesce(komplettwerkzeug, ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_exemplar", x => x.id);
                    table.CheckConstraint("ck_exemplar_ort", "CASE WHEN zustand = 'Zerlegt' THEN komplettwerkzeug_id IS NULL AND lagerort_id IS NULL AND arbeitsplatz IS NULL AND platz IS NULL ELSE komplettwerkzeug_id IS NOT NULL AND (lagerort_id IS NULL) <> (platz IS NULL) AND (arbeitsplatz IS NULL) = (platz IS NULL) AND (zustand <> 'Bereit' OR lagerort_id IS NOT NULL) AND (zustand <> 'InMaschine' OR platz IS NOT NULL) END");
                    table.ForeignKey(
                        name: "fk_exemplar_komplettwerkzeug_komplettwerkzeug_id",
                        column: x => x.komplettwerkzeug_id,
                        principalSchema: "werkzeuge",
                        principalTable: "komplettwerkzeug",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_exemplar_lagerort_lagerort_id",
                        column: x => x.lagerort_id,
                        principalSchema: "werkzeuge",
                        principalTable: "lagerort",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "magazin",
                schema: "werkzeuge",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    arbeitsplatz = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    plaetze = table.Column<int>(type: "integer", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_magazin", x => x.id);
                    table.CheckConstraint("ck_magazin_plaetze", "plaetze > 0");
                });

            migrationBuilder.CreateTable(
                name: "exemplarbewegung",
                schema: "werkzeuge",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    exemplar_id = table.Column<Guid>(type: "uuid", nullable: false),
                    stand = table.Column<int>(type: "integer", nullable: false),
                    schluessel = table.Column<Guid>(type: "uuid", nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    komplettwerkzeug = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    lagerort_id = table.Column<Guid>(type: "uuid", nullable: true),
                    arbeitsplatz = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    platz = table.Column<int>(type: "integer", nullable: true),
                    vorher = table.Column<string>(type: "jsonb", nullable: false),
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
                    table.PrimaryKey("pk_exemplarbewegung", x => x.id);
                    table.ForeignKey(
                        name: "fk_exemplarbewegung_exemplar_exemplar_id",
                        column: x => x.exemplar_id,
                        principalSchema: "werkzeuge",
                        principalTable: "exemplar",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_exemplarbewegung_exemplarbewegung_storno_zu_id",
                        column: x => x.storno_zu_id,
                        principalSchema: "werkzeuge",
                        principalTable: "exemplarbewegung",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_exemplarbewegung_lagerort_lagerort_id",
                        column: x => x.lagerort_id,
                        principalSchema: "werkzeuge",
                        principalTable: "lagerort",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "exemplarteil",
                schema: "werkzeuge",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    exemplar_id = table.Column<Guid>(type: "uuid", nullable: false),
                    komponente_id = table.Column<Guid>(type: "uuid", nullable: false),
                    menge = table.Column<int>(type: "integer", nullable: false),
                    reihenfolge = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_exemplarteil", x => x.id);
                    table.ForeignKey(
                        name: "fk_exemplarteil_exemplar_exemplar_id",
                        column: x => x.exemplar_id,
                        principalSchema: "werkzeuge",
                        principalTable: "exemplar",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_exemplarteil_komponente_komponente_id",
                        column: x => x.komponente_id,
                        principalSchema: "werkzeuge",
                        principalTable: "komponente",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_buchung_bezug",
                schema: "werkzeuge",
                table: "buchung",
                columns: new[] { "mandant_nummer", "bezug_modul", "bezug_objektart", "bezug_schluessel" },
                filter: "bezug_schluessel IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_buchung_exemplarbewegung_id",
                schema: "werkzeuge",
                table: "buchung",
                column: "exemplarbewegung_id",
                filter: "exemplarbewegung_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_exemplar_komplettwerkzeug_id",
                schema: "werkzeuge",
                table: "exemplar",
                column: "komplettwerkzeug_id");

            migrationBuilder.CreateIndex(
                name: "ix_exemplar_lagerort_id",
                schema: "werkzeuge",
                table: "exemplar",
                column: "lagerort_id");

            migrationBuilder.CreateIndex(
                name: "ix_exemplar_magazinplatz",
                schema: "werkzeuge",
                table: "exemplar",
                columns: new[] { "mandant_nummer", "arbeitsplatz", "platz" },
                unique: true,
                filter: "platz IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_exemplar_mandant_nummer",
                schema: "werkzeuge",
                table: "exemplar",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_exemplar_mandant_nummer_kennzeichen",
                schema: "werkzeuge",
                table: "exemplar",
                columns: new[] { "mandant_nummer", "kennzeichen" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_exemplar_suche",
                schema: "werkzeuge",
                table: "exemplar",
                column: "suche")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_exemplarbewegung_bruch",
                schema: "werkzeuge",
                table: "exemplarbewegung",
                columns: new[] { "mandant_nummer", "tag" },
                filter: "art = 'Bruch'");

            migrationBuilder.CreateIndex(
                name: "ix_exemplarbewegung_exemplar_id_stand",
                schema: "werkzeuge",
                table: "exemplarbewegung",
                columns: new[] { "exemplar_id", "stand" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_exemplarbewegung_lagerort_id",
                schema: "werkzeuge",
                table: "exemplarbewegung",
                column: "lagerort_id");

            migrationBuilder.CreateIndex(
                name: "ix_exemplarbewegung_mandant_nummer",
                schema: "werkzeuge",
                table: "exemplarbewegung",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_exemplarbewegung_schluessel",
                schema: "werkzeuge",
                table: "exemplarbewegung",
                columns: new[] { "mandant_nummer", "schluessel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_exemplarbewegung_storno_zu_id",
                schema: "werkzeuge",
                table: "exemplarbewegung",
                column: "storno_zu_id",
                unique: true,
                filter: "storno_zu_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_exemplarteil_exemplar_id_komponente_id",
                schema: "werkzeuge",
                table: "exemplarteil",
                columns: new[] { "exemplar_id", "komponente_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_exemplarteil_komponente_id",
                schema: "werkzeuge",
                table: "exemplarteil",
                column: "komponente_id");

            migrationBuilder.CreateIndex(
                name: "ix_exemplarteil_mandant_nummer",
                schema: "werkzeuge",
                table: "exemplarteil",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_magazin_arbeitsplatz",
                schema: "werkzeuge",
                table: "magazin",
                columns: new[] { "mandant_nummer", "arbeitsplatz" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_magazin_mandant_nummer",
                schema: "werkzeuge",
                table: "magazin",
                column: "mandant_nummer");

            migrationBuilder.AddForeignKey(
                name: "fk_buchung_exemplarbewegung_exemplarbewegung_id",
                schema: "werkzeuge",
                table: "buchung",
                column: "exemplarbewegung_id",
                principalSchema: "werkzeuge",
                principalTable: "exemplarbewegung",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_buchung_exemplarbewegung_exemplarbewegung_id",
                schema: "werkzeuge",
                table: "buchung");

            migrationBuilder.DropTable(
                name: "exemplarbewegung",
                schema: "werkzeuge");

            migrationBuilder.DropTable(
                name: "exemplarteil",
                schema: "werkzeuge");

            migrationBuilder.DropTable(
                name: "magazin",
                schema: "werkzeuge");

            migrationBuilder.DropTable(
                name: "exemplar",
                schema: "werkzeuge");

            migrationBuilder.DropIndex(
                name: "ix_buchung_bezug",
                schema: "werkzeuge",
                table: "buchung");

            migrationBuilder.DropIndex(
                name: "ix_buchung_exemplarbewegung_id",
                schema: "werkzeuge",
                table: "buchung");

            migrationBuilder.DropColumn(
                name: "exemplarbewegung_id",
                schema: "werkzeuge",
                table: "buchung");
        }
    }
}
