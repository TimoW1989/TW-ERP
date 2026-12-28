using Microsoft.EntityFrameworkCore;
using TwErp.Kernel.Mengen;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;

namespace TwErp.Material.Persistenz;

/// <summary>Vertrag <see cref="IPositionsangaben"/>: liest Artikel, Werkstoffe und Regeln des Mandanten einmal für alle Anfragen und rechnet mit <see cref="Belegangaben"/>.</summary>
internal sealed class Positionsangabendienst(MaterialDbContext db, IZaehleinheiten zaehleinheiten, Toleranzdienst toleranzen) : IPositionsangaben
{
    public string? Englisch(string text) => Belegworte.Englisch(text);

    public async Task<IReadOnlyList<Positionsangaben>> AngabenAsync(IReadOnlyList<Positionsanfrage> anfragen, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(anfragen);
        if (anfragen.Count == 0)
        {
            return [];
        }
        var nummern = anfragen.Select(a => a.Artikel).OfType<string>().Distinct().ToList();
        var artikel = await ArtikelAsync(nummern, ct);
        // Material und Oberfläche eines Standardzuschnitts stehen an seiner Platte.
        var platten = await ArtikelAsync([.. artikel.Values.Select(a => a.Ausgangsartikel).OfType<string>().Distinct().Where(n => !artikel.ContainsKey(n))], ct);
        var werkstoffe = await db.Werkstoffe.AsNoTracking().ToListAsync(ct);
        var regeln = (await db.Belegvorlagen.AsNoTracking().Include(b => b.Angaben).ToListAsync(ct)).ToDictionary(b => b.Vorlage);
        var einheiten = (await zaehleinheiten.AlleAsync(ct)).ToDictionary(z => z.Kennung, z => z.Bezeichnung, StringComparer.OrdinalIgnoreCase);
        var vorgaben = await toleranzen.AlleAsync(ct);
        return [.. anfragen.Select(p =>
        {
            var a = p.Artikel is { } nummer ? artikel.GetValueOrDefault(nummer) : null;
            var platte = a?.Ausgangsartikel is { } von ? artikel.GetValueOrDefault(von) ?? platten.GetValueOrDefault(von) : null;
            var vorlage = Belegangaben.Vorlage(p, a?.Vorlage, a is null ? null : Enum.Parse<Artikelart>(a.Art), a is null ? Halbzeugform.Teil : Enum.Parse<Halbzeugform>(a.Form));
            var (wirksam, stand) = Wirksam(vorlage, vorlage is null ? null : regeln.GetValueOrDefault(vorlage));
            return Belegangaben.Erzeugen(p, (a is null ? OhneArtikel(p, vorlage, werkstoffe) : Belegartikel(a, platte, vorlage, werkstoffe, einheiten)) with { Toleranzvorgaben = vorgaben }, wirksam, stand);
        })];
    }

    internal static (IReadOnlyList<Belegregel> Regeln, string Stand) Wirksam(string? vorlage, BelegvorlageEintrag? eigene) =>
        vorlage is null ? ([], $"{Belegkatalog.Stand}")
            : (Belegkatalog.Wirksam(vorlage, [.. (eigene?.Angaben ?? []).OrderBy(a => a.Reihenfolge).Select(a => a.Regel())]), $"{Belegkatalog.Stand}/{eigene?.Version ?? 0}");

    private async Task<Dictionary<string, ArtikelEintrag>> ArtikelAsync(List<string> nummern, CancellationToken ct) =>
        nummern.Count == 0 ? [] : await db.Artikel.AsNoTracking().Include(a => a.Einheiten).Include(a => a.Indizes).Where(a => nummern.Contains(a.Nummer)).ToDictionaryAsync(a => a.Nummer, ct);

    private static Belegartikel Belegartikel(ArtikelEintrag a, ArtikelEintrag? platte, string? vorlage, List<WerkstoffEintrag> werkstoffe, Dictionary<string, string> einheiten)
    {
        var w = werkstoffe.FirstOrDefault(x => x.Id == a.WerkstoffId);
        var umrechnung = ArtikelEndpunkte.Umrechnung(a);
        return MitWerkstoff(new Belegartikel(a.Nummer, vorlage)
        {
            IndexInArbeit = a.Indizes.Any(i => i.Status == Indexstatus.Freigegeben) ? null
                : a.Indizes.Where(i => i.Status == Indexstatus.InArbeit && !Zeichnungsindex.IstOffen(i.Index)).OrderByDescending(i => i.ErstelltAm).Select(i => i.Index).FirstOrDefault(),
            WerkstoffText = a.WerkstoffText,
            OberflaecheText = a.OberflaecheText,
            Zustand = platte?.Zustand ?? a.Zustand,
            Sorte = a.Sorte,
            Farbe = a.Farbe,
            Rezyklat = Enum.Parse<Rezyklatart>(a.Rezyklat),
            Oberflaeche = a.Oberflaeche is null ? null : Enum.Parse<Oberflaeche>(a.Oberflaeche),
            Ausfuehrung = platte?.Ausfuehrung ?? a.Ausfuehrung,
            Beschichtung = a.Beschichtung,
            Farbton = a.Farbton,
            Glanzgrad = a.Glanzgrad is null ? null : Enum.Parse<Glanzgrad>(a.Glanzgrad),
            Norm = a.Norm,
            Hersteller = a.Hersteller,
            HerstellerTeilenummer = a.HerstellerTeilenummer,
            Zeichnungsnummer = a.Zeichnungsnummer,
            KundenSachnummer = a.KundenSachnummer,
            Eigentuemer = a.Partner,
            Ausgangsartikel = a.Ausgangsartikel,
            Form = Enum.Parse<Halbzeugform>(a.Form),
            Masse = Artikelpruefung.Masse(a),
            Endstaerke = a.Endstaerke,
            DickentoleranzMm = a.DickentoleranzMm,
            Kanten = a.Kantenausfuehrung is null ? null : Enum.Parse<Kantenausfuehrung>(a.Kantenausfuehrung),
            DichteGcm3 = a.DichteGcm3 ?? w?.DichteGcm3 ?? 0m,
            Umrechnung = umrechnung,
            Chargenpflichtig = a.Chargenpflichtig,
            Gebinde = Gebinde(a, umrechnung, einheiten),
        }, w);
    }

    private static Belegartikel OhneArtikel(Positionsanfrage p, string? vorlage, List<WerkstoffEintrag> werkstoffe)
    {
        if (p.Material is not { } m)
        {
            return new(null, vorlage);
        }
        var w = werkstoffe.FirstOrDefault(x => x.Nummer == m.Werkstoff);
        var oberflaeche = Enum.TryParse<Oberflaeche>(m.Oberflaeche, out var o) ? o : (Oberflaeche?)null;
        return MitWerkstoff(new Belegartikel(null, vorlage)
        {
            Sorte = m.Sorte,
            Farbe = m.Farbe,
            Rezyklat = Enum.TryParse<Rezyklatart>(m.Rezyklat, out var r) ? r : null,
            Oberflaeche = oberflaeche,
            Ausfuehrung = m.Ausfuehrung,
            Form = w?.Art == nameof(Werkstoffart.Kunststoff) ? Halbzeugform.Platte : Halbzeugform.Blech,
            DichteGcm3 = w?.DichteGcm3 ?? 0m,
        }, w);
    }

    private static Belegartikel MitWerkstoff(Belegartikel a, WerkstoffEintrag? w) => w is null ? a : a with
    {
        Werkstoffart = Artikelpruefung.ArtVon(w),
        Werkstoffname = Artikelbezeichnung.Werkstoffname(Artikelpruefung.ArtVon(w), w.Nummer, w.Bezeichnung, w.Kurzname),
        Werkstoffnummer = w.Nummer,
        Werkstoffnamen = [.. Werkstoffangabe.Namen(w)],
    };

    /// <summary>Das Gebinde ist die Zähleinheit, in der eingekauft oder gelagert wird (1 Sack = 25 kg).</summary>
    private static Gebindeangabe? Gebinde(ArtikelEintrag a, Artikelumrechnung u, Dictionary<string, string> einheiten)
    {
        var eigene = u.Bruecken.Where(b => !Einheiten.IstFest(b.Einheit)).ToList();
        var bruecke = eigene.FirstOrDefault(b => b.Einheit == a.Einkaufseinheit) ?? eigene.FirstOrDefault(b => b.Einheit == a.Lagereinheit) ?? eigene.FirstOrDefault();
        return bruecke is { Zaehler: > 0m } b ? new(einheiten.GetValueOrDefault(b.Einheit) ?? b.Einheit, b.Nenner / b.Zaehler, u.Basiseinheit) : null;
    }
}
