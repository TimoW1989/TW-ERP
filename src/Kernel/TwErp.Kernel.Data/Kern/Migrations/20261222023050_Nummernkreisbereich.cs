using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Kernel.Data.Kern.Migrations
{
    /// <inheritdoc />
    public partial class Nummernkreisbereich : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "bis",
                schema: "kern",
                table: "nummernkreis",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "kern",
                table: "nummernkreis",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<long>(
                name: "von",
                schema: "kern",
                table: "nummernkreis",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "warnschwelle_prozent",
                schema: "kern",
                table: "nummernkreis",
                type: "integer",
                nullable: false,
                defaultValue: 90);

            migrationBuilder.AddCheckConstraint(
                name: "ck_nummernkreis_bereich",
                schema: "kern",
                table: "nummernkreis",
                sql: "bis IS NULL OR (bis >= letzter_wert AND bis >= coalesce(von, 1))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_nummernkreis_bereich",
                schema: "kern",
                table: "nummernkreis");

            migrationBuilder.DropColumn(
                name: "bis",
                schema: "kern",
                table: "nummernkreis");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "kern",
                table: "nummernkreis");

            migrationBuilder.DropColumn(
                name: "von",
                schema: "kern",
                table: "nummernkreis");

            migrationBuilder.DropColumn(
                name: "warnschwelle_prozent",
                schema: "kern",
                table: "nummernkreis");
        }
    }
}
