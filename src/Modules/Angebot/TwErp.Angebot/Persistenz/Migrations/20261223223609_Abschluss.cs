using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Angebot.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Abschluss : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "absagegrund",
                schema: "angebot",
                table: "position",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "absagetext",
                schema: "angebot",
                table: "position",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "antwort",
                schema: "angebot",
                table: "position",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "bestellte_menge",
                schema: "angebot",
                table: "position",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "bestellte_stufe",
                schema: "angebot",
                table: "position",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "freigabe_ab_freiem_preis",
                schema: "angebot",
                table: "einstellung",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "freigabe_ab_tagen",
                schema: "angebot",
                table: "einstellung",
                type: "integer",
                nullable: false,
                defaultValue: 90);

            migrationBuilder.AddColumn<int>(
                name: "nachfassen_nach_versand",
                schema: "angebot",
                table: "einstellung",
                type: "integer",
                nullable: false,
                defaultValue: 7);

            migrationBuilder.AddColumn<int>(
                name: "nachfassen_vor_ablauf",
                schema: "angebot",
                table: "einstellung",
                type: "integer",
                nullable: false,
                defaultValue: 3);

            migrationBuilder.AddColumn<bool>(
                name: "vier_augen",
                schema: "angebot",
                table: "einstellung",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "abgeschlossen_am",
                schema: "angebot",
                table: "angebot",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "abgeschlossen_von",
                schema: "angebot",
                table: "angebot",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "absagegrund",
                schema: "angebot",
                table: "angebot",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "absagetext",
                schema: "angebot",
                table: "angebot",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string[]>(
                name: "bearbeiter",
                schema: "angebot",
                table: "angebot",
                type: "text[]",
                nullable: false,
                defaultValue: new string[0]);

            migrationBuilder.AddColumn<string>(
                name: "bestellart",
                schema: "angebot",
                table: "angebot",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "bestelldatum",
                schema: "angebot",
                table: "angebot",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "bestelldokument",
                schema: "angebot",
                table: "angebot",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "bestelldokumentversion",
                schema: "angebot",
                table: "angebot",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "besteller",
                schema: "angebot",
                table: "angebot",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "bestellnummer",
                schema: "angebot",
                table: "angebot",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "entscheidung",
                schema: "angebot",
                table: "angebot",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "erinnern_ab",
                schema: "angebot",
                table: "angebot",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "freigabe",
                schema: "angebot",
                table: "angebot",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Keine");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "freigabe_am",
                schema: "angebot",
                table: "angebot",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "freigabe_angefordert_am",
                schema: "angebot",
                table: "angebot",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "freigabe_angefordert_von",
                schema: "angebot",
                table: "angebot",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "freigabe_angefordert_von_id",
                schema: "angebot",
                table: "angebot",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "freigabe_bitte",
                schema: "angebot",
                table: "angebot",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "freigabe_text",
                schema: "angebot",
                table: "angebot",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "freigabe_von",
                schema: "angebot",
                table: "angebot",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "freigabestand",
                schema: "angebot",
                table: "angebot",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "nachfassen_am",
                schema: "angebot",
                table: "angebot",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "nachfassung",
                schema: "angebot",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    angebot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    zeit = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tag = table.Column<DateOnly>(type: "date", nullable: false),
                    von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_nachfassung", x => x.id);
                    table.ForeignKey(
                        name: "fk_nachfassung_angebot_angebot_id",
                        column: x => x.angebot_id,
                        principalSchema: "angebot",
                        principalTable: "angebot",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_nachfassung_angebot_id_zeit",
                schema: "angebot",
                table: "nachfassung",
                columns: new[] { "angebot_id", "zeit" });

            // Bestand: Vorgaben ab Werk. Wer ein Angebot angelegt hat, gibt es nicht frei. Zu schon versendeten Angeboten kommen Termine in Kalendertagen
            // (7 Arbeitstage = 9 Tage, 3 Arbeitstage = 5 Tage mit Wochenende), denn hier gibt es keinen Betriebskalender.
            migrationBuilder.Sql("""
                UPDATE "angebot".einstellung SET freigabe_ab_freiem_preis = 500;
                UPDATE "angebot".angebot SET bearbeiter = ARRAY[erstellt_von] WHERE erstellt_von <> '';
                UPDATE "angebot".angebot SET nachfassen_am = versendet_am::date + 9, erinnern_ab = gueltig_bis - 5 WHERE status = 'Versendet' AND versendet_am IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "nachfassung",
                schema: "angebot");

            migrationBuilder.DropColumn(
                name: "absagegrund",
                schema: "angebot",
                table: "position");

            migrationBuilder.DropColumn(
                name: "absagetext",
                schema: "angebot",
                table: "position");

            migrationBuilder.DropColumn(
                name: "antwort",
                schema: "angebot",
                table: "position");

            migrationBuilder.DropColumn(
                name: "bestellte_menge",
                schema: "angebot",
                table: "position");

            migrationBuilder.DropColumn(
                name: "bestellte_stufe",
                schema: "angebot",
                table: "position");

            migrationBuilder.DropColumn(
                name: "freigabe_ab_freiem_preis",
                schema: "angebot",
                table: "einstellung");

            migrationBuilder.DropColumn(
                name: "freigabe_ab_tagen",
                schema: "angebot",
                table: "einstellung");

            migrationBuilder.DropColumn(
                name: "nachfassen_nach_versand",
                schema: "angebot",
                table: "einstellung");

            migrationBuilder.DropColumn(
                name: "nachfassen_vor_ablauf",
                schema: "angebot",
                table: "einstellung");

            migrationBuilder.DropColumn(
                name: "vier_augen",
                schema: "angebot",
                table: "einstellung");

            migrationBuilder.DropColumn(
                name: "abgeschlossen_am",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropColumn(
                name: "abgeschlossen_von",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropColumn(
                name: "absagegrund",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropColumn(
                name: "absagetext",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropColumn(
                name: "bearbeiter",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropColumn(
                name: "bestellart",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropColumn(
                name: "bestelldatum",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropColumn(
                name: "bestelldokument",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropColumn(
                name: "bestelldokumentversion",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropColumn(
                name: "besteller",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropColumn(
                name: "bestellnummer",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropColumn(
                name: "entscheidung",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropColumn(
                name: "erinnern_ab",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropColumn(
                name: "freigabe",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropColumn(
                name: "freigabe_am",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropColumn(
                name: "freigabe_angefordert_am",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropColumn(
                name: "freigabe_angefordert_von",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropColumn(
                name: "freigabe_angefordert_von_id",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropColumn(
                name: "freigabe_bitte",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropColumn(
                name: "freigabe_text",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropColumn(
                name: "freigabe_von",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropColumn(
                name: "freigabestand",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropColumn(
                name: "nachfassen_am",
                schema: "angebot",
                table: "angebot");
        }
    }
}
