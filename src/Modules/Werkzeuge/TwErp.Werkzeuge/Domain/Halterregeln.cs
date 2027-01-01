using System.Globalization;
using System.Text.RegularExpressions;
using TwErp.Werkzeuge.Contracts;

namespace TwErp.Werkzeuge.Domain;

/// <summary>Zustand eines gekennzeichneten Halters mit dem, was darin steckt.</summary>
public enum Exemplarzustand
{
    /// <summary>Montiert, liegt im Schrank oder auf dem Wagen.</summary>
    Bereit,
    InMaschine,

    /// <summary>Gebrochen oder verschlissen; steckt noch in der Maschine oder liegt schon draußen.</summary>
    Verschlissen,

    /// <summary>Leerer Halter; wieder verwendbar.</summary>
    Zerlegt,
}

/// <summary>Womit Länge und Radius gemessen sind.</summary>
public enum Messquelle
{
    Voreinstellgeraet,
    Maschine,
    Hand,
}

public enum Exemplarbewegungsart
{
    Montiert,
    Gemessen,
    Eingesetzt,
    Eingetragen,
    Entladen,
    Zerlegt,
    Bruch,
    Verschlissen,
    SchneideGedreht,
    PlatteGewechselt,
    Zurueckgenommen,
}

/// <summary>Wohin ein Werkzeug nach dem Entladen geht.</summary>
public enum Entladeziel
{
    /// <summary>Bleibt montiert.</summary>
    Bereit,

    /// <summary>Teile als gebraucht zurück.</summary>
    Zerlegen,

    /// <summary>Wie zerlegen, die Schneide zum Schleifen.</summary>
    ZumSchleifen,

    /// <summary>Wie zerlegen, die Schneide zum Schrott.</summary>
    Schrott,
}

/// <summary>Regeln für gekennzeichnete Halter, Magazinplätze und Meldungen. Rein, ohne Datenbank.</summary>
public static partial class Halterregeln
{
    public const string Kreis = "werkzeuge.halter";
    public const string Format = "H-{N:5}";
    public const int MagazinMax = 999;

    /// <summary>Ohne Toleranz am Komplettwerkzeug fällt nur ein grober Tippfehler auf, z. B. 152 statt 125.</summary>
    public const decimal GrobLaengeMm = 5m;
    public const decimal GrobRadiusMm = 0.5m;

    /// <summary>Teile, die schneiden: Sie werden verbraucht, der Rest kommt zurück.</summary>
    public static bool Schneidet(Werkzeugart art) => art is not (Werkzeugart.Halter or Werkzeugart.Drehhalter or Werkzeugart.Traeger or Werkzeugart.Zwischenstueck);

    /// <summary>Hat mehrere Schneiden zum Drehen und lässt sich ohne neuen Zusammenbau wechseln.</summary>
    public static bool Wechselbar(Werkzeugart art) => art is Werkzeugart.Wendeschneidplatte or Werkzeugart.Messer;

    /// <summary>Kennzeichen in Großbuchstaben, wie es auch ein 2D-Code fasst; null, wenn es keines ist.</summary>
    public static string? Kennzeichen(string? text)
    {
        var k = (text ?? "").Trim().Replace('ß', '-').ToUpperInvariant();
        return Muster().IsMatch(k) ? k : null;
    }

    /// <summary>Platznummer aus der Werkzeugliste: „5“, „T5“, „T05“ und „P 5“ meinen Platz 5; anderes ist kein Magazinplatz.</summary>
    public static int? Platz(string? text) =>
        Platzmuster().Match((text ?? "").Trim()) is { Success: true } m && int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) is >= 1 and <= MagazinMax and var platz ? platz : null;

    /// <summary>Warnungen je Feld, wenn ein Messwert nicht zum Sollmaß passt. Ein Zahlendreher in der Steuerung heißt Crash.</summary>
    public static Dictionary<string, string> Messabweichung(decimal? laenge, decimal? radius, decimal? sollLaenge, decimal? toleranzLaenge, decimal? sollDurchmesser, decimal? toleranzDurchmesser)
    {
        var warnungen = new Dictionary<string, string>();
        if (laenge is { } l && sollLaenge is { } sl && (toleranzLaenge ?? GrobLaengeMm) is var tl && Math.Abs(l - sl) > tl)
        {
            warnungen["laengeMm"] = $"Soll ist {Werkzeugregeln.Zahl(sl)} mm{Spielraum(toleranzLaenge)}. Bitte nachsehen.";
        }
        if (radius is { } r && sollDurchmesser / 2 is { } sr && (toleranzDurchmesser / 2 ?? GrobRadiusMm) is var tr && Math.Abs(r - sr) > tr)
        {
            warnungen["radiusMm"] = $"Soll ist {Werkzeugregeln.Zahl(sr)} mm{Spielraum(toleranzDurchmesser / 2)}. Bitte nachsehen, ob der Radius und nicht der Durchmesser eingetragen ist.";
        }
        return warnungen;

        static string Spielraum(decimal? toleranz) => toleranz is { } t ? $" ± {Werkzeugregeln.Zahl(t)}" : "";
    }

    /// <summary>Warnung, wenn mehr übrig sein soll, als eine neue Schneide hat: Die Rüstliste meldete sonst „reicht“, bis das Werkzeug bricht.</summary>
    public static string? Restabweichung(decimal? rest, decimal? standgroesse, Standgroessenart art) =>
        rest > standgroesse ? $"Eine neue Schneide hat {Werkzeugregeln.Zahl(standgroesse.Value)} {Werkzeugregeln.Einheit(art)}. Bitte den Rest nachsehen." : null;

    /// <summary>Was die Meldung und die Rückgabe vorschlagen: Verschlissenes geht zum Schleifen, wenn es das verträgt, sonst zum Schrott; Brauchbares bleibt montiert.</summary>
    /// <param name="hoechsteNachschliffe">Der schneidenden Teile; null oder 0 = wird nicht geschliffen.</param>
    public static Entladeziel Vorschlag(bool verschlissen, bool schneideFehlt, decimal? rest, int? hoechsteNachschliffe) =>
        schneideFehlt ? Entladeziel.Zerlegen : !verschlissen && rest is not <= 0 ? Entladeziel.Bereit : hoechsteNachschliffe > 0 ? Entladeziel.ZumSchleifen : Entladeziel.Schrott;

    public static string Text(Exemplarzustand z) => z switch
    {
        Exemplarzustand.Bereit => "bereit",
        Exemplarzustand.InMaschine => "in der Maschine",
        Exemplarzustand.Verschlissen => "verschlissen",
        _ => "leer",
    };

    public static string Text(Exemplarbewegungsart a) => a switch
    {
        Exemplarbewegungsart.Montiert => "Zusammengebaut",
        Exemplarbewegungsart.Gemessen => "Gemessen",
        Exemplarbewegungsart.Eingesetzt => "Eingesetzt",
        Exemplarbewegungsart.Eingetragen => "In Steuerung eingetragen",
        Exemplarbewegungsart.Entladen => "Entladen",
        Exemplarbewegungsart.Zerlegt => "Zerlegt",
        Exemplarbewegungsart.Bruch => "Bruch",
        Exemplarbewegungsart.Verschlissen => "Verschlissen",
        Exemplarbewegungsart.SchneideGedreht => "Schneide gedreht",
        Exemplarbewegungsart.PlatteGewechselt => "Platte gewechselt",
        _ => "Zurückgenommen",
    };

    /// <summary>Mindestens eine Ziffer, höchstens 20 Zeichen: passt in den Code am Halter.</summary>
    [GeneratedRegex(@"^(?=.*\d)[A-Z0-9][A-Z0-9-]{0,19}$")]
    private static partial Regex Muster();

    [GeneratedRegex(@"^(?:[TPtp]\s?)?(\d{1,3})$")]
    private static partial Regex Platzmuster();
}
