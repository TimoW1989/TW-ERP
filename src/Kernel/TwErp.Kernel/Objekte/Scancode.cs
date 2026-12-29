using System.Globalization;
using System.Text.RegularExpressions;

namespace TwErp.Kernel.Objekte;

/// <summary>
/// Inhalt eines aufgedruckten Codes: zwei Buchstaben für die Objektart, dann der Schlüssel, wahlweise mit laufender Nummer des Etiketts (<c>FA4000123-02</c>). Nie eine Adresse, ein Mandant oder Fachdaten: Der Code
/// bleibt nach einem Umzug des Servers gültig und verrät außer Haus nichts.
/// </summary>
/// <param name="Art">Kennung der Objektart, siehe <see cref="Arten"/>.</param>
/// <param name="Schluessel">Fachlicher Schlüssel des Objekts.</param>
/// <param name="Karte">Laufende Nummer der Karte; null bei Objekten mit nur einem Code.</param>
public sealed partial record Scancode(string Art, string Schluessel, int? Karte = null)
{
    public const string Fertigungsauftrag = "FA";
    public const string Charge = "CH";
    public const string Pruefmittel = "PM";
    public const string Werkzeughalter = "WH";
    public const string Lagerfach = "LF";
    public const string Werkzeugkomponente = "WK";

    /// <summary>Alle vergebenen Kennungen; wer eine neue Objektart kennzeichnet, trägt sie hier ein.</summary>
    public static IReadOnlyDictionary<string, string> Arten { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [Fertigungsauftrag] = "Auftragskarte",
        [Charge] = "Charge",
        [Pruefmittel] = "Prüfmittel",
        [Werkzeughalter] = "Werkzeughalter",
        [Lagerfach] = "Lagerfach",
        [Werkzeugkomponente] = "Werkzeugkomponente",
    };

    /// <summary>Text des Codes; nur Zeichen, die ein 2D-Code im kompakten Zeichensatz fasst.</summary>
    public string Text => Karte is { } k ? string.Create(CultureInfo.InvariantCulture, $"{Art}{Schluessel}-{k:00}") : Art + Schluessel;

    /// <summary>
    /// Liest, was ein Scanner als Tastatur liefert: Groß- und Kleinschreibung, Leerzeichen am Rand und der auf deutscher Tastatur vertauschte Bindestrich (<c>ß</c>) stören nicht. Null, wenn es keiner dieser Codes ist.
    /// </summary>
    public static Scancode? Lies(string? eingabe)
    {
        var text = (eingabe ?? "").Trim().Replace('ß', '-').ToUpperInvariant();
        if (text.Length < 3 || !Arten.ContainsKey(text[..2]))
        {
            return null;
        }
        var (art, rest) = (text[..2], text[2..].TrimStart());
        if (art == Fertigungsauftrag)
        {
            return Kartenmuster().Match(rest) is { Success: true } m
                ? new(art, m.Groups[1].Value, m.Groups[2].Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : null)
                : null;
        }
        return Schluesselmuster().IsMatch(rest) ? new(art, rest) : null;
    }

    [GeneratedRegex(@"^(\d{4,10})(?:-(\d{1,4}))?$")]
    private static partial Regex Kartenmuster();

    /// <summary>Mindestens eine Ziffer, sonst wäre jedes Wort mit passendem Anfang ein Code.</summary>
    [GeneratedRegex(@"^(?=.*\d)[A-Z0-9][A-Z0-9./-]{0,29}$")]
    private static partial Regex Schluesselmuster();
}
