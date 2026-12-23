using System.Text.RegularExpressions;

namespace TwErp.Druck.Domain;

/// <summary>
/// Kennnummern der eigenen Firma: Aufbau und Prüfziffer, nur lokal. Ob eine Nummer vergeben ist, sagt das nicht. Die Firmendaten gelten für
/// einen Sitz in Deutschland, deshalb gibt es bei der USt-IdNr. nur die deutsche; ausländische Nummern prüft der Partnerstamm.
/// </summary>
internal static partial class Kennnummern
{
    /// <summary>Länge der IBAN je Land (SEPA-Raum); andere Länder prüfen nur die Prüfziffer.</summary>
    private static readonly Dictionary<string, int> Ibanlaenge = new(StringComparer.Ordinal)
    {
        ["AD"] = 24,
        ["AT"] = 20,
        ["BE"] = 16,
        ["BG"] = 22,
        ["CH"] = 21,
        ["CY"] = 28,
        ["CZ"] = 24,
        ["DE"] = 22,
        ["DK"] = 18,
        ["EE"] = 20,
        ["ES"] = 24,
        ["FI"] = 18,
        ["FR"] = 27,
        ["GB"] = 22,
        ["GR"] = 27,
        ["HR"] = 21,
        ["HU"] = 28,
        ["IE"] = 22,
        ["IS"] = 26,
        ["IT"] = 27,
        ["LI"] = 21,
        ["LT"] = 20,
        ["LU"] = 20,
        ["LV"] = 21,
        ["MC"] = 27,
        ["MT"] = 31,
        ["NL"] = 18,
        ["NO"] = 15,
        ["PL"] = 28,
        ["PT"] = 25,
        ["RO"] = 24,
        ["SE"] = 24,
        ["SI"] = 19,
        ["SK"] = 24,
        ["SM"] = 27,
        ["VA"] = 22,
    };

    /// <summary>Großbuchstaben ohne Leerraum; leer wird null.</summary>
    public static string? Kompakt(string? text)
    {
        var s = Leerraum().Replace(text ?? "", "").ToUpperInvariant();
        return s.Length == 0 ? null : s;
    }

    /// <summary>Meldung oder null; <paramref name="iban"/> kompakt.</summary>
    public static string? PruefeIban(string iban)
    {
        if (!Ibanaufbau().IsMatch(iban))
        {
            return "Eine IBAN beginnt mit zwei Buchstaben und zwei Ziffern, z. B. DE und 20 Ziffern.";
        }
        if (Ibanlaenge.TryGetValue(iban[..2], out var laenge) && iban.Length != laenge)
        {
            return $"Eine IBAN mit {iban[..2]} hat {laenge} Zeichen, hier sind es {iban.Length}.";
        }
        if (iban.StartsWith("DE", StringComparison.Ordinal) && !iban[2..].All(char.IsAsciiDigit))
        {
            return "Eine IBAN mit DE hat danach nur Ziffern.";
        }
        return Rest97(iban[4..] + iban[..4]) == 1 && iban[2..4] is not ("00" or "01" or "99") ? null : "Die Prüfziffer der IBAN stimmt nicht. Bitte auf Zahlendreher prüfen.";
    }

    /// <summary>ISO 7064, Modulus 97-10; Buchstaben zählen als 10 bis 35.</summary>
    public static int Rest97(string zeichen)
    {
        var rest = 0;
        foreach (var z in zeichen)
        {
            rest = char.IsAsciiDigit(z) ? ((rest * 10) + (z - '0')) % 97 : ((rest * 100) + (z - 'A' + 10)) % 97;
        }
        return rest;
    }

    /// <summary>In Vierergruppen mit geschütztem Leerzeichen: Sie bricht im Seitenfuß nicht um.</summary>
    public static string IbanLesbar(string iban) => string.Join('\u00A0', iban.Chunk(4).Select(g => new string(g)));

    public static string? PruefeBic(string bic) => Bicaufbau().IsMatch(bic) ? null : "Ein BIC hat 8 oder 11 Zeichen: vier für die Bank, zwei für das Land, zwei für den Ort und wahlweise drei für die Filiale.";

    public static string? PruefeUstIdNr(string nummer)
    {
        if (!Ustaufbau().IsMatch(nummer))
        {
            return "Aufbau der USt-IdNr.: DE und 9 Ziffern.";
        }
        // ISO 7064, Modulus 11,10.
        var produkt = 10;
        foreach (var z in nummer[2..10])
        {
            var summe = (z - '0' + produkt) % 10;
            produkt = 2 * (summe == 0 ? 10 : summe) % 11;
        }
        return (11 - produkt) % 10 == nummer[10] - '0' ? null : "Die Prüfziffer der USt-IdNr. stimmt nicht. Bitte auf Zahlendreher prüfen.";
    }

    /// <summary>Nur der Aufbau: Für die Wirtschafts-Identifikationsnummer ist hier keine Prüfziffer hinterlegt.</summary>
    public static string? PruefeWirtschaftsIdNr(string nummer) => Widaufbau().IsMatch(nummer) ? null : "Aufbau der W-IdNr.: DE, 9 Ziffern, Bindestrich und 5 Ziffern.";

    public static string? PruefeSteuernummer(string nummer) =>
        nummer.All(z => char.IsAsciiDigit(z) || z is '/' or ' ') && nummer.Count(char.IsAsciiDigit) is >= 10 and <= 13 ? null : "Eine Steuernummer hat 10 bis 13 Ziffern, wahlweise mit Schrägstrichen.";

    /// <summary>„hrb12345 b“ wird „HRB 12345 B“; Unbekanntes bleibt stehen und fällt bei der Prüfung auf.</summary>
    public static string? Registernummer(string? text)
    {
        var t = Briefkopfregeln.Leer(text);
        return t is not null && Registeraufbau().Match(t) is { Success: true } m
            ? $"{m.Groups[1].Value.ToUpperInvariant()} {m.Groups[2].Value}{(m.Groups[3].Length > 0 ? " " + m.Groups[3].Value.ToUpperInvariant() : "")}"
            : t;
    }

    /// <param name="abteilung"><c>HRA</c> oder <c>HRB</c>; null = jedes Register.</param>
    public static string? PruefeRegisternummer(string nummer, string? abteilung) =>
        abteilung is null ? nummer.Length <= 40 ? null : "Höchstens 40 Zeichen."
        : Registeraufbau().IsMatch(nummer) && nummer.StartsWith(abteilung, StringComparison.OrdinalIgnoreCase) ? null
        : $"Für diese Rechtsform: {abteilung} und die Nummer, z. B. {abteilung} 12345.";

    [GeneratedRegex(@"\s")]
    private static partial Regex Leerraum();

    [GeneratedRegex("^[A-Z]{2}[0-9]{2}[A-Z0-9]{11,30}$")]
    private static partial Regex Ibanaufbau();

    [GeneratedRegex("^[A-Z]{6}[A-Z0-9]{2}([A-Z0-9]{3})?$")]
    private static partial Regex Bicaufbau();

    [GeneratedRegex("^DE[0-9]{9}$")]
    private static partial Regex Ustaufbau();

    [GeneratedRegex("^DE[0-9]{9}-[0-9]{5}$")]
    private static partial Regex Widaufbau();

    [GeneratedRegex(@"^(HRA|HRB)\s*([0-9]{1,7})\s*([A-Z]{0,3})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Registeraufbau();
}
