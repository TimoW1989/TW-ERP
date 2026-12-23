using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Kalkulation.Persistenz;

/// <summary>Befehlsfeld: Anfrage (<c>1000012</c>) und Kalkulation (<c>12</c>, mit Version <c>12/1</c>) zur Nummer.</summary>
internal sealed class Kalkulationsnummernsuche(KalkulationDbContext db, IBerechtigungen rechte) : INummernsuche
{
    public async Task<IReadOnlyList<Nummerntreffer>> FindeAsync(string nummer, CancellationToken ct = default)
    {
        var (text, version) = Belegnummer.Teile(nummer);
        if (Belegnummer.AlsZahl(text) is not { } n)
        {
            return [];
        }
        List<Nummerntreffer> treffer = [];
        if (version is null && await rechte.HatAsync(KalkulationBerechtigungen.AnfrageSehen, ct)
            && await db.Anfragen.AsNoTracking().Where(a => a.Nummer == n).Select(a => a.Kunde).FirstOrDefaultAsync(ct) is { } kunde)
        {
            treffer.Add(new("Anfrage", $"{n} {kunde}", $"{(await rechte.HatAsync(KalkulationBerechtigungen.AnfrageAendern, ct) ? "KA22" : "KA23")} {n}"));
        }
        if (await rechte.HatAsync(KalkulationBerechtigungen.Sehen, ct)
            && await db.Kalkulationen.AsNoTracking().Where(k => k.Nummer == n && (version == null || k.Versionsnummer == version)).OrderByDescending(k => k.Versionsnummer).Select(k => k.Bezeichnung).FirstOrDefaultAsync(ct) is { } bezeichnung)
        {
            var genau = version is { } v ? $"{n}/{v}" : $"{n}";
            treffer.Add(new("Kalkulation", $"{genau} {bezeichnung}", $"KA02 {genau}"));
        }
        return treffer;
    }
}
