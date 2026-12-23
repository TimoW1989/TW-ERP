using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Druck.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Firmendaten : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "zusatz",
                schema: "druck",
                table: "briefkopf",
                type: "character varying(1300)",
                maxLength: 1300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "zusatz_en",
                schema: "druck",
                table: "briefkopf",
                type: "character varying(1300)",
                maxLength: 1300,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "zusatz_pruefen",
                schema: "druck",
                table: "briefkopf",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "bankverbindung",
                schema: "druck",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    iban = table.Column<string>(type: "character varying(34)", maxLength: 34, nullable: false),
                    bic = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: true),
                    bank = table.Column<string>(type: "character varying(70)", maxLength: 70, nullable: false),
                    inhaber = table.Column<string>(type: "character varying(70)", maxLength: 70, nullable: true),
                    waehrung = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    standard = table.Column<bool>(type: "boolean", nullable: false),
                    immer_nennen = table.Column<bool>(type: "boolean", nullable: false),
                    gueltig_ab = table.Column<DateOnly>(type: "date", nullable: true),
                    gueltig_bis = table.Column<DateOnly>(type: "date", nullable: true),
                    belegarten = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_bankverbindung", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "firma",
                schema: "druck",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    firma = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    rechtsform = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    strasse = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    plz = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: true),
                    ort = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    sitz = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    telefon = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    e_mail = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    internet = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    registergericht = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    registernummer = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    aufsichtsrat = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    kompl_firma = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    kompl_sitz = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    kompl_registergericht = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    kompl_registernummer = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    kompl_aufsichtsrat = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ust_id_nr = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: true),
                    steuernummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    wirtschafts_id_nr = table.Column<string>(type: "character varying(17)", maxLength: 17, nullable: true),
                    agb = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    agb_en = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_firma", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "vertretung",
                schema: "druck",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    firma_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    vorname = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    nachname = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    funktion = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    komplementaerin = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vertretung", x => x.id);
                    table.ForeignKey(
                        name: "fk_vertretung_firma_firma_id",
                        column: x => x.firma_id,
                        principalSchema: "druck",
                        principalTable: "firma",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_bankverbindung_mandant_nummer_iban_waehrung",
                schema: "druck",
                table: "bankverbindung",
                columns: new[] { "mandant_nummer", "iban", "waehrung" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_bankverbindung_standard",
                schema: "druck",
                table: "bankverbindung",
                column: "mandant_nummer",
                unique: true,
                filter: "standard");

            migrationBuilder.CreateIndex(
                name: "ix_firma_mandant_nummer",
                schema: "druck",
                table: "firma",
                column: "mandant_nummer",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_vertretung_firma_id",
                schema: "druck",
                table: "vertretung",
                column: "firma_id");

            // Bis v2026.12.21 standen Firma und Seitenfuß als freie Texte im Briefkopf. Der Name kommt in die Felder, der Fuß wird zum freien
            // Zusatz (eine Spalte je Zeile) und bleibt markiert, bis ihn jemand geprüft hat. Aus Freitext wird nichts geraten.
            migrationBuilder.Sql(
                """
                INSERT INTO "druck".firma (id, mandant_nummer, firma, rechtsform, erstellt_am, geaendert_am, version)
                SELECT gen_random_uuid(), mandant_nummer, NULLIF(btrim(firma), ''), 'GmbH', erstellt_am, geaendert_am, 1 FROM "druck".briefkopf;

                UPDATE "druck".briefkopf SET
                    zusatz = NULLIF(concat_ws(E'\n', NULLIF(regexp_replace(fuss1, '\s*\n\s*', ' · ', 'g'), ''), NULLIF(regexp_replace(fuss2, '\s*\n\s*', ' · ', 'g'), ''), NULLIF(regexp_replace(fuss3, '\s*\n\s*', ' · ', 'g'), ''), NULLIF(regexp_replace(fuss4, '\s*\n\s*', ' · ', 'g'), '')), ''),
                    zusatz_en = NULLIF(concat_ws(E'\n', NULLIF(regexp_replace(fuss_en1, '\s*\n\s*', ' · ', 'g'), ''), NULLIF(regexp_replace(fuss_en2, '\s*\n\s*', ' · ', 'g'), ''), NULLIF(regexp_replace(fuss_en3, '\s*\n\s*', ' · ', 'g'), ''), NULLIF(regexp_replace(fuss_en4, '\s*\n\s*', ' · ', 'g'), '')), '');

                UPDATE "druck".briefkopf SET zusatz_pruefen = zusatz IS NOT NULL OR zusatz_en IS NOT NULL;
                """);

            migrationBuilder.DropColumn(
                name: "firma",
                schema: "druck",
                table: "briefkopf");

            migrationBuilder.DropColumn(
                name: "fuss1",
                schema: "druck",
                table: "briefkopf");

            migrationBuilder.DropColumn(
                name: "fuss2",
                schema: "druck",
                table: "briefkopf");

            migrationBuilder.DropColumn(
                name: "fuss3",
                schema: "druck",
                table: "briefkopf");

            migrationBuilder.DropColumn(
                name: "fuss4",
                schema: "druck",
                table: "briefkopf");

            migrationBuilder.DropColumn(
                name: "fuss_en1",
                schema: "druck",
                table: "briefkopf");

            migrationBuilder.DropColumn(
                name: "fuss_en2",
                schema: "druck",
                table: "briefkopf");

            migrationBuilder.DropColumn(
                name: "fuss_en3",
                schema: "druck",
                table: "briefkopf");

            migrationBuilder.DropColumn(
                name: "fuss_en4",
                schema: "druck",
                table: "briefkopf");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "firma",
                schema: "druck",
                table: "briefkopf",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "fuss1",
                schema: "druck",
                table: "briefkopf",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "fuss2",
                schema: "druck",
                table: "briefkopf",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "fuss3",
                schema: "druck",
                table: "briefkopf",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "fuss4",
                schema: "druck",
                table: "briefkopf",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "fuss_en1",
                schema: "druck",
                table: "briefkopf",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "fuss_en2",
                schema: "druck",
                table: "briefkopf",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "fuss_en3",
                schema: "druck",
                table: "briefkopf",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "fuss_en4",
                schema: "druck",
                table: "briefkopf",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            // Was erst seit dieser Version gepflegt wird (Anschrift, Vertretung, Bankverbindungen), hat davor keinen Platz.
            migrationBuilder.Sql(
                """
                UPDATE "druck".briefkopf b SET firma = f.firma FROM "druck".firma f WHERE f.mandant_nummer = b.mandant_nummer AND f.firma IS NOT NULL;

                UPDATE "druck".briefkopf SET
                    fuss1 = NULLIF(left(split_part(zusatz, E'\n', 1), 300), ''),
                    fuss2 = NULLIF(left(split_part(zusatz, E'\n', 2), 300), ''),
                    fuss3 = NULLIF(left(split_part(zusatz, E'\n', 3), 300), ''),
                    fuss4 = NULLIF(left(split_part(zusatz, E'\n', 4), 300), ''),
                    fuss_en1 = NULLIF(left(split_part(zusatz_en, E'\n', 1), 300), ''),
                    fuss_en2 = NULLIF(left(split_part(zusatz_en, E'\n', 2), 300), ''),
                    fuss_en3 = NULLIF(left(split_part(zusatz_en, E'\n', 3), 300), ''),
                    fuss_en4 = NULLIF(left(split_part(zusatz_en, E'\n', 4), 300), '');
                """);

            migrationBuilder.DropTable(
                name: "bankverbindung",
                schema: "druck");

            migrationBuilder.DropTable(
                name: "vertretung",
                schema: "druck");

            migrationBuilder.DropTable(
                name: "firma",
                schema: "druck");

            migrationBuilder.DropColumn(
                name: "zusatz",
                schema: "druck",
                table: "briefkopf");

            migrationBuilder.DropColumn(
                name: "zusatz_en",
                schema: "druck",
                table: "briefkopf");

            migrationBuilder.DropColumn(
                name: "zusatz_pruefen",
                schema: "druck",
                table: "briefkopf");
        }
    }
}
