using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Kalkulation.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Verschnittnachweis : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "verschnittmenge",
                schema: "kalkulation",
                table: "materialposition",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "verschnittnachweis",
                schema: "kalkulation",
                table: "materialposition",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "verschnittmenge",
                schema: "kalkulation",
                table: "materialposition");

            migrationBuilder.DropColumn(
                name: "verschnittnachweis",
                schema: "kalkulation",
                table: "materialposition");
        }
    }
}
