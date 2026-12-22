using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Kalkulation.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Detailtechnologien : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "richtwert",
                schema: "kalkulation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    technologie = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    tabelle = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    schluessel1 = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    schluessel2 = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    schluessel3 = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    schluessel4 = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    werte = table.Column<string>(type: "jsonb", nullable: false),
                    herkunft = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    hinweis = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_richtwert", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_richtwert_mandant_nummer",
                schema: "kalkulation",
                table: "richtwert",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_richtwert_mandant_nummer_technologie_tabelle_schluessel1_sc~",
                schema: "kalkulation",
                table: "richtwert",
                columns: new[] { "mandant_nummer", "technologie", "tabelle", "schluessel1", "schluessel2", "schluessel3", "schluessel4" },
                unique: true);

            // Gespeicherte Details ins neue Format: Technologie und Regelwerk dazu, die festen Drehfelder des Kopfs werden benannte
            // Werte (werte) und Auswahlen (auswahl). Zahlen und Texte bleiben, wie sie sind; neue Details sind schon umgestellt.
            migrationBuilder.Sql("""
                update "kalkulation".arbeitsgang set detail = (detail - 'kopf') || jsonb_build_object(
                    'technologie', 'drehen',
                    'regelwerk', 2,
                    'richtwertstand', null,
                    'kopf', jsonb_build_object(
                        'werte', jsonb_build_object('ausgangsdurchmesserMm', detail->'kopf'->'ausgangsdurchmesserMm'),
                        'auswahl', jsonb_build_object('werkstoffgruppe', detail->'kopf'->'werkstoffgruppe', 'schneidstoff', detail->'kopf'->'schneidstoff'),
                        'verteilzeitProzent', detail->'kopf'->'verteilzeitProzent',
                        'grundruestzeitMin', detail->'kopf'->'grundruestzeitMin',
                        'ruestzeitJeWerkzeugMin', detail->'kopf'->'ruestzeitJeWerkzeugMin',
                        'nebenzeitJeSchnittS', detail->'kopf'->'nebenzeitJeSchnittS'))
                where detail is not null and detail->'technologie' is null;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Zurück ins Drehformat; Details anderer Technologien kennt der alte Stand nicht, sie entfallen (tr/te bleiben am Arbeitsgang).
            migrationBuilder.Sql("""
                update "kalkulation".arbeitsgang set detail = null, zeiten_uebersteuert = false where detail->>'technologie' <> 'drehen';
                update "kalkulation".arbeitsgang set detail = (detail - 'kopf' - 'technologie' - 'regelwerk' - 'richtwertstand') || jsonb_build_object(
                    'kopf', jsonb_build_object(
                        'werkstoffgruppe', detail->'kopf'->'auswahl'->'werkstoffgruppe',
                        'schneidstoff', detail->'kopf'->'auswahl'->'schneidstoff',
                        'ausgangsdurchmesserMm', detail->'kopf'->'werte'->'ausgangsdurchmesserMm',
                        'verteilzeitProzent', detail->'kopf'->'verteilzeitProzent',
                        'grundruestzeitMin', detail->'kopf'->'grundruestzeitMin',
                        'ruestzeitJeWerkzeugMin', detail->'kopf'->'ruestzeitJeWerkzeugMin',
                        'nebenzeitJeSchnittS', detail->'kopf'->'nebenzeitJeSchnittS'))
                where detail->>'technologie' = 'drehen';
                """);

            migrationBuilder.DropTable(
                name: "richtwert",
                schema: "kalkulation");
        }
    }
}
