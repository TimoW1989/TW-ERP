using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TwErp.Qualitaet.Persistenz.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "qualitaet");

            migrationBuilder.CreateTable(
                name: "aenderung",
                schema: "qualitaet",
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
                schema: "qualitaet",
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
                schema: "qualitaet",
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
                name: "einstellung",
                schema: "qualitaet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    allein_freigeben = table.Column<bool>(type: "boolean", nullable: false),
                    frist_tage = table.Column<int>(type: "integer", nullable: false),
                    wirksamkeit_tage = table.Column<int>(type: "integer", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_einstellung", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "fehlerart",
                schema: "qualitaet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    schluessel = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bezeichnung = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    gesperrt = table.Column<bool>(type: "boolean", nullable: false),
                    mit_befund = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_fehlerart", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "reklamation",
                schema: "qualitaet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    nummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    richtung = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    partnername = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    partner = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    auftrag = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    fremdreferenz = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    eingang = table.Column<DateOnly>(type: "date", nullable: false),
                    frist = table.Column<DateOnly>(type: "date", nullable: false),
                    team = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    ursache = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    abschluss = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    berechtigt = table.Column<bool>(type: "boolean", nullable: true),
                    kosten_euro = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true),
                    schluessel = table.Column<Guid>(type: "uuid", nullable: false),
                    dokument = table.Column<Guid>(type: "uuid", nullable: true),
                    dokumentversion = table.Column<int>(type: "integer", nullable: true),
                    berichtversion = table.Column<int>(type: "integer", nullable: false),
                    bericht_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    abgeschlossen_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    abgeschlossen_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    erstellt_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    erstellt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_reklamation", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "befund",
                schema: "qualitaet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    nummer = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    herkunft = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    fehlerart = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    menge = table.Column<int>(type: "integer", nullable: true),
                    verursacher = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    beschreibung = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    fertigungsauftrag = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    arbeitsgang_id = table.Column<Guid>(type: "uuid", nullable: true),
                    arbeitsgangnummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    arbeitsplatz = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    artikel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    artikel_index = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    charge = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    reklamation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    auftrag_gesperrt = table.Column<bool>(type: "boolean", nullable: false),
                    charge_gesperrt = table.Column<bool>(type: "boolean", nullable: false),
                    abgeschlossen_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    quelle = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    meldung = table.Column<Guid>(type: "uuid", nullable: true),
                    klaerungsschluessel = table.Column<Guid>(type: "uuid", nullable: true),
                    klaerungsmeldung = table.Column<Guid>(type: "uuid", nullable: true),
                    gemeldet_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    gemeldet_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    suche = table.Column<string>(type: "text", nullable: false, computedColumnSql: "lower(translate(coalesce(nummer, '') || E'\\n' || coalesce(fertigungsauftrag, '') || E'\\n' || coalesce(artikel, '') || E'\\n' || coalesce(charge, '') || E'\\n' || coalesce(arbeitsplatz, '') || E'\\n' || coalesce(beschreibung, ''), U&'\\00d7,\\00d8\\00f8\\2300\\2205 \\00a0\\202f\\0009', U&'x.'))", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_befund", x => x.id);
                    table.ForeignKey(
                        name: "fk_befund_reklamation_reklamation_id",
                        column: x => x.reklamation_id,
                        principalSchema: "qualitaet",
                        principalTable: "reklamation",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "massnahme",
                schema: "qualitaet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    reklamation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nr = table.Column<int>(type: "integer", nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    person_id = table.Column<Guid>(type: "uuid", nullable: true),
                    person = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    frist = table.Column<DateOnly>(type: "date", nullable: false),
                    erledigt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    erledigt_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    pruefen_am = table.Column<DateOnly>(type: "date", nullable: true),
                    wirksam = table.Column<bool>(type: "boolean", nullable: true),
                    pruefergebnis = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    geprueft_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    geprueft_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    entfallen = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_massnahme", x => x.id);
                    table.ForeignKey(
                        name: "fk_massnahme_reklamation_reklamation_id",
                        column: x => x.reklamation_id,
                        principalSchema: "qualitaet",
                        principalTable: "reklamation",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "entscheid",
                schema: "qualitaet",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mandant_nummer = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    befund_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nr = table.Column<int>(type: "integer", nullable: false),
                    art = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    menge = table.Column<int>(type: "integer", nullable: true),
                    grund = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    auflage = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    stand = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    schluessel = table.Column<Guid>(type: "uuid", nullable: false),
                    meldung = table.Column<Guid>(type: "uuid", nullable: true),
                    ohne_buchung = table.Column<bool>(type: "boolean", nullable: false),
                    beantragt_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    beantragt_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    entschieden_von = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    entschieden_am = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    allein = table.Column<bool>(type: "boolean", nullable: false),
                    bemerkung = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_entscheid", x => x.id);
                    table.ForeignKey(
                        name: "fk_entscheid_befund_befund_id",
                        column: x => x.befund_id,
                        principalSchema: "qualitaet",
                        principalTable: "befund",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_aenderung_mandant_nummer_objektart_objektschluessel",
                schema: "qualitaet",
                table: "aenderung",
                columns: new[] { "mandant_nummer", "objektart", "objektschluessel" });

            migrationBuilder.CreateIndex(
                name: "ix_aenderung_zeit",
                schema: "qualitaet",
                table: "aenderung",
                column: "zeit");

            migrationBuilder.CreateIndex(
                name: "ix_ausgang_naechster_versuch",
                schema: "qualitaet",
                table: "ausgang",
                column: "naechster_versuch",
                filter: "zugestellt_am IS NULL AND NOT tot");

            migrationBuilder.CreateIndex(
                name: "ix_ausgang_zugestellt_am",
                schema: "qualitaet",
                table: "ausgang",
                column: "zugestellt_am");

            migrationBuilder.CreateIndex(
                name: "ix_befund_arbeitsgang",
                schema: "qualitaet",
                table: "befund",
                column: "arbeitsgang_id",
                filter: "arbeitsgang_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_befund_mandant_nummer",
                schema: "qualitaet",
                table: "befund",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_befund_mandant_nummer_nummer",
                schema: "qualitaet",
                table: "befund",
                columns: new[] { "mandant_nummer", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_befund_meldung",
                schema: "qualitaet",
                table: "befund",
                column: "meldung",
                filter: "meldung IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_befund_reklamation",
                schema: "qualitaet",
                table: "befund",
                column: "reklamation_id");

            migrationBuilder.CreateIndex(
                name: "ix_befund_status",
                schema: "qualitaet",
                table: "befund",
                columns: new[] { "mandant_nummer", "status", "gemeldet_am" });

            migrationBuilder.CreateIndex(
                name: "ix_befund_suche",
                schema: "qualitaet",
                table: "befund",
                column: "suche")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ux_befund_klaerungsschluessel",
                schema: "qualitaet",
                table: "befund",
                columns: new[] { "mandant_nummer", "klaerungsschluessel" },
                unique: true,
                filter: "klaerungsschluessel IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_befund_quelle",
                schema: "qualitaet",
                table: "befund",
                columns: new[] { "mandant_nummer", "quelle" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_eingang_zeit",
                schema: "qualitaet",
                table: "eingang",
                column: "zeit");

            migrationBuilder.CreateIndex(
                name: "ix_einstellung_mandant_nummer",
                schema: "qualitaet",
                table: "einstellung",
                column: "mandant_nummer",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_entscheid_befund_id_nr",
                schema: "qualitaet",
                table: "entscheid",
                columns: new[] { "befund_id", "nr" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_entscheid_mandant_nummer",
                schema: "qualitaet",
                table: "entscheid",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_entscheid_meldung",
                schema: "qualitaet",
                table: "entscheid",
                column: "meldung",
                filter: "meldung IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_entscheid_schluessel",
                schema: "qualitaet",
                table: "entscheid",
                columns: new[] { "mandant_nummer", "schluessel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_fehlerart_mandant_nummer",
                schema: "qualitaet",
                table: "fehlerart",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_fehlerart_mandant_nummer_schluessel",
                schema: "qualitaet",
                table: "fehlerart",
                columns: new[] { "mandant_nummer", "schluessel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_massnahme_mandant_nummer",
                schema: "qualitaet",
                table: "massnahme",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_massnahme_offen",
                schema: "qualitaet",
                table: "massnahme",
                columns: new[] { "mandant_nummer", "frist" },
                filter: "erledigt_am IS NULL AND NOT entfallen");

            migrationBuilder.CreateIndex(
                name: "ix_massnahme_pruefen",
                schema: "qualitaet",
                table: "massnahme",
                columns: new[] { "mandant_nummer", "pruefen_am" },
                filter: "erledigt_am IS NOT NULL AND wirksam IS NULL AND NOT entfallen");

            migrationBuilder.CreateIndex(
                name: "ix_massnahme_reklamation_id_nr",
                schema: "qualitaet",
                table: "massnahme",
                columns: new[] { "reklamation_id", "nr" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_reklamation_mandant_nummer",
                schema: "qualitaet",
                table: "reklamation",
                column: "mandant_nummer");

            migrationBuilder.CreateIndex(
                name: "ix_reklamation_mandant_nummer_nummer",
                schema: "qualitaet",
                table: "reklamation",
                columns: new[] { "mandant_nummer", "nummer" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_reklamation_partner",
                schema: "qualitaet",
                table: "reklamation",
                columns: new[] { "mandant_nummer", "partner" },
                filter: "partner IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_reklamation_status",
                schema: "qualitaet",
                table: "reklamation",
                columns: new[] { "mandant_nummer", "status", "frist" });

            migrationBuilder.CreateIndex(
                name: "ux_reklamation_schluessel",
                schema: "qualitaet",
                table: "reklamation",
                columns: new[] { "mandant_nummer", "schluessel" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "aenderung",
                schema: "qualitaet");

            migrationBuilder.DropTable(
                name: "ausgang",
                schema: "qualitaet");

            migrationBuilder.DropTable(
                name: "eingang",
                schema: "qualitaet");

            migrationBuilder.DropTable(
                name: "einstellung",
                schema: "qualitaet");

            migrationBuilder.DropTable(
                name: "entscheid",
                schema: "qualitaet");

            migrationBuilder.DropTable(
                name: "fehlerart",
                schema: "qualitaet");

            migrationBuilder.DropTable(
                name: "massnahme",
                schema: "qualitaet");

            migrationBuilder.DropTable(
                name: "befund",
                schema: "qualitaet");

            migrationBuilder.DropTable(
                name: "reklamation",
                schema: "qualitaet");
        }
    }
}
