using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Ressourcen.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Pressplan : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "besaeumrand_mm",
                schema: "ressourcen",
                table: "betriebsmittel",
                type: "numeric(4,1)",
                precision: 4,
                scale: 1,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "saege_klemmrand_mm",
                schema: "ressourcen",
                table: "arbeitsplatz",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "besaeumrand_mm",
                schema: "ressourcen",
                table: "betriebsmittel");

            migrationBuilder.DropColumn(
                name: "saege_klemmrand_mm",
                schema: "ressourcen",
                table: "arbeitsplatz");
        }
    }
}
