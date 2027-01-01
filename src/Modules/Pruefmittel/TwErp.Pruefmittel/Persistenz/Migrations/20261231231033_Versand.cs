using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Pruefmittel.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Versand : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "sendung",
                schema: "pruefmittel",
                table: "kalibriervorgang",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ausleihe",
                schema: "pruefmittel",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    pruefmittel_id = table.Column<Guid>(type: "uuid", nullable: false),
                    an = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    arbeitsplatz = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    seit = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ausgegeben_von = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    zurueck_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    zurueck_von = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    rueckgabe = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ausleihe", x => x.id);
                    table.ForeignKey(
                        name: "fk_ausleihe_pruefmittel_pruefmittel_id",
                        column: x => x.pruefmittel_id,
                        principalSchema: "pruefmittel",
                        principalTable: "pruefmittel",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "sendung",
                schema: "pruefmittel",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    nummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    labor = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    anschrift = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    ruecktermin = table.Column<DateOnly>(type: "date", nullable: false),
                    bemerkung = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    versandtag = table.Column<DateOnly>(type: "date", nullable: true),
                    versendet_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    versendet_von = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    stornogrund = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    storniert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    storniert_von = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    erstellt_von = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sendung", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "sendungsposition",
                schema: "pruefmittel",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    sendung_id = table.Column<Guid>(type: "uuid", nullable: false),
                    pruefmittel_id = table.Column<Guid>(type: "uuid", nullable: false),
                    pruefmittel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    angaben = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    weg = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    justieren = table.Column<bool>(type: "boolean", nullable: false),
                    stand = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    zurueck_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    zurueck_von = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    kosten_euro = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sendungsposition", x => x.id);
                    table.ForeignKey(
                        name: "fk_sendungsposition_pruefmittel_pruefmittel_id",
                        column: x => x.pruefmittel_id,
                        principalSchema: "pruefmittel",
                        principalTable: "pruefmittel",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_sendungsposition_sendung_sendung_id",
                        column: x => x.sendung_id,
                        principalSchema: "pruefmittel",
                        principalTable: "sendung",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_ausleihe_mandant_nummer",
                schema: "pruefmittel",
                table: "ausleihe",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_ausleihe_pruefmittel_id",
                schema: "pruefmittel",
                table: "ausleihe",
                column: "pruefmittel_id");

            migrationBuilder.CreateIndex(
                name: "ix_ausleihe_seit",
                schema: "pruefmittel",
                table: "ausleihe",
                columns: new[] { "mandant_nummer", "seit" });

            migrationBuilder.CreateIndex(
                name: "ux_ausleihe_offen",
                schema: "pruefmittel",
                table: "ausleihe",
                column: "pruefmittel_id",
                unique: true,
                filter: "zurueck_am IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_sendung_mandant_nummer",
                schema: "pruefmittel",
                table: "sendung",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_sendung_mandant_nummer_nummer",
                schema: "pruefmittel",
                table: "sendung",
                columns: new[] { "mandant_nummer", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_sendungsposition_mandant_nummer",
                schema: "pruefmittel",
                table: "sendungsposition",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_sendungsposition_pruefmittel_id",
                schema: "pruefmittel",
                table: "sendungsposition",
                column: "pruefmittel_id");

            migrationBuilder.CreateIndex(
                name: "ix_sendungsposition_sendung_id_pruefmittel_id",
                schema: "pruefmittel",
                table: "sendungsposition",
                columns: new[] { "sendung_id", "pruefmittel_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_sendungsposition_offen",
                schema: "pruefmittel",
                table: "sendungsposition",
                column: "pruefmittel_id",
                unique: true,
                filter: "stand IN ('Vorgesehen', 'Unterwegs')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ausleihe",
                schema: "pruefmittel");

            migrationBuilder.DropTable(
                name: "sendungsposition",
                schema: "pruefmittel");

            migrationBuilder.DropTable(
                name: "sendung",
                schema: "pruefmittel");

            migrationBuilder.DropColumn(
                name: "sendung",
                schema: "pruefmittel",
                table: "kalibriervorgang");
        }
    }
}
