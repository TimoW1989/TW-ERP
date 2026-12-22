using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Kernel.Data.Kern.Migrations
{
    /// <inheritdoc />
    public partial class Automatik : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "automatik",
                schema: "kern",
                columns: table => new
                {
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    kennung = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    aktiv = table.Column<bool>(type: "boolean", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_automatik", x => new { x.mandant_nummer, x.kennung });
                });

            migrationBuilder.CreateTable(
                name: "vorschlag",
                schema: "kern",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    automatik = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    modul = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    objektart = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    objektschluessel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    feld = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    wert = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    quelle = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    sicherheit = table.Column<decimal>(type: "numeric(4,3)", precision: 4, scale: 3, nullable: true),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    entscheidung = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    endwert = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    entschieden_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    entschieden_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vorschlag", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_automatik_mandant_nummer",
                schema: "kern",
                table: "automatik",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_vorschlag_mandant_nummer",
                schema: "kern",
                table: "vorschlag",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_vorschlag_mandant_nummer_automatik_entscheidung",
                schema: "kern",
                table: "vorschlag",
                columns: new[] { "mandant_nummer", "automatik", "entscheidung" });

            migrationBuilder.CreateIndex(
                name: "ix_vorschlag_offen",
                schema: "kern",
                table: "vorschlag",
                columns: new[] { "mandant_nummer", "modul", "objektart", "objektschluessel", "feld", "automatik" },
                unique: true,
                filter: "entscheidung = 'Offen'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "automatik",
                schema: "kern");

            migrationBuilder.DropTable(
                name: "vorschlag",
                schema: "kern");
        }
    }
}
