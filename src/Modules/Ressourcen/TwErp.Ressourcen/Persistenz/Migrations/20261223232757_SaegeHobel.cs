using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Ressourcen.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class SaegeHobel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "hobel_span_mm",
                schema: "ressourcen",
                table: "arbeitsplatz",
                type: "numeric(4,1)",
                precision: 4,
                scale: 1,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "saege_anschlag_mm",
                schema: "ressourcen",
                table: "arbeitsplatz",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "saege_plattenmasse_kg",
                schema: "ressourcen",
                table: "arbeitsplatz",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "saege_schnitthoehe_mm",
                schema: "ressourcen",
                table: "arbeitsplatz",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "saege_schnittlaenge_mm",
                schema: "ressourcen",
                table: "arbeitsplatz",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "saege_schnittstufen",
                schema: "ressourcen",
                table: "arbeitsplatz",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "saege_teil_min_mm",
                schema: "ressourcen",
                table: "arbeitsplatz",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "hobel_span_mm",
                schema: "ressourcen",
                table: "arbeitsplatz");

            migrationBuilder.DropColumn(
                name: "saege_anschlag_mm",
                schema: "ressourcen",
                table: "arbeitsplatz");

            migrationBuilder.DropColumn(
                name: "saege_plattenmasse_kg",
                schema: "ressourcen",
                table: "arbeitsplatz");

            migrationBuilder.DropColumn(
                name: "saege_schnitthoehe_mm",
                schema: "ressourcen",
                table: "arbeitsplatz");

            migrationBuilder.DropColumn(
                name: "saege_schnittlaenge_mm",
                schema: "ressourcen",
                table: "arbeitsplatz");

            migrationBuilder.DropColumn(
                name: "saege_schnittstufen",
                schema: "ressourcen",
                table: "arbeitsplatz");

            migrationBuilder.DropColumn(
                name: "saege_teil_min_mm",
                schema: "ressourcen",
                table: "arbeitsplatz");
        }
    }
}
