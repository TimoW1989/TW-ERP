using System.Diagnostics;
using System.Globalization;
using Xunit.Abstractions;

namespace TwErp.Testhilfen;

/// <summary>
/// Laufzeit ohne feste Sekunden: Gemessenes und Bezug laufen unmittelbar nacheinander und dauern gesund etwa gleich lang, dann trifft beide dieselbe Last.
/// Ein kurzer Bezug, hochgerechnet auf den langen Lauf, wurde auf einem beschäftigten Rechner fälschlich rot. Als Quelltext in die Testprojekte eingebunden.
/// </summary>
internal static class Laufzeitvergleich
{
    /// <summary>Ein einzelner Aussetzer des Rechners zählt nicht; ist der Code wirklich langsamer geworden, sind alle Vergleiche zu hoch.</summary>
    private const int Versuche = 3;

    /// <summary>
    /// <paramref name="arbeit"/> darf höchstens das <paramref name="grenze"/>-Fache von <paramref name="mal"/> Durchgängen <paramref name="bezug"/> dauern;
    /// so viele, dass beides gesund etwa gleich lang braucht. Der Bezug darf den geprüften Weg nicht selbst gehen, sonst wird er mit ihm langsamer.
    /// </summary>
    public static void Hoechstens(string was, double grenze, int mal, Action bezug, Action arbeit, ITestOutputHelper ausgabe)
    {
        bezug(); // Der erste Durchgang übersetzt den Code und zählte sonst zugunsten der Arbeit.
        HoechstensAsync([was], grenze, _ => Task.FromResult(new[] { (Dauer(mal, bezug), Dauer(1, arbeit)) }), ausgabe).GetAwaiter().GetResult();
    }

    /// <summary>Mehrere Messwerte je Versuch, gleiche Reihenfolge wie <paramref name="was"/>. Der Versuch bekommt seine Nummer, falls er jedes Mal frische Daten braucht.</summary>
    public static async Task HoechstensAsync(string[] was, double grenze, Func<int, Task<(TimeSpan Bezug, TimeSpan Arbeit)[]>> messen, ITestOutputHelper ausgabe)
    {
        var werte = was.Select(_ => new List<double>()).ToArray();
        for (var versuch = 0; versuch < Versuche && !Array.TrueForAll(werte, w => w.Exists(v => v <= grenze)); versuch++)
        {
            var gemessen = await messen(versuch);
            foreach (var (name, liste, (bezug, arbeit)) in was.Zip(werte, gemessen))
            {
                liste.Add(arbeit / bezug);
                ausgabe.WriteLine($"{name}: {arbeit.TotalMilliseconds:0} ms, Bezug {bezug.TotalMilliseconds:0} ms");
            }
        }
        foreach (var (name, liste) in was.Zip(werte))
        {
            Assert.True(liste.Exists(v => v <= grenze), $"{name}: Vielfaches des Bezugs, höchstens {grenze} erlaubt: {string.Join("; ", liste.Select(v => v.ToString("0.0", CultureInfo.InvariantCulture)))}");
        }
    }

    private static TimeSpan Dauer(int mal, Action arbeit)
    {
        var uhr = Stopwatch.StartNew();
        for (var i = 0; i < mal; i++)
        {
            arbeit();
        }
        return uhr.Elapsed;
    }
}
