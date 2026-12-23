using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Material.Persistenz.Migrations
{
    /// <summary>
    /// Gespeicherte Artikelbezeichnungen: „(Rezyklat)“ heißt „(Regenerat)“, in allen Mandanten. Sonst ändert sich nichts, auch nicht das Kennzeichen
    /// <c>rezyklat</c>. Belege tragen ihre eigene Bezeichnung und bleiben, wie sie sind. Wäre der Text ein Zeichen zu lang, bleibt der alte.
    /// </summary>
    public partial class Regenerat : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE "material".artikel SET bezeichnung = replace(bezeichnung, '(Rezyklat)', '(Regenerat)')
                WHERE bezeichnung LIKE '%(Rezyklat)%' AND length(replace(bezeichnung, '(Rezyklat)', '(Regenerat)')) <= 120;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Bleibt: Beide Wörter sind auch im alten Stand gültige Bezeichnungen, und von Hand geschriebenes „(Regenerat)“ ginge sonst verloren.
        }
    }
}
