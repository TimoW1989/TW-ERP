using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Kalkulation.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Ansprechpartner : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ansprechpartner",
                schema: "kalkulation",
                table: "anfrage",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ansprechpartner",
                schema: "kalkulation",
                table: "anfrage");
        }
    }
}
