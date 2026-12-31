using System.Globalization;
using TwErp.Druck.Contracts;

namespace TwErp.Druck.Domain;

/// <summary>Seitenmaße in Punkt.</summary>
internal sealed record Blatt(double Breite, double Hoehe);

/// <summary>Gefüllte schwarze Fläche, linke obere Ecke.</summary>
internal sealed record Flaeche(double X, double Y, double Breite, double Hoehe) : Element;

/// <summary>Ordnet eine Karte an: Der Code oben links, daneben der Index so groß, dass man ihn aus zwei Metern liest.</summary>
internal static class Kartenaufbau
{
    private const double Mm = 72 / 25.4;
    private const double Rand = 6 * Mm;
    private const double Rechts = (100 * Mm) - Rand;

    public static Blatt Format { get; } = new(100 * Mm, 150 * Mm);

    /// <summary>Kantenlänge des Codes; nie unter 25 mm.</summary>
    internal const double Codekante = 34;

    /// <summary>So viele Kennzeichen passen; kein Aufrufer hat mehr.</summary>
    private const int KennzeichenMax = 5;

    public static IReadOnlyList<Element> Anordnen(Materialkarte k, bool demo)
    {
        List<Element> e = [];
        double Y(double mm) => mm * Mm;
        void Text(string text, double mm, double groesse, bool fett = false, double? x = null) => e.Add(new Textelement(x ?? Rand, Y(mm), groesse, text, fett));
        void Bis(string text, double mm, double groesse, bool fett = false) => Text(text, mm, groesse, fett, Rechts - (fett ? Schrift.Fett : Schrift.Normal).Breite(text, groesse));

        Text($"FA {Sauber(k.Nummer)}", 12, 22, true);
        Bis($"Karte {k.Karte} / {k.Von}", 12, 13);
        e.Add(new Linie(Rand, Y(15), Rechts, Y(15), 1));
        e.AddRange(Code(k.Code, Rand, Y(20), Codekante * Mm));
        Text(k.Code, 59, 11, true);

        var links = Rand + ((Codekante + 8) * Mm);
        Text("INDEX", 24, 13, x: links);
        var index = Sauber(k.Index) is { Length: > 0 } i ? i : "–";
        Text(index, 46, Passend(index, 64, Rechts - links), true, links);
        Text("Losmenge", 53, 11, x: links);
        var menge = $"{k.Losmenge.ToString("#,0", CultureInfo.GetCultureInfo("de-DE"))} St";
        Text(menge, 60, Passend(menge, 18, Rechts - links), true, links);
        e.Add(new Linie(Rand, Y(64), Rechts, Y(64), 1));

        var y = 71.0;
        if (Sauber(k.Artikel) is { Length: > 0 } artikel)
        {
            Text($"Artikel {artikel}", y, 15, true);
            y += 7;
        }
        foreach (var zeile in Belegsatz.Umbrechen(Sauber(k.Bezeichnung), Schrift.Normal, 15, Rechts - Rand).Take(3))
        {
            Text(zeile, y, 15);
            y += 6.5;
        }
        foreach (var zeile in Belegsatz.Umbrechen(string.Join(" · ", new[] { Sauber(k.Werkstoff), Sauber(k.Masse) }.Where(t => t.Length > 0)), Schrift.Normal, 13, Rechts - Rand).Where(z => z.Length > 0).Take(2))
        {
            Text(zeile, y, 13);
            y += 6;
        }
        if (Sauber(k.Charge) is { Length: > 0 } charge)
        {
            var zeile = $"Charge {charge}";
            Text(zeile, y, Math.Max(7, Passend(zeile, 13, Rechts - Rand)), true);
            y += 6.5;
        }
        y = Math.Max(y, 104);
        foreach (var kennzeichen in k.Kennzeichen.Take(KennzeichenMax).Select(Sauber))
        {
            Text(kennzeichen, y, Passend(kennzeichen, 15, Rechts - Rand), true);
            y += 6.5;
        }
        e.Add(new Linie(Rand, Y(138), Rechts, Y(138), 0.5));
        Text(string.Create(CultureInfo.InvariantCulture, $"gedruckt {k.Gedruckt:dd.MM.yyyy} · Kartenstand {k.Stand}"), 142, 9);
        if (demo)
        {
            // Als Zeile statt als heller Schriftzug: Ein Etikettendrucker kennt kein Grau, und der Code bliebe nicht sicher lesbar.
            Bis(Demobeleg.Wort, 142.5, 13, true);
        }
        return e;
    }

    /// <summary>Ein 2D-Code als schwarze Flächen, linke obere Ecke.</summary>
    internal static IEnumerable<Flaeche> Code(string text, double x, double y, double kante)
    {
        var code = Qrcode.Erzeugen(text);
        var feld = kante / code.GetLength(0);
        for (var z = 0; z < code.GetLength(0); z++)
        {
            for (var s = 0; s < code.GetLength(1); s++)
            {
                var ab = s;
                while (s < code.GetLength(1) && code[z, s])
                {
                    s++;
                }
                if (s > ab)
                {
                    // Einen Hauch höher, damit zwischen den Zeilen keine hellen Haarlinien bleiben.
                    yield return new Flaeche(x + (ab * feld), y + (z * feld), (s - ab) * feld, feld + (z + 1 < code.GetLength(0) ? 0.05 : 0));
                }
            }
        }
    }

    internal static string Sauber(string? text) => Belegsatz.Saeubern(text, []);

    /// <summary>Größte Schrift bis <paramref name="groesse"/>, mit der der Text in die Breite passt.</summary>
    internal static double Passend(string text, double groesse, double breite, bool fett = true) => text.Length == 0 ? groesse : Math.Min(groesse, breite / (fett ? Schrift.Fett : Schrift.Normal).Breite(text, 1));
}
