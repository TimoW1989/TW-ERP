using System.Diagnostics;
using System.Globalization;
using System.Text;
using TwErp.Dms.Domain.Auslesen;

namespace TwErp.Auslesen;

/// <summary>Führt die Texterkennung aus und liefert ihren Ergebnistext; null, wenn sie nicht möglich ist.</summary>
internal delegate string? Erkenner(Graubild bild, int art);

/// <summary>Wörter mit Lage in mm aus einem Bild. Wer die Texterkennung ausführt, bestimmt der Aufrufer.</summary>
internal static class Texterkennung
{
    public static List<Rohwort> Lesen(Erkenner erkenner, Graubild bild, int art = Leserahmen.ArtVerstreut) =>
        erkenner(bild, art) is { } text ? Woerter(text, bild.PunkteJeMm) : [];

    /// <summary>Nur für den Selbsttest mit eingebautem Blatt: startet das Programm ohne den Host.</summary>
    public static string? Direkt(Graubild bild, int art)
    {
        var start = new ProcessStartInfo(Pdfium.Beiwerk(OperatingSystem.IsWindows() ? "tesseract.exe" : "tesseract"), Leserahmen.Erkennungsargumente(art, bild.Dpi))
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            WorkingDirectory = Pdfium.Beiwerk(""),
        };
        using var prozess = Process.Start(start)!;
        var ausgabe = prozess.StandardOutput.ReadToEndAsync();
        using (var ein = prozess.StandardInput.BaseStream)
        {
            ein.Write(Leserahmen.AlsBmp(bild.Punkte, bild.Breite, bild.Hoehe));
        }
        var text = ausgabe.GetAwaiter().GetResult();
        prozess.WaitForExit();
        return prozess.ExitCode == 0 ? text : null;
    }

    private static List<Rohwort> Woerter(string tsv, double punkteJeMm)
    {
        var woerter = new List<Rohwort>();
        foreach (var zeile in tsv.Split('\n'))
        {
            // level page block par line word left top width height conf text
            var s = zeile.TrimEnd('\r').Split('\t');
            if (s.Length < 12 || s[0] != "5" || string.IsNullOrWhiteSpace(s[11]) || woerter.Count >= Rohgrenzen.MaxWoerter)
            {
                continue;
            }
            double Zahl(int i) => double.Parse(s[i], CultureInfo.InvariantCulture);
            var sicherheit = (int)Math.Clamp(Zahl(10), 0, 100);
            woerter.Add(new(Kurz(s[11].Trim()), Zahl(6) / punkteJeMm, Zahl(7) / punkteJeMm, Zahl(8) / punkteJeMm, Zahl(9) / punkteJeMm, sicherheit));
        }
        return woerter;
    }

    public static string Kurz(string t) => t.Length <= Rohgrenzen.MaxWortlaenge ? t : t[..Rohgrenzen.MaxWortlaenge];
}
