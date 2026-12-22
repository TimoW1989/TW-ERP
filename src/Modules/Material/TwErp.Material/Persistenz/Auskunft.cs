using TwErp.Material.Domain;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Suche;
using TwErp.Material.Contracts;

namespace TwErp.Material.Persistenz;

/// <summary>Vertrag <see cref="IWerkstoffAuskunft"/> für andere Module.</summary>
internal sealed class WerkstoffAuskunft(MaterialDbContext db) : IWerkstoffAuskunft
{
    public async Task<IReadOnlyList<WerkstoffInfo>> AlleAsync(CancellationToken ct = default) =>
        [.. (await db.Werkstoffe.AsNoTracking().OrderBy(w => w.Nummer).ToListAsync(ct)).Select(Info)];

    public async Task<IReadOnlyList<WerkstoffInfo>> LesenAsync(IReadOnlyCollection<string> nummern, CancellationToken ct = default) =>
        [.. (await db.Werkstoffe.AsNoTracking().Where(w => nummern.Contains(w.Nummer)).OrderBy(w => w.Nummer).ToListAsync(ct)).Select(Info)];

    private static WerkstoffInfo Info(WerkstoffEintrag w) => new(w.Nummer, w.Bezeichnung, w.Art, w.DichteGcm3, w.Zerspanungsgruppe, w.Gesperrt);
}

/// <summary>Vertrag <see cref="IArtikelAuskunft"/> für andere Module (später Materialposition der Kalkulation, BL 8).</summary>
internal sealed class ArtikelAuskunft(MaterialDbContext db) : IArtikelAuskunft
{
    public async Task<IReadOnlyList<ArtikelInfo>> LesenAsync(IReadOnlyCollection<string> nummern, CancellationToken ct = default)
    {
        var artikel = await db.Artikel.AsNoTracking().Include(a => a.Einheiten).Include(a => a.Indizes).Where(a => nummern.Contains(a.Nummer)).OrderBy(a => a.Nummer).ToListAsync(ct);
        return await InfosAsync(artikel, ct);
    }

    public async Task<IReadOnlyList<ArtikelInfo>> SucheAsync(string text, int max, bool mitVorartikeln = false, CancellationToken ct = default)
    {
        var abfrage = ArtikelEndpunkte.Auswaehlen(db.Artikel.AsNoTracking().Include(a => a.Einheiten).Include(a => a.Indizes),
            mitVorartikeln ? Artikelauswahl.MitVorartikeln : Artikelauswahl.Freigegeben);
        var werkstoffe = await db.Werkstoffe.AsNoTracking().ToListAsync(ct);
        foreach (var wort in Suchtext.Woerter(text))
        {
            abfrage = abfrage.Where(ArtikelEndpunkte.Passt(werkstoffe, wort));
        }
        var artikel = await abfrage
            .OrderBy(a => a.Gesperrt).ThenBy(a => a.Nummer).Take(Math.Clamp(max, 1, 500)).ToListAsync(ct);
        return await InfosAsync(artikel, ct);
    }

    private async Task<IReadOnlyList<ArtikelInfo>> InfosAsync(List<ArtikelEintrag> artikel, CancellationToken ct)
    {
        var werkstoffe = await db.Werkstoffe.AsNoTracking().ToDictionaryAsync(w => w.Id, ct);
        return [.. artikel.Select(a =>
        {
            var w = a.WerkstoffId is { } id ? werkstoffe.GetValueOrDefault(id) : null;
            return new ArtikelInfo(a.Nummer, a.Bezeichnung, a.Art, w?.Nummer, a.Form, a.DichteGcm3 ?? w?.DichteGcm3 ?? 0m, a.Rezyklat, a.Chargenpflichtig,
                ArtikelEndpunkte.Umrechnung(a), a.Lagereinheit, a.Einkaufseinheit, a.Verkaufseinheit, a.Gesperrt,
                a.Zeichnungsteil, a.Zeichnungsnummer, a.Zeichnungsindex,
                [.. a.Indizes.Where(i => i.Status == Indexstatus.Freigegeben).OrderByDescending(i => i.Index == a.Zeichnungsindex).ThenByDescending(i => i.ErstelltAm).Select(i => i.Index)],
                a.Status, a.Vorlage, a.Kunde, a.KundenSachnummer, a.Ausgangsartikel, a.Endstaerke, a.Oberflaeche, a.ErsetztDurch);
        })];
    }
}

/// <summary>Meldet dem Kern, welche Artikel eine Zähleinheit verwenden (Basis-, Vorschlagseinheit oder Brücke): die ersten zwanzig, dann die Zahl der übrigen.</summary>
internal sealed class ArtikelEinheitenverwendung(MaterialDbContext db) : IEinheitenverwendung
{
    private const int Hoechstens = 20;

    public async Task<IReadOnlyList<string>> VerwendungAsync(string kennung, CancellationToken ct = default)
    {
        var artikel = db.Artikel.AsNoTracking()
            .Where(a => a.Basiseinheit == kennung || a.Lagereinheit == kennung || a.Einkaufseinheit == kennung || a.Verkaufseinheit == kennung
                || a.Einheiten.Any(e => e.Einheit == kennung));
        var nummern = (await artikel.OrderBy(a => a.Nummer).Select(a => a.Nummer).Take(Hoechstens).ToListAsync(ct)).ConvertAll(n => $"Artikel {n}");
        if (nummern.Count == Hoechstens && await artikel.CountAsync(ct) - Hoechstens is > 0 and var weitere)
        {
            nummern.Add($"{weitere} weitere Artikel");
        }
        return nummern;
    }
}
