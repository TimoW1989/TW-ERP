using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Kernel.Data.Benutzer.Migrations
{
    /// <inheritdoc />
    public partial class Durchwahl : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "telefon",
                schema: "benutzer",
                table: "benutzer",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "telefon",
                schema: "benutzer",
                table: "benutzer");
        }
    }
}
