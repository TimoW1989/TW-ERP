using System.Globalization;
using System.Text;
using TwErp.Dms.Contracts;

namespace TwErp.Dms.Domain;

/// <summary>
/// Dateinamen kommen von außen: Pfade, Steuer- und unsichtbare Zeichen fallen weg, damit ein Name beim Herunterladen weder in einen anderen
/// Ordner zeigt noch eine andere Endung vortäuscht.
/// </summary>
internal static class Dateiname
{
    public const int MaxLaenge = 150;

    private static readonly HashSet<string> Reserviert = new(["CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        .. Enumerable.Range(0, 10).SelectMany(i => new[] { $"COM{i}", $"LPT{i}" })], StringComparer.OrdinalIgnoreCase);

    /// <summary>Gesäuberter Name; null, wenn davon nichts mit Endung übrig bleibt.</summary>
    public static string? Saeubern(string? eingabe)
    {
        // Ein einzelnes Ersatzzeichen ließe Normalize scheitern.
        var roh = (eingabe ?? "").Length > 2000 ? eingabe![^2000..] : eingabe ?? "";
        var name = new string([.. roh.Where(z => !char.IsSurrogate(z))]).Normalize(NormalizationForm.FormC);
        name = name[(name.LastIndexOfAny(['/', '\\']) + 1)..];
        var s = new StringBuilder(name.Length);
        foreach (var z in name)
        {
            var art = CharUnicodeInfo.GetUnicodeCategory(z);
            if (art is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.PrivateUse)
            {
                continue;
            }
            s.Append(z is '<' or '>' or ':' or '"' or '|' or '?' or '*' ? '_' : art == UnicodeCategory.SpaceSeparator ? ' ' : z);
        }
        name = s.ToString().Trim(' ').TrimEnd('.', ' ');
        var endung = Path.GetExtension(name);
        var stamm = Path.GetFileNameWithoutExtension(name).Trim(' ');
        if (endung.Length < 2 || endung.Length > 10 || stamm.Length == 0)
        {
            return null;
        }
        if (Reserviert.Contains(stamm.Split('.')[0].TrimEnd(' ')))
        {
            stamm = "_" + stamm;
        }
        return stamm[..Math.Min(stamm.Length, MaxLaenge - endung.Length)].TrimEnd(' ') + endung;
    }

    /// <summary>Gleicher Name in anderer Groß-/Kleinschreibung ist dasselbe Dokument.</summary>
    public static string Schluessel(string dateiname) => dateiname.ToLowerInvariant();

    private static readonly string[] Zeugniswoerter = ["zeugnis", "werkszeugnis", "prüfzeugnis", "pruefzeugnis", "abnahme", "certificate"];
    private static readonly string[] Belegwoerter = ["angebot", "anfrage", "bestellung", "rechnung", "lieferschein", "auftrag", "offer", "order", "invoice"];

    /// <summary>Vorschlag aus Endung und Name; der Benutzer kann ihn ändern.</summary>
    public static Dokumentart Artvorschlag(string dateiname)
    {
        var name = Schluessel(dateiname);
        return Path.GetExtension(name) switch
        {
            ".step" or ".stp" => Dokumentart.Step,
            ".eml" or ".msg" => Dokumentart.EMail,
            ".dxf" or ".dwg" => Dokumentart.Zeichnung,
            ".pdf" or ".tif" or ".tiff" => Zeugniswoerter.Any(name.Contains) ? Dokumentart.Zeugnis : name.Contains("bestellung", StringComparison.Ordinal) ? Dokumentart.Bestellung : Belegwoerter.Any(name.Contains) ? Dokumentart.Sonstiges : Dokumentart.Zeichnung,
            ".png" or ".jpg" or ".jpeg" when Zeugniswoerter.Any(name.Contains) => Dokumentart.Zeugnis,
            _ => Dokumentart.Sonstiges,
        };
    }
}
