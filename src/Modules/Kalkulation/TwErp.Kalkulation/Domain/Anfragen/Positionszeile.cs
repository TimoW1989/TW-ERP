using System.Globalization;
using System.Text.RegularExpressions;
using TwErp.Material.Contracts;

namespace TwErp.Kalkulation.Domain.Anfragen;

/// <summary>
/// Eine Zeile der Teileliste, wie sie eingefügt, eingetippt oder aus einer Zeichnung gelesen wurde: alles Text, damit auch Unlesbares sichtbar bleibt
/// und berichtigt werden kann. Gelesen wird sie an genau einer Stelle, <see cref="Positionsleser"/>.
/// </summary>
/// <param name="Staffel">Eigene Mengen, z. B. „10/50/200“; leer = die der Anfrage.</param>
/// <param name="Verfahren">Kennung (<c>drehteil</c>) oder Text („Drehen“); leer = Vorschlag aus der Bezeichnung.</param>
public sealed record Positionszeile(
    string? Zeichnungsnummer = null, string? Index = null, string? Bezeichnung = null, string? Werkstoff = null, string? Oberflaeche = null, string? Gewicht = null,
    string? Menge = null, string? Staffel = null, string? Wunschtermin = null, string? Verfahren = null, string? KundenSachnummer = null, string? Bemerkung = null);

/// <summary>
/// Gelesene Zeile. <paramref name="Index"/> ist <see cref="Zeichnungsindex.Offen"/>, wenn er fehlt, und <see cref="Zeichnungsindex.Ohne"/>, wenn es keine Zeichnung gibt;
/// dann ist <paramref name="Zeichnungsnummer"/> leer, bis die Übernahme die Ersatzkennung vergibt.
/// </summary>
/// <param name="VerfahrenVorgeschlagen">Das Verfahren stammt aus Bezeichnung und Werkstoff, nicht aus der Zeile.</param>
public sealed record Positionsangabe(
    string Zeichnungsnummer, string Index, string Bezeichnung, string? Werkstoff, string? Oberflaeche, decimal? GewichtKg, int? Menge, IReadOnlyList<int>? Staffelmengen,
    DateOnly? Wunschtermin, string Verfahren, bool VerfahrenVorgeschlagen, string? KundenSachnummer, string? Bemerkung)
{
    public bool OhneZeichnung => Zeichnungsnummer.Length == 0 && Index == Zeichnungsindex.Ohne;
}

/// <summary>Gelesene Zeile mit Meldungen je Feld (JSON-Name der <see cref="Positionszeile"/>) und Hinweisen, die nichts verhindern.</summary>
public sealed record Leseergebnis(Positionsangabe Angabe, IReadOnlyDictionary<string, string> Fehler, IReadOnlyList<string> Hinweise);

/// <summary>Liest eine <see cref="Positionszeile"/> mit den Schreibweisen aus deutschen und englischen Tabellen. Wirft nie.</summary>
public static partial class Positionsleser
{
    public const int ZeichnungsnummerMaxLaenge = 40;
    public const int IndexMaxLaenge = 10;
    public const int BezeichnungMaxLaenge = 120;
    public const int TextMaxLaenge = 100;
    public const int SachnummerMaxLaenge = 40;
    public const int BemerkungMaxLaenge = 200;
    public const decimal GewichtMaxKg = 100_000m;

    /// <summary>So schreiben Kunden „kein Index“.</summary>
    private static readonly HashSet<string> OhneIndex = new(StringComparer.OrdinalIgnoreCase) { "", "?", "-", "–", "—", "offen", "ohne", "fehlt", "k.a.", "n/a", "na", "none" };

    [GeneratedRegex(@"^\d+([.,]\d+)?E\+?\d+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Exponent();

    [GeneratedRegex(@"^(?:ca\.?|~)?\s*([\d.,'\s]+?)\s*(kg|g|t)?\.?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Gewichtsform();

    [GeneratedRegex(@"\s*(stück|stueck|stck|stk|st|pcs|pc|x)\.?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Stueck();

    [GeneratedRegex(@"^kw\s*(\d{1,2})(?:\s*[/.\-]\s*(\d{2}|\d{4}))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Kalenderwoche();

    public static Leseergebnis Lesen(Positionszeile zeile, DateOnly heute)
    {
        ArgumentNullException.ThrowIfNull(zeile);
        var fehler = new Dictionary<string, string>(StringComparer.Ordinal);
        var hinweise = new List<string>();

        string? Kann(string feld, string was, string? text, int laenge)
        {
            var t = Saeubern(text);
            if (t.Length > laenge)
            {
                fehler[feld] = $"{was} darf höchstens {laenge} Zeichen haben.";
            }
            return t.Length == 0 ? null : t;
        }

        var nummer = Kann("zeichnungsnummer", "Die Zeichnungsnummer", zeile.Zeichnungsnummer, ZeichnungsnummerMaxLaenge) ?? "";
        // Keine Zeichnung, aber ein Name: ein Teil vom Telefon. Wer einen Index nennt, hat eine Zeichnung vor sich.
        var ohneZeichnung = nummer.Length == 0 && OhneIndex.Contains(Saeubern(zeile.Index)) && Saeubern(zeile.Bezeichnung).Length > 0;
        if (nummer.Length == 0)
        {
            if (!ohneZeichnung)
            {
                fehler["zeichnungsnummer"] = "Die Zeichnungsnummer fehlt.";
            }
        }
        else if (Summenzeilen.IstWort(nummer))
        {
            fehler["zeichnungsnummer"] = $"„{Kurz(nummer)}“ ist eine Summen- oder Fußzeile, kein Teil. Zeile herausnehmen oder die Zeichnungsnummer eintragen.";
        }
        else if (Exponent().IsMatch(nummer))
        {
            fehler["zeichnungsnummer"] = $"Die Tabelle hat die Nummer gerundet ({nummer}). Von der Zeichnung abschreiben oder die Spalte vor dem Kopieren als Text formatieren.";
        }
        else if (!nummer.Any(char.IsLetterOrDigit))
        {
            fehler["zeichnungsnummer"] = "Die Zeichnungsnummer braucht mindestens einen Buchstaben oder eine Ziffer.";
        }
        var index = Saeubern(zeile.Index);
        if (OhneIndex.Contains(index))
        {
            index = ohneZeichnung ? Zeichnungsindex.Ohne : Zeichnungsindex.Offen;
        }
        else if (index.Length > IndexMaxLaenge)
        {
            fehler["index"] = $"Der Index darf höchstens {IndexMaxLaenge} Zeichen haben.";
        }
        var bezeichnung = Kann("bezeichnung", "Die Bezeichnung", zeile.Bezeichnung, BezeichnungMaxLaenge) ?? "";
        if (ohneZeichnung && Summenzeilen.IstWort(bezeichnung))
        {
            fehler["bezeichnung"] = $"„{Kurz(bezeichnung)}“ ist eine Summen- oder Fußzeile, kein Teil. Zeile herausnehmen oder das Teil benennen.";
        }
        var werkstoff = Kann("werkstoff", "Der Werkstoff", zeile.Werkstoff, TextMaxLaenge);
        var oberflaeche = Kann("oberflaeche", "Die Oberfläche", zeile.Oberflaeche, TextMaxLaenge);
        var sachnummer = Kann("kundenSachnummer", "Die Kunden-Sachnummer", zeile.KundenSachnummer, SachnummerMaxLaenge);
        var bemerkung = Kann("bemerkung", "Die Bemerkung", zeile.Bemerkung, BemerkungMaxLaenge);

        var gewicht = Gewicht(Saeubern(zeile.Gewicht), fehler, hinweise);
        var (menge, staffel) = Mengen(Saeubern(zeile.Menge), Saeubern(zeile.Staffel), fehler);
        var termin = Termin(Saeubern(zeile.Wunschtermin), heute, fehler);

        var verfahren = Saeubern(zeile.Verfahren);
        var erkannt = Verfahrensvorschlag.AusText(verfahren);
        if (verfahren.Length > 0 && erkannt is null)
        {
            hinweise.Add($"Verfahren „{Kurz(verfahren)}“ ist nicht bekannt und zählt als „sonstig“.");
            erkannt = Verfahrensvorschlag.Sonstig;
        }
        var vorschlag = erkannt ?? Verfahrensvorschlag.AusBezeichnung(bezeichnung);
        return new(new(nummer, index, bezeichnung, werkstoff, oberflaeche, gewicht, menge, staffel, termin, vorschlag, erkannt is null, sachnummer, bemerkung), fehler, hinweise);
    }

    /// <summary>
    /// Zelltext in einer Zeile: geschützte und mehrfache Leerzeichen, Umbrüche und Steuerzeichen werden ein Leerzeichen; <c>="0012"</c> und das
    /// führende Hochkomma, mit denen Tabellen Nummern vor dem Umwandeln schützen, fallen weg.
    /// </summary>
    public static string Saeubern(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return "";
        }
        var t = string.Join(' ', new string([.. text.Select(z => char.IsWhiteSpace(z) || char.IsControl(z) || z is '\uFEFF' or '\u200B' ? ' ' : z)]).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (t.Length > 3 && t.StartsWith("=\"", StringComparison.Ordinal) && t.EndsWith('"'))
        {
            t = t[2..^1].Trim();
        }
        return t.Length > 1 && t[0] == '\'' && t[^1] != '\'' ? t[1..].Trim() : t;
    }

    private static string Kurz(string text) => text.Length <= 40 ? text : text[..40] + "…";

    private static decimal? Gewicht(string text, Dictionary<string, string> fehler, List<string> hinweise)
    {
        if (text.Length == 0 || text is "-" or "–")
        {
            return null;
        }
        var m = Gewichtsform().Match(Kurz(text));
        if (!m.Success || Dezimal(m.Groups[1].Value) is not { } wert)
        {
            fehler["gewicht"] = $"„{Kurz(text)}“ ist kein Gewicht (z. B. 1,41 kg).";
            return null;
        }
        var kg = m.Groups[2].Value.ToUpperInvariant() switch { "G" => wert / 1000m, "T" => wert * 1000m, _ => wert };
        if (kg is <= 0 or > GewichtMaxKg)
        {
            fehler["gewicht"] = $"Das Gewicht muss größer 0 und höchstens {GewichtMaxKg:#,##0} kg sein.";
            return null;
        }
        // „1.250“ ist englisch 1,25 und deutsch 1250: gelesen wird es als Dezimalpunkt, aber nicht stillschweigend.
        if (EinPunktDreiStellen().IsMatch(m.Groups[1].Value.Trim()))
        {
            var de = CultureInfo.GetCultureInfo("de-DE");
            hinweise.Add($"Gewicht „{text}“ ist mehrdeutig: gelesen als {kg.ToString("#,##0.######", de)} kg, nicht {(kg * 1000m).ToString("#,##0.######", de)} kg. Bitte prüfen.");
        }
        return decimal.Round(kg, 6);
    }

    [GeneratedRegex(@"^[1-9]\d{0,2}\.\d{3}$", RegexOptions.CultureInvariant)]
    private static partial Regex EinPunktDreiStellen();

    /// <summary>
    /// Zahl mit Komma oder Punkt: Stehen beide, trennt das letzte die Dezimalstellen; mehrere gleiche sind Tausendertrenner. Tausender zählen nur in echten
    /// Gruppen (<see cref="Tausender"/>), sonst null: „0.016.500“ und „1 5“ werden nicht zurechtgelesen.
    /// </summary>
    internal static decimal? Dezimal(string text)
    {
        var t = text;
        var (komma, punkt) = (t.LastIndexOf(','), t.LastIndexOf('.'));
        var trenner = komma < 0 && punkt < 0 ? -1 : Math.Max(komma, punkt);
        if (trenner >= 0 && (komma < 0 || punkt < 0) && t.Count(z => z is ',' or '.') > 1)
        {
            trenner = -1;
        }
        var vorne = trenner < 0 ? t : t[..trenner];
        if (!vorne.All(char.IsAsciiDigit) && !Tausender().IsMatch(vorne))
        {
            return null;
        }
        var ganz = new string([.. vorne.Where(char.IsAsciiDigit)]);
        var bruch = trenner < 0 ? "" : t[(trenner + 1)..];
        return (ganz.Length > 0 || bruch.Length > 0) && ganz.Length <= 12 && bruch.Length <= 12 && bruch.All(char.IsAsciiDigit)
            && decimal.TryParse($"{(ganz.Length == 0 ? "0" : ganz)}.{(bruch.Length == 0 ? "0" : bruch)}", NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var wert) ? wert : null;
    }

    /// <summary>
    /// Eigene Mengen der Position. Eine Zahl heißt „nur diese Menge“, mehrere sind ihre Staffel; nur wer Menge und Staffel getrennt angibt, nennt damit die
    /// Menge, deren Preis in der Liste steht.
    /// </summary>
    private static (int? Menge, IReadOnlyList<int>? Staffel) Mengen(string menge, string staffel, Dictionary<string, string> fehler)
    {
        var eigene = Liste(menge, "menge", fehler);
        var liste = Liste(staffel, "staffel", fehler);
        if (liste is null && eigene is { Count: > 1 })
        {
            (liste, eigene) = (eigene, null);
        }
        var haupt = eigene?[0];
        if (liste is not null && Staffelregeln.Pruefe(haupt ?? liste[0], [.. liste]) is { } zuViele)
        {
            fehler[staffel.Length > 0 ? "staffel" : "menge"] = zuViele;
        }
        return liste is null ? (null, eigene) : (haupt, liste);
    }

    /// <summary>1 bis 3 Ziffern, die erste nicht 0, dann Gruppen zu genau drei mit immer demselben Trenner; dieselbe Regel wie in der Oberfläche (parseNumber).</summary>
    [GeneratedRegex(@"^[1-9]\d{0,2}([.,' ])\d{3}(?:\1\d{3})*$", RegexOptions.CultureInvariant)]
    private static partial Regex Tausender();

    /// <summary>Aufsteigend und eindeutig, null = keine Angabe.</summary>
    private static List<int>? Liste(string text, string feld, Dictionary<string, string> fehler)
    {
        if (text.Length == 0 || text is "-" or "–")
        {
            return null;
        }
        if (text.Length > 100)
        {
            fehler[feld] = $"„{Kurz(text)}“ ist keine Menge.";
            return null;
        }
        // „1 000“ ist eine Zahl, „50 200 500“ sind drei; die Null am Anfang des zweiten Teils entscheidet.
        var teile = text.Split(['/', ';', '|', '+'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .SelectMany(t => Tausender().IsMatch(t) && (t.Contains('.', StringComparison.Ordinal) || t.Contains('\'', StringComparison.Ordinal) || t.Split(' ').Skip(1).All(x => x[0] == '0')) ? [t] : t.Split(' ', StringSplitOptions.RemoveEmptyEntries).AsEnumerable())
            .Select(t => Stueck().Replace(t, "")).Where(t => t.Length > 0).ToList();
        var mengen = new List<int>();
        foreach (var teil in teile)
        {
            var ganz = teil.EndsWith(",00", StringComparison.Ordinal) || teil.EndsWith(",0", StringComparison.Ordinal) ? teil[..teil.IndexOf(',', StringComparison.Ordinal)] : teil;
            var ziffern = !ganz.Contains(',', StringComparison.Ordinal) && Tausender().IsMatch(ganz) ? new string([.. ganz.Where(char.IsAsciiDigit)]) : ganz;
            if (!int.TryParse(ziffern, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n <= 0 || n > Rechenkern.Grenzen.Menge)
            {
                fehler[feld] = $"„{Kurz(text)}“ ist keine Menge (ganze Zahl, z. B. 50; mehrere mit Schrägstrich, z. B. 10/50/200).";
                return null;
            }
            mengen.Add(n);
        }
        if (mengen.Count == 0)
        {
            fehler[feld] = $"„{Kurz(text)}“ ist keine Menge.";
            return null;
        }
        return [.. mengen.Distinct().Order()];
    }

    private static readonly string[] Datumsformen = ["d.M.yyyy", "d.M.yy", "yyyy-M-d", "d-M-yyyy", "yyyy-MM-dd HH:mm:ss", "d.M.yyyy HH:mm", "d.M.yyyy HH:mm:ss"];

    private static DateOnly? Termin(string text, DateOnly heute, Dictionary<string, string> fehler)
    {
        if (text.Length == 0 || text is "-" or "–")
        {
            return null;
        }
        DateOnly? tag = null;
        if (DateTime.TryParseExact(text, Datumsformen, CultureInfo.GetCultureInfo("de-DE"), DateTimeStyles.None, out var datum))
        {
            tag = DateOnly.FromDateTime(datum);
        }
        else if (Kalenderwoche().Match(text) is { Success: true } kw)
        {
            var woche = int.Parse(kw.Groups[1].Value, CultureInfo.InvariantCulture);
            var jahr = kw.Groups[2] is { Success: true, Value: var j } ? int.Parse(j, CultureInfo.InvariantCulture) is var z && z < 100 ? 2000 + z : z : heute.Year;
            if (woche >= 1 && jahr is > 2000 and < 2100 && woche <= ISOWeek.GetWeeksInYear(jahr))
            {
                // Ohne Jahr ist eine vergangene Woche die des nächsten Jahres; geliefert wird bis zum Freitag.
                tag = DateOnly.FromDateTime(ISOWeek.ToDateTime(jahr, woche, DayOfWeek.Friday));
                if (!kw.Groups[2].Success && tag < heute && woche <= ISOWeek.GetWeeksInYear(jahr + 1))
                {
                    tag = DateOnly.FromDateTime(ISOWeek.ToDateTime(jahr + 1, woche, DayOfWeek.Friday));
                }
            }
        }
        if (tag is null || tag.Value.Year is < 2000 or > 2100)
        {
            fehler["wunschtermin"] = $"„{Kurz(text)}“ ist kein Datum (TT.MM.JJJJ oder KW 5/2027).";
            return null;
        }
        return tag;
    }
}

/// <summary>Vorschlag für das Verfahren (Vorlage des Vorartikels), damit es niemand je Zeile wählen muss; am Vorartikel bis zur Freigabe änderbar.</summary>
public static class Verfahrensvorschlag
{
    public const string Sonstig = "fertigteil-sonstig";

    /// <summary>Vorlagen, die eine Anfrageposition haben kann (Zeichnungsteile und Baugruppen des Moduls Material).</summary>
    public static IReadOnlyList<string> Alle { get; } = ["drehteil", "fraesteil", "blechteil", "spritzgussteil", Sonstig, "montagebaugruppe", "schweissbaugruppe"];

    /// <summary>Reihenfolge zählt: „Abdeckblech“ ist ein Blechteil, obwohl „Deck“ allein nichts sagt; Verfahrenswörter gehen Formwörtern vor.</summary>
    private static readonly (string Vorlage, string[] Woerter)[] Woerter =
    [
        ("schweissbaugruppe", ["schweiß", "schweiss", "weld", "gestell"]),
        ("montagebaugruppe", ["baugruppe", "assembly", "zusammenbau"]),
        ("spritzgussteil", ["spritzguss", "spritzgieß", "injection"]),
        ("drehteil", ["dreh", "turn"]),
        ("fraesteil", ["fräs", "fraes", "mill"]),
        ("blechteil", ["blech", "laser", "gekantet", "kantteil", "abkant", "stanzteil", "gestanzt", "sheet", "bracket", "cover plate", "haube", "konsole", "abdeckung"]),
        ("drehteil", ["buchse", "hülse", "huelse", "bolzen", "welle", "achse", "flansch", "stift", "zapfen", "scheibe", "nabe", "spindel", "rolle", "ring", "bush", "sleeve", "shaft", "flange", "spacer"]),
        ("fraesteil", ["platte", "leiste", "block", "klotz", "gehäuse", "gehaeuse", "halter", "träger", "traeger", "aufnahme", "prisma", "schlitten", "plate", "housing", "holder"]),
    ];

    /// <summary>Kennung aus der Spalte „Verfahren“; null, wenn leer oder unbekannt.</summary>
    public static string? AusText(string? text)
    {
        var t = text?.Trim().ToLowerInvariant() ?? "";
        return t.Length == 0 ? null : Alle.Contains(t) ? t : t is "sonstiges" or "sonstig" or "sonstige" or "fertigteil, sonstig" ? Sonstig : Finde(t);
    }

    public static string AusBezeichnung(string? bezeichnung) => Finde(bezeichnung?.ToLowerInvariant() ?? "") ?? Sonstig;

    private static string? Finde(string text) => Woerter.Where(w => w.Woerter.Any(x => text.Contains(x, StringComparison.Ordinal))).Select(w => w.Vorlage).FirstOrDefault();
}
