using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Material.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Partnerzuordnung : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_artikel_kunde_zeichnung",
                schema: "material",
                table: "artikel");

            migrationBuilder.AddColumn<string>(
                name: "partner",
                schema: "material",
                table: "artikel",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "partner_lauf",
                schema: "material",
                table: "artikel",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_artikel_kunde_zeichnung",
                schema: "material",
                table: "artikel",
                columns: new[] { "mandant_nummer", "kunde_schluessel", "zeichnung_schluessel" },
                unique: true,
                filter: "partner IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_artikel_mandant_nummer_kunde_schluessel",
                schema: "material",
                table: "artikel",
                columns: new[] { "mandant_nummer", "kunde_schluessel" },
                filter: "partner IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_artikel_mandant_nummer_zeichnung_schluessel",
                schema: "material",
                table: "artikel",
                columns: new[] { "mandant_nummer", "zeichnung_schluessel" },
                filter: "zeichnung_schluessel IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_artikel_partner_lauf",
                schema: "material",
                table: "artikel",
                column: "partner_lauf",
                filter: "partner_lauf IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_artikel_partner_zeichnung",
                schema: "material",
                table: "artikel",
                columns: new[] { "mandant_nummer", "partner", "zeichnung_schluessel" },
                unique: true,
                filter: "partner IS NOT NULL AND NOT (gesperrt AND ersetzt_durch IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_artikel_kunde_zeichnung",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropIndex(
                name: "ix_artikel_mandant_nummer_kunde_schluessel",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropIndex(
                name: "ix_artikel_mandant_nummer_zeichnung_schluessel",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropIndex(
                name: "ix_artikel_partner_lauf",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropIndex(
                name: "ix_artikel_partner_zeichnung",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "partner",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "partner_lauf",
                schema: "material",
                table: "artikel");

            migrationBuilder.CreateIndex(
                name: "ix_artikel_kunde_zeichnung",
                schema: "material",
                table: "artikel",
                columns: new[] { "mandant_nummer", "kunde_schluessel", "zeichnung_schluessel" },
                unique: true);
        }
    }
}
