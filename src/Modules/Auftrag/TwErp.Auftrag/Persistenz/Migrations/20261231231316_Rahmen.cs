using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Auftrag.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Rahmen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "mindestabruf",
                schema: "auftrag",
                table: "position",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "abrufgrund",
                schema: "auftrag",
                table: "auftrag",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "abrufnummer",
                schema: "auftrag",
                table: "auftrag",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "mindermenge_je_abruf",
                schema: "auftrag",
                table: "auftrag",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "abrufsuche",
                schema: "auftrag",
                table: "auftrag",
                type: "text",
                nullable: false,
                computedColumnSql: "lower(translate(coalesce(rahmen, '') || E'\\n' || coalesce(abrufnummer, '') || E'\\n' || coalesce(translate(abrufnummer, '-./_:+()#,', ''), ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "ix_auftrag_abrufsuche",
                schema: "auftrag",
                table: "auftrag",
                column: "abrufsuche")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_auftrag_abrufsuche",
                schema: "auftrag",
                table: "auftrag");

            migrationBuilder.DropColumn(
                name: "abrufsuche",
                schema: "auftrag",
                table: "auftrag");

            migrationBuilder.DropColumn(
                name: "mindestabruf",
                schema: "auftrag",
                table: "position");

            migrationBuilder.DropColumn(
                name: "abrufgrund",
                schema: "auftrag",
                table: "auftrag");

            migrationBuilder.DropColumn(
                name: "abrufnummer",
                schema: "auftrag",
                table: "auftrag");

            migrationBuilder.DropColumn(
                name: "mindermenge_je_abruf",
                schema: "auftrag",
                table: "auftrag");
        }
    }
}
