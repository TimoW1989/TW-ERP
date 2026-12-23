using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Partner.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Mindestauftragswert : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "mindestauftragswert_euro",
                schema: "partner",
                table: "rolle",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "einstellung",
                schema: "partner",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    mindestauftragswert_euro = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_einstellung", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_einstellung_mandant_nummer",
                schema: "partner",
                table: "einstellung",
                column: "mandant_nummer",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "einstellung",
                schema: "partner");

            migrationBuilder.DropColumn(
                name: "mindestauftragswert_euro",
                schema: "partner",
                table: "rolle");
        }
    }
}
