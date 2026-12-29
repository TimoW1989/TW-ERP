using System.Text.RegularExpressions;
using TwErp.Dms.Contracts;

namespace TwErp.Kalkulation.Domain.Anfragen;

/// <summary>
/// Trennt, was der Absender jetzt schreibt, von älteren Nachrichten, Signatur und Fußtext. Eine weitergeleitete Mail ohne eigenen Inhalt ist die Ausnahme:
/// Dort steht die Anfrage im weitergeleiteten Teil.
/// </summary>
internal static partial class Nachrichtenschnitt
{
    /// <param name="Text">Zeilen der Nachricht selbst.</param>
    /// <param name="Signatur">Zeilen nach der Grußformel, ohne Fußtext.</param>
    /// <param name="Weitergeleitet">Gelesen ist der weitergeleitete Teil.</param>
    /// <param name="Aelteres">Es gibt ältere Nachrichten, die nicht gelesen sind.</param>
    public sealed record Schnitt(IReadOnlyList<Schriftzeile> Text, IReadOnlyList<Schriftzeile> Signatur, Mailkopf? Kopf, bool Weitergeleitet, bool Aelteres);

    [GeneratedRegex(@"^\s*(>|\|\s)+\s?", RegexOptions.CultureInvariant)]
    private static partial Regex Zitatzeichen();

    [GeneratedRegex(@"^\s*[-_*]{2,}\s*(ursprüngliche nachricht|original[- ]?nachricht|original message|original appointment)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Trennzeile();

    [GeneratedRegex(@"^\s*([-_*]{2,}\s*(weitergeleitete nachricht|forwarded message|forwarded by|weitergeleitet)|(anfang der weitergeleiteten|begin forwarded))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Weiterleitungszeile();

    [GeneratedRegex(@"^\s*\*?(am|on)\s.{6,160}\s(schrieb|wrote|hat .{0,60}geschrieben)\b.{0,120}:?\*?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Schrieb();

    [GeneratedRegex(@"^\s*\*?(von|from|absender)\*?\s*:\s*\*?\s*(\S.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Von();

    [GeneratedRegex(@"^\s*\*?(gesendet|sent|datum|date|an|to|betreff|subject|cc|kopie|antwort an|reply-to|priorität|importance|wichtigkeit|anlagen?|attachments?)( am)?\*?\s*:\s*\*?\s*(.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Kopffeld();

    [GeneratedRegex(@"^\s*(aw|re|antw|wg|fwd?|fw|tr)\s*(\[\d+\])?\s*:\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Vorsatz();

    [GeneratedRegex(@"^\s*(wg|fwd?|fw)\s*:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Weiterleitungsvorsatz();

    [GeneratedRegex(@"^\s*((mit\s+)?(freundlich|herzlich|best|schön|viel|lieb|sonnig)\w*\s+(gr(ü|ue|u)(ß|ss)\w*|empfehlungen)|mfg|m\.f\.g\.?|vg|lg|bg|gru(ß|ss)|gr(ü|ue)(ß|ss)e|(danke|vielen dank)\s+und\s+.{0,20}gr(ü|ue|u)(ß|ss)\w*|(best|kind|warm|many)?\s*regards|kindest regards|sincerely|yours (sincerely|faithfully|truly)|best wishes|cheers|br|hochachtungsvoll)\b[^:;]{0,40}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Gruss();

    /// <summary>„Thanks, John“: ein Gruß nur, wenn danach nichts als ein Name kommt.</summary>
    [GeneratedRegex(@"^\s*(thanks|thank you|many thanks|danke|vielen dank|besten dank)( (in advance|im voraus|a lot))?\s*[,.!]*\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Dank();

    [GeneratedRegex(@"(vertraulich|confidential|privileged|unbefugt|intended (solely|only)|bestimmungsgemäß|amtsgericht|registergericht|handelsregister|\bHR[AB]\s*\d|ust\.?-?id|vat (no|id|reg)|umsatzsteuer-id|geschäftsführ|managing director|vorstand:|aufsichtsrat|sitz der gesellschaft|registered (office|in)|company (no|reg)|disclaimer|datenschutz|privacy policy|think before|drucken sie|bevor sie diese|virenfrei|virus-free|gesendet von mein|sent from my|bankverbindung|\bIBAN\b|\bBIC\b|abonn|unsubscribe|follow us)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Fusstext();

    public static string OhneVorsatz(string? betreff)
    {
        var b = betreff ?? "";
        for (var i = 0; i < 6 && Vorsatz().Match(b) is { Success: true } m; i++)
        {
            b = b[m.Length..];
        }
        return b.Trim();
    }

    public static bool IstFusstext(string zeile) => Fusstext().IsMatch(zeile);

    public static Schnitt Schneiden(IReadOnlyList<Schriftzeile> zeilen, Mailkopf? kopf)
    {
        // Eingefügter Text beginnt oft mit den Kopfzeilen der Mail.
        if (kopf is null && zeilen.TakeWhile(z => string.IsNullOrWhiteSpace(z.Text) || Von().IsMatch(z.Text) || Kopffeld().IsMatch(z.Text)).ToList() is { } vorn
            && vorn.Count(z => !string.IsNullOrWhiteSpace(z.Text)) >= 2)
        {
            kopf = Kopf(vorn);
            zeilen = [.. zeilen.Skip(vorn.Count)];
        }
        var (eigene, aelter, weiterleitung) = Eigene(zeilen);
        var zaehlt = eigene.Where(z => !string.IsNullOrWhiteSpace(z.Text) && !IstFusstext(z.Text)).ToList();
        var gruss = zaehlt.FindIndex(z => Gruss().IsMatch(z.Text));
        var inhalt = gruss >= 0 ? zaehlt[..gruss] : zaehlt;
        // „Zur Info“ und nichts weiter: Die Anfrage steht im weitergeleiteten Teil. Bei einer Antwort steht dort der eigene Schriftwechsel, der zählt nicht.
        var leer = inhalt.Sum(z => z.Text.Length) < 400 && !inhalt.Any(z => z.Zellen is not null || z.Text.Any(char.IsAsciiDigit));
        if (leer && aelter.Count > 0 && (weiterleitung || Weiterleitungsvorsatz().IsMatch(kopf?.Betreff ?? "")))
        {
            var alt = aelter.Select(z => z with { Text = Zitatzeichen().Replace(z.Text, ""), Zitat = false }).SkipWhile(z => string.IsNullOrWhiteSpace(z.Text) || Weiterleitungszeile().IsMatch(z.Text) || Trennzeile().IsMatch(z.Text)).ToList();
            var kopfzeilen = alt.TakeWhile(z => string.IsNullOrWhiteSpace(z.Text) || Von().IsMatch(z.Text) || Kopffeld().IsMatch(z.Text)).ToList();
            var (innen, nochAelter, _) = Eigene([.. alt.Skip(kopfzeilen.Count)]);
            var (text, signatur) = Signatur(innen);
            var innererKopf = kopfzeilen.Count > 0 ? Kopf(kopfzeilen) : new(null, null, null, null);
            return new(text, signatur, innererKopf with { Betreff = innererKopf.Betreff ?? kopf?.Betreff, Datum = innererKopf.Datum ?? kopf?.Datum }, true, nochAelter.Count > 0);
        }
        var (t, s) = Signatur(eigene);
        return new(t, s, kopf, false, aelter.Any(z => !string.IsNullOrWhiteSpace(z.Text)));
    }

    /// <summary>Eigene Zeilen und die der älteren Nachrichten.</summary>
    private static (List<Schriftzeile> Eigene, List<Schriftzeile> Aelter, bool Weiterleitung) Eigene(IReadOnlyList<Schriftzeile> zeilen)
    {
        var (eigene, aelter, weiterleitung) = (new List<Schriftzeile>(), new List<Schriftzeile>(), false);
        for (var i = 0; i < zeilen.Count; i++)
        {
            var z = zeilen[i];
            if (z.Zitat || (z.Zellen is null && z.Text.TrimStart().StartsWith('>')))
            {
                aelter.Add(z);
                continue;
            }
            var weiter = Weiterleitungszeile().IsMatch(z.Text);
            if (weiter || Trennzeile().IsMatch(z.Text) || IstKopfblock(zeilen, i))
            {
                aelter.AddRange(zeilen.Skip(i));
                weiterleitung |= weiter;
                break;
            }
            // „Am … schrieb …:“, auch auf zwei Zeilen umgebrochen. Folgt ein ausgezeichnetes Zitat, geht es danach mit eigenem Text weiter.
            var zweizeilig = i + 1 < zeilen.Count && z.Text.Length > 20 && Schrieb().IsMatch(z.Text.Trim() + " " + zeilen[i + 1].Text.Trim()) && !Schrieb().IsMatch(zeilen[i + 1].Text);
            if (Schrieb().IsMatch(z.Text) || zweizeilig)
            {
                var ende = i + (zweizeilig && !Schrieb().IsMatch(z.Text) ? 2 : 1);
                aelter.AddRange(zeilen.Skip(i).Take(ende - i));
                if (zeilen.Skip(ende).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x.Text)) is { } folgt && (folgt.Zitat || folgt.Text.TrimStart().StartsWith('>')))
                {
                    i = ende - 1;
                    continue;
                }
                aelter.AddRange(zeilen.Skip(ende));
                break;
            }
            eigene.Add(z);
        }
        return (eigene, aelter, weiterleitung);
    }

    /// <summary>„Von: …“ und in den nächsten Zeilen Empfänger, Datum oder Betreff: der Kopf einer älteren Nachricht.</summary>
    private static bool IstKopfblock(IReadOnlyList<Schriftzeile> zeilen, int i) =>
        Von().IsMatch(zeilen[i].Text) && zeilen.Skip(i + 1).Where(z => !string.IsNullOrWhiteSpace(z.Text)).Take(4).Count(z => Kopffeld().IsMatch(z.Text)) >= 2;

    private static Mailkopf Kopf(IReadOnlyList<Schriftzeile> zeilen)
    {
        string? Feld(params string[] namen) => zeilen.Select(z => Kopffeld().Match(z.Text)).Where(m => m.Success && namen.Contains(m.Groups[1].Value.ToLowerInvariant())).Select(m => m.Groups[4].Value.Trim(' ', '*')).FirstOrDefault(w => w.Length > 0);
        var von = zeilen.Select(z => Von().Match(z.Text)).Where(m => m.Success).Select(m => m.Groups[2].Value.Trim(' ', '*')).FirstOrDefault();
        var adresse = Adresse().Match(von ?? "") is { Success: true } a ? a.Value : null;
        var name = von is null ? null : Adresse().Replace(von, "").Replace("mailto:", "", StringComparison.OrdinalIgnoreCase).Trim(' ', '<', '>', '[', ']', '"', '(', ')', ';', ',');
        var tag = Feld("gesendet", "sent", "datum", "date") is { } d ? Textdaten.Finden(d, null).Where(t => t.Tag is not null).Select(t => t.Tag).FirstOrDefault() : null;
        return new(Feld("betreff", "subject"), string.IsNullOrWhiteSpace(name) ? null : name, adresse, tag);
    }

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]{1,64}@[A-Za-z0-9\-]+(\.[A-Za-z0-9\-]+)+", RegexOptions.CultureInvariant)]
    internal static partial Regex Adresse();

    private static (List<Schriftzeile> Text, List<Schriftzeile> Signatur) Signatur(List<Schriftzeile> zeilen)
    {
        var ab = zeilen.FindIndex(z => z.Text.TrimEnd() is "--" or "—" or "__" || (z.Text.Length > 5 && z.Text.Trim().All(c => c == '_')));
        var gruss = zeilen.FindIndex(z => z.Zellen is null && Gruss().IsMatch(z.Text));
        if (gruss < 0)
        {
            gruss = zeilen.FindIndex(z => z.Zellen is null && Dank().IsMatch(z.Text));
            // Nach dem Dank noch mehr als ein Name und eine Signatur: Dann gehört er zum Text.
            if (gruss >= 0 && zeilen.Skip(gruss + 1).FirstOrDefault(z => !string.IsNullOrWhiteSpace(z.Text)) is { } folgt && !Ansprechperson.IstName(folgt.Text))
            {
                gruss = -1;
            }
        }
        var schnitt = gruss >= 0 && (ab < 0 || gruss < ab || ab == 0) ? gruss : ab;
        if (schnitt <= 0 && gruss < 0)
        {
            return ([.. zeilen.Where(z => !IstFusstext(z.Text))], []);
        }
        var danach = zeilen[(schnitt + 1)..];
        // Eine Teiletabelle unter dem Gruß gehört trotzdem dazu.
        return ([.. zeilen[..schnitt].Where(z => !IstFusstext(z.Text)), .. danach.Where(z => z.Zellen is not null)], [.. danach.Where(z => z.Zellen is null && !string.IsNullOrWhiteSpace(z.Text) && !IstFusstext(z.Text)).Take(15)]);
    }
}

/// <summary>Ansprechperson und Firma aus Absender und Signatur.</summary>
internal static partial class Ansprechperson
{
    [GeneratedRegex(@"\b(GmbH|mbH|AG|KG|KGaA|SE|OHG|GbR|e\.\s?K\.|UG|Ltd\.?|Limited|LLC|Inc\.?|Corp\.?|PLC|plc|B\.?V\.?|N\.V\.|S\.r\.l\.|S\.?p\.?A\.?|SAS|SARL|s\.r\.o\.|Sp\. z o\.o\.|GesmbH|Oy|AB|ApS)(?![\w])", RegexOptions.CultureInvariant)]
    private static partial Regex Rechtsform();

    [GeneratedRegex(@"^(i\.\s?A\.|i\.\s?V\.|ppa\.?|gez\.|Dr\.(-Ing\.)?|Dipl\.-\w+\.?|Herr|Frau|Mr\.?|Mrs\.?|Ms\.?)\s+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Titel();

    [GeneratedRegex(@"\s+-\s+.*$|\s*[|/(].*$|,\s+\S+\s+\S+.*$", RegexOptions.CultureInvariant)]
    private static partial Regex Anhaengsel();

    private static readonly HashSet<string> KeinName = new(StringComparer.OrdinalIgnoreCase)
    {
        "einkauf", "vertrieb", "info", "office", "zentrale", "technischer", "strategischer", "technik", "purchasing", "purchase", "procurement", "sales", "buyer", "einkäufer", "leiter", "leitung", "abteilung",
        "team", "service", "support", "anfragen", "anfrage", "bestellung", "logistik", "disposition", "department", "manager", "engineer", "konstruktion", "strategic", "head", "operativer", "senior", "junior", "rfq", "no-reply", "noreply",
    };

    /// <summary>Zwei bis vier großgeschriebene Wörter ohne Ziffern, die keine Abteilung und keine Firma sind.</summary>
    public static bool IstName(string text) => Name(text) is not null;

    public static string? Name(string? text)
    {
        var t = Positionsleser.Saeubern(text).Trim('"', '\'', ',', '*');
        t = Anhaengsel().Replace(t, "");
        for (var i = 0; i < 4 && Titel().Match(t) is { Success: true } m; i++)
        {
            t = t[m.Length..];
        }
        if (t.Split(", ") is [var nach, var vor])
        {
            t = $"{vor} {nach}"; // „Muster, Erika“
        }
        var worte = t.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return worte.Length is >= 2 and <= 4 && t.Length <= 60 && !Rechtsform().IsMatch(t) && !worte.Any(KeinName.Contains)
            && worte.All(w => w.All(z => char.IsLetter(z) || z is '-' or '.' or '\'' or '’') && (char.IsUpper(w[0]) || w is "von" or "van" or "de" or "der" or "zu" or "di" or "da")) && worte.Count(w => w.Trim('.').Length > 1) >= 2 ? t : null;
    }

    public static string? Firma(string? text)
    {
        var t = Positionsleser.Saeubern(text).Trim('*', '|', ',', ' ');
        t = t.Split(" | ")[0].Split(" · ")[0].Split(" • ")[0];
        return t.Length is > 4 and <= 80 && Rechtsform().Matches(t) is { Count: > 0 } m && m[0].Index > 1 && !t.Contains(':', StringComparison.Ordinal) ? t[..(m[^1].Index + m[^1].Length)].Trim() : null;
    }
}
