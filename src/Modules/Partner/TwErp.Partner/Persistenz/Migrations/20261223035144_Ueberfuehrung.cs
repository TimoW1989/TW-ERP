using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Partner.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Ueberfuehrung : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "importlauf",
                schema: "partner",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    dateiname = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    zeilen = table.Column<int>(type: "integer", nullable: false),
                    angelegt = table.Column<int>(type: "integer", nullable: false),
                    vorhanden = table.Column<int>(type: "integer", nullable: false),
                    ausgelassen = table.Column<int>(type: "integer", nullable: false),
                    erste_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    letzte_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    ausgefuehrt_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_importlauf", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "importzuordnung",
                schema: "partner",
                columns: table => new
                {
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    kopfschluessel = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    spalten = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_importzuordnung", x => new { x.mandant_nummer, x.kopfschluessel });
                });

            migrationBuilder.CreateTable(
                name: "zuordnungslauf",
                schema: "partner",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    objekte = table.Column<int>(type: "integer", nullable: false),
                    ausgefuehrt_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    zurueckgenommen_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    zurueckgenommen_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_zuordnungslauf", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "zuordnungszeile",
                schema: "partner",
                columns: table => new
                {
                    lauf_id = table.Column<Guid>(type: "uuid", nullable: false),
                    text = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    bezug = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    partner = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_zuordnungszeile", x => new { x.lauf_id, x.bezug, x.text });
                    table.ForeignKey(
                        name: "fk_zuordnungszeile_zuordnungslauf_lauf_id",
                        column: x => x.lauf_id,
                        principalSchema: "partner",
                        principalTable: "zuordnungslauf",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_importlauf_mandant_nummer",
                schema: "partner",
                table: "importlauf",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_importlauf_mandant_nummer_erstellt_am",
                schema: "partner",
                table: "importlauf",
                columns: new[] { "mandant_nummer", "erstellt_am" });

            migrationBuilder.CreateIndex(
                name: "ix_importzuordnung_mandant_nummer",
                schema: "partner",
                table: "importzuordnung",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_zuordnungslauf_laeuft",
                schema: "partner",
                table: "zuordnungslauf",
                column: "mandant_nummer",
                unique: true,
                filter: "status = 'Laeuft'");

            migrationBuilder.CreateIndex(
                name: "ix_zuordnungslauf_mandant_nummer",
                schema: "partner",
                table: "zuordnungslauf",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_zuordnungslauf_mandant_nummer_erstellt_am",
                schema: "partner",
                table: "zuordnungslauf",
                columns: new[] { "mandant_nummer", "erstellt_am" });

            migrationBuilder.CreateIndex(
                name: "ix_zuordnungszeile_partner",
                schema: "partner",
                table: "zuordnungszeile",
                column: "partner");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "importlauf",
                schema: "partner");

            migrationBuilder.DropTable(
                name: "importzuordnung",
                schema: "partner");

            migrationBuilder.DropTable(
                name: "zuordnungszeile",
                schema: "partner");

            migrationBuilder.DropTable(
                name: "zuordnungslauf",
                schema: "partner");
        }
    }
}
