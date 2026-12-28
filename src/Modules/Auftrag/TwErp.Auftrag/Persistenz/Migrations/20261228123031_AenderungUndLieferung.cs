using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Auftrag.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class AenderungUndLieferung : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_liefermeldung_quelle_beleg_einteilung_id",
                schema: "auftrag",
                table: "liefermeldung");

            migrationBuilder.DropIndex(
                name: "ix_auftrag_angebot",
                schema: "auftrag",
                table: "auftrag");

            migrationBuilder.AddColumn<decimal>(
                name: "vereinbart",
                schema: "auftrag",
                table: "position",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "vereinbart_je",
                schema: "auftrag",
                table: "position",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            // Bestätigte Positionen von früher: Ihr heutiger Preis ist der vereinbarte, denn bis hierher ließ er sich nach der Bestätigung nicht ändern.
            migrationBuilder.Sql("""UPDATE "auftrag".position SET vereinbart = preis, vereinbart_je = preiseinheit WHERE status <> 'Offen';""");

            migrationBuilder.AddColumn<int>(
                name: "einteilungsnummer",
                schema: "auftrag",
                table: "liefermeldung",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "positionsnummer",
                schema: "auftrag",
                table: "liefermeldung",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ruecknahme_am",
                schema: "auftrag",
                table: "liefermeldung",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ruecknahme_von",
                schema: "auftrag",
                table: "liefermeldung",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ruecknahmegrund",
                schema: "auftrag",
                table: "liefermeldung",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "vermerk",
                schema: "auftrag",
                table: "liefermeldung",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string[]>(
                name: "bearbeiter",
                schema: "auftrag",
                table: "aenderungsantrag",
                type: "text[]",
                nullable: false,
                defaultValue: new string[0]);

            migrationBuilder.AddColumn<bool>(
                name: "braucht_stand",
                schema: "auftrag",
                table: "aenderungsantrag",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "erledigt_am",
                schema: "auftrag",
                table: "aenderungsantrag",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "erledigt_von",
                schema: "auftrag",
                table: "aenderungsantrag",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "freigabe_am",
                schema: "auftrag",
                table: "aenderungsantrag",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "freigabe_von",
                schema: "auftrag",
                table: "aenderungsantrag",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "freigabepflichtig",
                schema: "auftrag",
                table: "aenderungsantrag",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "freigabestand",
                schema: "auftrag",
                table: "aenderungsantrag",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "stand_am",
                schema: "auftrag",
                table: "aenderungsantrag",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "stand_von",
                schema: "auftrag",
                table: "aenderungsantrag",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "storno",
                schema: "auftrag",
                table: "aenderungsantrag",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "verwerfgrund",
                schema: "auftrag",
                table: "aenderungsantrag",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "warenstand",
                schema: "auftrag",
                table: "aenderungsantrag",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "pruefzeile",
                schema: "auftrag",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    auftrag_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position_id = table.Column<Guid>(type: "uuid", nullable: false),
                    positionsnummer = table.Column<int>(type: "integer", nullable: false),
                    anlass = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    merkmal = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    seit = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    entscheidung = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    vermerk = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pruefzeile", x => x.id);
                    table.ForeignKey(
                        name: "fk_pruefzeile_auftrag_auftrag_id",
                        column: x => x.auftrag_id,
                        principalSchema: "auftrag",
                        principalTable: "auftrag",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_pruefzeile_position_position_id",
                        column: x => x.position_id,
                        principalSchema: "auftrag",
                        principalTable: "position",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_liefermeldung_quelle_beleg_einteilung_id",
                schema: "auftrag",
                table: "liefermeldung",
                columns: new[] { "quelle", "beleg", "einteilung_id" },
                unique: true,
                filter: "ruecknahme_am IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_auftrag_angebot",
                schema: "auftrag",
                table: "auftrag",
                columns: new[] { "mandant_nummer", "angebot", "angebotsbestellung" },
                unique: true,
                filter: "angebot IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_pruefzeile_auftrag_id",
                schema: "auftrag",
                table: "pruefzeile",
                column: "auftrag_id");

            migrationBuilder.CreateIndex(
                name: "ix_pruefzeile_position_id_anlass_merkmal",
                schema: "auftrag",
                table: "pruefzeile",
                columns: new[] { "position_id", "anlass", "merkmal" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "pruefzeile",
                schema: "auftrag");

            migrationBuilder.DropIndex(
                name: "ix_liefermeldung_quelle_beleg_einteilung_id",
                schema: "auftrag",
                table: "liefermeldung");

            migrationBuilder.DropIndex(
                name: "ix_auftrag_angebot",
                schema: "auftrag",
                table: "auftrag");

            migrationBuilder.DropColumn(
                name: "vereinbart",
                schema: "auftrag",
                table: "position");

            migrationBuilder.DropColumn(
                name: "vereinbart_je",
                schema: "auftrag",
                table: "position");

            migrationBuilder.DropColumn(
                name: "einteilungsnummer",
                schema: "auftrag",
                table: "liefermeldung");

            migrationBuilder.DropColumn(
                name: "positionsnummer",
                schema: "auftrag",
                table: "liefermeldung");

            migrationBuilder.DropColumn(
                name: "ruecknahme_am",
                schema: "auftrag",
                table: "liefermeldung");

            migrationBuilder.DropColumn(
                name: "ruecknahme_von",
                schema: "auftrag",
                table: "liefermeldung");

            migrationBuilder.DropColumn(
                name: "ruecknahmegrund",
                schema: "auftrag",
                table: "liefermeldung");

            migrationBuilder.DropColumn(
                name: "vermerk",
                schema: "auftrag",
                table: "liefermeldung");

            migrationBuilder.DropColumn(
                name: "bearbeiter",
                schema: "auftrag",
                table: "aenderungsantrag");

            migrationBuilder.DropColumn(
                name: "braucht_stand",
                schema: "auftrag",
                table: "aenderungsantrag");

            migrationBuilder.DropColumn(
                name: "erledigt_am",
                schema: "auftrag",
                table: "aenderungsantrag");

            migrationBuilder.DropColumn(
                name: "erledigt_von",
                schema: "auftrag",
                table: "aenderungsantrag");

            migrationBuilder.DropColumn(
                name: "freigabe_am",
                schema: "auftrag",
                table: "aenderungsantrag");

            migrationBuilder.DropColumn(
                name: "freigabe_von",
                schema: "auftrag",
                table: "aenderungsantrag");

            migrationBuilder.DropColumn(
                name: "freigabepflichtig",
                schema: "auftrag",
                table: "aenderungsantrag");

            migrationBuilder.DropColumn(
                name: "freigabestand",
                schema: "auftrag",
                table: "aenderungsantrag");

            migrationBuilder.DropColumn(
                name: "stand_am",
                schema: "auftrag",
                table: "aenderungsantrag");

            migrationBuilder.DropColumn(
                name: "stand_von",
                schema: "auftrag",
                table: "aenderungsantrag");

            migrationBuilder.DropColumn(
                name: "storno",
                schema: "auftrag",
                table: "aenderungsantrag");

            migrationBuilder.DropColumn(
                name: "verwerfgrund",
                schema: "auftrag",
                table: "aenderungsantrag");

            migrationBuilder.DropColumn(
                name: "warenstand",
                schema: "auftrag",
                table: "aenderungsantrag");

            migrationBuilder.CreateIndex(
                name: "ix_liefermeldung_quelle_beleg_einteilung_id",
                schema: "auftrag",
                table: "liefermeldung",
                columns: new[] { "quelle", "beleg", "einteilung_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_auftrag_angebot",
                schema: "auftrag",
                table: "auftrag",
                columns: new[] { "mandant_nummer", "angebot", "angebotsbestellung" },
                unique: true,
                filter: "angebot IS NOT NULL AND status <> 'Storniert'");
        }
    }
}
