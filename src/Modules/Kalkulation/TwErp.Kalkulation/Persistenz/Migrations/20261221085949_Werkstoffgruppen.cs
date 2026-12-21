using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Kalkulation.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Werkstoffgruppen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // P (Stahl) und N (NE-Metalle) sind feiner aufgeteilt. Bisherige Werte entsprechen P2 (C45) bzw. N1 (Alu-Knetlegierung),
            // eigene Werte (Herkunft Firma) bleiben erhalten. Die übrigen Untergruppen ergänzt „Fehlende Richtwerte ergänzen“ (Demo: beim Start).
            migrationBuilder.Sql("""
                update "kalkulation".schnittwert set werkstoffgruppe = 'P2' where werkstoffgruppe = 'P';
                update "kalkulation".schnittwert set werkstoffgruppe = 'N1' where werkstoffgruppe = 'N';
                update "kalkulation".arbeitsgang set detail = jsonb_set(detail, '{kopf,werkstoffgruppe}', '"P2"')
                    where detail is not null and detail->'kopf'->>'werkstoffgruppe' = 'P';
                update "kalkulation".arbeitsgang set detail = jsonb_set(detail, '{kopf,werkstoffgruppe}', '"N1"')
                    where detail is not null and detail->'kopf'->>'werkstoffgruppe' = 'N';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Zurück auf die Hauptgruppen: P2/N1 werden wieder P/N, die übrigen Untergruppen entfallen.
            migrationBuilder.Sql("""
                delete from "kalkulation".schnittwert where werkstoffgruppe in ('P1', 'P3', 'P4', 'N2', 'N3');
                update "kalkulation".schnittwert set werkstoffgruppe = 'P' where werkstoffgruppe = 'P2';
                update "kalkulation".schnittwert set werkstoffgruppe = 'N' where werkstoffgruppe = 'N1';
                update "kalkulation".arbeitsgang set detail = jsonb_set(detail, '{kopf,werkstoffgruppe}', '"P"')
                    where detail is not null and detail->'kopf'->>'werkstoffgruppe' in ('P1', 'P2', 'P3', 'P4');
                update "kalkulation".arbeitsgang set detail = jsonb_set(detail, '{kopf,werkstoffgruppe}', '"N"')
                    where detail is not null and detail->'kopf'->>'werkstoffgruppe' in ('N1', 'N2', 'N3');
                """);
        }
    }
}
