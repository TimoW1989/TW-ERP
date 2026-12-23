using System.Globalization;
using System.Text;
using TwErp.Dms.Contracts;

namespace TwErp.Dms.Domain.Auslesen;

/// <summary>Bedeutung einer Beschriftung im Schriftfeld.</summary>
/// <param name="Feld">Null: bekannte Beschriftung, die kein gesuchtes Feld ist (Datum, Name, Blatt …); sie begrenzt andere.</param>
/// <param name="Stark">false: Nummer, die nur gilt, wenn keine ausdrückliche Zeichnungsnummer da ist (Teile-Nr., Sachnummer).</param>
/// <param name="Deutsch">Sprache der Beschriftung, entscheidet über Komma und Punkt in Zahlen.</param>
internal sealed record Beschriftung(string Schluessel, Zeichnungsfeld? Feld, bool Stark = true, bool Deutsch = true);

/// <summary>Erkannte Beschriftung am Anfang eines Textes.</summary>
/// <param name="Rest">Text dahinter, z. B. der Wert in „Werkstoff: S235JR“.</param>
/// <param name="Einheit">Einheit aus der Beschriftung, z. B. „Gewicht (kg)“.</param>
/// <param name="Unscharf">Nur mit Lesefehler erkannt.</param>
/// <param name="Getrennt">Hinter der Beschriftung steht ein Doppelpunkt oder ähnliches.</param>
/// <param name="Kombiniert">Dahinter folgt gleich die Beschriftung eines anderen Feldes („Zeichnungs-Nr. / Index“).</param>
internal sealed record Beschriftungstreffer(Beschriftung Art, string Rest, string? Einheit, bool Unscharf, bool Getrennt, bool Kombiniert);

/// <summary>Beschriftungen deutscher und englischer Schriftfelder. Verglichen wird ohne Groß-/Kleinschreibung, Leer- und Satzzeichen.</summary>
internal static class Beschriftungen
{
    private static readonly Dictionary<string, Beschriftung> Alle = Aufbauen();

    /// <summary>Kopf einer Stückliste.</summary>
    public static readonly IReadOnlySet<string> Stueckliste = Menge("pos", "position", "posnr", "lfdnr", "menge", "anzahl", "stueck", "stk", "item", "itemno", "qty", "quantity");

    /// <summary>Spalten einer Änderungstabelle neben dem Index.</summary>
    public static readonly IReadOnlySet<string> Datum = Menge("datum", "date", "tag");

    public static readonly IReadOnlySet<string> Aenderungstext = Menge("name", "aenderung", "beschreibung", "description", "by", "bearbeiter", "zustand", "zust", "geaendert", "changedby", "approved", "aenderungsbeschreibung", "bemerkung");

    private static HashSet<string> Menge(params string[] werte) => new(werte, StringComparer.Ordinal);

    private static Dictionary<string, Beschriftung> Aufbauen()
    {
        var alle = new Dictionary<string, Beschriftung>(StringComparer.Ordinal);
        void Neu(Zeichnungsfeld? feld, bool deutsch, bool stark, string woerter)
        {
            foreach (var w in woerter.Split(' '))
            {
                alle.TryAdd(w, new(w, feld, stark, deutsch));
            }
        }
        Neu(Zeichnungsfeld.Zeichnungsnummer, true, true, "zeichnungsnummer zeichnungsnr zeichnungnr zeichnungsno zeichnnr zeichngnr zeichnr zeichn zchngnr zchnnr zchnr zngnr znr");
        Neu(Zeichnungsfeld.Zeichnungsnummer, false, true, "drawingno drawingnumber drawingnr drgno dwgno dwgnr dwgnumber");
        Neu(Zeichnungsfeld.Zeichnungsnummer, true, false, "teilenummer teilenr teilnr teilnummer sachnummer sachnr identnr identnummer artikelnr artikelnummer dokumentnr dokumentennr dokumentnummer");
        Neu(Zeichnungsfeld.Zeichnungsnummer, false, false, "partno partnumber partnr documentno documentnumber docno itemnumber");
        Neu(Zeichnungsfeld.Index, true, true, "index zeichnungsindex aenderungsindex aenderungsstand aendindex aendstand aenderung aend aendnr revisionsstand revisionsindex indexnr");
        Neu(Zeichnungsfeld.Index, false, true, "revision rev revno revnr revisionno issue");
        Neu(Zeichnungsfeld.Benennung, true, true, "benennung bezeichnung titel teilebezeichnung teilebenennung artikelbezeichnung zeichnungstitel");
        Neu(Zeichnungsfeld.Benennung, false, true, "title description partname drawingtitle designation partdescription");
        Neu(Zeichnungsfeld.Werkstoff, true, true, "werkstoff werkstoffe mat werkstoffnr");
        Neu(Zeichnungsfeld.Werkstoff, false, true, "material materialspec materialspecification");
        Neu(Zeichnungsfeld.Gewicht, true, true, "gewicht gew masse fertiggewicht gewichtca nettogewicht teilegewicht");
        Neu(Zeichnungsfeld.Gewicht, false, true, "weight mass wt netweight");
        Neu(Zeichnungsfeld.Oberflaeche, true, true, "oberflaeche oberflaechen oberflaechenbehandlung oberflaechenschutz oberfl behandlung beschichtung");
        Neu(Zeichnungsfeld.Oberflaeche, false, true, "finish surface surfacefinish surfacetreatment coating treatment");
        Neu(Zeichnungsfeld.Allgemeintoleranz, true, true, "allgemeintoleranz allgemeintoleranzen allgtoleranz allgtoleranzen allgtol toleranz toleranzen freimasstoleranz freimasstoleranzen toleranznorm");
        Neu(Zeichnungsfeld.Allgemeintoleranz, false, true, "generaltolerance generaltolerances generaltol gentol tolerance tolerances tol");
        Neu(Zeichnungsfeld.Massstab, true, true, "massstab masstab");
        Neu(Zeichnungsfeld.Massstab, false, true, "scale");
        Neu(null, true, true, "firma kunde auftraggeber datum name blatt blattnr format gezeichnet gez geprueft gepr bearbeitet bearb bearbeiter freigegeben freigabe norm normgepr erstellt erstelltam ersteller "
            + "projekt projektnr auftrag auftragsnr bemerkung bemerkungen bestellnr zustand zust beschreibung rohteil halbzeug rohmass abmessung abmessungen haerte waermebehandlung kanten werkstueckkanten projektion passung passungen "
            + "ersatzfuer ersetztdurch ursprung urspr status verantwortlich abteilung kundennr kundenzeichnungsnr kundenzeichnung cadsystem cad datei dateiname sprache dokumentenart dokumentart tag modell gewinde "
            + "pos position posnr lfdnr menge anzahl stueck stk seite geaendert einheit einheiten massangabeninmm");
        Neu(null, false, true, "company customer client date sheet size drawn drawnby checked checkedby approved approvedby designed designedby project order notes remark remarks supersedes replaces supersededby units unit projection "
            + "item itemno qty quantity stock hardness heattreatment edges by changedby createdby owner language page modified cage cagecode");
        return alle;
    }

    /// <summary>Kleinbuchstaben und Ziffern, Umlaute ausgeschrieben.</summary>
    public static string Normal(string text)
    {
        var s = new StringBuilder(text.Length);
        foreach (var z in text.ToLowerInvariant().Normalize(NormalizationForm.FormC))
        {
            switch (z)
            {
                case 'ä': s.Append("ae"); break;
                case 'ö': s.Append("oe"); break;
                case 'ü': s.Append("ue"); break;
                case 'ß': s.Append("ss"); break;
                default:
                    if (char.IsLetterOrDigit(z))
                    {
                        s.Append(z);
                    }
                    break;
            }
        }
        return s.ToString();
    }

    /// <param name="unscharf">Lesefehler zulassen (nur bei Texterkennung).</param>
    public static Beschriftungstreffer? Erkennen(string text, bool unscharf)
    {
        if (Vorn(text, unscharf) is not { } erste)
        {
            return null;
        }
        var (art, rest, ungenau) = erste;
        var getrennt = text[..^rest.Length].TrimEnd().LastOrDefault() is ':' or '=' or '|';
        string? einheit = null;
        var kombiniert = false;
        while (rest.Length > 0)
        {
            if (Einheitenwort(rest) is var (wort, ende))
            {
                einheit = wort;
                rest = Ohne(rest[ende..]);
            }
            else if (Vorn(rest, unscharf: false) is { } weitere && weitere.Dahinter.Length < rest.Length)
            {
                // Zweite Sprache („Werkstoff / Material“) oder ein anderes Feld im selben Text.
                if (weitere.Art.Feld != art.Feld)
                {
                    kombiniert = true;
                    break;
                }
                rest = weitere.Dahinter;
            }
            else
            {
                break;
            }
        }
        return new(art, rest, einheit, ungenau, getrennt, kombiniert);
    }

    private static (string Wort, int Ende)? Einheitenwort(string rest)
    {
        foreach (var wort in (string[])["kg", "g"])
        {
            foreach (var form in (string[])[$"({wort})", $"[{wort}]", $"in {wort}"])
            {
                if (rest.StartsWith(form, StringComparison.OrdinalIgnoreCase))
                {
                    return (wort, form.Length);
                }
            }
        }
        return rest.Equals("kg", StringComparison.OrdinalIgnoreCase) ? ("kg", 2) : null;
    }

    private static string Ohne(string rest) => rest.TrimStart(' ', ':', '.', '/', '|', ';', ',', '=', '-', '–');

    private static (Beschriftung Art, string Dahinter, bool Unscharf)? Vorn(string text, bool unscharf)
    {
        // Wortgrenzen: Leerzeichen, Doppelpunkt, Schrägstrich. Höchstens vier Wörter („Zeichn. Nr.“, „General Tolerances“).
        var enden = new List<int>();
        for (var i = 1; i <= text.Length && enden.Count < 4; i++)
        {
            if ((i == text.Length || text[i] is ' ' or ':' or '/' or '(' or '[' or '|') && text[(enden.Count == 0 ? 0 : enden[^1])..i].Any(char.IsLetterOrDigit))
            {
                enden.Add(i);
            }
        }
        foreach (var genau in unscharf ? (bool[])[true, false] : [true])
        {
            for (var n = enden.Count - 1; n >= 0; n--)
            {
                var schluessel = Normal(text[..enden[n]]);
                if ((genau ? Alle.GetValueOrDefault(schluessel) : Aehnlich(schluessel)) is { } art)
                {
                    // Ein Trennzeichen vor dem Wert gehört zur Beschriftung, ein alleinstehender Strich ist der Wert „keine Angabe“.
                    var rest = text[enden[n]..].TrimStart(' ', ':', '|', '=');
                    return (art, rest.Trim() is "-" or "–" or "--" ? "-" : Ohne(rest).Trim(), !genau);
                }
            }
        }
        return null;
    }

    private static Beschriftung? Aehnlich(string schluessel)
    {
        if (schluessel.Length < 6)
        {
            return null;
        }
        // Je länger das Wort, desto mehr Fehler verträgt es, ohne mit einem anderen verwechselt zu werden.
        var erlaubt = schluessel.Length switch { < 8 => 1, < 12 => 2, < 16 => 3, _ => 5 };
        return Alle.Values.Where(b => b.Schluessel.Length >= 6 && Math.Abs(b.Schluessel.Length - schluessel.Length) <= erlaubt)
            .Select(b => (Art: b, Abstand: Textabstand.Zwischen(schluessel, b.Schluessel))).Where(x => x.Abstand <= erlaubt).OrderBy(x => x.Abstand).Select(x => x.Art).FirstOrDefault();
    }
}

/// <summary>Zahl der Einfügungen, Löschungen und Ersetzungen zwischen zwei Texten.</summary>
internal static class Textabstand
{
    public static int Zwischen(string a, string b)
    {
        var zeile = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var schraeg = zeile[0];
            zeile[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var alt = zeile[j];
                zeile[j] = Math.Min(Math.Min(zeile[j] + 1, zeile[j - 1] + 1), schraeg + (a[i - 1] == b[j - 1] ? 0 : 1));
                schraeg = alt;
            }
        }
        return zeile[b.Length];
    }
}
