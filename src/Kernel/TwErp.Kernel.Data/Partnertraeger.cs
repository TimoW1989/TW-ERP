using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Objekte;

namespace TwErp.Kernel.Data;

/// <summary>Satz, der seinen Kunden als Text und, wenn zugeordnet, als Partnernummer führt.</summary>
public interface IPartnertraeger
{
    /// <summary>Name wie beim Erfassen; bleibt beim Zuordnen stehen.</summary>
    string? Kunde { get; }

    string? Partner { get; set; }

    /// <summary>Lauf der Zuordnungsliste, der die Nummer eingetragen hat; null = von Hand gewählt.</summary>
    Guid? PartnerLauf { get; set; }

    int Version { get; set; }
}

/// <summary>
/// Gemeinsamer Teil der Umsetzungen von <see cref="IPartnerbezug"/>: Zuordnen und Zurücknehmen über den Änderungsverfolger, damit beides im
/// Änderungsprotokoll steht und offene Bearbeitungen einen Konflikt melden. „Geändert am“ bleibt: Am Objekt selbst hat sich nichts geändert.
/// </summary>
public static class Partnerzuordnungen
{
    private const int Versuche = 3;
    private const int Portion = 500;

    /// <summary>So viele Nummern nennt eine Fundstelle zum Nachsehen.</summary>
    public const int Beispiele = 5;

    public static async Task<int> ZuordnenAsync<T>(ModulDbContext db, IQueryable<T> saetze, IReadOnlyCollection<Partnerzuordnung> zuordnungen, CancellationToken ct)
        where T : class, IPartnertraeger
    {
        ArgumentNullException.ThrowIfNull(zuordnungen);
        var ziele = zuordnungen.Where(z => z.Bezug == Partnerbezugsart.Kunde).ToDictionary(z => z.Text, StringComparer.Ordinal);
        if (ziele.Count == 0)
        {
            return 0;
        }
        List<string> texte = [.. ziele.Keys];
        return await SichernAsync(db, saetze.Where(s => s.Partner == null && s.Kunde != null && texte.Contains(s.Kunde)), s =>
        {
            var z = ziele[s.Kunde!];
            (s.Partner, s.PartnerLauf) = (z.Partner, z.Lauf);
        }, ct);
    }

    public static Task<int> ZuruecknehmenAsync<T>(ModulDbContext db, IQueryable<T> saetze, Guid lauf, CancellationToken ct)
        where T : class, IPartnertraeger =>
        SichernAsync(db, saetze.Where(s => s.PartnerLauf == lauf), s => (s.Partner, s.PartnerLauf) = (null, null), ct);

    /// <summary>Freitexte ohne Nummer aus den Paaren Text und Nummer des Objekts.</summary>
    public static IEnumerable<Partnerfreitext> Freitexte(IEnumerable<(string Text, string Nummer)> funde, string objektart, Partnerbezugsart bezug = Partnerbezugsart.Kunde) =>
        funde.GroupBy(f => f.Text, StringComparer.Ordinal)
            .Select(g => new Partnerfreitext(g.Key, bezug, objektart, g.Count(), [.. g.Select(f => f.Nummer).Order(StringComparer.Ordinal).Take(Beispiele)]));

    /// <summary>„1 Artikel“, „3 Anfragen“ je Partner aus den gezählten Verwendungen.</summary>
    public static Dictionary<string, IReadOnlyList<string>> Verwendung(IEnumerable<(string Partner, int Anzahl, string Einzahl, string Mehrzahl)> gezaehlt) =>
        gezaehlt.Where(g => g.Anzahl > 0).GroupBy(g => g.Partner, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, IReadOnlyList<string> (g) => [.. g.Select(x => $"{x.Anzahl} {(x.Anzahl == 1 ? x.Einzahl : x.Mehrzahl)}")], StringComparer.Ordinal);

    private static async Task<int> SichernAsync<T>(ModulDbContext db, IQueryable<T> saetze, Action<T> aendern, CancellationToken ct)
        where T : class, IPartnertraeger
    {
        ArgumentNullException.ThrowIfNull(db);
        for (var versuch = 1; ; versuch++)
        {
            db.ChangeTracker.Clear();
            await using var transaktion = await db.Database.BeginTransactionAsync(ct);
            try
            {
                var anzahl = 0;
                // Jede Portion fällt nach dem Sichern aus der Abfrage; das Protokoll vergleicht je Sichern alle Sätze miteinander.
                while (await saetze.AsTracking().Take(Portion).ToListAsync(ct) is { Count: > 0 } betroffen)
                {
                    foreach (var s in betroffen)
                    {
                        aendern(s);
                        s.Version++;
                    }
                    await db.SaveChangesAsync(ct);
                    db.ChangeTracker.Clear();
                    anzahl += betroffen.Count;
                }
                await transaktion.CommitAsync(ct);
                return anzahl;
            }
            catch (DbUpdateConcurrencyException) when (versuch < Versuche)
            {
                // Jemand hat einen der Sätze gerade gesichert: mit dem neuen Stand noch einmal.
            }
            finally
            {
                db.ChangeTracker.Clear();
            }
        }
    }
}
