using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Kalkulation.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Partnerzuordnung : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "lieferant_lauf",
                schema: "kalkulation",
                table: "fremdleistungspreis",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "partnerzuordnung",
                schema: "kalkulation",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    nummer = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    partner = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    lauf = table.Column<Guid>(type: "uuid", nullable: true),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_partnerzuordnung", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_fremdleistungspreis_lieferant_lauf",
                schema: "kalkulation",
                table: "fremdleistungspreis",
                column: "lieferant_lauf",
                filter: "lieferant_lauf IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_partnerzuordnung_lauf",
                schema: "kalkulation",
                table: "partnerzuordnung",
                column: "lauf",
                filter: "lauf IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_partnerzuordnung_mandant_nummer",
                schema: "kalkulation",
                table: "partnerzuordnung",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_partnerzuordnung_mandant_nummer_art_nummer_name",
                schema: "kalkulation",
                table: "partnerzuordnung",
                columns: new[] { "mandant_nummer", "art", "nummer", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_partnerzuordnung_mandant_nummer_partner",
                schema: "kalkulation",
                table: "partnerzuordnung",
                columns: new[] { "mandant_nummer", "partner" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "partnerzuordnung",
                schema: "kalkulation");

            migrationBuilder.DropIndex(
                name: "ix_fremdleistungspreis_lieferant_lauf",
                schema: "kalkulation",
                table: "fremdleistungspreis");

            migrationBuilder.DropColumn(
                name: "lieferant_lauf",
                schema: "kalkulation",
                table: "fremdleistungspreis");
        }
    }
}
