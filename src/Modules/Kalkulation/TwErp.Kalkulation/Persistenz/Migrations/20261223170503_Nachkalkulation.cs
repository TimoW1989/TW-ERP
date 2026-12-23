using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Kalkulation.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Nachkalkulation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "beigestellt",
                schema: "kalkulation",
                table: "anfrageposition",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "kalkulationsgrundlage",
                schema: "kalkulation",
                table: "anfrageposition",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "nachkalkulation",
                schema: "kalkulation",
                table: "anfrageposition",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "nachkalkulation_am",
                schema: "kalkulation",
                table: "anfrageposition",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "nachkalkulation_bis",
                schema: "kalkulation",
                table: "anfrageposition",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "nachkalkulation_version",
                schema: "kalkulation",
                table: "anfrageposition",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "nachkalkulation_von",
                schema: "kalkulation",
                table: "anfrageposition",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "nachkalkulation_von_id",
                schema: "kalkulation",
                table: "anfrageposition",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "nachkalkulation_vorher",
                schema: "kalkulation",
                table: "anfrageposition",
                type: "jsonb",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_anfrageposition_mandant_nummer_nachkalkulation",
                schema: "kalkulation",
                table: "anfrageposition",
                columns: new[] { "mandant_nummer", "nachkalkulation" },
                filter: "nachkalkulation IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_anfrageposition_mandant_nummer_nachkalkulation",
                schema: "kalkulation",
                table: "anfrageposition");

            migrationBuilder.DropColumn(
                name: "beigestellt",
                schema: "kalkulation",
                table: "anfrageposition");

            migrationBuilder.DropColumn(
                name: "kalkulationsgrundlage",
                schema: "kalkulation",
                table: "anfrageposition");

            migrationBuilder.DropColumn(
                name: "nachkalkulation",
                schema: "kalkulation",
                table: "anfrageposition");

            migrationBuilder.DropColumn(
                name: "nachkalkulation_am",
                schema: "kalkulation",
                table: "anfrageposition");

            migrationBuilder.DropColumn(
                name: "nachkalkulation_bis",
                schema: "kalkulation",
                table: "anfrageposition");

            migrationBuilder.DropColumn(
                name: "nachkalkulation_version",
                schema: "kalkulation",
                table: "anfrageposition");

            migrationBuilder.DropColumn(
                name: "nachkalkulation_von",
                schema: "kalkulation",
                table: "anfrageposition");

            migrationBuilder.DropColumn(
                name: "nachkalkulation_von_id",
                schema: "kalkulation",
                table: "anfrageposition");

            migrationBuilder.DropColumn(
                name: "nachkalkulation_vorher",
                schema: "kalkulation",
                table: "anfrageposition");
        }
    }
}
