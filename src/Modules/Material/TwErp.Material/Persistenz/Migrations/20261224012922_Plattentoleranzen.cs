using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Material.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Plattentoleranzen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "platte_dick_minus_mm",
                schema: "material",
                table: "einstellung",
                type: "numeric(8,3)",
                precision: 8,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "platte_dick_plus_mm",
                schema: "material",
                table: "einstellung",
                type: "numeric(8,3)",
                precision: 8,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "platte_duenn_bis_mm",
                schema: "material",
                table: "einstellung",
                type: "numeric(8,3)",
                precision: 8,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "platte_duenn_minus_mm",
                schema: "material",
                table: "einstellung",
                type: "numeric(8,3)",
                precision: 8,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "platte_duenn_plus_mm",
                schema: "material",
                table: "einstellung",
                type: "numeric(8,3)",
                precision: 8,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "platte_mittel_bis_mm",
                schema: "material",
                table: "einstellung",
                type: "numeric(8,3)",
                precision: 8,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "platte_mittel_minus_mm",
                schema: "material",
                table: "einstellung",
                type: "numeric(8,3)",
                precision: 8,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "platte_mittel_plus_mm",
                schema: "material",
                table: "einstellung",
                type: "numeric(8,3)",
                precision: 8,
                scale: 3,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "platte_dick_minus_mm",
                schema: "material",
                table: "einstellung");

            migrationBuilder.DropColumn(
                name: "platte_dick_plus_mm",
                schema: "material",
                table: "einstellung");

            migrationBuilder.DropColumn(
                name: "platte_duenn_bis_mm",
                schema: "material",
                table: "einstellung");

            migrationBuilder.DropColumn(
                name: "platte_duenn_minus_mm",
                schema: "material",
                table: "einstellung");

            migrationBuilder.DropColumn(
                name: "platte_duenn_plus_mm",
                schema: "material",
                table: "einstellung");

            migrationBuilder.DropColumn(
                name: "platte_mittel_bis_mm",
                schema: "material",
                table: "einstellung");

            migrationBuilder.DropColumn(
                name: "platte_mittel_minus_mm",
                schema: "material",
                table: "einstellung");

            migrationBuilder.DropColumn(
                name: "platte_mittel_plus_mm",
                schema: "material",
                table: "einstellung");
        }
    }
}
