using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Fertigungsplanung.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "fertigungsplanung");

            migrationBuilder.CreateTable(
                name: "arbeitsplatzgruppe",
                schema: "fertigungsplanung",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    nummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_arbeitsplatzgruppe", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "kalendertag",
                schema: "fertigungsplanung",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    datum = table.Column<DateOnly>(type: "date", nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kalendertag", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "schichtmodell",
                schema: "fertigungsplanung",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    schichten = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_schichtmodell", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "arbeitsplatz",
                schema: "fertigungsplanung",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    nummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    gruppe_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kostenstelle = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    maschinenstundensatz_euro = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: false),
                    lohnstundensatz_euro = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: false),
                    plaetze = table.Column<int>(type: "integer", nullable: false),
                    nutzungsgrad_prozent = table.Column<decimal>(type: "numeric(4,1)", precision: 4, scale: 1, nullable: false),
                    schichtmodell_id = table.Column<Guid>(type: "uuid", nullable: false),
                    gesperrt = table.Column<bool>(type: "boolean", nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_arbeitsplatz", x => x.id);
                    table.ForeignKey(
                        name: "fk_arbeitsplatz_arbeitsplatzgruppe_gruppe_id",
                        column: x => x.gruppe_id,
                        principalSchema: "fertigungsplanung",
                        principalTable: "arbeitsplatzgruppe",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_arbeitsplatz_schichtmodell_schichtmodell_id",
                        column: x => x.schichtmodell_id,
                        principalSchema: "fertigungsplanung",
                        principalTable: "schichtmodell",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_arbeitsplatz_gruppe_id",
                schema: "fertigungsplanung",
                table: "arbeitsplatz",
                column: "gruppe_id");

            migrationBuilder.CreateIndex(
                name: "ix_arbeitsplatz_mandant_nummer",
                schema: "fertigungsplanung",
                table: "arbeitsplatz",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_arbeitsplatz_mandant_nummer_nummer",
                schema: "fertigungsplanung",
                table: "arbeitsplatz",
                columns: new[] { "mandant_nummer", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_arbeitsplatz_schichtmodell_id",
                schema: "fertigungsplanung",
                table: "arbeitsplatz",
                column: "schichtmodell_id");

            migrationBuilder.CreateIndex(
                name: "ix_arbeitsplatzgruppe_mandant_nummer",
                schema: "fertigungsplanung",
                table: "arbeitsplatzgruppe",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_arbeitsplatzgruppe_mandant_nummer_nummer",
                schema: "fertigungsplanung",
                table: "arbeitsplatzgruppe",
                columns: new[] { "mandant_nummer", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_kalendertag_mandant_nummer",
                schema: "fertigungsplanung",
                table: "kalendertag",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_kalendertag_mandant_nummer_datum",
                schema: "fertigungsplanung",
                table: "kalendertag",
                columns: new[] { "mandant_nummer", "datum" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_schichtmodell_mandant_nummer",
                schema: "fertigungsplanung",
                table: "schichtmodell",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_schichtmodell_mandant_nummer_name",
                schema: "fertigungsplanung",
                table: "schichtmodell",
                columns: new[] { "mandant_nummer", "name" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "arbeitsplatz",
                schema: "fertigungsplanung");

            migrationBuilder.DropTable(
                name: "kalendertag",
                schema: "fertigungsplanung");

            migrationBuilder.DropTable(
                name: "arbeitsplatzgruppe",
                schema: "fertigungsplanung");

            migrationBuilder.DropTable(
                name: "schichtmodell",
                schema: "fertigungsplanung");
        }
    }
}
