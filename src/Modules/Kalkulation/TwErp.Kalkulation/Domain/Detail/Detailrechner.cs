using TwErp.Ressourcen.Contracts;
using static TwErp.Kalkulation.Domain.Detail.Elementrechnung;

namespace TwErp.Kalkulation.Domain.Detail;

/// <summary>Die Elementtypen einer Technologie nach Schlüssel.</summary>
public sealed class Elementkatalog
{
    private readonly Dictionary<string, IBearbeitungselement> _typen;

    private readonly Dictionary<string, IReadOnlyList<Parameterdefinition>> _parameter;

    public Elementkatalog(IEnumerable<IBearbeitungselement> typen)
    {
        ArgumentNullException.ThrowIfNull(typen);
        _typen = typen.ToDictionary(t => t.Typ, StringComparer.Ordinal);
        Typen = [.. _typen.Values];
        _parameter = Typen.ToDictionary(t => t.Typ, t => EigeneAnzahl(t) ? t.Parameter : (IReadOnlyList<Parameterdefinition>)[.. Mit(t.Parameter)], StringComparer.Ordinal);
    }

    /// <summary>Name des Anzahlfelds; Typen ohne eigenes rechnet der Rechner mal Anzahl (th, Schnitte, tn), Rüsten einmal.</summary>
    public const string Anzahl = "anzahl";

    /// <summary>Allgemeines Feld „Anzahl“ für Typen, die es nicht selbst haben (z. B. 2 gleiche Einstiche).</summary>
    public static Parameterdefinition Anzahlparameter { get; } =
        new(Anzahl, "Anzahl", "Stk", Parametertyp.Ganzzahl, 1m, 1m, 999m, Hinweis: "gleiche Elemente");

    public IReadOnlyList<IBearbeitungselement> Typen { get; }

    public IBearbeitungselement? Finde(string? typ) => typ is not null && _typen.TryGetValue(typ, out var t) ? t : null;

    /// <summary>Eingabefelder des Typs einschließlich der allgemeinen Anzahl.</summary>
    public IReadOnlyList<Parameterdefinition> ParameterVon(IBearbeitungselement typ) =>
        _parameter.TryGetValue(typ.Typ, out var p) ? p : typ.Parameter;

    /// <summary>Der Typ rechnet die Anzahl selbst (z. B. Bohren: Anzahl Bohrungen, Planzeit: je Stück).</summary>
    public static bool EigeneAnzahl(IBearbeitungselement typ) => typ.Parameter.Any(p => p.Name == Anzahl);

    public IReadOnlyList<Elementtypinfo> Beschreibungen() =>
        [.. Typen.Select(t => new Elementtypinfo(t.Typ, t.Kuerzel, t.Bezeichnung, t.Gruppe, ParameterVon(t)))];

    /// <summary>Anzahl ans Ende der Geometrie, vor die Schnittwerte.</summary>
    private static IEnumerable<Parameterdefinition> Mit(IReadOnlyList<Parameterdefinition> parameter)
    {
        var index = parameter.ToList().FindIndex(p => p.Gruppe != "Geometrie");
        return index < 0 ? [.. parameter, Anzahlparameter] : [.. parameter.Take(index), Anzahlparameter, .. parameter.Skip(index)];
    }
}

/// <summary>
/// Rechnet eine Detailkalkulation: je Aufspannung den Werkstückwechsel (Pflicht) und Rüstanteil, je Element th,
/// Schnitte (· Nebenzeit je Schnitt) und Rüstanteil, dazu Werkzeugwechsel über alle Aufspannungen.
/// te = (Σth · Kalibrierfaktor + Σtn) · (1 + zv), tr = Grundrüsten + Werkzeuge · tr je Werkzeug + Σ Rüstanteile.
/// Vorgaben: Eingabe im Kopf vor Arbeitsplatz vor Standard. Schnittwerte: Stand vom Übernehmen vor aktueller Tabelle.
/// Elementzeiten werden auf 0,0001 min, te und tr auf 0,01 min gerundet (kaufmännisch).
/// </summary>
public static class Detailrechner
{
    public const decimal Pi = 3.14159265358979323846m;

    /// <summary>Wechselzeit, wenn der Arbeitsplatz keine hat.</summary>
    public const decimal StandardWerkzeugwechselS = 5m;

    public const decimal StandardVerteilzeitProzent = 10m;

    public const decimal StandardGrundruestzeitMin = 30m;

    public const decimal StandardRuestzeitJeWerkzeugMin = 5m;

    public const decimal StandardNebenzeitJeSchnittS = 2m;

    public const decimal MinKalibrierfaktor = 0.5m;

    public const decimal MaxKalibrierfaktor = 2m;

    public const int MaxElemente = 200;

    /// <summary>Höchstzahl gespeicherter Schnittwerte im Stand (je Bearbeitung und Gruppe eine Zeile).</summary>
    public const int MaxSchnittwertstand = 100;

    public const int MaxAufspannungen = 20;

    public const int MaxKopfwerte = 50;

    /// <summary>Obergrenze für den Werkstückwechsel je Aufspannung (1 Stunde).</summary>
    public const decimal MaxWerkstueckwechselS = 3600m;

    /// <summary>
    /// Rechnet mit dem Baustein der Technologie; ohne Baustein ein nicht rechenbares Ergebnis mit verständlicher Meldung (das
    /// gespeicherte Detail bleibt lesbar). Ohne <paramref name="werte"/> gelten die mitgelieferten Richtwerte.
    /// </summary>
    public static Detailergebnis Berechne(Detailauftrag auftrag, Maschinendaten? maschine = null, ISchnittwertquelle? werte = null, Detailtechnologien? technologien = null)
    {
        ArgumentNullException.ThrowIfNull(auftrag);
        maschine ??= Maschinendaten.Keine;
        technologien ??= Detailtechnologien.Standard;
        var quelle = werte as IRichtwertquelle ?? new Richtwertbestand(werte ?? Schnittwerte.Richtwertquelle, technologien: technologien.Alle);
        return technologien.Finde(auftrag.Technologie)?.Berechne(auftrag, maschine, quelle)
            ?? new Detailergebnis([], [], 0m, 0m, 0, 0m, 0m, 0, 0m, 0m, false, [], [new Meldung(Schwere.Fehler, Detailtechnologien.OhneBaustein(auftrag.Technologie), null, "technologie")],
                maschine, auftrag.Regelwerk, [], [], [], auftrag.Technologie, 0m, 0m, null, [], []);
    }

    /// <summary>
    /// Gemeinsamer Rahmen aller Technologien: Vorgaben, Gliederung, Elemente der Technologie, Werkzeugwechsel, Summen,
    /// Maschinen- und Personenzeit. Die Rechenregeln stehen in den Elementen, die Kopfprüfung in der Technologie.
    /// </summary>
    public static Detailergebnis Rahmen(IDetailtechnologie technologie, Detailauftrag auftrag, Maschinendaten maschine, IRichtwertquelle werte)
    {
        ArgumentNullException.ThrowIfNull(technologie);
        ArgumentNullException.ThrowIfNull(auftrag);
        ArgumentNullException.ThrowIfNull(maschine);
        ArgumentNullException.ThrowIfNull(werte);
        var kopf = auftrag.Kopf ?? Detailkopf.Leer;
        var meldungen = technologie.PruefeKopf(kopf).ToList();
        if (maschine.Technologien is { Count: > 0 } technologienAmPlatz && !technologienAmPlatz.Contains(technologie.Kennung))
        {
            var namen = string.Join(", ", technologienAmPlatz.Select(k => Technologie.Finde(k)?.Bezeichnung ?? k));
            meldungen.Add(new Meldung(Schwere.Warnung, $"Das Detail ({technologie.Bezeichnung}) passt nicht zum {maschine.Herkunft ?? "Arbeitsplatz"} ({namen}): Technologie wechseln oder Arbeitsplatz prüfen.", null, "technologie"));
        }
        var platz = maschine.Vorgaben ?? Arbeitsplatzvorgaben.Keine;
        var platzName = maschine.Herkunft ?? "Arbeitsplatz";
        var vorgaben = new List<Vorgabewert>();
        var protokoll = new Wertprotokoll(auftrag.Schnittwertstand, auftrag.Richtwertstand, werte);
        var teilung = technologie.Teilung(kopf);
        decimal Vorgabe(string feld, decimal? eingabe, decimal? amPlatz, decimal standard)
        {
            var vorgabe = amPlatz is { } p ? new Zeitvorschlag(p, platzName) : (eingabe is null ? technologie.Vorschlag(feld, kopf, protokoll) : technologie.Vorschlag(feld, kopf, werte)) ?? new Zeitvorschlag(standard, "Standard");
            var v = new Vorgabewert(feld, eingabe ?? vorgabe.Wert, eingabe is null ? vorgabe.Herkunft : "Eingabe", vorgabe.Wert, vorgabe.Herkunft);
            vorgaben.Add(v);
            return v.Wert!.Value;
        }
        var zvProzent = Vorgabe("verteilzeitProzent", kopf.VerteilzeitProzent, platz.VerteilzeitProzent, StandardVerteilzeitProzent);
        var grundruesten = Vorgabe("grundruestzeitMin", kopf.GrundruestzeitMin, platz.GrundruestzeitMin, StandardGrundruestzeitMin);
        var jeWerkzeug = Vorgabe("ruestzeitJeWerkzeugMin", kopf.RuestzeitJeWerkzeugMin, platz.RuestzeitJeWerkzeugMin, StandardRuestzeitJeWerkzeugMin);
        var jeSchnitt = Vorgabe("nebenzeitJeSchnittS", kopf.NebenzeitJeSchnittS, platz.NebenzeitJeSchnittS, StandardNebenzeitJeSchnittS);
        var kalibrier = Vorgabe("kalibrierfaktor", null, platz.Kalibrierfaktor, 1m);
        // Werkstückwechsel: Vorgabe je Werkstück (Zuschnitt), die Eingabe gilt für die ganze Aufspannung.
        var jeWerkstueck = platz.WerkstueckwechselS is { } wp
            ? new Zeitvorschlag(wp, platzName)
            : technologie.Vorschlag("werkstueckwechselS", kopf, auftrag.Aufspannungen?.Any(a => a?.WerkstueckwechselS is null) == true ? protokoll : werte);
        var wechselQuelle = jeWerkstueck is { } jw ? teilung.Zuschnitte > 1 ? $"{jw.Herkunft}, {Z(jw.Wert, 1)} s · {teilung.Zuschnitte} Zuschnitte" : jw.Herkunft : "fehlt";
        var wechselJeAufspannung = jeWerkstueck?.Wert * teilung.Zuschnitte;
        vorgaben.Add(new Vorgabewert("werkstueckwechselS", wechselJeAufspannung, wechselQuelle, wechselJeAufspannung, wechselQuelle));
        var elemente = new List<Elementergebnis>();
        var aufspannungen = auftrag.Aufspannungen ?? [];
        var rechenweg = new List<string>();
        var spannErgebnisse = new List<Aufspannungsergebnis>();
        var position = 0;
        var wechselStueck = 0m;
        var ruestSpannen = 0m;
        var jeTeil = teilung.Teile > 1 ? $" / {teilung.Teile} Teile" : "";
        if (teilung.Teile > 1)
        {
            rechenweg.Add($"Teile je Aufspannung = Zuschnitte je Aufspannung · Teile je Zuschnitt = {teilung.Zuschnitte} · {teilung.TeileJeZuschnitt} = {teilung.Teile}; Werkstück- und Werkzeugwechsel verteilen sich darauf");
        }

        foreach (var (a, nr) in aufspannungen.Select((a, i) => (a, i + 1)))
        {
            var bezeichnung = string.IsNullOrWhiteSpace(a?.Bezeichnung) ? $"{technologie.Gliederung.Bezeichnung} {nr}" : a.Bezeichnung.Trim();
            var eigene = (a?.Elemente ?? []).Select(e => Element(++position, nr, e, kopf, jeSchnitt, maschine, protokoll, technologie)).ToList();
            elemente.AddRange(eigene);
            var wechselMin = 0m;
            var wechselVorgabe = a?.WerkstueckwechselS is null && wechselJeAufspannung is not null;
            if ((a?.WerkstueckwechselS ?? wechselJeAufspannung) is not { } ws)
            {
                meldungen.Add(new Meldung(Schwere.Fehler, $"{bezeichnung}: {technologie.Gliederung.Wechsel} fehlt (Spannen und Entnehmen bzw. Umspannen; Handbeladung oft 15–40 s) – eintragen oder am Arbeitsplatz vorgeben (CR02).", null, "werkstueckwechselS", nr));
            }
            else if (ws is < 0m or > MaxWerkstueckwechselS)
            {
                meldungen.Add(new Meldung(Schwere.Fehler, $"{bezeichnung}: Werkstückwechsel muss zwischen 0 und {Z(MaxWerkstueckwechselS)} s liegen.", null, "werkstueckwechselS", nr));
            }
            else
            {
                if (ws == 0m)
                {
                    meldungen.Add(new Meldung(Schwere.Warnung, $"{bezeichnung}: Werkstückwechsel 0 s – nur richtig bei Stangenlader oder Roboter ohne Stillstand.", null, "werkstueckwechselS", nr));
                }
                wechselMin = Math.Round(ws / 60m / teilung.Teile, 4, MidpointRounding.AwayFromZero);
                rechenweg.Add($"{bezeichnung}: Werkstückwechsel {(nr == 1 ? "(Spannen und Entnehmen)" : "(Umspannen)")} = {Z(ws, 1)} s{(wechselVorgabe ? $" (Vorgabe {wechselQuelle})" : "")}{jeTeil} = {Z(wechselMin, 3)} min");
            }
            var ruest = a?.RuestzeitMin ?? 0m;
            if (ruest < 0m)
            {
                meldungen.Add(new Meldung(Schwere.Fehler, $"{bezeichnung}: Rüstanteil darf nicht negativ sein.", null, "ruestzeitMin", nr));
                ruest = 0m;
            }
            wechselStueck += wechselMin;
            ruestSpannen += ruest;
            var ok = eigene.Where(e => e.Rechenbar).ToList();
            spannErgebnisse.Add(new Aufspannungsergebnis(nr, bezeichnung, wechselMin, ruest, ok.Sum(e => e.ThMin), ok.Sum(e => e.TnMin) + wechselMin));
        }

        var rechenbare = elemente.Where(e => e.Rechenbar).ToList();
        var thElemente = rechenbare.Sum(e => e.ThMin);
        var th = Math.Round(thElemente * kalibrier, 4, MidpointRounding.AwayFromZero);
        var tnElemente = rechenbare.Sum(e => e.TnMin);
        var werkzeuge = rechenbare.Select(e => e.Werkzeug).Where(w => !string.IsNullOrWhiteSpace(w)).Select(w => w!.Trim()).ToList();
        var verschiedene = werkzeuge.Distinct(StringComparer.OrdinalIgnoreCase).Count();
        var wechsel = verschiedene <= 1 ? 0 : werkzeuge.Where((w, i) => !string.Equals(w, werkzeuge[(i + werkzeuge.Count - 1) % werkzeuge.Count], StringComparison.OrdinalIgnoreCase)).Count();
        var wzwVorschlag = maschine.WerkzeugwechselS is null ? technologie.Vorschlag("werkzeugwechselS", kopf, protokoll) : null;
        var wzwS = maschine.WerkzeugwechselS ?? wzwVorschlag?.Wert ?? StandardWerkzeugwechselS;
        var wzwMin = Math.Round(wechsel * wzwS / 60m / teilung.Teile, 4, MidpointRounding.AwayFromZero);
        var tn = tnElemente + wzwMin + wechselStueck;
        var zv = zvProzent / 100m;
        var te = Math.Round((th + tn) * (1m + zv), 2, MidpointRounding.AwayFromZero);
        var trAnteile = rechenbare.Sum(e => e.TrAnteilMin) + ruestSpannen;
        var tr = Math.Round(grundruesten + verschiedene * jeWerkzeug + trAnteile, 2, MidpointRounding.AwayFromZero);

        string Quelle(string feld) => vorgaben.First(v => v.Feld == feld).Herkunft is var h && h != "Eingabe" ? $" ({h})" : "";
        rechenweg.AddRange(
        [
            kalibrier == 1m
                ? $"th = Σ th der Elemente = {Z(th, 3)} min"
                : $"th = Σ th der Elemente · Kalibrierfaktor = {Z(thElemente, 3)} · {Z(kalibrier, 2)} ({platzName}) = {Z(th, 3)} min",
            $"Werkzeugwechsel je Stück = {wechsel} · {Z(wzwS, 1)} s{(maschine.WerkzeugwechselS is null ? $" ({wzwVorschlag?.Herkunft ?? "Vorgabe"})" : $" ({maschine.Herkunft})")}{jeTeil} = {Z(wzwMin, 3)} min",
            $"tn = Σ tn der Elemente + Werkzeugwechsel + Werkstückwechsel = {Z(tnElemente, 3)} + {Z(wzwMin, 3)} + {Z(wechselStueck, 3)} = {Z(tn, 3)} min",
            $"te = (th + tn) · (1 + zv) = ({Z(th, 3)} + {Z(tn, 3)}) · (1 + {Z(zvProzent, 1)} %{Quelle("verteilzeitProzent")}) = {Z(te, 2)} min",
            $"tr = Grundrüsten + Werkzeuge · tr je Werkzeug + Rüstanteile (Bausteine, Aufspannungen) = {Z(grundruesten)}{Quelle("grundruestzeitMin")} + {verschiedene} · {Z(jeWerkzeug)}{Quelle("ruestzeitJeWerkzeugMin")} + {Z(trAnteile)} = {Z(tr, 2)} min",
        ]);

        // Personenzeit: Hauptzeit mal Personen am Element, Nebenzeiten immer mit Person. Trennt die Technologie nicht, gilt eine Person.
        var thPerson = technologie.TrenntPersonenzeit ? Math.Round(rechenbare.Sum(e => e.ThMin * e.PersonenanteilTh) * kalibrier, 4, MidpointRounding.AwayFromZero) : th;
        var personenzeit = Math.Round((thPerson + tn) * (1m + zv), 2, MidpointRounding.AwayFromZero);
        decimal? bedienanteil = !technologie.TrenntPersonenzeit ? null : th + tn == 0m ? 1m : Math.Round((thPerson + tn) / (th + tn), 4, MidpointRounding.AwayFromZero);
        if (bedienanteil is { } anteil)
        {
            rechenweg.Add($"Personenzeit = (th mit Person + tn) · (1 + zv) = ({Z(thPerson, 3)} + {Z(tn, 3)}) · (1 + {Z(zvProzent, 1)} %) = {Z(personenzeit, 2)} min; Bedienanteil = Personenzeit / Maschinenzeit = {Z(anteil, 4)}");
        }
        if (kalibrier is < MinKalibrierfaktor or > MaxKalibrierfaktor)
        {
            meldungen.Add(new Meldung(Schwere.Warnung, $"Kalibrierfaktor {Z(kalibrier, 2)} ({platzName}) liegt außerhalb {Z(MinKalibrierfaktor, 1)}–{Z(MaxKalibrierfaktor, 1)}: Arbeitsplatz prüfen.", null, "kalibrierfaktor"));
        }

        // Drehzahlgrenze: am Element einzeln (Rechenweg), in der Summe eine Meldung statt einer je Schnitt.
        meldungen.AddRange(elemente.SelectMany(e => e.Meldungen).Where(m => m.Parameter is not (Elementrechnung.NMax or Elementrechnung.KopfFehlt)));
        var begrenzt = elemente.Where(e => e.Meldungen.Any(m => m.Parameter == Elementrechnung.NMax)).Select(e => e.Position).ToList();
        if (begrenzt.Count > 0 && maschine.DrehzahlMax is { } nMax)
        {
            meldungen.Add(new Meldung(Schwere.Warnung, $"n max {N(nMax)} 1/min ({maschine.Herkunft}) begrenzt die Drehzahl bei Element {string.Join(", ", begrenzt)}; gerechnet mit n max (Rechenweg am Element).", null, Elementrechnung.NMax));
        }
        if (aufspannungen.Count == 0)
        {
            meldungen.Add(new Meldung(Schwere.Fehler, "Keine Aufspannung: mindestens eine Aufspannung mit Werkstückwechsel anlegen."));
        }
        else if (elemente.Count == 0)
        {
            meldungen.Add(new Meldung(Schwere.Warnung, "Noch kein Element: Bearbeitung als Elemente eintragen (Einfg)."));
        }
        var rechenbar = !meldungen.Any(m => m.Schwere == Schwere.Fehler);
        return new Detailergebnis(spannErgebnisse, elemente, th, tn, wechsel, wzwMin, wechselStueck, verschiedene, te, tr, rechenbar, rechenweg, meldungen, maschine, technologie.Regelwerk,
            vorgaben, protokoll.VerwendeteSchnittwerte, protokoll.Schnittwertaenderungen(), technologie.Kennung, te, personenzeit, bedienanteil,
            protokoll.VerwendeteRichtwerte, protokoll.Richtwertaenderungen(technologie.Tabellen));
    }

    /// <summary>Formale Prüfung vor dem Speichern (Rechenfehler sind erlaubt, die Arbeit darf unfertig sein).</summary>
    public static string? PruefeFormal(Detailauftrag? detail, Detailtechnologien? technologien = null)
    {
        if (detail is null)
        {
            return null;
        }
        technologien ??= Detailtechnologien.Standard;
        if (technologien.Finde(detail.Technologie) is not { } technologie)
        {
            return Detailtechnologien.OhneBaustein(detail.Technologie);
        }
        if (detail.Regelwerk < 1 || detail.Regelwerk > technologie.Regelwerk)
        {
            return $"Regelwerk {detail.Regelwerk} gibt es für {technologie.Bezeichnung} nicht (aktuell {technologie.Regelwerk}).";
        }
        if (detail.Kopf is null || detail.Aufspannungen is null || detail.Aufspannungen.Any(a => a?.Elemente is null))
        {
            return "Die Detailkalkulation braucht Kopf und Aufspannungen mit Elementliste (sie darf leer sein).";
        }
        if (detail.Kopf.Werte.Count > MaxKopfwerte || detail.Kopf.Auswahl.Count > MaxKopfwerte || detail.Kopf.Auswahl.Values.Any(w => w?.Length > 100))
        {
            return $"Der Kopf hat höchstens {MaxKopfwerte} Werte und Auswahlen mit höchstens 100 Zeichen.";
        }
        if (detail.Aufspannungen.Count > MaxAufspannungen)
        {
            return $"Eine Detailkalkulation hat höchstens {MaxAufspannungen} Aufspannungen.";
        }
        if (detail.Aufspannungen.Any(a => a.Bezeichnung?.Length > 100))
        {
            return "Die Bezeichnung einer Aufspannung hat höchstens 100 Zeichen.";
        }
        if (PruefeStand(detail.Schnittwertstand) is { } stand)
        {
            return stand;
        }
        if (detail.Richtwertstand is { } richtwerte && (richtwerte.Count > MaxSchnittwertstand || richtwerte.Any(z => z?.Schluessel is null || z.Werte is null || z.Technologie != detail.Technologie || technologie.Tabellen.All(t => t.Kennung != z.Tabelle))))
        {
            return "Der Richtwertstand enthält eine ungültige Zeile (Technologie, Tabelle oder Schlüssel).";
        }
        return PruefeElemente(detail.Aufspannungen.SelectMany(a => a.Elemente).ToList(), technologie.Elemente.Finde);
    }

    /// <summary>Stand der Schnittwerte: bekannte Schlüssel, je Schlüssel eine Zeile, Werte im Pflegebereich.</summary>
    private static string? PruefeStand(IReadOnlyList<Schnittwert>? stand)
    {
        if (stand is null)
        {
            return null;
        }
        if (stand.Count > MaxSchnittwertstand)
        {
            return $"Der Schnittwertstand hat höchstens {MaxSchnittwertstand} Zeilen.";
        }
        if (stand.Any(z => z is null || Schnittwerte.Gruppe(z.Werkstoffgruppe ?? "") is null || Schnittwerte.FindeBearbeitung(z.Bearbeitung ?? "") is null
            || !Schnittwerte.Schneidstoffe.Contains(z.Schneidstoff ?? "") || z.VcMMin is < 1m or > 2000m))
        {
            return "Der Schnittwertstand enthält eine ungültige Zeile (Werkstoffgruppe, Bearbeitung, Schneidstoff oder vc).";
        }
        return stand.GroupBy(z => (z.Werkstoffgruppe.ToUpperInvariant(), z.Bearbeitung.ToLowerInvariant(), z.Schneidstoff.ToUpperInvariant())).Any(g => g.Count() > 1)
            ? "Der Schnittwertstand enthält eine Zeile doppelt."
            : null;
    }

    /// <summary>Formale Prüfung einer Elementliste: im Detail nur Elemente der Technologie, im Baustein die aller Technologien.</summary>
    public static string? PruefeElemente(IReadOnlyList<Elementeingabe> elemente, Func<string?, IBearbeitungselement?> finde)
    {
        ArgumentNullException.ThrowIfNull(finde);
        return elemente switch
        {
            { Count: > MaxElemente } => $"Eine Detailkalkulation hat höchstens {MaxElemente} Elemente.",
            _ when elemente.FirstOrDefault(e => e is null || finde(e.Typ) is null) is { } e => $"Elementtyp „{e?.Typ}“ ist unbekannt.",
            _ when elemente.Any(e => e.Bezeichnung?.Length > 100 || e.Werkzeug?.Length > 100) => "Bezeichnung und Werkzeug eines Elements haben höchstens 100 Zeichen.",
            _ => null,
        };
    }

    private static Elementergebnis Element(int position, int aufspannung, Elementeingabe eingabe, Detailkopf kopf, decimal jeSchnittS, Maschinendaten maschine, IRichtwertquelle quelle, IDetailtechnologie technologie)
    {
        var katalog = technologie.Elemente;
        var typ = katalog.Finde(eingabe?.Typ);
        if (eingabe is null || typ is null)
        {
            var text = $"Elementtyp „{eingabe?.Typ}“ ist unbekannt.";
            return new Elementergebnis(position, aufspannung, eingabe?.Typ ?? "", "?", eingabe?.Bezeichnung ?? "", null, 0m, 0m, 0m, 0, false, [], [new Meldung(Schwere.Fehler, text, position)]);
        }

        var r = new Elementrechnung(position, typ, katalog.ParameterVon(typ), eingabe, kopf, maschine, quelle, technologie.Kennung);
        PruefeWerte(r);
        Elementzeiten zeiten = new(0m, 0);
        string? werkzeug = null;
        if (!r.HatFehler)
        {
            try
            {
                zeiten = typ.Berechne(r);
                werkzeug = string.IsNullOrWhiteSpace(eingabe.Werkzeug) ? typ.Werkzeugvorschlag(r) : eingabe.Werkzeug.Trim();
                if (!r.HatFehler)
                {
                    typ.PruefeMasse(r, new Rohteilgrenzen(r, lageFrei: aufspannung > 1 || kopf.Gewaehlt(Fraestechnologie.Achsen) == Fraestechnologie.Angestellt));
                }
            }
            catch (ArithmeticException)
            {
                // Leere Felder rechnen mit 0; dann steht die Ursache schon am Feld. Nur dieses Element fällt aus, die übrigen Zeiten bleiben.
                if (!r.HatFehler)
                {
                    r.Fehler("Mit diesen Werten nicht rechenbar: Maße und Schnittwerte prüfen.");
                }
            }
        }

        // Allgemeine Anzahl (Typen ohne eigene): th, Schnitte und Nebenzeit mal Anzahl, Rüstanteil einmal je Los.
        if (!r.HatFehler && !Elementkatalog.EigeneAnzahl(typ) && (int)r.Wert(Elementkatalog.Anzahl) is var anzahl and > 1)
        {
            r.Schritt($"× Anzahl {anzahl}: th = {Z(zeiten.ThMin, 4)} · {anzahl} = {Z(zeiten.ThMin * anzahl, 4)} min, Schnitte = {zeiten.Schnitte} · {anzahl} = {zeiten.Schnitte * anzahl}");
            zeiten = zeiten with { ThMin = zeiten.ThMin * anzahl, Schnitte = zeiten.Schnitte * anzahl, TnZusatzMin = zeiten.TnZusatzMin * anzahl };
        }

        // Mehrere Teile teilen sich das Element (ganzer Zuschnitt, Schwenken je Aufspannung): th und tn je Teil.
        var teiler = Math.Max(1, zeiten.Teiler);
        if (!r.HatFehler && teiler > 1)
        {
            r.Schritt($"einmal für {teiler} {zeiten.Teilerart}: th je Teil = {Z(zeiten.ThMin, 4)} / {teiler} = {Z(zeiten.ThMin / teiler, 4)} min");
            zeiten = zeiten with { ThMin = zeiten.ThMin / teiler, TnZusatzMin = zeiten.TnZusatzMin / teiler };
        }

        var ok = !r.HatFehler;
        var th = ok ? Math.Round(zeiten.ThMin, 4, MidpointRounding.AwayFromZero) : 0m;
        var tnSchnitte = zeiten.Schnitte * jeSchnittS / 60m / teiler;
        var tn = ok ? Math.Round(tnSchnitte + zeiten.TnZusatzMin, 4, MidpointRounding.AwayFromZero) : 0m;
        if (ok && zeiten.Schnitte > 0)
        {
            r.Schritt($"tn = Schnitte · Nebenzeit je Schnitt = {zeiten.Schnitte} · {Z(jeSchnittS, 1)} s{(teiler > 1 ? $" / {teiler}" : "")} = {Z(tnSchnitte, 3)} min");
        }
        var bezeichnung = string.IsNullOrWhiteSpace(eingabe.Bezeichnung) ? typ.Bezeichnung : eingabe.Bezeichnung.Trim();
        return new Elementergebnis(position, aufspannung, typ.Typ, typ.Kuerzel, bezeichnung, werkzeug, th, tn, ok ? zeiten.TrAnteilMin : 0m, ok ? zeiten.Schnitte : 0, ok, [.. r.Rechenweg], [.. r.Meldungen], ok ? zeiten.PersonenanteilTh : 1m);
    }

    /// <summary>Grenzen und Ganzzahligkeit der eingegebenen Werte laut Schema.</summary>
    private static void PruefeWerte(Elementrechnung r)
    {
        foreach (var p in r.Parameter)
        {
            if (r.Optional(p.Name) is not { } w)
            {
                continue;
            }
            if ((p.Min is { } min && w < min) || (p.Max is { } max && w > max))
            {
                r.Fehler($"{p.Bezeichnung} muss zwischen {Z(p.Min ?? 0m)} und {Z(p.Max ?? 0m)}{(p.Einheit is null ? "" : " " + p.Einheit)} liegen.", p.Name);
            }
            else if (p.Typ != Parametertyp.Zahl && w != decimal.Truncate(w))
            {
                r.Fehler($"{p.Bezeichnung} muss eine ganze Zahl sein.", p.Name);
            }
        }
    }

    /// <summary>Zeitvorgaben im Kopf: Verteilzeit 0–100 %, Rüst- und Nebenzeiten nicht negativ.</summary>
    public static IReadOnlyList<Meldung> PruefeZeiten(Detailkopf kopf)
    {
        ArgumentNullException.ThrowIfNull(kopf);
        var m = new List<Meldung>();
        if (kopf.VerteilzeitProzent is < 0m or > 100m)
        {
            m.Add(new Meldung(Schwere.Fehler, "Verteilzeitzuschlag muss zwischen 0 und 100 % liegen.", null, "verteilzeitProzent"));
        }
        if (kopf.GrundruestzeitMin < 0m || kopf.RuestzeitJeWerkzeugMin < 0m || kopf.NebenzeitJeSchnittS < 0m)
        {
            m.Add(new Meldung(Schwere.Fehler, "Rüst- und Nebenzeiten dürfen nicht negativ sein.", null, "grundruestzeitMin"));
        }
        return m;
    }
}
