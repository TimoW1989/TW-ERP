using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TwErp.Kernel.Data.Benutzer.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "benutzer");

            migrationBuilder.CreateTable(
                name: "anmeldeereignis",
                schema: "benutzer",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    zeit = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    art = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    anmeldename = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    benutzer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    terminal_id = table.Column<Guid>(type: "uuid", nullable: true),
                    ip = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    erfolg = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_anmeldeereignis", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "benutzer",
                schema: "benutzer",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    aktiv = table.Column<bool>(type: "boolean", nullable: false),
                    systemverwalter = table.Column<bool>(type: "boolean", nullable: false),
                    demo = table.Column<bool>(type: "boolean", nullable: false),
                    passwort_wechsel_noetig = table.Column<bool>(type: "boolean", nullable: false),
                    ausweis_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    pin_hash = table.Column<string>(type: "text", nullable: true),
                    pin_fehlversuche = table.Column<int>(type: "integer", nullable: false),
                    pin_gesperrt_bis = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    standard_mandant = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    letzte_anmeldung = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    anmeldename = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    anmeldename_normalisiert = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    passwort_hash = table.Column<string>(type: "text", nullable: true),
                    sicherheitsstempel = table.Column<string>(type: "text", nullable: true),
                    aenderungsstempel = table.Column<string>(type: "text", nullable: true),
                    gesperrt_bis = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    sperre_moeglich = table.Column<bool>(type: "boolean", nullable: false),
                    fehlversuche = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_benutzer", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "einstellung",
                schema: "benutzer",
                columns: table => new
                {
                    schluessel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    wert = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_einstellung", x => x.schluessel);
                });

            migrationBuilder.CreateTable(
                name: "rolle",
                schema: "benutzer",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    beschreibung = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    mitgeliefert = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rolle", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "schluessel",
                schema: "benutzer",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    friendly_name = table.Column<string>(type: "text", nullable: true),
                    xml = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_schluessel", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "benutzer_claim",
                schema: "benutzer",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    benutzer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    art = table.Column<string>(type: "text", nullable: true),
                    wert = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_benutzer_claim", x => x.id);
                    table.ForeignKey(
                        name: "fk_benutzer_claim_benutzer_benutzer_id",
                        column: x => x.benutzer_id,
                        principalSchema: "benutzer",
                        principalTable: "benutzer",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "benutzer_login",
                schema: "benutzer",
                columns: table => new
                {
                    anbieter = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    schluessel = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    anzeigename = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    benutzer_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_benutzer_login", x => new { x.anbieter, x.schluessel });
                    table.ForeignKey(
                        name: "fk_benutzer_login_benutzer_benutzer_id",
                        column: x => x.benutzer_id,
                        principalSchema: "benutzer",
                        principalTable: "benutzer",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "benutzer_mandant",
                schema: "benutzer",
                columns: table => new
                {
                    benutzer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_benutzer_mandant", x => new { x.benutzer_id, x.mandant_nummer });
                    table.ForeignKey(
                        name: "fk_benutzer_mandant_benutzer_benutzer_id",
                        column: x => x.benutzer_id,
                        principalSchema: "benutzer",
                        principalTable: "benutzer",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "benutzer_token",
                schema: "benutzer",
                columns: table => new
                {
                    benutzer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    anbieter = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    wert = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_benutzer_token", x => new { x.benutzer_id, x.anbieter, x.name });
                    table.ForeignKey(
                        name: "fk_benutzer_token_benutzer_benutzer_id",
                        column: x => x.benutzer_id,
                        principalSchema: "benutzer",
                        principalTable: "benutzer",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "benutzer_rolle",
                schema: "benutzer",
                columns: table => new
                {
                    benutzer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    rolle_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_benutzer_rolle", x => new { x.benutzer_id, x.mandant_nummer, x.rolle_id });
                    table.ForeignKey(
                        name: "fk_benutzer_rolle_benutzer_benutzer_id",
                        column: x => x.benutzer_id,
                        principalSchema: "benutzer",
                        principalTable: "benutzer",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_benutzer_rolle_rolle_rolle_id",
                        column: x => x.rolle_id,
                        principalSchema: "benutzer",
                        principalTable: "rolle",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "rolle_berechtigung",
                schema: "benutzer",
                columns: table => new
                {
                    rolle_id = table.Column<Guid>(type: "uuid", nullable: false),
                    schluessel = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_rolle_berechtigung", x => new { x.rolle_id, x.schluessel });
                    table.ForeignKey(
                        name: "fk_rolle_berechtigung_rolle_rolle_id",
                        column: x => x.rolle_id,
                        principalSchema: "benutzer",
                        principalTable: "rolle",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_anmeldeereignis_benutzer_id",
                schema: "benutzer",
                table: "anmeldeereignis",
                column: "benutzer_id");

            migrationBuilder.CreateIndex(
                name: "ix_anmeldeereignis_zeit",
                schema: "benutzer",
                table: "anmeldeereignis",
                column: "zeit");

            migrationBuilder.CreateIndex(
                name: "ix_benutzer_anmeldename_normalisiert",
                schema: "benutzer",
                table: "benutzer",
                column: "anmeldename_normalisiert",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_benutzer_ausweis_hash",
                schema: "benutzer",
                table: "benutzer",
                column: "ausweis_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_benutzer_claim_benutzer_id",
                schema: "benutzer",
                table: "benutzer_claim",
                column: "benutzer_id");

            migrationBuilder.CreateIndex(
                name: "ix_benutzer_login_benutzer_id",
                schema: "benutzer",
                table: "benutzer_login",
                column: "benutzer_id");

            migrationBuilder.CreateIndex(
                name: "ix_benutzer_rolle_rolle_id",
                schema: "benutzer",
                table: "benutzer_rolle",
                column: "rolle_id");

            migrationBuilder.CreateIndex(
                name: "ix_rolle_name",
                schema: "benutzer",
                table: "rolle",
                column: "name",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "anmeldeereignis",
                schema: "benutzer");

            migrationBuilder.DropTable(
                name: "benutzer_claim",
                schema: "benutzer");

            migrationBuilder.DropTable(
                name: "benutzer_login",
                schema: "benutzer");

            migrationBuilder.DropTable(
                name: "benutzer_mandant",
                schema: "benutzer");

            migrationBuilder.DropTable(
                name: "benutzer_rolle",
                schema: "benutzer");

            migrationBuilder.DropTable(
                name: "benutzer_token",
                schema: "benutzer");

            migrationBuilder.DropTable(
                name: "einstellung",
                schema: "benutzer");

            migrationBuilder.DropTable(
                name: "rolle_berechtigung",
                schema: "benutzer");

            migrationBuilder.DropTable(
                name: "schluessel",
                schema: "benutzer");

            migrationBuilder.DropTable(
                name: "benutzer",
                schema: "benutzer");

            migrationBuilder.DropTable(
                name: "rolle",
                schema: "benutzer");
        }
    }
}
