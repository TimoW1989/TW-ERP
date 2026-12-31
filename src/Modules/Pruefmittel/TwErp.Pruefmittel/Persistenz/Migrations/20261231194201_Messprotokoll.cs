using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Pruefmittel.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Messprotokoll : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "feuchte_bis",
                schema: "pruefmittel",
                table: "pruefmitteltyp",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "geforderte_normale",
                schema: "pruefmittel",
                table: "pruefmitteltyp",
                type: "character varying(210)",
                maxLength: 210,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "messunsicherheit",
                schema: "pruefmittel",
                table: "pruefmitteltyp",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "mit_plan",
                schema: "pruefmittel",
                table: "pruefmitteltyp",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "regel",
                schema: "pruefmittel",
                table: "pruefmitteltyp",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Einfach");

            migrationBuilder.AddColumn<decimal>(
                name: "temperatur_bis",
                schema: "pruefmittel",
                table: "pruefmitteltyp",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "temperatur_von",
                schema: "pruefmittel",
                table: "pruefmitteltyp",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "feuchte_bis",
                schema: "pruefmittel",
                table: "pruefmittel",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "geforderte_normale",
                schema: "pruefmittel",
                table: "pruefmittel",
                type: "character varying(210)",
                maxLength: 210,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "messunsicherheit",
                schema: "pruefmittel",
                table: "pruefmittel",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "regel",
                schema: "pruefmittel",
                table: "pruefmittel",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Einfach");

            migrationBuilder.AddColumn<decimal>(
                name: "temperatur_bis",
                schema: "pruefmittel",
                table: "pruefmittel",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "temperatur_von",
                schema: "pruefmittel",
                table: "pruefmittel",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "entscheidungsgrund",
                schema: "pruefmittel",
                table: "kalibriervorgang",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "feuchte",
                schema: "pruefmittel",
                table: "kalibriervorgang",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "feuchte_bis",
                schema: "pruefmittel",
                table: "kalibriervorgang",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "geforderte_normale",
                schema: "pruefmittel",
                table: "kalibriervorgang",
                type: "character varying(210)",
                maxLength: 210,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "justiert",
                schema: "pruefmittel",
                table: "kalibriervorgang",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "messunsicherheit",
                schema: "pruefmittel",
                table: "kalibriervorgang",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "mit_protokoll",
                schema: "pruefmittel",
                table: "kalibriervorgang",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "regel",
                schema: "pruefmittel",
                table: "kalibriervorgang",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "temperatur",
                schema: "pruefmittel",
                table: "kalibriervorgang",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "temperatur_bis",
                schema: "pruefmittel",
                table: "kalibriervorgang",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "temperatur_von",
                schema: "pruefmittel",
                table: "kalibriervorgang",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "messpunkt",
                schema: "pruefmittel",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    pruefmittel_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nr = table.Column<int>(type: "integer", nullable: false),
                    soll = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    grenze = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    text = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_messpunkt", x => x.id);
                    table.ForeignKey(
                        name: "fk_messpunkt_pruefmittel_pruefmittel_id",
                        column: x => x.pruefmittel_id,
                        principalSchema: "pruefmittel",
                        principalTable: "pruefmittel",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "messwert",
                schema: "pruefmittel",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    vorgang_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nr = table.Column<int>(type: "integer", nullable: false),
                    text = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    soll = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    grenze = table.Column<decimal>(type: "numeric(24,15)", precision: 24, scale: 15, nullable: false),
                    vorgefunden = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    hinterlassen = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_messwert", x => x.id);
                    table.ForeignKey(
                        name: "fk_messwert_kalibriervorgang_vorgang_id",
                        column: x => x.vorgang_id,
                        principalSchema: "pruefmittel",
                        principalTable: "kalibriervorgang",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "typmesspunkt",
                schema: "pruefmittel",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    typ_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nr = table.Column<int>(type: "integer", nullable: false),
                    soll = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    grenze = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    text = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_typmesspunkt", x => x.id);
                    table.ForeignKey(
                        name: "fk_typmesspunkt_pruefmitteltyp_typ_id",
                        column: x => x.typ_id,
                        principalSchema: "pruefmittel",
                        principalTable: "pruefmitteltyp",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "verwendetes_normal",
                schema: "pruefmittel",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    vorgang_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    typ = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    seriennummer = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    kalibrierung = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    zeugnisnummer = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    labor = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    kalibriert_am = table.Column<DateOnly>(type: "date", nullable: false),
                    gueltig_bis = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_verwendetes_normal", x => x.id);
                    table.ForeignKey(
                        name: "fk_verwendetes_normal_kalibriervorgang_vorgang_id",
                        column: x => x.vorgang_id,
                        principalSchema: "pruefmittel",
                        principalTable: "kalibriervorgang",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ux_kalibriervorgang_in_arbeit",
                schema: "pruefmittel",
                table: "kalibriervorgang",
                column: "pruefmittel_id",
                unique: true,
                filter: "status = 'InArbeit'");

            migrationBuilder.CreateIndex(
                name: "ix_messpunkt_mandant_nummer",
                schema: "pruefmittel",
                table: "messpunkt",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_messpunkt_pruefmittel_id_nr",
                schema: "pruefmittel",
                table: "messpunkt",
                columns: new[] { "pruefmittel_id", "nr" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_messwert_mandant_nummer",
                schema: "pruefmittel",
                table: "messwert",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_messwert_vorgang_id_nr",
                schema: "pruefmittel",
                table: "messwert",
                columns: new[] { "vorgang_id", "nr" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_typmesspunkt_mandant_nummer",
                schema: "pruefmittel",
                table: "typmesspunkt",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_typmesspunkt_typ_id_nr",
                schema: "pruefmittel",
                table: "typmesspunkt",
                columns: new[] { "typ_id", "nr" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_verwendetes_normal_mandant_nummer",
                schema: "pruefmittel",
                table: "verwendetes_normal",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_verwendetes_normal_vorgang_id_nummer",
                schema: "pruefmittel",
                table: "verwendetes_normal",
                columns: new[] { "vorgang_id", "nummer" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "messpunkt",
                schema: "pruefmittel");

            migrationBuilder.DropTable(
                name: "messwert",
                schema: "pruefmittel");

            migrationBuilder.DropTable(
                name: "typmesspunkt",
                schema: "pruefmittel");

            migrationBuilder.DropTable(
                name: "verwendetes_normal",
                schema: "pruefmittel");

            migrationBuilder.DropIndex(
                name: "ux_kalibriervorgang_in_arbeit",
                schema: "pruefmittel",
                table: "kalibriervorgang");

            migrationBuilder.DropColumn(
                name: "feuchte_bis",
                schema: "pruefmittel",
                table: "pruefmitteltyp");

            migrationBuilder.DropColumn(
                name: "geforderte_normale",
                schema: "pruefmittel",
                table: "pruefmitteltyp");

            migrationBuilder.DropColumn(
                name: "messunsicherheit",
                schema: "pruefmittel",
                table: "pruefmitteltyp");

            migrationBuilder.DropColumn(
                name: "mit_plan",
                schema: "pruefmittel",
                table: "pruefmitteltyp");

            migrationBuilder.DropColumn(
                name: "regel",
                schema: "pruefmittel",
                table: "pruefmitteltyp");

            migrationBuilder.DropColumn(
                name: "temperatur_bis",
                schema: "pruefmittel",
                table: "pruefmitteltyp");

            migrationBuilder.DropColumn(
                name: "temperatur_von",
                schema: "pruefmittel",
                table: "pruefmitteltyp");

            migrationBuilder.DropColumn(
                name: "feuchte_bis",
                schema: "pruefmittel",
                table: "pruefmittel");

            migrationBuilder.DropColumn(
                name: "geforderte_normale",
                schema: "pruefmittel",
                table: "pruefmittel");

            migrationBuilder.DropColumn(
                name: "messunsicherheit",
                schema: "pruefmittel",
                table: "pruefmittel");

            migrationBuilder.DropColumn(
                name: "regel",
                schema: "pruefmittel",
                table: "pruefmittel");

            migrationBuilder.DropColumn(
                name: "temperatur_bis",
                schema: "pruefmittel",
                table: "pruefmittel");

            migrationBuilder.DropColumn(
                name: "temperatur_von",
                schema: "pruefmittel",
                table: "pruefmittel");

            migrationBuilder.DropColumn(
                name: "entscheidungsgrund",
                schema: "pruefmittel",
                table: "kalibriervorgang");

            migrationBuilder.DropColumn(
                name: "feuchte",
                schema: "pruefmittel",
                table: "kalibriervorgang");

            migrationBuilder.DropColumn(
                name: "feuchte_bis",
                schema: "pruefmittel",
                table: "kalibriervorgang");

            migrationBuilder.DropColumn(
                name: "geforderte_normale",
                schema: "pruefmittel",
                table: "kalibriervorgang");

            migrationBuilder.DropColumn(
                name: "justiert",
                schema: "pruefmittel",
                table: "kalibriervorgang");

            migrationBuilder.DropColumn(
                name: "messunsicherheit",
                schema: "pruefmittel",
                table: "kalibriervorgang");

            migrationBuilder.DropColumn(
                name: "mit_protokoll",
                schema: "pruefmittel",
                table: "kalibriervorgang");

            migrationBuilder.DropColumn(
                name: "regel",
                schema: "pruefmittel",
                table: "kalibriervorgang");

            migrationBuilder.DropColumn(
                name: "temperatur",
                schema: "pruefmittel",
                table: "kalibriervorgang");

            migrationBuilder.DropColumn(
                name: "temperatur_bis",
                schema: "pruefmittel",
                table: "kalibriervorgang");

            migrationBuilder.DropColumn(
                name: "temperatur_von",
                schema: "pruefmittel",
                table: "kalibriervorgang");
        }
    }
}
