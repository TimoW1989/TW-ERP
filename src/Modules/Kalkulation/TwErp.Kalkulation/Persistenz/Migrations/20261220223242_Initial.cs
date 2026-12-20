using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace TwErp.Kalkulation.Persistenz.Migrations;

/// <inheritdoc />
public partial class Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "kalkulation");

        migrationBuilder.CreateTable(
            name: "kalkulation",
            schema: "kalkulation",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                bezeichnung = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                losgroesse = table.Column<int>(type: "integer", nullable: false),
                sondereinzelkosten_fertigung_je_los = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: false),
                erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                geaendert_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                version = table.Column<int>(type: "integer", nullable: false),
                material = table.Column<string>(type: "jsonb", nullable: false),
                zuschlaege = table.Column<string>(type: "jsonb", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_kalkulation", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "arbeitsgang",
            schema: "kalkulation",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                kalkulation_id = table.Column<Guid>(type: "uuid", nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
                nummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                bezeichnung = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                ruestzeit_min = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: false),
                stueckzeit_min = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: false),
                stundensatz_euro = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_arbeitsgang", x => x.id);
                table.ForeignKey(
                    name: "fk_arbeitsgang_kalkulation_kalkulation_id",
                    column: x => x.kalkulation_id,
                    principalSchema: "kalkulation",
                    principalTable: "kalkulation",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "fremdleistung",
            schema: "kalkulation",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                kalkulation_id = table.Column<Guid>(type: "uuid", nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
                bezeichnung = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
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
            name: "ix_arbeitsgang_kalkulation_id_position",
            schema: "kalkulation",
            table: "arbeitsgang",
            columns: new[] { "kalkulation_id", "position" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_fremdleistung_kalkulation_id_position",
            schema: "kalkulation",
            table: "fremdleistung",
            columns: new[] { "kalkulation_id", "position" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_kalkulation_mandant_nummer",
            schema: "kalkulation",
            table: "kalkulation",
            column: "mandant_nummer");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "arbeitsgang",
            schema: "kalkulation");

        migrationBuilder.DropTable(
            name: "fremdleistung",
            schema: "kalkulation");

        migrationBuilder.DropTable(
            name: "kalkulation",
            schema: "kalkulation");
    }
}
