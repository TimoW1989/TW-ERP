using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Angebot.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Belegangaben : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "angaben",
                schema: "angebot",
                table: "position",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "beistellung",
                schema: "angebot",
                table: "position",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "bezeichnung_en",
                schema: "angebot",
                table: "position",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "bezug_id",
                schema: "angebot",
                table: "position",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "eigentum",
                schema: "angebot",
                table: "position",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "anfragedatum",
                schema: "angebot",
                table: "angebot",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "betreuer_e_mail",
                schema: "angebot",
                table: "angebot",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "betreuer_telefon",
                schema: "angebot",
                table: "angebot",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            // Entwürfe: „Einmalkosten zu Position 20“ stand nur im Text und wird zum Verweis. Ausgegebene Versionen bleiben, wie sie sind.
            migrationBuilder.Sql(
                """
                UPDATE "angebot".position p SET bezug_id = t.id, text = NULL
                FROM "angebot".position t, "angebot".angebot a
                WHERE a.id = p.angebot_id AND a.status = 'Entwurf' AND t.angebot_id = p.angebot_id AND t.id <> p.id
                  AND p.art = 'Einmalkosten' AND p.text ~ '^Einmalkosten zu Position [0-9]{1,5}$' AND t.nummer = substring(p.text from '[0-9]+$')::int;
                """);

            // Bis hierher war jedes Angebot deutsch gedruckt, auch für Kunden mit anderer Belegsprache.
            migrationBuilder.Sql("""UPDATE "angebot".angebot SET sprache = 'de' WHERE sprache <> 'de';""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "angaben",
                schema: "angebot",
                table: "position");

            migrationBuilder.DropColumn(
                name: "beistellung",
                schema: "angebot",
                table: "position");

            migrationBuilder.DropColumn(
                name: "bezeichnung_en",
                schema: "angebot",
                table: "position");

            migrationBuilder.DropColumn(
                name: "bezug_id",
                schema: "angebot",
                table: "position");

            migrationBuilder.DropColumn(
                name: "eigentum",
                schema: "angebot",
                table: "position");

            migrationBuilder.DropColumn(
                name: "anfragedatum",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropColumn(
                name: "betreuer_e_mail",
                schema: "angebot",
                table: "angebot");

            migrationBuilder.DropColumn(
                name: "betreuer_telefon",
                schema: "angebot",
                table: "angebot");
        }
    }
}
