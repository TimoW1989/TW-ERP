using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Ressourcen.Persistenz;

/// <summary>Befehlsfeld: Arbeitsplatz oder Betriebsmittel zur Nummer. Groß- und Kleinschreibung zählt nicht („bm-00011“).</summary>
internal sealed class Ressourcennummernsuche(RessourcenDbContext db, IBerechtigungen rechte) : INummernsuche
{
    public async Task<IReadOnlyList<Nummerntreffer>> FindeAsync(string nummer, CancellationToken ct = default)
    {
        string[] schreibweisen = [nummer, nummer.ToUpperInvariant()];
        var treffer = new List<Nummerntreffer>();
        if (await rechte.HatAsync(RessourcenBerechtigungen.ArbeitsplatzSehen, ct))
        {
            treffer.AddRange((await db.Arbeitsplaetze.AsNoTracking().Where(a => schreibweisen.Contains(a.Nummer)).OrderBy(a => a.Nummer).Select(a => new { a.Nummer, a.Bezeichnung }).ToListAsync(ct))
                .Select(a => new Nummerntreffer("Arbeitsplatz", $"{a.Nummer} {a.Bezeichnung}", $"CR02 {a.Nummer}")));
        }
        if (await rechte.HatAsync(RessourcenBerechtigungen.BetriebsmittelSehen, ct))
        {
            var code = await rechte.HatAsync(RessourcenBerechtigungen.BetriebsmittelAendern, ct) ? "CF02" : "CF03";
            treffer.AddRange((await db.Betriebsmittel.AsNoTracking().Where(b => schreibweisen.Contains(b.Nummer)).OrderBy(b => b.Nummer).Select(b => new { b.Nummer, b.Bezeichnung }).ToListAsync(ct))
                .Select(b => new Nummerntreffer("Betriebsmittel", $"{b.Nummer} {b.Bezeichnung}", $"{code} {b.Nummer}")));
        }
        return treffer;
    }
}
