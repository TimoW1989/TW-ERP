using Microsoft.EntityFrameworkCore;
using Npgsql;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>
/// Genealogie in der Datenbank (Konzept 4.3): <c>WITH RECURSIVE</c> über <c>chargenbezug</c>, Tiefe höchstens
/// <see cref="Genealogie.MaxTiefe"/>, Ringe über den Pfad ausgeschlossen. Liefert dasselbe wie die reine Funktion
/// <see cref="Genealogie"/> (Datenbanktest vergleicht beide).
/// </summary>
internal static class Chargenkette
{
    /// <summary>Zeile der rekursiven Abfrage (Spaltennamen = Eigenschaften).</summary>
    internal sealed class Zeile
    {
        public Guid Charge { get; set; }

        public Guid Ueber { get; set; }

        public int Ebene { get; set; }

        public decimal Menge { get; set; }

        public string Einheit { get; set; } = "";

        public decimal MasseKg { get; set; }

        public Guid[] Pfad { get; set; } = [];

        public bool Weiter { get; set; }
    }

    public static Task<Genealogieergebnis> RueckwaertsAsync(MaterialDbContext db, Guid start, CancellationToken ct, int maxTiefe = Genealogie.MaxTiefe) =>
        AufloesenAsync(db, start, rueckwaerts: true, maxTiefe, ct);

    public static Task<Genealogieergebnis> VorwaertsAsync(MaterialDbContext db, Guid start, CancellationToken ct, int maxTiefe = Genealogie.MaxTiefe) =>
        AufloesenAsync(db, start, rueckwaerts: false, maxTiefe, ct);

    private static async Task<Genealogieergebnis> AufloesenAsync(MaterialDbContext db, Guid start, bool rueckwaerts, int maxTiefe, CancellationToken ct)
    {
        // Rückwärts folgt die Abfrage kind → eltern, vorwärts eltern → kind; „von“ ist die bekannte Seite.
        var (von, nach) = rueckwaerts ? ("kind_id", "eltern_id") : ("eltern_id", "kind_id");
        var tabelle = $"\"{db.Schema}\".chargenbezug";
        var sql = $"""
            WITH RECURSIVE kette AS (
                SELECT b.{nach} AS charge, b.{von} AS ueber, 1 AS ebene, b.menge, b.einheit, b.masse_kg, ARRAY[b.{von}, b.{nach}] AS pfad
                FROM {tabelle} b
                WHERE b.{von} = @start AND b.mandant_nummer = @mandant AND b.{nach} <> @start
                UNION ALL
                SELECT b.{nach}, b.{von}, k.ebene + 1, b.menge, b.einheit, b.masse_kg, k.pfad || b.{nach}
                FROM kette k JOIN {tabelle} b ON b.{von} = k.charge AND b.mandant_nummer = @mandant
                WHERE k.ebene < @tiefe AND NOT b.{nach} = ANY(k.pfad)
            )
            SELECT k.charge AS "Charge", k.ueber AS "Ueber", k.ebene AS "Ebene", k.menge AS "Menge", k.einheit AS "Einheit",
                   k.masse_kg AS "MasseKg", k.pfad AS "Pfad",
                   (k.ebene = @tiefe AND EXISTS (SELECT 1 FROM {tabelle} w WHERE w.{von} = k.charge AND w.mandant_nummer = @mandant AND NOT w.{nach} = ANY(k.pfad))) AS "Weiter"
            FROM kette k
            """;
        var zeilen = await db.Database.SqlQueryRaw<Zeile>(sql,
                new NpgsqlParameter("start", start), new NpgsqlParameter("mandant", db.MandantNummer), new NpgsqlParameter("tiefe", maxTiefe))
            .ToListAsync(ct);
        return new(
            [.. zeilen.Select(z => new Genealogieknoten(z.Charge, z.Ebene, z.Ueber, z.Menge, z.Einheit, z.MasseKg, z.Pfad))],
            zeilen.Any(z => z.Weiter));
    }
}
