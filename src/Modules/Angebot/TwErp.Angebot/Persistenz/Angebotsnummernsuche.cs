using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Angebot.Persistenz;

/// <summary>Befehlsfeld: Angebot zur Nummer, mit Version <c>2000003/2</c>, sonst nach Referenz des Kunden, Zeichnung oder Bezeichnung.</summary>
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

    public async Task<IReadOnlyList<Nummerntreffer>> SucheAsync(string text, CancellationToken ct = default)
    {
        if (!await rechte.HatAsync(AngebotBerechtigungen.Sehen, ct))
        {
            return [];
        }
        var transaktion = await rechte.HatAsync(AngebotBerechtigungen.Aendern, ct) ? "VA22" : "VA23";
        // Je Angebot eine Zeile; geöffnet wird die neueste Version.
        return [.. (await AngebotEndpunkte.Gesucht(db.Angebote.AsNoTracking(), db, text).GroupBy(a => new { a.Nummer, a.Kunde }).Select(g => g.Key).OrderByDescending(a => a.Nummer).Take(INummernsuche.HoechstensTreffer).ToListAsync(ct))
            .Select(a => new Nummerntreffer("Angebot", $"{a.Nummer} {a.Kunde}", $"{transaktion} {a.Nummer}"))];
    }
}
