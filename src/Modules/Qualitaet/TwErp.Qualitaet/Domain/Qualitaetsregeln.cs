using TwErp.Fertigung.Contracts;
using TwErp.Qualitaet.Contracts;

namespace TwErp.Qualitaet.Domain;

/// <summary>Längen, Nummernkreise und Klartext; alles ohne Datenbank.</summary>
internal static class Qualitaetsregeln
{
    public const string Befundkreis = "qualitaet.befund";
    public const string Befundformat = "QB-{JJJJ}-{N:5}";
    public const string Reklamationskreis = "qualitaet.reklamation";
    public const string Reklamationsformat = "QR-{JJJJ}-{N:5}";

    public const int NummerMaxLaenge = 20;
    public const int SchluesselMaxLaenge = 40;
    public const int BezeichnungMaxLaenge = 100;
    public const int TextMaxLaenge = 200;
    public const int GrundMaxLaenge = 300;
    public const int BeschreibungMaxLaenge = 2000;
    public const int MengeMax = 9_999_999;
    public const decimal KostenMax = 9_999_999.99m;

    /// <summary>Getrimmt und ohne NUL-Zeichen, das die Datenbank nicht annimmt; Leeres ist null.</summary>
    public static string? Leer(string? text) => text?.Replace("\0", "", StringComparison.Ordinal).Trim() is { Length: > 0 } t ? t : null;

    public static string Kurz(string text, int laenge) => text.Length <= laenge ? text : text[..(laenge - 1)] + "…";

    public static string Text(Entscheidart a) => a switch
    {
        Entscheidart.InOrdnung => "in Ordnung",
        Entscheidart.Sonderfreigabe => "Sonderfreigabe",
        Entscheidart.Nacharbeit => "Nacharbeit",
        _ => "Ausschuss",
    };

    public static string Text(Reklamationsrichtung r) => r switch
    {
        Reklamationsrichtung.Kunde => "vom Kunden",
        Reklamationsrichtung.Lieferant => "an den Lieferanten",
        _ => "intern",
    };

    /// <summary>Topf der Fertigung, in den entschiedene Stück gehen.</summary>
    public static Mengentopf Topf(Entscheidart a) => a switch
    {
        Entscheidart.Nacharbeit => Mengentopf.Nacharbeit,
        Entscheidart.Ausschuss => Mengentopf.Ausschuss,
        _ => Mengentopf.Gut,
    };

    /// <summary>Entscheid, den ein Topf bedeutet; null bei „in Klärung“.</summary>
    public static Entscheidart? Entscheid(Mengentopf t) => t switch
    {
        Mengentopf.Gut => Entscheidart.InOrdnung,
        Mengentopf.Nacharbeit => Entscheidart.Nacharbeit,
        Mengentopf.Ausschuss => Entscheidart.Ausschuss,
        _ => null,
    };

    /// <summary>Art des Grundes, den ein Entscheid braucht; null = keiner.</summary>
    public static Grundart? Grundart(Entscheidart a) => a switch
    {
        Entscheidart.Nacharbeit => Fertigung.Contracts.Grundart.Nacharbeit,
        Entscheidart.Ausschuss => Fertigung.Contracts.Grundart.Ausschuss,
        _ => null,
    };
}
