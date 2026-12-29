using System.Text;
using System.Text.RegularExpressions;

namespace TwErp.Kalkulation.Domain.Anfragen;

/// <summary>Muster für die Angaben zu einem Teil in fließendem Text: Nummer, Index, Werkstoff, Oberfläche, Benennung.</summary>
internal static partial class Teileangaben
{
    private const string Token = @"[A-Za-z0-9](?:[A-Za-z0-9._/\-]{1,38}[A-Za-z0-9])";

    [GeneratedRegex(@"(?<![\w])(?:Zeichnung(?:s|en)?(?:\s?-?\s?(?:nummern?|nr\.?))?|Zeichn\.(?:\s?-?\s?Nr\.?)?|Zng\.?(?:\s?-?\s?Nr\.?)?|Zchn?g?\.(?:\s?-?\s?Nr\.?)?|ZNr\.?|drawings?(?:\s+(?:no\.?|number|nr\.?|#))?|dwg\.?(?:\s?(?:no\.?|#))?|Teile?-?\s?(?:nummern?|nr\.?)|part\s?(?:no\.?|number|#)|P/N|Artikel-?\s?(?:nummern?|nr\.?))\s*[:#]?\s*(?<nr>" + Token + ")", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MitWort();

    [GeneratedRegex(@"(?<![\w.\-/@+])(?<nr>" + Token + @")(?![\w@/\-]|\.\w)", RegexOptions.CultureInvariant)]
    private static partial Regex Frei();

    /// <summary>Davor steht, dass die Nummer etwas anderes ist.</summary>
    [GeneratedRegex(@"(?<!\w)(?:DIN|ISO|EN|VDI|VDE|ASTM|AISI|RAL|Angebots?(?:-?\s?(?:nr\.?|nummer))?|Bestell(?:ung|-?nr\.?|nummer)?|Rechnungs?(?:-?nr\.?)?|Auftrags?(?:-?nr\.?)?|(?:Beleg|Dokument|Schreiben)s?-?\s?(?:nr\.?|nummer)?|Document|Kunden-?\s?(?:nr\.?|nummer)|Lieferanten-?\s?(?:nr\.?|nummer)|Tel\.?|Telefon|Phone|Fax|Mobile?|Mobil|RFQ|Anfragen?(?:-?\s?(?:nr\.?|nummer))?|inquiry|enquiry|quotation|order|PO|Ref\.?|reference|Zeichen|Projekt|project|Vorgang|Raum|Halle|Tor|Werk|Postfach|HRB|Charge|Prüfzeugnis|Zeugnis)\s*(?:no\.?|nr\.?|#)?\s*[:.]?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AndereNummer();

    [GeneratedRegex(@"^(?:\d{1,2}\.\d{1,2}\.?(?:\d{2,4})?|\d{4}-\d{2}-\d{2}|\d{1,2}/\d{1,2}/\d{2,4}|\d+(?:/\d+)+|\d{1,3}(?:[.,]\d{3})+|\d+(?:[.,]\d+)?(?:mm|cm|m|kg|g|x|er|st|nd|rd|th|h|k)?|\d+(?:[.,]\d+)?(?:x\d+(?:[.,]\d+)?)+(?:mm)?|M\d+(?:x[\d.,]+)?(?:-\d[a-zA-Z])?|(?:DIN|ISO|EN|VDI|RAL|KW|CW|IP|Rz|Ra)[-_]?\d.*|\d+[.,]\d+|\d+-\d+|\d+[a-z]{1,2}|T\d{1,3}|Q[1-4](?:[-/]\d+)?|\d{1,2}-\d{1,2}-\d{2,4}|(?:GF|CF)\d+|[A-Za-z]\d{1,2})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex KeineNummer();

    /// <param name="Mit">Ein Wort wie „Zeichnung“ steht davor.</param>
    /// <param name="Ab">Beginn samt Wort.</param>
    public readonly record struct Nummernfund(int Ab, int Laenge, string Nummer, bool Mit);

    /// <summary>Teilenummern im Text. Ohne Wort davor muss die Form eindeutig sein: Ziffern und Buchstaben oder Bindestriche, keine Norm, kein Maß, kein Werkstoff.</summary>
    public static List<Nummernfund> Nummern(string text, IReadOnlySet<string> keine)
    {
        var funde = new List<Nummernfund>();
        foreach (Match m in MitWort().Matches(text))
        {
            var g = m.Groups["nr"];
            var nr = g.Value;
            if (nr.Count(char.IsAsciiDigit) >= 2 && !Werkstoffform().IsMatch(nr) && !Datum().IsMatch(nr) && !keine.Contains(Vergleich(nr)) && !Mengenform().IsMatch(text[(g.Index + g.Length)..]))
            {
                funde.Add(new(m.Index, m.Length, nr, true));
            }
        }
        foreach (Match m in Frei().Matches(text))
        {
            var g = m.Groups["nr"];
            var nr = g.Value;
            if (funde.Exists(f => g.Index < f.Ab + f.Laenge && f.Ab < g.Index + g.Length) || nr.Count(char.IsAsciiDigit) < 3 || KeineNummer().IsMatch(nr) || Werkstoffform().IsMatch(nr) || keine.Contains(Vergleich(nr))
                || !(nr.Any(char.IsLetter) || nr.Any(z => z is '-' or '.' or '/') || nr.Length >= 7) || nr.Contains("www", StringComparison.OrdinalIgnoreCase)
                || AndereNummer().IsMatch(text[..g.Index]) || Mengenform().IsMatch(text[(g.Index + g.Length)..]) || Werkstoff(text).Exists(w => g.Index < w.Ab + w.Laenge && w.Ab < g.Index + g.Length))
            {
                continue;
            }
            // Ein langes Wort mit Ziffern ohne Trennung, klein geschrieben, ist eher eine Kennung aus einer Adresse.
            if (nr.All(z => char.IsAsciiLetterLower(z) || char.IsAsciiDigit(z)) && nr.Any(char.IsLetter))
            {
                continue;
            }
            funde.Add(new(g.Index, g.Length, nr, false));
        }
        return [.. funde.OrderBy(f => f.Ab)];
    }

    [GeneratedRegex(@"^\d{1,2}\.\d{1,2}(\.\d{2,4})?$|^\d{4}-\d{2}-\d{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex Datum();

    [GeneratedRegex(@"^\s*(Stück|Stk|Stck|pcs|pieces|mm\b|kg\b|€|EUR|%)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Mengenform();

    public static string Vergleich(string nummer) => new([.. nummer.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant)]);

    // ---------- Index ----------

    [GeneratedRegex(@"(?<!\w)(?:Zeichnungsindex|Änderungsindex|Änderungsstand|Zeichnungsstand|Index|Idx\.?|Ind\.|Revision|Rev\.?|Issue|Stand)\s*[:.]?\s*(?<i>[A-Z]{1,2}|\d{1,2}|[A-Z]\d{1,2})(?![\w.\-/]\w|\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Indexform();

    public static List<(int Ab, int Laenge, string Index)> Index(string text) =>
        [.. Indexform().Matches(text).Where(m => !m.Groups["i"].Value.Any(char.IsLower)).Select(m => (m.Index, m.Length, m.Groups["i"].Value))];

    // ---------- Werkstoff und Oberfläche ----------

    private const string Metall = @"1\.\d{4}(?:\.\d{2})?|[SEPL]\d{3}[A-Z]{0,4}\d{0,2}(?:\+[A-Z]{1,2})?|C\d{2}[ER]?(?:\+[A-Z]{1,2})?|\d{2,3}(?:Cr|Mn|Ni|Si|Mo)[A-Za-z0-9]*(?:-\d+)*(?:\+[A-Z]{1,3})?|\d{1,2}S(?:Mn|MnPb|Pb)?\d{1,2}|X\d+Cr[A-Za-z0-9]*(?:-\d+)*|EN[ -]?(?:AW|AC)[ -]?\d{4}(?:[ -]?T\d{1,4})?|(?:EN[ -]?)?GJ[LSM][ -]?\d{3}(?:-\d+)?|Al(?:Mg|Cu|Zn|Si)[A-Za-z0-9.]*|St ?\d{2}(?:-\d)?|CuZn\w*|CuSn\w*|Ms ?\d{2}|V[24]A|AISI ?\d{3}[A-Z]{0,2}|[2567]\d{3}-T\d{1,4}|3(?:04|16)(?:L|Ti)";
    private const string Kunststoff = @"(?:PE-?(?:UHMW|HD|HMW)?|POM(?:-[CH])?|PA ?6(?:\.?6)?|PA ?1[12]|PP(?:-H)?|PTFE|PEEK|PVC(?:-U)?|PMMA|PET(?:-?P)?|PVDF|ABS)(?:[ -]?(?:GF|CF) ?\d{2})?(?: ?\d{3,4}\b)?";

    [GeneratedRegex(@"(?<![\w\-./])(?:" + Metall + "|" + Kunststoff + @")(?![\w\-])", RegexOptions.CultureInvariant)]
    private static partial Regex Werkstoffsuche();

    [GeneratedRegex(@"^(?:" + Metall + "|" + Kunststoff + ")$", RegexOptions.CultureInvariant)]
    private static partial Regex Werkstoffform();

    /// <summary>Werkstoffe im Text; „C45 (1.0503)“ und „EN AW-6082 T6 / 3.2315“ bleiben zusammen, wie sie dastehen.</summary>
    public static List<(int Ab, int Laenge, string Text)> Werkstoff(string text)
    {
        var funde = new List<(int Ab, int Laenge, string Text)>();
        foreach (Match m in Werkstoffsuche().Matches(text))
        {
            if (funde.Count > 0 && funde[^1] is var v && text[(v.Ab + v.Laenge)..m.Index] is { Length: <= 3 } zwischen && zwischen.All(z => z is ' ' or '(' or '/'))
            {
                var ende = m.Index + m.Length;
                if (zwischen.Contains('(', StringComparison.Ordinal) && ende < text.Length && text[ende] == ')')
                {
                    ende++;
                }
                funde[^1] = (v.Ab, ende - v.Ab, text[v.Ab..ende]);
                continue;
            }
            funde.Add((m.Index, m.Length, m.Value));
        }
        if (funde.Count == 0 && Werkstoffgruppe().Match(text) is { Success: true } g)
        {
            funde.Add((g.Groups["w"].Index, g.Groups["w"].Length, g.Groups["w"].Value));
        }
        return funde;
    }

    /// <summary>Nur die Gruppe („aus Messing“): zählt mit einem Wort davor oder in Klammern, nie allein im Satz.</summary>
    [GeneratedRegex(@"(?:(?<!\w)(?:aus|in|made (?:of|from)|Material|Werkstoff|material is)\s*:?\s+|\()(?<w>(?:Messing|Aluminium|Edelstahl|Stahl|Kupfer|Bronze|Rotguss|Titan|Kunststoff|brass|aluminium|aluminum|stainless steel|steel|copper|titanium|plastic)(?:\s\d{4}(?!\d|\s*(?:Stück|Stk|pcs|pieces)))?)(?!\w|-)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Werkstoffgruppe();

    [GeneratedRegex(@"(?<!\w)(?:(?:Oberfläche|surface(?: finish| treatment)?|finish)\s*:\s*(?<o>[^,;|\t]{2,60})|(?<o>(?:(?:galvanisch|galv\.|blau|schwarz|farblos|natur|hart|chemisch|chem\.|feuer|pulver|clear|black|hard|zinc|powder|nickel)[ \-]?)*(?:verzinkt|eloxiert|harteloxiert|brüniert|vernickelt|verchromt|phosphatiert|lackiert|pulverbeschichtet|beschichtet|passiviert|gebeizt|sandgestrahlt|glasperlengestrahlt|anodi[sz]ed|plated|coated|galvani[sz]ed|passivated|black oxide|painted)(?: (?:in )?RAL ?\d{4})?))(?!\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Oberflaechenform();

    public static (int Ab, int Laenge, string Text)? Oberflaeche(string text) => Oberflaechenform().Match(text) is { Success: true } m ? (m.Index, m.Length, m.Groups["o"].Value.Trim()) : null;

    [GeneratedRegex(@"(?<![\d.,])(\d{1,5}(?:[.,]\d{1,4})?)\s?kg\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Gewichtsform();

    public static (int Ab, int Laenge, string Text)? Gewicht(string text) => Gewichtsform().Match(text) is { Success: true } m ? (m.Index, m.Length, m.Value) : null;

    // ---------- Benennung ----------

    [GeneratedRegex(@"[,;:()\t|¤]|\s[-–—/]\s|\.\s|(?<!\w)(?:nach|gemäß|gemaess|laut|lt\.|gem\.|aus|per|according to|as per|to|from|made of|made from|in|Zeichnung(?:en|snummer|s-?Nr\.?)?|drawing(?: no\.?| number)?|dwg|Zng\.?|je|jeweils|each|Stück|Stk\.?|pcs|pieces|x|Pos\.?|Material|Werkstoff|ca\.|Menge|qty)(?!\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Trennstelle();

    [GeneratedRegex(@"^(?:(?:der|die|das|den|dem|des|ein|eine|einen|the|a|an|of|von|für|for|teil|teile|part|parts|artikel|item|und|and|sowie|auch|noch|additionally|also|benennung|bezeichnung|description|neu|neue|neues|new)\s+)+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Vorwort();

    private static readonly HashSet<string> KeineBenennung = new(StringComparer.OrdinalIgnoreCase)
    {
        "bitte", "benötigen", "brauchen", "senden", "angebot", "anfrage", "preis", "preise", "wir", "uns", "ihnen", "ihre", "ihr", "ihren", "sie", "ich", "mir", "folgende", "folgenden", "folgendes", "gleiche", "gleichen", "siehe", "anbei",
        "anhang", "anlage", "anlagen", "liefertermin", "lieferung", "termin", "index", "rev", "revision", "wie", "mit", "ist", "sind", "wird", "werden", "haben", "hätten", "gerne", "gern", "unverändert", "bekannt", "stand", "alle", "beide",
        "please", "need", "quote", "require", "offer", "we", "you", "us", "your", "our", "attached", "attachment", "following", "same", "see", "is", "are", "will", "would", "like", "kindly", "price", "prices", "delivery", "all", "both", "with",
        "oberfläche", "surface", "finish", "gewicht", "weight", "einkauf", "telefon", "rohmaterial", "muster", "erstmuster", "nur", "aber", "dann", "davon", "dazu", "hier", "können", "könnten", "möchten", "sollen", "soll", "nicht", "anbieten", "bieten", "an", "was", "würden", "würde", "kosten", "angeben", "kalkulieren", "ergänzen", "zusätzlich", "nennen", "liefern", "schicken", "get", "quoted", "kein", "keine", "von", "für", "der", "die", "das", "den", "dem", "ein", "eine", "the", "of", "and", "und",
        "vom", "bis", "am", "im", "zur", "zum", "auf", "bei", "es", "this", "that", "it", "by", "on", "as", "be", "can", "could", "urgent", "dringend", "eilt", "sehr", "geehrte", "hallo", "dear", "stück", "stückzahl", "mengen", "optional", "vorab", "besten", "dank", "wieder", "again",
        "jahr", "jahre", "jahres", "monat", "woche", "wochen", "year", "month", "week", "letztes", "letzte", "last", "kurzfristig", "schnellstmöglich", "machen", "fertigen", "herstellen", "drehen", "fräsen", "make",
    };

    /// <summary>Was von der Zeile übrig ist, wenn alles Erkannte ausgeblendet ist: die erste Wortgruppe, die ein Name sein kann. Sätze ergeben nichts.</summary>
    public static string? Benennung(string maskiert)
    {
        foreach (var stueck in Trennstelle().Split(maskiert))
        {
            var t = Vorwort().Replace(Positionsleser.Saeubern(stueck).Trim(' ', '-', '–', '.', '"', '„', '“', '*', '•', '/', '='), "").Trim();
            var worte = t.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (t.Length is < 3 or > 60 || worte.Length > 6 || !worte.Any(w => w.Count(char.IsLetter) >= 3) || !char.IsLetter(t[0]) || worte.Any(w => KeineBenennung.Contains(w.Trim('.', '!', '?'))) || t.IndexOfAny(['@', '?', '!']) >= 0)
            {
                continue;
            }
            return Summenzeilen.IstWort(t) ? null : t;
        }
        return null;
    }

    /// <summary>Ersetzt Stellen gleich lang durch ein Zeichen, das sonst nicht vorkommt, damit die übrigen Stellen ihre Lage behalten.</summary>
    public static string Maskiert(string text, IEnumerable<(int Ab, int Laenge)> stellen)
    {
        var s = new StringBuilder(text);
        foreach (var (ab, laenge) in stellen)
        {
            for (var i = Math.Max(0, ab); i < Math.Min(s.Length, ab + laenge); i++)
            {
                s[i] = '¤';
            }
        }
        return s.ToString();
    }
}
