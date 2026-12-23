using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Ressourcen.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Partnerzuordnung : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "partner",
                schema: "ressourcen",
                table: "betriebsmittel",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "partner_lauf",
                schema: "ressourcen",
                table: "betriebsmittel",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_betriebsmittel_mandant_nummer_partner",
                schema: "ressourcen",
                table: "betriebsmittel",
                columns: new[] { "mandant_nummer", "partner" },
                filter: "partner IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_betriebsmittel_mandant_nummer_partner",
                schema: "ressourcen",
                table: "betriebsmittel");

            migrationBuilder.DropColumn(
                name: "partner",
                schema: "ressourcen",
                table: "betriebsmittel");

            migrationBuilder.DropColumn(
                name: "partner_lauf",
                schema: "ressourcen",
                table: "betriebsmittel");
        }
    }
}
