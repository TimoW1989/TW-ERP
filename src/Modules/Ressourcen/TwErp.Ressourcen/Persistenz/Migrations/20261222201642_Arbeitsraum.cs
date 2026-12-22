using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Ressourcen.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Arbeitsraum : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "vakuum_breite_mm",
                schema: "ressourcen",
                table: "arbeitsplatz",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "vakuum_laenge_mm",
                schema: "ressourcen",
                table: "arbeitsplatz",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "verfahrweg_x_mm",
                schema: "ressourcen",
                table: "arbeitsplatz",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "verfahrweg_y_mm",
                schema: "ressourcen",
                table: "arbeitsplatz",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "verfahrweg_z_mm",
                schema: "ressourcen",
                table: "arbeitsplatz",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "vorschub_max_mm_min",
                schema: "ressourcen",
                table: "arbeitsplatz",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "vakuum_breite_mm",
                schema: "ressourcen",
                table: "arbeitsplatz");

            migrationBuilder.DropColumn(
                name: "vakuum_laenge_mm",
                schema: "ressourcen",
                table: "arbeitsplatz");

            migrationBuilder.DropColumn(
                name: "verfahrweg_x_mm",
                schema: "ressourcen",
                table: "arbeitsplatz");

            migrationBuilder.DropColumn(
                name: "verfahrweg_y_mm",
                schema: "ressourcen",
                table: "arbeitsplatz");

            migrationBuilder.DropColumn(
                name: "verfahrweg_z_mm",
                schema: "ressourcen",
                table: "arbeitsplatz");

            migrationBuilder.DropColumn(
                name: "vorschub_max_mm_min",
                schema: "ressourcen",
                table: "arbeitsplatz");
        }
    }
}
