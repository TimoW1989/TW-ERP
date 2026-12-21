using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Kernel.Data.Kern.Migrations
{
    /// <inheritdoc />
    public partial class NummernkreisEreignisse : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ausgang",
                schema: "kern",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    art = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    zeit = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ausloeser = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    daten = table.Column<string>(type: "jsonb", nullable: false),
                    zugestellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    versuche = table.Column<int>(type: "integer", nullable: false),
                    naechster_versuch = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    fehler = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    tot = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ausgang", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "eingang",
                schema: "kern",
                columns: table => new
                {
                    ereignis_id = table.Column<Guid>(type: "uuid", nullable: false),
                    behandler = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    zeit = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_eingang", x => new { x.ereignis_id, x.behandler });
                });

            migrationBuilder.CreateTable(
                name: "nummernkreis",
                schema: "kern",
                columns: table => new
                {
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    kreis = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    jahr = table.Column<int>(type: "integer", nullable: false),
                    letzter_wert = table.Column<long>(type: "bigint", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_nummernkreis", x => new { x.mandant_nummer, x.kreis, x.jahr });
                    table.CheckConstraint("ck_nummernkreis_wert", "letzter_wert >= 0");
                });

            migrationBuilder.CreateIndex(
                name: "ix_ausgang_naechster_versuch",
                schema: "kern",
                table: "ausgang",
                column: "naechster_versuch",
                filter: "zugestellt_am IS NULL AND NOT tot");

            migrationBuilder.CreateIndex(
                name: "ix_ausgang_zugestellt_am",
                schema: "kern",
                table: "ausgang",
                column: "zugestellt_am");

            migrationBuilder.CreateIndex(
                name: "ix_eingang_zeit",
                schema: "kern",
                table: "eingang",
                column: "zeit");

            migrationBuilder.CreateIndex(
                name: "ix_nummernkreis_mandant_nummer",
                schema: "kern",
                table: "nummernkreis",
                column: "mandant_nummer");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ausgang",
                schema: "kern");

            migrationBuilder.DropTable(
                name: "eingang",
                schema: "kern");

            migrationBuilder.DropTable(
                name: "nummernkreis",
                schema: "kern");
        }
    }
}
