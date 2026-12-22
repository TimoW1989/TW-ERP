using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Nummern;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>
/// Artikelnummern aus dem Kreis der Artikelart. Nummern, die im Bereich schon vergeben sind (von Hand vor den Kreisen oder
/// übernommen beim Import), überspringt die Vergabe. Der Kreis springt bewusst nicht hinter die höchste vorhandene Nummer: eine
/// einzelne 59999999 würde ihn sonst auf einen Schlag leeren.
/// </summary>
internal sealed class Artikelnummern(MaterialDbContext db, INummernkreise nummern)
{
    /// <summary>Zieht die nächste freie Nummer; ist der Bereich verbraucht, <see cref="NummernkreisErschoepftException"/>.</summary>
    public async Task<string> NaechsteAsync(Artikelart art, CancellationToken ct)
    {
        var kreis = Artikelarten.Kreis(art);
        while (true)
        {
            var neu = await nummern.NaechsteAsync(kreis, ct);
            var belegtBis = await BelegtBisAsync(db, neu.Laufnummer, ct);
            if (belegtBis < neu.Laufnummer)
            {
                return neu.Text;
            }
            // Gleich hinter den belegten Block statt Nummer für Nummer; am Ende des Bereichs meldet der nächste Zug den vollen Kreis.
            var stand = await nummern.StandAsync(kreis, ct);
            await nummern.NachziehenAsync(kreis, Text(Math.Min(belegtBis, stand.Bis ?? belegtBis)), ct);
        }
    }

    /// <summary>Voraussichtlich nächste Nummer (ohne sie zu ziehen); null, wenn der Bereich verbraucht ist.</summary>
    public async Task<(string? Nummer, Nummernkreisstand Stand)> VorschauAsync(Artikelart art, CancellationToken ct)
    {
        var stand = await nummern.StandAsync(Artikelarten.Kreis(art), ct);
        if (Nummernbereiche.Naechste(stand.LetzterWert ?? 0, stand.Von, stand.Bis) is not { } naechste)
        {
            return (null, stand);
        }
        var belegtBis = await BelegtBisAsync(db, naechste, ct);
        var frei = belegtBis < naechste ? naechste : belegtBis + 1;
        return (frei > stand.Bis ? null : Text(frei), stand);
    }

    /// <summary>
    /// Ende des lückenlos vergebenen Blocks ab <paramref name="ab"/> im aktiven Mandanten (alle Artikel in jedem Status);
    /// <c>ab − 1</c>, wenn <paramref name="ab"/> frei ist.
    /// </summary>
    internal static async Task<long> BelegtBisAsync(MaterialDbContext db, long ab, CancellationToken ct)
    {
        // Der Schemaname ist geprüft (Präfix und Kennung nur a-z, 0-9, _), alle Werte sind Parameter.
        var sql = "WITH z AS MATERIALIZED (SELECT nummer FROM \"" + db.Schema + "\".artikel WHERE mandant_nummer = {0} AND nummer ~ '^[1-9][0-9]{{0,17}}$'), "
            + "n AS MATERIALIZED (SELECT nummer::bigint AS wert FROM z) "
            + "SELECT CASE WHEN EXISTS (SELECT 1 FROM n WHERE wert = {1}) "
            + "THEN (SELECT min(a.wert) FROM n a LEFT JOIN n b ON b.wert = a.wert + 1 WHERE a.wert >= {1} AND b.wert IS NULL) ELSE {1} - 1 END AS \"Value\"";
        return await db.Database.SqlQueryRaw<long>(sql, db.MandantFuerFilter, ab).SingleAsync(ct);
    }

    private static string Text(long nummer) => nummer.ToString(CultureInfo.InvariantCulture);
}
