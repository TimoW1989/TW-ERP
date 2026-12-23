using System.Text.RegularExpressions;
using TwErp.Druck.Contracts;

namespace TwErp.Druck.Domain;

/// <summary>
/// Anklickbare Ziele im PDF. Nur aus den Feldern für Telefon, E-Mail und Internet, nie aus freiem Text, und nur mit den drei Arten <c>mailto</c>, <c>tel</c> und
/// <c>https</c>: Ein Beleg darf niemanden an eine Adresse schicken, die nicht sichtbar dasteht.
/// </summary>
internal static partial class Verweise
{
    /// <summary>Ziel einer Bezugsangabe, wenn sie Telefon oder E-Mail des Ansprechpartners ist.</summary>
    public static string? Ziel(string wert, Belegkontakt? kontakt) =>
        kontakt is null ? null : wert == kontakt.EMail ? Mail(wert) : wert == kontakt.Telefon ? Telefon(wert) : null;

    /// <summary>E-Mail oder Internetadresse aus den Firmendaten.</summary>
    public static string? Ziel(string wert) => Mail(wert) ?? (Netz().IsMatch(wert) ? "https://" + wert[(wert.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? 8 : 0)..] : null);

    private static string? Mail(string wert) => Adresse().IsMatch(wert) ? "mailto:" + wert : null;

    /// <summary>Nur Ziffern und das führende Plus; „(0)“ im internationalen Format wählt man nicht mit.</summary>
    private static string? Telefon(string wert)
    {
        if (!Nummer().IsMatch(wert))
        {
            return null;
        }
        var rein = wert.Replace("(0)", "", StringComparison.Ordinal);
        return "tel:" + (rein.TrimStart().StartsWith('+') ? "+" : "") + string.Concat(rein.Where(char.IsAsciiDigit));
    }

    [GeneratedRegex(@"^[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)+\z", RegexOptions.CultureInvariant)]
    private static partial Regex Adresse();

    [GeneratedRegex(@"^(https://)?[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)+(/[A-Za-z0-9._~/-]*)?\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex Netz();

    [GeneratedRegex(@"^\+?[0-9 ()/.-]{3,40}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Nummer();
}
