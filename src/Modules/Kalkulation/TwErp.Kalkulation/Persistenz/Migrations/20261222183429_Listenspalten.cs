using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Kalkulation.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Listenspalten : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "herstellkosten_je_stueck",
                schema: "kalkulation",
                table: "kalkulation",
                type: "numeric",
                nullable: true,
                computedColumnSql: "(schnappschuss ->> 'herstellkostenJeStueck')::numeric",
                stored: true);

            migrationBuilder.AddColumn<decimal>(
                name: "positionswert",
                schema: "kalkulation",
                table: "kalkulation",
                type: "numeric",
                nullable: true,
                computedColumnSql: "(schnappschuss ->> 'positionswert')::numeric",
                stored: true);

            migrationBuilder.AddColumn<decimal>(
                name: "preis_je_preiseinheit",
                schema: "kalkulation",
                table: "kalkulation",
                type: "numeric",
                nullable: true,
                computedColumnSql: "(schnappschuss ->> 'preisJePreiseinheit')::numeric",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "suche",
                schema: "kalkulation",
                table: "kalkulation",
                type: "text",
                nullable: false,
                computedColumnSql: "lower(translate(coalesce(nummer::text, '') || E'\\n' || coalesce(bezeichnung, ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))",
                stored: true);

            migrationBuilder.AddColumn<decimal>(
                name: "verkaufspreis_je_stueck",
                schema: "kalkulation",
                table: "kalkulation",
                type: "numeric",
                nullable: true,
                computedColumnSql: "(schnappschuss ->> 'verkaufspreisJeStueck')::numeric",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "ix_kalkulation_suche",
                schema: "kalkulation",
                table: "kalkulation",
                column: "suche")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            // Die Tabelle ist neu geschrieben: Statistik gleich nachziehen, sonst plant die Datenbank bis zum nächsten Autovacuum ohne die neuen Spalten.
            migrationBuilder.Sql("ANALYZE \"kalkulation\".kalkulation;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_kalkulation_suche",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropColumn(
                name: "herstellkosten_je_stueck",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropColumn(
                name: "positionswert",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropColumn(
                name: "preis_je_preiseinheit",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropColumn(
                name: "suche",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropColumn(
                name: "verkaufspreis_je_stueck",
                schema: "kalkulation",
                table: "kalkulation");
        }
    }
}
