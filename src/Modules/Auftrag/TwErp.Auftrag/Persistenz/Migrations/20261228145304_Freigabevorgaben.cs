using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Auftrag.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Freigabevorgaben : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "eingangsgrund",
                schema: "auftrag",
                table: "auftrag",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "entfallen",
                schema: "auftrag",
                table: "auftrag",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "lieferungsvorgabe",
                schema: "auftrag",
                table: "auftrag",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            // Vereinbart ist, was dasteht; hat jemand die Bedingung der Bestellung übernommen, der Wert davor.
            migrationBuilder.Sql(
                """
                UPDATE "auftrag".auftrag a SET lieferungsvorgabe = CASE
                    WHEN x.id IS NULL THEN a.lieferbedingung ELSE x.unser_wert END
                FROM "auftrag".auftrag b LEFT JOIN "auftrag".abweichung x ON x.auftrag_id = b.id AND x.position_id IS NULL AND x.merkmal = 'Lieferbedingung' AND x.entscheidung = 'Uebernommen'
                WHERE b.id = a.id;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "eingangsgrund",
                schema: "auftrag",
                table: "auftrag");

            migrationBuilder.DropColumn(
                name: "entfallen",
                schema: "auftrag",
                table: "auftrag");

            migrationBuilder.DropColumn(
                name: "lieferungsvorgabe",
                schema: "auftrag",
                table: "auftrag");
        }
    }
}
