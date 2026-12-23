using TwErp.Druck.Contracts;

namespace TwErp.Druck.Domain;

/// <summary>Regeln für Textbausteine.</summary>
internal static class Textregeln
{
    public const int KennungMaxLaenge = 20;
    public const int BezeichnungMaxLaenge = 100;
    public const int TextMaxLaenge = 4000;

    /// <summary>Feste Sätze (<see cref="Belegsaetze"/>) stehen in einer Zeile des Belegs.</summary>
    public const int SatzMaxLaenge = 500;

    /// <summary>Feldfehler; leer = zulässig.</summary>
    public static Dictionary<string, string> Pruefe(string? kennung, string? bezeichnung, string? text, Textplatz platz, bool vorgabe)
    {
        var fehler = new Dictionary<string, string>();
        if (kennung is null || kennung.Length > KennungMaxLaenge || !kennung.All(z => char.IsAsciiLetterOrDigit(z) || z == '-'))
        {
            fehler["kennung"] = $"Eine Kennung aus 1 bis {KennungMaxLaenge} Buchstaben, Ziffern und Bindestrichen.";
        }
        if (Briefkopfregeln.Leer(bezeichnung) is not { Length: <= BezeichnungMaxLaenge })
        {
            fehler["bezeichnung"] = $"Die Bezeichnung fehlt oder hat mehr als {BezeichnungMaxLaenge} Zeichen.";
        }
        if (Briefkopfregeln.Leer(text) is not { Length: <= TextMaxLaenge } t)
        {
            fehler["text"] = $"Der Text fehlt oder hat mehr als {TextMaxLaenge} Zeichen.";
        }
        else if ((Platzhalter.Pruefe(t) ?? Briefkopfregeln.Unbekannt(t)) is { } meldung)
        {
            fehler["text"] = meldung;
        }
        else if (Belegsaetze.Finde(platz) is not null && (t.Length > SatzMaxLaenge || t.Contains('\n') || t.Contains('{')))
        {
            fehler["text"] = $"An dieser Stelle steht ein Satz ohne Zeilenumbruch und Platzhalter mit höchstens {SatzMaxLaenge} Zeichen.";
        }
        if (vorgabe && platz == Textplatz.Position)
        {
            fehler["vorgabe"] = "Ein Positionstext wird im Beleg gewählt, eine Vorgabe gibt es dafür nicht.";
        }
        return fehler;
    }
}
