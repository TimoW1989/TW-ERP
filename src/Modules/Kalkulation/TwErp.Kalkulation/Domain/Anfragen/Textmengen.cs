using System.Globalization;
using System.Text.RegularExpressions;

namespace TwErp.Kalkulation.Domain.Anfragen;

/// <param name="Mengen">Leer beim Jahresbedarf.</param>
/// <param name="Je">„je 10 Stück“: gilt für jedes genannte Teil.</param>
/// <param name="Jahresbedarf">Bedarf über einen Zeitraum, keine Losgröße.</param>
/// <param name="Grund">Warum die Angabe nicht als sicher gilt; null = eindeutig.</param>
internal sealed record Mengenfund(int Ab, int Laenge, string Zitat, IReadOnlyList<int> Mengen, bool Je, bool Jahresbedarf, string? Grund)
{
    /// <summary>So schreibt sie die Teiletabelle: „10/50/100“.</summary>
    public string Wert => string.Join('/', Mengen);
}

/// <summary>Findet Stückzahlen in fließendem Text. Eine Zahl zählt nur mit Einheit oder Mengenwort; alles andere bleibt liegen.</summary>
internal static partial class Textmengen
{
    private const string Zahl = @"(?:\d{1,3}(?:[.'\u202F]\d{3})+(?!\d)|\d{1,3}(?: 0\d\d)+(?!\d)|\d{1,3}(?:,\d{3})+(?!\d)|\d{1,7}(?!\d))";
    private const string Einheit = @"(?:Stückzahl(?:en)?|Stück|Stueck|Stck\b\.?|Stk\b\.?|St\.|pcs\b\.?|pieces\b|pce?\b\.?|units?\b|ea\b\.?|off\b|Exemplare)";
    private const string Trenner = @"\s*(?:,|/|;|\||\+|&|\bund\b|\band\b|\bor\b|\boder\b|\bbzw\.?|\bsowie\b)(?:\s*(?:und|and|or|oder|sowie)\b)?\s*(?:je\s+)?";
    private const string Wort = @"(?:(?:Mindest|Bestell|Anfrage|Abnahme|Los|Staffel)?mengen?(?:staffel(?:n|ung)?)?|Stückzahl(?:en)?|Losgrößen?|Losgroessen?|Lose|Staffel(?:n|ung|preise)?|quantit(?:y|ies)|qty\.?|batch(?:es)?(?:\s+sizes?)?|lot\s+sizes?|lots?|order\s+sizes?)";

    [GeneratedRegex(@"(?<![\w.,/\-–Øø+]|[x×*Ø]\s|bis\s|to\s|zu\s)(?:(?<wort>" + Wort + @")\s*(?:\((?:Stk\.?|Stück|pcs)\))?\s*(?:von|of|in|für|for|sind|are|zu|:|=|–|-)*\s*(?:je(?:weils)?\s+|each\s+)?)?(?<je>\b(?:je(?:weils)?|à|each|per part)\s+)?(?<ca>\b(?:ca\.?|circa|etwa|rund|approx\.?|about)\s+)?(?<liste>" + Zahl + @"(?:\s*" + Einheit + @")?(?:" + Trenner + Zahl + @"(?:\s*" + Einheit + @")?)*)(?<ein>\s*(?:Teilen?|parts)\b)?(?<nach>\s+(?:je(?:weils)?|each|apiece|per (?:part|item))\b)?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Form();

    [GeneratedRegex(Einheit, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MitEinheit();

    [GeneratedRegex(Zahl, RegexOptions.CultureInvariant)]
    private static partial Regex Einzeln();

    [GeneratedRegex(@"(jahres\w*|pro jahr|je jahr|im jahr|p\.\s?a\.|/\s?jahr|/\s?a\b|jährlich|letzte[nms]? jahr|vergangene[nms]? jahr|vorjahr\w*|verbraucht|bezogen|last year|per (year|annum)|a year|annual\w*|yearly|\bEAU\b|rahmen\w*|gesamtbedarf|abruf\w*|laufzeit)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Zeitraum();

    /// <param name="englisch">Dann ist „1,000“ tausend.</param>
    public static List<Mengenfund> Finden(string text, bool englisch)
    {
        var funde = new List<Mengenfund>();
        foreach (Match m in Form().Matches(text))
        {
            var liste = m.Groups["liste"].Value;
            var je = m.Groups["je"].Success || m.Groups["nach"].Success || (m.Groups["wort"].Success && Jeweils().IsMatch(m.Value));
            var mitEinheit = MitEinheit().IsMatch(liste);
            var teile = m.Groups["ein"].Success;
            // „2 Teile“ sagt, wie viele Teile angefragt sind; „je 20 Teile“ ist eine Menge.
            if (!(mitEinheit || m.Groups["wort"].Success || (je && (teile || Einzeln().Count(liste) > 1))) || (teile && !je && !m.Groups["wort"].Success) || Masszahl().IsMatch(text[(m.Index + m.Length)..]))
            {
                continue;
            }
            string? grund = m.Groups["ca"].Success ? "Die Menge ist nur ungefähr genannt." : null;
            var mengen = new List<int>();
            var zahlen = Einzeln().Matches(liste).Select(z => z.Value).ToList();
            // „Lieferschein 88231, 120 Stück“: Die erste Zahl ist eine Belegnummer.
            if (zahlen.Count > 1 && !m.Groups["wort"].Success && Belegwort().IsMatch(text[Math.Max(0, m.Groups["liste"].Index - 40)..m.Groups["liste"].Index]))
            {
                zahlen.RemoveAt(0);
                grund = "Davor steht eine Belegnummer.";
            }
            foreach (var roh in zahlen)
            {
                if (!roh.Contains(',', StringComparison.Ordinal))
                {
                    mengen.Add(Ganz(roh));
                    continue;
                }
                // „50,100“ kann eine Liste sein oder fünfzigtausend; „1,000“ nur tausend.
                var stuecke = roh.Split(',');
                if (stuecke.Skip(1).Any(s => s[0] == '0') || !stuecke.Zip(stuecke.Skip(1)).All(p => Ganz(p.First) < Ganz(p.Second)))
                {
                    mengen.Add(Ganz(roh));
                    grund ??= englisch ? null : "Das Komma kann Tausender trennen oder Dezimalstellen.";
                }
                else if (englisch)
                {
                    mengen.Add(Ganz(roh));
                    grund = "Das Komma kann Tausender trennen oder eine Aufzählung sein.";
                }
                else
                {
                    mengen.AddRange(stuecke.Select(Ganz));
                    grund = "Das Komma kann eine Aufzählung oder Tausender trennen.";
                }
            }
            if (mengen.Zip(mengen.Skip(1)).Any(p => p.First > p.Second))
            {
                grund ??= "Die Zahlen stehen nicht der Größe nach; vielleicht gehören sie nicht zusammen.";
            }
            mengen = [.. mengen.Where(n => n > 0).Distinct().Order()];
            var (ab, bis) = (Math.Max(0, m.Index - 45), Math.Min(text.Length, m.Index + m.Length + 25));
            var umfeld = text[ab..m.Index].Split([',', ';', '.', '(']).Last() + " " + m.Value + " " + text[(m.Index + m.Length)..bis].Split([',', ';', '(']).First();
            var zeitraum = Zeitraum().IsMatch(umfeld);
            if (mengen.Count == 0 || mengen.Exists(n => n > Rechenkern.Grenzen.Menge) || (!zeitraum && mengen.Count > Staffelregeln.Hoechstens))
            {
                continue;
            }
            funde.Add(new(m.Index, m.Length, m.Value.Trim(' ', ','), zeitraum ? [] : mengen, je, zeitraum, grund));
        }
        return funde;
    }

    [GeneratedRegex(@"(?:\b(?:Lieferschein|Rechnung|Bestellung|Auftrag|Angebot|Anfrage|Beleg|Zeichnung|Artikel|Charge|Kunde|delivery note|invoice|order)\w*|\b(?:Nr|No|Nummer|number)\b\.?|#)(?:\s*(?:Nr|No|Nummer|number)\b\.?)?\s*:?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Belegwort();

    private static int Ganz(string text) => int.TryParse(new string([.. text.Where(char.IsAsciiDigit)]), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0;

    [GeneratedRegex(@"\bje(weils)?\b|\beach\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Jeweils();

    /// <summary>Danach folgt eine Einheit, die keine Stückzahl ist, oder ein weiteres Maß.</summary>
    [GeneratedRegex(@"^\s*(mm|cm|m\b|kg|g\b|%|€|eur|µm|°|x\s?\d|×|tage|wochen|days|weeks|positionen|zeichnungen|items|drawings)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Masszahl();
}
