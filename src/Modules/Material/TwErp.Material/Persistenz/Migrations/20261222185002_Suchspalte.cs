using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Material.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Suchspalte : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_charge_mandant_nummer_nummer",
                schema: "material",
                table: "charge");

            migrationBuilder.DropIndex(
                name: "ix_artikel_mandant_nummer_status",
                schema: "material",
                table: "artikel");

            migrationBuilder.AddColumn<string>(
                name: "suche",
                schema: "material",
                table: "charge",
                type: "text",
                nullable: false,
                computedColumnSql: "lower(translate(coalesce(nummer, '') || E'\\n' || coalesce(artikel_nummer, '') || E'\\n' || coalesce(lieferanten_charge, '') || E'\\n' || coalesce(schmelze, '') || E'\\n' || coalesce(herkunftsbeleg, ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "suche",
                schema: "material",
                table: "artikel",
                type: "text",
                nullable: false,
                computedColumnSql: "lower(translate(coalesce(nummer, '') || E'\\n' || coalesce(altnummer, '') || E'\\n' || coalesce(bezeichnung, '') || E'\\n' || coalesce(sorte, '') || E'\\n' || coalesce(farbe, '') || E'\\n' || coalesce(zeichnungsnummer, '') || E'\\n' || coalesce(kunde, '') || E'\\n' || coalesce(kunden_sachnummer, '') || E'\\n' || coalesce(hersteller_teilenummer, ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "ix_charge_mandant_nummer_nummer",
                schema: "material",
                table: "charge",
                columns: new[] { "mandant_nummer", "nummer" },
                unique: true)
                .Annotation("Npgsql:IndexInclude", new[] { "id" });

            migrationBuilder.CreateIndex(
                name: "ix_charge_suche",
                schema: "material",
                table: "charge",
                column: "suche")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_artikel_mandant_nummer_status_nummer_id",
                schema: "material",
                table: "artikel",
                columns: new[] { "mandant_nummer", "status", "nummer", "id" })
                .Annotation("Npgsql:IndexInclude", new[] { "gesperrt" });

            migrationBuilder.CreateIndex(
                name: "ix_artikel_suche",
                schema: "material",
                table: "artikel",
                column: "suche")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            // Die Tabelle ist neu geschrieben: Statistik gleich nachziehen, sonst plant die Datenbank bis zum nächsten Autovacuum ohne die neuen Spalten.
            migrationBuilder.Sql("ANALYZE \"material\".artikel;");
            migrationBuilder.Sql("ANALYZE \"material\".charge;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_charge_mandant_nummer_nummer",
                schema: "material",
                table: "charge");

            migrationBuilder.DropIndex(
                name: "ix_charge_suche",
                schema: "material",
                table: "charge");

            migrationBuilder.DropIndex(
                name: "ix_artikel_mandant_nummer_status_nummer_id",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropIndex(
                name: "ix_artikel_suche",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "suche",
                schema: "material",
                table: "charge");

            migrationBuilder.DropColumn(
                name: "suche",
                schema: "material",
                table: "artikel");

            migrationBuilder.CreateIndex(
                name: "ix_charge_mandant_nummer_nummer",
                schema: "material",
                table: "charge",
                columns: new[] { "mandant_nummer", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_artikel_mandant_nummer_status",
                schema: "material",
                table: "artikel",
                columns: new[] { "mandant_nummer", "status" });
        }
    }
}
