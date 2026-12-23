using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Material.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Zeichnungsangaben : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "gewicht_zeichnung_kg",
                schema: "material",
                table: "artikel",
                type: "numeric(14,6)",
                precision: 14,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "oberflaeche_text",
                schema: "material",
                table: "artikel",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "gewicht_zeichnung_kg",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "oberflaeche_text",
                schema: "material",
                table: "artikel");
        }
    }
}
