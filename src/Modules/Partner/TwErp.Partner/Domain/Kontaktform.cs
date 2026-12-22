using System.Text.RegularExpressions;

namespace TwErp.Partner.Domain;

/// <summary>Telefon und E-Mail: Form prüfen und vergleichbar machen.</summary>
internal static partial class Kontaktform
{
    /// <summary>Anbieter von Privatpostfächern: gleiche Domäne sagt dort nichts über die Firma.</summary>
    private static readonly HashSet<string> Postfachanbieter = new(StringComparer.OrdinalIgnoreCase)
    {
        "gmx.de", "gmx.net", "gmx.at", "gmx.ch", "web.de", "t-online.de", "freenet.de", "gmail.com", "googlemail.com", "outlook.com", "outlook.de",
        "hotmail.com", "hotmail.de", "live.de", "yahoo.com", "yahoo.de", "icloud.com", "me.com", "aol.com", "posteo.de", "mailbox.org",
    };

    public static bool IstEMail(string? text) => text is not null && EMailmuster().IsMatch(text);

    public static bool IstTelefon(string? text) => text is not null && Telefonmuster().IsMatch(text) && text.Count(char.IsAsciiDigit) >= 3;

    /// <summary>Firmendomäne der Adresse, klein; null bei ungültiger Adresse und bei Privatpostfächern.</summary>
    public static string? Domaene(string? email)
    {
        if (email is null || !IstEMail(email))
        {
            return null;
        }
        var domaene = email[(email.LastIndexOf('@') + 1)..].ToLowerInvariant();
        return Postfachanbieter.Contains(domaene) ? null : domaene;
    }

    /// <summary>Nur Ziffern in internationaler Form: „+49 (0)30 1234-5“, „0049 30 12345“ und „030/12345“ (Land DE) → <c>4930 12345</c> ohne Leerzeichen.</summary>
    public static string? Telefonschluessel(string? text, string land)
    {
        if (!IstTelefon(text))
        {
            return null;
        }
        var ohneKlammernull = text!.Replace("(0)", "", StringComparison.Ordinal).Trim();
        var ziffern = string.Concat(ohneKlammernull.Where(char.IsAsciiDigit));
        if (ohneKlammernull.StartsWith('+'))
        {
            return ziffern;
        }
        if (ziffern.StartsWith("00", StringComparison.Ordinal))
        {
            return ziffern[2..];
        }
        return ziffern.StartsWith('0') && Laender.Finde(land)?.Vorwahl is { } vorwahl ? vorwahl + ziffern[1..] : ziffern;
    }

    [GeneratedRegex(@"^[^\s@<>(),;:""\\]+@[A-Za-z0-9](?:[A-Za-z0-9.-]*[A-Za-z0-9])?\.[A-Za-z]{2,}$", RegexOptions.CultureInvariant)]
    private static partial Regex EMailmuster();

    [GeneratedRegex(@"^\+?[0-9 ()/.\-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex Telefonmuster();
}
