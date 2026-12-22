using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Dms.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "dms");

            migrationBuilder.CreateTable(
                name: "aenderung",
                schema: "dms",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    zeit = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    benutzer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    benutzer_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    objektart = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    objektschluessel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    aktion = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    aenderungen = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_aenderung", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "ausgang",
                schema: "dms",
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
                name: "datei",
                schema: "dms",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    groesse = table.Column<long>(type: "bigint", nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_datei", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "dokument",
                schema: "dms",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    modul = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    objektart = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    schluessel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    art = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    dateiname = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    namensschluessel = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    entfernt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    entfernt_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    grund = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dokument", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "eingang",
                schema: "dms",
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
                name: "dateiblock",
                schema: "dms",
                columns: table => new
                {
                    datei_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nummer = table.Column<int>(type: "integer", nullable: false),
                    daten = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dateiblock", x => new { x.datei_id, x.nummer });
                    table.ForeignKey(
                        name: "fk_dateiblock_datei_datei_id",
                        column: x => x.datei_id,
                        principalSchema: "dms",
                        principalTable: "datei",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "dokumentversion",
                schema: "dms",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    dokument_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nummer = table.Column<int>(type: "integer", nullable: false),
                    datei_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dateiname = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    inhaltstyp = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    groesse = table.Column<long>(type: "bigint", nullable: false),
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    erstellt_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    grund = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dokumentversion", x => x.id);
                    table.ForeignKey(
                        name: "fk_dokumentversion_datei_datei_id",
                        column: x => x.datei_id,
                        principalSchema: "dms",
                        principalTable: "datei",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dokumentversion_dokument_dokument_id",
                        column: x => x.dokument_id,
                        principalSchema: "dms",
                        principalTable: "dokument",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_aenderung_mandant_nummer_objektart_objektschluessel",
                schema: "dms",
                table: "aenderung",
                columns: new[] { "mandant_nummer", "objektart", "objektschluessel" });

            migrationBuilder.CreateIndex(
                name: "ix_aenderung_zeit",
                schema: "dms",
                table: "aenderung",
                column: "zeit");

            migrationBuilder.CreateIndex(
                name: "ix_ausgang_naechster_versuch",
                schema: "dms",
                table: "ausgang",
                column: "naechster_versuch",
                filter: "zugestellt_am IS NULL AND NOT tot");

            migrationBuilder.CreateIndex(
                name: "ix_ausgang_zugestellt_am",
                schema: "dms",
                table: "ausgang",
                column: "zugestellt_am");

            migrationBuilder.CreateIndex(
                name: "ix_datei_mandant_nummer",
                schema: "dms",
                table: "datei",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_datei_mandant_nummer_sha256",
                schema: "dms",
                table: "datei",
                columns: new[] { "mandant_nummer", "sha256" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_dokument_mandant_nummer",
                schema: "dms",
                table: "dokument",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_dokument_objekt_name",
                schema: "dms",
                table: "dokument",
                columns: new[] { "mandant_nummer", "modul", "objektart", "schluessel", "namensschluessel" },
                unique: true,
                filter: "entfernt_am IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_dokumentversion_datei_id",
                schema: "dms",
                table: "dokumentversion",
                column: "datei_id");

            migrationBuilder.CreateIndex(
                name: "ix_dokumentversion_dokument_id_nummer",
                schema: "dms",
                table: "dokumentversion",
                columns: new[] { "dokument_id", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_eingang_zeit",
                schema: "dms",
                table: "eingang",
                column: "zeit");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "aenderung",
                schema: "dms");

            migrationBuilder.DropTable(
                name: "ausgang",
                schema: "dms");

            migrationBuilder.DropTable(
                name: "dateiblock",
                schema: "dms");

            migrationBuilder.DropTable(
                name: "dokumentversion",
                schema: "dms");

            migrationBuilder.DropTable(
                name: "eingang",
                schema: "dms");

            migrationBuilder.DropTable(
                name: "datei",
                schema: "dms");

            migrationBuilder.DropTable(
                name: "dokument",
                schema: "dms");
        }
    }
}
