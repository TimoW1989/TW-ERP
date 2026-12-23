using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Material.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Artikeldubletten : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "dubletten_offen",
                schema: "material",
                table: "artikel",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "dublettenabdruck",
                schema: "material",
                table: "artikel",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "dublettengrund",
                schema: "material",
                table: "artikel",
                type: "character varying(280)",
                maxLength: 280,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "dublettenregel",
                schema: "material",
                table: "artikel",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string[]>(
                name: "dublettenschluessel",
                schema: "material",
                table: "artikel",
                type: "text[]",
                nullable: false,
                defaultValue: new string[0]);

            migrationBuilder.AddColumn<string>(
                name: "hersteller",
                schema: "material",
                table: "artikel",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "dublettenentscheid",
                schema: "material",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    paar = table.Column<string>(type: "character varying(83)", maxLength: 83, nullable: false),
                    artikel_a = table.Column<Guid>(type: "uuid", nullable: false),
                    artikel_b = table.Column<Guid>(type: "uuid", nullable: false),
                    abdruck_a = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    abdruck_b = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    grund = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    entschieden_von = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    entschieden_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dublettenentscheid", x => x.id);
                    table.ForeignKey(
                        name: "fk_dublettenentscheid_artikel_artikel_a",
                        column: x => x.artikel_a,
                        principalSchema: "material",
                        principalTable: "artikel",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_dublettenentscheid_artikel_artikel_b",
                        column: x => x.artikel_b,
                        principalSchema: "material",
                        principalTable: "artikel",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "dublettenpaar",
                schema: "material",
                columns: table => new
                {
                    artikel_a = table.Column<Guid>(type: "uuid", nullable: false),
                    artikel_b = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    stufe = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                    grund = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dublettenpaar", x => new { x.artikel_a, x.artikel_b });
                    table.ForeignKey(
                        name: "fk_dublettenpaar_artikel_artikel_a",
                        column: x => x.artikel_a,
                        principalSchema: "material",
                        principalTable: "artikel",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_dublettenpaar_artikel_artikel_b",
                        column: x => x.artikel_b,
                        principalSchema: "material",
                        principalTable: "artikel",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_artikel_dubletten_offen",
                schema: "material",
                table: "artikel",
                columns: new[] { "mandant_nummer", "id" },
                filter: "dubletten_offen");

            migrationBuilder.CreateIndex(
                name: "ix_artikel_dublettenregel",
                schema: "material",
                table: "artikel",
                column: "dublettenregel");

            migrationBuilder.CreateIndex(
                name: "ix_artikel_dublettenschluessel",
                schema: "material",
                table: "artikel",
                column: "dublettenschluessel")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:StorageParameter:fastupdate", false);

            migrationBuilder.CreateIndex(
                name: "ix_dublettenentscheid_artikel_a_artikel_b",
                schema: "material",
                table: "dublettenentscheid",
                columns: new[] { "artikel_a", "artikel_b" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_dublettenentscheid_artikel_b",
                schema: "material",
                table: "dublettenentscheid",
                column: "artikel_b");

            migrationBuilder.CreateIndex(
                name: "ix_dublettenentscheid_mandant_nummer",
                schema: "material",
                table: "dublettenentscheid",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_dublettenpaar_artikel_b",
                schema: "material",
                table: "dublettenpaar",
                column: "artikel_b");

            migrationBuilder.CreateIndex(
                name: "ix_dublettenpaar_mandant_nummer",
                schema: "material",
                table: "dublettenpaar",
                column: "mandant_nummer");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dublettenentscheid",
                schema: "material");

            migrationBuilder.DropTable(
                name: "dublettenpaar",
                schema: "material");

            migrationBuilder.DropIndex(
                name: "ix_artikel_dubletten_offen",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropIndex(
                name: "ix_artikel_dublettenregel",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropIndex(
                name: "ix_artikel_dublettenschluessel",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "dubletten_offen",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "dublettenabdruck",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "dublettengrund",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "dublettenregel",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "dublettenschluessel",
                schema: "material",
                table: "artikel");

            migrationBuilder.DropColumn(
                name: "hersteller",
                schema: "material",
                table: "artikel");
        }
    }
}
