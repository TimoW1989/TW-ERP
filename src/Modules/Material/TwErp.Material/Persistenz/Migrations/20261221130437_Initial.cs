using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Material.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "material");

            migrationBuilder.CreateTable(
                name: "aenderung",
                schema: "material",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    zeit = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    benutzer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    benutzer_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    objektart = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    objektschluessel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    aktion = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    aenderungen = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_aenderung", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "werkstoff",
                schema: "material",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    nummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    kurzname = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    dichte_gcm3 = table.Column<decimal>(type: "numeric(8,4)", precision: 8, scale: 4, nullable: false),
                    zerspanungsgruppe = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: true),
                    norm = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    werkstoffnummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    gesperrt = table.Column<bool>(type: "boolean", nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_werkstoff", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "artikel",
                schema: "material",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    nummer = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    werkstoff_id = table.Column<Guid>(type: "uuid", nullable: true),
                    form = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    mass1 = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    mass2 = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    mass3 = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    laenge = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    breite = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    dichte_gcm3 = table.Column<decimal>(type: "numeric(8,4)", precision: 8, scale: 4, nullable: true),
                    farbe = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    sorte = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    zeichnungsnummer = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    zeichnungsindex = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    zeichnungsteil = table.Column<bool>(type: "boolean", nullable: false),
                    rezyklat = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    chargenpflichtig = table.Column<bool>(type: "boolean", nullable: false),
                    basiseinheit = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    lagereinheit = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    einkaufseinheit = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    verkaufseinheit = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    gesperrt = table.Column<bool>(type: "boolean", nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_artikel", x => x.id);
                    table.ForeignKey(
                        name: "fk_artikel_werkstoff_werkstoff_id",
                        column: x => x.werkstoff_id,
                        principalSchema: "material",
                        principalTable: "werkstoff",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "artikel_einheit",
                schema: "material",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    artikel_id = table.Column<Guid>(type: "uuid", nullable: false),
                    einheit = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    zaehler = table.Column<decimal>(type: "numeric(18,9)", precision: 18, scale: 9, nullable: false),
                    nenner = table.Column<decimal>(type: "numeric(18,9)", precision: 18, scale: 9, nullable: false),
                    herkunft = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_artikel_einheit", x => x.id);
                    table.ForeignKey(
                        name: "fk_artikel_einheit_artikel_artikel_id",
                        column: x => x.artikel_id,
                        principalSchema: "material",
                        principalTable: "artikel",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "artikel_index",
                schema: "material",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    artikel_id = table.Column<Guid>(type: "uuid", nullable: false),
                    index = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    gueltig_ab = table.Column<DateOnly>(type: "date", nullable: true),
                    aenderungsgrund = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    aenderungsnotiz = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    sperrgrund = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    freigegeben_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_artikel_index", x => x.id);
                    table.ForeignKey(
                        name: "fk_artikel_index_artikel_artikel_id",
                        column: x => x.artikel_id,
                        principalSchema: "material",
                        principalTable: "artikel",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_aenderung_mandant_nummer_objektart_objektschluessel",
                schema: "material",
                table: "aenderung",
                columns: new[] { "mandant_nummer", "objektart", "objektschluessel" });

            migrationBuilder.CreateIndex(
                name: "ix_aenderung_zeit",
                schema: "material",
                table: "aenderung",
                column: "zeit");

            migrationBuilder.CreateIndex(
                name: "ix_artikel_mandant_nummer",
                schema: "material",
                table: "artikel",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_artikel_mandant_nummer_nummer",
                schema: "material",
                table: "artikel",
                columns: new[] { "mandant_nummer", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_artikel_werkstoff_id",
                schema: "material",
                table: "artikel",
                column: "werkstoff_id");

            migrationBuilder.CreateIndex(
                name: "ix_artikel_zeichnungsnummer",
                schema: "material",
                table: "artikel",
                column: "zeichnungsnummer");

            migrationBuilder.CreateIndex(
                name: "ix_artikel_einheit_artikel_id_einheit",
                schema: "material",
                table: "artikel_einheit",
                columns: new[] { "artikel_id", "einheit" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_artikel_index_artikel_id_index",
                schema: "material",
                table: "artikel_index",
                columns: new[] { "artikel_id", "index" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_werkstoff_mandant_nummer",
                schema: "material",
                table: "werkstoff",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_werkstoff_mandant_nummer_nummer",
                schema: "material",
                table: "werkstoff",
                columns: new[] { "mandant_nummer", "nummer" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "aenderung",
                schema: "material");

            migrationBuilder.DropTable(
                name: "artikel_einheit",
                schema: "material");

            migrationBuilder.DropTable(
                name: "artikel_index",
                schema: "material");

            migrationBuilder.DropTable(
                name: "artikel",
                schema: "material");

            migrationBuilder.DropTable(
                name: "werkstoff",
                schema: "material");
        }
    }
}
