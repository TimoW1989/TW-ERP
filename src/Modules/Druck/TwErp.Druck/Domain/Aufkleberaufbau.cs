using System.Globalization;
using TwErp.Druck.Contracts;

namespace TwErp.Druck.Domain;

/// <summary>Ordnet Aufkleber und Sperrkarte an. Nur Schwarz, denn Etikettendrucker kennen keine Farbe.</summary>
internal static class Aufkleberaufbau
{
    private const double Mm = 72 / 25.4;
    private const double Rand = 4 * Mm;
    private const double Rechts = (100 * Mm) - Rand;

    /// <summary>Kantenlänge des Codes in mm; nie unter 25 mm (Konzept 4.1).</summary>
    internal const double Codekante = 28;

    /// <summary>Kleiner liest es in der Werkstatt niemand; dann lieber gekürzt.</summary>
    private const double Kleinste = 7;

    public static Blatt Format { get; } = new(100 * Mm, 50 * Mm);

    private static string Gekuerzt(string? text, double breite, bool fett)
    {
        var t = Kartenaufbau.Sauber(text);
        if (Kartenaufbau.Passend(t, Kleinste, breite, fett) >= Kleinste)
        {
            return t;
        }
        while (t.Length > 1 && Kartenaufbau.Passend(t + "…", Kleinste, breite, fett) < Kleinste)
        {
            t = t[..^1].TrimEnd();
        }
        return t + "…";
    }

    public static IReadOnlyList<Element> Anordnen(Materialaufkleber a, bool demo)
    {
        List<Element> e = [];
        var links = a.Code is null ? Rand : Rand + ((Codekante + 4) * Mm);
        void Text(string? text, double mm, double groesse, bool fett = false, double? x = null)
        {
            if (Gekuerzt(text, Rechts - (x ?? links), fett) is { Length: > 0 } t)
            {
                e.Add(new Textelement(x ?? links, mm * Mm, Kartenaufbau.Passend(t, groesse, Rechts - (x ?? links), fett), t, fett));
            }
        }

        if (a.Code is { } code)
        {
            e.AddRange(Kartenaufbau.Code(code, Rand, 4 * Mm, Codekante * Mm));
            // Bleibt unter dem Code; eine lange Nummer steht ohnehin groß daneben.
            var unter = Kartenaufbau.Sauber(code);
            e.Add(new Textelement(Rand, 37 * Mm, Kartenaufbau.Passend(unter, 10, Codekante * Mm), unter, true));
        }
        Text(a.Gesperrt ? $"{a.Titel} · GESPERRT" : a.Titel, 7, 11, a.Gesperrt);
        Text(a.Nummer, 14, 19, true);
        Text(a.Artikel, 19.5, 11);
        Text(a.Masse, 26, 15, true);
        Text(string.Join(" · ", new[] { Kartenaufbau.Sauber(a.Menge), Kartenaufbau.Sauber(a.Material) }.Where(t => t.Length > 0)), 31.5, 11, true);
        Text(a.Schmelze, 37, 11);
        Text(a.Bezeichnung, 42.5, 10, x: Rand);
        var fuss = string.Join(" · ", new[] { demo ? Demobeleg.Wort : "", Kartenaufbau.Sauber(a.Herkunft), string.Create(CultureInfo.InvariantCulture, $"gedruckt {a.Gedruckt:dd.MM.yyyy}") }.Where(t => t.Length > 0));
        Text(fuss, 47, 8, demo, Rand);
        return e;
    }

    public static IReadOnlyList<Element> Anordnen(Sperrkarte k, bool demo)
    {
        const double rand = 6 * Mm;
        const double breite = (100 * Mm) - (2 * rand);
        List<Element> e = [];
        void Text(string? text, double mm, double groesse, bool fett = false, double x = rand)
        {
            if (Gekuerzt(text, rand + breite - x, fett) is { Length: > 0 } t)
            {
                e.Add(new Textelement(x, mm * Mm, Kartenaufbau.Passend(t, groesse, rand + breite - x, fett), t, fett));
            }
        }

        // Balken oben und unten: auch auf weißem Etikett nicht mit einer Auftragskarte zu verwechseln.
        e.Add(new Flaeche(0, 0, 100 * Mm, 5 * Mm));
        e.Add(new Flaeche(0, 145 * Mm, 100 * Mm, 5 * Mm));
        Text("GESPERRT", 26, 60, true);
        Text("nicht verwenden, nicht weitergeben", 34, 15);
        e.Add(new Linie(rand, 38 * Mm, rand + breite, 38 * Mm, 1));
        Text(k.Was, 47, 18, true);
        Text(string.Join(" · ", new[] { Kartenaufbau.Sauber(k.Artikel), Kartenaufbau.Sauber(k.Index) is { Length: > 0 } i ? $"Index {i}" : "" }.Where(t => t.Length > 0)), 54, 14);
        Text(k.Bezeichnung, 60.5, 12);
        Text("Grund", 70, 11);
        var y = 77.0;
        var grund = Belegsatz.Umbrechen(Kartenaufbau.Sauber(k.Grund), Schrift.Fett, 15, breite);
        foreach (var (n, zeile) in grund.Take(4).Index())
        {
            Text(n == 3 && grund.Count > 4 ? zeile + " …" : zeile, y, 15, true);
            y += 6.5;
        }
        if (k.Code is { } code)
        {
            e.AddRange(Kartenaufbau.Code(code, rand, 104 * Mm, Codekante * Mm));
            Text(code, 137, 11, true);
        }
        var rechts = k.Code is null ? rand : rand + ((Codekante + 6) * Mm);
        Text(k.Seit is { } seit ? string.Create(CultureInfo.InvariantCulture, $"seit {seit:dd.MM.yyyy}") : null, 110, 14, true, rechts);
        Text(string.Create(CultureInfo.InvariantCulture, $"gedruckt {k.Gedruckt:dd.MM.yyyy}"), 117, 9, x: rechts);
        Text(demo ? Demobeleg.Wort : null, 126, 13, true, rechts);
        return e;
    }
}
