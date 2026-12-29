using Microsoft.EntityFrameworkCore;
using TwErp.Ressourcen.Domain;
using TwErp.Kernel.Kalender;

namespace TwErp.Ressourcen.Persistenz;

/// <summary>Kern-Schnittstelle <see cref="IBetriebskalender"/> über <c>ressourcen.kalendertag</c> des aktiven Mandanten.</summary>
internal sealed class Betriebskalender(RessourcenDbContext db) : IBetriebskalender
{
    public async Task<bool> IstArbeitstagAsync(DateOnly tag, CancellationToken ct = default) =>
        Arbeitstage.IstArbeitstag(tag, await FreiAsync(tag, tag, ct));

    public async Task<DateOnly> ArbeitstagAsync(DateOnly ab, int arbeitstage, CancellationToken ct = default)
    {
        // Großzügiger Rahmen: je Arbeitstag höchstens zwei Kalenderwochen Puffer (Betriebsurlaub), mindestens ein Jahr.
        var puffer = Math.Max(366, Math.Abs(arbeitstage) * 14);
        var (von, bis) = arbeitstage < 0 ? (ab.AddDays(-puffer), ab) : (ab, ab.AddDays(puffer));
        return Arbeitstage.Verschieben(ab, arbeitstage, await FreiAsync(von, bis, ct));
    }

    public async Task<int> ArbeitstageAsync(DateOnly von, DateOnly bis, CancellationToken ct = default) =>
        bis < von ? 0 : Arbeitstage.Zaehlen(von, bis, await FreiAsync(von, bis, ct));

    public async Task<IReadOnlyDictionary<DateOnly, int>> ArbeitstageNachAsync(IReadOnlyCollection<DateOnly> tage, DateOnly bis, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(tage);
        if (tage.Count == 0)
        {
            return new Dictionary<DateOnly, int>();
        }
        var frei = await FreiAsync(tage.Min(), bis, ct);
        return tage.Distinct().ToDictionary(t => t, t => bis <= t ? 0 : Arbeitstage.Zaehlen(t.AddDays(1), bis, frei));
    }

    private async Task<IReadOnlySet<DateOnly>> FreiAsync(DateOnly von, DateOnly bis, CancellationToken ct) =>
        (await db.Kalendertage.AsNoTracking().Where(k => k.Datum >= von && k.Datum <= bis).Select(k => k.Datum).ToListAsync(ct)).ToHashSet();
}
