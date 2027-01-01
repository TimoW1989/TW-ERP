using System.Globalization;
using TwErp.Kernel.Kalender;

namespace TwErp.Dms.Domain.Auslesen;

/// <summary>
/// Grenzkontrolle: Die Antwort des Leseprozesses gilt als fremder Inhalt. Fehlt etwas oder sprengt es die Grenzen, gilt sie als unbrauchbar;
/// einzelne unsinnige Wörter und Linien fallen weg.
/// </summary>
internal static class Rohpruefung
{
    public static Rohdokument? Geprueft(Rohdokument? d, int maxSeiten)
    {
        if (d is not { Seiten: { } seiten } || !Enum.IsDefined(d.Befund) || d.Seitenzahl < 0 || seiten.Count > maxSeiten)
        {
            return null;
        }
        var geprueft = new List<Rohseite>();
        foreach (var s in seiten)
        {
            if (s is not { Woerter: { } woerter, Linien: { } linien } || s.Nummer < 1 || !Enum.IsDefined(s.Quelle) || s.Drehung is not (0 or 90 or 180 or 270)
                || !(s.Schiefe is >= -10 and <= 10) || !(s.Breite is > 0 and <= Rohgrenzen.MaxBlattMm) || !(s.Hoehe is > 0 and <= Rohgrenzen.MaxBlattMm)
                || woerter.Count > Rohgrenzen.MaxWoerter || linien.Count > Rohgrenzen.MaxLinien)
            {
                return null;
            }
            geprueft.Add(s with
            {
                Woerter = [.. woerter.Where(w => w is { T: not null } && ImBlatt(w.X, w.Y, s) && ImBlatt(w.X + w.B, w.Y + w.H, s) && w.B >= 0 && w.H > 0)
                    .Select(w => w with { T = Sauber(w.T, Rohgrenzen.MaxWortlaenge), S = Math.Clamp(w.S, 0, 100) }).Where(w => w.T.Length > 0)],
                Linien = [.. linien.Where(l => l is not null && ImBlatt(l.X1, l.Y1, s) && ImBlatt(l.X2, l.Y2, s) && l.X2 >= l.X1 && l.Y2 >= l.Y1)],
            });
        }
        var step = d.Step is { } k
            ? new Rohstep(Kurz(k.Schema), Kurz(k.Dateiname), k.Einheit is "mm" or "cm" or "m" or "inch" ? k.Einheit : null, [.. (k.Produkte ?? []).Take(Rohgrenzen.MaxProdukte).Select(Kurz).OfType<string>()])
            : null;
        if (d.Mail is { } m && (m.Zeilen is null || m.Anhaenge is null || m.Zeilen.Count > Rohgrenzen.MaxZeilen || m.Anhaenge.Count > Rohgrenzen.MaxAnhaenge))
        {
            return null;
        }
        return d with { Seiten = geprueft, Step = step, Mail = d.Mail is { } mail ? Mail(mail) : null };
    }

    private static Rohmail Mail(Rohmail m) => m with
    {
        Betreff = Kurz(m.Betreff),
        AbsenderName = Kurz(m.AbsenderName),
        AbsenderAdresse = m.AbsenderAdresse is { Length: <= 254 } a && a.Count(z => z == '@') == 1 && !a.Any(z => char.IsWhiteSpace(z) || char.IsControl(z)) ? Kurz(a) : null,
        Datum = Tag(m.Datum),
        Zeilen = [.. m.Zeilen.Where(z => z is { T: not null }).Select(z => new Rohzeile(
            MitTabulator(z.T), z.Z is { Count: > 0 and <= Rohgrenzen.MaxZellen } zellen ? [.. zellen.Select(c => Sauber(c ?? "", Rohgrenzen.MaxZeilenlaenge))] : null, Math.Max(0, z.Tab), z.Q))],
        Anhaenge = [.. m.Anhaenge.Where(a => a is { Nummer: > 0, Groesse: >= 0 }).DistinctBy(a => a.Nummer).Select(a => a with { Name = Kurz(a.Name), Art = Kurz(a.Art) })],
    };

    /// <summary>Immer als <c>JJJJ-MM-TT</c>; aus einem Zeitpunkt wird der Tag nach der Uhr des Betriebs.</summary>
    private static string? Tag(string? datum)
    {
        DateOnly? tag = DateOnly.TryParseExact(datum, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t
            : DateTimeOffset.TryParseExact(datum, "yyyy-MM-dd'T'HH:mm'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var z) ? Betriebsuhr.Tag(z) : null;
        return tag is { Year: >= 1990 and <= 2100 } gueltig ? gueltig.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null;
    }

    /// <summary>Tabulator und Abstände bleiben: Aus ihnen entstehen Spalten.</summary>
    private static string MitTabulator(string t)
    {
        var s = string.Join('\t', t.Split('\t').Select((teil, i) => i == 0 ? OhneSteuerzeichen(teil).TrimEnd() : OhneSteuerzeichen(teil).Trim()));
        return s.Length <= Rohgrenzen.MaxZeilenlaenge ? s : s[..Rohgrenzen.MaxZeilenlaenge];
    }

    /// <summary>Etwas Spiel für Wörter, die über den Blattrand ragen. NaN fällt durch.</summary>
    private static bool ImBlatt(double x, double y, Rohseite s) => x >= -20 && x <= s.Breite + 20 && y >= -20 && y <= s.Hoehe + 20;

    private static string? Kurz(string? t) => t is not null && Sauber(t, 200) is { Length: > 0 } s ? s : null;

    /// <summary>Ohne Steuer- und Formatzeichen (auch Umkehr der Leserichtung), gekürzt.</summary>
    public static string Sauber(string t, int laenge)
    {
        var s = OhneSteuerzeichen(t).Trim();
        return s.Length <= laenge ? s : s[..laenge];
    }

    private static string OhneSteuerzeichen(string t) =>
        string.Concat(t.Where(z => !char.IsControl(z) && !char.IsSurrogate(z) && char.GetUnicodeCategory(z) is not (System.Globalization.UnicodeCategory.Format or System.Globalization.UnicodeCategory.PrivateUse)));
}
