using Microsoft.EntityFrameworkCore;
using TwErp.Ressourcen.Contracts;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>
/// Erweiterungspunkt des Moduls Ressourcen: Kalkulationen und Arbeitsgangfolgen, die die Arbeitsplatznummer verwenden.
/// Ein verwendeter Arbeitsplatz lässt sich dann nicht löschen (nur sperren).
/// </summary>
internal sealed class KalkulationArbeitsplatzverwendung(KalkulationDbContext db) : IArbeitsplatzverwendung
{
    public async Task<IReadOnlyList<string>> VerwendungAsync(string arbeitsplatznummer, CancellationToken ct = default)
    {
        var nummern = await db.Kalkulationen.AsNoTracking()
            .Where(k => k.Arbeitsgaenge.Any(a => a.Arbeitsplatz == arbeitsplatznummer))
            .Select(k => k.Nummer).Distinct().OrderBy(n => n).ToListAsync(ct);
        var folgen = await db.Arbeitsgangfolgen.AsNoTracking().Where(f => f.Zeilen.Any(z => z.Arbeitsplatz == arbeitsplatznummer)).Select(f => f.Bezeichnung).OrderBy(b => b).ToListAsync(ct);
        return [.. nummern.Select(n => $"Kalkulation {n}"), .. folgen.Select(f => $"Arbeitsgangfolge {f}")];
    }
}
