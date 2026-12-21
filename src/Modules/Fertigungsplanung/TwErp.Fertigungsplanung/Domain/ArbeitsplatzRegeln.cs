using System.Text.RegularExpressions;

namespace TwErp.Fertigungsplanung.Domain;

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
    decimal? WerkzeugwechselS = null);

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
