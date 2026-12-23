using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Material.Persistenz;

/// <summary>Befehlsfeld: Artikel zur Nummer. Selbst vergebene Nummern können Buchstaben enthalten, deren Schreibweise nicht zählt.</summary>
internal sealed class Artikelnummernsuche(MaterialDbContext db, IBerechtigungen rechte) : INummernsuche
{
    public async Task<IReadOnlyList<Nummerntreffer>> FindeAsync(string nummer, CancellationToken ct = default)
    {
        if (!await rechte.HatAsync(MaterialBerechtigungen.ArtikelSehen, ct))
        {
            return [];
        }
        string[] schreibweisen = [nummer, nummer.ToUpperInvariant()];
        var code = await rechte.HatAsync(MaterialBerechtigungen.ArtikelAendern, ct) ? "MM02" : "MM03";
        return [.. (await db.Artikel.AsNoTracking().Where(a => schreibweisen.Contains(a.Nummer)).OrderBy(a => a.Nummer).Select(a => new { a.Nummer, a.Bezeichnung }).ToListAsync(ct))
            .Select(a => new Nummerntreffer("Artikel", $"{a.Nummer} {a.Bezeichnung}", $"{code} {a.Nummer}"))];
    }
}
