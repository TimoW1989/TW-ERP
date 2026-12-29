using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Kalkulation.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Stammanteil : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "angelegt",
                schema: "kalkulation",
                table: "anfrageposition",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "angelegt",
                schema: "kalkulation",
                table: "anfrageposition");
        }
    }
}
