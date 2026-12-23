using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TwErp.Kalkulation.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Baugruppen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "baustein",
                schema: "kalkulation",
                table: "arbeitsgang",
                type: "jsonb",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "unterteil",
                schema: "kalkulation",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    kalkulation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    teilnummer = table.Column<int>(type: "integer", nullable: false),
                    teilversion = table.Column<int>(type: "integer", nullable: false),
                    teil_id = table.Column<Guid>(type: "uuid", nullable: true),
                    teilstatus = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    menge = table.Column<int>(type: "integer", nullable: false),
                    uebernommen_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    auftrag = table.Column<string>(type: "jsonb", nullable: false),
                    teilschema = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_unterteil", x => x.id);
                    table.ForeignKey(
                        name: "fk_unterteil_kalkulation_kalkulation_id",
                        column: x => x.kalkulation_id,
                        principalSchema: "kalkulation",
                        principalTable: "kalkulation",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_unterteil_kalkulation_id_position",
                schema: "kalkulation",
                table: "unterteil",
                columns: new[] { "kalkulation_id", "position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_unterteil_teilnummer_teilversion",
                schema: "kalkulation",
                table: "unterteil",
                columns: new[] { "teilnummer", "teilversion" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "unterteil",
                schema: "kalkulation");

            migrationBuilder.DropColumn(
                name: "baustein",
                schema: "kalkulation",
                table: "arbeitsgang");
        }
    }
}
