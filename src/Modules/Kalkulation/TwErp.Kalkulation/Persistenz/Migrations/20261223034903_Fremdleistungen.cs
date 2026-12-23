using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TwErp.Kalkulation.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Fremdleistungen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "fremd_art",
                schema: "kalkulation",
                table: "arbeitsgang",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "fremd_lieferantennummer",
                schema: "kalkulation",
                table: "arbeitsgang",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "fremd_preisquelle",
                schema: "kalkulation",
                table: "arbeitsgang",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "fremd_preisstand",
                schema: "kalkulation",
                table: "arbeitsgang",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "fremd_staffel",
                schema: "kalkulation",
                table: "arbeitsgang",
                type: "jsonb",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "arbeitsgangfolge",
                schema: "kalkulation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    verfahren = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_arbeitsgangfolge", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "fremdleistungsart",
                schema: "kalkulation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    kennung = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    suchbegriffe = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    gesperrt = table.Column<bool>(type: "boolean", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_fremdleistungsart", x => x.id);
                    table.UniqueConstraint("ak_fremdleistungsart_mandant_nummer_kennung", x => new { x.mandant_nummer, x.kennung });
                });

            migrationBuilder.CreateTable(
                name: "arbeitsgangfolgezeile",
                schema: "kalkulation",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    folge_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    nummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    arbeitsplatz = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    ruestzeit_min = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: false),
                    stueckzeit_min = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: true),
                    bedienanteil = table.Column<decimal>(type: "numeric(8,4)", precision: 8, scale: 4, nullable: false),
                    zeitbezug = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    teile_je_aufspannung = table.Column<int>(type: "integer", nullable: true),
                    fremd_art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_arbeitsgangfolgezeile", x => x.id);
                    table.ForeignKey(
                        name: "fk_arbeitsgangfolgezeile_arbeitsgangfolge_folge_id",
                        column: x => x.folge_id,
                        principalSchema: "kalkulation",
                        principalTable: "arbeitsgangfolge",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "fremdleistungspreis",
                schema: "kalkulation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    lieferant = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    lieferantennummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    basis = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    mindestpreis_euro = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    transport_euro = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    lieferzeit_at = table.Column<int>(type: "integer", nullable: true),
                    stand = table.Column<DateOnly>(type: "date", nullable: false),
                    gueltig_ab = table.Column<DateOnly>(type: "date", nullable: true),
                    gueltig_bis = table.Column<DateOnly>(type: "date", nullable: true),
                    bemerkung = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_fremdleistungspreis", x => x.id);
                    table.ForeignKey(
                        name: "fk_fremdleistungspreis_fremdleistungsart_mandant_nummer_art",
                        columns: x => new { x.mandant_nummer, x.art },
                        principalSchema: "kalkulation",
                        principalTable: "fremdleistungsart",
                        principalColumns: new[] { "mandant_nummer", "kennung" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "fremdleistungsstaffel",
                schema: "kalkulation",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    preis_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ab_menge = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    preis_euro = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_fremdleistungsstaffel", x => x.id);
                    table.ForeignKey(
                        name: "fk_fremdleistungsstaffel_fremdleistungspreis_preis_id",
                        column: x => x.preis_id,
                        principalSchema: "kalkulation",
                        principalTable: "fremdleistungspreis",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_arbeitsgang_fremd_art",
                schema: "kalkulation",
                table: "arbeitsgang",
                column: "fremd_art");

            migrationBuilder.CreateIndex(
                name: "ix_arbeitsgangfolge_mandant_nummer",
                schema: "kalkulation",
                table: "arbeitsgangfolge",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_arbeitsgangfolge_mandant_nummer_bezeichnung",
                schema: "kalkulation",
                table: "arbeitsgangfolge",
                columns: new[] { "mandant_nummer", "bezeichnung" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_arbeitsgangfolgezeile_folge_id_position",
                schema: "kalkulation",
                table: "arbeitsgangfolgezeile",
                columns: new[] { "folge_id", "position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_fremdleistungsart_mandant_nummer",
                schema: "kalkulation",
                table: "fremdleistungsart",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_fremdleistungspreis_mandant_nummer",
                schema: "kalkulation",
                table: "fremdleistungspreis",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_fremdleistungspreis_mandant_nummer_art",
                schema: "kalkulation",
                table: "fremdleistungspreis",
                columns: new[] { "mandant_nummer", "art" });

            migrationBuilder.CreateIndex(
                name: "ix_fremdleistungsstaffel_preis_id_ab_menge",
                schema: "kalkulation",
                table: "fremdleistungsstaffel",
                columns: new[] { "preis_id", "ab_menge" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "arbeitsgangfolgezeile",
                schema: "kalkulation");

            migrationBuilder.DropTable(
                name: "fremdleistungsstaffel",
                schema: "kalkulation");

            migrationBuilder.DropTable(
                name: "arbeitsgangfolge",
                schema: "kalkulation");

            migrationBuilder.DropTable(
                name: "fremdleistungspreis",
                schema: "kalkulation");

            migrationBuilder.DropTable(
                name: "fremdleistungsart",
                schema: "kalkulation");

            migrationBuilder.DropIndex(
                name: "ix_arbeitsgang_fremd_art",
                schema: "kalkulation",
                table: "arbeitsgang");

            migrationBuilder.DropColumn(
                name: "fremd_art",
                schema: "kalkulation",
                table: "arbeitsgang");

            migrationBuilder.DropColumn(
                name: "fremd_lieferantennummer",
                schema: "kalkulation",
                table: "arbeitsgang");

            migrationBuilder.DropColumn(
                name: "fremd_preisquelle",
                schema: "kalkulation",
                table: "arbeitsgang");

            migrationBuilder.DropColumn(
                name: "fremd_preisstand",
                schema: "kalkulation",
                table: "arbeitsgang");

            migrationBuilder.DropColumn(
                name: "fremd_staffel",
                schema: "kalkulation",
                table: "arbeitsgang");
        }
    }
}
