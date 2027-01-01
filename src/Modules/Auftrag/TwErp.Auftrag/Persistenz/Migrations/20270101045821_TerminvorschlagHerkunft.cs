using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Auftrag.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class TerminvorschlagHerkunft : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "antrag_id",
                schema: "auftrag",
                table: "terminvorschlag",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "gegenvorschlag",
                schema: "auftrag",
                table: "terminvorschlag",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "antrag_id",
                schema: "auftrag",
                table: "terminvorschlag");

            migrationBuilder.DropColumn(
                name: "gegenvorschlag",
                schema: "auftrag",
                table: "terminvorschlag");
        }
    }
}
