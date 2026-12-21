using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Ressourcen.Persistenz.Migrations
{
    /// <summary>
    /// Backlog 2d: Modul fertigungsplanung heißt ressourcen. Das Schema zieht vor den Migrationen um (Schemaumzug im Kern);
    /// hier bekommen die Feldberechtigungen im Änderungsprotokoll den neuen Schlüssel, damit Sätze in alten Einträgen
    /// mit <c>ressourcen.saetze.sehen</c> lesbar bleiben. Auf neuen Installationen ändert die Migration nichts.
    /// </summary>
    public partial class Umbenennung : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(Umschreiben("fertigungsplanung.", "ressourcen."));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(Umschreiben("ressourcen.", "fertigungsplanung."));
        }

        /// <summary>Ersetzt das Präfix im Feld <c>berechtigung</c> jeder Feldzeile; Reihenfolge und übrige Werte bleiben.</summary>
        private static string Umschreiben(string alt, string neu) => $$"""
            update "ressourcen".aenderung a
               set aenderungen = (
                   select jsonb_agg(case when f.e ->> 'berechtigung' like '{{alt}}%'
                                         then jsonb_set(f.e, '{berechtigung}', to_jsonb('{{neu}}' || substr(f.e ->> 'berechtigung', {{alt.Length + 1}})))
                                         else f.e end order by f.n)
                     from jsonb_array_elements(a.aenderungen) with ordinality as f(e, n))
             where jsonb_typeof(a.aenderungen) = 'array'
               and exists (select 1 from jsonb_array_elements(a.aenderungen) as g(e) where g.e ->> 'berechtigung' like '{{alt}}%');
            """;
    }
}
