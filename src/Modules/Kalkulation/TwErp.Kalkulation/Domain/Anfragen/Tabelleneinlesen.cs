using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace TwErp.Kalkulation.Domain.Anfragen;

/// <summary>Wofür eine Spalte der eingefügten Tabelle steht.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Anfragespalte>))]
public enum Anfragespalte
{
    Ignorieren,
    Zeichnungsnummer,
    Index,
    Bezeichnung,
    Werkstoff,
    Oberflaeche,
    Gewicht,

    /// <summary>Darf mehrfach vorkommen: „Menge 1“, „Menge 2“ … sind zusammen die Staffel.</summary>
    Menge,
    Wunschtermin,
    Verfahren,
    KundenSachnummer,
    Bemerkung,
}

/// <param name="Titel">Überschrift aus der Kopfzeile, sonst null.</param>
/// <param name="Beispiele">Die ersten nicht leeren Werte, damit die Zuordnung prüfbar ist.</param>
public sealed record Tabellenspalte(string? Titel, Anfragespalte Feld, IReadOnlyList<string> Beispiele);

/// <param name="Trennung">Klartext, z. B. „Tabulator“.</param>
/// <param name="Quellzeilen">Zeile der Eingabe je Eintrag in <paramref name="Zeilen"/>, ab 1.</param>
/// <param name="Hinweise">Was beim Lesen auffiel (Zeilen abgeschnitten, Anführungszeichen offen).</param>
public sealed record Tabelle(string Trennung, bool MitKopf, IReadOnlyList<Tabellenspalte> Spalten, IReadOnlyList<Positionszeile> Zeilen, IReadOnlyList<int> Quellzeilen, IReadOnlyList<string> Hinweise);

/// <summary>
/// Liest eingefügte Tabellenzeilen oder eine CSV-Datei: erkennt Trennzeichen, Kopfzeile und Bedeutung der Spalten. Jede Eingabe ergibt ein Ergebnis,
/// nichts wirft; was falsch erkannt ist, ordnet der Benutzer um.
/// </summary>
public static partial class Tabelleneinlesen
{
    public const int MaxZeichen = 1_000_000;
    public const int MaxZeilen = 500;
    public const int MaxSpalten = 30;

    private const string Mehrfach = "  ";

    /// <summary>Überschriften in Vergleichsform (nur Buchstaben); längere zuerst, damit „Zeichnungsindex“ nicht als Zeichnung zählt.</summary>
    private static readonly (Anfragespalte Feld, string[] Namen)[] Ueberschriften =
    [
        (Anfragespalte.Index, ["zeichnungsindex", "änderungsindex", "aenderungsindex", "index", "idx", "revision", "rev", "revno", "ind", "änderungsstand", "zeichnungsstand", "issue"]),
        (Anfragespalte.KundenSachnummer, ["kundensachnummer", "kundenartikelnummer", "kundenartikel", "sachnummer", "sachnr", "materialnummer", "materialnr", "bestellnummer", "bestellnr"]),
        (Anfragespalte.Zeichnungsnummer, ["zeichnungsnummer", "zeichnungsnr", "zeichnung", "zeichnnr", "zeichnr", "zeichngnr", "zngnr", "zng", "drawingnumber", "drawingno", "drawing", "dwgno", "dwgnr", "dwg", "drg", "drgno", "zchnr", "teilenummer", "teilenr", "teilnummer", "teilnr", "partnumber", "partno", "artikelnummer", "artikelnr"]),
        (Anfragespalte.Bezeichnung, ["bezeichnung", "benennung", "beschreibung", "teilebezeichnung", "artikelbezeichnung", "description", "designation", "title", "name", "partname", "teil", "part", "artikel"]),
        (Anfragespalte.Werkstoff, ["werkstoff", "material", "materialgüte", "güte", "grade"]),
        (Anfragespalte.Oberflaeche, ["oberfläche", "oberflaeche", "oberflächenbehandlung", "beschichtung", "surface", "finish", "coating", "behandlung"]),
        (Anfragespalte.Gewicht, ["gewicht", "gewichtkg", "stückgewicht", "fertiggewicht", "masse", "weight", "weightkg", "kg"]),
        (Anfragespalte.Menge, ["menge", "mengen", "stückzahlen", "losgrößen", "losgröße", "losgroesse", "stückzahl", "stueckzahl", "stück", "stueck", "stk", "anzahl", "bedarf", "jahresbedarf", "mengestk", "mengestück", "quantity", "quantities", "qty", "qtypcs", "pcs", "staffel", "staffelmengen"]),
        (Anfragespalte.Wunschtermin, ["wunschtermin", "liefertermin", "termin", "lieferdatum", "liefertermingewünscht", "deliverydate", "delivery", "duedate", "requireddate"]),
        (Anfragespalte.Verfahren, ["verfahren", "fertigungsverfahren", "fertigung", "technologie", "process"]),
        (Anfragespalte.Bemerkung, ["bemerkung", "bemerkungen", "kommentar", "hinweis", "notiz", "remark", "remarks", "comment", "note"]),
        (Anfragespalte.Ignorieren, ["pos", "position", "lfd", "lfdnr", "nr", "no", "item"]),
    ];

    /// <param name="zuordnung">Vom Benutzer korrigierte Bedeutung je Spalte; null = erkennen.</param>
    /// <param name="mitKopf">Vom Benutzer korrigiert, ob die erste Zeile Überschriften trägt; null = erkennen.</param>
    public static Tabelle Lesen(string? text, IReadOnlyList<Anfragespalte>? zuordnung = null, bool? mitKopf = null)
    {
        var hinweise = new List<string>();
        var eingabe = text ?? "";
        if (eingabe.Length > MaxZeichen)
        {
            eingabe = eingabe[..MaxZeichen];
            hinweise.Add($"Die Eingabe ist länger als {MaxZeichen / 1000} KB; der Rest fehlt.");
        }
        // Manche Tabellenprogramme schreiben das Trennzeichen als erste Zeile in die Datei.
        eingabe = eingabe.TrimStart('\uFEFF');
        var sep = Trennzeile().Match(eingabe);
        var trenner = sep.Success ? sep.Groups[1].Value : null;
        if (sep.Success)
        {
            eingabe = eingabe[sep.Length..];
        }
        trenner ??= Trennung(eingabe);
        var (roh, offen) = Zerlegen(eingabe, trenner);
        if (offen)
        {
            hinweise.Add("Ein Anführungszeichen ist nicht geschlossen; die letzten Zeilen prüfen.");
        }
        return Auswerten(roh, trenner switch { "\t" => "Tabulator", ";" => "Semikolon", "," => "Komma", "|" => "Strich", _ => "Leerzeichen" }, zuordnung, mitKopf, hinweise);
    }

    /// <summary>Fertige Zellen aus einer Mail oder einem Anschreiben; dieselben Regeln wie für eingefügten Text.</summary>
    /// <param name="zeilen">Zeilennummer der Quelle und Zellen.</param>
    public static Tabelle Lesen(IEnumerable<(int Nummer, IReadOnlyList<string> Zellen)> zeilen, IReadOnlyList<Anfragespalte>? zuordnung = null, bool? mitKopf = null) =>
        Auswerten([.. zeilen.Take(MaxZeilen * 4).Select(z => (z.Nummer, z.Zellen.Take(MaxSpalten + 1).Select(c => c.Trim()).ToList()))], "Tabelle", zuordnung, mitKopf, []);

    private static Tabelle Auswerten(List<(int Nummer, List<string> Zellen)> roh, string trennung, IReadOnlyList<Anfragespalte>? zuordnung, bool? mitKopf, List<string> hinweise)
    {
        var zeilen = roh.Where(z => z.Zellen.Any(c => c.Length > 0)).ToList();
        if (zeilen.Any(z => z.Zellen.Count > MaxSpalten))
        {
            hinweise.Add($"Mehr als {MaxSpalten} Spalten; die übrigen fehlen.");
        }
        var breite = Math.Min(MaxSpalten, zeilen.Count == 0 ? 0 : zeilen.Max(z => z.Zellen.FindLastIndex(c => c.Length > 0) + 1));

        var kopf = zeilen.Count == 0 ? [] : Enumerable.Range(0, breite).Select(i => Ueberschrift(Zelle(zeilen[0].Zellen, i))).ToList();
        // Eine Überschrift allein genügt nur, wenn die Zeile sonst nichts Nummernartiges trägt: „Teil“ kann auch eine Bezeichnung sein.
        var istKopf = mitKopf ?? (kopf.Count(k => k is not null) >= 2 || (kopf.Any(k => k is not null) && !zeilen[0].Zellen.Any(c => c.Any(char.IsDigit))));
        var daten = istKopf ? zeilen.Skip(1).ToList() : zeilen;
        // Vor dem Deuten der Spalten: „Summe“ und ein wiederholter Kopf verfälschen sonst auch, was eine Spalte bedeutet.
        var ausgelassen = daten.Where(z => Summenzeilen.Ist(z.Zellen) || (istKopf && WiederholterKopf(z.Zellen, zeilen[0].Zellen))).Select(z => z.Nummer).ToList();
        if (ausgelassen.Count > 0)
        {
            daten = [.. daten.Where(z => !ausgelassen.Contains(z.Nummer))];
            hinweise.Add($"{(ausgelassen.Count == 1 ? "Eine Summen- oder Fußzeile" : $"{ausgelassen.Count} Summen- oder Fußzeilen")} ausgelassen (Zeile {string.Join(", ", ausgelassen.Take(5))}{(ausgelassen.Count > 5 ? " …" : "")}).");
        }
        if (daten.Count > MaxZeilen)
        {
            hinweise.Add($"{daten.Count} Zeilen; gelesen sind die ersten {MaxZeilen}. Den Rest danach einfügen oder als zweite Anfrage erfassen.");
            daten = daten[..MaxZeilen];
        }
        if (!istKopf && zuordnung is not { Count: > 0 } && NurZahlen(daten, breite))
        {
            hinweise.Add("Die Zeilen bestehen nur aus Zahlen. Bitte prüfen, welche Spalte die Zeichnungsnummer ist.");
        }
        var spalten = Enumerable.Range(0, breite).Select(i => daten.Select(z => Zelle(z.Zellen, i)).ToList()).ToList();
        var felder = zuordnung is { Count: > 0 }
            ? [.. Enumerable.Range(0, breite).Select(i => i < zuordnung.Count ? zuordnung[i] : Anfragespalte.Ignorieren)]
            : istKopf ? NachKopf(kopf, spalten) : NachInhalt(spalten);
        Eindeutig(felder);
        return new(
            trennung,
            istKopf,
            [.. felder.Select((f, i) => new Tabellenspalte(istKopf ? Leer(Positionsleser.Saeubern(Zelle(zeilen[0].Zellen, i))) : null, f, [.. spalten[i].Where(c => c.Length > 0).Take(3).Select(Gekuerzt)]))],
            [.. daten.Select(z => Zeile(z.Zellen, felder))],
            [.. daten.Select(z => z.Nummer)],
            hinweise);
    }

    /// <summary>„1, 2, 3, 4“ ist eher eine Aufzählung als ein Teil. Eine einzelne Spalte aus längeren Nummern ist dagegen eine übliche Zeichnungsliste.</summary>
    private static bool NurZahlen(List<(int Nummer, List<string> Zellen)> zeilen, int breite)
    {
        var zellen = zeilen.SelectMany(z => z.Zellen).Where(c => c.Length > 0).ToList();
        return zellen.Count > 0 && zellen.All(c => c.All(z => char.IsAsciiDigit(z) || z is '.' or ',')) && (breite > 1 || zellen.Any(c => c.Length < 3));
    }

    private static bool WiederholterKopf(List<string> zellen, List<string> kopf) =>
        zellen.Count(c => c.Length > 0) >= 2 && zellen.Where(c => c.Length > 0).All(c => kopf.Contains(c, StringComparer.OrdinalIgnoreCase)) && zellen.Any(c => Ueberschrift(c) is not null);

    private static string Zelle(List<string> zellen, int i) => i < zellen.Count ? zellen[i] : "";

    private static string? Leer(string t) => t.Length == 0 ? null : t;

    private static string Gekuerzt(string t) => t.Length <= 40 ? t : t[..40] + "…";

    private static Positionszeile Zeile(List<string> zellen, List<Anfragespalte> felder)
    {
        string? Wert(Anfragespalte feld, string trennung = " ")
        {
            var werte = felder.Select((f, i) => (f, Text: Positionsleser.Saeubern(Zelle(zellen, i)))).Where(x => x.f == feld && x.Text.Length > 0).Select(x => x.Text).ToList();
            return werte.Count == 0 ? null : string.Join(trennung, werte);
        }
        var (nummer, index) = (Wert(Anfragespalte.Zeichnungsnummer), Wert(Anfragespalte.Index));
        // „4711-01 Rev. B“ in einer Zelle: nur mit ausdrücklichem Wort trennen, sonst wäre jede Endung ein Index.
        if (nummer is { Length: <= 80 } && index is null && MitRevision().Match(nummer) is { Success: true } m)
        {
            (nummer, index) = (m.Groups[1].Value.TrimEnd(' ', ',', ';', '/', '-', '_'), m.Groups[2].Value);
        }
        return new(nummer, index, Wert(Anfragespalte.Bezeichnung), Wert(Anfragespalte.Werkstoff), Wert(Anfragespalte.Oberflaeche), Wert(Anfragespalte.Gewicht),
            Wert(Anfragespalte.Menge, " / "), null, Wert(Anfragespalte.Wunschtermin), Wert(Anfragespalte.Verfahren), Wert(Anfragespalte.KundenSachnummer), Wert(Anfragespalte.Bemerkung));
    }

    [GeneratedRegex(@"^\s*sep=([;,|\t])\s*(\r\n|\n|\r|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Trennzeile();

    [GeneratedRegex(@"^(\S.*?)[\s,;/_\-]*\b(?:rev(?:ision)?|index|idx)\b\.?\s*:?\s*([A-Za-z0-9]{1,3})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MitRevision();

    // ---------- Zerlegen ----------

    /// <summary>Trennzeichen, das in den ersten Zeilen am häufigsten und außerhalb von Anführungszeichen steht; Tabulator gewinnt immer (Zwischenablage).</summary>
    private static string Trennung(string text)
    {
        var zaehler = new Dictionary<char, int> { ['\t'] = 0, [';'] = 0, ['|'] = 0, [','] = 0 };
        var (inText, zeilen, mitKomma) = (false, 0, 0);
        var kommaInZeile = 0;
        foreach (var z in text)
        {
            if (z == '"')
            {
                inText = !inText;
            }
            else if (!inText && z is '\n' or '\r')
            {
                if (kommaInZeile > 0)
                {
                    mitKomma++;
                }
                kommaInZeile = 0;
                if (++zeilen > 40)
                {
                    break;
                }
            }
            else if (!inText && zaehler.TryGetValue(z, out var n))
            {
                zaehler[z] = n + 1;
                kommaInZeile += z == ',' ? 1 : 0;
            }
        }
        if (zaehler['\t'] > 0)
        {
            return "\t";
        }
        if (zaehler[';'] > 0)
        {
            return ";";
        }
        if (zaehler['|'] > 0)
        {
            return "|";
        }
        // Ein Komma steht im Deutschen auch in Zahlen und Bezeichnungen: Spalten aus Leerzeichen gehen vor.
        if (MehrfacheLeerzeichen().IsMatch(text))
        {
            return Mehrfach;
        }
        return zaehler[','] > 0 ? "," : "\t";
    }

    [GeneratedRegex(@"\S {2,}\S", RegexOptions.CultureInvariant)]
    private static partial Regex MehrfacheLeerzeichen();

    /// <summary>Zeilen und Zellen; Zellen in Anführungszeichen dürfen Trennzeichen, Umbrüche und verdoppelte Anführungszeichen enthalten.</summary>
    private static (List<(int Nummer, List<string> Zellen)> Zeilen, bool Offen) Zerlegen(string text, string trenner)
    {
        var zeilen = new List<(int, List<string>)>();
        var zellen = new List<string>();
        var zelle = new StringBuilder();
        var (inText, warText, nummer, beginn) = (false, false, 1, 1);

        void Ende()
        {
            // Nur einfügen, was gebraucht wird: eine Zeile voller Trennzeichen soll keine Million Zellen halten.
            if (zellen.Count <= MaxSpalten)
            {
                zellen.Add(warText ? zelle.ToString() : zelle.ToString().Trim());
            }
            zelle.Clear();
            warText = false;
        }

        for (var i = 0; i < text.Length; i++)
        {
            var z = text[i];
            if (inText)
            {
                if (z != '"')
                {
                    nummer += z == '\n' ? 1 : 0;
                    zelle.Append(z);
                }
                else if (i + 1 < text.Length && text[i + 1] == '"')
                {
                    zelle.Append('"');
                    i++;
                }
                else
                {
                    inText = false;
                }
            }
            else if (z == '"' && !warText && string.IsNullOrWhiteSpace(zelle.ToString()))
            {
                zelle.Clear();
                (inText, warText) = (true, true);
            }
            else if (z is '\n' or '\r')
            {
                if (z == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }
                Ende();
                zeilen.Add((beginn, zellen));
                zellen = [];
                beginn = ++nummer;
            }
            else if (z == trenner[0] && (trenner.Length == 1 || (i + 1 < text.Length && text[i + 1] == ' ')))
            {
                if (trenner.Length > 1)
                {
                    while (i + 1 < text.Length && text[i + 1] == ' ')
                    {
                        i++;
                    }
                    if (zelle.Length == 0 && zellen.Count == 0)
                    {
                        continue;
                    }
                }
                Ende();
            }
            else
            {
                zelle.Append(z);
            }
        }
        if (zelle.Length > 0 || zellen.Count > 0 || warText)
        {
            Ende();
            zeilen.Add((beginn, zellen));
        }
        return (zeilen, inText);
    }

    // ---------- Spalten erkennen ----------

    /// <summary>Überschrift nur aus Buchstaben: „Zeichnungs-Nr.“ = „zeichnungsnr“, „Gewicht [kg]“ = „gewichtkg“.</summary>
    internal static Anfragespalte? Ueberschrift(string zelle)
    {
        if (zelle.Length > 40)
        {
            return null;
        }
        static Anfragespalte? Zu(string text)
        {
            var t = new string([.. text.Where(char.IsLetter)]).ToLowerInvariant();
            return t.Length == 0 ? null : Ueberschriften.Where(u => u.Namen.Contains(t)).Select(u => (Anfragespalte?)u.Feld).FirstOrDefault();
        }
        // „Menge (Stk)“ und „Quantity [pcs]“: Der Zusatz in Klammern ändert die Bedeutung nicht.
        return Zu(zelle) ?? (zelle.IndexOfAny(['(', '[']) is var k and > 0 ? Zu(zelle[..k]) : null);
    }

    private static List<Anfragespalte> NachKopf(List<Anfragespalte?> kopf, List<List<string>> spalten)
    {
        var felder = kopf.Select(k => k ?? Anfragespalte.Ignorieren).ToList();
        // Nur eine Kunden-Sachnummer und keine Zeichnungsnummer: dann ist sie die Nummer des Teils.
        if (!felder.Contains(Anfragespalte.Zeichnungsnummer))
        {
            var ersatz = felder.IndexOf(Anfragespalte.KundenSachnummer);
            if (ersatz < 0)
            {
                ersatz = NachInhalt(spalten).FindIndex(f => f == Anfragespalte.Zeichnungsnummer) is var i && i >= 0 && kopf[i] is null ? i : -1;
            }
            if (ersatz >= 0)
            {
                felder[ersatz] = Anfragespalte.Zeichnungsnummer;
            }
        }
        return felder;
    }

    [GeneratedRegex(@"^([A-Za-z]{1,2}|0\d|\d|[A-Za-z]\d{1,2}|\?|-|–|offen|ohne)$", RegexOptions.CultureInvariant)]
    private static partial Regex Indexform();

    [GeneratedRegex(@"^(\d\.\d{4}|[SEPLHJ]\d{3}[A-Z]{0,4}\d?([A-Z]\d?)?(?!\w|-\d)|C\d{2}|\d{0,2}[A-Z][a-z]?\w*(Cr|Mn|Mo|Ni)\w*|X\d+Cr\w*|EN[ -]?(AW|AC|GJL|GJS)|Al(Mg|Cu|Zn|Si)|St ?\d{2}|(PE|POM|PA|PP|PTFE|PEEK|PVC|PC|PMMA|PET|PVDF)\b|CuZn|CuSn|Ms\d{2}|V[24]A)", RegexOptions.CultureInvariant)]
    private static partial Regex Werkstoffform();

    [GeneratedRegex(@"(verzink|zinc|elox|anodi|brünier|bruenier|phosphat|lackier|pulver|powder|coated|RAL ?\d{4}|vernickel|chrom|gebeizt|passivier|sandgestrahlt)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Oberflaechenform();

    [GeneratedRegex(@"^(\d{1,2}\.\d{1,2}\.\d{2,4}|\d{4}-\d{1,2}-\d{1,2}|KW ?\d{1,2}([/.\-]\d{2,4})?)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Datumsform();

    [GeneratedRegex(@"^(ca\.? ?)?\d+([.,]\d+)? ?(kg|g)$|^\d+[.,]\d+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Gewichtsform();

    [GeneratedRegex(@"^[1-9]\d{0,2}(\.\d{3})+$|^\d+$|^\d+( ?/ ?\d+)+$|^\d+ ?(stk|st|stück|pcs)\.?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Mengenform();

    /// <summary>Ohne Überschriften: Bedeutung aus dem Inhalt; Vorgabe der Reihenfolge ist Zeichnung, Index, Bezeichnung, Werkstoff.</summary>
    private static List<Anfragespalte> NachInhalt(List<List<string>> spalten)
    {
        var felder = Enumerable.Repeat(Anfragespalte.Ignorieren, spalten.Count).ToList();
        var frei = Enumerable.Range(0, spalten.Count).Where(i => spalten[i].Any(c => c.Length > 0)).ToList();
        // Nur kurze Zellen prüfen: Ein Absatz Text ist nichts davon, und die Muster bleiben schnell.
        double Anteil(int i, Func<string, bool> passt) => spalten[i].Where(c => c.Length > 0).Take(100).ToList() is { Count: > 0 } l ? (double)l.Count(c => c.Length <= 80 && passt(c)) / l.Count : 0;
        void Nimm(Anfragespalte feld, int i)
        {
            if (i >= 0)
            {
                felder[i] = feld;
                frei.Remove(i);
            }
        }
        int Erste(Func<int, bool> passt) => frei.Where(passt).DefaultIfEmpty(-1).First();

        // Laufende Nummer vorn: 1, 2, 3 … oder 10, 20, 30 …
        if (frei.Count > 1 && spalten[frei[0]] is { Count: > 1 } erste && erste.Select(c => int.TryParse(c, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : -1).ToList() is var zahlen
            && zahlen[0] is 1 or 10 && zahlen.Zip(zahlen.Skip(1)).All(p => p.First > 0 && p.Second - p.First == zahlen[0]))
        {
            frei.RemoveAt(0);
        }
        Nimm(Anfragespalte.Werkstoff, Erste(i => Anteil(i, c => Werkstoffform().IsMatch(c)) >= 0.5 && i > 0));
        Nimm(Anfragespalte.Oberflaeche, Erste(i => Anteil(i, c => Oberflaechenform().IsMatch(c)) >= 0.5));
        Nimm(Anfragespalte.Wunschtermin, Erste(i => Anteil(i, c => Datumsform().IsMatch(c)) >= 0.6));
        Nimm(Anfragespalte.Zeichnungsnummer, Erste(i => Anteil(i, c => c.Length >= 3 && c.Any(char.IsDigit) && c.Count(z => z == ' ') <= 2 && !Gewichtsform().IsMatch(c)) >= 0.6
            && spalten[i].Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Count() * 2 > spalten[i].Count(c => c.Length > 0)));
        var nummer = felder.IndexOf(Anfragespalte.Zeichnungsnummer);
        Nimm(Anfragespalte.Index, Erste(i => Anteil(i, c => Indexform().IsMatch(c)) >= 0.8 && (i == nummer + 1 || spalten[i].Any(c => c.Any(char.IsLetter) || (c.Length > 1 && c[0] == '0')))));
        Nimm(Anfragespalte.Gewicht, Erste(i => Anteil(i, c => Gewichtsform().IsMatch(c)) >= 0.6));
        foreach (var i in frei.Where(i => Anteil(i, c => Mengenform().IsMatch(c)) >= 0.8).ToList())
        {
            Nimm(Anfragespalte.Menge, i);
        }
        Nimm(Anfragespalte.Bezeichnung, frei.Where(i => spalten[i].Take(100).Count(c => c.Count(char.IsLetter) >= 3) * 2 >= spalten[i].Take(100).Count(c => c.Length > 0)).OrderByDescending(i => spalten[i].Take(100).Sum(c => c.Count(char.IsLetter))).DefaultIfEmpty(-1).First());
        if (!felder.Contains(Anfragespalte.Zeichnungsnummer))
        {
            Nimm(Anfragespalte.Zeichnungsnummer, frei.DefaultIfEmpty(-1).First());
        }
        return felder;
    }

    /// <summary>Jede Bedeutung außer der Menge nur einmal: die erste Spalte zählt, weitere bleiben ohne Zuordnung.</summary>
    private static void Eindeutig(List<Anfragespalte> felder)
    {
        var gesehen = new HashSet<Anfragespalte>();
        for (var i = 0; i < felder.Count; i++)
        {
            if (!Enum.IsDefined(felder[i]) || (felder[i] is not (Anfragespalte.Ignorieren or Anfragespalte.Menge) && !gesehen.Add(felder[i])))
            {
                felder[i] = Anfragespalte.Ignorieren;
            }
        }
    }
}
