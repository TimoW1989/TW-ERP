using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Fertigung.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class OhneAuftrag : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_fertigungsauftrag_einteilung",
                schema: "fertigung",
                table: "fertigungsauftrag");

            migrationBuilder.CreateTable(
                name: "ohne_auftrag",
                schema: "fertigung",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    auftrag = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    auftragsposition = table.Column<int>(type: "integer", nullable: false),
                    von = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ohne_auftrag", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_fertigungsauftrag_einteilung",
                schema: "fertigung",
                table: "fertigungsauftrag",
                columns: new[] { "mandant_nummer", "auftrag", "auftragsposition", "einteilung" },
                unique: true,
                filter: "selbsttaetig AND status NOT IN ('Abgeschlossen', 'Abgebrochen')");

            migrationBuilder.CreateIndex(
                name: "ix_ohne_auftrag_mandant_nummer",
                schema: "fertigung",
                table: "ohne_auftrag",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_ohne_auftrag_mandant_nummer_auftrag_auftragsposition",
                schema: "fertigung",
                table: "ohne_auftrag",
                columns: new[] { "mandant_nummer", "auftrag", "auftragsposition" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ohne_auftrag",
                schema: "fertigung");

            migrationBuilder.DropIndex(
                name: "ix_fertigungsauftrag_einteilung",
                schema: "fertigung",
                table: "fertigungsauftrag");

            migrationBuilder.CreateIndex(
                name: "ix_fertigungsauftrag_einteilung",
                schema: "fertigung",
                table: "fertigungsauftrag",
                columns: new[] { "mandant_nummer", "auftrag", "auftragsposition", "einteilung" },
                unique: true,
                filter: "selbsttaetig AND status <> 'Abgeschlossen'");
        }
    }
}
