using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Ressourcen.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Pressen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "format_breite_mm",
                schema: "ressourcen",
                table: "betriebsmittel",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "format_laenge_mm",
                schema: "ressourcen",
                table: "betriebsmittel",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "press_dicke_bis_mm",
                schema: "ressourcen",
                table: "arbeitsplatz",
                type: "numeric(5,1)",
                precision: 5,
                scale: 1,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "press_dicke_von_mm",
                schema: "ressourcen",
                table: "arbeitsplatz",
                type: "numeric(5,1)",
                precision: 5,
                scale: 1,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "press_etagen",
                schema: "ressourcen",
                table: "arbeitsplatz",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "presszeit",
                schema: "ressourcen",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    werkstoff = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    presse = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    dicke_von_mm = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: false),
                    dicke_bis_mm = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: false),
                    vorbereitung_min = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: false),
                    heizen_min = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: false),
                    halten_min = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: false),
                    kuehlen_min = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: false),
                    entnahme_min = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: false),
                    bemerkung = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_presszeit", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_presszeit_mandant_nummer",
                schema: "ressourcen",
                table: "presszeit",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_presszeit_mandant_nummer_werkstoff_presse_dicke_von_mm",
                schema: "ressourcen",
                table: "presszeit",
                columns: new[] { "mandant_nummer", "werkstoff", "presse", "dicke_von_mm" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "presszeit",
                schema: "ressourcen");

            migrationBuilder.DropColumn(
                name: "format_breite_mm",
                schema: "ressourcen",
                table: "betriebsmittel");

            migrationBuilder.DropColumn(
                name: "format_laenge_mm",
                schema: "ressourcen",
                table: "betriebsmittel");

            migrationBuilder.DropColumn(
                name: "press_dicke_bis_mm",
                schema: "ressourcen",
                table: "arbeitsplatz");

            migrationBuilder.DropColumn(
                name: "press_dicke_von_mm",
                schema: "ressourcen",
                table: "arbeitsplatz");

            migrationBuilder.DropColumn(
                name: "press_etagen",
                schema: "ressourcen",
                table: "arbeitsplatz");
        }
    }
}
