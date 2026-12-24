using System.Text.RegularExpressions;

namespace TwErp.Ressourcen.Domain;

/// <summary>Stammdaten eines Arbeitsplatzes, wie der Anwender sie eingibt (ohne Bezüge auf Gruppe und Schichtmodell).</summary>
public sealed record Arbeitsplatzwerte(
    string? Nummer,
    string? Bezeichnung,
    string? Kostenstelle,
    decimal? MaschinenstundensatzEuro,
    decimal? LohnstundensatzEuro,
    int? Plaetze,
    decimal? NutzungsgradProzent,
    int? DrehzahlMax = null,
    decimal? AntriebsleistungKw = null,
    decimal? WerkzeugwechselS = null,
    decimal? VerteilzeitProzent = null,
    decimal? GrundruestzeitMin = null,
    decimal? RuestzeitJeWerkzeugMin = null,
    decimal? WerkstueckwechselS = null,
    decimal? NebenzeitJeSchnittS = null,
    decimal? Kalibrierfaktor = null,
    int? VorschubMaxMmMin = null,
    int? VerfahrwegXMm = null,
    int? VerfahrwegYMm = null,
    int? VerfahrwegZMm = null,
    int? VakuumLaengeMm = null,
    int? VakuumBreiteMm = null,
    int? SaegeSchnittlaengeMm = null,
    int? SaegeSchnitthoeheMm = null,
    int? SaegeAnschlagMm = null,
    int? SaegeTeilMinMm = null,
    int? SaegeSchnittstufen = null,
    int? SaegePlattenmasseKg = null,
    decimal? HobelSpanMm = null,
    int? PressEtagen = null,
    decimal? PressDickeVonMm = null,
    decimal? PressDickeBisMm = null,
    int? SaegeKlemmrandMm = null);

/// <summary>Formale Regeln für Arbeitsplätze und Arbeitsplatzgruppen. Meldungen nennen das Feld und was zu tun ist.</summary>
public static partial class ArbeitsplatzRegeln
{
    public const int NummerMaxLaenge = 20;
    public const int BezeichnungMaxLaenge = 200;
    public const int KostenstelleMaxLaenge = 10;
    public const decimal MaxStundensatz = 9_999.99m;
    public const int MaxDrehzahl = 100_000;
    public const decimal MaxLeistungKw = 10_000m;
    public const decimal MaxWerkzeugwechselS = 600m;
    public const decimal MaxGrundruestzeitMin = 1440m;
    public const decimal MaxRuestzeitJeWerkzeugMin = 240m;
    public const decimal MaxWerkstueckwechselS = 3600m;
    public const decimal MaxNebenzeitJeSchnittS = 60m;
    public const decimal MinKalibrierfaktor = 0.5m;
    public const decimal MaxKalibrierfaktor = 2m;
    public const int MaxVorschubMmMin = 200_000;
    public const int MaxArbeitsraumMm = 50_000;
    public const int MaxSchnittstufen = 5;
    public const decimal MaxHobelSpanMm = 20m;
    public const int MaxPressEtagen = 50;
    public const decimal MaxPressDickeMm = 1_000m;

    /// <summary>Prüft die Werte; Schlüssel sind die JSON-Feldnamen (camelCase), leer = gültig.</summary>
    public static Dictionary<string, string> Pruefe(Arbeitsplatzwerte w)
    {
        ArgumentNullException.ThrowIfNull(w);
        var fehler = new Dictionary<string, string>();

        if (PruefeNummer(w.Nummer, "Arbeitsplatznummer") is { } nummer)
        {
            fehler["nummer"] = nummer;
        }
        if (PruefeBezeichnung(w.Bezeichnung) is { } bezeichnung)
        {
            fehler["bezeichnung"] = bezeichnung;
        }
        if (w.Kostenstelle is { Length: > KostenstelleMaxLaenge })
        {
            fehler["kostenstelle"] = $"Die Kostenstelle darf höchstens {KostenstelleMaxLaenge} Zeichen haben.";
        }
        if (PruefeSatz(w.MaschinenstundensatzEuro, "Maschinenstundensatz") is { } maschine)
        {
            fehler["maschinenstundensatzEuro"] = maschine;
        }
        if (PruefeSatz(w.LohnstundensatzEuro, "Lohnstundensatz") is { } lohn)
        {
            fehler["lohnstundensatzEuro"] = lohn;
        }
        if (w.Plaetze is not (>= 1 and <= Kapazitaetsrechnung.MaxPlaetze))
        {
            fehler["plaetze"] = $"Die Anzahl der Plätze muss eine ganze Zahl zwischen 1 und {Kapazitaetsrechnung.MaxPlaetze} sein.";
        }
        if (w.NutzungsgradProzent is not (>= 1 and <= 100) || decimal.Round(w.NutzungsgradProzent.Value, 1) != w.NutzungsgradProzent.Value)
        {
            fehler["nutzungsgradProzent"] = "Der Nutzungsgrad muss zwischen 1 und 100 % liegen (höchstens eine Nachkommastelle).";
        }

        // Maschinenparameter sind optional (leer = unbekannt); die Detailkalkulation nutzt sie für n max, Leistung und Wechselzeit.
        if (w.DrehzahlMax is { } n && n is < 1 or > MaxDrehzahl)
        {
            fehler["drehzahlMax"] = "Die Höchstdrehzahl muss zwischen 1 und 100.000 1/min liegen (oder leer bleiben).";
        }
        if (w.AntriebsleistungKw is { } p && (p is <= 0 or > MaxLeistungKw || decimal.Round(p, 1) != p))
        {
            fehler["antriebsleistungKw"] = "Die Antriebsleistung muss größer 0 und höchstens 10.000 kW sein (eine Nachkommastelle) oder leer bleiben.";
        }
        if (w.WerkzeugwechselS is { } s && (s is < 0 or > MaxWerkzeugwechselS || decimal.Round(s, 1) != s))
        {
            fehler["werkzeugwechselS"] = "Die Werkzeugwechselzeit muss zwischen 0 und 600 s liegen (eine Nachkommastelle) oder leer bleiben.";
        }

        // Arbeitsraum (Fräsen, Bohren): Die Detailkalkulation prüft das Rohteil dagegen und begrenzt den Vorschub.
        if (w.VorschubMaxMmMin is < 1 or > MaxVorschubMmMin)
        {
            fehler["vorschubMaxMmMin"] = "Der größte Vorschub muss zwischen 1 und 200.000 mm/min liegen (oder leer bleiben).";
        }
        foreach (var (feld, wert, name) in new[]
        {
            ("verfahrwegXMm", w.VerfahrwegXMm, "Der Verfahrweg X"),
            ("verfahrwegYMm", w.VerfahrwegYMm, "Der Verfahrweg Y"),
            ("verfahrwegZMm", w.VerfahrwegZMm, "Der Verfahrweg Z"),
            ("vakuumLaengeMm", w.VakuumLaengeMm, "Die Länge der Vakuumplatte"),
            ("vakuumBreiteMm", w.VakuumBreiteMm, "Die Breite der Vakuumplatte"),
        })
        {
            if (wert is < 1 or > MaxArbeitsraumMm)
            {
                fehler[feld] = $"{name} muss zwischen 1 und 50.000 mm liegen (oder leer bleiben).";
            }
        }

        // Säge und Hobel: Grenzen für den Verschnittplan (KA31), leer = nicht geprüft.
        foreach (var (feld, wert, name, max, einheit) in new[]
        {
            ("saegeSchnittlaengeMm", w.SaegeSchnittlaengeMm, "Der längste Schnitt", MaxArbeitsraumMm, "mm"),
            ("saegeSchnitthoeheMm", w.SaegeSchnitthoeheMm, "Die dickste Platte", 1_000, "mm"),
            ("saegeAnschlagMm", w.SaegeAnschlagMm, "Das größte Anschlagmaß", MaxArbeitsraumMm, "mm"),
            ("saegeTeilMinMm", w.SaegeTeilMinMm, "Das schmalste Teil", 10_000, "mm"),
            ("saegeKlemmrandMm", w.SaegeKlemmrandMm, "Der Klemmrand", 1_000, "mm"),
            ("saegePlattenmasseKg", w.SaegePlattenmasseKg, "Die schwerste Platte", 50_000, "kg"),
        })
        {
            if (wert < 1 || wert > max)
            {
                fehler[feld] = $"{name} muss zwischen 1 und {max.ToString("#,##0", System.Globalization.CultureInfo.GetCultureInfo("de-DE"))} {einheit} liegen (oder leer bleiben).";
            }
        }
        if (w.SaegeSchnittstufen is < 1 or > MaxSchnittstufen)
        {
            fehler["saegeSchnittstufen"] = "Die Schnittstufen müssen zwischen 1 und 5 liegen (oder leer bleiben).";
        }

        // Vorgaben für die Detailkalkulation (leer = Standard der Kalkulation); der Kalkulator kann sie im Detail übersteuern.
        void Vorgabe(string feld, decimal? wert, decimal min, decimal max, int stellen, string text)
        {
            if (wert is { } v && (v < min || v > max || decimal.Round(v, stellen) != v))
            {
                fehler[feld] = text;
            }
        }
        Vorgabe("verteilzeitProzent", w.VerteilzeitProzent, 0m, 100m, 1, "Der Verteilzeitzuschlag muss zwischen 0 und 100 % liegen (eine Nachkommastelle) oder leer bleiben.");
        Vorgabe("grundruestzeitMin", w.GrundruestzeitMin, 0m, MaxGrundruestzeitMin, 1, "Das Grundrüsten muss zwischen 0 und 1.440 min liegen (eine Nachkommastelle) oder leer bleiben.");
        Vorgabe("ruestzeitJeWerkzeugMin", w.RuestzeitJeWerkzeugMin, 0m, MaxRuestzeitJeWerkzeugMin, 1, "Das Rüsten je Werkzeug muss zwischen 0 und 240 min liegen (eine Nachkommastelle) oder leer bleiben.");
        Vorgabe("werkstueckwechselS", w.WerkstueckwechselS, 0m, MaxWerkstueckwechselS, 1, "Der Werkstückwechsel muss zwischen 0 und 3.600 s liegen (eine Nachkommastelle) oder leer bleiben.");
        Vorgabe("nebenzeitJeSchnittS", w.NebenzeitJeSchnittS, 0m, MaxNebenzeitJeSchnittS, 1, "Die Zeit je Schnitt muss zwischen 0 und 60 s liegen (eine Nachkommastelle) oder leer bleiben.");
        Vorgabe("kalibrierfaktor", w.Kalibrierfaktor, MinKalibrierfaktor, MaxKalibrierfaktor, 2, "Der Kalibrierfaktor muss zwischen 0,5 und 2,0 liegen (zwei Nachkommastellen) oder leer bleiben (= 1,0).");

        Vorgabe("hobelSpanMm", w.HobelSpanMm, 0.1m, MaxHobelSpanMm, 1, "Der größte Span je Durchgang muss zwischen 0,1 und 20 mm liegen (eine Nachkommastelle) oder leer bleiben.");

        // Presse: Der Dickenbereich gilt für die Rohdicke und wirkt nur vollständig, eine halbe Angabe ließe sich nicht prüfen.
        if (w.PressEtagen is < 1 or > MaxPressEtagen)
        {
            fehler["pressEtagen"] = $"Die Etagen müssen zwischen 1 und {MaxPressEtagen} liegen (oder leer bleiben).";
        }
        Vorgabe("pressDickeVonMm", w.PressDickeVonMm, 0.1m, MaxPressDickeMm, 1, "Die dünnste Rohplatte muss zwischen 0,1 und 1.000 mm liegen (eine Nachkommastelle) oder leer bleiben.");
        Vorgabe("pressDickeBisMm", w.PressDickeBisMm, 0.1m, MaxPressDickeMm, 1, "Die dickste Rohplatte muss zwischen 0,1 und 1.000 mm liegen (eine Nachkommastelle) oder leer bleiben.");
        if (w.PressDickeVonMm is null != w.PressDickeBisMm is null)
        {
            fehler.TryAdd(w.PressDickeVonMm is null ? "pressDickeVonMm" : "pressDickeBisMm", "Zum Dickenbereich gehören beide Werte, von und bis.");
        }
        else if (w.PressDickeVonMm > w.PressDickeBisMm)
        {
            fehler.TryAdd("pressDickeBisMm", "Die dickste Rohplatte darf nicht dünner sein als die dünnste.");
        }

        return fehler;
    }

    /// <summary>Nummer: Pflicht, bis 20 Zeichen, nur Buchstaben, Ziffern, Bindestrich, Punkt und Unterstrich.</summary>
    public static string? PruefeNummer(string? nummer, string feldname) => nummer switch
    {
        null or { Length: 0 } => $"Die {feldname} fehlt.",
        { Length: > NummerMaxLaenge } => $"Die {feldname} darf höchstens {NummerMaxLaenge} Zeichen haben.",
        _ when !Nummernformat().IsMatch(nummer) => $"Die {feldname} darf nur Buchstaben, Ziffern, „-“, „.“ und „_“ enthalten.",
        _ => null,
    };

    public static string? PruefeBezeichnung(string? bezeichnung) => bezeichnung switch
    {
        null => "Die Bezeichnung fehlt.",
        _ when string.IsNullOrWhiteSpace(bezeichnung) => "Die Bezeichnung fehlt.",
        { Length: > BezeichnungMaxLaenge } => $"Die Bezeichnung darf höchstens {BezeichnungMaxLaenge} Zeichen haben.",
        _ => null,
    };

    private static string? PruefeSatz(decimal? satz, string feldname) => satz switch
    {
        null => $"Der {feldname} fehlt.",
        < 0 or > MaxStundensatz => $"Der {feldname} muss zwischen 0 und 9.999,99 €/h liegen.",
        _ when decimal.Round(satz.Value, 2) != satz.Value => $"Der {feldname} hat höchstens zwei Nachkommastellen.",
        _ => null,
    };

    [GeneratedRegex("^[A-Za-z0-9ÄÖÜäöüß._-]+$")]
    private static partial Regex Nummernformat();
}
