using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Material.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Pressvorgaben : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "klemmrand_mm",
                schema: "material",
                table: "zuschnittvorgabe",
                type: "numeric(6,1)",
                precision: 6,
                scale: 1,
                nullable: false,
                defaultValue: 150m);

            migrationBuilder.AddColumn<decimal>(
                name: "pressrand_mm",
                schema: "material",
                table: "zuschnittvorgabe",
                type: "numeric(6,1)",
                precision: 6,
                scale: 1,
                nullable: false,
                defaultValue: 15m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "klemmrand_mm",
                schema: "material",
                table: "zuschnittvorgabe");

            migrationBuilder.DropColumn(
                name: "pressrand_mm",
                schema: "material",
                table: "zuschnittvorgabe");
        }
    }
}
