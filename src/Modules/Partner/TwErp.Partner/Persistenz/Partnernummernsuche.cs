using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Partner.Persistenz;

/// <summary>Befehlsfeld: Kunde oder Lieferant zur Partnernummer.</summary>
internal sealed class Partnernummernsuche(PartnerDbContext db, IBerechtigungen rechte) : INummernsuche
{
    public async Task<IReadOnlyList<Nummerntreffer>> FindeAsync(string nummer, CancellationToken ct = default) =>
        await rechte.HatAsync(PartnerBerechtigungen.StammSehen, ct)
        && await db.Partner.AsNoTracking().Where(p => p.Nummer == nummer).Select(p => p.Kurzname).FirstOrDefaultAsync(ct) is { } name
            ? [new("Partner", $"{nummer} {name}", $"{(await rechte.HatAsync(PartnerBerechtigungen.StammAendern, ct) ? "BP02" : "BP03")} {nummer}")]
            : [];
}
