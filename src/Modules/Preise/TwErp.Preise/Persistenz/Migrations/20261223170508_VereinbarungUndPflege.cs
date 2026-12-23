using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Preise.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class VereinbarungUndPflege : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "lauf_id",
                schema: "preise",
                table: "preisliste",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "vorwarnzeit_tage",
                schema: "preise",
                table: "einstellung",
                type: "integer",
                nullable: false,
                defaultValue: 30);

            migrationBuilder.CreateTable(
                name: "einlesezuordnung",
                schema: "preise",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    kopf = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    spalten = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_einlesezuordnung", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "sammellauf",
                schema: "preise",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    wert = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    einheit = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    gueltig_ab = table.Column<DateOnly>(type: "date", nullable: false),
                    gueltig_bis = table.Column<DateOnly>(type: "date", nullable: true),
                    listen = table.Column<int>(type: "integer", nullable: false),
                    erstellt_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    zurueckgenommen_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sammellauf", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "vereinbarung",
                schema: "preise",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    nummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    kunde = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    kundenname = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    artikel = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    artikel_index = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    waehrung = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    basis = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    preismenge = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    staffel = table.Column<string>(type: "jsonb", nullable: false),
                    gueltig_ab = table.Column<DateOnly>(type: "date", nullable: false),
                    gueltig_bis = table.Column<DateOnly>(type: "date", nullable: true),
                    beleg = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    belegschluessel = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    objektmodul = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    objektart = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    objektschluessel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    materialgewicht_kg = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    materialbasispreis = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    bemerkung = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    zurueckgezogen = table.Column<bool>(type: "boolean", nullable: false),
                    endegrund = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    erstellt_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    suche = table.Column<string>(type: "text", nullable: false, computedColumnSql: "lower(translate(coalesce(nummer, '') || E'\\n' || coalesce(kunde, '') || E'\\n' || coalesce(kundenname, '') || E'\\n' || coalesce(artikel, '') || E'\\n' || coalesce(beleg, ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))", stored: true),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vereinbarung", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_preisliste_lauf_id",
                schema: "preise",
                table: "preisliste",
                column: "lauf_id",
                filter: "lauf_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_einlesezuordnung_mandant_nummer",
                schema: "preise",
                table: "einlesezuordnung",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_einlesezuordnung_mandant_nummer_kopf",
                schema: "preise",
                table: "einlesezuordnung",
                columns: new[] { "mandant_nummer", "kopf" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_sammellauf_mandant_nummer",
                schema: "preise",
                table: "sammellauf",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_sammellauf_mandant_nummer_erstellt_am",
                schema: "preise",
                table: "sammellauf",
                columns: new[] { "mandant_nummer", "erstellt_am" });

            migrationBuilder.CreateIndex(
                name: "ix_vereinbarung_artikel",
                schema: "preise",
                table: "vereinbarung",
                column: "artikel");

            migrationBuilder.CreateIndex(
                name: "ix_vereinbarung_beleg",
                schema: "preise",
                table: "vereinbarung",
                columns: new[] { "mandant_nummer", "belegschluessel" },
                unique: true,
                filter: "belegschluessel IS NOT NULL AND NOT zurueckgezogen");

            migrationBuilder.CreateIndex(
                name: "ix_vereinbarung_mandant_nummer",
                schema: "preise",
                table: "vereinbarung",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_vereinbarung_mandant_nummer_kunde_artikel",
                schema: "preise",
                table: "vereinbarung",
                columns: new[] { "mandant_nummer", "kunde", "artikel" });

            migrationBuilder.CreateIndex(
                name: "ix_vereinbarung_mandant_nummer_nummer",
                schema: "preise",
                table: "vereinbarung",
                columns: new[] { "mandant_nummer", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_vereinbarung_suche",
                schema: "preise",
                table: "vereinbarung",
                column: "suche")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.AddForeignKey(
                name: "fk_preisliste_sammellauf_lauf_id",
                schema: "preise",
                table: "preisliste",
                column: "lauf_id",
                principalSchema: "preise",
                principalTable: "sammellauf",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_preisliste_sammellauf_lauf_id",
                schema: "preise",
                table: "preisliste");

            migrationBuilder.DropTable(
                name: "einlesezuordnung",
                schema: "preise");

            migrationBuilder.DropTable(
                name: "sammellauf",
                schema: "preise");

            migrationBuilder.DropTable(
                name: "vereinbarung",
                schema: "preise");

            migrationBuilder.DropIndex(
                name: "ix_preisliste_lauf_id",
                schema: "preise",
                table: "preisliste");

            migrationBuilder.DropColumn(
                name: "lauf_id",
                schema: "preise",
                table: "preisliste");

            migrationBuilder.DropColumn(
                name: "vorwarnzeit_tage",
                schema: "preise",
                table: "einstellung");
        }
    }
}
