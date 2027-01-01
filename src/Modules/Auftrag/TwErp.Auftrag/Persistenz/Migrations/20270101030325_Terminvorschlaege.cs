using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Auftrag.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Terminvorschlaege : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "terminvorschlag",
                schema: "auftrag",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    auftrag_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rueckfrage = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    termin = table.Column<DateOnly>(type: "date", nullable: false),
                    von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    stand = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    erledigt_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    erledigt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_terminvorschlag", x => x.id);
                    table.ForeignKey(
                        name: "fk_terminvorschlag_auftrag_auftrag_id",
                        column: x => x.auftrag_id,
                        principalSchema: "auftrag",
                        principalTable: "auftrag",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_terminvorschlag_auftrag_id",
                schema: "auftrag",
                table: "terminvorschlag",
                column: "auftrag_id");

            migrationBuilder.CreateIndex(
                name: "ix_terminvorschlag_mandant_nummer",
                schema: "auftrag",
                table: "terminvorschlag",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_terminvorschlag_mandant_nummer_rueckfrage",
                schema: "auftrag",
                table: "terminvorschlag",
                columns: new[] { "mandant_nummer", "rueckfrage" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "terminvorschlag",
                schema: "auftrag");
        }
    }
}
