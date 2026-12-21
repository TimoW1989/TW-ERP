using static TwErp.Kalkulation.Domain.Detail.Elementrechnung;

namespace TwErp.Kalkulation.Domain.Detail;

/// <summary>Die verfügbaren Elementtypen (Plug-ins) nach Schlüssel.</summary>
public sealed class Elementkatalog
{
    private readonly Dictionary<string, IBearbeitungselement> _typen;

    public Elementkatalog(IEnumerable<IBearbeitungselement> typen)
    {
        ArgumentNullException.ThrowIfNull(typen);
        _typen = typen.ToDictionary(t => t.Typ, StringComparer.Ordinal);
        Typen = [.. _typen.Values];
    }

    public IReadOnlyList<IBearbeitungselement> Typen { get; }

    public IBearbeitungselement? Finde(string? typ) => typ is not null && _typen.TryGetValue(typ, out var t) ? t : null;

    public IReadOnlyList<Elementtypinfo> Beschreibungen() =>
        [.. Typen.Select(t => new Elementtypinfo(t.Typ, t.Kuerzel, t.Bezeichnung, t.Technologie, t.Parameter))];

    /// <summary>Etappe 1: Drehen, Bohren/Gewinde, Planzeitbausteine.</summary>
    public static IReadOnlyList<IBearbeitungselement> Standardtypen() =>
    [
        new Plandrehen(),
        new Laengsdrehen(),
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
/// te = (Σth + Σtn) · (1 + zv), tr = Grundrüsten + Werkzeuge · tr je Werkzeug + Σ Rüstanteile.
/// Elementzeiten werden auf 0,0001 min, te und tr auf 0,01 min gerundet (kaufmännisch).
/// </summary>
public static class Detailrechner
{
    /// <summary>Version der Formeln; steigt, wenn sich eine Rechenregel ändert (gespeichert mit dem Detail).</summary>
    public const int Regelwerk = 1;

    public const decimal Pi = 3.14159265358979323846m;

    /// <summary>Wechselzeit, wenn der Arbeitsplatz keine hat.</summary>
    public const decimal StandardWerkzeugwechselS = 5m;

    public const int MaxElemente = 200;

    public const int MaxAufspannungen = 20;

    /// <summary>Obergrenze für den Werkstückwechsel je Aufspannung (1 Stunde).</summary>
    public const decimal MaxWerkstueckwechselS = 3600m;

    public static Detailergebnis Berechne(Detailauftrag auftrag, Maschinendaten? maschine = null, ISchnittwertquelle? schnittwerte = null, Elementkatalog? katalog = null)
    {
        ArgumentNullException.ThrowIfNull(auftrag);
        maschine ??= Maschinendaten.Keine;
        schnittwerte ??= Schnittwerte.Richtwertquelle;
        katalog ??= Elementkatalog.Standard;
        var kopf = auftrag.Kopf ?? new Detailkopf();
        var meldungen = PruefeKopf(kopf);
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
            var eigene = (a?.Elemente ?? []).Select(e => Element(++position, nr, e, kopf, maschine, schnittwerte, katalog)).ToList();
            elemente.AddRange(eigene);
            var wechselMin = 0m;
            if (a?.WerkstueckwechselS is not { } ws)
            {
                meldungen.Add(new Meldung(Schwere.Fehler, $"{bezeichnung}: Werkstückwechsel je Stück fehlt (Spannen und Entnehmen bzw. Umspannen; Handbeladung oft 15–40 s).", null, "werkstueckwechselS", nr));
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
                rechenweg.Add($"{bezeichnung}: Werkstückwechsel {(nr == 1 ? "(Spannen und Entnehmen)" : "(Umspannen)")} = {Z(ws, 1)} s = {Z(wechselMin, 3)} min");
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
        var th = rechenbare.Sum(e => e.ThMin);
        var tnElemente = rechenbare.Sum(e => e.TnMin);
        var werkzeuge = rechenbare.Select(e => e.Werkzeug).Where(w => !string.IsNullOrWhiteSpace(w)).Select(w => w!.Trim()).ToList();
        var verschiedene = werkzeuge.Distinct(StringComparer.OrdinalIgnoreCase).Count();
        var wechsel = verschiedene <= 1 ? 0 : werkzeuge.Where((w, i) => !string.Equals(w, werkzeuge[(i + werkzeuge.Count - 1) % werkzeuge.Count], StringComparison.OrdinalIgnoreCase)).Count();
        var wzwS = maschine.WerkzeugwechselS ?? StandardWerkzeugwechselS;
        var wzwMin = Math.Round(wechsel * wzwS / 60m, 4, MidpointRounding.AwayFromZero);
        var tn = tnElemente + wzwMin + wechselStueck;
        var zv = kopf.VerteilzeitProzent / 100m;
        var te = Math.Round((th + tn) * (1m + zv), 2, MidpointRounding.AwayFromZero);
        var trAnteile = rechenbare.Sum(e => e.TrAnteilMin) + ruestSpannen;
        var tr = Math.Round(kopf.GrundruestzeitMin + verschiedene * kopf.RuestzeitJeWerkzeugMin + trAnteile, 2, MidpointRounding.AwayFromZero);

        rechenweg.AddRange(
        [
            $"th = Σ th der Elemente = {Z(th, 3)} min",
            $"Werkzeugwechsel je Stück = {wechsel} · {Z(wzwS, 1)} s{(maschine.WerkzeugwechselS is null ? " (Vorgabe)" : $" ({maschine.Herkunft})")} = {Z(wzwMin, 3)} min",
            $"tn = Σ tn der Elemente + Werkzeugwechsel + Werkstückwechsel = {Z(tnElemente, 3)} + {Z(wzwMin, 3)} + {Z(wechselStueck, 3)} = {Z(tn, 3)} min",
            $"te = (th + tn) · (1 + zv) = ({Z(th, 3)} + {Z(tn, 3)}) · (1 + {Z(kopf.VerteilzeitProzent, 1)} %) = {Z(te, 2)} min",
            $"tr = Grundrüsten + Werkzeuge · tr je Werkzeug + Rüstanteile (Bausteine, Aufspannungen) = {Z(kopf.GrundruestzeitMin)} + {verschiedene} · {Z(kopf.RuestzeitJeWerkzeugMin)} + {Z(trAnteile)} = {Z(tr, 2)} min",
        ]);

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
        return new Detailergebnis(spannErgebnisse, elemente, th, tn, wechsel, wzwMin, wechselStueck, verschiedene, te, tr, rechenbar, rechenweg, meldungen, maschine, Regelwerk);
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
        return PruefeElemente(detail.Aufspannungen.SelectMany(a => a.Elemente).ToList(), katalog);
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

    private static Elementergebnis Element(int position, int aufspannung, Elementeingabe eingabe, Detailkopf kopf, Maschinendaten maschine, ISchnittwertquelle quelle, Elementkatalog katalog)
    {
        var typ = katalog.Finde(eingabe?.Typ);
        if (eingabe is null || typ is null)
        {
            var text = $"Elementtyp „{eingabe?.Typ}“ ist unbekannt.";
            return new Elementergebnis(position, aufspannung, eingabe?.Typ ?? "", "?", eingabe?.Bezeichnung ?? "", null, 0m, 0m, 0m, 0, false, [], [new Meldung(Schwere.Fehler, text, position)]);
        }

        var r = new Elementrechnung(position, typ, eingabe, kopf, maschine, quelle);
        PruefeWerte(r);
        Elementzeiten zeiten = new(0m, 0);
        string? werkzeug = null;
        if (!r.HatFehler)
        {
            zeiten = typ.Berechne(r);
            werkzeug = string.IsNullOrWhiteSpace(eingabe.Werkzeug) ? typ.Werkzeugvorschlag(r) : eingabe.Werkzeug.Trim();
        }

        var ok = !r.HatFehler;
        var th = ok ? Math.Round(zeiten.ThMin, 4, MidpointRounding.AwayFromZero) : 0m;
        var tnSchnitte = zeiten.Schnitte * kopf.NebenzeitJeSchnittS / 60m;
        var tn = ok ? Math.Round(tnSchnitte + zeiten.TnZusatzMin, 4, MidpointRounding.AwayFromZero) : 0m;
        if (ok && zeiten.Schnitte > 0)
        {
            r.Schritt($"tn = Schnitte · Nebenzeit je Schnitt = {zeiten.Schnitte} · {Z(kopf.NebenzeitJeSchnittS, 1)} s = {Z(tnSchnitte, 3)} min");
        }
        var bezeichnung = string.IsNullOrWhiteSpace(eingabe.Bezeichnung) ? typ.Bezeichnung : eingabe.Bezeichnung.Trim();
        return new Elementergebnis(position, aufspannung, typ.Typ, typ.Kuerzel, bezeichnung, werkzeug, th, tn, ok ? zeiten.TrAnteilMin : 0m, ok ? zeiten.Schnitte : 0, ok, [.. r.Rechenweg], [.. r.Meldungen]);
    }

    /// <summary>Grenzen und Ganzzahligkeit der eingegebenen Werte laut Schema.</summary>
    private static void PruefeWerte(Elementrechnung r)
    {
        foreach (var p in r.Typ.Parameter)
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
        if (Schnittwerte.Gruppe(kopf.Werkstoffgruppe ?? "") is null)
        {
            m.Add(new Meldung(Schwere.Fehler, "Werkstoffgruppe unbekannt: P, M, K, N, S, H, KW oder KT wählen.", null, "werkstoffgruppe"));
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
