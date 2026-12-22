using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TwErp.Kalkulation.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Versionen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_kalkulation_mandant_nummer_nummer",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.AddColumn<string>(
                name: "aenderungsgrund",
                schema: "kalkulation",
                table: "kalkulation",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "artikel",
                schema: "kalkulation",
                table: "kalkulation",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "freigegeben_am",
                schema: "kalkulation",
                table: "kalkulation",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "freigegeben_von",
                schema: "kalkulation",
                table: "kalkulation",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "kunde",
                schema: "kalkulation",
                table: "kalkulation",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ohne_artikel",
                schema: "kalkulation",
                table: "kalkulation",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "staffelmengen",
                schema: "kalkulation",
                table: "kalkulation",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "status",
                schema: "kalkulation",
                table: "kalkulation",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "InArbeit");

            migrationBuilder.AddColumn<int>(
                name: "versionsnummer",
                schema: "kalkulation",
                table: "kalkulation",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<string>(
                name: "verwerfungsgrund",
                schema: "kalkulation",
                table: "kalkulation",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "zeichnungsindex",
                schema: "kalkulation",
                table: "kalkulation",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "zeichnungsnummer",
                schema: "kalkulation",
                table: "kalkulation",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "teile_je_aufspannung",
                schema: "kalkulation",
                table: "arbeitsgang",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "zeitbezug",
                schema: "kalkulation",
                table: "arbeitsgang",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "JeTeil");

            // Migration M6: der Altbestand wird unverändert Version 1 in Arbeit, ausdrücklich ohne Artikel; Preis und Schnappschuss bleiben.
            migrationBuilder.Sql("UPDATE \"kalkulation\".kalkulation SET aenderungsgrund = 'Übernahme Altbestand', ohne_artikel = true;");

            // Berechnete Spalte neu anlegen statt ändern: so kommt auch ihr Suchindex sicher wieder.
            migrationBuilder.DropColumn(
                name: "suche",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.AddColumn<string>(
                name: "suche",
                schema: "kalkulation",
                table: "kalkulation",
                type: "text",
                nullable: false,
                computedColumnSql: "lower(translate(coalesce(nummer::text, '') || E'\\n' || coalesce(bezeichnung, '') || E'\\n' || coalesce(artikel, '') || E'\\n' || coalesce(zeichnungsnummer, '') || E'\\n' || coalesce(kunde, ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "ix_kalkulation_suche",
                schema: "kalkulation",
                table: "kalkulation",
                column: "suche")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateTable(
                name: "materialposition",
                schema: "kalkulation",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    kalkulation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    artikel = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    werkstoff = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    form = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    mass1 = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: true),
                    mass2 = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: true),
                    mass3 = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: true),
                    laenge = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: true),
                    breite = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: true),
                    endstaerke = table.Column<decimal>(type: "numeric(12,4)", precision: 12, scale: 4, nullable: true),
                    dichte_gcm3 = table.Column<decimal>(type: "numeric(10,5)", precision: 10, scale: 5, nullable: true),
                    teile_je_zuschnitt = table.Column<int>(type: "integer", nullable: false),
                    menge_je_teil = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    verschnitt_prozent = table.Column<decimal>(type: "numeric(9,4)", precision: 9, scale: 4, nullable: false),
                    einheit = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    preis_euro = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    preisherkunft = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    preisstand = table.Column<DateOnly>(type: "date", nullable: true),
                    beigestellt = table.Column<bool>(type: "boolean", nullable: false),
                    kg_je_zuschnitt = table.Column<decimal>(type: "numeric(18,9)", precision: 18, scale: 9, nullable: true),
                    gewichtsweg = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_materialposition", x => x.id);
                    table.ForeignKey(
                        name: "fk_materialposition_kalkulation_kalkulation_id",
                        column: x => x.kalkulation_id,
                        principalSchema: "kalkulation",
                        principalTable: "kalkulation",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "materialrichtpreis",
                schema: "kalkulation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    werkstoff = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    preis_euro = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    stand = table.Column<DateOnly>(type: "date", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_materialrichtpreis", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_kalkulation_freigegeben",
                schema: "kalkulation",
                table: "kalkulation",
                columns: new[] { "mandant_nummer", "nummer" },
                unique: true,
                filter: "status = 'Freigegeben'");

            migrationBuilder.CreateIndex(
                name: "ix_kalkulation_in_arbeit",
                schema: "kalkulation",
                table: "kalkulation",
                columns: new[] { "mandant_nummer", "nummer" },
                unique: true,
                filter: "status = 'InArbeit'");

            migrationBuilder.CreateIndex(
                name: "ix_kalkulation_mandant_nummer_artikel",
                schema: "kalkulation",
                table: "kalkulation",
                columns: new[] { "mandant_nummer", "artikel" });

            migrationBuilder.CreateIndex(
                name: "ix_kalkulation_mandant_nummer_nummer_versionsnummer",
                schema: "kalkulation",
                table: "kalkulation",
                columns: new[] { "mandant_nummer", "nummer", "versionsnummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_materialposition_artikel",
                schema: "kalkulation",
                table: "materialposition",
                column: "artikel");

            migrationBuilder.CreateIndex(
                name: "ix_materialposition_kalkulation_id_position",
                schema: "kalkulation",
                table: "materialposition",
                columns: new[] { "kalkulation_id", "position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_materialrichtpreis_mandant_nummer",
                schema: "kalkulation",
                table: "materialrichtpreis",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_materialrichtpreis_mandant_nummer_werkstoff",
                schema: "kalkulation",
                table: "materialrichtpreis",
                columns: new[] { "mandant_nummer", "werkstoff" },
                unique: true);

            // Die Tabelle ist neu geschrieben: Statistik gleich nachziehen, sonst plant die Datenbank bis zum nächsten Autovacuum ohne die neuen Spalten.
            migrationBuilder.Sql("ANALYZE \"kalkulation\".kalkulation;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Ohne Versionen gilt je Nummer nur die neueste.
            migrationBuilder.Sql("DELETE FROM \"kalkulation\".kalkulation a USING \"kalkulation\".kalkulation b WHERE a.mandant_nummer = b.mandant_nummer AND a.nummer = b.nummer AND a.versionsnummer < b.versionsnummer;");

            // Berechnete Spalte neu anlegen statt ändern: so kommt auch ihr Suchindex sicher wieder.
            migrationBuilder.DropColumn(
                name: "suche",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.AddColumn<string>(
                name: "suche",
                schema: "kalkulation",
                table: "kalkulation",
                type: "text",
                nullable: false,
                computedColumnSql: "lower(translate(coalesce(nummer::text, '') || E'\\n' || coalesce(bezeichnung, ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "ix_kalkulation_suche",
                schema: "kalkulation",
                table: "kalkulation",
                column: "suche")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.DropTable(
                name: "materialposition",
                schema: "kalkulation");

            migrationBuilder.DropTable(
                name: "materialrichtpreis",
                schema: "kalkulation");

            migrationBuilder.DropIndex(
                name: "ix_kalkulation_freigegeben",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropIndex(
                name: "ix_kalkulation_in_arbeit",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropIndex(
                name: "ix_kalkulation_mandant_nummer_artikel",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropIndex(
                name: "ix_kalkulation_mandant_nummer_nummer_versionsnummer",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropColumn(
                name: "aenderungsgrund",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropColumn(
                name: "artikel",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropColumn(
                name: "freigegeben_am",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropColumn(
                name: "freigegeben_von",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropColumn(
                name: "kunde",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropColumn(
                name: "ohne_artikel",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropColumn(
                name: "staffelmengen",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropColumn(
                name: "status",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropColumn(
                name: "versionsnummer",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropColumn(
                name: "verwerfungsgrund",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropColumn(
                name: "zeichnungsindex",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropColumn(
                name: "zeichnungsnummer",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropColumn(
                name: "teile_je_aufspannung",
                schema: "kalkulation",
                table: "arbeitsgang");

            migrationBuilder.DropColumn(
                name: "zeitbezug",
                schema: "kalkulation",
                table: "arbeitsgang");

            migrationBuilder.CreateIndex(
                name: "ix_kalkulation_mandant_nummer_nummer",
                schema: "kalkulation",
                table: "kalkulation",
                columns: new[] { "mandant_nummer", "nummer" },
                unique: true);
        }
    }
}
