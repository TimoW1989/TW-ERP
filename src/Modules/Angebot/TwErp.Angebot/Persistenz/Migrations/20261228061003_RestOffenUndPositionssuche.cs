using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Angebot.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class RestOffenUndPositionssuche : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "bestellung",
                schema: "angebot",
                table: "position",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "rest_offen",
                schema: "angebot",
                table: "angebot",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "suche",
                schema: "angebot",
                table: "position",
                type: "text",
                nullable: false,
                computedColumnSql: "lower(translate(coalesce(artikel, '') || E'\\n' || coalesce(zeichnungsnummer, '') || E'\\n' || coalesce(bezeichnung, '') || E'\\n' || coalesce(bezeichnung_en, '') || E'\\n' || coalesce(kunden_sachnummer, '') || E'\\n' || coalesce(translate(zeichnungsnummer, '-./_:+()#,', ''), '') || E'\\n' || coalesce(translate(kunden_sachnummer, '-./_:+()#,', ''), ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))",
                stored: true);

            migrationBuilder.CreateTable(
                name: "bestellung",
                schema: "angebot",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    angebot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nummer = table.Column<int>(type: "integer", nullable: false),
                    bestellart = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bestellnummer = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    bestelldatum = table.Column<DateOnly>(type: "date", nullable: false),
                    besteller = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    dokument = table.Column<Guid>(type: "uuid", nullable: true),
                    dokumentversion = table.Column<int>(type: "integer", nullable: true),
                    entscheidung = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_bestellung", x => x.id);
                    table.ForeignKey(
                        name: "fk_bestellung_angebot_angebot_id",
                        column: x => x.angebot_id,
                        principalSchema: "angebot",
                        principalTable: "angebot",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_position_suche",
                schema: "angebot",
                table: "position",
                column: "suche")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_bestellung_angebot_id_nummer",
                schema: "angebot",
                table: "bestellung",
                columns: new[] { "angebot_id", "nummer" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "bestellung",
                schema: "angebot");

            migrationBuilder.DropIndex(
                name: "ix_position_suche",
                schema: "angebot",
                table: "position");

            migrationBuilder.DropColumn(
                name: "suche",
                schema: "angebot",
                table: "position");

            migrationBuilder.DropColumn(
                name: "bestellung",
                schema: "angebot",
                table: "position");

            migrationBuilder.DropColumn(
                name: "rest_offen",
                schema: "angebot",
                table: "angebot");
        }
    }
}
