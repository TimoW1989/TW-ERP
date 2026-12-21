using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Ressourcen.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class EnergieGetrennt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "energie_getrennt",
                schema: "ressourcen",
                table: "arbeitsplatz",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "energie_getrennt",
                schema: "ressourcen",
                table: "arbeitsplatz");
        }
    }
}
