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
/// <param name="Regenerat">Positionen mit einem Artikel, dessen Regenerat der Kunde ausschließt.</param>
/// <param name="Abweichungen">Gegenüber der Bestellung, auch die berechneten der Termine.</param>
internal sealed record Pruefstand(IReadOnlyDictionary<Guid, Positionsstand> Angaben, IReadOnlyDictionary<Guid, DateOnly> Selbst, IReadOnlyList<Abweichungszeile> Abweichungen, IReadOnlySet<int> Regenerat, Beleg Beleg, IReadOnlyList<OffenerPunkt> Offen, IReadOnlyList<string> Hinweise);

/// <summary>Prüft auf dem Server, was der Auftragsbestätigung im Weg steht (Konzept Auftrag, 5), und stellt die Antwort für die Oberfläche zusammen.</summary>
internal sealed class Auftragspruefung(IServiceProvider dienste, IBerechtigungen rechte, IAktuellerBenutzer benutzer, Auftragsdienst dienst, Auftragsangaben angaben, Termindienst termine, Klaerungsdienst klaerung, Aenderungspruefung aenderungen, Pruefliste pruefliste, Rahmendienst rahmen)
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
        HashSet<int> regenerat = [];
        if (a.Status == Auftragsstatus.Erfasst)
        {
            await KundeAsync(a, offen, hinweise, ct);
            await ArtikelAsync(a, offen, hinweise, regenerat, ct);
            Preise(a, offen, hinweise);
            await RahmenAsync(a, offen, hinweise, ct);
            Abgleich(a, offen);
            offen.AddRange(Klaerungsdienst.Menschenpunkte(a));
            if (await dienst.GleicheTelefonbestellungAsync(a, ct) is { } gleich)
            {
                hinweise.Add($"Auftrag {gleich} vom selben Tag hat dieselben Positionen, auch am Telefon bestellt. Bitte prüfen, ob die Bestellung doppelt ist.");
            }
            // Der schriftliche Vertrag zu einem Abruf liegt am Rahmen; jeder Abruf fragte sonst noch einmal.
            if (mitDruck && a.Art != Auftragsart.Abruf && a is { Bestellart: Bestellart.Schriftlich, Bestelldokument: null, Nummer.Length: > 0 } && dienste.GetService<IDokumente>() is { } dokumente
                && !(await dokumente.ZuAsync(new(AuftragModule.Kennung, AuftragEintrag.Objektart, a.Nummer), ct)).Any(d => d.Art == Dokumentart.Bestellung))
            {
                hinweise.Add($"Die Bestellung des Kunden liegt noch nicht am {(a.Art == Auftragsart.Rahmen ? "Rahmen" : "Auftrag")}.");
            }
        }
        var tage = await klaerung.TermineAsync(a, heute, ct);
        offen.AddRange(tage.Offen);
        var abweichungen = Abweichungsliste.Von(a, tage.Gedruckt);
        var deutsch = await dienst.DeutscheBedingungenAsync(a, ct);
        Func<string, string?> englisch = dienste.GetService<IPositionsangaben>() is { } worte ? worte.Englisch : text => text;
        var beleg = Auftragsbeleg.Erzeugen(a, heute, zustand, stand, tage.Gedruckt, abweichungen, deutsch, englisch);
        if (a.Status == Auftragsstatus.Erfasst)
        {
            // Der Belegdienst nennt fehlende Angaben der Positionen auch; einmal genügt.
            var ausDruck = mitDruck && a.Positionen.Count > 0 && a.Rechnungsanschrift.Length > 0 && dienste.GetService<IBelegdruck>() is { } druck ? await druck.PruefeAsync(a.Nummer.Length > 0 ? beleg : beleg with { Nummer = NochOhneNummer }, ct) : null;
            offen.AddRange(Klaerungsdienst.Angabenpunkte(a, stand));
            if (ausDruck is not null)
            {
                var bekannt = beleg.Positionen.SelectMany(p => p.Fehlend).Where(f => f.Grundlage == "Belegangaben").Select(f => $"{f.Bezeichnung} ({f.Grundlage})").ToList();
                offen.AddRange(Belegausgabe.Aus(ausDruck).Fehlend.Where(f => !bekannt.Exists(b => f.Text.Contains(b, StringComparison.Ordinal))).Select(f => new OffenerPunkt(Wartestelle.Vertrieb, f.Text, Sprungziel: f.Sprungziel)));
                hinweise.AddRange(ausDruck.Hinweise);
            }
            if (a.Englisch && a.Geordnet.SelectMany(p => stand[p.Id].Unuebersetzt.Select(t => $"„{t}“ in Position {p.Nummer}")).Concat(Abweichungsliste.Unuebersetzt(abweichungen, englisch)).Distinct().ToList() is { Count: > 0 } unuebersetzt)
            {
                hinweise.Add($"Steht vermutlich deutsch im englischen Beleg: {string.Join(", ", unuebersetzt)}.");
            }
        }
        return new(stand, tage.Selbst, abweichungen, regenerat, beleg, offen, hinweise);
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

    private async Task ArtikelAsync(AuftragEintrag a, List<OffenerPunkt> offen, List<string> hinweise, HashSet<int> regenerat, CancellationToken ct)
    {
        if (!a.Positionen.Any(p => p.Art != Auftragspositionsart.Text))
        {
            offen.Add(new(Wartestelle.Vertrieb, $"Der {(a.Art == Auftragsart.Rahmen ? "Rahmen" : "Auftrag")} hat keine Position.", Feld: "positionen"));
        }
        offen.AddRange(await klaerung.ArtikelpunkteAsync(a, hinweise, ct));
        foreach (var p in a.Geordnet.Where(p => p.Artikelgrund is not null))
        {
            hinweise.Add($"Position {p.Nummer}: Artikel {p.Artikel} nennt eine andere Zeichnung oder einen anderen Werkstoff als das angebotene Teil. Zugeordnet mit Grund: {p.Artikelgrund}");
        }
        var stamm = await dienst.ArtikelAsync(a.Positionen.Where(p => p.Art == Auftragspositionsart.Fertigteil).Select(p => p.Artikel), ct);
        hinweise.AddRange(a.Geordnet.Select(p => p.Artikel is { } nummer && stamm.GetValueOrDefault(nummer) is { } info ? dienst.Werkstoffhinweis(a, p, info) : null).OfType<string>());
        foreach (var p in a.Geordnet.Where(p => p.Art is Auftragspositionsart.Zuschnitt or Auftragspositionsart.Artikel or Auftragspositionsart.Fertigteil))
        {
            var ausPreis = Preisstand.Aus(p.Preisstand)?.Rezyklat;
            if (p.Artikel is { } nr && dienste.GetService<IKundenRezyklatpruefung>() is { } pruefung)
            {
                if (await pruefung.PruefeArtikelAsync(new(a.Partner, Artikel: nr), ct) is var befund && befund is { Zulaessig: false, Vorgabe: not null })
                {
                    regenerat.Add(p.Nummer);
                    var klar = a.Klaerung(p, Klaerungsart.Regenerat) is { Erledigt: true } k ? k.Vermerk : null;
                    hinweise.Add($"Position {p.Nummer}: {ausPreis ?? befund.Hinweis ?? befund.Begruendung}{(klar is null ? "" : $" Bestätigt mit Grund: {klar}")}");
                    if (klar is null)
                    {
                        offen.Add(new(Wartestelle.Vertrieb, $"Position {p.Nummer}: Der Kunde schließt Regenerat aus, der Artikel enthält es. Anderen Artikel wählen oder den Grund angeben.", p.Nummer, "klaerung"));
                    }
                }
                else if (befund is { AnteilProzent: > 0, Hinweis: not null })
                {
                    hinweise.Add($"Position {p.Nummer}: {ausPreis ?? befund.Hinweis}");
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
        if (Auftragsdienst.Altangebot(a) is { } angebotstext)
        {
            if (a.Eingangsgrund is { } warum)
            {
                hinweise.Add($"{angebotstext} Es zählt, weil die Bestellung schon am {Auftragsregeln.Tag(a.Eingang)} eingegangen ist. Grund: {warum}");
            }
            else
            {
                offen.Add(new(Wartestelle.Vertrieb, $"{angebotstext} Den Grund für den früheren Eingang angeben.", Feld: "eingangsgrund"));
            }
        }
        if (a is { Freigabepflichtig: true, Zurueckgegeben: true })
        {
            offen.Add(new(Wartestelle.Vertrieb, $"{a.RueckgabeVon} hat die Freigabe zurückgegeben. Den Auftrag überarbeiten oder erneut vorlegen.", Feld: "freigabe"));
        }
        else if (a.Freigabepflichtig)
        {
            offen.Add(new(Wartestelle.Freigabe, $"{a.Freigabeanlass}; eine zweite Person muss freigeben.", Feld: "freigabe"));
        }
    }

    private async Task RahmenAsync(AuftragEintrag a, List<OffenerPunkt> offen, List<string> hinweise, CancellationToken ct)
    {
        if (a.Art == Auftragsart.Rahmen && a.Zuschlagsliste.Count > 0)
        {
            hinweise.Add("Die Zuschläge gelten für die ganze Menge auf einmal; je Abruf werden sie neu gerechnet.");
        }
        if (a.Art != Auftragsart.Abruf || a.Ware() is not { } p)
        {
            return;
        }
        if (await rahmen.LesenAsync(a, ct) is not var (r, q))
        {
            offen.Add(new(Wartestelle.Vertrieb, $"Den Rahmen {a.Rahmen} gibt es nicht mehr."));
            return;
        }
        if (Rahmendienst.NichtAbrufbar(r, q) is { } nicht)
        {
            offen.Add(new(Wartestelle.Vertrieb, nicht, Sprungziel: $"#/t/VA43/{r.Nummer}"));
        }
        offen.AddRange(Rahmendienst.Neuerungen(r, q, p).Select(t => new OffenerPunkt(Wartestelle.Vertrieb, t, p.Nummer, "rahmenstand")));
    }

    private async Task<RahmenAusgabe?> RahmenausgabeAsync(AuftragEintrag a, CancellationToken ct)
    {
        if (a.Art != Auftragsart.Rahmen)
        {
            return null;
        }
        var (stand, heute) = ((await rahmen.StaendeAsync([a], ct))[a.Nummer], Auftragsdienst.Heute());
        return new(stand.Status, stand.Von, stand.Bis, Rahmenregel.Verlaengert(stand.Von, stand.Bis, heute), Rahmenregel.LaeuftAus(stand.Status, stand.Bis, heute), a.MindermengeJeAbruf, Rahmendienst.NichtAbrufbar(a), stand.Positionen,
            a.Nummer.Length == 0 ? [] : await rahmen.ZeilenAsync(a.Nummer, ct));
    }

    private async Task<AbrufAusgabe?> AbrufausgabeAsync(AuftragEintrag a, CancellationToken ct) =>
        a.Art == Auftragsart.Abruf && await rahmen.LageAsync(a, ct) is { } l
            ? new(l.Rahmen.Nummer, l.Position.Nummer, a.Abrufnummer, a.Abrufgrund, l.Menge.Menge, l.Menge.Andere, l.Menge.Rest, Kernel.Mengen.Einheiten.Anzeige(l.Position.Einheit), l.Position.Mindestabruf, l.Rahmen.LaufzeitVon!.Value, l.Rahmen.LaufzeitBis!.Value, l.Fragen) : null;

    /// <summary>Die Punkte nennen weder Merkmal noch Wert: Auch die Arbeitsvorbereitung liest sie.</summary>
    private static void Abgleich(AuftragEintrag a, List<OffenerPunkt> offen)
    {
        foreach (var x in a.Abweichungen.Where(x => Abgleichregel.Ungeklaert(x.Entscheidung)).OrderBy(x => x.Positionsnummer).ThenBy(x => x.Merkmal))
        {
            var ort = x.Positionsnummer is { } nr ? $"Position {nr}: " : "";
            offen.Add(new(Wartestelle.Vertrieb, ort + (x.Entscheidung == Abweichungsentscheidung.Rueckfrage ? "Die Rückfrage beim Kunden zur Bestellung ist noch offen." : "Eine Abweichung von der Bestellung ist noch zu entscheiden."), x.Positionsnummer, "abgleich"));
        }
    }

    // ---- Antwort ----

    /// <summary>Bei wem der Auftrag liegt; dieselbe Regel wie der Filter der Liste (<see cref="Auftragsliste"/>).</summary>
    private static Wartestelle? Wartet(AuftragEintrag a, IReadOnlyList<OffenerPunkt> offen) => a.Status switch
    {
        Auftragsstatus.Erfasst => Klaerungsdienst.Lage(a, offen).Wartet(a.WartetAufFreigabe),
        _ when a.Antrag is { } antrag => antrag.WartetAuf,
        _ when a.Bestaetigungen.MaxBy(b => b.Nummer) is { VersendetAm: null } => Wartestelle.Vertrieb,
        _ => null,
    };

    public async Task<AuftragAusgabe> AusgabeAsync(AuftragEintrag a, CancellationToken ct)
    {
        var schluessel = await rechte.SchluesselAsync(ct);
        var stand = await PruefeAsync(a, Belegzustand.Entwurf, schluessel.Contains(AuftragBerechtigungen.PreisSehen), ct);
        var positionen = await PositionenAsync(a, stand.Angaben, stand.Selbst, stand.Regenerat, ct);
        // Den Mindestauftragswert schützt das Modul Partner; die Zeile würde ihn verraten.
        var mindestwert = schluessel.Contains(PartnerFeldrechte.KonditionenSehen);
        var zuschlaege = a.Zuschlagsliste;
        return new(a.Nummer, a.Status, Wartet(a, stand.Offen), a.Partner, a.Kunde, a.Angebot, a.Angebotsversion, a.Bestellart, a.Bestellnummer, a.Doppelgrund, a.Bestelldatum, a.Eingang, a.Besteller,
            a.Bestelldokument is { } bestellung ? new(bestellung, a.Bestelldokumentversion ?? 1, false) : null, a.Betreuer, a.Sprache, a.Waehrung, a.Rechnungsanschrift, a.Lieferanschrift, a.Ansprechpartner, a.AnsprechpartnerEMail,
            a.Zahlungsbedingung, a.Zahlungsvorgabe, a.Lieferbedingung, a.Kopftext, a.KopftextEigen, a.Fusstext, a.FusstextEigen, positionen,
            [.. zuschlaege.Where(z => mindestwert || !z.Mindermenge).Select(z => new Zuschlagausgabe(z.Text, z.Betrag, z.Position))], !mindestwert && zuschlaege.Any(z => z.Mindermenge) && schluessel.Contains(AuftragBerechtigungen.PreisSehen),
            a.Warenwert, a.Netto, a.Steuersatz, a.Steuer, a.Endbetrag, a.Freigabepflichtig, a.Freigabegruende, a.WartetAufFreigabe && schluessel.Contains(AuftragBerechtigungen.Freigeben) && !a.Preisbearbeiter.Contains(benutzer.Name),
            a.FreigabeVon, a.FreigabeAm, a.RueckgabeVon, a.RueckgabeAm, a.Rueckgabegrund, [.. stand.Abweichungen.Where(x => schluessel.Contains(AuftragBerechtigungen.PreisSehen) || !Abgleichregel.Vertraulich(x.Merkmal))], a.AbgleichVon, a.AbgleichAm, stand.Offen, [.. stand.Hinweise.Distinct()],
            [.. a.Bestaetigungen.OrderByDescending(b => b.Nummer).Select(b => new BestaetigungAusgabe(b.Nummer, b.Art, b.Datum, b.AusgegebenVon, b.AusgegebenAm, b.FreigabeVon, b.Versandweg, b.Versandempfaenger, b.VersendetVon, b.VersendetAm,
                b.Dokument is { } d ? new(d, b.Dokumentversion ?? 1, b.Demobeleg) : null,
                Aenderungspruefung.Sichtbar(Auftragsjson.Lies<IReadOnlyList<Aenderungszeile>>(b.Aenderungen) ?? [], schluessel)))], Belegfaehig, a.ErstelltVon, a.GeaendertAm, a.Version)
        {
            Art = a.Art,
            Rahmen = await RahmenausgabeAsync(a, ct),
            Abruf = await AbrufausgabeAsync(a, ct),
            Lieferungsvorgabe = a.Lieferungsvorgabe,
            Eingangsgrund = a.Eingangsgrund,
            Altangebot = a.Status == Auftragsstatus.Erfasst ? Auftragsdienst.Altangebot(a) : null,
            Grenzenstand = (a.Status == Auftragsstatus.Erfasst || a.Antrag is not null) && schluessel.Contains(AuftragBerechtigungen.Freigeben) ? await termine.GrenzenstandAsync(ct) : null,
            Halt = a.Halt,
            Haltgrund = a.Haltgrund,
            Aenderung = a.Antrag is { } antrag ? await aenderungen.GespeichertAsync(a, antrag, schluessel, this, ct) : null,
            Lieferungen = Lieferungen(a),
            Terminhistorie = Terminwechsel(a),
            Terminvorschlaege = await dienste.GetRequiredService<Terminvorschlaege>().OffeneAsync(a.Id, ct),
            Pruefung = a.Aenderbar ? await pruefliste.LesenAsync(a.Id, ct) : [],
            KeineTeillieferung = a.Status is Auftragsstatus.Bestaetigt or Auftragsstatus.Teilgeliefert && schluessel.Contains(AuftragBerechtigungen.LieferungMelden) && (await dienst.LiefervorgabeAsync(a, null, ct)).KeineTeillieferung,
        };
    }

    private static IReadOnlyList<LieferungAusgabe> Lieferungen(AuftragEintrag a) => [.. a.Lieferungen.OrderByDescending(l => l.Datum).ThenByDescending(l => l.Am).ThenBy(l => l.Positionsnummer).Select(l => new LieferungAusgabe(l.Id, l.Positionsnummer, l.Einteilungsnummer, l.Menge, l.Datum, l.Beleg, l.Vermerk, l.Von, l.Am,
        l.RuecknahmeAm is not null, l.Ruecknahmegrund, l.RuecknahmeAm is null && l.Quelle == LiefermeldungEintrag.Hand && a.Positionen.FirstOrDefault(p => p.Nummer == l.Positionsnummer) is { Status: not Positionsstatus.Berechnet }))];

    /// <summary>Die erste Zusage ist keine Verschiebung; sie steht an der Position.</summary>
    private static IReadOnlyList<TerminwechselAusgabe> Terminwechsel(AuftragEintrag a)
    {
        var wo = a.Einteilungen.ToDictionary(t => t.Id);
        return [.. a.Terminhistorie.Where(h => h.Alt is not null && wo.ContainsKey(h.EinteilungId)).OrderByDescending(h => h.Am).ThenBy(h => wo[h.EinteilungId].Positionsnummer)
            .Select(h => new TerminwechselAusgabe(wo[h.EinteilungId].Positionsnummer, wo[h.EinteilungId].Nummer, h.Art, h.Alt, h.Neu, h.Grund, h.Von, h.Am))];
    }

    /// <summary>Positionen für die Oberfläche; auch die geänderten eines Antrags.</summary>
    public async Task<List<PositionAusgabe>> PositionenAsync(AuftragEintrag a, IReadOnlyDictionary<Guid, Positionsstand> angabenJe, IReadOnlyDictionary<Guid, DateOnly> selbst, IReadOnlySet<int> regenerat, CancellationToken ct)
    {
        var einheiten = (await dienst.EinheitenAsync(ct)).ToDictionary(e => e.Kennung, e => e.Text, StringComparer.Ordinal);
        var einstellung = await termine.EinstellungAsync(ct);
        var stamm = await dienst.ArtikelAsync(a.Positionen.Where(p => p.Art == Auftragspositionsart.Fertigteil).Select(p => p.Artikel), ct);
        List<PositionAusgabe> positionen = [];
        foreach (var p in a.Geordnet)
        {
            var z = Auftragsjson.Lies<Zuschnittdaten>(p.Zuschnitt);
            var preis = Preisstand.Aus(p.Preisstand);
            var abweichung = p.Preis is { } x ? Freigaberegel.Abweichung(p.Fundpreis, x) : null;
            List<EinteilungAusgabe> teile = [];
            foreach (var t in a.Zu(p))
            {
                teile.Add(await EinteilungAsync(a, p, t, selbst, ct));
            }
            positionen.Add(new(p.Id, p.Nummer, p.Art, p.Status, p.Angebotsposition, p.Artikel, p.ArtikelIndex, p.Zeichnungsnummer, p.KundenSachnummer, p.Bestellposition, p.Bezeichnung, p.BezeichnungEn, p.Text, p.Menge, p.Einheit,
                einheiten.GetValueOrDefault(p.Einheit, p.Einheit), p.Preis, p.Preiseinheit, p.Wert, p.Fundpreis, abweichung is null or 0 ? null : Math.Round(abweichung.Value, 2, MidpointRounding.AwayFromZero), p.Preisquelle, p.Preisquelle == Auftragspreisquelle.Hand, p.Preisgrund,
                preis?.Herkunft, p.Preis is null ? preis?.KeinPreis : null, Auftragspreise.Hinweise(p, preis), p.Kalkulation, p.Kalkulationsversion, z?.Werkstoff ?? p.Werkstoff, z?.Oberflaeche ?? p.Oberflaeche, p.GewichtKg, z?.Sorte, z?.Farbe, z?.Rezyklat,
                z?.LaengeMm, z?.BreiteMm, z?.StaerkeMm, z?.AusgangsdickeMm, z?.DickentoleranzMm, z?.DickentoleranzMinusMm, z?.MasstoleranzMm, z?.Kante, p.LieferzeitAt, einstellung.Lieferzeit(p.Art), p.Beistellung, p.Materialeingang, p.Zeugnis,
                a.Positionen.FirstOrDefault(y => y.Id == p.BezugId)?.Nummer, p.EigentumKunde, angabenJe.TryGetValue(p.Id, out var dazu) ? dazu.Angaben.Zeilen : [], teile.FirstOrDefault(), teile, a.Status == Auftragsstatus.Erfasst && Auftragspreise.TeilOhneArtikel(p),
                p.Artikelgrund, p.Artikel is { } nr && stamm.GetValueOrDefault(nr) is { } info && Auftragspreise.TeilOhneArtikel(p) ? dienst.Unterschiede(a, p, info) : [],
                a.Status == Auftragsstatus.Erfasst && p.Artikel is { } alt ? stamm.GetValueOrDefault(alt)?.ErsetztDurch : null, [.. Klaerung(a, p, regenerat.Contains(p.Nummer))], p.Halt, p.Haltgrund, p.Stornogrund, p.Mindestabruf));
        }
        return positionen;
    }

    /// <summary>Was an der Position zu klären ist, und was jemand geklärt hat.</summary>
    private static IEnumerable<KlaerungAusgabe> Klaerung(AuftragEintrag a, PositionEintrag p, bool regenerat)
    {
        IEnumerable<Klaerungsart> verlangt = a.Status == Auftragsstatus.Erfasst ? Klaerungsdienst.Verlangt(a, p) : [];
        foreach (var art in verlangt.Concat(regenerat ? [Klaerungsart.Regenerat] : []).Concat(a.Klaerungspunkte.Where(k => k.PositionId == p.Id).Select(k => k.Art)).Distinct().Order())
        {
            var k = a.Klaerung(p, art);
            yield return new(art, Klaerungsregel.Bei(art), k?.Erledigt ?? false, k?.Tag, k?.Menge, k?.Tage, k?.Vermerk, k?.Antwort, k?.Von, k?.Am, k?.AntwortVon, k?.AntwortAm, k?.Version ?? 0);
        }
    }

    private async Task<EinteilungAusgabe> EinteilungAsync(AuftragEintrag a, PositionEintrag p, EinteilungEintrag t, IReadOnlyDictionary<Guid, DateOnly> selbst, CancellationToken ct)
    {
        var offen = a.Status == Auftragsstatus.Erfasst;
        var fruehester = offen ? await termine.FruehesterAsync(a, p, Auftragsdienst.Heute(), ct) : null;
        DateOnly? vorschlag = selbst.TryGetValue(t.Id, out var tag) ? tag : fruehester is { } f ? await termine.VorschlagAsync(f, t.Wunschtermin, ct) : null;
        var hinweis = !offen ? null
            : p is { Beistellung: true, Materialeingang: null } ? p.LieferzeitAt is null ? "Die Lieferzeit ab Materialeingang fehlt." : "Zählt ab Eingang des beigestellten Materials."
            : fruehester is null ? "Ohne Lieferzeit gibt es keinen Vorschlag."
            : t.Wunschtermin < (t.BestaetigterTermin ?? fruehester) ? $"Wunsch {Auftragsregeln.Tag(t.Wunschtermin!.Value)} ist früher als {(t.BestaetigterTermin is null ? "möglich" : "zugesagt")}."
            : t.BestaetigterTermin is null && t.Wunschtermin is { } w && vorschlag is { } v ? Terminregel.Freihinweis(w, v)
            : null;
        return new(t.Nummer, t.Menge, t.Wunschtermin, t.BestaetigterTermin, fruehester, vorschlag, hinweis, selbst.ContainsKey(t.Id), t.Hinweis, t.HinfaelligerTermin, t.ZugesagtVon, t.ZugesagtAm, t.Version, t.Geliefert, t.Erledigt);
    }
}
