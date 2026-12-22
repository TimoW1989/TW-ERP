using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Material.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class SperrgrundWerkstofftext : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "erfasst_von",
                schema: "material",
                table: "artikel",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "sperrgrund",
                schema: "material",
                table: "artikel",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "werkstoff_text",
                schema: "material",
                table: "artikel",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            Erfasser(migrationBuilder);
        }

        /// <summary>
        /// Offene Vorartikel aller Mandanten bekommen ihren Erfasser aus dem Änderungsprotokoll, damit er sie berichtigen darf.
        /// Vorhandene Sperren bleiben ohne Grund gültig, Werkstoffe bleiben zugeordnet; sonst ändert sich nichts.
        /// </summary>
        private static void Erfasser(MigrationBuilder migrationBuilder) =>
            migrationBuilder.Sql("""
                UPDATE "material".artikel a SET erfasst_von = p.benutzer_id
                FROM (SELECT DISTINCT ON (mandant_nummer, objektschluessel) mandant_nummer, objektschluessel, benutzer_id
                      FROM "material".aenderung WHERE objektart = 'Artikel' AND aktion = 'Angelegt'
                      ORDER BY mandant_nummer, objektschluessel, zeit DESC) p
                WHERE a.status = 'Vorartikel' AND p.mandant_nummer = a.mandant_nummer AND p.objektschluessel = a.nummer;
                """);

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "erfasst_von",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "sperrgrund",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "werkstoff_text",
                schema: "material",
                table: "artikel");
        }
    }
}
