using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Kernel.Data.Kern.Migrations
{
    /// <inheritdoc />
    public partial class Mengeneinheit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "mengeneinheit",
                schema: "kern",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    kennung = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    gesperrt = table.Column<bool>(type: "boolean", nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mengeneinheit", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_mengeneinheit_mandant_nummer",
                schema: "kern",
                table: "mengeneinheit",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_mengeneinheit_mandant_nummer_kennung",
                schema: "kern",
                table: "mengeneinheit",
                columns: new[] { "mandant_nummer", "kennung" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "mengeneinheit",
                schema: "kern");
        }
    }
}
