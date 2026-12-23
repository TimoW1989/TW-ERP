using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Kalkulation.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Materialpreisnachweis : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "preisnachweis",
                schema: "kalkulation",
                table: "materialposition",
                type: "character varying(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "preisstichtag",
                schema: "kalkulation",
                table: "materialposition",
                type: "date",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "preisnachweis",
                schema: "kalkulation",
                table: "materialposition");

            migrationBuilder.DropColumn(
                name: "preisstichtag",
                schema: "kalkulation",
                table: "materialposition");
        }
    }
}
