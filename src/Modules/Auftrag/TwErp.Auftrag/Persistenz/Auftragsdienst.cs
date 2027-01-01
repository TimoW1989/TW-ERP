using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Angebot.Contracts;
using TwErp.Auftrag.Domain;
using TwErp.Druck.Contracts;
using TwErp.Kernel.Kalender;
using TwErp.Kernel.Mengen;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Partner.Contracts;

namespace TwErp.Auftrag.Persistenz;

/// <summary>
/// Füllt einen Auftrag aus Angebot und Kundenstamm, übernimmt Eingaben und rechnet. Fremde Verträge löst er optional auf (T4): ohne Angebot bleiben Bestellungen ohne Angebot, ohne Preise der Preis von Hand.
/// </summary>
internal sealed partial class Auftragsdienst(AuftragDbContext db, IServiceProvider dienste, IBerechtigungen rechte, IAktuellerBenutzer benutzer, Auftragspreise preise, Termindienst termine, Rahmendienst rahmen)
{
    public const string ZuschnittDe = "Zuschnitt aus Platte";
    public const string ZuschnittEn = "Cut-to-size sheet";

    public static DateOnly Heute() => Betriebsuhr.Heute();

    public string Benutzername => Auftragsregeln.Kurz(benutzer.Name, Auftragsregeln.NameMaxLaenge)!;

    private IKundenAuskunft? Kunden => dienste.GetService<IKundenAuskunft>();

    public async Task<AuftragEintrag?> LadeAsync(string nummer, bool lesend, CancellationToken ct)
    {
        IQueryable<AuftragEintrag> abfrage = db.Auftraege.Include(a => a.Positionen).Include(a => a.Einteilungen).Include(a => a.Bestaetigungen).Include(a => a.Abweichungen).Include(a => a.Klaerungspunkte)
            .Include(a => a.Antraege).Include(a => a.Lieferungen).Include(a => a.Pruefzeilen).AsSplitQuery();
        if (await (lesend ? abfrage.AsNoTracking() : abfrage).FirstOrDefaultAsync(a => a.Nummer == nummer, ct) is not { } a)
        {
            return null;
        }
        await BegrenzenAsync([a], ct);
        return a;
    }

    /// <summary>Erfasste Aufträge mit allem, was ihre Klärungspunkte bestimmt; nur lesend.</summary>
    public async Task<IReadOnlyList<AuftragEintrag>> ErfassteAsync(IReadOnlyCollection<string>? nummern, CancellationToken ct)
    {
        var abfrage = db.Auftraege.AsNoTracking().Include(a => a.Positionen).Include(a => a.Einteilungen).Include(a => a.Abweichungen).Include(a => a.Klaerungspunkte).AsSplitQuery().Where(a => a.Status == Auftragsstatus.Erfasst);
        var l = await (nummern is null ? abfrage : abfrage.Where(a => nummern.Contains(a.Nummer))).OrderBy(a => a.Nummer).ToListAsync(ct);
        await BegrenzenAsync(l, ct);
        return l;
    }

    /// <summary>Die Freigabegrenzen von heute gelten auch für Aufträge, die vorher erfasst sind; was erteilt ist, bleibt erteilt.</summary>
    private async Task BegrenzenAsync(IEnumerable<AuftragEintrag> auftraege, CancellationToken ct)
    {
        var grenzen = (await termine.EinstellungAsync(ct)).Grenzen;
        foreach (var a in auftraege)
        {
            a.Grenzen = grenzen;
            if (a.Status == Auftragsstatus.Erfasst)
            {
                a.Freigabepflichtig = a.Freigabegruende.Count > 0 && a.FreigabeVon is null;
            }
        }
    }

    public Task<KundeInfo?> KundeAsync(string partner, CancellationToken ct) => Kunden is { } kunden ? kunden.LesenAsync(partner, ct) : Task.FromResult<KundeInfo?>(null);

    // ---- Anlegen ----

    public async Task<AuftragEintrag> NeuAsync(DateOnly eingang, DateOnly bestelldatum, CancellationToken ct)
    {
        var jetzt = DateTimeOffset.UtcNow;
        var a = new AuftragEintrag
        {
            Id = Guid.CreateVersion7(),
            Status = Auftragsstatus.Erfasst,
            Eingang = eingang,
            Zuschlagstag = eingang,
            Bestelldatum = bestelldatum,
            BetreuerId = benutzer.Id,
            Betreuer = await PersonennameAsync(ct),
            ErstelltVon = Benutzername,
            ErstelltAm = jetzt,
            GeaendertAm = jetzt,
            Version = 1,
            Grenzen = (await termine.EinstellungAsync(ct)).Grenzen,
        };
        await KontaktAsync(a, ct);
        return a;
    }

    /// <summary>Abbild des Kunden: Anschriften, Ansprechpartner, Bedingungen und Steuerfall.</summary>
    public static void Kundendaten(AuftragEintrag a, KundeInfo k)
    {
        // Der Kundenstamm kennt nur „Vorgabe für Angebot“; dieselbe Person bekommt die Auftragsbestätigung.
        var person = k.Ansprechpartner.FirstOrDefault(p => p.VorgabeAngebot) ?? (k.Ansprechpartner is [var einziger] ? einziger : null);
        (a.Partner, a.Kunde) = (k.Nummer, Auftragsregeln.Kurz(k.Kurzname, Auftragsregeln.NameMaxLaenge)!);
        (a.Sprache, a.Waehrung, a.Steuerfall) = (k.Sprache == "de" ? "de" : "en", k.Waehrung, k.Steuerfall);
        (a.Ansprechpartner, a.AnsprechpartnerEMail) = (Auftragsregeln.Kurz(person?.Name, Auftragsregeln.NameMaxLaenge), Auftragsregeln.Kurz(person?.EMail, Auftragsregeln.EmpfaengerMaxLaenge));
        var (zahlung, lieferung) = Bedingungen(k);
        a.Zahlungsbedingung = a.Zahlungsvorgabe = a.Englisch ? zahlung.En ?? zahlung.De : zahlung.De;
        a.Lieferbedingung = a.Lieferungsvorgabe = a.Englisch ? lieferung.En ?? lieferung.De : lieferung.De;
        a.Rechnungsanschrift = Anschrift(k, k.Rechnungsadresse);
        a.Lieferanschrift = Lieferanschrift(k);
    }

    private static string? Lieferanschrift(KundeInfo k) => Anschrift(k, k.Lieferadresse) is { Length: > 0 } l && l != Anschrift(k, k.Rechnungsadresse) ? l : null;

    private static ((string? De, string? En) Zahlung, (string? De, string? En) Lieferung) Bedingungen(KundeInfo k)
    {
        static string? T(string? text) => Auftragsregeln.Kurz(Auftragsregeln.Leer(text), Auftragsregeln.BedingungMaxLaenge);
        return ((T(k.Zahlungsbedingung?.Belegtext ?? k.Zahlungsbedingung?.Bezeichnung), T(k.Zahlungsbedingung?.BelegtextEn)), (T(k.Lieferbedingung?.Belegtext ?? k.Lieferbedingung?.Bezeichnung), T(k.Lieferbedingung?.BelegtextEn)));
    }

    /// <summary>Bedingungen, die auf dem englischen Beleg wörtlich deutsch aus dem Kundenstamm stehen. Ein von Hand geschriebener Text gilt als übersetzt.</summary>
    public async Task<IReadOnlyList<string>> DeutscheBedingungenAsync(AuftragEintrag a, CancellationToken ct)
    {
        if (!a.Englisch || await KundeAsync(a.Partner, ct) is not { } k)
        {
            return [];
        }
        var (zahlung, lieferung) = Bedingungen(k);
        static bool Deutsch(string? text, (string? De, string? En) b) => text is not null && text == b.De && text != b.En;
        return [.. new[] { Deutsch(a.Zahlungsbedingung, zahlung) ? "Zahlungsbedingung" : null, Deutsch(a.Lieferbedingung, lieferung) ? "Lieferbedingung" : null }.OfType<string>()];
    }

    /// <summary>Leer, solange Straße und Ort fehlen, damit kein halber Empfänger im Beleg steht.</summary>
    private static string Anschrift(KundeInfo k, AdresseInfo? r)
    {
        if (r is null || string.IsNullOrWhiteSpace(r.Ort))
        {
            return "";
        }
        var name = Auftragsregeln.Leer(r.Empfaenger);
        IEnumerable<string?> zeilen = [name ?? k.Name, name is null ? k.Name2 : null, r.Strasse, r.Zusatz, $"{r.Plz} {r.Ort}".Trim(), r.Land == "DE" ? null : Landname(r.Land)];
        return string.Join('\n', zeilen.Select(z => Auftragsregeln.Kurz(Auftragsregeln.Leer(z), Auftragsregeln.AnschriftZeileMaxLaenge)).OfType<string>());
    }

    private static string Landname(string kennung)
    {
        try
        {
            return new RegionInfo(kennung).EnglishName.ToUpperInvariant();
        }
        catch (ArgumentException)
        {
            return kennung;
        }
    }

    /// <summary>Kopf und Positionen aus dem angenommenen Angebot. Menge und Preis kommen fertig aus der Annahme und werden nicht noch einmal gerechnet.</summary>
    public async Task AusAngebotAsync(AuftragEintrag a, Angebotsauskunft q, KundeInfo k, CancellationToken ct)
    {
        Kundendaten(a, k);
        (a.Angebot, a.Angebotsversion, a.AngebotId, a.Angebotsbestellung, a.Zuschlagstag) = (q.Nummer, q.Version, q.Id, q.Bestellung, q.Angebotsdatum);
        // Was der Kunde im Angebot gelesen und angenommen hat, geht dem heutigen Stamm vor.
        (a.Sprache, a.Waehrung, a.Steuerfall) = (q.Sprache, q.Waehrung, q.Steuerfall ?? a.Steuerfall);
        a.Rechnungsanschrift = q.Anschrift.Length > 0 ? q.Anschrift : a.Rechnungsanschrift;
        (a.Ansprechpartner, a.AnsprechpartnerEMail) = (q.Ansprechpartner ?? a.Ansprechpartner, q.Ansprechpartner is null ? a.AnsprechpartnerEMail : q.AnsprechpartnerEMail);
        a.Zahlungsbedingung = a.Zahlungsvorgabe = q.Zahlungsbedingung ?? a.Zahlungsbedingung;
        a.Lieferbedingung = a.Lieferungsvorgabe = q.Lieferbedingung ?? a.Lieferbedingung;
        (a.Bestellart, a.Bestellnummer, a.Bestellschluessel, a.Besteller) = (q.Telefonisch ? Bestellart.Telefonisch : Bestellart.Schriftlich, q.Bestellnummer, Auftragsregeln.Bestellschluessel(q.Bestellnummer), q.Besteller);
        (a.Bestelldokument, a.Bestelldokumentversion) = (q.Dokument, q.Dokumentversion);
        var artikel = await ArtikelAsync(q.Positionen.Select(p => p.Annahme.Artikel), ct);
        Dictionary<int, Guid> neu = [];
        foreach (var q0 in q.Positionen)
        {
            var x = q0.Annahme;
            var p = new PositionEintrag
            {
                Id = Guid.CreateVersion7(),
                AuftragId = a.Id,
                Nummer = Auftragsregeln.NaechsteNummer(a.Positionen.Select(y => y.Nummer)),
                Art = q0.Art switch
                {
                    Angebotsteilart.Fertigteil => Auftragspositionsart.Fertigteil,
                    Angebotsteilart.Einmalkosten => Auftragspositionsart.Einmalkosten,
                    Angebotsteilart.Zuschnitt => Auftragspositionsart.Zuschnitt,
                    Angebotsteilart.Artikel => Artikelart(x.Artikel is { } nr ? artikel.GetValueOrDefault(nr) : null),
                    _ => Auftragspositionsart.Frei,
                },
                Angebotsposition = x.Position,
                Artikel = x.Artikel,
                ArtikelIndex = x.Index,
                Zeichnungsnummer = q0.Zeichnungsnummer,
                KundenSachnummer = q0.KundenSachnummer,
                Bezeichnung = x.Bezeichnung,
                BezeichnungEn = q0.BezeichnungEn,
                Text = q0.Text,
                Menge = x.Menge,
                Einheit = x.Einheit,
                Preis = x.Preis,
                Wert = x.Wert,
                Preisquelle = Auftragspreisquelle.Angebot,
                Werkstoff = q0.Werkstoff,
                Oberflaeche = q0.Oberflaeche,
                GewichtKg = q0.GewichtKg,
                LieferzeitAt = x.LieferzeitAt,
                Beistellung = q0.Beistellung,
                EigentumKunde = q0.EigentumKunde,
                Zuschnitt = q0.Zuschnitt is { } z ? Auftragsjson.Schreibe(new Zuschnittdaten(z.Werkstoff, z.Sorte, z.Farbe, z.Rezyklat, z.Oberflaeche, z.LaengeMm, z.BreiteMm, z.StaerkeMm, z.AusgangsdickeMm, z.DickentoleranzMm,
                    z.DickentoleranzMinusMm, z.MasstoleranzMm, z.Kante)) : null,
            };
            Annahmepreis(p, q, q0);
            neu[x.Position] = p.Id;
            p.BezugId = q0.ZuPosition is { } zu && neu.TryGetValue(zu, out var bezug) ? bezug : null;
            a.Positionen.Add(p);
            Einteilen(a, p, null);
        }
        await LieferzeitAusLetztemAsync(a.Positionen, ct);
        await ZeugnisVorgabeAsync(a, a.Positionen, ct);
        await FertigrechnenAsync(a, ct);
    }

    /// <summary>Der angenommene Preis samt Herkunft als gefundener Preis der Position.</summary>
    private static void Annahmepreis(PositionEintrag p, Angebotsauskunft q, Angebotsposition q0)
    {
        var x = q0.Annahme;
        (p.Fundpreis, p.Preiseinheit, p.Kalkulation, p.Kalkulationsversion) = (x.Preis, x.Preiseinheit, x.Kalkulation, x.Kalkulationsversion);
        p.Preisstand = new Preisstand(Auftragspreise.AusAnnahme, q.Angebotsdatum, $"Angebot {q.Nummer}/{q.Version}, Position {x.Position}", null, Ware(q0), x.Hinweis is { } h ? [h] : [], Angebot: $"{q.Nummer}/{q.Version}", Mengenhinweis: x.Mengenhinweis, VorNachlass: q0.VorNachlass,
            OhneArtikel: (q0.Art == Angebotsteilart.Fertigteil || (q0.Art is not (Angebotsteilart.Artikel or Angebotsteilart.Zuschnitt or Angebotsteilart.Einmalkosten) && q0.Zeichnungsnummer is not null)) && x.Artikel is null).AlsJson();
    }

    private static Preise.Contracts.Belegposition? Ware(Angebotsposition p) => p.Ware is not { } w ? null
        : new(p.Annahme.Position, p.Annahme.Wert, w.GewichtKg, w.Werkstoff is { } werkstoff ? new(werkstoff, w.Sorte, w.Form ?? "Platte", w.Farbe, w.Oberflaeche, w.DickeMm) : null, w.Zuschnitte, w.Gehobelt);

    private static Auftragspositionsart Artikelart(ArtikelInfo? artikel) => artikel is { Zeichnungsteil: true } ? Auftragspositionsart.Fertigteil : Auftragspositionsart.Artikel;

    public async Task<Dictionary<string, ArtikelInfo>> ArtikelAsync(IEnumerable<string?> nummern, CancellationToken ct)
    {
        if (nummern.OfType<string>().Distinct().ToList() is not { Count: > 0 } l || dienste.GetService<IArtikelAuskunft>() is not { } stamm)
        {
            return [];
        }
        var artikel = (await stamm.LesenAsync(l, ct)).ToDictionary(x => x.Nummer, StringComparer.Ordinal);
        await WerkstoffnamenAsync(artikel.Values, ct);
        return artikel;
    }

    /// <summary>Ohne Angabe gilt die Lieferzeit des letzten Auftrags über denselben Artikel; sie steht dann sichtbar im Feld.</summary>
    private async Task LieferzeitAusLetztemAsync(IEnumerable<PositionEintrag> neue, CancellationToken ct)
    {
        foreach (var p in neue.Where(p => p is { LieferzeitAt: null, Artikel: not null, Art: Auftragspositionsart.Fertigteil or Auftragspositionsart.Artikel }))
        {
            p.LieferzeitAt = await db.Auftraege.AsNoTracking().SelectMany(a => a.Positionen, (a, x) => new { a.Nummer, x.Artikel, x.LieferzeitAt }).Where(x => x.Artikel == p.Artikel && x.LieferzeitAt != null)
                .OrderByDescending(x => x.Nummer).Select(x => x.LieferzeitAt).FirstOrDefaultAsync(ct);
        }
    }

    /// <summary>Zeugnis laut Vorgabe des Kunden; an der Position lässt es sich ändern.</summary>
    private async Task ZeugnisVorgabeAsync(AuftragEintrag a, IEnumerable<PositionEintrag> neue, CancellationToken ct)
    {
        if (Kunden is not { } kunden)
        {
            return;
        }
        foreach (var p in neue.Where(p => p.Zeugnis is null && Auftragsregeln.Liefert(p.Art)))
        {
            p.Zeugnis = Auftragsregeln.Kurz((await kunden.VorgabenAsync(new(a.Partner, Artikel: p.Artikel), ct)).FirstOrDefault(v => v.Art == Vorgabeart.Zeugnis)?.WertText, Auftragsregeln.AngabeMaxLaenge);
        }
    }

    // ---- Eingaben ----

    /// <summary>Übernimmt die Eingabe und rechnet. Bei Fehlern bleibt der Eintrag unbrauchbar und darf nicht gesichert werden.</summary>
    /// <returns>Feldfehler und ob jemand ohne Preisrecht einen Preis geändert hat.</returns>
    public async Task<(Dictionary<string, string> Fehler, bool PreisOhneRecht)> UebernehmenAsync(AuftragEintrag a, AuftragEingabe e, bool neu, bool nurRechnen, CancellationToken ct)
    {
        var fehler = new Dictionary<string, string>();
        Bestellung(a, e, neu, nurRechnen, fehler);
        Rahmenangaben(a, e, neu, fehler);
        var preisgeaendert = await KopfAsync(a, e, neu, fehler, ct);
        preisgeaendert |= await PositionenAsync(a, e.Positionen ?? [], nurRechnen, fehler, ct);
        if (!nurRechnen && Altangebot(a) is { } angebot && a.Eingangsgrund is null)
        {
            fehler["eingangsgrund"] = $"{angebot} Bitte angeben, warum die Bestellung schon am {Auftragsregeln.Tag(a.Eingang)} da war.";
        }
        Preisbearbeitung(a, preisgeaendert);
        if (fehler.Count == 0)
        {
            await FertigrechnenAsync(a, ct);
        }
        return (fehler, preisgeaendert && !await rechte.HatAsync(AuftragBerechtigungen.PreisAendern, ct));
    }

    /// <summary>Ein Angebot, das am Tag des Erfassens abgelaufen war und nur gilt, weil der Eingang davor liegt; null = keines.</summary>
    public static string? Altangebot(AuftragEintrag a) => a.Geordnet.Select(Altangebot).FirstOrDefault(t => t is not null);

    public static string? Altangebot(PositionEintrag p) => Preisstand.Aus(p.Preisstand) is { AbgelaufenAm: { } bis } s ? $"Position {p.Nummer}: Angebot {s.Angebot} galt nur bis {Auftragsregeln.Tag(bis)}." : null;

    private static string? Text(Dictionary<string, string> fehler, string feld, string? wert, int max)
    {
        var t = Auftragsregeln.Leer(wert?.ReplaceLineEndings("\n"));
        if (t?.Length > max)
        {
            fehler[feld] = $"Höchstens {max} Zeichen.";
        }
        return t;
    }

    /// <param name="nurRechnen">Am Telefon steht der Preis fest, bevor Bestellnummer, Name oder der Grund für einen Preis von Hand genannt sind; sie fehlen erst beim Sichern.</param>
    private static void Bestellung(AuftragEintrag a, AuftragEingabe e, bool neu, bool nurRechnen, Dictionary<string, string> fehler)
    {
        var heute = Heute();
        var eingang = e.Eingang ?? (a.Eingang == default ? heute : a.Eingang);
        var datum = e.Bestelldatum ?? eingang;
        if (eingang > heute)
        {
            fehler["eingang"] = "Der Bestelleingang liegt in der Zukunft.";
        }
        if (datum > eingang)
        {
            fehler["bestelldatum"] = "Das Bestelldatum liegt nach dem Eingang.";
        }
        (a.Eingang, a.Bestelldatum) = (eingang, datum);
        if (a.Angebot is null && a.Art != Auftragsart.Abruf)
        {
            a.Zuschlagstag = eingang;
        }
        a.Bestellart = e.Bestellart;
        // Ein neuer Abruf bringt die Bestellnummer seines Rahmens mit.
        a.Bestellnummer = Text(fehler, "bestellnummer", e.Bestellnummer, Auftragsregeln.ReferenzMaxLaenge) ?? (neu && a.Art == Auftragsart.Abruf ? a.Bestellnummer : null);
        a.Bestellschluessel = Auftragsregeln.Bestellschluessel(a.Bestellnummer);
        a.Besteller = Text(fehler, "besteller", e.Besteller, Auftragsregeln.NameMaxLaenge) ?? (e.Besteller is null ? a.Besteller : null);
        a.Doppelgrund = Text(fehler, "doppelgrund", e.Doppelgrund, Auftragsregeln.GrundMaxLaenge);
        a.Eingangsgrund = Text(fehler, "eingangsgrund", e.Eingangsgrund, Auftragsregeln.GrundMaxLaenge);
        if (!Enum.IsDefined(e.Bestellart))
        {
            fehler["bestellart"] = "Bitte aus der Liste wählen.";
        }
        if (!nurRechnen && e.Bestellart == Bestellart.Telefonisch && a.Besteller is null)
        {
            fehler["besteller"] = "Bei einer Bestellung am Telefon bitte den Namen des Bestellers angeben.";
        }
        if (!nurRechnen && e.Bestellart == Bestellart.Schriftlich && a.Bestellschluessel is null)
        {
            fehler["bestellnummer"] = "Die Bestellnummer des Kunden fehlt. Ohne Nummer bitte „am Telefon“ wählen.";
        }
    }

    /// <returns>true, wenn sich die Zahlungs- oder Lieferbedingung geändert hat.</returns>
    private async Task<bool> KopfAsync(AuftragEintrag a, AuftragEingabe e, bool neu, Dictionary<string, string> fehler, CancellationToken ct)
    {
        string? Anschrift(string feld, string wert)
        {
            var zeilen = wert.ReplaceLineEndings("\n").Split('\n').Select(z => z.Trim()).Where(z => z.Length > 0).ToList();
            if (zeilen.Count > Auftragsregeln.AnschriftZeilenMax || zeilen.Exists(z => z.Length > Auftragsregeln.AnschriftZeileMaxLaenge))
            {
                fehler[feld] = $"Höchstens {Auftragsregeln.AnschriftZeilenMax} Zeilen mit je {Auftragsregeln.AnschriftZeileMaxLaenge} Zeichen.";
            }
            return Auftragsregeln.Leer(string.Join('\n', zeilen));
        }
        // Beim Anlegen heißt null „wie im Kundenstamm“, danach „leer“.
        if (e.Rechnungsanschrift is not null || !neu)
        {
            a.Rechnungsanschrift = Anschrift("rechnungsanschrift", e.Rechnungsanschrift ?? "") ?? "";
        }
        if (e.Lieferanschrift is not null || !neu)
        {
            a.Lieferanschrift = Anschrift("lieferanschrift", e.Lieferanschrift ?? "") is { } l && l != a.Rechnungsanschrift ? l : null;
        }
        // Wer ein Feld nicht sieht, schickt es leer zurück; das ist keine Änderung.
        if ((e.Ansprechpartner is not null || !neu) && await rechte.HatAsync(PartnerFeldrechte.AnsprechpartnerSehen, ct))
        {
            a.Ansprechpartner = Text(fehler, "ansprechpartner", e.Ansprechpartner, Auftragsregeln.NameMaxLaenge);
            a.AnsprechpartnerEMail = Text(fehler, "ansprechpartnerEMail", e.AnsprechpartnerEMail, Auftragsregeln.EmpfaengerMaxLaenge);
        }
        var (zahlung, lieferung) = (a.Zahlungsbedingung, a.Lieferbedingung);
        if (e.Lieferbedingung is not null || !neu)
        {
            a.Lieferbedingung = Text(fehler, "lieferbedingung", e.Lieferbedingung, Auftragsregeln.BedingungMaxLaenge);
        }
        if (e.Zahlungsbedingung is not null || !neu)
        {
            a.Zahlungsbedingung = Text(fehler, "zahlungsbedingung", e.Zahlungsbedingung, Auftragsregeln.BedingungMaxLaenge);
        }
        (a.KopftextEigen, a.FusstextEigen) = (e.Kopftext is not null, e.Fusstext is not null);
        a.Kopftext = a.KopftextEigen ? Text(fehler, "kopftext", e.Kopftext, Auftragsregeln.BelegtextMaxLaenge) : null;
        a.Fusstext = a.FusstextEigen ? Text(fehler, "fusstext", e.Fusstext, Auftragsregeln.BelegtextMaxLaenge) : null;
        return zahlung != a.Zahlungsbedingung || lieferung != a.Lieferbedingung;
    }

    private async Task<bool> PositionenAsync(AuftragEintrag a, IReadOnlyList<PositionEingabe> eingaben, bool nurRechnen, Dictionary<string, string> fehler, CancellationToken ct)
    {
        if (eingaben.Count > Auftragsregeln.PositionenMax)
        {
            fehler["positionen"] = $"Höchstens {Auftragsregeln.PositionenMax} Positionen.";
            return false;
        }
        var alt = a.Positionen.ToDictionary(p => p.Id);
        var einheiten = (await EinheitenAsync(ct)).ToDictionary(e => e.Kennung, e => e.Text, StringComparer.Ordinal);
        var artikel = await ArtikelAsync(eingaben.Select(e => Auftragsregeln.Leer(e.Artikel)), ct);
        List<PositionEintrag> neue = [];
        List<(PositionEintrag Position, PositionEingabe Eingabe, string Feld)> alle = [];
        for (var i = 0; i < eingaben.Count; i++)
        {
            var (e, feld) = (eingaben[i], $"positionen[{i}]");
            var p = e.Id is { } id && alt.Remove(id, out var satz) ? satz : Abrufware(a, e, alt);
            if (p is null)
            {
                if (a.Art == Auftragsart.Abruf && e.Art is { } ware && Auftragsregeln.Liefert(ware))
                {
                    fehler[$"{feld}.art"] = "Ein Abruf hat genau eine Ware aus dem Rahmen. Weitere Ware bitte als eigenen Abruf oder Auftrag anlegen.";
                    continue;
                }
                if (e.Art is not { } art || !Enum.IsDefined(art))
                {
                    fehler[$"{feld}.art"] = "Bitte die Art der Position wählen.";
                    continue;
                }
                p = new PositionEintrag { Id = Guid.CreateVersion7(), AuftragId = a.Id, Art = art, Nummer = Auftragsregeln.NaechsteNummer(a.Positionen.Select(x => x.Nummer)), LieferzeitAt = e.LieferzeitAt };
                neue.Add(p);
                a.Positionen.Add(p);
            }
            if (AusRahmen(a, p))
            {
                Abrufangaben(p, e, nurRechnen, feld, fehler);
                alle.Add((p, e, feld));
                continue;
            }
            if (p.Angebotsposition is not null)
            {
                Zuordnen(a, p, e, nurRechnen, feld, artikel, fehler);
            }
            else
            {
                Ware(a, p, e, nurRechnen, feld, artikel, einheiten, fehler);
                await ToleranzAsync(p, artikel, feld, fehler, ct);
            }
            Angaben(p, e, neue.Contains(p), feld, fehler);
            Mindestabruf(a, p, e, feld, fehler);
            alle.Add((p, e, feld));
        }
        if (a.Art == Auftragsart.Abruf && a.Ware() is { } fehlt && alt.Remove(fehlt.Id) && !nurRechnen)
        {
            fehler["positionen"] = "Die Menge fehlt.";
        }
        List<Entfalleneskosten> entfallen = [];
        foreach (var weg in alt.Values)
        {
            if (weg is { Art: Auftragspositionsart.Einmalkosten, Angebotsposition: not null, Fundpreis: { } angeboten })
            {
                entfallen.Add(new(weg.Nummer, weg.Bezeichnung, Kernel.Mengen.Geldrundung.Positionswert(angeboten, weg.Menge, weg.Preiseinheit)));
            }
            a.Positionen.Remove(weg);
            foreach (var t in a.Einteilungen.Where(t => t.PositionId == weg.Id).ToList())
            {
                a.Einteilungen.Remove(t);
            }
            foreach (var p in a.Positionen.Where(p => p.BezugId == weg.Id))
            {
                p.BezugId = null;
            }
        }
        if (entfallen.Count > 0)
        {
            a.Entfallen = Auftragsjson.Schreibe<IReadOnlyList<Entfalleneskosten>>([.. a.Entfalleneliste, .. entfallen]);
        }
        if (fehler.Count > 0)
        {
            return false;
        }
        await ZeugnisVorgabeAsync(a, neue, ct);
        var geaendert = entfallen.Count > 0;
        foreach (var (p, e, feld) in alle)
        {
            geaendert |= await PreisAsync(a, p, e, nurRechnen, feld, fehler, ct);
            Einteilen(a, p, e.Wunschtermin, teile: e.Einteilungen, fehler: fehler, feld: feld);
            Klaerungverwerfen(a, p);
            if (a.Zu(p).Any(t => t.Wunschtermin < a.Bestelldatum))
            {
                fehler[$"{feld}.wunschtermin"] = "Der Wunschtermin liegt vor der Bestellung.";
            }
        }
        // Erst nach dem Preis: Die Lieferzeit des Angebots geht vor.
        await LieferzeitAusLetztemAsync(neue, ct);
        return geaendert;
    }

    /// <summary>Artikel aus der Eingabe zuordnen (<see cref="Zuordnen(AuftragEintrag, PositionEintrag, ArtikelInfo, string?, bool)"/>).</summary>
    private void Zuordnen(AuftragEintrag a, PositionEintrag p, PositionEingabe e, bool nurRechnen, string feld, Dictionary<string, ArtikelInfo> artikel, Dictionary<string, string> fehler)
    {
        if (!Auftragspreise.TeilOhneArtikel(p) || Auftragsregeln.Leer(e.Artikel) is not { } nummer)
        {
            return;
        }
        if (artikel.GetValueOrDefault(nummer) is not { Zeichnungsteil: true } info)
        {
            fehler[$"{feld}.artikel"] = $"{nummer} ist kein Artikel mit Zeichnung.";
            return;
        }
        var grund = Text(fehler, $"{feld}.artikelgrund", e.Artikelgrund, Auftragsregeln.GrundMaxLaenge) ?? (p.Artikel == info.Nummer ? p.Artikelgrund : null);
        if (p.Artikel == info.Nummer && grund == p.Artikelgrund)
        {
            return;
        }
        if (Zuordnen(a, p, info, grund, nurRechnen) is { } falsch)
        {
            fehler[$"{feld}.{falsch.Feld}"] = falsch.Text;
        }
    }

    /// <summary>Was bestellt ist: Artikel mit Index, Maße, Menge. Steht bei Positionen aus dem Angebot fest.</summary>
    private void Ware(AuftragEintrag a, PositionEintrag p, PositionEingabe e, bool nurRechnen, string feld, Dictionary<string, ArtikelInfo> artikel, Dictionary<string, string> einheiten, Dictionary<string, string> fehler)
    {
        if (p.Art == Auftragspositionsart.Text)
        {
            return;
        }
        var nummer = Auftragsregeln.Leer(e.Artikel);
        var info = nummer is null ? null : artikel.GetValueOrDefault(nummer);
        var einheit = Auftragsregeln.Leer(e.Einheit)?.ToUpperInvariant() ?? "STK";
        if (Auftragspreise.HatFundpreis(p))
        {
            if (nummer is not null && info is null)
            {
                fehler[$"{feld}.artikel"] = $"Den Artikel {nummer} gibt es nicht.";
                return;
            }
            if (p.Art != Auftragspositionsart.Zuschnitt)
            {
                if (info is null)
                {
                    fehler[$"{feld}.artikel"] = "Bitte den Artikel wählen.";
                    return;
                }
                if (p.Artikel != info.Nummer)
                {
                    // Ein anderer Artikel bringt Namen, Zeichnung und Index mit.
                    (p.Bezeichnung, p.BezeichnungEn, p.Zeichnungsnummer, p.KundenSachnummer) = (Auftragsregeln.Kurz(info.Bezeichnung, Auftragsregeln.BezeichnungMaxLaenge)!, null, info.Zeichnungsnummer, null);
                    (p.ArtikelIndex, p.Artikelgrund) = (null, null);
                }
                (p.Artikel, p.Art) = (info.Nummer, Artikelart(info));
                var index = Auftragsregeln.Leer(e.Index) ?? p.ArtikelIndex ?? info.AktuellerIndex ?? (info.Indizes is [var einziger] ? einziger.Index : null);
                p.ArtikelIndex = info.Indizes?.FirstOrDefault(i => string.Equals(i.Index, index, StringComparison.OrdinalIgnoreCase))?.Index ?? index;
                if (p.ArtikelIndex?.Length > Auftragsregeln.SchluesselMaxLaenge)
                {
                    fehler[$"{feld}.index"] = $"Höchstens {Auftragsregeln.SchluesselMaxLaenge} Zeichen.";
                }
                p.Zuschnitt = (e.DickentoleranzMm ?? e.DickentoleranzMinusMm) is null ? null : Auftragsjson.Schreibe(new Zuschnittdaten(DickentoleranzMm: e.DickentoleranzMm, DickentoleranzMinusMm: e.DickentoleranzMinusMm));
            }
            else
            {
                einheit = "STK";
                p.Artikel = nummer;
                p.Zuschnitt = Auftragsjson.Schreibe(Zuschnitt(e, nummer, feld, fehler));
            }
        }
        else
        {
            einheit = p.Art == Auftragspositionsart.Einmalkosten ? "STK" : einheit;
            p.Zeichnungsnummer = Text(fehler, $"{feld}.zeichnungsnummer", e.Zeichnungsnummer, Auftragsregeln.SchluesselMaxLaenge);
            p.ArtikelIndex = Text(fehler, $"{feld}.index", e.Index, Auftragsregeln.SchluesselMaxLaenge);
            Zuordnen(a, p, e, nurRechnen, feld, artikel, fehler);
        }
        var menge = p.Art == Auftragspositionsart.Einmalkosten ? 1m : e.Menge;
        if (!einheiten.ContainsKey(einheit))
        {
            fehler[$"{feld}.einheit"] = "Diese Einheit gibt es nicht.";
        }
        else if (Auftragsregeln.Mengenfehler(menge, einheit) is { } meldung)
        {
            fehler[$"{feld}.menge"] = meldung;
        }
        else
        {
            (p.Menge, p.Einheit) = (menge!.Value, einheit);
        }
    }

    private static Zuschnittdaten Zuschnitt(PositionEingabe e, string? platte, string feld, Dictionary<string, string> fehler)
    {
        decimal? Mass(string name, decimal? wert, string? fehlt = null, bool nullErlaubt = false)
        {
            if (wert is null && fehlt is not null)
            {
                fehler[$"{feld}.{name}"] = fehlt;
            }
            else if (wert is < 0 or > Auftragsregeln.MassMax || (wert == 0 && !nullErlaubt) || (wert is { } w && decimal.Round(w, 3) != w))
            {
                fehler[$"{feld}.{name}"] = "Millimeter größer als 0, höchstens drei Nachkommastellen.";
            }
            return wert == 0 ? null : wert;
        }
        string? Schluessel(string name, string? wert, params string[] erlaubt)
        {
            var t = Auftragsregeln.Leer(wert);
            if (t is not null && (erlaubt.Length > 0 ? !erlaubt.Contains(t) : t.Length > Auftragsregeln.SchluesselMaxLaenge))
            {
                fehler[$"{feld}.{name}"] = "Bitte aus der Liste wählen.";
            }
            return t;
        }
        var z = new Zuschnittdaten(Schluessel("werkstoff", e.Werkstoff), Schluessel("sorte", e.Sorte), Schluessel("farbe", e.Farbe), Schluessel("rezyklat", e.Rezyklat, "Neuware", "Rezyklat"), Schluessel("oberflaeche", e.Oberflaeche, "Gehobelt", "Pressblank"),
            Mass("laengeMm", e.LaengeMm, "Die Länge fehlt."), Mass("breiteMm", e.BreiteMm, "Die Breite fehlt."), Mass("staerkeMm", e.StaerkeMm), Mass("ausgangsdickeMm", e.AusgangsdickeMm), e.DickentoleranzMm, e.DickentoleranzMinusMm,
            Mass("masstoleranzMm", e.MasstoleranzMm, nullErlaubt: true), Schluessel("kante", e.Kante, "Saegerau", "Gefast", "Gehobelt"));
        if (z.Werkstoff is null && platte is null)
        {
            fehler[$"{feld}.werkstoff"] = "Der Werkstoff fehlt.";
        }
        if (z is { Werkstoff: not null, StaerkeMm: null, AusgangsdickeMm: null })
        {
            fehler[$"{feld}.staerkeMm"] = "Die Dicke fehlt.";
        }
        return z;
    }

    /// <summary>Dickentoleranz am Zuschnitt oder an einer ganzen Platte: sinnvoll und herstellbar.</summary>
    private async Task ToleranzAsync(PositionEintrag p, Dictionary<string, ArtikelInfo> artikel, string feld, Dictionary<string, string> fehler, CancellationToken ct)
    {
        if (Auftragsjson.Lies<Zuschnittdaten>(p.Zuschnitt) is not { } z || z.Toleranz() is not { } toleranz)
        {
            return;
        }
        var stamm = p.Artikel is { } nummer ? artikel.GetValueOrDefault(nummer) : null;
        if (p.Art != Auftragspositionsart.Zuschnitt && stamm?.Form != "Platte")
        {
            fehler[$"{feld}.dickentoleranzMm"] = "Eine Dickentoleranz gibt es nur bei Platten.";
            return;
        }
        var dicke = z.StaerkeMm ?? z.AusgangsdickeMm ?? stamm?.EndstaerkeMm ?? stamm?.NenndickeMm ?? Auftragsregeln.MassMax;
        if (new[] { toleranz.PlusMm, toleranz.MinusMm }.Any(t => t < 0 || t >= dicke || decimal.Round(t, 3) != t) || toleranz.PlusMm + toleranz.MinusMm == 0)
        {
            fehler[$"{feld}.dickentoleranzMm"] = "Die Dickentoleranz muss größer als 0 mm und kleiner als die Dicke sein.";
        }
        else if (dienste.GetService<IToleranzvorgaben>() is { } vorgaben && await vorgaben.NichtLieferbarAsync(toleranz, z.Oberflaeche ?? stamm?.Oberflaeche, ct) is { } meldung)
        {
            fehler[$"{feld}.dickentoleranzMm"] = meldung;
        }
    }

    private static void Angaben(PositionEintrag p, PositionEingabe e, bool neu, string feld, Dictionary<string, string> fehler)
    {
        string? T(string name, string? wert, int max) => Text(fehler, $"{feld}.{name}", wert, max);
        p.Bestellposition = T("bestellposition", e.Bestellposition, Auftragsregeln.BestellpositionMaxLaenge);
        p.Text = T("text", e.Text, Auftragsregeln.PositionstextMaxLaenge);
        if (p.Text?.Split('\n').Length > Auftragsregeln.PositionstextMaxZeilen)
        {
            fehler[$"{feld}.text"] = $"Höchstens {Auftragsregeln.PositionstextMaxZeilen} Zeilen.";
        }
        // Ein Artikel und ein Zuschnitt bringen ihren Namen mit.
        p.Bezeichnung = T("bezeichnung", e.Bezeichnung, Auftragsregeln.BezeichnungMaxLaenge) ?? (p.Art == Auftragspositionsart.Zuschnitt ? ZuschnittDe : Auftragspreise.HatFundpreis(p) ? p.Bezeichnung : "");
        if (p.Bezeichnung.Length == 0)
        {
            fehler.TryAdd($"{feld}.bezeichnung", "Die Bezeichnung fehlt.");
        }
        p.BezeichnungEn = T("bezeichnungEn", e.BezeichnungEn, Auftragsregeln.BezeichnungMaxLaenge) ?? (p is { Art: Auftragspositionsart.Zuschnitt, Bezeichnung: ZuschnittDe } ? ZuschnittEn : null);
        if (!Auftragsregeln.Liefert(p.Art))
        {
            return;
        }
        p.KundenSachnummer = T("kundenSachnummer", e.KundenSachnummer, Auftragsregeln.SchluesselMaxLaenge) ?? (neu ? p.KundenSachnummer : null);
        p.Zeugnis = T("zeugnis", e.Zeugnis, Auftragsregeln.AngabeMaxLaenge);
        if (p.Art is Auftragspositionsart.Fertigteil or Auftragspositionsart.Frei && p.Angebotsposition is null)
        {
            p.Werkstoff = T("werkstoff", e.Werkstoff, Auftragsregeln.AngabeMaxLaenge);
            p.Oberflaeche = T("oberflaeche", e.Oberflaeche, Auftragsregeln.AngabeMaxLaenge);
            if (e.GewichtKg is { } kg && (kg is <= 0 or > 100_000m || decimal.Round(kg, 6) != kg))
            {
                fehler[$"{feld}.gewichtKg"] = "Größer als 0, höchstens sechs Nachkommastellen.";
            }
            p.GewichtKg = e.GewichtKg;
        }
        p.Beistellung = e.Beistellung && p.Art is Auftragspositionsart.Fertigteil or Auftragspositionsart.Frei;
        if (!p.Beistellung)
        {
            p.Materialeingang = null;
        }
        if (e.LieferzeitAt is < 0 or > Auftragsregeln.LieferzeitMaxAt)
        {
            fehler[$"{feld}.lieferzeitAt"] = $"Zwischen 0 und {Auftragsregeln.LieferzeitMaxAt} Arbeitstagen.";
        }
        p.LieferzeitAt = e.LieferzeitAt;
    }

    /// <returns>true, wenn ein Mensch den Preis geändert hat.</returns>
    private async Task<bool> PreisAsync(AuftragEintrag a, PositionEintrag p, PositionEingabe e, bool nurRechnen, string feld, Dictionary<string, string> fehler, CancellationToken ct)
    {
        if (p.Art == Auftragspositionsart.Text)
        {
            return false;
        }
        if (AusRahmen(a, p))
        {
            await RahmenpreisAsync(a, p, ct);
            if (e.VonHand && e.Preis != p.Preis)
            {
                fehler[$"{feld}.preis"] = PreisAusRahmen;
            }
            return false;
        }
        var (vorher, vorherJe, vonHand) = (p.Preis, p.Preiseinheit, p.Preisquelle == Auftragspreisquelle.Hand);
        if (p.Angebotsposition is null && Auftragspreise.HatFundpreis(p))
        {
            await preise.HolenAsync(a, p, ct);
        }
        p.Preisquelle = Fundquelle(p);
        p.Preisgrund = Text(fehler, $"{feld}.preisgrund", e.Preisgrund, Auftragsregeln.GrundMaxLaenge);
        if (!e.VonHand || e.Preis is null || e.Preis == p.Fundpreis)
        {
            (p.Preis, p.Preisgrund) = (p.Fundpreis, null);
            p.Rechnen();
            return vonHand;
        }
        if (p.Fundpreis is null && e.Preiseinheit is { } je)
        {
            if (je is not (1 or 10 or 100 or 1000))
            {
                fehler[$"{feld}.preiseinheit"] = "Preise gelten je 1, 10, 100 oder 1.000.";
                return false;
            }
            p.Preiseinheit = je;
        }
        if (e.Preis is not (> 0m and <= Auftragsregeln.PreisMax) || decimal.Round(e.Preis.Value, 2) != e.Preis)
        {
            fehler[$"{feld}.preis"] = "Größer als 0, höchstens zwei Nachkommastellen.";
            return false;
        }
        if (!nurRechnen && p.Preisgrund is null && Auftragspreise.HatFundpreis(p))
        {
            fehler[$"{feld}.preisgrund"] = "Bitte angeben, warum der Preis von Hand gilt.";
        }
        (p.Preis, p.Preisquelle) = (e.Preis, Auftragspreisquelle.Hand);
        p.Rechnen();
        // Derselbe Betrag je 10 statt je 100 ist ein anderer Preis, derselbe Preis für ein anderes Teil auch.
        return !vonHand || vorher != p.Preis || vorherJe != p.Preiseinheit || (p.Art != Auftragspositionsart.Zuschnitt && Geaendert(p, nameof(p.Artikel)));
    }

    private bool Geaendert(PositionEintrag p, params string[] felder) =>
        db.Entry(p) is { State: not EntityState.Detached } satz && felder.Any(f => !Equals(satz.Property(f).OriginalValue, satz.Property(f).CurrentValue));

    /// <summary>
    /// Einteilungen vor der Bestätigung: im Regelfall eine über die ganze Menge, sonst je Teillieferung eine. Ändert sich, worauf eine Zusage beruht, gilt sie nicht mehr.
    /// </summary>
    /// <param name="gleichesTeil">Der Artikel hat nur eine neue Nummer; für den Termin ändert sich nichts.</param>
    /// <param name="teile">Eingabe je Teillieferung; null = die vorhandenen bleiben, eine geänderte Menge trifft die letzte.</param>
    private void Einteilen(AuftragEintrag a, PositionEintrag p, DateOnly? wunsch, bool gleichesTeil = false, IReadOnlyList<EinteilungEingabe>? teile = null, Dictionary<string, string>? fehler = null, string? feld = null)
    {
        var vorhanden = a.Zu(p).ToList();
        // Ein Rahmen hat keine Termine; die nennt jeder Abruf.
        if (!Auftragsregeln.Liefert(p.Art) || a.Art == Auftragsart.Rahmen)
        {
            vorhanden.ForEach(t => a.Einteilungen.Remove(t));
            return;
        }
        if (teile is { Count: > 1 } && Lieferregel.Einteilungsfehler(p.Menge, [.. teile.Select(t => t.Menge)], p.Einheit) is { } meldung)
        {
            fehler![$"{feld}.einteilungen"] = meldung;
            return;
        }
        List<(EinteilungEintrag? Satz, decimal Menge, DateOnly? Wunsch)> soll = teile switch
        {
            { Count: > 1 } => [.. teile.Select(t => (vorhanden.Find(v => v.Nummer == t.Nummer), t.Menge!.Value, t.Wunschtermin))],
            null when vorhanden.Count > 1 && p.Menge - vorhanden.SkipLast(1).Sum(t => t.Menge) is > 0 and var rest => [.. vorhanden.Select((t, i) => ((EinteilungEintrag?)t, i == vorhanden.Count - 1 ? rest : t.Menge, t.Wunschtermin))],
            _ => [(vorhanden.FirstOrDefault(), p.Menge, teile is [var einzige] ? einzige.Wunschtermin ?? wunsch : wunsch)],
        };
        foreach (var weg in vorhanden.Where(v => soll.TrueForAll(s => s.Satz != v)))
        {
            a.Einteilungen.Remove(weg);
        }
        var nummer = vorhanden.Select(v => v.Nummer).DefaultIfEmpty(0).Max();
        var anders = (!gleichesTeil && AnderesTeil(p)) || Geaendert(p, nameof(p.Beistellung));
        foreach (var (t, menge, tag) in soll)
        {
            if (t is null)
            {
                a.Einteilungen.Add(new() { Id = Guid.CreateVersion7(), AuftragId = a.Id, PositionId = p.Id, Positionsnummer = p.Nummer, Nummer = ++nummer, Menge = menge, Wunschtermin = tag });
                continue;
            }
            var hinfaellig = t.BestaetigterTermin is not null && (t.Menge < menge || anders);
            if (t.Menge == menge && t.Wunschtermin == tag && !hinfaellig)
            {
                continue;
            }
            (t.Menge, t.Wunschtermin) = (menge, tag);
            t.Version++;
            if (hinfaellig)
            {
                t.HinfaelligerTermin = t.BestaetigterTermin;
                Termindienst.Setzen(a, t, null, "Bestellung geändert", Benutzername);
            }
        }
    }

    /// <summary>Texte, Zuschläge, Summen und Status; der einzige Weg zur Summe.</summary>
    public async Task FertigrechnenAsync(AuftragEintrag a, CancellationToken ct)
    {
        await TexteAsync(a, ct);
        var einstellung = await termine.EinstellungAsync(ct);
        a.Steuersatz = einstellung.EndbetragAusweisen && a.Steuerfall == "Inland" ? einstellung.Steuersatz : null;
        await ErstmusterAsync(a, ct);
        await WerkstoffMerkenAsync(a, ct);
        await AuffrischenAsync(a, ct);
        await preise.ZuschlaegeAsync(a, ct);
        if (a.Art == Auftragsart.Abruf && await rahmen.LageAsync(a, ct) is { } lage)
        {
            Rahmendienst.Ueberziehen(a, lage, Benutzername);
        }
        // Wer sich den Preis selbst vereinbart hat, gibt ihn nicht auch noch frei.
        if (a.Preisfaelle.Any(p => p.Eigene is not null) && !a.Preisbearbeiter.Contains(a.ErstelltVon))
        {
            a.Preisbearbeiter = [.. a.Preisbearbeiter, a.ErstelltVon];
        }
        a.Summieren();
    }

    private async Task TexteAsync(AuftragEintrag a, CancellationToken ct)
    {
        if (a is { KopftextEigen: true, FusstextEigen: true } || dienste.GetService<IBelegtexte>() is not { } texte)
        {
            return;
        }
        async Task<string?> Vorgabe(Textplatz platz) => (await texte.PassendeAsync(Belegart.Auftragsbestaetigung, platz, a.Englisch ? Belegsprache.En : Belegsprache.De, a.Partner, new(a.Betreuer, a.Bestellnummer, null), ct)).FirstOrDefault(t => t.Vorgabe)?.Text;
        a.Kopftext = a.KopftextEigen ? a.Kopftext : await Vorgabe(Textplatz.Kopf) ?? (a.Englisch ? "Thank you for your order. We confirm it as follows." : "Vielen Dank für Ihre Bestellung. Wir bestätigen sie wie folgt.");
        a.Fusstext = a.FusstextEigen ? a.Fusstext : await Vorgabe(Textplatz.Fuss);
    }

    // ---- Auskünfte ----

    public async Task<IReadOnlyList<(string Kennung, string Text, int Nachkommastellen)>> EinheitenAsync(CancellationToken ct)
    {
        string[] fest = ["STK", "KG", "T", "M", "M2", "M3", "L", "H", "MIN"];
        var zaehl = dienste.GetService<IZaehleinheiten>() is { } z ? await z.AlleAsync(ct) : [];
        return [.. fest.Select(k => Einheiten.Finde(k)!).Select(e => (e.Kennung, e.Anzeige, e.Nachkommastellen)), .. zaehl.Where(e => !fest.Contains(e.Kennung)).Select(e => (e.Kennung, e.Bezeichnung, 0))];
    }

    /// <summary>Andere, nicht stornierte Aufträge des Kunden mit derselben Bestellnummer. Unter einem Rahmen kommt sie bei jedem Abruf wieder; dort zählt die Abrufnummer (<see cref="Rahmenregel.Doppelt"/>).</summary>
    public async Task<IReadOnlyList<Bestellnummertreffer>> DoppelteAsync(string partner, string? schluessel, string? ausser, Abrufbezug? abruf, CancellationToken ct)
    {
        const int Hoechstens = 5;
        if (abruf is not null)
        {
            return await DoppelteAbrufeAsync(partner, schluessel, ausser, abruf, Hoechstens, ct);
        }
        if (schluessel is null)
        {
            return [];
        }
        var nummern = await preise.NummernAsync(partner, ct);
        return await db.Auftraege.AsNoTracking().Where(a => nummern.Contains(a.Partner) && a.Bestellschluessel == schluessel && a.Status != Auftragsstatus.Storniert && a.Nummer != ausser)
            .OrderByDescending(a => a.Nummer).Take(Hoechstens).Select(a => new Bestellnummertreffer(a.Nummer, a.Bestelldatum, a.Status, null)).ToListAsync(ct);
    }

    /// <summary>Bestellung ohne Nummer: ein Auftrag desselben Kunden vom selben Tag mit denselben Positionen. Eine Nummer, an der die doppelte auffiele, gibt es nicht.</summary>
    public async Task<string?> GleicheTelefonbestellungAsync(AuftragEintrag a, CancellationToken ct)
    {
        if (a is not { Bestellart: Bestellart.Telefonisch, Bestellschluessel: null } || Bestellt(a) is not { Count: > 0 } bestellt)
        {
            return null;
        }
        var nummern = await preise.NummernAsync(a.Partner, ct);
        var andere = await db.Auftraege.AsNoTracking().Include(x => x.Positionen).Where(x => nummern.Contains(x.Partner) && x.Bestellart == Bestellart.Telefonisch && x.Bestellschluessel == null
            && x.Bestelldatum == a.Bestelldatum && x.Status != Auftragsstatus.Storniert && x.Nummer != a.Nummer).OrderByDescending(x => x.Nummer).ToListAsync(ct);
        return andere.Find(x => bestellt.SequenceEqual(Bestellt(x)))?.Nummer;
    }

    /// <summary>Was bestellt ist, ohne Reihenfolge und Preis.</summary>
    private static List<string> Bestellt(AuftragEintrag a) => [.. a.Positionen.Where(p => p.Art is not (Auftragspositionsart.Text or Auftragspositionsart.Einmalkosten)).Select(p => string.Create(CultureInfo.InvariantCulture,
        $"{p.Art}|{(p.Art == Auftragspositionsart.Zuschnitt ? null : p.Artikel ?? p.Zeichnungsnummer ?? p.Bezeichnung)}|{p.ArtikelIndex}|{Masse(p)}|{p.Menge:0.######}|{p.Einheit}")).Order(StringComparer.Ordinal)];

    private static string? Masse(PositionEintrag p) => Auftragsjson.Lies<Zuschnittdaten>(p.Zuschnitt) is { } z ? string.Create(CultureInfo.InvariantCulture,
        $"{z.Werkstoff}|{z.Sorte}|{z.Farbe}|{z.Oberflaeche}|{z.LaengeMm:0.###}|{z.BreiteMm:0.###}|{z.StaerkeMm:0.###}") : null;

    public async Task KontaktAsync(AuftragEintrag a, CancellationToken ct)
    {
        if (a.BetreuerId is { } id && dienste.GetService<IBenutzerverzeichnis>() is { } verzeichnis && (await verzeichnis.PersonenAsync(ct)).FirstOrDefault(p => p.Id == id) is { } person)
        {
            (a.BetreuerTelefon, a.BetreuerEMail) = (Auftragsregeln.Leer(person.Telefon), Auftragsregeln.Leer(person.EMail));
        }
    }

    /// <summary>Name der Person für den Beleg; das Protokoll nennt den Anmeldenamen.</summary>
    public async Task<string> PersonennameAsync(CancellationToken ct) =>
        dienste.GetService<IBenutzerverzeichnis>() is { } verzeichnis && benutzer.Id is { } id && (await verzeichnis.PersonenAsync(ct)).FirstOrDefault(p => p.Id == id) is { } person
            ? Auftragsregeln.Kurz(person.Name, Auftragsregeln.NameMaxLaenge)! : Benutzername;
}
