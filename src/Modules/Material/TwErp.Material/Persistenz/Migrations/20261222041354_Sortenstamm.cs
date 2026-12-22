using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Material.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Sortenstamm : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "dickentoleranz_mm",
                schema: "material",
                table: "artikel",
                type: "numeric(8,3)",
                precision: 8,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "hersteller_teilenummer",
                schema: "material",
                table: "artikel",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "kantenausfuehrung",
                schema: "material",
                table: "artikel",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "sorte",
                schema: "material",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    werkstoff_id = table.Column<Guid>(type: "uuid", nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    neuware = table.Column<bool>(type: "boolean", nullable: false),
                    farben = table.Column<string>(type: "text", nullable: true),
                    gesperrt = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sorte", x => x.id);
                    table.ForeignKey(
                        name: "fk_sorte_werkstoff_werkstoff_id",
                        column: x => x.werkstoff_id,
                        principalSchema: "material",
                        principalTable: "werkstoff",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_sorte_werkstoff_id_bezeichnung",
                schema: "material",
                table: "sorte",
                columns: new[] { "werkstoff_id", "bezeichnung" },
                unique: true);

            Bestandsdaten(migrationBuilder);
        }

        /// <summary>
        /// Sortenstamm aus den Sorten, die Kunststoffartikel heute als Freitext tragen, in allen Mandanten. Artikel bleiben
        /// unberührt (Sorte, Farbe und Kennzeichen). Neuware ist nur, was die bisherige Regel „Sorte REIN“ dazu machte und an
        /// keinem Artikel anders steht; alles andere zählt für neue Artikel als Rezyklat, bis es jemand in MW02 kennzeichnet.
        /// </summary>
        private static void Bestandsdaten(MigrationBuilder migrationBuilder) =>
            migrationBuilder.Sql("""
                INSERT INTO "material".sorte (id, werkstoff_id, bezeichnung, neuware, farben, gesperrt)
                SELECT gen_random_uuid(), werkstoff_id, mode() WITHIN GROUP (ORDER BY sorte),
                    bool_and(rezyklat = 'Neuware' AND sorte ~* '(^|[ /,()-])rein($|[ /,()-])'),
                    array_to_string((array_agg(DISTINCT farbe) FILTER (WHERE farbe <> '' AND strpos(farbe, ';') = 0))[1:30], '; '), false
                FROM (
                    SELECT a.werkstoff_id, btrim(a.sorte) AS sorte, btrim(a.farbe) AS farbe, a.rezyklat,
                        translate(lower(regexp_replace(a.sorte, '[\s\u00A0-]', '', 'g')), 'ÄÖÜ', 'äöü') AS schluessel
                    FROM "material".artikel a JOIN "material".werkstoff w ON w.id = a.werkstoff_id
                    WHERE w.art = 'Kunststoff' AND a.sorte IS NOT NULL) x
                WHERE schluessel <> ''
                GROUP BY werkstoff_id, schluessel;
                """);

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "sorte",
                schema: "material");

            migrationBuilder.DropColumn(
                name: "dickentoleranz_mm",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "hersteller_teilenummer",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "kantenausfuehrung",
                schema: "material",
                table: "artikel");
        }
    }
}
