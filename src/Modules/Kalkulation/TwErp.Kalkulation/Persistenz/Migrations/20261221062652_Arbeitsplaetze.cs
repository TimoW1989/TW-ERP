using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Kalkulation.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Arbeitsplaetze : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "nummer",
                schema: "kalkulation",
                table: "kalkulation",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "arbeitsplatz",
                schema: "kalkulation",
                table: "arbeitsgang",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "satz_uebersteuert",
                schema: "kalkulation",
                table: "arbeitsgang",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Bestehende Kalkulationen je Mandant nach Anlagedatum durchnummerieren.
            migrationBuilder.Sql("""
                update "kalkulation".kalkulation k set nummer = n.nr
                from (select id, row_number() over (partition by mandant_nummer order by erstellt_am, id) as nr
                      from "kalkulation".kalkulation) n
                where k.id = n.id
                """);

            migrationBuilder.CreateIndex(
                name: "ix_kalkulation_mandant_nummer_nummer",
                schema: "kalkulation",
                table: "kalkulation",
                columns: new[] { "mandant_nummer", "nummer" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_kalkulation_mandant_nummer_nummer",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropColumn(
                name: "nummer",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropColumn(
                name: "arbeitsplatz",
                schema: "kalkulation",
                table: "arbeitsgang");

            migrationBuilder.DropColumn(
                name: "satz_uebersteuert",
                schema: "kalkulation",
                table: "arbeitsgang");
        }
    }
}
