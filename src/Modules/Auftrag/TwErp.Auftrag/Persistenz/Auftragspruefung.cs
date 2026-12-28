using Microsoft.Extensions.DependencyInjection;
using TwErp.Auftrag.Domain;
using TwErp.Dms.Contracts;
using TwErp.Druck.Contracts;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Partner.Contracts;

namespace TwErp.Auftrag.Persistenz;

/// <summary>Beleg mit allem, was vor der Bestätigung noch zu tun ist.</summary>
/// <param name="Selbst">Termine, die der Vertrieb mit der Bestätigung zusagt, je Einteilung.</param>
internal sealed record Pruefstand(IReadOnlyDictionary<Guid, Positionsstand> Angaben, IReadOnlyDictionary<Guid, DateOnly> Selbst, Beleg Beleg, IReadOnlyList<OffenerPunkt> Offen, IReadOnlyList<string> Hinweise);

/// <summary>Prüft auf dem Server, was der Auftragsbestätigung im Weg steht (Konzept Auftrag, 5), und stellt die Antwort für die Oberfläche zusammen.</summary>
internal sealed class Auftragspruefung(IServiceProvider dienste, IBerechtigungen rechte, IAktuellerBenutzer benutzer, Auftragsdienst dienst, Auftragsangaben angaben, Termindienst termine)
{
    /// <summary>Beim Rechnen vor dem Anlegen gibt es noch keine Nummer; das ist keine Lücke, die jemand schließen könnte.</summary>
    private const string NochOhneNummer = "neu";

    public bool Belegfaehig => dienste.GetService<IBelegdruck>() is not null && dienste.GetService<IDokumentablage>() is not null;

    /// <param name="mitDruck">Der Benutzer sieht Preise und Dokumente: auch den Belegdienst fragen, der Lücken nennt, die nur er kennt (Briefkopf), und nach der Bestellung sehen.</param>
    public async Task<Pruefstand> PruefeAsync(AuftragEintrag a, Belegzustand zustand, bool mitDruck, CancellationToken ct)
    {
        var heute = Auftragsdienst.Heute();
        var stand = await angaben.LesenAsync(a, ct);
        List<OffenerPunkt> offen = [];
        List<string> hinweise = [];
        Dictionary<Guid, DateOnly> selbst = [], gedruckt = [];
        if (a.Status == Auftragsstatus.Erfasst)
        {
            await KundeAsync(a, offen, hinweise, ct);
            await ArtikelAsync(a, offen, hinweise, ct);
            Preise(a, offen, hinweise);
            if (await dienst.GleicheTelefonbestellungAsync(a, ct) is { } gleich)
            {
                hinweise.Add($"Auftrag {gleich} vom selben Tag hat dieselben Positionen, auch am Telefon bestellt. Bitte prüfen, ob die Bestellung doppelt ist.");
            }
            if (mitDruck && a is { Bestellart: Bestellart.Schriftlich, Bestelldokument: null, Nummer.Length: > 0 } && dienste.GetService<IDokumente>() is { } dokumente
                && !(await dokumente.ZuAsync(new(AuftragModule.Kennung, AuftragEintrag.Objektart, a.Nummer), ct)).Any(d => d.Art == Dokumentart.Bestellung))
            {
                hinweise.Add("Die Bestellung des Kunden liegt noch nicht am Auftrag.");
            }
        }
        foreach (var p in a.Geordnet.Where(p => Auftragsregeln.Liefert(p.Art)))
        {
            foreach (var t in a.Zu(p))
            {
                if ((t.BestaetigterTermin ?? await termine.SelbstzusageAsync(p, t, heute, ct)) is { } tag)
                {
                    gedruckt[p.Id] = tag;
                    if (t.BestaetigterTermin is null)
                    {
                        selbst[t.Id] = tag;
                    }
                    else if (tag < heute && a.Status == Auftragsstatus.Erfasst)
                    {
                        offen.Add(new(Wartestelle.Arbeitsvorbereitung, $"Position {p.Nummer}: Der zugesagte Termin {Auftragsregeln.Tag(tag)} ist vorbei.", p.Nummer, "termin"));
                    }
                }
                else if (a.Status == Auftragsstatus.Erfasst && !Termindienst.NachMaterialeingang(p))
                {
                    offen.Add(new(Wartestelle.Arbeitsvorbereitung, $"Position {p.Nummer}: Termin zusagen.", p.Nummer, "termin"));
                }
            }
        }
        var deutsch = await dienst.DeutscheBedingungenAsync(a, ct);
        var beleg = Auftragsbeleg.Erzeugen(a, heute, zustand, stand, gedruckt, deutsch);
        if (a.Status == Auftragsstatus.Erfasst)
        {
            // Der Belegdienst nennt fehlende Angaben der Positionen auch; einmal genügt.
            var ausDruck = mitDruck && a.Positionen.Count > 0 && a.Rechnungsanschrift.Length > 0 && dienste.GetService<IBelegdruck>() is { } druck ? await druck.PruefeAsync(a.Nummer.Length > 0 ? beleg : beleg with { Nummer = NochOhneNummer }, ct) : null;
            offen.AddRange(a.Geordnet.Where(p => !BrauchtArtikel(p)).SelectMany(p => stand[p.Id].Fehlend.Where(f => !KommtMitDerPlatte(p, f.Kennung)).Select(f => new OffenerPunkt(f.Artikel is null ? Wartestelle.Vertrieb : Wartestelle.Arbeitsvorbereitung, $"Position {p.Nummer}: {f.Klartext} fehlt.", p.Nummer, f.Artikel is null ? f.Kennung : null, f.Sprungziel))));
            if (ausDruck is not null)
            {
                var bekannt = beleg.Positionen.SelectMany(p => p.Fehlend).Where(f => f.Grundlage == "Belegangaben").Select(f => $"{f.Bezeichnung} ({f.Grundlage})").ToList();
                offen.AddRange(Belegausgabe.Aus(ausDruck).Fehlend.Where(f => !bekannt.Exists(b => f.Text.Contains(b, StringComparison.Ordinal))).Select(f => new OffenerPunkt(Wartestelle.Vertrieb, f.Text, Sprungziel: f.Sprungziel)));
                hinweise.AddRange(ausDruck.Hinweise);
            }
            if (a.Englisch && a.Geordnet.SelectMany(p => stand[p.Id].Unuebersetzt.Select(t => $"„{t}“ in Position {p.Nummer}")).ToList() is { Count: > 0 } unuebersetzt)
            {
                hinweise.Add($"Steht vermutlich deutsch im englischen Beleg: {string.Join(", ", unuebersetzt)}.");
            }
        }
        return new(stand, selbst, beleg, offen, hinweise);
    }

    private async Task KundeAsync(AuftragEintrag a, List<OffenerPunkt> offen, List<string> hinweise, CancellationToken ct)
    {
        if (dienste.GetService<IKundenAuskunft>() is { } kunden)
        {
            if (await kunden.PruefeAsync(a.Partner, Vorhaben.Auftrag, ct) is { Zulaessigkeit: not Zulaessigkeit.Frei } befund)
            {
                var text = befund.Meldung ?? "Der Kunde ist gesperrt.";
                if (befund.Zulaessigkeit == Zulaessigkeit.Gesperrt)
                {
                    offen.Add(new(Wartestelle.Vertrieb, text, Sprungziel: $"#/t/BP03/{a.Partner}"));
                }
                else
                {
                    hinweise.Add(text);
                }
            }
            if (await kunden.LesenAsync(a.Partner, ct) is { } k)
            {
                if (k.Status == Rollenstatus.Interessent)
                {
                    offen.Add(new(Wartestelle.Vertrieb, $"{a.Kunde} ist noch Interessent. Im Kundenstamm zum Kunden machen.", Sprungziel: $"#/t/BP02/{a.Partner}"));
                }
                if (k.Sperren.Contains(Sperrart.Liefersperre))
                {
                    hinweise.Add("Für den Kunden gilt eine Liefersperre: Bestätigen geht, liefern erst nach der Freigabe.");
                }
            }
        }
        if (a.Rechnungsanschrift.Length == 0)
        {
            offen.Add(new(Wartestelle.Vertrieb, "Die Rechnungsanschrift des Kunden fehlt.", Feld: "rechnungsanschrift"));
        }
        else if (!Auftragsregeln.AnschriftVollstaendig(a.Rechnungsanschrift))
        {
            hinweise.Add("Die Rechnungsanschrift ist unvollständig: Straße mit Hausnummer oder Ort fehlt.");
        }
        if (a.Lieferanschrift is { } l && !Auftragsregeln.AnschriftVollstaendig(l))
        {
            hinweise.Add("Die Lieferanschrift ist unvollständig: Straße mit Hausnummer oder Ort fehlt.");
        }
    }

    /// <summary>Teil nach Zeichnung ohne Artikel. Was dem Beleg sonst noch fehlt, steht am Artikel und wird erst mit ihm geprüft.</summary>
    private static bool BrauchtArtikel(PositionEintrag p) => p.Artikel is null && (p.Art == Auftragspositionsart.Fertigteil || p is { Art: Auftragspositionsart.Frei, Zeichnungsnummer: not null });

    /// <summary>Farbe und Neuware bringt die Platte mit. Solange sie nicht feststeht, fehlt auch der Preis; der nennt schon, was dafür anzugeben ist.</summary>
    private static bool KommtMitDerPlatte(PositionEintrag p, string angabe) => p is { Art: Auftragspositionsart.Zuschnitt, Artikel: null, Preis: null } && angabe is ("farbe" or "rezyklat");

    private async Task ArtikelAsync(AuftragEintrag a, List<OffenerPunkt> offen, List<string> hinweise, CancellationToken ct)
    {
        if (!a.Positionen.Any(p => p.Art != Auftragspositionsart.Text))
        {
            offen.Add(new(Wartestelle.Vertrieb, "Der Auftrag hat keine Position.", Feld: "positionen"));
        }
        var stamm = await dienst.ArtikelAsync(a.Positionen.Select(p => p.Artikel), ct);
        var ordnetZu = await rechte.HatAsync(AuftragBerechtigungen.Aendern, ct);
        foreach (var p in a.Geordnet.Where(BrauchtArtikel))
        {
            var text = $"Position {p.Nummer}: Zu diesem Teil gibt es noch keinen Artikel. ";
            offen.Add(ordnetZu ? new(Wartestelle.Arbeitsvorbereitung, text + "Bitte anlegen lassen und hier zuordnen.", p.Nummer, "artikel")
                : new(Wartestelle.Arbeitsvorbereitung, text + "Bitte anlegen; der Vertrieb ordnet ihn hier zu.", p.Nummer));
        }
        foreach (var p in a.Geordnet.Where(p => p.Artikel is not null && p.Art != Auftragspositionsart.Einmalkosten))
        {
            void Offen(string text) => offen.Add(new(Wartestelle.Arbeitsvorbereitung, $"Position {p.Nummer}: {text}", p.Nummer, null, $"#/t/MM02/{p.Artikel}"));
            if (stamm.GetValueOrDefault(p.Artikel!) is not { } artikel)
            {
                Offen($"Den Artikel {p.Artikel} gibt es nicht mehr.");
                continue;
            }
            if (artikel.Status == "Vorartikel")
            {
                Offen($"Artikel {p.Artikel} ist noch Vorartikel und muss freigegeben werden.");
            }
            else if (artikel.Gesperrt || artikel.Status != "Freigegeben")
            {
                Offen($"Artikel {p.Artikel} ist {(artikel.Gesperrt ? "gesperrt" : "archiviert")}{(artikel.ErsetztDurch is { } neu ? $", ersetzt durch {neu}" : "")}.");
            }
            if (p.Art == Auftragspositionsart.Zuschnitt)
            {
                continue;
            }
            if (p.ArtikelIndex is null)
            {
                if (artikel.Zeichnungsteil)
                {
                    Offen("Der Zeichnungsindex fehlt.");
                }
            }
            else if (artikel.Indizes?.FirstOrDefault(i => string.Equals(i.Index, p.ArtikelIndex, StringComparison.OrdinalIgnoreCase)) is not { } index)
            {
                Offen($"Index {p.ArtikelIndex} gibt es am Artikel nicht.");
            }
            else if (index.Status != "Freigegeben")
            {
                Offen($"Index {p.ArtikelIndex} ist {(index.Status == "Gesperrt" ? "gesperrt" : "noch nicht freigegeben")}.");
            }
            else if (artikel.AktuellerIndex is { } aktuell && !string.Equals(aktuell, p.ArtikelIndex, StringComparison.OrdinalIgnoreCase))
            {
                hinweise.Add($"Position {p.Nummer}: bestellt ist Index {p.ArtikelIndex}, am Artikel ist {aktuell} aktuell.");
            }
        }
        foreach (var p in a.Geordnet.Where(p => p.Art is Auftragspositionsart.Zuschnitt or Auftragspositionsart.Artikel))
        {
            var ausPreis = Preisstand.Aus(p.Preisstand)?.Rezyklat;
            if (p.Artikel is { } nr && dienste.GetService<IKundenRezyklatpruefung>() is { } pruefung)
            {
                if (await pruefung.PruefeArtikelAsync(new(a.Partner, Artikel: nr), ct) is var befund && (befund is { Zulaessig: false, Vorgabe: not null } || befund is { AnteilProzent: > 0, Hinweis: not null }))
                {
                    hinweise.Add($"Position {p.Nummer}: {ausPreis ?? befund.Hinweis ?? befund.Begruendung}");
                }
            }
            else if (ausPreis is not null)
            {
                hinweise.Add($"Position {p.Nummer}: {ausPreis}");
            }
        }
    }

    private static void Preise(AuftragEintrag a, List<OffenerPunkt> offen, List<string> hinweise)
    {
        foreach (var p in a.Geordnet.Where(p => p.Art != Auftragspositionsart.Text))
        {
            var stand = Preisstand.Aus(p.Preisstand);
            if (p.Preis is null)
            {
                offen.Add(new(Wartestelle.Vertrieb, $"Position {p.Nummer}: Der Preis fehlt.", p.Nummer, "preis"));
            }
            if (stand?.Sperre is { } sperre)
            {
                offen.Add(new(Wartestelle.Vertrieb, $"Position {p.Nummer}: {sperre}", p.Nummer, "laengeMm"));
            }
            if (stand is { AngebotOffen: true, Angebot: { } angebot } && a.Angebot is null)
            {
                hinweise.Add($"Position {p.Nummer}: Angebot {angebot} wartet noch auf eine Antwort des Kunden. Gehört die Bestellung dazu, besser dort annehmen.");
            }
        }
        if (a.Freigabepflichtig)
        {
            offen.Add(new(Wartestelle.Freigabe, "Die Preise überschreiten die Grenzen; eine zweite Person muss freigeben.", Feld: "freigabe"));
        }
    }

    // ---- Antwort ----

    /// <summary>Bei wem der Auftrag liegt; dieselbe Regel wie der Filter der Liste (<see cref="Auftragsliste"/>).</summary>
    private static Wartestelle? Wartet(AuftragEintrag a, IReadOnlyList<OffenerPunkt> offen) => a.Status switch
    {
        Auftragsstatus.Erfasst => offen.Any(o => o is { Bei: Wartestelle.Arbeitsvorbereitung, Feld: "termin" }) ? Wartestelle.Arbeitsvorbereitung : a.Freigabepflichtig ? Wartestelle.Freigabe : Wartestelle.Vertrieb,
        Auftragsstatus.Bestaetigt when a.Bestaetigungen.MaxBy(b => b.Nummer) is { VersendetAm: null } => Wartestelle.Vertrieb,
        _ => null,
    };

    public async Task<AuftragAusgabe> AusgabeAsync(AuftragEintrag a, CancellationToken ct)
    {
        var schluessel = await rechte.SchluesselAsync(ct);
        var stand = await PruefeAsync(a, Belegzustand.Entwurf, schluessel.Contains(AuftragBerechtigungen.PreisSehen), ct);
        var einheiten = (await dienst.EinheitenAsync(ct)).ToDictionary(e => e.Kennung, e => e.Text, StringComparer.Ordinal);
        var einstellung = await termine.EinstellungAsync(ct);
        List<PositionAusgabe> positionen = [];
        foreach (var p in a.Geordnet)
        {
            var z = Auftragsjson.Lies<Zuschnittdaten>(p.Zuschnitt);
            var preis = Preisstand.Aus(p.Preisstand);
            var abweichung = p.Preis is { } x ? Freigaberegel.Abweichung(p.Fundpreis, x) : null;
            positionen.Add(new(p.Id, p.Nummer, p.Art, p.Status, p.Angebotsposition, p.Artikel, p.ArtikelIndex, p.Zeichnungsnummer, p.KundenSachnummer, p.Bestellposition, p.Bezeichnung, p.BezeichnungEn, p.Text, p.Menge, p.Einheit,
                einheiten.GetValueOrDefault(p.Einheit, p.Einheit), p.Preis, p.Preiseinheit, p.Wert, p.Fundpreis, abweichung is null or 0 ? null : Math.Round(abweichung.Value, 2, MidpointRounding.AwayFromZero), p.Preisquelle, p.Preisquelle == Auftragspreisquelle.Hand, p.Preisgrund,
                preis?.Herkunft, p.Preis is null ? preis?.KeinPreis : null, Auftragspreise.Hinweise(p, preis), p.Kalkulation, p.Kalkulationsversion, z?.Werkstoff ?? p.Werkstoff, z?.Oberflaeche ?? p.Oberflaeche, p.GewichtKg, z?.Sorte, z?.Farbe, z?.Rezyklat,
                z?.LaengeMm, z?.BreiteMm, z?.StaerkeMm, z?.AusgangsdickeMm, z?.DickentoleranzMm, z?.DickentoleranzMinusMm, z?.MasstoleranzMm, z?.Kante, p.LieferzeitAt, einstellung.Lieferzeit(p.Art), p.Beistellung, p.Materialeingang, p.Zeugnis,
                a.Positionen.FirstOrDefault(y => y.Id == p.BezugId)?.Nummer, p.EigentumKunde, stand.Angaben[p.Id].Angaben.Zeilen, await EinteilungAsync(a, p, stand, ct), a.Status == Auftragsstatus.Erfasst && Auftragspreise.TeilOhneArtikel(p)));
        }
        // Den Mindestauftragswert schützt das Modul Partner; die Zeile würde ihn verraten.
        var mindestwert = schluessel.Contains(PartnerFeldrechte.KonditionenSehen);
        var zuschlaege = a.Zuschlagsliste;
        return new(a.Nummer, a.Status, Wartet(a, stand.Offen), a.Partner, a.Kunde, a.Angebot, a.Angebotsversion, a.Bestellart, a.Bestellnummer, a.Doppelgrund, a.Bestelldatum, a.Eingang, a.Besteller,
            a.Bestelldokument is { } bestellung ? new(bestellung, a.Bestelldokumentversion ?? 1, false) : null, a.Betreuer, a.Sprache, a.Waehrung, a.Rechnungsanschrift, a.Lieferanschrift, a.Ansprechpartner, a.AnsprechpartnerEMail,
            a.Zahlungsbedingung, a.Zahlungsvorgabe, a.Lieferbedingung, a.Kopftext, a.KopftextEigen, a.Fusstext, a.FusstextEigen, positionen,
            [.. zuschlaege.Where(z => mindestwert || !z.Mindermenge).Select(z => new Zuschlagausgabe(z.Text, z.Betrag, z.Position))], !mindestwert && zuschlaege.Any(z => z.Mindermenge) && schluessel.Contains(AuftragBerechtigungen.PreisSehen),
            a.Warenwert, a.Netto, a.Steuersatz, a.Steuer, a.Endbetrag, a.Freigabepflichtig, a.Freigabegruende, a.Freigabepflichtig && schluessel.Contains(AuftragBerechtigungen.Freigeben) && !a.Preisbearbeiter.Contains(benutzer.Name),
            a.FreigabeVon, a.FreigabeAm, stand.Offen, [.. stand.Hinweise.Distinct()],
            [.. a.Bestaetigungen.OrderByDescending(b => b.Nummer).Select(b => new BestaetigungAusgabe(b.Nummer, b.Art, b.Datum, b.AusgegebenVon, b.AusgegebenAm, b.FreigabeVon, b.Versandweg, b.Versandempfaenger, b.VersendetVon, b.VersendetAm,
                b.Dokument is { } d ? new(d, b.Dokumentversion ?? 1, b.Demobeleg) : null))], Belegfaehig, a.ErstelltVon, a.GeaendertAm, a.Version);
    }

    private async Task<EinteilungAusgabe?> EinteilungAsync(AuftragEintrag a, PositionEintrag p, Pruefstand stand, CancellationToken ct)
    {
        if (a.Zu(p) is not [var t, ..])
        {
            return null;
        }
        var offen = a.Status == Auftragsstatus.Erfasst;
        var fruehester = offen ? await termine.FruehesterAsync(p, Auftragsdienst.Heute(), ct) : null;
        DateOnly? vorschlag = stand.Selbst.TryGetValue(t.Id, out var tag) ? tag : fruehester is { } f ? await termine.VorschlagAsync(f, t.Wunschtermin, ct) : t.Wunschtermin;
        var hinweis = !offen ? null
            : p is { Beistellung: true, Materialeingang: null } ? p.LieferzeitAt is null ? "Die Lieferzeit ab Materialeingang fehlt." : "Zählt ab Eingang des beigestellten Materials."
            : fruehester is null ? "Ohne Lieferzeit gibt es keinen Vorschlag."
            : t.Wunschtermin < (t.BestaetigterTermin ?? fruehester) ? $"Wunsch {Auftragsregeln.Tag(t.Wunschtermin!.Value)} ist früher als {(t.BestaetigterTermin is null ? "möglich" : "zugesagt")}."
            : t.BestaetigterTermin is null && t.Wunschtermin is { } w && vorschlag > w ? $"Wunsch {Auftragsregeln.Tag(w)} ist kein Arbeitstag."
            : null;
        return new(t.Nummer, t.Menge, t.Wunschtermin, t.BestaetigterTermin, fruehester, vorschlag, hinweis, stand.Selbst.ContainsKey(t.Id), t.ZugesagtVon, t.ZugesagtAm, t.Version);
    }
}
