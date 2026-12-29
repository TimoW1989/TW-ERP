using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Fertigung.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Materialeinsatz : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "chargen",
                schema: "fertigung",
                table: "karte",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "abgleich_offen",
                schema: "fertigung",
                table: "fertigungsauftrag",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "fertigungslos",
                schema: "fertigung",
                table: "fertigungsauftrag",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "neuer_index",
                schema: "fertigung",
                table: "fertigungsauftrag",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ohne_charge_bis",
                schema: "fertigung",
                table: "einstellung",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "materialeinsatz",
                schema: "fertigung",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    schluessel = table.Column<Guid>(type: "uuid", nullable: false),
                    fertigungsauftrag_id = table.Column<Guid>(type: "uuid", nullable: false),
                    material_id = table.Column<Guid>(type: "uuid", nullable: true),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    material = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    charge = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    menge = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    einheit = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    masse_kg = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    abzug_kg = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    restcharge = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    laenge_mm = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    breite_mm = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    dicke_mm = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    masse = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    gedruckt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    zeit = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    melder = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    karte = table.Column<int>(type: "integer", nullable: true),
                    storniert = table.Column<Guid>(type: "uuid", nullable: true),
                    grund = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_materialeinsatz", x => x.id);
                    table.ForeignKey(
                        name: "fk_materialeinsatz_fertigungsauftrag_fertigungsauftrag_id",
                        column: x => x.fertigungsauftrag_id,
                        principalSchema: "fertigung",
                        principalTable: "fertigungsauftrag",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_fertigungsauftrag_abgleich",
                schema: "fertigung",
                table: "fertigungsauftrag",
                columns: new[] { "mandant_nummer", "id" },
                filter: "abgleich_offen");

            migrationBuilder.CreateIndex(
                name: "ix_fertigungsauftrag_fertigungslos",
                schema: "fertigung",
                table: "fertigungsauftrag",
                columns: new[] { "mandant_nummer", "fertigungslos" },
                filter: "fertigungslos IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_materialeinsatz_charge",
                schema: "fertigung",
                table: "materialeinsatz",
                columns: new[] { "mandant_nummer", "charge" },
                filter: "charge IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_materialeinsatz_fertigungsauftrag_id",
                schema: "fertigung",
                table: "materialeinsatz",
                column: "fertigungsauftrag_id");

            migrationBuilder.CreateIndex(
                name: "ix_materialeinsatz_mandant_nummer",
                schema: "fertigung",
                table: "materialeinsatz",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_materialeinsatz_mandant_nummer_schluessel",
                schema: "fertigung",
                table: "materialeinsatz",
                columns: new[] { "mandant_nummer", "schluessel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_materialeinsatz_restcharge",
                schema: "fertigung",
                table: "materialeinsatz",
                columns: new[] { "mandant_nummer", "restcharge" },
                filter: "restcharge IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_materialeinsatz_storniert",
                schema: "fertigung",
                table: "materialeinsatz",
                column: "storniert",
                unique: true,
                filter: "storniert IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "materialeinsatz",
                schema: "fertigung");

            migrationBuilder.DropIndex(
                name: "ix_fertigungsauftrag_abgleich",
                schema: "fertigung",
                table: "fertigungsauftrag");

            migrationBuilder.DropIndex(
                name: "ix_fertigungsauftrag_fertigungslos",
                schema: "fertigung",
                table: "fertigungsauftrag");

            migrationBuilder.DropColumn(
                name: "ohne_charge_bis",
                schema: "fertigung",
                table: "einstellung");

            migrationBuilder.DropColumn(
                name: "chargen",
                schema: "fertigung",
                table: "karte");

            migrationBuilder.DropColumn(
                name: "abgleich_offen",
                schema: "fertigung",
                table: "fertigungsauftrag");

            migrationBuilder.DropColumn(
                name: "fertigungslos",
                schema: "fertigung",
                table: "fertigungsauftrag");

            migrationBuilder.DropColumn(
                name: "neuer_index",
                schema: "fertigung",
                table: "fertigungsauftrag");
        }
    }
}
