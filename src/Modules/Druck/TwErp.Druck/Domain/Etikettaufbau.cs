using System.Globalization;
using TwErp.Druck.Contracts;

namespace TwErp.Druck.Domain;

/// <summary>Ordnet das Etikett eines Prüfmittels an: links der Code, rechts Nummer und Termin. Nur Schwarz, denn Etikettendrucker kennen keine Farbe.</summary>
internal static class Etikettaufbau
{
    private const double Mm = 72 / 25.4;
    private const double Rand = 2.5 * Mm;
    private const double Rechts = (60 * Mm) - Rand;

    /// <summary>Kantenlänge des Codes in mm.</summary>
    internal const double Codekante = 19;

    public static Blatt Format { get; } = new(60 * Mm, 30 * Mm);

    public static IReadOnlyList<Element> Anordnen(Pruefetikett p, bool demo)
    {
        List<Element> e = [];
        var links = p.Code is null ? Rand : Rand + ((Codekante + 2.5) * Mm);
        void Text(string text, double mm, double groesse, bool fett = false, double? x = null) => e.Add(new Textelement(x ?? links, mm * Mm, Kartenaufbau.Passend(text, groesse, Rechts - (x ?? links), fett), text, fett));

        if (p.Code is { } code)
        {
            e.AddRange(Kartenaufbau.Code(code, Rand, 2.5 * Mm, Codekante * Mm));
        }
        Text(Kartenaufbau.Sauber(p.Nummer), 6.5, 15, true);
        var (zeile, wert) = p.Art switch
        {
            Etikettart.Gesperrt => ("nicht benutzen", "GESPERRT"),
            Etikettart.Ungeprueft => ("nicht benutzen", "UNGEPRÜFT"),
            Etikettart.NichtFuerAbnahme => ("nur Hilfsmittel", "nicht für Abnahme"),
            Etikettart.NurZumKalibrieren => ("nur zum Kalibrieren, nächste", Monat(p.Naechste)),
            _ => ("nächste Kalibrierung", Monat(p.Naechste)),
        };
        Text(zeile, 11, 7.5);
        Text(wert, 18, 19, true);
        if (Kartenaufbau.Sauber(p.Einschraenkung) is { Length: > 0 } nur)
        {
            Text(nur, 21.7, 7.5, true);
        }
        var name = Kartenaufbau.Sauber(p.Bezeichnung);
        Text(demo ? $"{Demobeleg.Wort} · {name}" : name, 27, 8, x: Rand);
        return e;
    }

    private static string Monat(DateOnly? tag) => tag is { } t ? t.ToString("MM'/'yy", CultureInfo.InvariantCulture) : "ohne Termin";
}
