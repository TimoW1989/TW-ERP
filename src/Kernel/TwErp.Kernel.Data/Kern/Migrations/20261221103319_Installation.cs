using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Kernel.Data.Kern.Migrations
{
    /// <inheritdoc />
    public partial class Installation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "installation",
                schema: "kern",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    umgebung = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    angelegt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    installations_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_installation", x => x.id);
                    table.CheckConstraint("ck_installation_eine_zeile", "id = 1");
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "installation",
                schema: "kern");
        }
    }
}
