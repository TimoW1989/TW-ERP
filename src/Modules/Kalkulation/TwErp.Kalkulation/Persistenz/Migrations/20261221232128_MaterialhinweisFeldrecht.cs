using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Kalkulation.Persistenz.Migrations
{
    /// <summary>
    /// Der Freitext zum Material nennt Preise und gehört seit Paket R1 zu <c>kalkulation.details.sehen</c>. Einträge im
    /// Änderungsprotokoll tragen ihr Feldrecht selbst: ältere Zeilen bekommen es hier nachträglich.
    /// </summary>
    public partial class MaterialhinweisFeldrecht : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(Feldrecht("'\"kalkulation.details.sehen\"'::jsonb"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(Feldrecht("'null'::jsonb"));
        }

        /// <summary>Setzt <c>berechtigung</c> an jeder Feldzeile „Material.Hinweis“; Reihenfolge und übrige Werte bleiben.</summary>
        private static string Feldrecht(string wert) => $$"""
            update "kalkulation".aenderung a
               set aenderungen = (
                   select jsonb_agg(case when f.e ->> 'feld' = 'Material.Hinweis' then jsonb_set(f.e, '{berechtigung}', {{wert}}) else f.e end order by f.n)
                     from jsonb_array_elements(a.aenderungen) with ordinality as f(e, n))
             where a.aenderungen @> '[{"feld": "Material.Hinweis"}]'::jsonb;
            """;
    }
}
