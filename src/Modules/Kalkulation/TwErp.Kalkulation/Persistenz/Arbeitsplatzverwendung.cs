using Microsoft.EntityFrameworkCore;
using TwErp.Ressourcen.Contracts;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>
/// Erweiterungspunkt des Moduls Ressourcen: Kalkulationen, deren Arbeitsgänge die Arbeitsplatznummer verwenden.
/// Ein verwendeter Arbeitsplatz lässt sich dann nicht löschen (nur sperren).
/// </summary>
internal sealed class KalkulationArbeitsplatzverwendung(KalkulationDbContext db) : IArbeitsplatzverwendung
{
    public async Task<IReadOnlyList<string>> VerwendungAsync(string arbeitsplatznummer, CancellationToken ct = default)
    {
        var nummern = await db.Kalkulationen.AsNoTracking()
            .Where(k => k.Arbeitsgaenge.Any(a => a.Arbeitsplatz == arbeitsplatznummer))
            .Select(k => k.Nummer).Distinct().OrderBy(n => n).ToListAsync(ct);
        return [.. nummern.Select(n => $"Kalkulation {n}")];
    }
}
