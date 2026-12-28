using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Auftrag.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class AuftragssucheUndTeilbestellung : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_auftrag_angebot",
                schema: "auftrag",
                table: "auftrag");

            migrationBuilder.AddColumn<int>(
                name: "angebotsbestellung",
                schema: "auftrag",
                table: "auftrag",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<string>(
                name: "suche",
                schema: "auftrag",
                table: "position",
                type: "text",
                nullable: false,
                computedColumnSql: "lower(translate(coalesce(artikel, '') || E'\\n' || coalesce(zeichnungsnummer, '') || E'\\n' || coalesce(bezeichnung, '') || E'\\n' || coalesce(bezeichnung_en, '') || E'\\n' || coalesce(kunden_sachnummer, '') || E'\\n' || coalesce(translate(zeichnungsnummer, '-./_:+()#,', ''), '') || E'\\n' || coalesce(translate(kunden_sachnummer, '-./_:+()#,', ''), ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))",
                stored: true);

            // Die berechnete Spalte entsteht neu; ihr Index ginge dabei still verloren.
            migrationBuilder.DropIndex(
                name: "ix_auftrag_suche",
                schema: "auftrag",
                table: "auftrag");

            migrationBuilder.AlterColumn<string>(
                name: "suche",
                schema: "auftrag",
                table: "auftrag",
                type: "text",
                nullable: false,
                computedColumnSql: "lower(translate(coalesce(nummer, '') || E'\\n' || coalesce(kunde, '') || E'\\n' || coalesce(partner, '') || E'\\n' || coalesce(bestellnummer, '') || E'\\n' || coalesce(angebot, '') || E'\\n' || coalesce(translate(bestellnummer, '-./_:+()#,', ''), ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))",
                stored: true,
                oldClrType: typeof(string),
                oldType: "text",
                oldComputedColumnSql: "lower(translate(coalesce(nummer, '') || E'\\n' || coalesce(kunde, '') || E'\\n' || coalesce(partner, '') || E'\\n' || coalesce(bestellnummer, '') || E'\\n' || coalesce(angebot, ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))",
                oldStored: true);

            migrationBuilder.CreateIndex(
                name: "ix_auftrag_suche",
                schema: "auftrag",
                table: "auftrag",
                column: "suche")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.AddColumn<string>(
                name: "bestellersuche",
                schema: "auftrag",
                table: "auftrag",
                type: "text",
                nullable: false,
                computedColumnSql: "lower(translate(coalesce(besteller, ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "ix_position_suche",
                schema: "auftrag",
                table: "position",
                column: "suche")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_auftrag_angebot",
                schema: "auftrag",
                table: "auftrag",
                columns: new[] { "mandant_nummer", "angebot", "angebotsbestellung" },
                unique: true,
                filter: "angebot IS NOT NULL AND status <> 'Storniert'");

            migrationBuilder.CreateIndex(
                name: "ix_auftrag_bestellersuche",
                schema: "auftrag",
                table: "auftrag",
                column: "bestellersuche")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_position_suche",
                schema: "auftrag",
                table: "position");

            migrationBuilder.DropIndex(
                name: "ix_auftrag_angebot",
                schema: "auftrag",
                table: "auftrag");

            migrationBuilder.DropIndex(
                name: "ix_auftrag_bestellersuche",
                schema: "auftrag",
                table: "auftrag");

            migrationBuilder.DropColumn(
                name: "suche",
                schema: "auftrag",
                table: "position");

            migrationBuilder.DropColumn(
                name: "bestellersuche",
                schema: "auftrag",
                table: "auftrag");

            migrationBuilder.DropColumn(
                name: "angebotsbestellung",
                schema: "auftrag",
                table: "auftrag");

            // Die berechnete Spalte entsteht neu; ihr Index ginge dabei still verloren.
            migrationBuilder.DropIndex(
                name: "ix_auftrag_suche",
                schema: "auftrag",
                table: "auftrag");

            migrationBuilder.AlterColumn<string>(
                name: "suche",
                schema: "auftrag",
                table: "auftrag",
                type: "text",
                nullable: false,
                computedColumnSql: "lower(translate(coalesce(nummer, '') || E'\\n' || coalesce(kunde, '') || E'\\n' || coalesce(partner, '') || E'\\n' || coalesce(bestellnummer, '') || E'\\n' || coalesce(angebot, ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))",
                stored: true,
                oldClrType: typeof(string),
                oldType: "text",
                oldComputedColumnSql: "lower(translate(coalesce(nummer, '') || E'\\n' || coalesce(kunde, '') || E'\\n' || coalesce(partner, '') || E'\\n' || coalesce(bestellnummer, '') || E'\\n' || coalesce(angebot, '') || E'\\n' || coalesce(translate(bestellnummer, '-./_:+()#,', ''), ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))",
                oldStored: true);

            migrationBuilder.CreateIndex(
                name: "ix_auftrag_suche",
                schema: "auftrag",
                table: "auftrag",
                column: "suche")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_auftrag_angebot",
                schema: "auftrag",
                table: "auftrag",
                columns: new[] { "mandant_nummer", "angebot" },
                unique: true,
                filter: "angebot IS NOT NULL AND status <> 'Storniert'");
        }
    }
}
