using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Material.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class ArtikelartenVorartikel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "altnummer",
                schema: "material",
                table: "artikel",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "angefragt_am",
                schema: "material",
                table: "artikel",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ausgangsartikel",
                schema: "material",
                table: "artikel",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ausgangsartikel_id",
                schema: "material",
                table: "artikel",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "endstaerke",
                schema: "material",
                table: "artikel",
                type: "numeric(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ersetzt_durch",
                schema: "material",
                table: "artikel",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "kunde",
                schema: "material",
                table: "artikel",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "kunde_schluessel",
                schema: "material",
                table: "artikel",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "kunden_sachnummer",
                schema: "material",
                table: "artikel",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "oberflaeche",
                schema: "material",
                table: "artikel",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "status",
                schema: "material",
                table: "artikel",
                type: "character varying(12)",
                maxLength: 12,
                nullable: false,
                defaultValue: "Freigegeben");

            migrationBuilder.AddColumn<decimal>(
                name: "stueckgewicht_kg",
                schema: "material",
                table: "artikel",
                type: "numeric(18,9)",
                precision: 18,
                scale: 9,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "vorlage",
                schema: "material",
                table: "artikel",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "zeichnung_schluessel",
                schema: "material",
                table: "artikel",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "einstellung",
                schema: "material",
                columns: table => new
                {
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    archivfrist_monate = table.Column<int>(type: "integer", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_einstellung", x => x.mandant_nummer);
                });

            Bestandsdaten(migrationBuilder);

            migrationBuilder.CreateIndex(
                name: "ix_artikel_ausgangsartikel_id",
                schema: "material",
                table: "artikel",
                column: "ausgangsartikel_id");

            migrationBuilder.CreateIndex(
                name: "ix_artikel_kunde_zeichnung",
                schema: "material",
                table: "artikel",
                columns: new[] { "mandant_nummer", "kunde_schluessel", "zeichnung_schluessel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_artikel_mandant_nummer_status",
                schema: "material",
                table: "artikel",
                columns: new[] { "mandant_nummer", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_einstellung_mandant_nummer",
                schema: "material",
                table: "einstellung",
                column: "mandant_nummer");

            migrationBuilder.AddForeignKey(
                name: "fk_artikel_artikel_ausgangsartikel_id",
                schema: "material",
                table: "artikel",
                column: "ausgangsartikel_id",
                principalSchema: "material",
                principalTable: "artikel",
                principalColumn: "id");
        }

        /// <summary>
        /// Bestehende Artikel aller Mandanten: Art, Vorlage und Oberfläche ableiten, sie gelten als freigegeben und behalten ihre
        /// Nummer. Nur im Demomandanten 900 kennzeichnet <c>altnummer = nummer</c> die Artikel, die der nächste Start auf die
        /// Kreise der Artikelarten umstellt (<c>MaterialDemodaten</c>).
        /// </summary>
        private static void Bestandsdaten(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO "material".aenderung (id, zeit, mandant_nummer, benutzer_name, objektart, objektschluessel, aktion, aenderungen)
                SELECT gen_random_uuid(), now(), mandant_nummer, 'system', 'Artikel', nummer, 'Geändert',
                    jsonb_build_array(jsonb_build_object('feld', 'Art', 'alt', 'Hilfsstoff', 'neu', 'Rohstoff', 'berechtigung', NULL))
                FROM "material".artikel WHERE art = 'Hilfsstoff' AND form IN ('Granulat', 'Pulver');

                UPDATE "material".artikel SET
                    art = CASE WHEN art = 'Teil' THEN 'Fertigteil' WHEN art = 'Hilfsstoff' AND form IN ('Granulat', 'Pulver') THEN 'Rohstoff' ELSE art END,
                    vorlage = CASE
                        WHEN art = 'Hilfsstoff' AND form = 'Granulat' THEN 'masterbatch'
                        WHEN art = 'Hilfsstoff' AND form = 'Pulver' THEN 'pulverlack'
                        WHEN art = 'Hilfsstoff' AND form = 'Teil' THEN 'betriebsstoff'
                        WHEN art = 'Rohstoff' AND form IN ('Granulat', 'Pulver') THEN CASE WHEN rezyklat = 'Mahlgut' THEN 'mahlgut' ELSE 'granulat' END
                        WHEN art = 'Halbzeug' AND form IN ('StangeRund', 'StangeSechskant', 'StangeVierkant', 'Flach') THEN 'stange'
                        WHEN art = 'Halbzeug' AND form IN ('Rohr', 'RohrRechteck') THEN 'rohr'
                        WHEN art = 'Halbzeug' AND form = 'Profil' THEN 'profil'
                        WHEN art = 'Halbzeug' AND form = 'Blech' THEN 'blech'
                        WHEN art = 'Halbzeug' AND form = 'Platte' THEN 'platte-zukauf'
                        WHEN art = 'Eigenhalbzeug' AND form = 'Platte' THEN 'pressplatte'
                        WHEN art = 'Eigenhalbzeug' AND form IN ('Profil', 'StangeRund', 'StangeSechskant', 'StangeVierkant', 'Flach', 'Rohr', 'RohrRechteck') THEN 'extrusionsprofil'
                        -- Teile: Drehen, Fräsen oder Blech verrät der Altbestand nicht; die Vorlage lässt sich einmal nachtragen.
                        ELSE NULL END,
                    oberflaeche = CASE WHEN form = 'Platte' THEN 'Gehobelt' END,
                    zeichnung_schluessel = NULLIF(upper(regexp_replace(zeichnungsnummer, '[\s\u00A0.\-\u00AD\u2010-\u2014\u2212]', '', 'g')), '');

                UPDATE "material".artikel a SET stueckgewicht_kg = e.zaehler
                FROM "material".artikel_einheit e
                WHERE e.artikel_id = a.id AND a.art = 'Fertigteil' AND a.basiseinheit = 'STK' AND e.einheit = 'KG' AND e.herkunft = 'Manuell' AND e.nenner = 1;

                UPDATE "material".artikel SET altnummer = nummer
                WHERE mandant_nummer = '900' AND nummer !~ ('^' || CASE art
                    WHEN 'Rohstoff' THEN '1' WHEN 'Halbzeug' THEN '2' WHEN 'Eigenhalbzeug' THEN '3' WHEN 'Fertigteil' THEN '5' ELSE '8' END || '[0-9]{7}$');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Zurück auf fünf Arten: neue Arten auf die nächstliegende alte, Pulverlack und Masterbatch wieder Hilfsstoff.
            // Nummern bleiben (Umnummerierung im Demomandanten siehe altnummer in einer Sicherung); Vorartikel werden gewöhnliche Artikel.
            migrationBuilder.Sql("""
                UPDATE "material".artikel SET art = CASE
                    WHEN vorlage IN ('masterbatch', 'pulverlack') THEN 'Hilfsstoff'
                    WHEN art = 'Standardzuschnitt' THEN 'Eigenhalbzeug'
                    WHEN art IN ('Fertigteil', 'Baugruppe', 'Handelsware', 'Dienstleistung') THEN 'Teil'
                    ELSE art END;
                """);

            migrationBuilder.DropForeignKey(
                name: "fk_artikel_artikel_ausgangsartikel_id",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropTable(
                name: "einstellung",
                schema: "material");

            migrationBuilder.DropIndex(
                name: "ix_artikel_ausgangsartikel_id",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropIndex(
                name: "ix_artikel_kunde_zeichnung",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropIndex(
                name: "ix_artikel_mandant_nummer_status",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "altnummer",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "angefragt_am",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "ausgangsartikel",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "ausgangsartikel_id",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "endstaerke",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "ersetzt_durch",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "kunde",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "kunde_schluessel",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "kunden_sachnummer",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "oberflaeche",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "status",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "stueckgewicht_kg",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "vorlage",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "zeichnung_schluessel",
                schema: "material",
                table: "artikel");
        }
    }
}
