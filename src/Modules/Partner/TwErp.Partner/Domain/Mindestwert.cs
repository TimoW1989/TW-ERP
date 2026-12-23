using System.Globalization;
using System.Text.RegularExpressions;

namespace TwErp.Partner.Domain;

/// <summary>
/// Mindestauftragswert (netto, €) eines Kunden. Der Betrag gehört hierher, die Rechnung „auffüllen“ dem Modul preise. Gespeichert wird nur, was vom
/// Standard des Mandanten abweicht; 0 heißt „kein Mindestauftragswert“.
/// </summary>
internal static partial class Mindestwert
{
    /// <summary>Standard ab Werk, bis der Administrator einen anderen setzt.</summary>
    public const decimal StandardAbWerk = 250m;

    public const decimal Hoechstens = 9_999_999m;

    public const string Fehlertext = "Ein Betrag von 0 bis 9.999.999 € mit höchstens zwei Nachkommastellen.";

    public static decimal Wirksam(decimal? eigener, decimal standard) => eigener ?? standard;

    public static bool Gueltig(decimal betrag) => betrag is >= 0m and <= Hoechstens && decimal.Round(betrag, 2) == betrag;

    /// <summary>Deutsche Schreibweise aus einer Datei: „250“, „1.250,50 €“, „250.00“; null, wenn der Text kein gültiger Betrag ist.</summary>
    public static decimal? Lesen(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var t = Waehrung().Replace(string.Concat(text.Where(z => !char.IsWhiteSpace(z))), "");
        var zahl = Gruppiert().IsMatch(t) ? t.Replace(".", "", StringComparison.Ordinal).Replace(',', '.') : Einfach().IsMatch(t) ? t.Replace(',', '.') : null;
        return decimal.TryParse(zahl, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var betrag) && Gueltig(betrag) ? betrag : null;
    }

    [GeneratedRegex("€|EUR$|^EUR", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Waehrung();

    [GeneratedRegex(@"^[1-9][0-9]{0,2}(\.[0-9]{3})+(,[0-9]{1,2})?$", RegexOptions.CultureInvariant)]
    private static partial Regex Gruppiert();

    [GeneratedRegex(@"^[0-9]{1,7}([.,][0-9]{1,2})?$", RegexOptions.CultureInvariant)]
    private static partial Regex Einfach();
}
