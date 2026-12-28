using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Vorgang.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class BedarfUndTitel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "bedarf",
                schema: "vorgang",
                table: "aufgabe",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "titel",
                schema: "vorgang",
                table: "aufgabe",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "dringlich",
                schema: "vorgang",
                table: "aufgabe",
                type: "timestamp with time zone",
                nullable: false,
                computedColumnSql: "coalesce(bedarf::timestamp AT TIME ZONE 'UTC', frist)",
                stored: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "dringlich",
                schema: "vorgang",
                table: "aufgabe");

            migrationBuilder.DropColumn(
                name: "bedarf",
                schema: "vorgang",
                table: "aufgabe");

            migrationBuilder.DropColumn(
                name: "titel",
                schema: "vorgang",
                table: "aufgabe");
        }
    }
}
