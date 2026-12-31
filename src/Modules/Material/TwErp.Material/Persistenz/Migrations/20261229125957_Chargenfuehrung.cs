using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Material.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Chargenfuehrung : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "fuehrung",
                schema: "material",
                table: "charge",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "gesperrt_am",
                schema: "material",
                table: "charge",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_charge_mandant_nummer_fuehrung",
                schema: "material",
                table: "charge",
                columns: new[] { "mandant_nummer", "fuehrung" },
                filter: "fuehrung IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_charge_mandant_nummer_fuehrung",
                schema: "material",
                table: "charge");

            migrationBuilder.DropColumn(
                name: "fuehrung",
                schema: "material",
                table: "charge");

            migrationBuilder.DropColumn(
                name: "gesperrt_am",
                schema: "material",
                table: "charge");
        }
    }
}
