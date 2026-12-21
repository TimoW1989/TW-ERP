using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TwErp.Kalkulation.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Rechenkern : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "stundensatz_euro",
                schema: "kalkulation",
                table: "arbeitsgang",
                newName: "maschinensatz_euro");

            migrationBuilder.AddColumn<decimal>(
                name: "ausschuss_prozent",
                schema: "kalkulation",
                table: "kalkulation",
                type: "numeric(7,4)",
                precision: 7,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "einstellteile",
                schema: "kalkulation",
                table: "kalkulation",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "fertiggewicht_kg",
                schema: "kalkulation",
                table: "kalkulation",
                type: "numeric(14,6)",
                precision: 14,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "oberflaeche_m2",
                schema: "kalkulation",
                table: "kalkulation",
                type: "numeric(14,6)",
                precision: 14,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "preiseinheit",
                schema: "kalkulation",
                table: "kalkulation",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "regelwerk",
                schema: "kalkulation",
                table: "kalkulation",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<string>(
                name: "schnappschuss",
                schema: "kalkulation",
                table: "kalkulation",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "bedienanteil",
                schema: "kalkulation",
                table: "arbeitsgang",
                type: "numeric(8,4)",
                precision: 8,
                scale: 4,
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<decimal>(
                name: "energie_bereitschaft_euro",
                schema: "kalkulation",
                table: "arbeitsgang",
                type: "numeric(14,4)",
                precision: 14,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "energie_betrieb_euro",
                schema: "kalkulation",
                table: "arbeitsgang",
                type: "numeric(14,4)",
                precision: 14,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "fremd_basis",
                schema: "kalkulation",
                table: "arbeitsgang",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "fremd_lieferant",
                schema: "kalkulation",
                table: "arbeitsgang",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "fremd_lieferzeit_at",
                schema: "kalkulation",
                table: "arbeitsgang",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "fremd_mindestpreis_euro",
                schema: "kalkulation",
                table: "arbeitsgang",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "fremd_preis_euro",
                schema: "kalkulation",
                table: "arbeitsgang",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "fremd_transport_euro",
                schema: "kalkulation",
                table: "arbeitsgang",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "lohnsatz_euro",
                schema: "kalkulation",
                table: "arbeitsgang",
                type: "numeric(14,4)",
                precision: 14,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ruestlohnsatz_euro",
                schema: "kalkulation",
                table: "arbeitsgang",
                type: "numeric(14,4)",
                precision: 14,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "satz_ungeteilt",
                schema: "kalkulation",
                table: "arbeitsgang",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "verbrauch_je_stueck_euro",
                schema: "kalkulation",
                table: "arbeitsgang",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "einmalkosten",
                schema: "kalkulation",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    kalkulation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    betrag_euro = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    verrechnung = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    amortisationsmenge = table.Column<int>(type: "integer", nullable: true),
                    je_los = table.Column<bool>(type: "boolean", nullable: false),
                    eigentum = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    betriebsmittel = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_einmalkosten", x => x.id);
                    table.ForeignKey(
                        name: "fk_einmalkosten_kalkulation_kalkulation_id",
                        column: x => x.kalkulation_id,
                        principalSchema: "kalkulation",
                        principalTable: "kalkulation",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_einmalkosten_kalkulation_id_position",
                schema: "kalkulation",
                table: "einmalkosten",
                columns: new[] { "kalkulation_id", "position" },
                unique: true);

            // M1–M3 (Konzept Kalkulation-Ausbau 6): bisheriger Gesamtsatz bleibt ungeteilt im Maschinensatz (Lohn 0, Bedienanteil 1,
            // Energie 0), Sondereinzelkosten je Los werden umgelegte Einmalkosten je Los, Fremdleistungen je Stück werden
            // Fremdarbeitsgänge hinter dem letzten Arbeitsgang. Bestehende Kalkulationen bleiben Regelwerk 1; den Schnappschuss
            // schreibt der Start (AltbestandSchnappschuesse), Preise ändern sich erst beim nächsten Sichern.
            migrationBuilder.Sql("""
                update "kalkulation".arbeitsgang set satz_ungeteilt = true;
                insert into "kalkulation".einmalkosten (kalkulation_id, position, art, bezeichnung, betrag_euro, verrechnung, je_los, eigentum)
                    select id, 1, 'Sonstiges', 'Sondereinzelkosten Fertigung (Altbestand)', sondereinzelkosten_fertigung_je_los, 'Umlegen', true, 'Eigen'
                    from "kalkulation".kalkulation where sondereinzelkosten_fertigung_je_los <> 0;
                insert into "kalkulation".arbeitsgang (kalkulation_id, position, nummer, bezeichnung, ruestzeit_min, stueckzeit_min, maschinensatz_euro,
                        satz_uebersteuert, zeiten_uebersteuert, fremd_basis, fremd_preis_euro)
                    select f.kalkulation_id, coalesce(a.max_pos, 0) + f.position,
                        lpad(((coalesce(a.max_nr, 0) / 10 + f.position) * 10)::text, 4, '0'),
                        f.bezeichnung, 0, 0, 0, false, false, 'JeStueck', f.preis_je_stueck
                    from "kalkulation".fremdleistung f
                    left join (select kalkulation_id, max(position) as max_pos,
                            max(case when nummer ~ '^[0-9]{1,8}$' then nummer::int end) as max_nr
                        from "kalkulation".arbeitsgang group by kalkulation_id) a on a.kalkulation_id = f.kalkulation_id;
                """);

            migrationBuilder.DropTable(
                name: "fremdleistung",
                schema: "kalkulation");

            migrationBuilder.DropColumn(
                name: "sondereinzelkosten_fertigung_je_los",
                schema: "kalkulation",
                table: "kalkulation");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "maschinensatz_euro",
                schema: "kalkulation",
                table: "arbeitsgang",
                newName: "stundensatz_euro");

            migrationBuilder.AddColumn<decimal>(
                name: "sondereinzelkosten_fertigung_je_los",
                schema: "kalkulation",
                table: "kalkulation",
                type: "numeric(14,4)",
                precision: 14,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "fremdleistung",
                schema: "kalkulation",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    bezeichnung = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    kalkulation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    preis_je_stueck = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_fremdleistung", x => x.id);
                    table.ForeignKey(
                        name: "fk_fremdleistung_kalkulation_kalkulation_id",
                        column: x => x.kalkulation_id,
                        principalSchema: "kalkulation",
                        principalTable: "kalkulation",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_fremdleistung_kalkulation_id_position",
                schema: "kalkulation",
                table: "fremdleistung",
                columns: new[] { "kalkulation_id", "position" },
                unique: true);

            // Zurück: Fremdarbeitsgänge werden Fremdleistungen je Stück (andere Basen gehen verloren), umgelegte Einmalkosten je Los
            // werden Sondereinzelkosten; separat ausgewiesene Einmalkosten und Lohn-/Energieanteile entfallen.
            migrationBuilder.Sql("""
                insert into "kalkulation".fremdleistung (kalkulation_id, position, bezeichnung, preis_je_stueck)
                    select kalkulation_id, row_number() over (partition by kalkulation_id order by position), bezeichnung,
                        case when fremd_basis = 'JeStueck' then fremd_preis_euro else 0 end
                    from "kalkulation".arbeitsgang where fremd_basis is not null;
                delete from "kalkulation".arbeitsgang where fremd_basis is not null;
                update "kalkulation".arbeitsgang set stundensatz_euro = stundensatz_euro + lohnsatz_euro * bedienanteil + energie_betrieb_euro;
                update "kalkulation".kalkulation k set sondereinzelkosten_fertigung_je_los = e.summe
                    from (select kalkulation_id, sum(betrag_euro) as summe from "kalkulation".einmalkosten
                        where verrechnung <> 'Separat' group by kalkulation_id) e
                    where e.kalkulation_id = k.id;
                """);

            migrationBuilder.DropTable(
                name: "einmalkosten",
                schema: "kalkulation");

            migrationBuilder.DropColumn(
                name: "ausschuss_prozent",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropColumn(
                name: "einstellteile",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropColumn(
                name: "fertiggewicht_kg",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropColumn(
                name: "oberflaeche_m2",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropColumn(
                name: "preiseinheit",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropColumn(
                name: "regelwerk",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropColumn(
                name: "schnappschuss",
                schema: "kalkulation",
                table: "kalkulation");

            migrationBuilder.DropColumn(
                name: "bedienanteil",
                schema: "kalkulation",
                table: "arbeitsgang");

            migrationBuilder.DropColumn(
                name: "energie_bereitschaft_euro",
                schema: "kalkulation",
                table: "arbeitsgang");

            migrationBuilder.DropColumn(
                name: "energie_betrieb_euro",
                schema: "kalkulation",
                table: "arbeitsgang");

            migrationBuilder.DropColumn(
                name: "fremd_basis",
                schema: "kalkulation",
                table: "arbeitsgang");

            migrationBuilder.DropColumn(
                name: "fremd_lieferant",
                schema: "kalkulation",
                table: "arbeitsgang");

            migrationBuilder.DropColumn(
                name: "fremd_lieferzeit_at",
                schema: "kalkulation",
                table: "arbeitsgang");

            migrationBuilder.DropColumn(
                name: "fremd_mindestpreis_euro",
                schema: "kalkulation",
                table: "arbeitsgang");

            migrationBuilder.DropColumn(
                name: "fremd_preis_euro",
                schema: "kalkulation",
                table: "arbeitsgang");

            migrationBuilder.DropColumn(
                name: "fremd_transport_euro",
                schema: "kalkulation",
                table: "arbeitsgang");

            migrationBuilder.DropColumn(
                name: "lohnsatz_euro",
                schema: "kalkulation",
                table: "arbeitsgang");

            migrationBuilder.DropColumn(
                name: "ruestlohnsatz_euro",
                schema: "kalkulation",
                table: "arbeitsgang");

            migrationBuilder.DropColumn(
                name: "satz_ungeteilt",
                schema: "kalkulation",
                table: "arbeitsgang");

            migrationBuilder.DropColumn(
                name: "verbrauch_je_stueck_euro",
                schema: "kalkulation",
                table: "arbeitsgang");
        }
    }
}
