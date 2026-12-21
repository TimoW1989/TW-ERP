using Microsoft.EntityFrameworkCore;
using TwErp.Fertigungsplanung.Contracts;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>
/// Erweiterungspunkt der Fertigungsplanung: Kalkulationen, deren Arbeitsgänge die Arbeitsplatznummer verwenden.
/// Ein verwendeter Arbeitsplatz lässt sich dann nicht löschen (nur sperren).
/// </summary>
internal sealed class KalkulationArbeitsplatzverwendung(KalkulationDbContext db) : IArbeitsplatzverwendung
{
    public async Task<IReadOnlyList<string>> VerwendungAsync(string arbeitsplatznummer, CancellationToken ct = default)
    {
        var nummern = await db.Kalkulationen.AsNoTracking()
            .Where(k => k.Arbeitsgaenge.Any(a => a.Arbeitsplatz == arbeitsplatznummer))
            .OrderBy(k => k.Nummer).Select(k => k.Nummer).ToListAsync(ct);
        return [.. nummern.Select(n => $"Kalkulation {n}")];
    }
}
