using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Vorgang.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Rueckfragen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "angelegt_von_id",
                schema: "vorgang",
                table: "aufgabe",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "bezug_art",
                schema: "vorgang",
                table: "aufgabe",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "bezug_modul",
                schema: "vorgang",
                table: "aufgabe",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "persoenlich",
                schema: "vorgang",
                table: "aufgabe",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "rueckfrage_id",
                schema: "vorgang",
                table: "aufgabe",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "rueckfrage",
                schema: "vorgang",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    nummer = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    eingabe = table.Column<Guid>(type: "uuid", nullable: false),
                    typ = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    objektschluessel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    datum = table.Column<DateOnly>(type: "date", nullable: true),
                    absender_id = table.Column<Guid>(type: "uuid", nullable: false),
                    absender = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    absender_rolle = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    zur_kenntnis = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    beteiligte = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    entscheidung = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    entscheidungsdatum = table.Column<DateOnly>(type: "date", nullable: true),
                    antwort = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    beantwortet_von = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    beantwortet_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    gelesen_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    folge_offen = table.Column<bool>(type: "boolean", nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rueckfrage", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "vertretung",
                schema: "vorgang",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    person_id = table.Column<Guid>(type: "uuid", nullable: false),
                    person = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    vertreter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    vertreter = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    von = table.Column<DateOnly>(type: "date", nullable: false),
                    bis = table.Column<DateOnly>(type: "date", nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_vertretung", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "rueckfragebeitrag",
                schema: "vorgang",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    rueckfrage_id = table.Column<Guid>(type: "uuid", nullable: false),
                    eingabe = table.Column<Guid>(type: "uuid", nullable: true),
                    zeit = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    art = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    wer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    text = table.Column<string>(type: "character varying(2300)", maxLength: 2300, nullable: true),
                    entscheidung = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    datum = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rueckfragebeitrag", x => x.id);
                    table.ForeignKey(
                        name: "fk_rueckfragebeitrag_rueckfrage_rueckfrage_id",
                        column: x => x.rueckfrage_id,
                        principalSchema: "vorgang",
                        principalTable: "rueckfrage",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "rueckfragebeleg",
                schema: "vorgang",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    rueckfrage_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dokument = table.Column<Guid>(type: "uuid", nullable: false),
                    dokumentversion = table.Column<int>(type: "integer", nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rueckfragebeleg", x => x.id);
                    table.ForeignKey(
                        name: "fk_rueckfragebeleg_rueckfrage_rueckfrage_id",
                        column: x => x.rueckfrage_id,
                        principalSchema: "vorgang",
                        principalTable: "rueckfrage",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_aufgabe_rueckfrage_id",
                schema: "vorgang",
                table: "aufgabe",
                column: "rueckfrage_id",
                filter: "rueckfrage_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_rueckfrage_mandant_nummer",
                schema: "vorgang",
                table: "rueckfrage",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_rueckfrage_mandant_nummer_eingabe",
                schema: "vorgang",
                table: "rueckfrage",
                columns: new[] { "mandant_nummer", "eingabe" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_rueckfrage_mandant_nummer_nummer",
                schema: "vorgang",
                table: "rueckfrage",
                columns: new[] { "mandant_nummer", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_rueckfrage_mandant_nummer_status",
                schema: "vorgang",
                table: "rueckfrage",
                columns: new[] { "mandant_nummer", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_rueckfrage_mandant_nummer_typ_objektschluessel",
                schema: "vorgang",
                table: "rueckfrage",
                columns: new[] { "mandant_nummer", "typ", "objektschluessel" });

            migrationBuilder.CreateIndex(
                name: "ix_rueckfragebeitrag_mandant_nummer",
                schema: "vorgang",
                table: "rueckfragebeitrag",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_rueckfragebeitrag_rueckfrage_id_eingabe",
                schema: "vorgang",
                table: "rueckfragebeitrag",
                columns: new[] { "rueckfrage_id", "eingabe" },
                unique: true,
                filter: "eingabe IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_rueckfragebeitrag_rueckfrage_id_zeit",
                schema: "vorgang",
                table: "rueckfragebeitrag",
                columns: new[] { "rueckfrage_id", "zeit" });

            migrationBuilder.CreateIndex(
                name: "ix_rueckfragebeleg_mandant_nummer",
                schema: "vorgang",
                table: "rueckfragebeleg",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_rueckfragebeleg_rueckfrage_id_dokument_dokumentversion",
                schema: "vorgang",
                table: "rueckfragebeleg",
                columns: new[] { "rueckfrage_id", "dokument", "dokumentversion" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_vertretung_mandant_nummer",
                schema: "vorgang",
                table: "vertretung",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_vertretung_mandant_nummer_person_id_bis",
                schema: "vorgang",
                table: "vertretung",
                columns: new[] { "mandant_nummer", "person_id", "bis" });

            migrationBuilder.CreateIndex(
                name: "ix_vertretung_mandant_nummer_vertreter_id_bis",
                schema: "vorgang",
                table: "vertretung",
                columns: new[] { "mandant_nummer", "vertreter_id", "bis" });

            migrationBuilder.AddForeignKey(
                name: "fk_aufgabe_rueckfrage_rueckfrage_id",
                schema: "vorgang",
                table: "aufgabe",
                column: "rueckfrage_id",
                principalSchema: "vorgang",
                principalTable: "rueckfrage",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_aufgabe_rueckfrage_rueckfrage_id",
                schema: "vorgang",
                table: "aufgabe");

            migrationBuilder.DropTable(
                name: "rueckfragebeitrag",
                schema: "vorgang");

            migrationBuilder.DropTable(
                name: "rueckfragebeleg",
                schema: "vorgang");

            migrationBuilder.DropTable(
                name: "vertretung",
                schema: "vorgang");

            migrationBuilder.DropTable(
                name: "rueckfrage",
                schema: "vorgang");

            migrationBuilder.DropIndex(
                name: "ix_aufgabe_rueckfrage_id",
                schema: "vorgang",
                table: "aufgabe");

            migrationBuilder.DropColumn(
                name: "angelegt_von_id",
                schema: "vorgang",
                table: "aufgabe");

            migrationBuilder.DropColumn(
                name: "bezug_art",
                schema: "vorgang",
                table: "aufgabe");

            migrationBuilder.DropColumn(
                name: "bezug_modul",
                schema: "vorgang",
                table: "aufgabe");

            migrationBuilder.DropColumn(
                name: "persoenlich",
                schema: "vorgang",
                table: "aufgabe");

            migrationBuilder.DropColumn(
                name: "rueckfrage_id",
                schema: "vorgang",
                table: "aufgabe");
        }
    }
}
