using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Angebot.Persistenz;

/// <summary>Befehlsfeld: Angebot zur Nummer, mit Version <c>2000003/2</c>.</summary>
internal sealed class Angebotsnummernsuche(AngebotDbContext db, IBerechtigungen rechte) : INummernsuche
{
    public async Task<IReadOnlyList<Nummerntreffer>> FindeAsync(string nummer, CancellationToken ct = default)
    {
        var (n, version) = Belegnummer.Teile(nummer);
        return await rechte.HatAsync(AngebotBerechtigungen.Sehen, ct)
            && await db.Angebote.AsNoTracking().Where(a => a.Nummer == n && (version == null || a.Versionsnummer == version)).OrderByDescending(a => a.Versionsnummer).Select(a => a.Kunde).FirstOrDefaultAsync(ct) is { } kunde
                ? [new("Angebot", $"{nummer} {kunde}", $"{(await rechte.HatAsync(AngebotBerechtigungen.Aendern, ct) ? "VA22" : "VA23")} {nummer}")]
                : [];
    }
}
