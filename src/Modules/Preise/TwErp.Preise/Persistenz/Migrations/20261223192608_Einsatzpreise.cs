using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Preise.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Einsatzpreise : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "einsatzuebernahme",
                schema: "preise",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    quelle = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    anzahl = table.Column<int>(type: "integer", nullable: false),
                    erstellt_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    zurueckgenommen_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_einsatzuebernahme", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "einsatzpreis",
                schema: "preise",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    schluessel = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    protokollschluessel = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    artikel = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    werkstoff = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    sorte = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    form = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    dicke_von = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    dicke_bis = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    einheit = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    preismenge = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    preis = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    gueltig_ab = table.Column<DateOnly>(type: "date", nullable: false),
                    gueltig_bis = table.Column<DateOnly>(type: "date", nullable: true),
                    bemerkung = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    lauf_id = table.Column<Guid>(type: "uuid", nullable: true),
                    suche = table.Column<string>(type: "text", nullable: false, computedColumnSql: "lower(translate(coalesce(protokollschluessel, '') || E'\\n' || coalesce(bemerkung, ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))", stored: true),
                    geaendert_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_einsatzpreis", x => x.id);
                    table.ForeignKey(
                        name: "fk_einsatzpreis_einsatzuebernahme_lauf_id",
                        column: x => x.lauf_id,
                        principalSchema: "preise",
                        principalTable: "einsatzuebernahme",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_einsatzpreis_artikel",
                schema: "preise",
                table: "einsatzpreis",
                column: "artikel",
                filter: "artikel IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_einsatzpreis_lauf_id",
                schema: "preise",
                table: "einsatzpreis",
                column: "lauf_id");

            migrationBuilder.CreateIndex(
                name: "ix_einsatzpreis_mandant_nummer",
                schema: "preise",
                table: "einsatzpreis",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_einsatzpreis_mandant_nummer_schluessel_gueltig_ab",
                schema: "preise",
                table: "einsatzpreis",
                columns: new[] { "mandant_nummer", "schluessel", "gueltig_ab" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_einsatzpreis_mandant_nummer_werkstoff",
                schema: "preise",
                table: "einsatzpreis",
                columns: new[] { "mandant_nummer", "werkstoff" });

            migrationBuilder.CreateIndex(
                name: "ix_einsatzpreis_suche",
                schema: "preise",
                table: "einsatzpreis",
                column: "suche")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_einsatzuebernahme_aktiv",
                schema: "preise",
                table: "einsatzuebernahme",
                column: "mandant_nummer",
                unique: true,
                filter: "zurueckgenommen_am IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "einsatzpreis",
                schema: "preise");

            migrationBuilder.DropTable(
                name: "einsatzuebernahme",
                schema: "preise");
        }
    }
}
