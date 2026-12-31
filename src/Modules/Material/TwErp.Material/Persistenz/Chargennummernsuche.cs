using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Material.Persistenz;

/// <summary>Befehlsfeld: Nummer oder gescannter Aufkleber öffnet die Charge. Nur die ganze Nummer zählt.</summary>
internal sealed class Chargennummernsuche(MaterialDbContext db, IBerechtigungen rechte) : INummernsuche
{
    public async Task<IReadOnlyList<Nummerntreffer>> FindeAsync(string nummer, CancellationToken ct = default)
    {
        if (!await rechte.HatAsync(MaterialBerechtigungen.ChargeSehen, ct))
        {
            return [];
        }
        var gesucht = Scancode.Lies(nummer) is { Art: Scancode.Charge } code ? code.Schluessel : nummer;
        string[] schreibweisen = [gesucht, gesucht.ToUpperInvariant(), nummer.ToUpperInvariant()];
        return [.. (await db.Chargen.AsNoTracking().Where(c => schreibweisen.Contains(c.Nummer)).OrderBy(c => c.Nummer).Select(c => new { c.Nummer, c.ArtikelNummer }).ToListAsync(ct))
            .Select(c => new Nummerntreffer("Charge", $"{c.Nummer} {c.ArtikelNummer}", $"MSC3 {c.Nummer}"))];
    }
}
