using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Angebot.Contracts;
using TwErp.Angebot.Domain;
using TwErp.Kalkulation.Contracts;
using TwErp.Kernel.Data;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Partner.Contracts;
using TwErp.Preise.Contracts;

namespace TwErp.Angebot.Persistenz;

/// <summary>
/// Versand, Annahme und Absage mit dem, was daraus folgt: Nachfasstermine, Ereignis, Stand der Anfrage. Die Annahme ist zugleich der Vertrag für den Auftrag; VA22 geht denselben Weg.
/// </summary>
internal sealed class Abschlussdienst(AngebotDbContext db, IServiceProvider dienste, IBerechtigungen rechte, Angebotsdienst dienst, Angebotspreise preise) : IAngebotAnnahme
{
    private const string Was = AngebotEintrag.Art;

    public IReadOnlyDictionary<string, string> Absagegruende { get; } = Abschlussregeln.Absagegruende.ToDictionary(g => g.Schluessel, g => g.Text);

    // ---- Versand und Nachfassen ----

    /// <summary>Tag, der um Arbeitstage versetzt ist; ohne Betriebskalender zählen Montag bis Freitag.</summary>
    public async Task<DateOnly> ArbeitstagAsync(DateOnly ab, int tage, CancellationToken ct)
    {
        if (dienste.GetService<IBetriebskalender>() is { } kalender)
        {
            return await kalender.ArbeitstagAsync(ab, tage, ct);
        }
        for (var rest = Math.Abs(tage); rest > 0;)
        {
            ab = ab.AddDays(Math.Sign(tage));
            rest -= ab.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? 0 : 1;
        }
        return ab;
    }

    /// <summary>Termine zum Nachfassen und Ereignis; der Aufrufer hat den Status gesetzt und sichert.</summary>
    public async Task VersendetAsync(AngebotEintrag a, CancellationToken ct)
    {
        var e = await dienst.EinstellungAsync(ct);
        a.NachfassenAm = await NachfasstagAsync(e, ct);
        a.ErinnernAb = await ArbeitstagAsync(a.GueltigBis, -e.NachfassenVorAblauf, ct);
        db.Veroeffentlichen(new AngebotVersendet(a.Nummer, a.Versionsnummer, a.Anfrage, a.Partner, Teile(a, _ => true)));
    }

    private async Task<DateOnly?> NachfasstagAsync(EinstellungEintrag e, CancellationToken ct) => e.NachfassenNachVersand > 0 ? await ArbeitstagAsync(Angebotsdienst.Heute(), e.NachfassenNachVersand, ct) : null;

    private static List<Angebotsteil> Teile(AngebotEintrag a, Func<PositionEintrag, bool> welche) =>
        [.. a.Geordnet.Where(p => p.Art != Angebotspositionsart.Text && welche(p)).Select(p => new Angebotsteil(p.Nummer, p.Artikel, p.ArtikelIndex, p.Kalkulation, p.Kalkulationsversion))];

    /// <summary>
    /// Die Anfrage folgt dem Angebot; nach dem Sichern aufrufen. „Verloren“ erst, wenn kein anderes Angebot zu ihr läuft oder angenommen ist. Hat sie jemand schon anders abgeschlossen, bleibt sie so.
    /// </summary>
    public async Task AnfrageMeldenAsync(AngebotEintrag a, CancellationToken ct)
    {
        if (a.Anfrage is not { } anfrage || dienste.GetService<IAnfrageabschluss>() is not { } mappen)
        {
            return;
        }
        var verloren = a.Status == Angebotsstatus.Abgesagt;
        if (verloren && await db.Angebote.AnyAsync(x => x.Anfrage == anfrage && x.Id != a.Id && x.Status != Angebotsstatus.Abgeloest && x.Status != Angebotsstatus.Verworfen && x.Status != Angebotsstatus.Abgesagt, ct))
        {
            return;
        }
        await mappen.MeldenAsync(anfrage, verloren ? Mappenstatus.Verloren : Mappenstatus.Angeboten, verloren ? a.Absagegrund : null, verloren ? a.Absagetext : null, ct);
    }

    // ---- Annahme ----

    /// <param name="bestellt">Positionen, die schon vergeben sind.</param>
    internal static List<Angebotsposten> Posten(AngebotEintrag a, Func<PositionEintrag, bool>? bestellt = null) =>
        [.. a.Geordnet.Where(p => p.Art != Angebotspositionsart.Text).Select(p => new Angebotsposten(p.Id, p.Nummer, p.Art == Angebotspositionsart.Einmalkosten, p.Zaehlweise, p.BezugId,
            [.. a.Zeilen(p).Where(z => z.Preis is not null).SelectMany(z => new[] { z.LiesTeilmenge() is { } t ? new Annahmestufe(t.Menge, t.Einheit, t.Preis, t.Preiseinheit) : null, new Annahmestufe(z.Menge, z.Einheit, z.Preis!.Value, z.Preiseinheit) }).OfType<Annahmestufe>()], bestellt?.Invoke(p) ?? false))];

    private static bool IstBestellt(PositionEintrag p) => p.Antwort == Positionsantwort.Bestellt;

    /// <summary>Lässt sich nach der Bestellung noch etwas zu den Bedingungen des Angebots bestellen? Wunschpositionen, Einmalkosten zu einem Teil und die Alternative zu etwas Bestelltem halten den Rest nicht offen.</summary>
    private static bool RestUebrig(AngebotEintrag a)
    {
        var gruppen = a.Positionen.Where(IstBestellt).Select(AngebotEintrag.Gruppe).ToHashSet();
        return a.Positionen.Any(p => p.Antwort is null && p.Art != Angebotspositionsart.Text && p.Zaehlweise != Zaehlweise.Optional && !gruppen.Contains(AngebotEintrag.Gruppe(p))
            && !(p.Art == Angebotspositionsart.Einmalkosten && p.BezugId is { } b && a.Positionen.Any(x => x.Id == b)));
    }

    /// <summary>Der Rest bleibt offen: Er kommt wieder ins Nachfassen, wie nach dem Versand.</summary>
    private async Task RestOeffnenAsync(AngebotEintrag a, CancellationToken ct)
    {
        var e = await dienst.EinstellungAsync(ct);
        (a.RestOffen, a.NachfassenAm) = (true, await NachfasstagAsync(e, ct));
        a.ErinnernAb ??= await ArbeitstagAsync(a.GueltigBis, -e.NachfassenVorAblauf, ct);
    }

    /// <summary>
    /// Ordnet die Bestellung dem Angebot zu. Für weniger als die kleinste und mehr als die größte angebotene Menge fragt sie bei Zuschnitten und Lagerartikeln die Preisliste; ein Fertigteil muss
    /// nachkalkuliert werden. Zwischen zwei angebotenen Mengen gilt der Preis der kleineren, denn so steht es im Beleg. Wer mehr bestellt, zahlt nie mehr je Stück als angeboten.
    /// </summary>
    /// <param name="alsNeu">Als wäre noch nichts bestellt: Was nennt das Angebot für diese Menge?</param>
    private async Task<(Annahmebefund Befund, Dictionary<Guid, Teilmenge> Teile, List<Annahmewarnung> Warnungen)> ZuordnenAsync(AngebotEintrag a, IReadOnlyList<Annahmeposition> positionen, bool alsNeu, CancellationToken ct)
    {
        var posten = Posten(a, alsNeu ? null : IstBestellt);
        Dictionary<Guid, Teilmenge> teile = [];
        Dictionary<int, string> gruende = [];
        List<Annahmewarnung> warnungen = [];
        foreach (var w in Angebotsregeln.Offen(a.Status) || a.RestOffen ? positionen.DistinctBy(w => w.Position) : [])
        {
            if (a.Positionen.FirstOrDefault(p => p.Nummer == w.Position && (alsNeu || !IstBestellt(p)) && Angebotspreise.HatListenpreis(p)) is not { } p || w.Menge is not { } gewollt || Angebotene(a, p) is not { Count: > 0 } zeilen
                || (gewollt >= zeilen[0].Menge && gewollt <= zeilen[^1].Menge) || Angebotsregeln.Mengenfehler(gewollt, zeilen[0].Einheit) is not null)
            {
                continue;
            }
            var mehr = gewollt > zeilen[^1].Menge;
            var z = Zeile(zeilen, gewollt);
            var einheit = Einheiten.Anzeige(z.Einheit);
            var menge = Angebotstext.Zahl(gewollt);
            var (teil, grund) = await preise.TeilmengeAsync(a, p, z, gewollt, ct);
            if (mehr && (teil is null || teil.Preis > z.Preis))
            {
                if (teil is null)
                {
                    warnungen.Add(new(string.Create(CultureInfo.InvariantCulture, $"teilmenge:{p.Nummer}:{gewollt:0.######}:{z.Preis}"),
                        $"{menge} statt {Angebotstext.Zahl(z.Menge)} {einheit}: Es gilt der angebotene Preis {Angebotstext.Betrag(z.Preis!.Value)}\u00a0€. Einen Listenpreis für diese Menge gibt es nicht: {grund}", p.Nummer, NurBestaetigen: true));
                }
                continue;
            }
            if (teil is null)
            {
                gruende[w.Position] = $"Angeboten sind {Angebotstext.Zahl(z.Menge)} {einheit}. Für {menge} {einheit} gibt es keinen Preis: {grund}";
                continue;
            }
            teile[p.Id] = teil;
            var i = posten.FindIndex(x => x.Id == p.Id);
            posten[i] = posten[i] with { Stufen = [new(teil.Menge, teil.Einheit, teil.Preis, teil.Preiseinheit), .. posten[i].Stufen] };
            if (teil.Preis != z.Preis)
            {
                var je = teil.Preiseinheit == 1 ? $"je {einheit}" : $"je {teil.Preiseinheit} {einheit}";
                warnungen.Add(new(string.Create(CultureInfo.InvariantCulture, $"teilmenge:{p.Nummer}:{teil.Menge:0.######}:{teil.Preis}"),
                    $"{menge} statt {Angebotstext.Zahl(z.Menge)} {einheit}: Der Preis ist {Angebotstext.Betrag(teil.Preis)}\u00a0€ statt {Angebotstext.Betrag(z.Preis!.Value)}\u00a0€ {je}{(teil.Mindestpreis is { } mindest ? $", denn es gilt der Mindestpreis {Angebotstext.Betrag(mindest)}\u00a0€ je Position" : "")}.", p.Nummer, NurBestaetigen: true));
            }
        }
        var befund = Abschlussregeln.Annahme(posten, [.. positionen.Select(w => new Bestellwunsch(w.Position, w.Menge))]);
        return (gruende.Count == 0 ? befund : befund with { Fehler = befund.Fehler.ToDictionary(f => f.Key, f => gruende.GetValueOrDefault(f.Key, f.Value)) }, teile, warnungen);
    }

    private static List<MengenzeileEintrag> Angebotene(AngebotEintrag a, PositionEintrag p) => [.. a.Zeilen(p).Where(z => z.Preis is not null).OrderBy(z => z.Menge)];

    /// <summary>Erreichte Mengenzeile, sonst die kleinste; an ihr steht auch der Preis der anderen Menge.</summary>
    private static MengenzeileEintrag Zeile(List<MengenzeileEintrag> zeilen, decimal menge) => zeilen.LastOrDefault(z => z.Menge <= menge) ?? zeilen[0];

    /// <summary>Grund, warum diese Version nicht bestellbar ist: Eine andere ist es schon. null = keiner.</summary>
    public async Task<string?> SperreAsync(AngebotEintrag a, CancellationToken ct) =>
        await db.Angebote.AsNoTracking().Where(x => x.Nummer == a.Nummer && x.Id != a.Id && (x.Status == Angebotsstatus.Angenommen || x.Status == Angebotsstatus.TeilweiseAngenommen))
            .OrderByDescending(x => x.Versionsnummer).Select(x => new { x.Versionsnummer, x.Bestellnummer, x.Bestelldatum }).FirstOrDefaultAsync(ct) is not { } andere ? null
            : $"Version {Angebotsregeln.Kennung(a.Nummer, andere.Versionsnummer)} ist schon bestellt, {Bestellung(andere.Bestellnummer, andere.Bestelldatum)}. Von einem Angebot gilt nur eine Version. Ist diese gemeint, dort zuerst die Bestellung wieder öffnen.";

    private static string Bestellung(string? nummer, DateOnly? tag) => $"mit {(nummer is null ? "einer Bestellung am Telefon" : $"Bestellung {nummer}")} vom {(tag is { } t ? Angebotstext.Tag(t) : "–")}";

    /// <summary>Dieselbe Bestellnummer desselben Kunden an einem anderen Angebot: oft doppelt erfasst, manchmal eine Bestellung zu zwei Angeboten.</summary>
    private async Task<IEnumerable<Annahmewarnung>> DoppeltAsync(AngebotEintrag a, string? nummer, CancellationToken ct)
    {
        if (Abschlussregeln.Bestellschluessel(nummer) is not { } schluessel)
        {
            return [];
        }
        var eigene = a.Bestellungen.Where(b => Abschlussregeln.Bestellschluessel(b.Bestellnummer) == schluessel)
            .Select(b => new Annahmewarnung(string.Create(CultureInfo.InvariantCulture, $"bestellung:{b.Nummer}"), $"Dieses Angebot ist schon {Bestellung(b.Bestellnummer, b.Bestelldatum)} angenommen. Kommt der Rest mit derselben Nummer?", NurBestaetigen: true));
        var kunde = db.Angebote.AsNoTracking().Where(x => x.Nummer != a.Nummer && (x.Status == Angebotsstatus.Angenommen || x.Status == Angebotsstatus.TeilweiseAngenommen)
            && (a.Partner != null ? x.Partner == a.Partner : x.Partner == null && x.Kunde == a.Kunde));
        var andere = (await kunde.Where(x => x.Bestellnummer != null).Select(x => new { x.Nummer, x.Versionsnummer, x.Bestellnummer, x.Bestelldatum }).ToListAsync(ct))
            .Concat(await kunde.SelectMany(x => x.Folgebestellungen.Where(b => b.Bestellnummer != null), (x, b) => new { x.Nummer, x.Versionsnummer, b.Bestellnummer, Bestelldatum = (DateOnly?)b.Bestelldatum }).ToListAsync(ct));
        return eigene.Concat(andere.Where(x => Abschlussregeln.Bestellschluessel(x.Bestellnummer) == schluessel).OrderBy(x => x.Nummer, StringComparer.Ordinal).Take(3).Select(x => (Kennung: Angebotsregeln.Kennung(x.Nummer, x.Versionsnummer), x.Bestellnummer, x.Bestelldatum))
            .Select(x => new Annahmewarnung($"bestellnummer:{x.Kennung}", $"Angebot {x.Kennung} dieses Kunden ist schon {Bestellung(x.Bestellnummer, x.Bestelldatum)} angenommen. Ist das dieselbe Bestellung?", NurBestaetigen: true)));
    }

    /// <summary>Was die Bestellung kostet, bevor sie jemand bestätigt: Preis je Position, Zuschläge, Mindestauftragswert.</summary>
    /// <param name="alsNeu">Als wäre noch nichts bestellt.</param>
    public async Task<Annahmevorschau> VorschauAsync(AngebotEintrag a, IReadOnlyList<Annahmeposition> positionen, CancellationToken ct, bool alsNeu = false)
    {
        var (befund, _, warnungen) = await ZuordnenAsync(a, positionen, alsNeu, ct);
        var posten = Posten(a);
        Mengenvorschlag? Vorschlag(Bestellposten b) => Mengenhinweis.Naechste(posten.First(p => p.Id == b.Id).Stufen, b.Menge, b.Wert, b.Stufe.Preiseinheit, a.Waehrung) is { } v ? new(v.Menge, Mengenhinweis.Text(v)) : null;
        // Nur mit allen Mengen; sonst stünde ein Mindermengenzuschlag da, der sich mit der nächsten Eingabe erledigt.
        var regeln = befund.Fehler.Count == 0 ? await preise.BestellregelnAsync(a, befund.Bestellt, ct) : null;
        var mindestwert = await rechte.HatAsync(PartnerFeldrechte.KonditionenSehen, ct);
        var mindermenge = regeln?.Zeilen.FirstOrDefault(z => z.Art == Zuschlagsart.Mindermenge);
        return new([.. befund.Bestellt.Select(b => new Bestellzeile(b.Nummer, b.Menge, Einheiten.Anzeige(b.Stufe.Einheit), b.Stufe.Preis, b.Stufe.Preiseinheit, b.Wert, b.Hinweis, Vorschlag(b)))], befund.Wert,
            regeln is null ? [] : [.. Angebotszuschlaege.Zeilen(regeln).Where(z => !z.Mindermenge).Select(z => new Bestellzuschlag(z.Text, z.Betrag))],
            mindermenge is null ? null
                : mindestwert && regeln!.Mindestauftragswert is { } m ? $"Der Warenwert {Angebotstext.Betrag(regeln.Warenwert)}\u00a0€ liegt unter dem Mindestauftragswert {Angebotstext.Betrag(m.BetragEuro)}\u00a0€ des Kunden. Dazu kommen {Angebotstext.Betrag(mindermenge.Betrag)}\u00a0€ Mindermengenzuschlag."
                : "Der Warenwert liegt unter dem Mindestauftragswert des Kunden. Dazu kommt ein Mindermengenzuschlag.",
            warnungen, befund.Fehler);
    }

    /// <summary>Alles, was im Dialog steht, bevor jemand bestätigt.</summary>
    /// <param name="bestellt">Datum der Bestellung; null oder ein unmögliches = heute.</param>
    public async Task<Annahmevorbereitung> VorbereitenAsync(AngebotEintrag a, DateOnly? bestellt, CancellationToken ct)
    {
        var heute = Angebotsdienst.Heute();
        var tag = bestellt is { } b && b >= a.Angebotsdatum && b <= heute ? b : heute;
        if (a.RestOffen && Angebotsregeln.Abgelaufen(a.GueltigBis, tag))
        {
            return new([], [], RestVorbei(a));
        }
        return new(await WarnungenAsync(a, tag, ct), Angebotsregeln.Abgelaufen(a.GueltigBis, heute) && !Angebotsregeln.Abgelaufen(a.GueltigBis, tag)
            ? [$"Das Angebot galt bis {Angebotstext.Tag(a.GueltigBis)}; die Bestellung vom {Angebotstext.Tag(tag)} kam innerhalb der Frist."] : [], await SperreAsync(a, ct));
    }

    private static string RestVorbei(AngebotEintrag a) => $"Das Angebot galt nur bis {Angebotstext.Tag(a.GueltigBis)}. Später bestellt, braucht der Rest ein neues Angebot.";

    /// <summary>Was sich zwischen Angebot und Bestellung geändert hat; je Warnung entscheidet ein Mensch mit Grund.</summary>
    /// <param name="bestellt">Es zählt der Tag der Bestellung, nicht der, an dem sie jemand erfasst.</param>
    private async Task<List<Annahmewarnung>> WarnungenAsync(AngebotEintrag a, DateOnly bestellt, CancellationToken ct)
    {
        List<Annahmewarnung> l = [];
        if (Angebotsregeln.Abgelaufen(a.GueltigBis, bestellt))
        {
            l.Add(new("abgelaufen", $"Das Angebot galt nur bis {Angebotstext.Tag(a.GueltigBis)}."));
        }
        if (await db.Angebote.AsNoTracking().Where(x => x.Nummer == a.Nummer && x.Versionsnummer > a.Versionsnummer && (x.Status == Angebotsstatus.Freigegeben || x.Status == Angebotsstatus.Versendet))
            .OrderByDescending(x => x.Versionsnummer).Select(x => new { x.Versionsnummer, x.Angebotsdatum }).FirstOrDefaultAsync(ct) is { } neuere)
        {
            l.Add(new(string.Create(CultureInfo.InvariantCulture, $"version:{neuere.Versionsnummer}"), $"Es gibt schon Version {neuere.Versionsnummer} vom {Angebotstext.Tag(neuere.Angebotsdatum)}. Bestellt der Kunde wirklich nach Version {a.Versionsnummer}?", NurBestaetigen: true));
        }
        if (a.Partner is { } partner && dienste.GetService<IKundenAuskunft>() is { } kunden && await kunden.PruefeAsync(partner, Vorhaben.Auftrag, ct) is { Zulaessigkeit: not Zulaessigkeit.Frei } befund)
        {
            l.Add(new("sperre", befund.Meldung ?? "Der Kunde ist für Aufträge gesperrt."));
        }
        var artikel = dienste.GetService<IArtikelAuskunft>() is { } stamm ? (await stamm.LesenAsync([.. a.Positionen.Select(p => p.Artikel).OfType<string>().Distinct()], ct)).ToDictionary(x => x.Nummer, StringComparer.Ordinal) : [];
        foreach (var p in a.Geordnet.Where(p => !IstBestellt(p)))
        {
            if (p.Artikel is { } nr && artikel.GetValueOrDefault(nr) is { } info && Angebotsdienst.NeuererIndex(p, info) is { } index)
            {
                l.Add(new($"index:{p.Nummer}:{index}", $"Zur Zeichnung gibt es Index {index}; angeboten ist Index {p.ArtikelIndex}.", p.Nummer));
            }
            var zeilen = a.Zeilen(p);
            if (p.Art == Angebotspositionsart.Kalkulation && p.Kalkulation is { } k && dienste.GetService<IKalkulationAuskunft>() is { } auskunft && await auskunft.FreigegebeneAsync(k, ct) is { } neu && neu.Version > p.Kalkulationsversion)
            {
                // Ohne Recht auf Kalkulationen erfährt der Benutzer nur, dass es eine neuere gibt.
                var text = await dienst.NeuerAsync(a, p, zeilen, ct);
                if (text is not { PreiseGleich: true })
                {
                    l.Add(new(string.Create(CultureInfo.InvariantCulture, $"preis:{p.Nummer}:{neu.Version}"), $"Neuer Preisstand: {text?.Text ?? $"neuere Version {neu.Version} der Kalkulation verfügbar"}.", p.Nummer));
                }
            }
            foreach (var z in Angebotspreise.HatListenpreis(p) ? zeilen : [])
            {
                if (await preise.AenderungAsync(a, p, z, bestellt, ct) is { } text)
                {
                    l.Add(new($"preis:{p.Nummer}:{bestellt:yyyyMMdd}", $"Neuer Preisstand: {text}", p.Nummer));
                    break;
                }
            }
        }
        return l;
    }

    public async Task<Annahmeergebnis> AnnehmenAsync(Annahmeauftrag auftrag, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(auftrag);
        if (!await rechte.HatAsync(AngebotBerechtigungen.Abschliessen, ct))
        {
            return Ohne(Annahmeausgang.KeinRecht);
        }
        var a = await db.Angebote.Include(x => x.Positionen).Include(x => x.Mengenzeilen).AsSplitQuery().FirstOrDefaultAsync(x => x.Nummer == auftrag.Nummer && x.Versionsnummer == auftrag.Version, ct);
        return a is null ? Ohne(Annahmeausgang.NichtGefunden, $"Das Angebot {Angebotsregeln.Kennung(auftrag.Nummer, auftrag.Version)} gibt es nicht.") : await AnnehmenAsync(a, auftrag, a.Version, ct);
    }

    private static Annahmeergebnis Ohne(Annahmeausgang ausgang, string? meldung = null) => new(ausgang, meldung, new Dictionary<string, string>(), [], [], false);

    /// <param name="gelesen">Stand, den der Benutzer gesehen hat.</param>
    public async Task<Annahmeergebnis> AnnehmenAsync(AngebotEintrag a, Annahmeauftrag auftrag, int gelesen, CancellationToken ct)
    {
        var nummer = Angebotsregeln.Leer(auftrag.Bestellnummer);
        var besteller = Angebotsregeln.Leer(auftrag.Besteller);
        if (a.Bestellungen.FirstOrDefault(b => Dieselbe(a, b, auftrag, nummer, besteller)) is { } schon)
        {
            return new(Annahmeausgang.Vorhanden, null, new Dictionary<string, string>(), [], Angenommen(a, schon.Nummer), a.Status == Angebotsstatus.TeilweiseAngenommen);
        }
        if (a.Bestellt && !a.RestOffen)
        {
            return Ohne(Annahmeausgang.NichtMoeglich, $"Angebot {a.Kennung} ist schon {Angebotsregeln.Text(a.Status)}, {Bestellung(a.Bestellnummer, a.Bestelldatum)}.");
        }
        var (befund, teile, teilwarnungen) = await ZuordnenAsync(a, auftrag.Positionen, false, ct);
        if (!Angebotsregeln.Offen(a.Status) && !a.RestOffen)
        {
            return Ohne(Annahmeausgang.NichtMoeglich, $"Angebot {a.Kennung} ist {Angebotsregeln.Text(a.Status)}. Annehmen lässt sich nur ein ausgegebenes oder versendetes.");
        }
        if (await SperreAsync(a, ct) is { } sperre)
        {
            return Ohne(Annahmeausgang.NichtMoeglich, sperre);
        }
        var fehler = Fehler(auftrag, nummer, besteller, befund, a);
        if (fehler.Count > 0)
        {
            return new(Annahmeausgang.Ungueltig, string.Join(" ", fehler.Values.Distinct()), fehler, [], [], false);
        }
        var bestellt = befund.Bestellt.ToDictionary(b => b.Id);
        var nummern = befund.Bestellt.Select(b => (int?)b.Nummer).ToHashSet();
        var warnungen = (await WarnungenAsync(a, auftrag.Bestelldatum, ct)).Concat(await DoppeltAsync(a, nummer, ct)).Concat(teilwarnungen).Where(w => w.Position is null || nummern.Contains(w.Position)).ToList();
        var begruenden = warnungen.Exists(w => !w.NurBestaetigen);
        var entscheidung = Angebotsregeln.Leer(auftrag.Entscheidung);
        if (warnungen.Count > 0 && ((begruenden && entscheidung is null) || warnungen.Exists(w => !auftrag.GeseheneWarnungen.Contains(w.Schluessel))))
        {
            return new(Annahmeausgang.EntscheidungNoetig, begruenden ? "Bitte die Warnungen prüfen und sagen, warum die Bestellung trotzdem angenommen wird." : "Bitte die Hinweise prüfen und bestätigen.", new Dictionary<string, string>(), warnungen, [], false);
        }

        var folge = a.Bestellt ? a.Bestellungen[^1].Nummer + 1 : (int?)null;
        foreach (var p in a.Positionen)
        {
            if (bestellt.TryGetValue(p.Id, out var b))
            {
                (p.Antwort, p.BestellteMenge, p.BestellteStufe, p.Absagegrund, p.Absagetext, p.Bestellung) = (Positionsantwort.Bestellt, b.Menge, b.Stufe.Menge, null, null, folge);
                if (teile.GetValueOrDefault(p.Id) is { } teil)
                {
                    var z = Zeile(Angebotene(a, p), teil.Menge);
                    z.Preisstand = ((Preisstand.Aus(z.Preisstand) ?? Preisstand.Kein(a.Angebotsdatum, "")) with { Teilmenge = teil }).AlsJson();
                }
            }
            else if (!auftrag.RestOffen && befund.NichtBestellt.Contains(p.Id) && p.Antwort != Positionsantwort.Abgesagt)
            {
                (p.Antwort, p.Absagegrund, p.Absagetext, p.Bestellung) = (Positionsantwort.Abgesagt, auftrag.Restgrund, Angebotsregeln.Leer(auftrag.Resttext), folge);
            }
        }
        a.Status = befund.Vollstaendig ? Angebotsstatus.Angenommen : Angebotsstatus.TeilweiseAngenommen;
        var art = auftrag.Telefonisch ? Bestellart.Telefonisch : Bestellart.Schriftlich;
        int? dokumentversion = auftrag.Dokument is null ? null : auftrag.Dokumentversion ?? 1;
        if (folge is { } neueNummer)
        {
            a.Folgebestellungen.Add(new()
            {
                Id = Guid.CreateVersion7(),
                AngebotId = a.Id,
                Nummer = neueNummer,
                Bestellart = art,
                Bestellnummer = nummer,
                Bestelldatum = auftrag.Bestelldatum,
                Besteller = besteller,
                Dokument = auftrag.Dokument,
                Dokumentversion = dokumentversion,
                Entscheidung = begruenden ? entscheidung : null,
                Von = dienst.Benutzername,
                Am = DateTimeOffset.UtcNow,
            });
        }
        else
        {
            (a.Bestellart, a.Bestellnummer, a.Bestelldatum, a.Besteller) = (art, nummer, auftrag.Bestelldatum, besteller);
            (a.Bestelldokument, a.Bestelldokumentversion, a.Entscheidung) = (auftrag.Dokument, dokumentversion, begruenden ? entscheidung : null);
            (a.AbgeschlossenVon, a.AbgeschlossenAm) = (dienst.Benutzername, DateTimeOffset.UtcNow);
        }
        (a.RestOffen, a.NachfassenAm) = (false, null);
        if (auftrag.RestOffen && RestUebrig(a))
        {
            await RestOeffnenAsync(a, ct);
        }
        if (warnungen.Count > 0)
        {
            Aenderungsprotokoll.Hinweis(db, Was, a.Kennung, $"{(begruenden ? "Angenommen trotz Warnung." : "Angenommen, bestätigt:")} {string.Join(" ", warnungen.Select(w => w.Position is { } nr ? $"Position {nr}: {w.Text}" : w.Text))}{(begruenden ? $" Grund: {entscheidung}" : "")}");
        }
        db.Veroeffentlichen(new AngebotAngenommen(a.Nummer, a.Versionsnummer, a.Anfrage, a.Partner, !befund.Vollstaendig, Teile(a, p => bestellt.ContainsKey(p.Id))));
        // Zwei Versionen gleichzeitig: Je Angebotsnummer sichert nur einer zur selben Zeit, der zweite sieht die Bestellung des ersten. Gelesen ist alles vorher, die Sperre hält nur eine Verbindung.
        await using (var transaktion = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null)
        {
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({string.Join('|', db.Schema, db.MandantFuerFilter, "annahme", a.Nummer)}, 0))", ct);
            if (await SperreAsync(a, ct) is { } inzwischen)
            {
                return Ohne(Annahmeausgang.NichtMoeglich, inzwischen);
            }
            // Zwei Bestellungen zum selben Rest: Die zweite sieht hier, dass die erste schon da ist.
            if (!await db.Angebote.AnyAsync(x => x.Id == a.Id && x.Version == gelesen, ct) || !await SichernAsync(a, gelesen, ct))
            {
                return Ohne(Annahmeausgang.Konflikt, "Das Angebot wurde inzwischen geändert.");
            }
            await (transaktion?.CommitAsync(ct) ?? Task.CompletedTask);
        }
        await AnfrageMeldenAsync(a, ct);
        return new(Annahmeausgang.Angenommen, null, new Dictionary<string, string>(), warnungen, Angenommen(a, folge ?? 1), !befund.Vollstaendig);
    }

    /// <summary>Ist das eine Bestellung, die schon erfasst ist? Verglichen wird, als wären ihre Positionen noch frei.</summary>
    private static bool Dieselbe(AngebotEintrag a, Bestellangabe b, Annahmeauftrag auftrag, string? nummer, string? besteller)
    {
        if (Abschlussregeln.Bestellschluessel(nummer) != Abschlussregeln.Bestellschluessel(b.Bestellnummer) || (nummer is null && (besteller != b.Besteller || auftrag.Bestelldatum != b.Bestelldatum)))
        {
            return false;
        }
        bool Dabei(PositionEintrag p) => IstBestellt(p) && (p.Bestellung ?? 1) == b.Nummer;
        var befund = Abschlussregeln.Annahme(Posten(a, p => IstBestellt(p) && !Dabei(p)), [.. auftrag.Positionen.Select(w => new Bestellwunsch(w.Position, w.Menge))]);
        return befund.Fehler.Count == 0 && befund.Bestellt.Select(x => (x.Id, (decimal?)x.Menge)).ToHashSet().SetEquals(a.Positionen.Where(Dabei).Select(p => (p.Id, p.BestellteMenge)));
    }

    private static Dictionary<string, string> Fehler(Annahmeauftrag auftrag, string? nummer, string? besteller, Annahmebefund befund, AngebotEintrag a)
    {
        var fehler = befund.Fehler.ToDictionary(f => f.Key == 0 ? "positionen" : string.Create(CultureInfo.InvariantCulture, $"position.{f.Key}"), f => f.Value);
        if (nummer is null && !auftrag.Telefonisch)
        {
            fehler["bestellnummer"] = "Bitte die Bestellnummer des Kunden eintragen oder „Am Telefon bestellt“ wählen.";
        }
        else if (nummer?.Length > Angebotsregeln.ReferenzMaxLaenge)
        {
            fehler["bestellnummer"] = $"Höchstens {Angebotsregeln.ReferenzMaxLaenge} Zeichen.";
        }
        if (auftrag.Telefonisch && besteller is null)
        {
            fehler["besteller"] = "Bitte eintragen, wer bestellt hat.";
        }
        else if (besteller?.Length > Angebotsregeln.NameMaxLaenge)
        {
            fehler["besteller"] = $"Höchstens {Angebotsregeln.NameMaxLaenge} Zeichen.";
        }
        if (auftrag.Bestelldatum == default)
        {
            fehler["bestelldatum"] = "Bitte das Datum der Bestellung eintragen.";
        }
        else if (auftrag.Bestelldatum > Angebotsdienst.Heute())
        {
            fehler["bestelldatum"] = "Das Datum liegt in der Zukunft.";
        }
        else if (auftrag.Bestelldatum < a.Angebotsdatum)
        {
            fehler["bestelldatum"] = $"Das Angebot ist vom {Angebotstext.Tag(a.Angebotsdatum)}, die Bestellung kann nicht älter sein.";
        }
        else if (a.RestOffen && Angebotsregeln.Abgelaufen(a.GueltigBis, auftrag.Bestelldatum))
        {
            fehler["bestelldatum"] = RestVorbei(a);
        }
        if (Angebotsregeln.Leer(auftrag.Entscheidung)?.Length > Angebotsregeln.GrundMaxLaenge)
        {
            fehler["entscheidung"] = $"Höchstens {Angebotsregeln.GrundMaxLaenge} Zeichen.";
        }
        if (!auftrag.RestOffen && befund.Fehler.Count == 0 && a.Positionen.Any(p => befund.NichtBestellt.Contains(p.Id) && p.Antwort != Positionsantwort.Abgesagt))
        {
            foreach (var (feld, text) in Abschlussregeln.Grundfehler(auftrag.Restgrund, auftrag.Resttext))
            {
                fehler[feld == "grund" ? "restgrund" : "resttext"] = feld == "grund" ? "Bitte wählen, warum der Kunde den Rest nicht bestellt, oder „Rest noch offen“." : text;
            }
        }
        return fehler;
    }

    /// <param name="bestellung">Nur Positionen dieser Bestellung; null = alle.</param>
    internal static List<AngenommenePosition> Angenommen(AngebotEintrag a, int? bestellung = null) =>
        [.. a.Geordnet.Where(p => IstBestellt(p) && (bestellung is null || (p.Bestellung ?? 1) == bestellung)).Select(p => (P: p, Z: a.Zeilen(p).First(z => z.Menge == p.BestellteStufe || z.LiesTeilmenge()?.Menge == p.BestellteStufe)))
            .Select(x => (x.P, x.Z, Preis: x.Z.Bestellpreis(x.P.BestellteStufe)))
            .Select(x => new AngenommenePosition(x.P.Nummer, x.P.Bezeichnung, x.P.Artikel, x.P.ArtikelIndex, x.P.BestellteMenge!.Value, x.Z.Einheit, x.Preis!.Value, x.Z.Preiseinheit,
                Preisrechnung.Positionswert(x.Preis!.Value, x.P.BestellteMenge.Value, x.Z.Preiseinheit), x.Z.Menge, x.P.LieferzeitAt, x.P.Kalkulation, x.P.Kalkulationsversion,
                x.Z.Menge == x.P.BestellteMenge ? null : x.Z.Menge != x.P.BestellteStufe ? $"Angeboten waren {Angebotstext.Zahl(x.Z.Menge)}; den Preis für {Angebotstext.Zahl(x.P.BestellteMenge.Value)} hat die Annahme des Angebots aus der Preisliste genommen." : $"Angeboten waren {Angebotstext.Zahl(x.Z.Menge)}; es gilt der Preis dieser Stufe.",
                Mengenhinweis.Naechste(Stufen(a, x.P), x.P.BestellteMenge.Value, Preisrechnung.Positionswert(x.Preis!.Value, x.P.BestellteMenge.Value, x.Z.Preiseinheit), x.Z.Preiseinheit, a.Waehrung) is { } v ? Mengenhinweis.Text(v) : null))];

    private static List<Annahmestufe> Stufen(AngebotEintrag a, PositionEintrag p) => [.. a.Zeilen(p).Where(z => z.Preis is not null).Select(z => new Annahmestufe(z.Menge, z.Einheit, z.Preis!.Value, z.Preiseinheit))];

    // ---- Absage ----

    /// <summary>Sagt einzelne Positionen oder das ganze Angebot ab. Ist danach nichts mehr offen, ist es das ganze; nach einer Bestellung ist dann nur der Rest erledigt.</summary>
    /// <param name="nummern">null = alle.</param>
    /// <returns>Unbekannte Nummern; leer = übernommen, der Aufrufer sichert.</returns>
    public IReadOnlyList<int> Absagen(AngebotEintrag a, IReadOnlyList<int>? nummern, string grund, string? text)
    {
        var posten = a.Positionen.Where(p => p.Art != Angebotspositionsart.Text).ToList();
        if (nummern is not null && nummern.Where(n => !posten.Exists(p => p.Nummer == n)).ToList() is { Count: > 0 } unbekannt)
        {
            return unbekannt;
        }
        foreach (var p in posten.Where(p => nummern is null ? p.Antwort is null : nummern.Contains(p.Nummer)))
        {
            (p.Antwort, p.Absagegrund, p.Absagetext) = (Positionsantwort.Abgesagt, grund, text);
        }
        if (a.Bestellt)
        {
            (a.RestOffen, a.NachfassenAm) = RestUebrig(a) ? (true, a.NachfassenAm) : (false, null);
            return [];
        }
        // Einmalkosten, deren Teil abgesagt ist, und Wunschpositionen halten das Angebot nicht offen.
        bool Offen(PositionEintrag p) => p.Antwort is null && p.Zaehlweise != Zaehlweise.Optional && !(p.Art == Angebotspositionsart.Einmalkosten && p.BezugId is { } b && posten.Exists(x => x.Id == b));
        if (!posten.Exists(Offen))
        {
            (a.Status, a.Absagegrund, a.Absagetext, a.NachfassenAm, a.AbgeschlossenVon, a.AbgeschlossenAm) = (Angebotsstatus.Abgesagt, grund, text, null, dienst.Benutzername, DateTimeOffset.UtcNow);
            db.Veroeffentlichen(new AngebotAbgesagt(a.Nummer, a.Versionsnummer, a.Anfrage, a.Partner, grund, Teile(a, _ => true)));
        }
        return [];
    }

    /// <summary>Nimmt die Absage einer Position zurück, solange das Angebot offen ist oder nach einer Teilbestellung noch gilt.</summary>
    /// <returns>false = die Position ist nicht abgesagt; sonst sichert der Aufrufer.</returns>
    public async Task<bool> ZuruecknehmenAsync(AngebotEintrag a, int nummer, CancellationToken ct)
    {
        if (a.Positionen.FirstOrDefault(p => p.Nummer == nummer && p.Antwort == Positionsantwort.Abgesagt) is not { } p)
        {
            return false;
        }
        p.Zuruecksetzen();
        if (a is { Bestellt: true, RestOffen: false } && RestUebrig(a))
        {
            await RestOeffnenAsync(a, ct);
        }
        Aenderungsprotokoll.Hinweis(db, Was, a.Kennung, $"Absage zu Position {nummer} zurückgenommen");
        return true;
    }

    /// <summary>Nimmt Annahme oder Absage zurück. Beim Kunden läuft wieder die Frist zum Nachfassen. Was schon als Preis vereinbart ist, bleibt; dafür gibt es VK19.</summary>
    /// <param name="abgeloest">Der Kunde hat inzwischen eine neuere Version; diese hier ist dann nur nicht mehr bestellt.</param>
    public async Task OeffnenAsync(AngebotEintrag a, string grund, bool abgeloest, CancellationToken ct)
    {
        if (a.Folgebestellungen.MaxBy(b => b.Nummer) is { } letzte)
        {
            await FolgebestellungZuruecknehmenAsync(a, letzte, grund, ct);
            return;
        }
        var war = Angebotsregeln.Text(a.Status);
        foreach (var p in a.Positionen)
        {
            p.Zuruecksetzen();
        }
        foreach (var z in a.Mengenzeilen.Where(z => z.LiesTeilmenge() is not null))
        {
            z.Preisstand = (Preisstand.Aus(z.Preisstand)! with { Teilmenge = null }).AlsJson();
        }
        (a.Status, a.Bestellart, a.Bestellnummer, a.Bestelldatum, a.Besteller) = (abgeloest ? Angebotsstatus.Abgeloest : a.VersendetAm is null ? Angebotsstatus.Freigegeben : Angebotsstatus.Versendet, null, null, null, null);
        (a.Bestelldokument, a.Bestelldokumentversion, a.Absagegrund, a.Absagetext, a.Entscheidung, a.AbgeschlossenVon, a.AbgeschlossenAm, a.RestOffen) = (null, null, null, null, null, null, null, false);
        a.NachfassenAm = a.Status == Angebotsstatus.Versendet ? await NachfasstagAsync(await dienst.EinstellungAsync(ct), ct) : null;
        Aenderungsprotokoll.Hinweis(db, Was, a.Kennung, $"War {war}, wieder geöffnet: {grund}");
        db.Veroeffentlichen(new AngebotGeoeffnet(a.Nummer, a.Versionsnummer, a.Anfrage, a.Partner));
    }

    /// <summary>Nur die letzte Bestellung geht zurück; was der Kunde davor bestellt hat, bleibt, und der Rest ist wieder offen.</summary>
    private async Task FolgebestellungZuruecknehmenAsync(AngebotEintrag a, BestellungEintrag letzte, string grund, CancellationToken ct)
    {
        foreach (var p in a.Positionen.Where(p => p.Bestellung == letzte.Nummer))
        {
            foreach (var z in IstBestellt(p) ? a.Zeilen(p).Where(z => z.LiesTeilmenge() is not null) : [])
            {
                z.Preisstand = (Preisstand.Aus(z.Preisstand)! with { Teilmenge = null }).AlsJson();
            }
            p.Zuruecksetzen();
        }
        a.Folgebestellungen.Remove(letzte);
        a.Status = Angebotsstatus.TeilweiseAngenommen;
        await RestOeffnenAsync(a, ct);
        Aenderungsprotokoll.Hinweis(db, Was, a.Kennung, $"{letzte.Nummer}. Bestellung zurückgenommen, der Rest ist wieder offen: {grund}");
        db.Veroeffentlichen(new AngebotGeoeffnet(a.Nummer, a.Versionsnummer, a.Anfrage, a.Partner));
    }

    private async Task<bool> SichernAsync(AngebotEintrag a, int gelesen, CancellationToken ct)
    {
        a.GeaendertAm = DateTimeOffset.UtcNow;
        Antworten.NaechsteVersion(db, a, gelesen);
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }
}
