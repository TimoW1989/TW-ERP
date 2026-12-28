using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Auftrag.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Abgleich : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_abweichung_auftrag_id",
                schema: "auftrag",
                table: "abweichung");

            migrationBuilder.DropColumn(
                name: "status",
                schema: "auftrag",
                table: "klaerungspunkt");

            migrationBuilder.DropColumn(
                name: "wert",
                schema: "auftrag",
                table: "klaerungspunkt");

            migrationBuilder.AddColumn<string>(
                name: "artikelgrund",
                schema: "auftrag",
                table: "position",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "erstmuster",
                schema: "auftrag",
                table: "position",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AlterColumn<string>(
                name: "vermerk",
                schema: "auftrag",
                table: "klaerungspunkt",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(1000)",
                oldMaxLength: 1000,
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "antwort",
                schema: "auftrag",
                table: "klaerungspunkt",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "antwort_am",
                schema: "auftrag",
                table: "klaerungspunkt",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "antwort_von",
                schema: "auftrag",
                table: "klaerungspunkt",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "erledigt",
                schema: "auftrag",
                table: "klaerungspunkt",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "menge",
                schema: "auftrag",
                table: "klaerungspunkt",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "positionsnummer",
                schema: "auftrag",
                table: "klaerungspunkt",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateOnly>(
                name: "tag",
                schema: "auftrag",
                table: "klaerungspunkt",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "tage",
                schema: "auftrag",
                table: "klaerungspunkt",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "hinfaelliger_termin",
                schema: "auftrag",
                table: "einteilung",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "hinweis",
                schema: "auftrag",
                table: "einteilung",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "freigabe_frei_euro",
                schema: "auftrag",
                table: "einstellung",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 500m);

            migrationBuilder.AddColumn<decimal>(
                name: "freigabe_prozent",
                schema: "auftrag",
                table: "einstellung",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 5m);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "abgleich_am",
                schema: "auftrag",
                table: "auftrag",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "abgleich_von",
                schema: "auftrag",
                table: "auftrag",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "abgleichstand",
                schema: "auftrag",
                table: "auftrag",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "rueckgabe_am",
                schema: "auftrag",
                table: "auftrag",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "rueckgabe_von",
                schema: "auftrag",
                table: "auftrag",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "rueckgabegrund",
                schema: "auftrag",
                table: "auftrag",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "rueckgabestand",
                schema: "auftrag",
                table: "auftrag",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "laut_je",
                schema: "auftrag",
                table: "abweichung",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "laut_zahl",
                schema: "auftrag",
                table: "abweichung",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "positionsnummer",
                schema: "auftrag",
                table: "abweichung",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "unser_je",
                schema: "auftrag",
                table: "abweichung",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "unser_zahl",
                schema: "auftrag",
                table: "abweichung",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_abweichung_auftrag_id_position_id_merkmal",
                schema: "auftrag",
                table: "abweichung",
                columns: new[] { "auftrag_id", "position_id", "merkmal" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_abweichung_auftrag_id_position_id_merkmal",
                schema: "auftrag",
                table: "abweichung");

            migrationBuilder.DropColumn(
                name: "artikelgrund",
                schema: "auftrag",
                table: "position");

            migrationBuilder.DropColumn(
                name: "erstmuster",
                schema: "auftrag",
                table: "position");

            migrationBuilder.DropColumn(
                name: "antwort",
                schema: "auftrag",
                table: "klaerungspunkt");

            migrationBuilder.DropColumn(
                name: "antwort_am",
                schema: "auftrag",
                table: "klaerungspunkt");

            migrationBuilder.DropColumn(
                name: "antwort_von",
                schema: "auftrag",
                table: "klaerungspunkt");

            migrationBuilder.DropColumn(
                name: "erledigt",
                schema: "auftrag",
                table: "klaerungspunkt");

            migrationBuilder.DropColumn(
                name: "menge",
                schema: "auftrag",
                table: "klaerungspunkt");

            migrationBuilder.DropColumn(
                name: "positionsnummer",
                schema: "auftrag",
                table: "klaerungspunkt");

            migrationBuilder.DropColumn(
                name: "tag",
                schema: "auftrag",
                table: "klaerungspunkt");

            migrationBuilder.DropColumn(
                name: "tage",
                schema: "auftrag",
                table: "klaerungspunkt");

            migrationBuilder.DropColumn(
                name: "hinfaelliger_termin",
                schema: "auftrag",
                table: "einteilung");

            migrationBuilder.DropColumn(
                name: "hinweis",
                schema: "auftrag",
                table: "einteilung");

            migrationBuilder.DropColumn(
                name: "freigabe_frei_euro",
                schema: "auftrag",
                table: "einstellung");

            migrationBuilder.DropColumn(
                name: "freigabe_prozent",
                schema: "auftrag",
                table: "einstellung");

            migrationBuilder.DropColumn(
                name: "abgleich_am",
                schema: "auftrag",
                table: "auftrag");

            migrationBuilder.DropColumn(
                name: "abgleich_von",
                schema: "auftrag",
                table: "auftrag");

            migrationBuilder.DropColumn(
                name: "abgleichstand",
                schema: "auftrag",
                table: "auftrag");

            migrationBuilder.DropColumn(
                name: "rueckgabe_am",
                schema: "auftrag",
                table: "auftrag");

            migrationBuilder.DropColumn(
                name: "rueckgabe_von",
                schema: "auftrag",
                table: "auftrag");

            migrationBuilder.DropColumn(
                name: "rueckgabegrund",
                schema: "auftrag",
                table: "auftrag");

            migrationBuilder.DropColumn(
                name: "rueckgabestand",
                schema: "auftrag",
                table: "auftrag");

            migrationBuilder.DropColumn(
                name: "laut_je",
                schema: "auftrag",
                table: "abweichung");

            migrationBuilder.DropColumn(
                name: "laut_zahl",
                schema: "auftrag",
                table: "abweichung");

            migrationBuilder.DropColumn(
                name: "positionsnummer",
                schema: "auftrag",
                table: "abweichung");

            migrationBuilder.DropColumn(
                name: "unser_je",
                schema: "auftrag",
                table: "abweichung");

            migrationBuilder.DropColumn(
                name: "unser_zahl",
                schema: "auftrag",
                table: "abweichung");

            migrationBuilder.AlterColumn<string>(
                name: "vermerk",
                schema: "auftrag",
                table: "klaerungspunkt",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(500)",
                oldMaxLength: 500,
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "status",
                schema: "auftrag",
                table: "klaerungspunkt",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "wert",
                schema: "auftrag",
                table: "klaerungspunkt",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_abweichung_auftrag_id",
                schema: "auftrag",
                table: "abweichung",
                column: "auftrag_id");
        }
    }
}
