using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Material.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class ChargenUeberbuchung : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ueberbuchungsgrund",
                schema: "material",
                table: "chargenbezug",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ueberbuchungsgrund",
                schema: "material",
                table: "chargenbezug");
        }
    }
}
