using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Material.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Toleranzvorgaben : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "gehobelt_minus_mm",
                schema: "material",
                table: "einstellung",
                type: "numeric(8,3)",
                precision: 8,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "gehobelt_plus_mm",
                schema: "material",
                table: "einstellung",
                type: "numeric(8,3)",
                precision: 8,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "laenge_breite_norm",
                schema: "material",
                table: "einstellung",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "pressblank_minus_mm",
                schema: "material",
                table: "einstellung",
                type: "numeric(8,3)",
                precision: 8,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "pressblank_plus_mm",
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
                name: "gehobelt_minus_mm",
                schema: "material",
                table: "einstellung");

            migrationBuilder.DropColumn(
                name: "gehobelt_plus_mm",
                schema: "material",
                table: "einstellung");

            migrationBuilder.DropColumn(
                name: "laenge_breite_norm",
                schema: "material",
                table: "einstellung");

            migrationBuilder.DropColumn(
                name: "pressblank_minus_mm",
                schema: "material",
                table: "einstellung");

            migrationBuilder.DropColumn(
                name: "pressblank_plus_mm",
                schema: "material",
                table: "einstellung");
        }
    }
}
