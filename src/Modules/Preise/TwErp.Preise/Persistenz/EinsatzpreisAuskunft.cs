using Microsoft.EntityFrameworkCore;
using TwErp.Preise.Contracts;
using TwErp.Preise.Domain;

namespace TwErp.Preise.Persistenz;

/// <summary>Liest die Zeilen, die Regeln stehen in <see cref="Einsatzpreisfindung"/>.</summary>
internal sealed class EinsatzpreisAuskunft(PreiseDbContext db, IEnumerable<IEinsatzpreisVorlaeufer> vorlaeufer) : IEinsatzpreisAuskunft
{
    public async Task<bool> FuehrtAsync(CancellationToken ct = default) =>
        await db.Einsatzuebernahmen.AnyAsync(l => l.ZurueckgenommenAm == null, ct) || (await AltwerteAsync(vorlaeufer, ct)).Count == 0;

    public async Task<IReadOnlyList<Einsatzauskunft>> PreiseAsync(IReadOnlyList<Einsatzanfrage> anfragen, DateOnly stichtag, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(anfragen);
        var artikel = anfragen.Select(a => Listenregeln.Leer(a.Artikel)).OfType<string>().Distinct().ToList();
        var stoffe = anfragen.Select(a => Listenregeln.Leer(a.Werkstoff)).OfType<string>().Distinct().ToList();
        if (artikel.Count + stoffe.Count == 0)
        {
            return [.. anfragen.Select(a => Einsatzpreisfindung.Finde(a, stichtag, []))];
        }
        var zeilen = (await db.Einsatzpreise.AsNoTracking().Where(z => (z.Artikel != null && artikel.Contains(z.Artikel)) || (z.Werkstoff != null && stoffe.Contains(z.Werkstoff))).ToListAsync(ct))
            .ConvertAll(z => z.ZuDomain());
        return [.. anfragen.Select(a => Einsatzpreisfindung.Finde(a, stichtag, zeilen))];
    }

    public static async Task<IReadOnlyList<(string Quelle, Einsatzaltwert Wert)>> AltwerteAsync(IEnumerable<IEinsatzpreisVorlaeufer> vorlaeufer, CancellationToken ct)
    {
        List<(string, Einsatzaltwert)> alle = [];
        foreach (var v in vorlaeufer)
        {
            alle.AddRange((await v.LesenAsync(ct)).Select(w => (v.Name, w)));
        }
        return alle;
    }
}
