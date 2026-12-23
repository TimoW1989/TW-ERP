using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Dms.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Auslesen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "schriftfeldbestaetigung",
                schema: "dms",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    kunde = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    dokument_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_schriftfeldbestaetigung", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "schriftfeldvorlage",
                schema: "dms",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    kunde = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    feld = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ecke = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    x = table.Column<decimal>(type: "numeric(7,1)", precision: 7, scale: 1, nullable: false),
                    y = table.Column<decimal>(type: "numeric(7,1)", precision: 7, scale: 1, nullable: false),
                    bestaetigt = table.Column<int>(type: "integer", nullable: false),
                    zuletzt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_schriftfeldvorlage", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_schriftfeldbestaetigung_mandant_nummer",
                schema: "dms",
                table: "schriftfeldbestaetigung",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_schriftfeldbestaetigung_mandant_nummer_kunde_dokument_id_ve~",
                schema: "dms",
                table: "schriftfeldbestaetigung",
                columns: new[] { "mandant_nummer", "kunde", "dokument_id", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_schriftfeldvorlage_mandant_nummer",
                schema: "dms",
                table: "schriftfeldvorlage",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_schriftfeldvorlage_mandant_nummer_kunde",
                schema: "dms",
                table: "schriftfeldvorlage",
                columns: new[] { "mandant_nummer", "kunde" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "schriftfeldbestaetigung",
                schema: "dms");

            migrationBuilder.DropTable(
                name: "schriftfeldvorlage",
                schema: "dms");
        }
    }
}
