using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TwErp.Kernel.Modules;

namespace TwErp.Kernel.Nummern;

/// <summary>
/// Nummernkreis eines Moduls, angemeldet im <see cref="ModuleManifest"/>. Die Laufnummer zählt je Mandant (und je Jahr,
/// wenn das Format ein Jahr enthält) fortlaufend; vergeben wird sie vom Kern-Dienst <see cref="INummernkreise"/>.
/// </summary>
/// <param name="Kennung"><c>&lt;modul&gt;.&lt;objekt&gt;</c>, z. B. <c>material.charge</c>.</param>
/// <param name="Bezeichnung">Klartext, z. B. „Chargen“.</param>
/// <param name="Format">Platzhalter <c>{N}</c> (Laufnummer), <c>{N:6}</c> (mit führenden Nullen auf 6 Stellen),
/// <c>{JJ}</c>, <c>{JJJJ}</c> (Jahr); alles andere ist fester Text. Beispiel <c>{JJ}-{N:6}</c> → <c>26-000001</c>.</param>
/// <param name="Von">Erste Nummer des Bereichs (Vorgabe des Moduls); null = ohne Bereich ab 1.</param>
/// <param name="Bis">Letzte Nummer des Bereichs; nur zusammen mit <paramref name="Von"/>. Der Mandant kann beides übersteuern (SNRO).</param>
public sealed record NummernkreisDefinition(string Kennung, string Bezeichnung, string Format = "{N}", long? Von = null, long? Bis = null)
{
    /// <summary>
    /// Objekt des Kreises, <c>&lt;modul&gt;.&lt;objekt&gt;</c>. Kreise mit gleichem Objekt und Format (z. B. <c>material.artikel.*</c>)
    /// bilden Nummern im selben Raum; ihre Bereiche dürfen sich nicht überschneiden.
    /// </summary>
    public string Objekt => string.Join('.', Kennung.Split('.').Take(2));

    /// <summary>Können beide Kreise dieselbe Nummer bilden?</summary>
    public bool GleicherNummernraum(NummernkreisDefinition anderer)
    {
        ArgumentNullException.ThrowIfNull(anderer);
        return Objekt == anderer.Objekt && Format == anderer.Format;
    }
}

/// <summary>Eine vergebene Nummer: Laufnummer im Kreis und der formatierte Text.</summary>
public sealed record VergebeneNummer(long Laufnummer, string Text);

/// <summary>
/// Kern-Dienst für fachliche Nummern (Leitplanke F13, Zielmodell „Nummernkreise“): je Mandant eindeutig, fortlaufend,
/// sicher bei gleichzeitigem Anlegen. Der Mandant kommt aus dem Kontext (Sitzung bzw. Systemkontext), nie aus einem Parameter.
/// Vergeben wird in einer eigenen kurzen Anweisung; scheitert das Speichern danach, bleibt die Nummer ungenutzt (lückenarm).
/// </summary>
public interface INummernkreise
{
    /// <summary>
    /// Zieht die nächste Nummer des Kreises; legt den Kreis beim ersten Mal mit dem Bestand des Moduls an. Ist der Bereich
    /// verbraucht, wirft sie <see cref="NummernkreisErschoepftException"/> (409 mit Klartext) – nie eine Nummer außerhalb.
    /// </summary>
    Task<VergebeneNummer> NaechsteAsync(string kreis, CancellationToken ct = default);

    /// <summary>Die Nummer, die <see cref="NaechsteAsync"/> jetzt liefern würde, ohne sie zu verbrauchen.</summary>
    Task<string> VorschauAsync(string kreis, CancellationToken ct = default);

    /// <summary>
    /// Eine von Hand vergebene Nummer im Format des Kreises zieht den Kreis mindestens auf ihre Laufnummer nach, damit
    /// die nächste automatische Nummer dahinter liegt; Nummern in anderem Format oder außerhalb des Bereichs ändern nichts.
    /// </summary>
    Task NachziehenAsync(string kreis, string nummer, CancellationToken ct = default);

    /// <summary>Bereich, letzter Wert, freie Nummern und Warnung des Kreises im aktiven Mandanten, ohne etwas anzulegen.</summary>
    Task<Nummernkreisstand> StandAsync(string kreis, CancellationToken ct = default);
}

/// <summary>
/// Erweiterungspunkt für den Startwert eines Kreises: das besitzende Modul meldet die höchste schon vorhandene
/// Laufnummer (z. B. aus Daten vor dem Nummernkreisdienst). Wird nur beim ersten Zug je Mandant und Jahr gefragt.
/// </summary>
[Erweiterungspunkt]
public interface INummernkreisBestand
{
    /// <summary>Kreise, deren Bestand dieses Modul kennt.</summary>
    IReadOnlyList<string> Kreise { get; }

    /// <summary>Höchste vorhandene Laufnummer im aktiven Mandanten (und Jahr, falls der Kreis jährlich zählt), sonst 0.</summary>
    Task<long> HoechsteLaufnummerAsync(string kreis, int? jahr, CancellationToken ct = default);
}

/// <summary>Formatregeln der Nummernkreise (rein, ohne Datenbank).</summary>
public static partial class Nummernformat
{
    /// <summary>Höchste Stellenzahl für <c>{N:k}</c>.</summary>
    public const int MaxStellen = 12;

    /// <summary>Fehlertext oder null, wenn das Format gültig ist (genau ein <c>{N}</c>, höchstens ein Jahr, nur bekannte Platzhalter).</summary>
    public static string? Fehler(string? format)
    {
        if (string.IsNullOrWhiteSpace(format))
        {
            return "Das Format fehlt.";
        }
        var teile = Platzhalter().Matches(format);
        var ohne = Platzhalter().Replace(format, "");
        if (ohne.Contains('{', StringComparison.Ordinal) || ohne.Contains('}', StringComparison.Ordinal))
        {
            return $"Format '{format}': unbekannter Platzhalter (erlaubt: {{N}}, {{N:k}}, {{JJ}}, {{JJJJ}}).";
        }
        if (teile.Count(t => t.Groups["n"].Success) != 1)
        {
            return $"Format '{format}': genau ein {{N}} erforderlich.";
        }
        if (teile.Count(t => t.Groups["j"].Success) > 1)
        {
            return $"Format '{format}': höchstens ein Jahr.";
        }
        var stellen = teile.Select(t => t.Groups["k"]).FirstOrDefault(g => g.Success);
        return stellen is not null && (int.Parse(stellen.Value, CultureInfo.InvariantCulture) is < 1 or > MaxStellen)
            ? $"Format '{format}': Stellen 1 bis {MaxStellen}."
            : null;
    }

    /// <summary>Zählt der Kreis je Jahr neu (Format enthält <c>{JJ}</c> oder <c>{JJJJ}</c>)?</summary>
    public static bool JeJahr(string format) => Platzhalter().Matches(format).Any(t => t.Groups["j"].Success);

    /// <summary>Formatiert die Laufnummer, z. B. (<c>{JJ}-{N:6}</c>, 2026, 7) → <c>26-000007</c>.</summary>
    public static string Formatieren(string format, int jahr, long laufnummer)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(laufnummer);
        return Platzhalter().Replace(format, m =>
            m.Groups["n"].Success
                ? laufnummer.ToString(m.Groups["k"].Success ? new string('0', int.Parse(m.Groups["k"].Value, CultureInfo.InvariantCulture)) : "0", CultureInfo.InvariantCulture)
                : FormatJahr(m.Groups["j"].Value, jahr));
    }

    /// <summary>Laufnummer aus einer Nummer im Format des Jahres; null, wenn die Nummer nicht in dieses Format passt.</summary>
    public static long? Laufnummer(string format, int jahr, string? nummer)
    {
        if (nummer is null)
        {
            return null;
        }
        var muster = new StringBuilder("^");
        var rest = 0;
        foreach (Match m in Platzhalter().Matches(format))
        {
            muster.Append(Regex.Escape(format[rest..m.Index]));
            muster.Append(m.Groups["n"].Success
                ? m.Groups["k"].Success ? $"(?<lauf>[0-9]{{{m.Groups["k"].Value},18}})" : "(?<lauf>[1-9][0-9]{0,17})"
                : Regex.Escape(FormatJahr(m.Groups["j"].Value, jahr)));
            rest = m.Index + m.Length;
        }
        muster.Append(Regex.Escape(format[rest..])).Append('$');
        var treffer = Regex.Match(nummer, muster.ToString(), RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        return treffer.Success && long.TryParse(treffer.Groups["lauf"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var wert) ? wert : null;
    }

    /// <summary>Fester Anfang der Nummern eines Jahres (für Suchen mit <c>StartsWith</c>), z. B. <c>26-</c>.</summary>
    public static string Anfang(string format, int jahr)
    {
        var n = Platzhalter().Matches(format).First(t => t.Groups["n"].Success);
        return Platzhalter().Replace(format[..n.Index], m => FormatJahr(m.Groups["j"].Value, jahr));
    }

    private static string FormatJahr(string art, int jahr) =>
        art == "JJJJ" ? jahr.ToString("0000", CultureInfo.InvariantCulture) : (jahr % 100).ToString("00", CultureInfo.InvariantCulture);

    [GeneratedRegex(@"\{(?:(?<n>N)(?::(?<k>[0-9]{1,2}))?|(?<j>JJJJ|JJ))\}", RegexOptions.CultureInvariant)]
    private static partial Regex Platzhalter();
}
