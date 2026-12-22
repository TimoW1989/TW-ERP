using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Kalkulation.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Fraesrichtwerte : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Fräsrichtwerte für Aluminium und Kunststoff waren aus Stahl abgeleitet (fz viel zu klein). Eigene Werte (Herkunft Firma) bleiben;
            // neue Zeilen („Fräsen Schlichten“) ergänzt „Fehlende Richtwerte ergänzen“ (Demo: beim Start), bis dahin gilt der mitgelieferte Wert.
            migrationBuilder.Sql("""
                update "kalkulation".schnittwert s set vc_m_min = r.vc, fz_mm = r.fz, ap_mm = r.ap, zaehne = r.z, geaendert_am = now(), version = s.version + 1
                from (values
                    ('N1', 'planfraesen', 'HM', 660, 0.225, 3, 5), ('N1', 'planfraesen', 'HSS', 105, 0.15, 2.25, 10),
                    ('N1', 'umfangsfraesen', 'HM', 480, 0.09, 12, 3), ('N1', 'umfangsfraesen', 'HSS', 90, 0.06, 7.5, 3),
                    ('N1', 'nutfraesen', 'HM', 420, 0.06, 6, 3), ('N1', 'nutfraesen', 'HSS', 75, 0.045, 3, 2),
                    ('N2', 'planfraesen', 'HM', 440, 0.195, 2.4, 5), ('N2', 'planfraesen', 'HSS', 70, 0.13, 1.8, 10),
                    ('N2', 'umfangsfraesen', 'HM', 320, 0.078, 9.6, 3), ('N2', 'umfangsfraesen', 'HSS', 60, 0.052, 6, 3),
                    ('N2', 'nutfraesen', 'HM', 280, 0.052, 4.8, 3), ('N2', 'nutfraesen', 'HSS', 50, 0.039, 2.4, 2),
                    ('KW', 'planfraesen', 'HM', 550, 0.375, 3, 5), ('KW', 'planfraesen', 'HSS', 90, 0.25, 2.25, 10),
                    ('KW', 'umfangsfraesen', 'HM', 400, 0.15, 12, 2), ('KW', 'umfangsfraesen', 'HSS', 75, 0.1, 7.5, 2),
                    ('KW', 'nutfraesen', 'HM', 350, 0.1, 6, 2), ('KW', 'nutfraesen', 'HSS', 65, 0.075, 3, 2),
                    ('KT', 'planfraesen', 'HM', 440, 0.3, 3, 5), ('KT', 'planfraesen', 'HSS', 70, 0.2, 2.25, 10),
                    ('KT', 'umfangsfraesen', 'HM', 320, 0.12, 12, 2), ('KT', 'umfangsfraesen', 'HSS', 60, 0.08, 7.5, 2),
                    ('KT', 'nutfraesen', 'HM', 280, 0.08, 6, 2), ('KT', 'nutfraesen', 'HSS', 50, 0.06, 3, 2)
                ) as r(gruppe, bearbeitung, schneidstoff, vc, fz, ap, z)
                where s.herkunft = 'Richtwert' and s.werkstoffgruppe = r.gruppe and s.bearbeitung = r.bearbeitung and s.schneidstoff = r.schneidstoff;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                update "kalkulation".schnittwert s set vc_m_min = r.vc, fz_mm = r.fz, ap_mm = r.ap, zaehne = r.z, geaendert_am = now(), version = s.version + 1
                from (values
                    ('N1', 'planfraesen', 'HM', 660, 0.18, 3, 5), ('N1', 'planfraesen', 'HSS', 105, 0.12, 2.25, 10),
                    ('N1', 'umfangsfraesen', 'HM', 480, 0.072, 12, 4), ('N1', 'umfangsfraesen', 'HSS', 90, 0.048, 7.5, 3),
                    ('N1', 'nutfraesen', 'HM', 420, 0.048, 6, 3), ('N1', 'nutfraesen', 'HSS', 75, 0.036, 3, 2),
                    ('N2', 'planfraesen', 'HM', 440, 0.165, 2.4, 5), ('N2', 'planfraesen', 'HSS', 70, 0.11, 1.8, 10),
                    ('N2', 'umfangsfraesen', 'HM', 320, 0.066, 9.6, 4), ('N2', 'umfangsfraesen', 'HSS', 60, 0.044, 6, 3),
                    ('N2', 'nutfraesen', 'HM', 280, 0.044, 4.8, 3), ('N2', 'nutfraesen', 'HSS', 50, 0.033, 2.4, 2),
                    ('KW', 'planfraesen', 'HM', 330, 0.12, 2.4, 5), ('KW', 'planfraesen', 'HSS', 55, 0.08, 1.8, 10),
                    ('KW', 'umfangsfraesen', 'HM', 240, 0.048, 9.6, 4), ('KW', 'umfangsfraesen', 'HSS', 45, 0.032, 6, 3),
                    ('KW', 'nutfraesen', 'HM', 210, 0.032, 4.8, 3), ('KW', 'nutfraesen', 'HSS', 40, 0.024, 2.4, 2),
                    ('KT', 'planfraesen', 'HM', 275, 0.12, 2.4, 5), ('KT', 'planfraesen', 'HSS', 45, 0.08, 1.8, 10),
                    ('KT', 'umfangsfraesen', 'HM', 200, 0.048, 9.6, 4), ('KT', 'umfangsfraesen', 'HSS', 40, 0.032, 6, 3),
                    ('KT', 'nutfraesen', 'HM', 175, 0.032, 4.8, 3), ('KT', 'nutfraesen', 'HSS', 30, 0.024, 2.4, 2)
                ) as r(gruppe, bearbeitung, schneidstoff, vc, fz, ap, z)
                where s.herkunft = 'Richtwert' and s.werkstoffgruppe = r.gruppe and s.bearbeitung = r.bearbeitung and s.schneidstoff = r.schneidstoff;
                """);
        }
    }
}
