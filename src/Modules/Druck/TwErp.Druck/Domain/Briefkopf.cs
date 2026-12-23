namespace TwErp.Druck.Domain;

/// <summary>Geprüftes Logo: kanonisch neu geschriebenes PNG ohne Transparenz oder JPEG ohne Zusatzangaben.</summary>
internal sealed record Logo(byte[] Inhalt, bool Png, int Breite, int Hoehe);

/// <summary>Absenderangaben des Mandanten, schon in der Sprache des Belegs.</summary>
/// <param name="Absenderzeile">Kleine Zeile über der Anschrift im Fensterfeld.</param>
/// <param name="Kopfzeilen">Text unter dem Firmennamen.</param>
/// <param name="Fuss">Spalten im Seitenfuß.</param>
internal sealed record Briefkopf(string Firma, string? Absenderzeile, string? Kopfzeilen, IReadOnlyList<string> Fuss, Logo? Logo)
{
    /// <summary>Absätze über die ganze Breite unter den Spalten.</summary>
    public IReadOnlyList<string> Fusszeilen { get; init; } = [];

    /// <summary>Texte im Seitenfuß, die im PDF anklickbar sind: E-Mail und Internetadresse aus den Firmendaten.</summary>
    public IReadOnlyList<string> Adressen { get; init; } = [];
}

/// <summary>Grenzen der Pflege (OVT1, OX02); darüber passt der Briefkopf nicht mehr auf die Seite.</summary>
internal static class Briefkopfregeln
{
    public const int AbsenderMaxLaenge = 120;
    public const int KopfMaxLaenge = 300;
    public const int KopfMaxZeilen = 4;

    /// <summary>Fasst auch die vier Spalten zu je 300 Zeichen, die der Seitenfuß bis v2026.12.21 hatte.</summary>
    public const int ZusatzMaxLaenge = 1300;
    public const int ZusatzMaxZeilen = 6;

    /// <summary>Zeilenumbrüche vereinheitlichen, Ränder abschneiden; leer wird null.</summary>
    public static string? Leer(string? text)
    {
        var t = text?.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Trim();
        return string.IsNullOrEmpty(t) ? null : t;
    }

    /// <summary>Meldung oder null. Zeichen, die die Belegschrift nicht hat, sollen schon bei der Pflege auffallen.</summary>
    public static string? Pruefe(string? text, int maxLaenge, int maxZeilen)
    {
        if (Leer(text) is not { } t)
        {
            return null;
        }
        if (t.Length > maxLaenge)
        {
            return $"Höchstens {maxLaenge} Zeichen.";
        }
        if (t.Count(z => z == '\n') >= maxZeilen)
        {
            return maxZeilen == 1 ? "Nur eine Zeile." : $"Höchstens {maxZeilen} Zeilen.";
        }
        return Unbekannt(t);
    }

    public static string? Unbekannt(string text)
    {
        var unbekannt = new List<string>();
        Belegsatz.Saeubern(text, unbekannt);
        return unbekannt.Count == 0 ? null : $"Die Belegschrift kennt diese Zeichen nicht: {string.Join(' ', unbekannt.Distinct().Take(5))}";
    }
}
