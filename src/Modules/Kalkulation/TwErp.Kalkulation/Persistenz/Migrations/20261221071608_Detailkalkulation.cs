using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Kalkulation.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Detailkalkulation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "detail",
                schema: "kalkulation",
                table: "arbeitsgang",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "zeiten_uebersteuert",
                schema: "kalkulation",
                table: "arbeitsgang",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "bausteinvorlage",
                schema: "kalkulation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    elemente = table.Column<string>(type: "jsonb", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_bausteinvorlage", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "schnittwert",
                schema: "kalkulation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    werkstoffgruppe = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    bearbeitung = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    schneidstoff = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    vc_m_min = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: false),
                    f_mm_u = table.Column<decimal>(type: "numeric(8,4)", precision: 8, scale: 4, nullable: true),
                    ap_mm = table.Column<decimal>(type: "numeric(8,3)", precision: 8, scale: 3, nullable: true),
                    fz_mm = table.Column<decimal>(type: "numeric(8,4)", precision: 8, scale: 4, nullable: true),
                    zaehne = table.Column<int>(type: "integer", nullable: true),
                    ae_prozent = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: true),
                    herkunft = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    hinweis = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_schnittwert", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_bausteinvorlage_mandant_nummer",
                schema: "kalkulation",
                table: "bausteinvorlage",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_bausteinvorlage_mandant_nummer_name",
                schema: "kalkulation",
                table: "bausteinvorlage",
                columns: new[] { "mandant_nummer", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_schnittwert_mandant_nummer",
                schema: "kalkulation",
                table: "schnittwert",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_schnittwert_mandant_nummer_werkstoffgruppe_bearbeitung_schn~",
                schema: "kalkulation",
                table: "schnittwert",
                columns: new[] { "mandant_nummer", "werkstoffgruppe", "bearbeitung", "schneidstoff" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "bausteinvorlage",
                schema: "kalkulation");

            migrationBuilder.DropTable(
                name: "schnittwert",
                schema: "kalkulation");

            migrationBuilder.DropColumn(
                name: "detail",
                schema: "kalkulation",
                table: "arbeitsgang");

            migrationBuilder.DropColumn(
                name: "zeiten_uebersteuert",
                schema: "kalkulation",
                table: "arbeitsgang");
        }
    }
}
