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

    /// <summary><paramref name="arbeit"/> darf höchstens das <paramref name="grenze"/>-Fache von <paramref name="bezug"/> dauern.</summary>
    public static void Hoechstens(string was, double grenze, Action bezug, Action arbeit, ITestOutputHelper ausgabe) =>
        HoechstensAsync([was], grenze, _ => Task.FromResult(new[] { (Dauer(bezug), Dauer(arbeit)) }), ausgabe).GetAwaiter().GetResult();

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

    private static TimeSpan Dauer(Action arbeit)
    {
        var uhr = Stopwatch.StartNew();
        arbeit();
        return uhr.Elapsed;
    }

    /// <summary>So oft nacheinander, dass der Bezug etwa so lange dauert wie das Gemessene.</summary>
    public static void Mal(int anzahl, Action arbeit)
    {
        for (var i = 0; i < anzahl; i++)
        {
            arbeit();
        }
    }
}
