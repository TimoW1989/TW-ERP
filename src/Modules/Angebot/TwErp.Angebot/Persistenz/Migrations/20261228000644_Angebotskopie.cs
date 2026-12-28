using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Angebot.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Angebotskopie : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "altpreis",
                schema: "angebot",
                table: "mengenzeile",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "altpreiseinheit",
                schema: "angebot",
                table: "mengenzeile",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "altwaehrung",
                schema: "angebot",
                table: "angebot",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "herkunft",
                schema: "angebot",
                table: "angebot",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "herkunftsversion",
                schema: "angebot",
                table: "angebot",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "kopierart",
                schema: "angebot",
                table: "angebot",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "kopierschluessel",
                schema: "angebot",
                table: "angebot",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_angebot_kopierschluessel",
                schema: "angebot",
                table: "angebot",
                columns: new[] { "mandant_nummer", "kopierschluessel" },
                unique: true,
                filter: "kopierschluessel IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_angebot_mandant_nummer_herkunft",
                schema: "angebot",
                table: "angebot",
                columns: new[] { "mandant_nummer", "herkunft" },
                filter: "herkunft IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_angebot_kopierschluessel",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropIndex(
                name: "ix_angebot_mandant_nummer_herkunft",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropColumn(
                name: "altpreis",
                schema: "angebot",
                table: "mengenzeile");

            migrationBuilder.DropColumn(
                name: "altpreiseinheit",
                schema: "angebot",
                table: "mengenzeile");

            migrationBuilder.DropColumn(
                name: "altwaehrung",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropColumn(
                name: "herkunft",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropColumn(
                name: "herkunftsversion",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropColumn(
                name: "kopierart",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropColumn(
                name: "kopierschluessel",
                schema: "angebot",
                table: "angebot");
        }
    }
}
