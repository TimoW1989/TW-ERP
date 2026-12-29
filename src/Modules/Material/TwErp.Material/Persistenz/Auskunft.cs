using TwErp.Material.Domain;
using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Data.Suche;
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

    public async Task<WerkstoffInfo?> AusTextAsync(string text, CancellationToken ct = default) =>
        Werkstofftext.Vorschlagen(text, await db.Werkstoffe.AsNoTracking().OrderBy(w => w.Nummer).ToListAsync(ct), Werkstoffangabe.Namen) is [var w, ..] ? Info(w) : null;

    public async Task<bool?> SorteIstNeuwareAsync(string werkstoff, string sorte, CancellationToken ct = default)
    {
        if (await db.Werkstoffe.AsNoTracking().FirstOrDefaultAsync(w => w.Nummer == werkstoff, ct) is not { Art: nameof(Werkstoffart.Kunststoff) } w)
        {
            return null;
        }
        var stamm = await db.Set<SorteEintrag>().AsNoTracking().Where(s => s.WerkstoffId == w.Id).ToListAsync(ct);
        return Sortenregeln.IstNeuware(sorte, stamm.Find(s => Sortenregeln.Gleich(s.Bezeichnung, sorte))?.Neuware);
    }

    private static WerkstoffInfo Info(WerkstoffEintrag w) => new(w.Nummer, w.Bezeichnung, w.Art, w.DichteGcm3, w.Zerspanungsgruppe, w.Gesperrt, w.Kurzname, w.Norm, w.Werkstoffnummer);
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
        // Die genaue Nummer schlägt alles: Ist dieser Artikel nicht wählbar, darf kein anderer an seine Stelle treten, der sie nur enthält.
        var nummer = text?.Trim() ?? "";
        if (nummer.Length > 0 && await db.Artikel.AnyAsync(a => a.Nummer == nummer, ct))
        {
            return await InfosAsync(await abfrage.Where(a => a.Nummer == nummer).ToListAsync(ct), ct);
        }
        var werkstoffe = await db.Werkstoffe.AsNoTracking().ToListAsync(ct);
        foreach (var wort in Suchtext.Woerter(text))
        {
            abfrage = abfrage.Where(ArtikelEndpunkte.Passt(werkstoffe, wort));
        }
        var geordnet = abfrage.OrderBy(a => a.Gesperrt);
        geordnet = Suchfilter.WieGetippt<ArtikelEintrag>(text, a => a.Suche) is { } genau ? geordnet.ThenByDescending(genau) : geordnet;
        var artikel = await geordnet.ThenBy(a => a.Nummer).Take(Math.Clamp(max, 1, 500)).ToListAsync(ct);
        return await InfosAsync(artikel, ct);
    }

    public async Task<IReadOnlyList<ArtikelInfo>> PlattenAsync(string werkstoff, CancellationToken ct = default)
    {
        var platten = await ArtikelEndpunkte.Auswaehlen(db.Artikel.AsNoTracking().Include(a => a.Einheiten).Include(a => a.Indizes), Artikelauswahl.Freigegeben)
            .Where(a => a.Form == nameof(Halbzeugform.Platte) && a.Mass1 != null && a.Ausgangsartikel == null && !a.Zeichnungsteil && !a.Gesperrt && db.Werkstoffe.Any(w => w.Id == a.WerkstoffId && w.Nummer == werkstoff))
            .OrderBy(a => a.Mass1).ThenBy(a => a.Nummer).ToListAsync(ct);
        return await InfosAsync(platten, ct);
    }

    internal static Task<IReadOnlyList<ArtikelInfo>> InfosAsync(MaterialDbContext db, List<ArtikelEintrag> artikel, CancellationToken ct) => new ArtikelAuskunft(db).InfosAsync(artikel, ct);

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
                a.Status, a.Vorlage, a.Kunde, a.KundenSachnummer, a.Ausgangsartikel, a.Endstaerke, a.Oberflaeche, a.ErsetztDurch,
                new Artikelmasse(a.Mass1, a.Mass2, a.Mass3, a.Laenge, a.Breite),
                [.. a.Indizes.OrderByDescending(i => i.ErstelltAm).ThenByDescending(i => i.Index, StringComparer.Ordinal).Select(i => new Artikelindexstand(i.Index, i.Status.ToString()))],
                new Zeichnungsangaben(a.WerkstoffText, a.OberflaecheText, a.GewichtZeichnungKg), a.Partner,
                a.Sorte, a.Farbe, a.Form is nameof(Halbzeugform.Platte) or nameof(Halbzeugform.Blech) ? a.Mass1 : null, a.DickentoleranzMm, a.Kantenausfuehrung,
                a.Zustand, a.Ausfuehrung, a.Beschichtung, a.Farbton, a.Glanzgrad, a.Norm, a.Hersteller);
        })];
    }
}

/// <summary>Vertrag <see cref="IHalbzeugrechner"/>: Zuschnittgewicht über <see cref="Halbzeuggeometrie"/>.</summary>
internal sealed class Halbzeugrechner : IHalbzeugrechner
{
    public IReadOnlyList<Zuschnittform> Formen { get; } =
    [
        .. Halbzeuggeometrie.Formen
            .Where(f => f.Form is not (Halbzeugform.Profil or Halbzeugform.Granulat or Halbzeugform.Pulver or Halbzeugform.Teil))
            .Select(f => new Zuschnittform(f.Form.ToString(), f.Bezeichnung, [.. f.Felder.Select(m => new Halbzeugmass(m.Feld, m.Feld switch
            {
                "laenge" => f.Form is Halbzeugform.Blech or Halbzeugform.Platte ? "Zuschnitt L" : "Abschnitt L",
                "breite" => "Zuschnitt B",
                _ => m.Bezeichnung,
            }))])),
    ];

    public Zuschnittgewicht Zuschnitt(string form, Artikelmasse masse, decimal dichteGcm3)
    {
        ArgumentNullException.ThrowIfNull(masse);
        if (!Enum.TryParse<Halbzeugform>(form, out var f) || Formen.All(x => x.Form != form))
        {
            return Schlecht("form", "Aus dieser Form lässt sich kein Zuschnitt rechnen.");
        }
        var m = Halbzeuggeometrie.Normieren(f, new Masse(masse.Mass1, masse.Mass2, masse.Mass3, masse.Laenge, masse.Breite));
        var fehler = Halbzeuggeometrie.Pruefe(f, m);
        if (m.Laenge is null)
        {
            fehler["laenge"] = "Die Länge des Zuschnitts fehlt (mm).";
        }
        if (f is Halbzeugform.Blech or Halbzeugform.Platte && m.Breite is null)
        {
            fehler["breite"] = "Die Breite des Zuschnitts fehlt (mm).";
        }
        if (dichteGcm3 <= 0)
        {
            fehler.TryAdd("dichteGcm3", "Die Dichte fehlt.");
        }
        return fehler.Count == 0 && Halbzeuggeometrie.Bezugsmassen(f, m, dichteGcm3).FirstOrDefault(b => b.Einheit == "STK") is { } stk
            ? new(stk.KgJeEinheit, stk.Rechenweg, fehler)
            : new(0m, "", fehler);
    }

    private static Zuschnittgewicht Schlecht(string feld, string meldung) => new(0m, "", new Dictionary<string, string> { [feld] = meldung });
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
