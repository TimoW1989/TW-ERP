using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Kernel.Data.Kern.Migrations
{
    /// <inheritdoc />
    public partial class Update : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "updateeinstellung",
                schema: "kern",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    taeglich_pruefen = table.Column<bool>(type: "boolean", nullable: false),
                    vorlauf_minuten = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_updateeinstellung", x => x.id);
                    table.CheckConstraint("ck_updateeinstellung_eine_zeile", "id = 1");
                });

            migrationBuilder.CreateTable(
                name: "updatelauf",
                schema: "kern",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    von = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    auf = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    benutzer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    anmeldename = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    angelegt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    faellig_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    beauftragt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    beendet_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    grund = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_updatelauf", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_updatelauf_angelegt_am",
                schema: "kern",
                table: "updatelauf",
                column: "angelegt_am");

            // Höchstens ein geplantes oder laufendes Update, auch bei gleichzeitigen Anfragen.
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX ix_updatelauf_offen ON "kern".updatelauf ((true)) WHERE status IN ('geplant', 'beauftragt');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "updateeinstellung",
                schema: "kern");

            migrationBuilder.DropTable(
                name: "updatelauf",
                schema: "kern");
        }
    }
}
