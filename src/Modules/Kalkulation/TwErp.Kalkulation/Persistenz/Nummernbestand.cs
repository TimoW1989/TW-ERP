using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Nummern;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>Startwert des Kreises <c>kalkulation.kalkulation</c>: höchste vorhandene Kalkulationsnummer im Mandanten.</summary>
internal sealed class KalkulationNummernbestand(KalkulationDbContext db) : INummernkreisBestand
{
    public const string Kreis = "kalkulation.kalkulation";

    public IReadOnlyList<string> Kreise { get; } = [Kreis];

    public async Task<long> HoechsteLaufnummerAsync(string kreis, int? jahr, CancellationToken ct = default) =>
        await db.Kalkulationen.AsNoTracking().MaxAsync(k => (int?)k.Nummer, ct) ?? 0;
}
