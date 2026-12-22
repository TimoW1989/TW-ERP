using System.Text.RegularExpressions;

namespace TwErp.Partner.Domain;

/// <summary>Umsatzsteuerlicher Fall des Partners; Vorschlag aus Land und USt-IdNr., keine Steuerberatung.</summary>
internal enum Steuerfall
{
    Inland,
    EuMitUstIdNr,
    Drittland,
}

/// <summary>
/// USt-IdNr. prüfen, nur lokal: Aufbau je Land und Prüfziffer dort, wo ihr Verfahren eindeutig ist. Ob die Nummer vergeben ist und zum
/// Partner gehört, sagt das nicht. Länder ohne eindeutiges Verfahren (z. B. NL seit 2020, FR mit Buchstaben, ES) prüfen nur den Aufbau.
/// </summary>
internal static partial class UstIdNr
{
    public const int MaxLaenge = 14;

    /// <summary>Umsatzsteuerliches Kürzel je Land; nur Griechenland weicht ab (EL).</summary>
    private static string Kuerzel(string land) => land == "GR" ? "EL" : land;

    private static readonly Dictionary<string, (string Muster, string Beispiel, Func<string, bool>? Pruefziffer)> Regeln = new(StringComparer.Ordinal)
    {
        ["AT"] = ("U[0-9]{8}", "ATU und 8 Ziffern", Oesterreich),
        ["BE"] = ("[01][0-9]{9}", "BE und 10 Ziffern", Belgien),
        ["BG"] = ("[0-9]{9,10}", "BG und 9 oder 10 Ziffern", null),
        ["CY"] = ("[0-9]{8}[A-Z]", "CY, 8 Ziffern und ein Buchstabe", null),
        ["CZ"] = ("[0-9]{8,10}", "CZ und 8 bis 10 Ziffern", null),
        ["DE"] = ("[0-9]{9}", "DE und 9 Ziffern", Deutschland),
        ["DK"] = ("[0-9]{8}", "DK und 8 Ziffern", Daenemark),
        ["EE"] = ("[0-9]{9}", "EE und 9 Ziffern", null),
        ["EL"] = ("[0-9]{9}", "EL und 9 Ziffern", null),
        ["ES"] = ("[A-Z0-9][0-9]{7}[A-Z0-9]", "ES und 9 Zeichen", null),
        ["FI"] = ("[0-9]{8}", "FI und 8 Ziffern", Finnland),
        ["FR"] = ("[A-HJ-NP-Z0-9]{2}[0-9]{9}", "FR und 11 Zeichen", null),
        ["HR"] = ("[0-9]{11}", "HR und 11 Ziffern", null),
        ["HU"] = ("[0-9]{8}", "HU und 8 Ziffern", null),
        ["IE"] = ("[0-9][A-Z0-9+*][0-9]{5}[A-Z]{1,2}", "IE und 8 oder 9 Zeichen", null),
        ["IT"] = ("[0-9]{11}", "IT und 11 Ziffern", Italien),
        ["LT"] = ("([0-9]{9}|[0-9]{12})", "LT und 9 oder 12 Ziffern", null),
        ["LU"] = ("[0-9]{8}", "LU und 8 Ziffern", Luxemburg),
        ["LV"] = ("[0-9]{11}", "LV und 11 Ziffern", null),
        ["MT"] = ("[0-9]{8}", "MT und 8 Ziffern", null),
        ["NL"] = ("[A-Z0-9+*]{10}[0-9]{2}", "NL und 12 Zeichen", null),
        ["PL"] = ("[0-9]{10}", "PL und 10 Ziffern", Polen),
        ["PT"] = ("[0-9]{9}", "PT und 9 Ziffern", null),
        ["RO"] = ("[0-9]{2,10}", "RO und 2 bis 10 Ziffern", null),
        ["SE"] = ("[0-9]{10}01", "SE und 12 Ziffern, am Ende 01", null),
        ["SI"] = ("[0-9]{8}", "SI und 8 Ziffern", null),
        ["SK"] = ("[0-9]{10}", "SK und 10 Ziffern", null),
    };

    /// <summary>Großbuchstaben ohne Leer- und Trennzeichen; leer → null.</summary>
    public static string? Normalisieren(string? text)
    {
        var s = Trennzeichen().Replace(text ?? "", "").ToUpperInvariant();
        return s.Length == 0 ? null : s;
    }

    /// <summary>Meldung oder null. <paramref name="nummer"/> normalisiert. Ein Land außerhalb der EU darf eine Nummer aus der EU haben (dort registriert).</summary>
    public static string? Pruefe(string nummer, string land)
    {
        ArgumentNullException.ThrowIfNull(nummer);
        var kuerzel = nummer.Length >= 2 ? nummer[..2] : nummer;
        if (!Regeln.TryGetValue(kuerzel, out var regel))
        {
            return "Die USt-IdNr. beginnt mit dem Länderkürzel eines EU-Landes, z. B. DE und 9 Ziffern.";
        }
        if (Laender.Finde(land) is { Eu: true } && kuerzel != Kuerzel(land))
        {
            return $"Die USt-IdNr. beginnt mit {kuerzel}, das Land des Partners verlangt {Kuerzel(land)}.";
        }
        var rest = nummer[2..];
        if (!Regex.IsMatch(rest, $"^{regel.Muster}$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)))
        {
            return $"Aufbau der USt-IdNr.: {regel.Beispiel}.";
        }
        return regel.Pruefziffer?.Invoke(rest) == false ? "Die Prüfziffer der USt-IdNr. stimmt nicht. Bitte auf Zahlendreher prüfen." : null;
    }

    /// <summary>Prüft dieses Land auch die Prüfziffer?</summary>
    public static bool MitPruefziffer(string kuerzel) => Regeln.TryGetValue(kuerzel, out var r) && r.Pruefziffer is not null;

    /// <summary>Vorschlag; null, solange im EU-Ausland die USt-IdNr. fehlt (dann ist der Fall offen).</summary>
    public static Steuerfall? Steuerfallvorschlag(string land, string? nummer) =>
        land == Laender.Inland ? Steuerfall.Inland
        : Laender.Finde(land) is { Eu: false } ? Steuerfall.Drittland
        : nummer is not null ? Steuerfall.EuMitUstIdNr
        : null;

    private static int Z(string s, int i) => s[i] - '0';

    private static int Gewichtet(string s, params int[] gewichte) => gewichte.Select((g, i) => g * Z(s, i)).Sum();

    private static int Quersumme(int n) => (n / 10) + (n % 10);

    /// <summary>ISO 7064, Modulus 11,10.</summary>
    private static bool Deutschland(string s)
    {
        var produkt = 10;
        for (var i = 0; i < 8; i++)
        {
            var summe = (Z(s, i) + produkt) % 10;
            produkt = 2 * (summe == 0 ? 10 : summe) % 11;
        }
        return (11 - produkt) % 10 == Z(s, 8);
    }

    private static bool Oesterreich(string s)
    {
        var d = s[1..];
        var summe = Enumerable.Range(0, 7).Sum(i => i % 2 == 0 ? Z(d, i) : Quersumme(2 * Z(d, i)));
        return (10 - ((summe + 4) % 10)) % 10 == Z(d, 7);
    }

    private static bool Belgien(string s) => 97 - (long.Parse(s[..8], System.Globalization.CultureInfo.InvariantCulture) % 97) == long.Parse(s[8..], System.Globalization.CultureInfo.InvariantCulture);

    private static bool Daenemark(string s) => Gewichtet(s, 2, 7, 6, 5, 4, 3, 2, 1) % 11 == 0;

    private static bool Finnland(string s) => (11 - (Gewichtet(s, 7, 9, 10, 5, 8, 4, 2) % 11)) % 11 == Z(s, 7);

    /// <summary>Luhn.</summary>
    private static bool Italien(string s) => Enumerable.Range(0, 11).Sum(i => i % 2 == 0 ? Z(s, i) : Quersumme(2 * Z(s, i))) % 10 == 0;

    private static bool Luxemburg(string s) => int.Parse(s[..6], System.Globalization.CultureInfo.InvariantCulture) % 89 == int.Parse(s[6..], System.Globalization.CultureInfo.InvariantCulture);

    private static bool Polen(string s) => Gewichtet(s, 6, 5, 7, 2, 3, 4, 5, 6, 7) % 11 == Z(s, 9);

    [GeneratedRegex(@"[\s.\-/]")]
    private static partial Regex Trennzeichen();
}
