using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Auftrag.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Terminindex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_einteilung_mandant_nummer_bestaetigter_termin",
                schema: "auftrag",
                table: "einteilung");

            migrationBuilder.CreateIndex(
                name: "ix_einteilung_mandant_nummer_bestaetigter_termin",
                schema: "auftrag",
                table: "einteilung",
                columns: new[] { "mandant_nummer", "bestaetigter_termin" },
                filter: "NOT erledigt")
                .Annotation("Npgsql:IndexInclude", new[] { "position_id", "auftrag_id" });

            migrationBuilder.CreateIndex(
                name: "ix_einteilung_termin",
                schema: "auftrag",
                table: "einteilung",
                columns: new[] { "mandant_nummer", "bestaetigter_termin" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_einteilung_mandant_nummer_bestaetigter_termin",
                schema: "auftrag",
                table: "einteilung");

            migrationBuilder.DropIndex(
                name: "ix_einteilung_termin",
                schema: "auftrag",
                table: "einteilung");

            migrationBuilder.CreateIndex(
                name: "ix_einteilung_mandant_nummer_bestaetigter_termin",
                schema: "auftrag",
                table: "einteilung",
                columns: new[] { "mandant_nummer", "bestaetigter_termin" },
                filter: "NOT erledigt");
        }
    }
}
