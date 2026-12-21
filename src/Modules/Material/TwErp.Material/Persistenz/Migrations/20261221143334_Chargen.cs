using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Material.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Chargen : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "charge",
                schema: "material",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    nummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    artikel_id = table.Column<Guid>(type: "uuid", nullable: false),
                    artikel_nummer = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    artikel_index = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    stufe = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    menge = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    einheit = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    laenge_mm = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    breite_mm = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    dicke_mm = table.Column<decimal>(type: "numeric(12,3)", precision: 12, scale: 3, nullable: true),
                    masse_kg = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    masse_herkunft = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    masse_rechenweg = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    rezyklat_anteil_prozent = table.Column<decimal>(type: "numeric(18,10)", precision: 18, scale: 10, nullable: false),
                    rezyklat_eingabe = table.Column<decimal>(type: "numeric(18,10)", precision: 18, scale: 10, nullable: true),
                    entstanden_am = table.Column<DateOnly>(type: "date", nullable: false),
                    haltbar_bis = table.Column<DateOnly>(type: "date", nullable: true),
                    lieferant = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    lieferanten_charge = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    schmelze = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    status = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    sperrgrund = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    herkunftsbeleg = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_charge", x => x.id);
                    table.ForeignKey(
                        name: "fk_charge_artikel_artikel_id",
                        column: x => x.artikel_id,
                        principalSchema: "material",
                        principalTable: "artikel",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "zeugnis",
                schema: "material",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    art = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                    nummer = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    aussteller = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    datum = table.Column<DateOnly>(type: "date", nullable: true),
                    dokument = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_zeugnis", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "chargenbezug",
                schema: "material",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    kind_id = table.Column<Guid>(type: "uuid", nullable: false),
                    eltern_id = table.Column<Guid>(type: "uuid", nullable: false),
                    eltern_nummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    art = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    menge = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    einheit = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    masse_kg = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_chargenbezug", x => x.id);
                    table.CheckConstraint("ck_chargenbezug_kein_selbstbezug", "eltern_id <> kind_id");
                    table.ForeignKey(
                        name: "fk_chargenbezug_charge_eltern_id",
                        column: x => x.eltern_id,
                        principalSchema: "material",
                        principalTable: "charge",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_chargenbezug_charge_kind_id",
                        column: x => x.kind_id,
                        principalSchema: "material",
                        principalTable: "charge",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "zeugnis_charge",
                schema: "material",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    zeugnis_id = table.Column<Guid>(type: "uuid", nullable: false),
                    charge_id = table.Column<Guid>(type: "uuid", nullable: false),
                    charge_nummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_zeugnis_charge", x => x.id);
                    table.ForeignKey(
                        name: "fk_zeugnis_charge_charge_charge_id",
                        column: x => x.charge_id,
                        principalSchema: "material",
                        principalTable: "charge",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_zeugnis_charge_zeugnis_zeugnis_id",
                        column: x => x.zeugnis_id,
                        principalSchema: "material",
                        principalTable: "zeugnis",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_charge_artikel_id",
                schema: "material",
                table: "charge",
                column: "artikel_id");

            migrationBuilder.CreateIndex(
                name: "ix_charge_mandant_nummer",
                schema: "material",
                table: "charge",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_charge_mandant_nummer_nummer",
                schema: "material",
                table: "charge",
                columns: new[] { "mandant_nummer", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_chargenbezug_eltern_id",
                schema: "material",
                table: "chargenbezug",
                column: "eltern_id");

            migrationBuilder.CreateIndex(
                name: "ix_chargenbezug_kind_id_eltern_id_art",
                schema: "material",
                table: "chargenbezug",
                columns: new[] { "kind_id", "eltern_id", "art" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_chargenbezug_mandant_nummer",
                schema: "material",
                table: "chargenbezug",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_zeugnis_mandant_nummer",
                schema: "material",
                table: "zeugnis",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_zeugnis_mandant_nummer_aussteller_nummer",
                schema: "material",
                table: "zeugnis",
                columns: new[] { "mandant_nummer", "aussteller", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_zeugnis_charge_charge_id",
                schema: "material",
                table: "zeugnis_charge",
                column: "charge_id");

            migrationBuilder.CreateIndex(
                name: "ix_zeugnis_charge_zeugnis_id_charge_id",
                schema: "material",
                table: "zeugnis_charge",
                columns: new[] { "zeugnis_id", "charge_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "chargenbezug",
                schema: "material");

            migrationBuilder.DropTable(
                name: "zeugnis_charge",
                schema: "material");

            migrationBuilder.DropTable(
                name: "charge",
                schema: "material");

            migrationBuilder.DropTable(
                name: "zeugnis",
                schema: "material");
        }
    }
}
