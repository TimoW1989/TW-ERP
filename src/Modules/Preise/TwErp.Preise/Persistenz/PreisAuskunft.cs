using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Sicherheit;
using TwErp.Kernel.Suche;
using TwErp.Material.Contracts;
using TwErp.Partner.Contracts;
using TwErp.Preise.Contracts;
using TwErp.Preise.Domain;

namespace TwErp.Preise.Persistenz;

/// <summary>Vertrag <see cref="IPreisAuskunft"/>: liest Artikel, Kunde, Regeln und die passenden Zeilen, entscheidet nichts selbst (<see cref="Preisfindung"/>, <see cref="Zuschnittregeln"/>, <see cref="Belegrechnung"/>).</summary>
internal sealed class PreisAuskunft(PreiseDbContext db, IServiceProvider dienste) : IPreisAuskunft
{
    private const string Plattenform = "Platte";

    // Eine Auskunft fragt nach dem Preis und danach nach den Belegregeln, ein Beleg für jede Position: Kunde, Regeln und Einstellung sind in
    // derselben Anfrage immer dieselben und werden einmal gelesen. Der Dienst lebt nur so lange wie die Anfrage.
    private readonly Dictionary<string, KundeInfo?> _kunden = new(StringComparer.Ordinal);

    private readonly Dictionary<string, IReadOnlyList<Zuschlagsregel>> _regeln = new(StringComparer.Ordinal);

    private EinstellungEintrag? _einstellung;

    public async Task<Preisergebnis> PreisAsync(Preisanfrage anfrage, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(anfrage);
        if (dienste.GetService<IArtikelAuskunft>() is not { } artikelstamm)
        {
            return Kein("Ohne das Modul Material gibt es keine Preisauskunft.");
        }
        ArtikelInfo? info = null;
        if (Listenregeln.Leer(anfrage.Artikel) is { } gesucht)
        {
            if (await artikelstamm.LesenAsync([gesucht], ct) is not [{ } gelesen, ..])
            {
                return Kein($"Den Artikel {gesucht} gibt es nicht.");
            }
            info = gelesen;
        }

        Preisfallbasis basis;
        if (anfrage.Zuschnitt is { } mass)
        {
            var (zuschnitt, grund, vorschlag) = await ZuschnittAsync(mass, anfrage.Menge, info, artikelstamm, ct);
            if (zuschnitt is null)
            {
                return Kein(grund!) with { Vorschlag = vorschlag };
            }
            basis = zuschnitt with { Ware = await MitToleranzAsync(zuschnitt.Ware, ct) };
        }
        else if (info is null)
        {
            return Kein("Der Artikel fehlt.");
        }
        else if (Artikel(info, anfrage.Index) is { } artikel)
        {
            basis = new(artikel, anfrage.Menge, null, [], await MitToleranzAsync(Standardware(info, anfrage.Menge), ct));
        }
        else
        {
            return Kein($"Das Gewicht von Artikel {info.Nummer} vor dem Hobeln lässt sich nicht rechnen; Maße und Dichte prüfen.");
        }

        var (kunde, ohneKunde) = await KundeAsync(anfrage.Kunde, ct);
        if (ohneKunde is not null)
        {
            return Kein(ohneKunde);
        }
        if (kunde is not null && await RezyklatAsync(basis.Artikel, anfrage.Zuschnitt, kunde.Nummer, anfrage.Stichtag, artikelstamm, ct) is { } rezyklat)
        {
            basis = basis with { Hinweise = [rezyklat, .. basis.Hinweise] };
        }
        var ergebnis = await FindenAsync(anfrage, basis, kunde, ct);
        if (ergebnis is not { Preis: { } preis, Position: { } position })
        {
            return ergebnis with { Hinweise = [.. basis.Hinweise, .. ergebnis.Hinweise], Zuschnitt = basis.Zuschnitt, Ware = basis.Ware };
        }
        // Ein Preis für den Artikel selbst enthält Sägen und Hobeln; die Pauschalen gelten nur zu Preisen der Preisgruppe.
        var alsZuschnitt = info is { Ausgangsartikel: not null } && preis.Herkunft.Quelle is Preisquelle.KundePreisgruppe or Preisquelle.StandardPreisgruppe;
        decimal Stueck(Menge m) => alsZuschnitt && Umrechner.Umrechnen(m, "STK", basis.Artikel.Umrechnung) is { Ok: true, Wert: var stueck } ? stueck.Wert : 0m;
        var standard = Stueck(basis.Menge);
        var teile = anfrage.Menge.Wert;
        var gehobelt = basis.Zuschnitt is { AbtragMm: > 0 } || (standard > 0 && info?.EndstaerkeMm is not null);
        return ergebnis with
        {
            // Bezahlt wird das Gewicht vor dem Hobeln; geliefert wird weniger. Das muss dabeistehen.
            Rechenweg = gehobelt ? [.. ergebnis.Rechenweg.Select(s => s.Bezeichnung == Preisfindung.GewichtSchritt ? s with { Bezeichnung = $"{s.Bezeichnung} vor dem Hobeln" } : s)] : ergebnis.Rechenweg,
            Hinweise = [.. basis.Hinweise, .. ergebnis.Hinweise],
            Ware = basis.Ware,
            Zuschnitt = basis.Zuschnitt is { } z ? z with { WertJeTeil = preis.Positionswert / teile } : null,
            Position = position with
            {
                Zuschnitte = basis.Zuschnitt?.Zuschnitte ?? standard,
                Gehobelt = gehobelt,
                // Die Preisfindung zählt Zuschnitte, gefragt sind Teile.
                Groessere = basis.Zuschnitt is { TeileJeZuschnitt: var je }
                    ? [.. position.Groessere.Select(g => g with { Menge = Zuschnittregeln.KleinsteTeile(g.Menge, je), Zuschnitte = g.Menge }).Where(g => g.Menge <= Zuschnittregeln.StueckMax)]
                    : [.. position.Groessere.Select(g => g with { Zuschnitte = Stueck(new(g.Menge, g.Einheit)) })],
            },
        };
    }

    public async Task<Belegregeln> BelegregelnAsync(Beleganfrage anfrage, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(anfrage);
        var (kunde, fehlt) = await KundeAsync(anfrage.Kunde, ct);
        var einstellung = await EinstellungAsync(ct);
        var ergebnis = Belegrechnung.Rechne(anfrage, Nummern(kunde), await RegelnAsync(Nummern(kunde), ct),
            new(kunde?.Mindestauftragswert.BetragEuro, kunde?.Mindestauftragswert.Herkunft == Mindestwertherkunft.Kunde, einstellung.Mindermenge, einstellung.Mindermengenpauschale));
        return fehlt is null ? ergebnis : ergebnis with { Hinweise = [new(Preishinweisart.ZuschlagFehlt, $"{fehlt} Mindestauftragswert und Zuschläge des Kunden fehlen.", true), .. ergebnis.Hinweise] };
    }

    public async Task<IReadOnlyList<KundenlisteInfo>> ListenZuKundeAsync(string kunde, CancellationToken ct = default)
    {
        var (info, _) = await KundeAsync(kunde, ct);
        var kunden = Nummern(info);
        var heute = ListenEndpunkte.Heute();
        var alle = await db.Preislisten.AsNoTracking().Where(l => l.Preisart == Preisart.Verkauf && l.Status == Listenstatus.Freigegeben && l.Kunde != null && kunden.Contains(l.Kunde)).ToListAsync(ct);
        return [.. alle.Where(l => !alle.Exists(n => n.Nummer == l.Nummer && n.Versionsnummer > l.Versionsnummer && n.GueltigAb <= heute))
            .OrderByDescending(l => l.GueltigAb).ThenByDescending(l => l.Nummer, StringComparer.Ordinal)
            .Select(l => new KundenlisteInfo(l.Nummer, l.Versionsnummer, l.Bezeichnung, l.GueltigAb, l.GueltigBis, Listenregeln.Stand(l.Status, l.GueltigAb, l.GueltigBis, false, heute).ToString()))];
    }

    private async Task<Preisergebnis> FindenAsync(Preisanfrage anfrage, Preisfallbasis basis, KundeInfo? kunde, CancellationToken ct)
    {
        var artikel = basis.Artikel;
        // Blätter eines ersetzten Satzes gelten weiter, bis sie jemand unter dem neuen erneuert; gleich, nach welcher Nummer gefragt wird.
        var kunden = Nummern(kunde);
        var (koepfe, zeilen) = await BlaetterAsync(anfrage.Preisart, anfrage.Stichtag, artikel, kunden, ct);
        var nummer = artikel.Nummer;
        // Nur die eigenen: Ohne Kunden ist die Liste leer, und niemand sieht die Vereinbarung eines anderen.
        var vereinbart = nummer.Length == 0 || kunden.Count == 0 || anfrage.Preisart != Preisart.Verkauf ? []
            : await db.Vereinbarungen.AsNoTracking().Where(v => kunden.Contains(v.Kunde) && v.Artikel == nummer && !v.Zurueckgezogen && v.Freigabe != Vereinbarungsfreigabe.Zurueckgegeben && v.GueltigAb <= anfrage.Stichtag).ToListAsync(ct);
        var einstellung = await EinstellungAsync(ct);
        var teuerung = artikel.Material is { } material ? Zuschlagsregeln.Finde(await RegelnAsync(kunden, ct), Zuschlagsart.Materialteuerung, kunden, material, anfrage.Stichtag) : null;
        var ergebnis = Preisfindung.Finde(new(anfrage.Stichtag, basis.Menge, artikel, anfrage.Preismenge, kunde?.Waehrung, kunde?.Nummer), [.. koepfe.Select(l => l.ZuDomain(zeilen[l.Id])), .. vereinbart.Select(v => v.ZuDomain())],
            einstellung.AbgelaufenesKundenblatt, einstellung.Rundung, teuerung);
        if (ergebnis.Preis is { Herkunft: { Quelle: Preisquelle.Vereinbarung } aus, Preismenge: var je } && vereinbart.Find(v => v.Nummer == aus.Liste) is { } gilt)
        {
            var standard = Preisfindung.Finde(new(anfrage.Stichtag, basis.Menge, artikel, je, kunde?.Waehrung, kunde?.Nummer), [.. koepfe.Where(l => l.Kunde is null).Select(l => l.ZuDomain(zeilen[l.Id]))], einstellung.AbgelaufenesKundenblatt, einstellung.Rundung, teuerung);
            ergebnis = ergebnis with { Vereinbarung = new(gilt.Nummer, gilt.Bearbeiter.LastOrDefault() ?? gilt.ErstelltVon, gilt.Objektmodul == "angebot", standard.Preis is { } s && s.Waehrung == ergebnis.Preis.Waehrung ? s : null, gilt.Freigabe != Vereinbarungsfreigabe.OhneStandardpreis) };
        }
        var text = kunde?.ErsetztFuer is { } alt ? $"Kunde {alt} ist durch {kunde.Nummer} {kunde.Kurzname} ersetzt."
            : ergebnis.Preis is { Herkunft: var h } && koepfe.Find(l => l.Nummer == h.Liste && l.Versionsnummer == h.Version) is { Kunde: { } blattkunde } blatt && blattkunde != kunde?.Nummer
                ? $"Kundenblatt {blatt.Kennung} steht noch unter der ersetzten Nummer {blattkunde}."
                : null;
        return text is null ? ergebnis : ergebnis with { Hinweise = [new(Preishinweisart.KundeErsetzt, text, false), .. ergebnis.Hinweise] };
    }

    /// <summary>Freigegebene Listen des Kunden und des Standards, die bis zu diesem Tag begonnen haben, mit den Zeilen, die zum Artikel passen können.</summary>
    private async Task<(List<PreislisteEintrag> Koepfe, ILookup<Guid, PreiszeileEintrag> Zeilen)> BlaetterAsync(Preisart art, DateOnly bis, Preisartikel artikel, List<string> kunden, CancellationToken ct)
    {
        var koepfe = await db.Preislisten.AsNoTracking()
            .Where(l => l.Preisart == art && l.Status == Listenstatus.Freigegeben && l.GueltigAb <= bis && (l.Kunde == null || kunden.Contains(l.Kunde)))
            .ToListAsync(ct);
        var ids = koepfe.ConvertAll(l => l.Id);
        var (nummer, werkstoff, form) = (artikel.Nummer, artikel.Werkstoff, artikel.Form);
        // Vorauswahl, damit große Listen nicht ganz geladen werden; ob eine Zeile passt, entscheidet die Preisfindung.
        var dicke = artikel.DickeMm;
        return (koepfe, (await db.Zeilen.AsNoTracking().Where(z => ids.Contains(z.ListeId) && (z.Artikel == nummer
                || (z.Werkstoff == werkstoff && z.Form == form && (z.DickeVon == null || z.DickeVon <= dicke) && (z.DickeBis == null || z.DickeBis >= dicke)))).ToListAsync(ct))
            .ToLookup(z => z.ListeId));
    }

    /// <summary>
    /// Jede Stufe einer Vereinbarung neben dem Standardpreis derselben Menge und dem Preis, der ohne sie gälte (Konzept Preise, 12a). Gibt es am ersten Geltungstag in der Zukunft noch keinen
    /// Standardpreis, zählt der von heute.
    /// </summary>
    /// <param name="mitBisher">Auch, was der Kunde bis zur Freigabe zahlt; dafür darf <paramref name="v"/> selbst noch nicht gelten.</param>
    internal async Task<IReadOnlyList<Preisvergleich>> VergleichAsync(VereinbarungEintrag v, bool mitBisher, CancellationToken ct)
    {
        var einstellung = await EinstellungAsync(ct);
        if (dienste.GetService<IArtikelAuskunft>() is not { } stamm || await stamm.LesenAsync([v.Artikel], ct) is not [{ } info, ..] || Artikel(info, v.ArtikelIndex) is not { } artikel)
        {
            return [.. v.Stufen.Select(s => new Preisvergleich(s.AbMenge, s.Preis, Unklar: $"Der Standardpreis zu Artikel {v.Artikel} lässt sich nicht ermitteln; Maße und Dichte prüfen."))];
        }
        var heute = ListenEndpunkte.Heute();
        var kunden = Nummern((await KundeAsync(v.Kunde, ct)).Kunde);
        var (koepfe, zeilen) = await BlaetterAsync(Preisart.Verkauf, v.GueltigAb > heute ? v.GueltigAb : heute, artikel, [], ct);
        List<Preisblatt> standard = [.. koepfe.Select(l => l.ZuDomain(zeilen[l.Id]))];
        var regeln = artikel.Material is null ? [] : await RegelnAsync(kunden, ct);
        (DateOnly, Standardpreis) Am(DateOnly tag, decimal menge) => (tag, Preisfindung.Standard(artikel, tag, new Menge(menge, v.Basis), v.Preismenge, standard, einstellung.Rundung,
            artikel.Material is { } m ? Zuschlagsregeln.Finde(regeln, Zuschlagsart.Materialteuerung, kunden, m, tag) : null));
        var ergebnis = new List<Preisvergleich>();
        foreach (var s in v.Stufen)
        {
            var tage = Preisfreigabe.Vergleichstage(v.GueltigAb, heute).Select(t => Am(t, s.AbMenge)).ToList();
            if (v.GueltigAb > heute && tage.TrueForAll(t => t.Item2 == Standardpreis.Keiner))
            {
                tage = [Am(heute, s.AbMenge)];
            }
            var zeile = Preisfreigabe.Vergleiche(s, v.Waehrung, tage, einstellung.FreigabeProzent);
            if (mitBisher)
            {
                // Eine Menge 0 hat keinen Preis; die kleinste, nach der jemand fragt, ist eins.
                var e = await PreisAsync(new(v.GueltigAb, new Menge(s.AbMenge > 0 ? s.AbMenge : 1m, v.Basis), v.Artikel, v.Kunde, v.ArtikelIndex, v.Preismenge), ct);
                zeile = zeile with { Bisher = e.Preis?.Betrag, BisherWaehrung = e.Preis?.Waehrung, BisherAus = e.Preis?.Herkunft.Text ?? e.KeinPreis };
            }
            ergebnis.Add(zeile);
        }
        return ergebnis;
    }

    /// <summary>Artikel, wie die Preisfindung sie sieht; was es nicht gibt oder sich nicht rechnen lässt, fehlt.</summary>
    internal async Task<IReadOnlyDictionary<string, Preisartikel>> ArtikelAsync(IReadOnlyList<string> nummern, CancellationToken ct) =>
        nummern.Count == 0 || dienste.GetService<IArtikelAuskunft>() is not { } stamm ? new Dictionary<string, Preisartikel>()
            : (await stamm.LesenAsync(nummern, ct)).Select(a => Artikel(a, null)).OfType<Preisartikel>().ToDictionary(a => a.Nummer, StringComparer.Ordinal);

    private static List<string> Nummern(KundeInfo? kunde) => kunde is null ? [] : [kunde.Nummer, .. kunde.FruehereNummern];

    /// <summary>Kunde oder der Grund, warum er fehlt; beides null ohne Kundennummer.</summary>
    private async Task<(KundeInfo? Kunde, string? Fehlt)> KundeAsync(string? nummer, CancellationToken ct)
    {
        if (Listenregeln.Leer(nummer) is not { } gefragt)
        {
            return default;
        }
        if (dienste.GetService<IKundenAuskunft>() is not { } kundenstamm)
        {
            return (null, "Ohne das Modul Partner gibt es keine Kundenpreise.");
        }
        if (!_kunden.TryGetValue(gefragt, out var kunde))
        {
            _kunden[gefragt] = kunde = await kundenstamm.LesenAsync(gefragt, ct);
        }
        return kunde is null ? (null, $"Den Kunden {gefragt} gibt es nicht.") : (kunde, null);
    }

    /// <summary>
    /// Passt die Ware zur Rezyklatvorgabe des Kunden? Die Vorgabe wählt und beurteilt das Modul Partner (Leitplanke F11), hier entsteht nur der Hinweis. null, wenn nichts zu beachten ist.
    /// </summary>
    private async Task<Preishinweis?> RezyklatAsync(Preisartikel ware, Zuschnittanfrage? zuschnitt, string kunde, DateOnly stichtag, IArtikelAuskunft artikelstamm, CancellationToken ct)
    {
        if (ware.Nummer.Length == 0)
        {
            // Nur die Dicke der Platte ist vorgegeben: Ob sie Neuware ist, weiß nur, wer es ausdrücklich dazusagt.
            if (Listenregeln.Leer(zuschnitt?.Rezyklat) == Zuschnittregeln.Neuware)
            {
                return null;
            }
            return dienste.GetService<IKundenAuskunft>() is { } kunden && (await kunden.VorgabenAsync(new Kundenbezug(kunde, Stichtag: stichtag), ct)).FirstOrDefault(v => v.Art == Vorgabeart.Rezyklat) is { Wert: "Gesperrt" } v
                && await WerkstoffAsync(ware.Werkstoff!, ct) is { Art: "Kunststoff" }
                    ? new(Preishinweisart.RezyklatVorgabe, $"Vorgabe {v.Herkunft}: {v.WertText}. Ob die Platte Neuware ist, steht nicht fest; vor dem Angebot klären.", true)
                    : null;
        }
        if (dienste.GetService<IKundenRezyklatpruefung>() is not { } pruefung)
        {
            return null;
        }
        var befund = await pruefung.PruefeArtikelAsync(new Kundenbezug(kunde, Artikel: ware.Nummer, Stichtag: stichtag), ct);
        var grund = befund is { Zulaessig: false, Vorgabe: { } vorgabe } ? $"Vorgabe {vorgabe.Herkunft}: {vorgabe.WertText}. Artikel {ware.Nummer} enthält aber Regenerat."
            : befund is { Zulaessig: true, AnteilProzent: > 0, Hinweis: { } adresse } ? $"Artikel {ware.Nummer} enthält Regenerat. {adresse}"
            : null;
        return grund is null ? null : new(Preishinweisart.RezyklatVorgabe, $"{grund} {await NeuwareAsync(ware, zuschnitt, artikelstamm, ct)}", true);
    }

    private static async Task<string> NeuwareAsync(Preisartikel ware, Zuschnittanfrage? zuschnitt, IArtikelAuskunft artikelstamm, CancellationToken ct)
    {
        if (ware is not { Werkstoff: { } werkstoff, DickeMm: { } dicke })
        {
            return "Passende Neuware im Artikelstamm suchen.";
        }
        var platten = await artikelstamm.PlattenAsync(werkstoff, ct);
        return Zuschnittregeln.Ersatz(platten.Select(AlsPlatte), dicke, ware.Oberflaeche == Zuschnittregeln.Pressblank, ware.Farbe, zuschnitt) is { } p
            ? $"Passende Neuware: {p.Nummer} {platten.First(a => a.Nummer == p.Nummer).Bezeichnung}."
            : $"Im Artikelstamm gibt es keine Neuware aus {werkstoff} ab {Preistext.Menge(dicke, "MM")}.";
    }

    private async Task<EinstellungEintrag> EinstellungAsync(CancellationToken ct) => _einstellung ??= await EinstellungEndpunkte.LesenAsync(db, ct);

    private async Task<IReadOnlyList<Zuschlagsregel>> RegelnAsync(List<string> kunden, CancellationToken ct)
    {
        var schluessel = string.Join('|', kunden);
        if (!_regeln.TryGetValue(schluessel, out var regeln))
        {
            _regeln[schluessel] = regeln = (await db.Regeln.AsNoTracking().Where(r => r.Kunde == null || kunden.Contains(r.Kunde)).ToListAsync(ct)).ConvertAll(r => r.ZuDomain());
        }
        return regeln;
    }

    /// <summary>
    /// Zuschnitt nach Maß: sucht die Platte, prüft die Stärke und rechnet kg und m² je Zuschnitt aus der Dicke der Platte. Der zweite Wert sagt, warum es nicht geht.
    /// </summary>
    private async Task<(Preisfallbasis? Basis, string? Grund, Plattenvorschlag? Vorschlag)> ZuschnittAsync(Zuschnittanfrage z, Menge menge, ArtikelInfo? info, IArtikelAuskunft artikelstamm, CancellationToken ct)
    {
        if (Zuschnittregeln.Pruefe(z, info is not null) is { Count: > 0 } fehler)
        {
            return (null, string.Join(" ", fehler.Values), null);
        }
        if (menge.Einheit != "STK" || menge.Wert is < 1 or > Zuschnittregeln.StueckMax || decimal.Truncate(menge.Wert) != menge.Wert)
        {
            return (null, "Zuschnitte werden in ganzen Stück angefragt.", null);
        }
        if (info is null)
        {
            var (gefunden, grund, vorschlag) = await PlatteAsync(z, artikelstamm, ct);
            if (grund is not null)
            {
                return (null, grund, vorschlag);
            }
            info = gefunden;
        }
        else if (info.Form is not ("Platte" or "Blech") || info.Ausgangsartikel is not null || info.Zeichnungsteil || info.NenndickeMm is null)
        {
            return (null, $"Artikel {info.Nummer} ist keine Platte, aus der sich zuschneiden lässt.", null);
        }
        else if (Zuschnittregeln.Widerspruch(AlsPlatte(info), info.Werkstoff, z) is { } widerspruch)
        {
            var mitStaerke = z with { StaerkeMm = z.StaerkeMm ?? info.NenndickeMm };
            return (null, widerspruch, Zuschnittregeln.Erfuellt(AlsPlatte(info), z.Rezyklat) || info.Werkstoff is not { } vonWerkstoff ? null : Vorschlag(await artikelstamm.PlattenAsync(vonWerkstoff, ct), mitStaerke, info.Farbe));
        }
        var dicke = info?.NenndickeMm ?? z.AusgangsdickeMm!.Value;
        var staerke = z.StaerkeMm ?? dicke;
        var platte = info is null ? null : AlsPlatte(info);
        if (Zuschnittregeln.Verhaeltnis(staerke, dicke, platte?.Pressblank ?? false) is { } geht)
        {
            return (null, geht, null);
        }
        var (oberflaeche, offen) = Zuschnittregeln.Oberflaeche(info?.Form ?? Plattenform, info?.Oberflaeche, Listenregeln.Leer(z.Oberflaeche), staerke < dicke);
        if (offen is not null)
        {
            return (null, offen, null);
        }
        var toleranzen = dienste.GetService<IToleranzvorgaben>();
        var vereinbart = Dickentoleranz.Aus(z.DickentoleranzMm, z.DickentoleranzMinusMm);
        if (toleranzen is not null && await toleranzen.NichtLieferbarAsync(vereinbart, oberflaeche, ct) is { } nichtLieferbar)
        {
            return (null, nichtLieferbar, null);
        }
        var werkstoff = info is null ? await WerkstoffAsync(z.Werkstoff!, ct) : null;
        if (info is null && werkstoff is null)
        {
            return (null, $"Den Werkstoff {z.Werkstoff} gibt es nicht.", null);
        }
        var (form, dichte) = info is null ? (Plattenform, werkstoff!.DichteGcm3) : (info.Form, info.DichteGcm3);
        var rechner = dienste.GetService<IHalbzeugrechner>();
        if (rechner?.Zuschnitt(form, new(dicke, Laenge: z.LaengeMm, Breite: z.BreiteMm), dichte) is not { Fehler.Count: 0, Kg: > 0 and var kg }
            || rechner.Zuschnitt(form, new(staerke, Laenge: z.LaengeMm, Breite: z.BreiteMm), dichte) is not { Fehler.Count: 0, Kg: var fertig })
        {
            return (null, "Das Gewicht des Zuschnitts lässt sich nicht rechnen; Maße und Dichte prüfen.", null);
        }
        var (zuschnitte, frei) = Zuschnittregeln.Anzahl((int)menge.Wert, z.TeileJeZuschnitt);
        var angabe = new Zuschnittangabe(info?.Nummer, dicke, staerke, dicke - staerke, zuschnitte, z.TeileJeZuschnitt, frei, kg, fertig * zuschnitte, null);
        var artikel = new Preisartikel(info?.Nummer ?? "", null, info?.Werkstoff ?? werkstoff!.Nummer, info is null ? Listenregeln.Leer(z.Sorte) : info.Sorte, form, info is null ? Listenregeln.Leer(z.Farbe) : info.Farbe,
            oberflaeche, dicke, new("STK", [new("KG", kg, 1m), new("M2", z.LaengeMm * z.BreiteMm / 1_000_000m, 1m)]), NachMass: true);
        var ware = Zuschnittregeln.Ware(new(artikel.Werkstoff!, artikel.Sorte, artikel.Farbe, info is null ? Listenregeln.Leer(z.Rezyklat) : info.Rezyklat, z.LaengeMm, z.BreiteMm, staerke, z.DickentoleranzMm, oberflaeche, Listenregeln.Leer(z.Kante), zuschnitte, 0m, fertig, ""));
        ware = Zuschnittregeln.Ware(ware with { DickentoleranzMinusMm = z.DickentoleranzMinusMm });
        var hinweise = Zuschnittregeln.Hinweise(angabe, platte, z);
        if (toleranzen is not null && await toleranzen.AusgangsdickePruefenAsync(vereinbart, oberflaeche, ct))
        {
            angabe = angabe with { Dickenwahl = await DickenwahlAsync(z, dicke, artikelstamm, ct) };
            if (z is { AusgangsdickeMm: null, Werkstoff: not null })
            {
                hinweise = [new(Preishinweisart.AusgangsdickePruefen, $"Andere Toleranz: Ausgangsdicke prüfen. Gerechnet ist mit der üblichen Platte von {Preistext.Menge(dicke, "MM")}.", true), .. hinweise];
            }
        }
        return (new(artikel, new Menge(zuschnitte, "STK"), angabe, hinweise, ware), null, null);
    }

    /// <summary>Die Platte, die ohne eigene Vorgabe gälte, die nächste vorhandene darüber und die vorgegebene. Wie viel Zugabe das Hobeln braucht, weiß nur der Mensch.</summary>
    private static async Task<IReadOnlyList<decimal>> DickenwahlAsync(Zuschnittanfrage z, decimal dicke, IArtikelAuskunft artikelstamm, CancellationToken ct)
    {
        if (Listenregeln.Leer(z.Werkstoff) is not { } werkstoff)
        {
            return [];
        }
        var platten = (await artikelstamm.PlattenAsync(werkstoff, ct)).Where(a => Listenregeln.Leer(z.Sorte) is not { } sorte || Listenregeln.Gleich(a.Sorte, sorte)).Select(AlsPlatte).Where(p => Zuschnittregeln.Erfuellt(p, z.Rezyklat)).ToList();
        var ueblich = Zuschnittregeln.Waehle(platten, z with { AusgangsdickeMm = null, StaerkeMm = z.StaerkeMm ?? dicke, Oberflaeche = Zuschnittregeln.Gehobelt })?.DickeMm ?? dicke;
        return [.. new[] { ueblich, Zuschnittregeln.NaechsteDicke(platten, ueblich, Listenregeln.Leer(z.Farbe)) ?? ueblich, z.AusgangsdickeMm ?? ueblich }.Distinct().Order()];
    }

    /// <summary>Ohne eigene Vereinbarung gelten die Vorgaben des Mandanten; so stehen sie auch im Beleg.</summary>
    private async Task<Zuschnittware?> MitToleranzAsync(Zuschnittware? w, CancellationToken ct)
    {
        if (w?.Oberflaeche is not { } oberflaeche || dienste.GetService<IToleranzvorgaben>() is not { } toleranzen)
        {
            return w;
        }
        var mit = w with { LaengeBreiteNorm = await toleranzen.LaengeBreiteAsync(ct) };
        return Zuschnittregeln.Ware(w is { DickentoleranzMm: null, DickentoleranzMinusMm: null } && await toleranzen.DickeAsync(oberflaeche, ct) is { } v
            ? mit with { DickentoleranzMm = v.PlusMm, DickentoleranzMinusMm = v.MinusMm == v.PlusMm ? null : v.MinusMm } : mit);
    }

    /// <summary>Platte zu Werkstoff, Sorte und Farbe. Beides null: keine im Artikelstamm, aber die Dicke ist vorgegeben.</summary>
    private async Task<(ArtikelInfo? Platte, string? Grund, Plattenvorschlag? Vorschlag)> PlatteAsync(Zuschnittanfrage z, IArtikelAuskunft artikelstamm, CancellationToken ct)
    {
        var werkstoff = z.Werkstoff!.Trim();
        var stamm = await artikelstamm.PlattenAsync(werkstoff, ct);
        var sorte = Listenregeln.Leer(z.Sorte);
        var verlangt = Listenregeln.Leer(z.Rezyklat);
        // Neuware oder Regenerat ist bindend: Was dem widerspricht, kommt gar nicht erst zur Wahl.
        IReadOnlyList<ArtikelInfo> alle = verlangt is null ? stamm : [.. stamm.Where(a => Zuschnittregeln.Erfuellt(AlsPlatte(a), verlangt))];
        Plattenvorschlag? Anderer() => verlangt is null ? null : Vorschlag(stamm, z, Listenregeln.Leer(z.Farbe) ?? Bisher(stamm, sorte, z));
        if (verlangt is not null && sorte is not null && !alle.Any(a => Listenregeln.Gleich(a.Sorte, sorte)))
        {
            var neuware = stamm.FirstOrDefault(a => Listenregeln.Gleich(a.Sorte, sorte)) is { } eine ? AlsPlatte(eine).Neuware
                : dienste.GetService<IWerkstoffAuskunft>() is { } werkstoffe ? await werkstoffe.SorteIstNeuwareAsync(werkstoff, sorte, ct) : null;
            if (neuware is { } ist && ist != (verlangt == Zuschnittregeln.Neuware))
            {
                return (null, $"Die Sorte {sorte} ist {Zuschnittregeln.Einordnung(ist)}, verlangt ist {Fachbegriffe.Anzeige(verlangt)}.", Anderer());
            }
        }
        var sorten = alle.Select(a => a.Sorte).OfType<string>().Distinct().Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        if (sorte is null && sorten.Count > 0 && (sorten.Count > 1 || alle.Any(a => a.Sorte is null)))
        {
            return (null, $"Die Sorte angeben: {string.Join(", ", sorten)}.", null);
        }
        var passend = sorte is null ? alle : [.. alle.Where(a => Listenregeln.Gleich(a.Sorte, sorte))];
        var platten = passend.Select(AlsPlatte).ToList();
        if (Zuschnittregeln.Waehle(platten, z) is not { } gewaehlt)
        {
            if (Zuschnittregeln.OberflaecheOffen(platten, z))
            {
                return (null, Zuschnittregeln.OberflaecheFrage, null);
            }
            return z.AusgangsdickeMm is not null ? default
                : (null, $"Für {Preistext.Menge(z.StaerkeMm!.Value, "MM")} gibt es im Artikelstamm keine passende Platte aus {string.Join(' ', new[] { werkstoff, sorte, Listenregeln.Leer(z.Farbe) }.OfType<string>())}{(verlangt is null ? "" : $" ({Fachbegriffe.Anzeige(verlangt)})")}. Die Dicke der Platte vorgeben, aus der der Zuschnitt entsteht.", Anderer());
        }
        if (Listenregeln.Leer(z.Farbe) is null && passend.Where(a => a.NenndickeMm == gewaehlt.DickeMm && AlsPlatte(a).Pressblank == gewaehlt.Pressblank).Select(a => a.Farbe ?? "ohne Farbe").Distinct().Order(StringComparer.CurrentCultureIgnoreCase).ToList() is { Count: > 1 } farben)
        {
            return (null, $"Die Farbe angeben: {string.Join(", ", farben)}.", null);
        }
        return Zuschnittregeln.OberflaecheOffen(platten, z) ? (null, Zuschnittregeln.OberflaecheFrage, null) : (passend.First(a => a.Nummer == gewaehlt.Nummer), null, null);
    }

    /// <summary>Farbe der Platte, die ohne die Vorgabe „Neuware“ oder „Regenerat“ gälte.</summary>
    private static string? Bisher(IReadOnlyList<ArtikelInfo> platten, string? sorte, Zuschnittanfrage z) =>
        Zuschnittregeln.Waehle(platten.Where(a => sorte is null || Listenregeln.Gleich(a.Sorte, sorte)).Select(AlsPlatte), z with { Rezyklat = null })?.Farbe;

    private static Plattenvorschlag? Vorschlag(IReadOnlyList<ArtikelInfo> platten, Zuschnittanfrage z, string? farbe) =>
        Zuschnittregeln.Alternative(platten.Select(AlsPlatte), z, farbe) is { } p && platten.First(a => a.Nummer == p.Nummer) is var a ? new(a.Nummer, a.Bezeichnung, p.DickeMm, a.Sorte, a.Farbe, a.Rezyklat) : null;

    /// <summary>Standardzuschnitt: Material und Oberfläche erbt er von seiner Platte; mit Endstärke ist er gehobelt.</summary>
    private static Zuschnittware? Standardware(ArtikelInfo a, Menge menge) =>
        a is { Ausgangsartikel: not null, Werkstoff: { } werkstoff, NenndickeMm: { } dicke, Masse: { Laenge: { } laenge, Breite: { } breite } }
        && Umrechner.Umrechnen(menge, "STK", a.Umrechnung) is { Ok: true, Wert: var stueck } && Umrechner.Umrechnen(new Menge(1m, "STK"), "KG", a.Umrechnung) is { Ok: true, Wert: var kg }
            ? Zuschnittregeln.Ware(new(werkstoff, a.Sorte, a.Farbe, a.Rezyklat, laenge, breite, a.EndstaerkeMm ?? dicke, a.DickentoleranzMm, a.EndstaerkeMm is null ? a.Oberflaeche : Zuschnittregeln.Gehobelt, a.Kantenausfuehrung,
                stueck.Wert, 0m, kg.Wert, ""))
            : null;

    private static Platte AlsPlatte(ArtikelInfo a) => new(a.Nummer, a.NenndickeMm ?? 0m, a.Farbe, a.Oberflaeche == Zuschnittregeln.Pressblank, a.Rezyklat == Zuschnittregeln.Neuware, a.Masse?.Laenge, a.Masse?.Breite, a.Sorte);

    private async Task<WerkstoffInfo?> WerkstoffAsync(string nummer, CancellationToken ct) =>
        dienste.GetService<IWerkstoffAuskunft>() is { } stamm && await stamm.LesenAsync([nummer.Trim()], ct) is [var w, ..] ? w : null;

    /// <summary>
    /// Gehobelter Zuschnitt: Bezahlt wird die Platte, aus der er entsteht, also das Gewicht vor dem Hobeln. Der Artikel selbst wiegt weniger; deshalb ersetzt
    /// das gerechnete Gewicht hier seine Umrechnung Stück ↔ kg. null, wenn es sich nicht rechnen lässt: lieber kein Preis als ein zu niedriger.
    /// </summary>
    private Preisartikel? Artikel(ArtikelInfo a, string? index)
    {
        var umrechnung = a.Umrechnung;
        if (a.EndstaerkeMm is not null)
        {
            if (a.Masse is null || dienste.GetService<IHalbzeugrechner>()?.Zuschnitt(a.Form, a.Masse, a.DichteGcm3) is not { Fehler.Count: 0, Kg: > 0 and var kg } || Einheiten.Finde(umrechnung.Basiseinheit)?.Dimension != Dimension.Anzahl)
            {
                return null;
            }
            umrechnung = umrechnung with { Bruecken = [new("KG", kg, 1m), .. umrechnung.Bruecken.Where(b => Einheiten.Finde(b.Einheit)?.Dimension != Dimension.Masse)] };
        }
        return new(a.Nummer, Listenregeln.Leer(index), a.Werkstoff, a.Sorte, a.Form, a.Farbe, a.Oberflaeche, a.NenndickeMm, umrechnung) { InArbeit = [.. (a.Indizes ?? []).Where(i => i.Status == "InArbeit").Select(i => i.Index)] };
    }

    private static Preisergebnis Kein(string grund) => new(null, grund, [], []);

    /// <summary>Was die Preisfindung braucht: der Artikel oder Zuschnitt und die Menge, die bezahlt wird.</summary>
    private sealed record Preisfallbasis(Preisartikel Artikel, Menge Menge, Zuschnittangabe? Zuschnitt, IReadOnlyList<Preishinweis> Hinweise, Zuschnittware? Ware);
}

/// <summary>Preisauskunft (VK33).</summary>
internal static class AuskunftEndpunkte
{
    private const string Was = "Preisanfrage";

    public static void MapAuskunft(this RouteGroupBuilder api) =>
        api.MapPost("/auskunft", FragenAsync).Berechtigung(PreiseBerechtigungen.ListeSehen);

    private static string? Mengenfehler(decimal? menge, string? einheit, decimal max) =>
        menge is not { } m || m <= 0 ? "Eine Menge größer als 0 angeben."
        : m > max ? $"Die Menge ist zu groß; höchstens {Preistext.Zahl(max)}."
        : einheit is null ? null : Einheiten.Genauigkeit(new(m, einheit));

    private static async Task<IResult> FragenAsync(Auskunftseingabe e, IPreisAuskunft auskunft, IBerechtigungen rechte, IServiceProvider dienste, CancellationToken ct)
    {
        var fehler = new Dictionary<string, string>();
        var artikel = Listenregeln.Leer(e.Artikel);
        Zuschnittanfrage? zuschnitt = null;
        if (e.Zuschnitt is { } z)
        {
            zuschnitt = new(z.LaengeMm ?? 0m, z.BreiteMm ?? 0m, z.StaerkeMm, z.AusgangsdickeMm, z.TeileJeZuschnitt ?? 1, Listenregeln.Leer(z.Werkstoff), Listenregeln.Leer(z.Sorte), Listenregeln.Leer(z.Farbe),
                Listenregeln.Leer(z.Oberflaeche), z.DickentoleranzMm, Listenregeln.Leer(z.Kante), z.DickentoleranzMinusMm, Listenregeln.Leer(z.Rezyklat));
            foreach (var (feld, text) in Zuschnittregeln.Pruefe(zuschnitt, artikel is not null))
            {
                fehler[$"zuschnitt.{feld}"] = text;
            }
            if (dienste.GetService<IToleranzvorgaben>() is { } toleranzen
                && await toleranzen.NichtLieferbarAsync(Dickentoleranz.Aus(zuschnitt.DickentoleranzMm, zuschnitt.DickentoleranzMinusMm), zuschnitt.Oberflaeche, ct) is { } nichtLieferbar)
            {
                fehler.TryAdd("zuschnitt.dickentoleranzMm", nichtLieferbar);
            }
        }
        else if (artikel is null)
        {
            fehler["artikel"] = "Der Artikel fehlt.";
        }
        if (Mengenfehler(e.Menge, zuschnitt is null ? Listenregeln.Leer(e.Einheit) : "STK", zuschnitt is null ? Listenregeln.MengeMax : Zuschnittregeln.StueckMax) is { } mengenfehler)
        {
            fehler["menge"] = mengenfehler;
        }
        if (zuschnitt is null && Listenregeln.Leer(e.Einheit) is null)
        {
            fehler["einheit"] = "Die Einheit fehlt.";
        }
        if (e.Preismenge is <= 0 or > Listenregeln.PreismengeMax)
        {
            fehler["preismenge"] = "Die Preismenge muss größer als 0 und höchstens 1.000.000 sein.";
        }
        if (fehler.Count > 0)
        {
            return Antworten.Ungueltig(Was, fehler);
        }
        var einheit = zuschnitt is null ? e.Einheit!.Trim().ToUpperInvariant() : "STK";
        var (tag, kunde) = (e.Stichtag ?? ListenEndpunkte.Heute(), Listenregeln.Leer(e.Kunde));
        var ergebnis = await auskunft.PreisAsync(new(tag, new Menge(e.Menge!.Value, einheit), artikel, kunde, Listenregeln.Leer(e.Index), e.Preismenge, Zuschnitt: zuschnitt), ct);
        Belegregeln? beleg = null;
        if (ergebnis is { Position: { } position, Preis: { } preis })
        {
            beleg = await auskunft.BelegregelnAsync(new(tag, [position], kunde, preis.Waehrung), ct);
            // Den Mindestauftragswert schützt das Modul Partner; die Zeile würde ihn verraten.
            if (kunde is not null && !await rechte.HatAsync(PartnerFeldrechte.KonditionenSehen, ct))
            {
                IReadOnlyList<Zuschlagszeile> offen = [.. beleg.Zeilen.Where(b => b.Art != Zuschlagsart.Mindermenge)];
                beleg = new(offen, beleg.Warenwert, beleg.Warenwert + offen.Sum(b => b.Betrag),
                    [.. beleg.Hinweise, new(Preishinweisart.ZuschlagFehlt, "Ohne das Recht, Konditionen zu sehen, fehlt hier der Mindestauftragswert des Kunden.", true)])
                { Mengenvorteile = beleg.Mengenvorteile, Saetze = beleg.Saetze };
            }
        }
        return Results.Ok(new Auskunftsausgabe(ergebnis.Preis, ergebnis.KeinPreis, ergebnis.Hinweise, ergebnis.Rechenweg, ergebnis.Zuschnitt, beleg, ergebnis.Ware, ergebnis.Vorschlag));
    }
}
