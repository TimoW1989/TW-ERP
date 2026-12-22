using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Ressourcen.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Technologien : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "technologie",
                schema: "ressourcen",
                table: "arbeitsplatzgruppe",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "technologien",
                schema: "ressourcen",
                table: "arbeitsplatz",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            // Bestand nur, wo es eindeutig ist: Gruppen, die genau wie eine Technologie heißen (z. B. „Drehen“). Alle anderen
            // bleiben leer; CR01 zeigt sie mit „Technologie fehlt“. Demodaten trägt der Start nach.
            migrationBuilder.Sql("""
                update "ressourcen".arbeitsplatzgruppe g set technologie = k.kennung
                from (values ('drehen', 'drehen'), ('fräsen', 'fraesen'), ('bohren', 'bohren'), ('sägen', 'saegen'), ('hobeln', 'hobeln'),
                    ('lasern', 'lasern'), ('kanten', 'kanten'), ('schweißen', 'schweissen'), ('montieren', 'montieren'),
                    ('spritzguss', 'spritzguss'), ('pulverbeschichten', 'pulverbeschichten'), ('plattenpressen', 'plattenpressen')) as k(name, kennung)
                where lower(trim(g.bezeichnung)) = k.name;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "technologie",
                schema: "ressourcen",
                table: "arbeitsplatzgruppe");

            migrationBuilder.DropColumn(
                name: "technologien",
                schema: "ressourcen",
                table: "arbeitsplatz");
        }
    }
}
