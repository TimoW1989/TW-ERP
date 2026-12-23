using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Material.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Belegangaben : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ausfuehrung",
                schema: "material",
                table: "artikel",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "beschichtung",
                schema: "material",
                table: "artikel",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "farbton",
                schema: "material",
                table: "artikel",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "glanzgrad",
                schema: "material",
                table: "artikel",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "norm",
                schema: "material",
                table: "artikel",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "zustand",
                schema: "material",
                table: "artikel",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "belegvorlage",
                schema: "material",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    vorlage = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_belegvorlage", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "belegangabe",
                schema: "material",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    belegvorlage_id = table.Column<Guid>(type: "uuid", nullable: false),
                    angabe = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    reihenfolge = table.Column<int>(type: "integer", nullable: false),
                    lieferantenanfrage = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    bestellung = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    angebot = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    auftragsbestaetigung = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    lieferschein = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    rechnung = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_belegangabe", x => x.id);
                    table.ForeignKey(
                        name: "fk_belegangabe_belegvorlage_belegvorlage_id",
                        column: x => x.belegvorlage_id,
                        principalSchema: "material",
                        principalTable: "belegvorlage",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_belegangabe_belegvorlage_id_angabe",
                schema: "material",
                table: "belegangabe",
                columns: new[] { "belegvorlage_id", "angabe" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_belegvorlage_mandant_nummer",
                schema: "material",
                table: "belegvorlage",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_belegvorlage_mandant_nummer_vorlage",
                schema: "material",
                table: "belegvorlage",
                columns: new[] { "mandant_nummer", "vorlage" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "belegangabe",
                schema: "material");

            migrationBuilder.DropTable(
                name: "belegvorlage",
                schema: "material");

            migrationBuilder.DropColumn(
                name: "ausfuehrung",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "beschichtung",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "farbton",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "glanzgrad",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "norm",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "zustand",
                schema: "material",
                table: "artikel");
        }
    }
}
