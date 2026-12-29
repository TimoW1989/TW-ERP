using System.Globalization;
using TwErp.Druck.Contracts;

namespace TwErp.Druck.Domain;

/// <summary>Ordnet Etiketten für Prüfmittel und Werkzeugfächer an: links der Code, rechts Nummer und das Wichtigste. Nur Schwarz, denn Etikettendrucker kennen keine Farbe.</summary>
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

    public static IReadOnlyList<Element> Anordnen(Fachetikett f, bool demo)
    {
        List<Element> e = [.. Kartenaufbau.Code(f.Code, Rand, 2.5 * Mm, Codekante * Mm)];
        const double links = Rand + ((Codekante + 2.5) * Mm);
        void Text(string text, double mm, double groesse, bool fett = false, double x = links) => e.Add(new Textelement(x, mm * Mm, Kartenaufbau.Passend(text, groesse, Rechts - x, fett), text, fett));

        Text(Kartenaufbau.Sauber(f.Nummer), 6.5, 14, true);
        // Lange Maßangaben und Namen kürzen statt schrumpfen: Vor dem Schrank liest sie jemand aus einem Meter.
        var mm = 11d;
        foreach (var zeile in Zeilen(f.Merkmale, 8, Rechts - links, 2))
        {
            Text(zeile, mm, 8);
            mm += 3.4;
        }
        if (Kartenaufbau.Sauber(f.Bestellnummer) is { Length: > 0 } bestellen)
        {
            Text(bestellen, 19.5, 10, true);
        }
        Text(Zeilen(f.Bezeichnung, 9, Rechts - Rand, 1)[0], 25, 9, true, Rand);
        var fach = Zeilen(demo && Kartenaufbau.Sauber(f.Fach) is { Length: > 0 } ? $"{Demobeleg.Wort} · {f.Fach}" : demo ? Demobeleg.Wort : f.Fach, 7, Rechts - Rand, 1);
        if (fach.Count > 0)
        {
            Text(fach[0], 28.4, 7, x: Rand);
        }
        return e;
    }

    private static List<string> Zeilen(string? text, double groesse, double breite, int hoechstens)
    {
        if (Kartenaufbau.Sauber(text) is not { Length: > 0 } sauber)
        {
            return [];
        }
        var alle = Belegsatz.Umbrechen(sauber, Schrift.Fett, groesse, breite);
        if (alle.Count > hoechstens)
        {
            alle = alle[..hoechstens];
            alle[^1] = alle[^1].TrimEnd(' ', ',') + "…";
        }
        return alle;
    }

    /// <summary>Fristen enden am Monatsende, dann genügt der Monat. Eine übernommene Frist mitten im Monat braucht den Tag.</summary>
    private static string Monat(DateOnly? tag) => tag is { } t ? t.ToString(t.AddDays(1).Day == 1 ? "MM'/'yy" : "dd.MM.yyyy", CultureInfo.InvariantCulture) : "ohne Termin";
}
