using Microsoft.Extensions.DependencyInjection;
using TwErp.Auftrag.Domain;
using TwErp.Druck.Contracts;
using TwErp.Kernel.Sicherheit;
using TwErp.Material.Contracts;
using TwErp.Partner.Contracts;

namespace TwErp.Auftrag.Persistenz;

/// <summary>Ein Änderungsantrag mit allem, was vor seiner Bestätigung noch zu tun ist, und dem Beleg, der dann entsteht.</summary>
/// <param name="Vergleich">Nennt Preise; nach außen nur über <see cref="Aenderungspruefung.Sichtbar"/>.</param>
internal sealed record Aenderungsstand(AuftragEintrag Alt, AuftragEintrag Neu, Antragswerte Werte, AenderungsantragEintrag Antrag, IReadOnlyList<Aenderungszeile> Vergleich, IReadOnlyDictionary<Guid, Positionsstand> Angaben,
    bool Freigabepflichtig, IReadOnlyList<string> Freigabegruende, IReadOnlyList<OffenerPunkt> Offen, IReadOnlyList<string> Hinweise, Beleg? Beleg);

/// <summary>Prüft eine Änderung nach der Bestätigung auf dem Server (Konzept Auftrag, 8). Geprüft wird nur, was sich ändert: Alles Übrige ist dem Kunden zugesagt.</summary>
internal sealed class Aenderungspruefung(IServiceProvider dienste, IAktuellerBenutzer benutzer, Auftragsdienst dienst, Auftragsangaben angaben, Klaerungsdienst klaerung)
{
    /// <param name="neu">Kopie, auf die <paramref name="werte"/> schon angewendet sind.</param>
    /// <param name="mitDruck">Auch den Belegdienst fragen.</param>
    public async Task<Aenderungsstand> PruefeAsync(AuftragEintrag alt, AuftragEintrag neu, Antragswerte werte, AenderungsantragEintrag antrag, Belegzustand zustand, bool mitDruck, CancellationToken ct)
    {
        var heute = Auftragsdienst.Heute();
        List<OffenerPunkt> offen = [];
        List<string> hinweise = [.. werte.Hinweise];
        var geaendert = werte.Positionen.Select(w => (Wert: w, Position: neu.Positionen.First(p => p.Id == w.Position.Id))).OrderBy(x => x.Position.Nummer).ToList();
        // Auch eine längere Laufzeit ist eine neue Zusage.
        if ((neu.LaufzeitBis > alt.LaufzeitBis || geaendert.Exists(x => x.Position.Status != Positionsstatus.Storniert)) && dienste.GetService<IKundenAuskunft>() is { } kunden && await kunden.PruefeAsync(neu.Partner, Vorhaben.Auftrag, ct) is { Zulaessigkeit: not Zulaessigkeit.Frei } befund)
        {
            var text = befund.Meldung ?? "Der Kunde ist gesperrt.";
            if (befund.Zulaessigkeit == Zulaessigkeit.Gesperrt)
            {
                offen.Add(new(Wartestelle.Vertrieb, text, Sprungziel: $"#/t/BP03/{neu.Partner}"));
            }
            else
            {
                hinweise.Add(text);
            }
        }
        // Neue Positionen und andere Teile durchlaufen dieselben Prüfungen wie vor der ersten Bestätigung.
        var teil = Ausschnitt(neu, geaendert.Where(x => x.Position.Angaben is null && x.Position.Status != Positionsstatus.Storniert).Select(x => x.Position));
        var stand = new Dictionary<Guid, Positionsstand>(await angaben.LesenAsync(neu, ct));
        if (teil.Positionen.Count > 0)
        {
            foreach (var (id, neuer) in await angaben.LesenAsync(teil, ct))
            {
                stand[id] = neuer;
            }
            offen.AddRange(await klaerung.ArtikelpunkteAsync(teil, hinweise, ct));
            offen.AddRange(Klaerungsdienst.Angabenpunkte(teil, stand));
            await RegeneratAsync(teil, offen, hinweise, ct);
            hinweise.AddRange(teil.Geordnet.Where(p => p.Erstmuster).Select(p => $"Position {p.Nummer}: Der Kunde verlangt Erstmuster vor der Serie."));
        }
        Preise(geaendert, offen);
        hinweise.AddRange(await dienst.WerkstoffhinweiseAsync(alt, neu, geaendert.Select(x => x.Position), ct));
        hinweise.AddRange(neu.Eingangsgrund is null ? geaendert.Where(x => Preisstand.Aus(x.Position.Preisstand)?.AbgelaufenAm is not null && x.Position.Fundpreis is not null).Select(x => Auftragsdienst.Altangebot(x.Position)!) : []);
        var brauchtStand = antrag is { BrauchtStand: true, StandVon: null };
        if (brauchtStand)
        {
            offen.Add(new(Wartestelle.Arbeitsvorbereitung, "Die Arbeitsvorbereitung nennt den Stand der Fertigung und den Termin.", Feld: "stand"));
        }
        else
        {
            foreach (var (_, p) in geaendert.Where(x => x.Position.Status != Positionsstatus.Storniert && Auftragsregeln.Liefert(x.Position.Art)))
            {
                foreach (var t in neu.Zu(p).Where(t => !t.Erledigt))
                {
                    if (t.BestaetigterTermin is null && !Termindienst.NachMaterialeingang(p))
                    {
                        offen.Add(new(Wartestelle.Arbeitsvorbereitung, $"Position {p.Nummer}: Termin zusagen.", p.Nummer, "stand"));
                    }
                    else if (t.BestaetigterTermin < heute && alt.Einteilungen.FirstOrDefault(y => y.Id == t.Id)?.BestaetigterTermin != t.BestaetigterTermin)
                    {
                        offen.Add(new(Wartestelle.Arbeitsvorbereitung, $"Position {p.Nummer}: Der zugesagte Termin {Auftragsregeln.Tag(t.BestaetigterTermin!.Value)} ist vorbei.", p.Nummer, "stand"));
                    }
                }
            }
        }
        neu.Antragsbearbeiter = [.. neu.Antragsbearbeiter, .. antrag.Bearbeiter];
        var gruende = Freigaberegel.Gruende(Auftragsdienst.Freigabefall(neu, alt), neu.Grenzen, neu.Waehrung, Auftragsdienst.Freigabefall(alt, alt));
        // Was noch keinen Preis hat, kann niemand freigeben; dann ist erst der Vertrieb dran.
        var freigabe = gruende.Count > 0 && !offen.Exists(o => o.Feld == "preis") && !(antrag.FreigabeVon is not null && antrag.Freigabestand == neu.Freigabepruefsumme);
        if (freigabe)
        {
            offen.Add(new(Wartestelle.Freigabe, "Die Preise überschreiten die Grenzen; eine zweite Person muss freigeben.", Feld: "freigabe"));
        }
        Stornohinweise(alt, geaendert, hinweise);
        var vergleich = Auftragsdienst.Vergleich(alt, neu);
        var beleg = Beleg(alt, neu, zustand, stand, vergleich, await dienst.DeutscheBedingungenAsync(neu, ct));
        if (mitDruck && beleg is not null && dienste.GetService<IBelegdruck>() is { } druck)
        {
            var bekannt = beleg.Positionen.SelectMany(p => p.Fehlend).Where(f => f.Grundlage == "Belegangaben").Select(f => $"{f.Bezeichnung} ({f.Grundlage})").ToList();
            offen.AddRange(Belegausgabe.Aus(await druck.PruefeAsync(beleg, ct)).Fehlend.Where(f => !bekannt.Exists(b => f.Text.Contains(b, StringComparison.Ordinal))).Select(f => new OffenerPunkt(Wartestelle.Vertrieb, f.Text, Sprungziel: f.Sprungziel)));
        }
        return new(alt, neu, werte, antrag, vergleich, stand, freigabe, gruende, offen, [.. hinweise.Distinct()], beleg);
    }

    private static Beleg? Beleg(AuftragEintrag alt, AuftragEintrag neu, Belegzustand zustand, IReadOnlyDictionary<Guid, Positionsstand> stand, IReadOnlyList<Aenderungszeile> vergleich, IReadOnlyList<string> deutsch) =>
        alt.Bestaetigungen.MaxBy(b => b.Nummer) is { } vorige
            ? Auftragsbeleg.Geaendert(neu, Auftragsdienst.Heute(), zustand, stand, neu.Einteilungen.Where(t => t.BestaetigterTermin is not null).ToDictionary(t => t.Id, t => t.BestaetigterTermin!.Value), vorige, vergleich, deutsch) : null;

    /// <summary>Nur diese Positionen als unbestätigter Auftrag, damit dieselben Prüfungen greifen wie vor der ersten Bestätigung.</summary>
    private static AuftragEintrag Ausschnitt(AuftragEintrag a, IEnumerable<PositionEintrag> positionen)
    {
        var teil = new AuftragEintrag { Id = a.Id, Nummer = a.Nummer, Partner = a.Partner, Kunde = a.Kunde, Sprache = a.Sprache, Waehrung = a.Waehrung, Eingang = a.Eingang, Bestelldatum = a.Bestelldatum, Status = Auftragsstatus.Erfasst, Art = a.Art };
        foreach (var p in positionen)
        {
            teil.Positionen.Add(p);
            foreach (var t in a.Zu(p))
            {
                teil.Einteilungen.Add(t);
            }
        }
        return teil;
    }

    private async Task RegeneratAsync(AuftragEintrag teil, List<OffenerPunkt> offen, List<string> hinweise, CancellationToken ct)
    {
        if (dienste.GetService<IKundenRezyklatpruefung>() is not { } pruefung)
        {
            return;
        }
        foreach (var p in teil.Geordnet.Where(p => p.Artikel is not null && Auftragsregeln.Liefert(p.Art)))
        {
            var befund = await pruefung.PruefeArtikelAsync(new(teil.Partner, Artikel: p.Artikel), ct);
            if (befund is { Zulaessig: false, Vorgabe: not null })
            {
                offen.Add(new(Wartestelle.Vertrieb, $"Position {p.Nummer}: Der Kunde schließt Regenerat aus, der Artikel enthält es. Anderen Artikel wählen oder dafür einen eigenen Auftrag anlegen.", p.Nummer, "artikel"));
            }
            else if (befund is { AnteilProzent: > 0, Hinweis: { } hinweis })
            {
                hinweise.Add($"Position {p.Nummer}: {hinweis}");
            }
        }
    }

    /// <summary>Die Punkte nennen keinen Betrag: Auch die Arbeitsvorbereitung liest sie.</summary>
    private static void Preise(IReadOnlyList<(Antragsposition Wert, PositionEintrag Position)> geaendert, List<OffenerPunkt> offen)
    {
        foreach (var (w, p) in geaendert.Where(x => x.Position.Art != Auftragspositionsart.Text && x.Position.Status != Positionsstatus.Storniert))
        {
            if (p.Preis is null)
            {
                offen.Add(new(Wartestelle.Vertrieb, $"Position {p.Nummer}: Der Preis fehlt.", p.Nummer, "preis"));
            }
            else if (w.Preisfrage)
            {
                offen.Add(new(Wartestelle.Vertrieb, p.Fundpreis is null ? $"Position {p.Nummer}: Zur neuen Menge gibt es keinen Preis. Bleibt der vereinbarte?" : $"Position {p.Nummer}: Zur neuen Menge gehört ein anderer Preis. Bitte entscheiden.", p.Nummer, "preis"));
            }
            if (Preisstand.Aus(p.Preisstand)?.Sperre is { } sperre)
            {
                offen.Add(new(Wartestelle.Vertrieb, $"Position {p.Nummer}: {sperre}", p.Nummer, "artikel"));
            }
        }
    }

    /// <summary>Was ein Storno offen lässt. Ob der Kunde etwas dafür zahlt, entscheidet ein Mensch; das System behauptet keinen Anspruch.</summary>
    private static void Stornohinweise(AuftragEintrag alt, IReadOnlyList<(Antragsposition Wert, PositionEintrag Position)> geaendert, List<string> hinweise)
    {
        var weg = geaendert.Where(x => x.Wert.Storno is not null).Select(x => x.Position).ToList();
        if (weg.Count == 0)
        {
            return;
        }
        hinweise.Add("Sind schon Kosten entstanden, lassen sie sich als neue Position „Stornokosten“ aufnehmen. Ob der Kunde sie trägt, ist mit ihm zu klären und fachkundig zu prüfen.");
        foreach (var e in alt.Geordnet.Where(p => p.BezugId is { } bezug && p.Status != Positionsstatus.Storniert && weg.Exists(w => w.Id == bezug) && !weg.Exists(w => w.Id == p.Id)))
        {
            hinweise.Add($"Position {e.Nummer} „{e.Bezeichnung}“ gehört zu einer stornierten Position und bleibt bestellt. Soll sie auch entfallen, bitte mit stornieren.");
        }
    }

    // ---- Antwort ----

    /// <summary>Ohne das Preisrecht fehlen die Zeilen zu Preis, Zuschlag und Summe ganz; den Mindestauftragswert schützt das Modul Partner.</summary>
    public static IReadOnlyList<Aenderungszeile> Sichtbar(IReadOnlyList<Aenderungszeile> zeilen, IReadOnlySet<string> schluessel)
    {
        var (preise, mindestwert) = (schluessel.Contains(AuftragBerechtigungen.PreisSehen), schluessel.Contains(PartnerFeldrechte.KonditionenSehen));
        return [.. zeilen.Where(z => z.Merkmal is not (Aenderungsmerkmal.Preis or Aenderungsmerkmal.Zuschlag or Aenderungsmerkmal.Netto) || (preise && (mindestwert || !z.Mindermenge)))];
    }

    /// <summary>Der gesicherte Antrag, wie die Seite ihn zeigt.</summary>
    public async Task<AenderungAusgabe?> GespeichertAsync(AuftragEintrag alt, AenderungsantragEintrag antrag, IReadOnlySet<string> schluessel, Auftragspruefung pruefung, CancellationToken ct)
    {
        if (await dienst.LadeAsync(alt.Nummer, true, ct) is not { } neu)
        {
            return null;
        }
        var werte = Antragswerte.Aus(antrag.Werte);
        var veraltet = Auftragsdienst.Anwenden(neu, werte, antrag.Von);
        if (veraltet is not null)
        {
            return Ausgabe(antrag, schluessel, [], [], neu, [], [], [new(Wartestelle.Vertrieb, veraltet, Feld: "positionen")], [], false);
        }
        var stand = await PruefeAsync(alt, neu, werte, antrag, Belegzustand.Entwurf, schluessel.Contains(AuftragBerechtigungen.PreisSehen), ct);
        return await AusgabeAsync(stand, schluessel, pruefung, ct);
    }

    public async Task<AenderungAusgabe> AusgabeAsync(Aenderungsstand s, IReadOnlySet<string> schluessel, Auftragspruefung pruefung, CancellationToken ct)
    {
        var alle = (await pruefung.PositionenAsync(s.Neu, s.Angaben, new Dictionary<Guid, DateOnly>(), new HashSet<int>(), ct)).ToDictionary(p => p.Id);
        List<AenderungPositionAusgabe> positionen = [];
        foreach (var w in s.Werte.Positionen.OrderBy(w => w.Position.Nummer))
        {
            var p = s.Neu.Positionen.First(x => x.Id == w.Position.Id);
            var teile = s.Neu.Zu(p);
            List<EinteilungAusgabe> mitVorschlag = [];
            foreach (var t in alle[p.Id].Einteilungen)
            {
                var teil = teile.First(y => y.Nummer == t.Nummer);
                var mitTag = t.Erledigt ? t : t with { Fruehester = await dienst.StandfruehesterAsync(s.Alt, s.Neu, p, teil, ct) };
                mitVorschlag.Add(t.BestaetigterTermin is null ? mitTag with { Vorschlag = await dienst.StandvorschlagAsync(s.Alt, s.Neu, p, teil, ct) } : mitTag);
            }
            var vorher = s.Alt.Positionen.FirstOrDefault(x => x.Id == p.Id);
            positionen.Add(new(alle[p.Id] with { Einteilungen = mitVorschlag, Einteilung = mitVorschlag.FirstOrDefault() }, w.Neu, w.PreisBleibt, w.Preisfrage, vorher is not null && p.Preisquelle == Auftragspreisquelle.Hand && p.Preis != vorher.Preis, w.Storno));
        }
        return Ausgabe(s.Antrag, schluessel, positionen, s.Vergleich, s.Neu, s.Freigabegruende, s.Hinweise, s.Offen, s.Alt.Preisbearbeiter, s.Freigabepflichtig);
    }

    private AenderungAusgabe Ausgabe(AenderungsantragEintrag x, IReadOnlySet<string> schluessel, IReadOnlyList<AenderungPositionAusgabe> positionen, IReadOnlyList<Aenderungszeile> vergleich, AuftragEintrag neu, IReadOnlyList<string> gruende, IReadOnlyList<string> hinweise,
        IReadOnlyList<OffenerPunkt> offen, IReadOnlyList<string> preisbearbeiter, bool freigabepflichtig) => new(x.Nummer, x.Ausloeser, x.Grund, x.Von, x.Nummer == 0 ? null : x.Am, x.Nummer == 0 ? null : x.WartetAuf, x.BrauchtStand, x.Fertigungsstand, x.StandVon, x.StandAm, x.Storno,
            positionen, Sichtbar(vergleich, schluessel), neu.Netto, freigabepflichtig, gruende,
            freigabepflichtig && x.Nummer > 0 && schluessel.Contains(AuftragBerechtigungen.Freigeben) && !DarfNichtFreigeben(x, preisbearbeiter, benutzer.Name), x.FreigabeVon, x.FreigabeAm, offen, schluessel.Contains(AuftragBerechtigungen.PreisSehen) ? hinweise : [],
            schluessel.Contains(AuftragBerechtigungen.Bestaetigen) && (!x.Storno || schluessel.Contains(AuftragBerechtigungen.Stornieren)), Antragswerte.Aus(x.Werte).LaufzeitBis);

    /// <summary>Wer an den Preisen gearbeitet hat, an der Änderung oder schon vor der ersten Bestätigung, gibt sie nicht frei.</summary>
    public static bool DarfNichtFreigeben(AenderungsantragEintrag antrag, IReadOnlyList<string> preisbearbeiter, string name) => antrag.Bearbeiter.Contains(name) || preisbearbeiter.Contains(name);
}
