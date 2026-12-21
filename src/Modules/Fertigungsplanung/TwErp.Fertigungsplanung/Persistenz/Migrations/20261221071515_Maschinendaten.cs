using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Fertigungsplanung.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Maschinendaten : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "antriebsleistung_kw",
                schema: "fertigungsplanung",
                table: "arbeitsplatz",
                type: "numeric(6,1)",
                precision: 6,
                scale: 1,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "drehzahl_max",
                schema: "fertigungsplanung",
                table: "arbeitsplatz",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "werkzeugwechsel_s",
                schema: "fertigungsplanung",
                table: "arbeitsplatz",
                type: "numeric(5,1)",
                precision: 5,
                scale: 1,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "antriebsleistung_kw",
                schema: "fertigungsplanung",
                table: "arbeitsplatz");

            migrationBuilder.DropColumn(
                name: "drehzahl_max",
                schema: "fertigungsplanung",
                table: "arbeitsplatz");

            migrationBuilder.DropColumn(
                name: "werkzeugwechsel_s",
                schema: "fertigungsplanung",
                table: "arbeitsplatz");
        }
    }
}
