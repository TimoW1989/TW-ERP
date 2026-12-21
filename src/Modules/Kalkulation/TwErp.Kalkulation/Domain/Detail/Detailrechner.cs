using static TwErp.Kalkulation.Domain.Detail.Elementrechnung;

namespace TwErp.Kalkulation.Domain.Detail;

/// <summary>Die verfügbaren Elementtypen (Plug-ins) nach Schlüssel.</summary>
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
        [.. Typen.Select(t => new Elementtypinfo(t.Typ, t.Kuerzel, t.Bezeichnung, t.Technologie, ParameterVon(t)))];

    /// <summary>Anzahl ans Ende der Geometrie, vor die Schnittwerte.</summary>
    private static IEnumerable<Parameterdefinition> Mit(IReadOnlyList<Parameterdefinition> parameter)
    {
        var index = parameter.ToList().FindIndex(p => p.Gruppe != "Geometrie");
        return index < 0 ? [.. parameter, Anzahlparameter] : [.. parameter.Take(index), Anzahlparameter, .. parameter.Skip(index)];
    }

    /// <summary>Etappe 1: Drehen, Bohren/Gewinde, Planzeitbausteine.</summary>
    public static IReadOnlyList<IBearbeitungselement> Standardtypen() =>
    [
        new Plandrehen(),
        new Laengsdrehen(),
        new Ausdrehen(),
        new Kegeldrehen(),
        new Einstich(),
        new Fase(),
        new Gewindedrehen(),
        new Bohren(zentrisch: true),
        new Abstechen(),
        new Bohren(zentrisch: false),
        new Senken(),
        new Reiben(),
        new Gewindebohren(formen: false),
        new Gewindebohren(formen: true),
        new Planzeitbaustein(),
    ];

    public static Elementkatalog Standard { get; } = new(Standardtypen());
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
    /// <summary>Version der Formeln; steigt, wenn sich eine Rechenregel ändert (gespeichert mit dem Detail).</summary>
    public const int Regelwerk = 2;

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

    /// <summary>Obergrenze für den Werkstückwechsel je Aufspannung (1 Stunde).</summary>
    public const decimal MaxWerkstueckwechselS = 3600m;

    public static Detailergebnis Berechne(Detailauftrag auftrag, Maschinendaten? maschine = null, ISchnittwertquelle? schnittwerte = null, Elementkatalog? katalog = null)
    {
        ArgumentNullException.ThrowIfNull(auftrag);
        maschine ??= Maschinendaten.Keine;
        var aktuell = schnittwerte ?? Schnittwerte.Richtwertquelle;
        katalog ??= Elementkatalog.Standard;
        var kopf = auftrag.Kopf ?? new Detailkopf();
        var meldungen = PruefeKopf(kopf);
        var platz = maschine.Vorgaben ?? Arbeitsplatzvorgaben.Keine;
        var platzName = maschine.Herkunft ?? "Arbeitsplatz";
        var vorgaben = new List<Vorgabewert>();
        decimal Vorgabe(string feld, decimal? eingabe, decimal? amPlatz, decimal standard)
        {
            var v = eingabe is { } e ? new Vorgabewert(feld, e, "Eingabe") : amPlatz is { } p ? new Vorgabewert(feld, p, platzName) : new Vorgabewert(feld, standard, "Standard");
            vorgaben.Add(v);
            return v.Wert!.Value;
        }
        var zvProzent = Vorgabe("verteilzeitProzent", kopf.VerteilzeitProzent, platz.VerteilzeitProzent, StandardVerteilzeitProzent);
        var grundruesten = Vorgabe("grundruestzeitMin", kopf.GrundruestzeitMin, platz.GrundruestzeitMin, StandardGrundruestzeitMin);
        var jeWerkzeug = Vorgabe("ruestzeitJeWerkzeugMin", kopf.RuestzeitJeWerkzeugMin, platz.RuestzeitJeWerkzeugMin, StandardRuestzeitJeWerkzeugMin);
        var jeSchnitt = Vorgabe("nebenzeitJeSchnittS", kopf.NebenzeitJeSchnittS, platz.NebenzeitJeSchnittS, StandardNebenzeitJeSchnittS);
        var kalibrier = Vorgabe("kalibrierfaktor", null, platz.Kalibrierfaktor, 1m);
        vorgaben.Add(new Vorgabewert("werkstueckwechselS", platz.WerkstueckwechselS, platz.WerkstueckwechselS is null ? "fehlt" : platzName));
        var protokoll = new Schnittwertprotokoll(auftrag.Schnittwertstand, aktuell);
        var elemente = new List<Elementergebnis>();
        var aufspannungen = auftrag.Aufspannungen ?? [];
        var rechenweg = new List<string>();
        var spannErgebnisse = new List<Aufspannungsergebnis>();
        var position = 0;
        var wechselStueck = 0m;
        var ruestSpannen = 0m;

        foreach (var (a, nr) in aufspannungen.Select((a, i) => (a, i + 1)))
        {
            var bezeichnung = string.IsNullOrWhiteSpace(a?.Bezeichnung) ? $"Aufspannung {nr}" : a.Bezeichnung.Trim();
            var eigene = (a?.Elemente ?? []).Select(e => Element(++position, nr, e, kopf, jeSchnitt, maschine, protokoll, katalog)).ToList();
            elemente.AddRange(eigene);
            var wechselMin = 0m;
            var wechselVorgabe = a?.WerkstueckwechselS is null && platz.WerkstueckwechselS is not null;
            if ((a?.WerkstueckwechselS ?? platz.WerkstueckwechselS) is not { } ws)
            {
                meldungen.Add(new Meldung(Schwere.Fehler, $"{bezeichnung}: Werkstückwechsel je Stück fehlt (Spannen und Entnehmen bzw. Umspannen; Handbeladung oft 15–40 s) – eintragen oder am Arbeitsplatz vorgeben (CR02).", null, "werkstueckwechselS", nr));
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
                wechselMin = Math.Round(ws / 60m, 4, MidpointRounding.AwayFromZero);
                rechenweg.Add($"{bezeichnung}: Werkstückwechsel {(nr == 1 ? "(Spannen und Entnehmen)" : "(Umspannen)")} = {Z(ws, 1)} s{(wechselVorgabe ? $" (Vorgabe {platzName})" : "")} = {Z(wechselMin, 3)} min");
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
        var wzwS = maschine.WerkzeugwechselS ?? StandardWerkzeugwechselS;
        var wzwMin = Math.Round(wechsel * wzwS / 60m, 4, MidpointRounding.AwayFromZero);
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
            $"Werkzeugwechsel je Stück = {wechsel} · {Z(wzwS, 1)} s{(maschine.WerkzeugwechselS is null ? " (Vorgabe)" : $" ({maschine.Herkunft})")} = {Z(wzwMin, 3)} min",
            $"tn = Σ tn der Elemente + Werkzeugwechsel + Werkstückwechsel = {Z(tnElemente, 3)} + {Z(wzwMin, 3)} + {Z(wechselStueck, 3)} = {Z(tn, 3)} min",
            $"te = (th + tn) · (1 + zv) = ({Z(th, 3)} + {Z(tn, 3)}) · (1 + {Z(zvProzent, 1)} %{Quelle("verteilzeitProzent")}) = {Z(te, 2)} min",
            $"tr = Grundrüsten + Werkzeuge · tr je Werkzeug + Rüstanteile (Bausteine, Aufspannungen) = {Z(grundruesten)}{Quelle("grundruestzeitMin")} + {verschiedene} · {Z(jeWerkzeug)}{Quelle("ruestzeitJeWerkzeugMin")} + {Z(trAnteile)} = {Z(tr, 2)} min",
        ]);
        if (kalibrier is < MinKalibrierfaktor or > MaxKalibrierfaktor)
        {
            meldungen.Add(new Meldung(Schwere.Warnung, $"Kalibrierfaktor {Z(kalibrier, 2)} ({platzName}) liegt außerhalb {Z(MinKalibrierfaktor, 1)}–{Z(MaxKalibrierfaktor, 1)}: Arbeitsplatz prüfen.", null, "kalibrierfaktor"));
        }

        // Drehzahlgrenze: am Element einzeln (Rechenweg), in der Summe eine Meldung statt einer je Schnitt.
        meldungen.AddRange(elemente.SelectMany(e => e.Meldungen).Where(m => m.Parameter != Elementrechnung.NMax));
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
        return new Detailergebnis(spannErgebnisse, elemente, th, tn, wechsel, wzwMin, wechselStueck, verschiedene, te, tr, rechenbar, rechenweg, meldungen, maschine, Regelwerk,
            vorgaben, protokoll.Verwendet, protokoll.Aenderungen());
    }

    /// <summary>Formale Prüfung vor dem Speichern (Rechenfehler sind erlaubt, die Arbeit darf unfertig sein).</summary>
    public static string? PruefeFormal(Detailauftrag? detail, Elementkatalog? katalog = null)
    {
        katalog ??= Elementkatalog.Standard;
        if (detail is null)
        {
            return null;
        }
        if (detail.Kopf is null || detail.Aufspannungen is null || detail.Aufspannungen.Any(a => a?.Elemente is null))
        {
            return "Die Detailkalkulation braucht Kopf und Aufspannungen mit Elementliste (sie darf leer sein).";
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
        return PruefeElemente(detail.Aufspannungen.SelectMany(a => a.Elemente).ToList(), katalog);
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

    /// <summary>Formale Prüfung einer Elementliste (Detail oder Baustein).</summary>
    public static string? PruefeElemente(IReadOnlyList<Elementeingabe> elemente, Elementkatalog? katalog = null)
    {
        katalog ??= Elementkatalog.Standard;
        return elemente switch
        {
            { Count: > MaxElemente } => $"Eine Detailkalkulation hat höchstens {MaxElemente} Elemente.",
            _ when elemente.FirstOrDefault(e => e is null || katalog.Finde(e.Typ) is null) is { } e => $"Elementtyp „{e?.Typ}“ ist unbekannt.",
            _ when elemente.Any(e => e.Bezeichnung?.Length > 100 || e.Werkzeug?.Length > 100) => "Bezeichnung und Werkzeug eines Elements haben höchstens 100 Zeichen.",
            _ => null,
        };
    }

    private static Elementergebnis Element(int position, int aufspannung, Elementeingabe eingabe, Detailkopf kopf, decimal jeSchnittS, Maschinendaten maschine, ISchnittwertquelle quelle, Elementkatalog katalog)
    {
        var typ = katalog.Finde(eingabe?.Typ);
        if (eingabe is null || typ is null)
        {
            var text = $"Elementtyp „{eingabe?.Typ}“ ist unbekannt.";
            return new Elementergebnis(position, aufspannung, eingabe?.Typ ?? "", "?", eingabe?.Bezeichnung ?? "", null, 0m, 0m, 0m, 0, false, [], [new Meldung(Schwere.Fehler, text, position)]);
        }

        var r = new Elementrechnung(position, typ, katalog.ParameterVon(typ), eingabe, kopf, maschine, quelle);
        PruefeWerte(r);
        Elementzeiten zeiten = new(0m, 0);
        string? werkzeug = null;
        if (!r.HatFehler)
        {
            zeiten = typ.Berechne(r);
            werkzeug = string.IsNullOrWhiteSpace(eingabe.Werkzeug) ? typ.Werkzeugvorschlag(r) : eingabe.Werkzeug.Trim();
        }

        // Allgemeine Anzahl (Typen ohne eigene): th, Schnitte und Nebenzeit mal Anzahl, Rüstanteil einmal je Los.
        if (!r.HatFehler && !Elementkatalog.EigeneAnzahl(typ) && (int)r.Wert(Elementkatalog.Anzahl) is var anzahl and > 1)
        {
            r.Schritt($"× Anzahl {anzahl}: th = {Z(zeiten.ThMin, 4)} · {anzahl} = {Z(zeiten.ThMin * anzahl, 4)} min, Schnitte = {zeiten.Schnitte} · {anzahl} = {zeiten.Schnitte * anzahl}");
            zeiten = zeiten with { ThMin = zeiten.ThMin * anzahl, Schnitte = zeiten.Schnitte * anzahl, TnZusatzMin = zeiten.TnZusatzMin * anzahl };
        }

        var ok = !r.HatFehler;
        var th = ok ? Math.Round(zeiten.ThMin, 4, MidpointRounding.AwayFromZero) : 0m;
        var tnSchnitte = zeiten.Schnitte * jeSchnittS / 60m;
        var tn = ok ? Math.Round(tnSchnitte + zeiten.TnZusatzMin, 4, MidpointRounding.AwayFromZero) : 0m;
        if (ok && zeiten.Schnitte > 0)
        {
            r.Schritt($"tn = Schnitte · Nebenzeit je Schnitt = {zeiten.Schnitte} · {Z(jeSchnittS, 1)} s = {Z(tnSchnitte, 3)} min");
        }
        var bezeichnung = string.IsNullOrWhiteSpace(eingabe.Bezeichnung) ? typ.Bezeichnung : eingabe.Bezeichnung.Trim();
        return new Elementergebnis(position, aufspannung, typ.Typ, typ.Kuerzel, bezeichnung, werkzeug, th, tn, ok ? zeiten.TrAnteilMin : 0m, ok ? zeiten.Schnitte : 0, ok, [.. r.Rechenweg], [.. r.Meldungen]);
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

    private static List<Meldung> PruefeKopf(Detailkopf kopf)
    {
        var m = new List<Meldung>();
        var gruppe = kopf.Werkstoffgruppe ?? "";
        if (Schnittwerte.Gruppe(gruppe) is null)
        {
            var text = Schnittwerte.Abgeloest.TryGetValue(gruppe, out var nachfolger)
                ? $"Werkstoffgruppe {gruppe.ToUpperInvariant()} ist aufgeteilt: {string.Join(", ", Schnittwerte.Werkstoffgruppen.Where(g => g.Kennung.StartsWith(gruppe.ToUpperInvariant(), StringComparison.Ordinal)).Select(g => $"{g.Kennung} {g.Bezeichnung}"))} wählen (bisher entsprach {gruppe.ToUpperInvariant()} der Gruppe {nachfolger})."
                : $"Werkstoffgruppe unbekannt: {string.Join(", ", Schnittwerte.Werkstoffgruppen.Select(g => g.Kennung))} wählen.";
            m.Add(new Meldung(Schwere.Fehler, text, null, "werkstoffgruppe"));
        }
        if (!Schnittwerte.Schneidstoffe.Contains(kopf.Schneidstoff ?? ""))
        {
            m.Add(new Meldung(Schwere.Fehler, "Schneidstoff unbekannt: HM oder HSS wählen.", null, "schneidstoff"));
        }
        if (kopf.VerteilzeitProzent is < 0m or > 100m)
        {
            m.Add(new Meldung(Schwere.Fehler, "Verteilzeitzuschlag muss zwischen 0 und 100 % liegen.", null, "verteilzeitProzent"));
        }
        if (kopf.GrundruestzeitMin < 0m || kopf.RuestzeitJeWerkzeugMin < 0m || kopf.NebenzeitJeSchnittS < 0m)
        {
            m.Add(new Meldung(Schwere.Fehler, "Rüst- und Nebenzeiten dürfen nicht negativ sein.", null, "grundruestzeitMin"));
        }
        if (kopf.AusgangsdurchmesserMm is <= 0m)
        {
            m.Add(new Meldung(Schwere.Fehler, "Ausgangs-Ø muss größer 0 sein.", null, "ausgangsdurchmesserMm"));
        }
        return m;
    }
}

/// <summary>
/// Schnittwertquelle der Rechnung: zuerst der Stand vom Übernehmen, dann die aktuelle Tabelle. Merkt sich die verwendeten
/// Zeilen (neuer Stand beim Übernehmen) und vergleicht den Stand mit der aktuellen Tabelle.
/// </summary>
internal sealed class Schnittwertprotokoll(IReadOnlyList<Schnittwert>? stand, ISchnittwertquelle aktuell) : ISchnittwertquelle
{
    private readonly Dictionary<(string, string, string), Schnittwert> _stand = (stand ?? [])
        .Where(z => z is not null)
        .GroupBy(z => Schluessel(z.Werkstoffgruppe, z.Bearbeitung, z.Schneidstoff))
        .ToDictionary(g => g.Key, g => g.First());

    private readonly Dictionary<(string, string, string), Schnittwert> _verwendet = [];
    private readonly List<Schnittwert> _reihenfolge = [];

    public IReadOnlyList<Schnittwert> Verwendet => _reihenfolge;

    public Schnittwert? Finde(string werkstoffgruppe, string bearbeitung, string schneidstoff)
    {
        var schluessel = Schluessel(werkstoffgruppe, bearbeitung, schneidstoff);
        var ausStand = _stand.TryGetValue(schluessel, out var z);
        var zeile = ausStand ? z : aktuell.Finde(werkstoffgruppe, bearbeitung, schneidstoff);
        if (zeile is not null && _verwendet.TryAdd(schluessel, zeile))
        {
            _reihenfolge.Add(zeile);
        }
        return ausStand ? zeile! with { Herkunft = $"{zeile!.Herkunft}, Stand vom Übernehmen" } : zeile;
    }

    /// <summary>Verwendete Zeilen aus dem Stand, deren Werte in der aktuellen Tabelle anders sind.</summary>
    public IReadOnlyList<Schnittwertaenderung> Aenderungen()
    {
        var liste = new List<Schnittwertaenderung>();
        foreach (var alt in _reihenfolge.Where(v => _stand.ContainsKey(Schluessel(v.Werkstoffgruppe, v.Bearbeitung, v.Schneidstoff))))
        {
            if (aktuell.Finde(alt.Werkstoffgruppe, alt.Bearbeitung, alt.Schneidstoff) is not { } neu)
            {
                continue;
            }
            var teile = new List<string>();
            void Vergleiche(string name, decimal? a, decimal? n, string einheit)
            {
                if (a != n)
                {
                    teile.Add($"{name} {(a is { } x ? Z(x, 4) : "leer")} → {(n is { } y ? Z(y, 4) : "leer")}{einheit}");
                }
            }
            Vergleiche("vc", alt.VcMMin, neu.VcMMin, " m/min");
            Vergleiche("f", alt.FMmU, neu.FMmU, " mm");
            Vergleiche("ap", alt.ApMm, neu.ApMm, " mm");
            Vergleiche("fz", alt.FzMm, neu.FzMm, " mm");
            Vergleiche("z", alt.Zaehne, neu.Zaehne, "");
            Vergleiche("ae", alt.AeProzent, neu.AeProzent, " %");
            if (teile.Count > 0)
            {
                var name = Schnittwerte.FindeBearbeitung(alt.Bearbeitung)?.Bezeichnung ?? alt.Bearbeitung;
                liste.Add(new Schnittwertaenderung(alt.Werkstoffgruppe, alt.Bearbeitung, alt.Schneidstoff, $"{alt.Werkstoffgruppe}/{alt.Schneidstoff} {name}: {string.Join(", ", teile)}"));
            }
        }
        return liste;
    }

    private static (string, string, string) Schluessel(string wg, string b, string s) =>
        (wg.ToUpperInvariant(), b.ToLowerInvariant(), s.ToUpperInvariant());
}
