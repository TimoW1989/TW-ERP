using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Fertigungsplanung.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Zeitvorgaben : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "grundruestzeit_min",
                schema: "fertigungsplanung",
                table: "arbeitsplatz",
                type: "numeric(6,1)",
                precision: 6,
                scale: 1,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "kalibrierfaktor",
                schema: "fertigungsplanung",
                table: "arbeitsplatz",
                type: "numeric(4,2)",
                precision: 4,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "nebenzeit_je_schnitt_s",
                schema: "fertigungsplanung",
                table: "arbeitsplatz",
                type: "numeric(4,1)",
                precision: 4,
                scale: 1,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ruestzeit_je_werkzeug_min",
                schema: "fertigungsplanung",
                table: "arbeitsplatz",
                type: "numeric(5,1)",
                precision: 5,
                scale: 1,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "verteilzeit_prozent",
                schema: "fertigungsplanung",
                table: "arbeitsplatz",
                type: "numeric(4,1)",
                precision: 4,
                scale: 1,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "werkstueckwechsel_s",
                schema: "fertigungsplanung",
                table: "arbeitsplatz",
                type: "numeric(6,1)",
                precision: 6,
                scale: 1,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "grundruestzeit_min",
                schema: "fertigungsplanung",
                table: "arbeitsplatz");

            migrationBuilder.DropColumn(
                name: "kalibrierfaktor",
                schema: "fertigungsplanung",
                table: "arbeitsplatz");

            migrationBuilder.DropColumn(
                name: "nebenzeit_je_schnitt_s",
                schema: "fertigungsplanung",
                table: "arbeitsplatz");

            migrationBuilder.DropColumn(
                name: "ruestzeit_je_werkzeug_min",
                schema: "fertigungsplanung",
                table: "arbeitsplatz");

            migrationBuilder.DropColumn(
                name: "verteilzeit_prozent",
                schema: "fertigungsplanung",
                table: "arbeitsplatz");

            migrationBuilder.DropColumn(
                name: "werkstueckwechsel_s",
                schema: "fertigungsplanung",
                table: "arbeitsplatz");
        }
    }
}
