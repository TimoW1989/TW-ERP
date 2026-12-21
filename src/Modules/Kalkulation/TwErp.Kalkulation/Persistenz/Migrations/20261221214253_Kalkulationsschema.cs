using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TwErp.Kalkulation.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Kalkulationsschema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "saetze",
                schema: "kalkulation",
                table: "kalkulation",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<string>(
                name: "schema_kennung",
                schema: "kalkulation",
                table: "kalkulation",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "STANDARD");

            migrationBuilder.AddColumn<int>(
                name: "schema_version",
                schema: "kalkulation",
                table: "kalkulation",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            // Migration M5: Zuschläge (jsonb) → Satzübersteuerungen je Zeile des Schemas STANDARD 1; nur Sätze, die von der
            // Satzvorgabe abweichen (fehlender Zuschlag auf separate Einmalkosten = 0 %, wie im Altbestand gerechnet).
            migrationBuilder.Sql("""
                UPDATE "kalkulation".kalkulation AS k SET saetze = COALESCE((
                  SELECT jsonb_agg(jsonb_build_object('zeile', z.zeile, 'wert', z.wert) ORDER BY z.ord)
                  FROM (VALUES
                    (1, '20', COALESCE(k.zuschlaege->>'MaterialgemeinkostenProzent', k.zuschlaege->>'materialgemeinkosten_prozent', '0')::numeric, 8::numeric),
                    (2, '70', COALESCE(k.zuschlaege->>'FremdleistungszuschlagProzent', k.zuschlaege->>'fremdleistungszuschlag_prozent', '0')::numeric, 10::numeric),
                    (3, '90', COALESCE(k.zuschlaege->>'VerwaltungsgemeinkostenProzent', k.zuschlaege->>'verwaltungsgemeinkosten_prozent', '0')::numeric, 9::numeric),
                    (4, '100', COALESCE(k.zuschlaege->>'VertriebsgemeinkostenProzent', k.zuschlaege->>'vertriebsgemeinkosten_prozent', '0')::numeric, 6::numeric),
                    (5, '120', COALESCE(k.zuschlaege->>'GewinnProzent', k.zuschlaege->>'gewinn_prozent', '0')::numeric, 12::numeric),
                    (6, '130', COALESCE(k.zuschlaege->>'SkontoProzent', k.zuschlaege->>'skonto_prozent', '0')::numeric, 2::numeric),
                    (7, '150', COALESCE(k.zuschlaege->>'EinmalkostenSeparatProzent', k.zuschlaege->>'einmalkosten_separat_prozent', '0')::numeric, 10::numeric)
                  ) AS z(ord, zeile, wert, vorgabe)
                  WHERE z.wert <> z.vorgabe), '[]'::jsonb)
                WHERE k.zuschlaege IS NOT NULL;
                """);

            migrationBuilder.DropColumn(
                name: "zuschlaege",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.CreateTable(
                name: "schema",
                schema: "kalkulation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    kennung = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    schema_version = table.Column<int>(type: "integer", nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    gueltig_ab = table.Column<DateOnly>(type: "date", nullable: true),
                    vorgabe = table.Column<bool>(type: "boolean", nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_schema", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "schemazeile",
                schema: "kalkulation",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    schema_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    typ = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    kostenarten = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    basis = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    satz_prozent = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: false),
                    betrag_euro = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    bezug = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    rolle = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    zwischensumme = table.Column<bool>(type: "boolean", nullable: false),
                    uebersteuerbar = table.Column<bool>(type: "boolean", nullable: false),
                    im_angebot_ausweisen = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_schemazeile", x => x.id);
                    table.ForeignKey(
                        name: "fk_schemazeile_schema_schema_id",
                        column: x => x.schema_id,
                        principalSchema: "kalkulation",
                        principalTable: "schema",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_kalkulation_mandant_nummer_schema_kennung_schema_version",
                schema: "kalkulation",
                table: "kalkulation",
                columns: new[] { "mandant_nummer", "schema_kennung", "schema_version" });

            migrationBuilder.CreateIndex(
                name: "ix_schema_mandant_nummer",
                schema: "kalkulation",
                table: "schema",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_schema_mandant_nummer_kennung_schema_version",
                schema: "kalkulation",
                table: "schema",
                columns: new[] { "mandant_nummer", "kennung", "schema_version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_schemazeile_schema_id_position",
                schema: "kalkulation",
                table: "schemazeile",
                columns: new[] { "schema_id", "position" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "schemazeile",
                schema: "kalkulation");

            migrationBuilder.DropTable(
                name: "schema",
                schema: "kalkulation");

            migrationBuilder.DropIndex(
                name: "ix_kalkulation_mandant_nummer_schema_kennung_schema_version",
                schema: "kalkulation",
                table: "kalkulation");

            // Zurück zu den Zuschlägen je Kalkulation: Vorgabesätze des Standardschemas, übersteuerte Sätze darüber.
            migrationBuilder.AddColumn<string>(
                name: "zuschlaege",
                schema: "kalkulation",
                table: "kalkulation",
                type: "jsonb",
                nullable: false,
                defaultValue: "{}");

            migrationBuilder.Sql("""
                UPDATE "kalkulation".kalkulation k SET zuschlaege = jsonb_build_object(
                    'materialgemeinkosten_prozent', COALESCE((SELECT (s->>'wert')::numeric FROM jsonb_array_elements(k.saetze) s WHERE s->>'zeile' = '20'), 8),
                    'fremdleistungszuschlag_prozent', COALESCE((SELECT (s->>'wert')::numeric FROM jsonb_array_elements(k.saetze) s WHERE s->>'zeile' = '70'), 10),
                    'verwaltungsgemeinkosten_prozent', COALESCE((SELECT (s->>'wert')::numeric FROM jsonb_array_elements(k.saetze) s WHERE s->>'zeile' = '90'), 9),
                    'vertriebsgemeinkosten_prozent', COALESCE((SELECT (s->>'wert')::numeric FROM jsonb_array_elements(k.saetze) s WHERE s->>'zeile' = '100'), 6),
                    'gewinn_prozent', COALESCE((SELECT (s->>'wert')::numeric FROM jsonb_array_elements(k.saetze) s WHERE s->>'zeile' = '120'), 12),
                    'skonto_prozent', COALESCE((SELECT (s->>'wert')::numeric FROM jsonb_array_elements(k.saetze) s WHERE s->>'zeile' = '130'), 2),
                    'einmalkosten_separat_prozent', COALESCE((SELECT (s->>'wert')::numeric FROM jsonb_array_elements(k.saetze) s WHERE s->>'zeile' = '150'), 10));
                """);

            migrationBuilder.DropColumn(
                name: "saetze",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropColumn(
                name: "schema_kennung",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropColumn(
                name: "schema_version",
                schema: "kalkulation",
                table: "kalkulation");

        }
    }
}
