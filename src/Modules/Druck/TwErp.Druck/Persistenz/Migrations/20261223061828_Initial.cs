using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Druck.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "druck");

            migrationBuilder.CreateTable(
                name: "aenderung",
                schema: "druck",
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
                schema: "druck",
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
                name: "briefkopf",
                schema: "druck",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    firma = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    absenderzeile = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    kopfzeilen = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    fuss1 = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    fuss2 = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    fuss3 = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    fuss4 = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    fuss_en1 = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    fuss_en2 = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    fuss_en3 = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    fuss_en4 = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_briefkopf", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "eingang",
                schema: "druck",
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
                name: "logo",
                schema: "druck",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    dateiname = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    inhalt = table.Column<byte[]>(type: "bytea", nullable: false),
                    png = table.Column<bool>(type: "boolean", nullable: false),
                    breite = table.Column<int>(type: "integer", nullable: false),
                    hoehe = table.Column<int>(type: "integer", nullable: false),
                    pruefsumme = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_logo", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "textbaustein",
                schema: "druck",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    kennung = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    belegart = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    platz = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    sprache = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    partner = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    vorgabe = table.Column<bool>(type: "boolean", nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_textbaustein", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_aenderung_mandant_nummer_objektart_objektschluessel",
                schema: "druck",
                table: "aenderung",
                columns: new[] { "mandant_nummer", "objektart", "objektschluessel" });

            migrationBuilder.CreateIndex(
                name: "ix_aenderung_zeit",
                schema: "druck",
                table: "aenderung",
                column: "zeit");

            migrationBuilder.CreateIndex(
                name: "ix_ausgang_naechster_versuch",
                schema: "druck",
                table: "ausgang",
                column: "naechster_versuch",
                filter: "zugestellt_am IS NULL AND NOT tot");

            migrationBuilder.CreateIndex(
                name: "ix_ausgang_zugestellt_am",
                schema: "druck",
                table: "ausgang",
                column: "zugestellt_am");

            migrationBuilder.CreateIndex(
                name: "ix_briefkopf_mandant_nummer",
                schema: "druck",
                table: "briefkopf",
                column: "mandant_nummer",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_eingang_zeit",
                schema: "druck",
                table: "eingang",
                column: "zeit");

            migrationBuilder.CreateIndex(
                name: "ix_logo_mandant_nummer",
                schema: "druck",
                table: "logo",
                column: "mandant_nummer",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_textbaustein_mandant_nummer",
                schema: "druck",
                table: "textbaustein",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_textbaustein_mandant_nummer_kennung_sprache",
                schema: "druck",
                table: "textbaustein",
                columns: new[] { "mandant_nummer", "kennung", "sprache" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_textbaustein_vorgabe",
                schema: "druck",
                table: "textbaustein",
                columns: new[] { "mandant_nummer", "belegart", "platz", "sprache", "partner" },
                unique: true,
                filter: "vorgabe")
                .Annotation("Npgsql:NullsDistinct", false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "aenderung",
                schema: "druck");

            migrationBuilder.DropTable(
                name: "ausgang",
                schema: "druck");

            migrationBuilder.DropTable(
                name: "briefkopf",
                schema: "druck");

            migrationBuilder.DropTable(
                name: "eingang",
                schema: "druck");

            migrationBuilder.DropTable(
                name: "logo",
                schema: "druck");

            migrationBuilder.DropTable(
                name: "textbaustein",
                schema: "druck");
        }
    }
}
