using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TwErp.Werkzeuge.Contracts;

namespace TwErp.Werkzeuge.Domain;

/// <summary>Spalten, die beim Einfügen eine Bedeutung haben; Merkmale heißen <c>m:</c> und ihr Kürzel, z. B. <c>m:DC</c>.</summary>
public static class Einlesefelder
{
    public const string Ignorieren = "";
    public const string Bezeichnung = "bezeichnung";
    public const string Klasse = "klasse";
    public const string Hersteller = "hersteller";
    public const string Bestellnummer = "bestellnummer";
    public const string Lieferant = "lieferant";
    public const string Schneidstoff = "schneidstoff";
    public const string Schneiden = "schneiden";
    public const string Preis = "preisEuro";
    public const string Packung = "packung";
    public const string Meldebestand = "meldebestand";
    public const string Hoechstbestand = "hoechstbestand";
    public const string Bestellmenge = "bestellmenge";
    public const string Bestand = "bestand";
    public const string Lagerort = "lagerort";
    public const string Bemerkung = "bemerkung";
    public const string Merkmal = "m:";

    /// <summary>Feld, Beschriftung und Überschriften in Vergleichsform (nur Buchstaben und Ziffern).</summary>
    public static IReadOnlyList<(string Feld, string Text, string[] Namen)> Alle { get; } =
    [
        (Bezeichnung, "Bezeichnung", ["bezeichnung", "benennung", "beschreibung", "artikelbezeichnung", "artikel", "werkzeug", "name", "description", "designation"]),
        (Klasse, "Klasse", ["klasse", "werkzeugklasse", "werkzeugart", "art", "typ", "warengruppe", "type", "class"]),
        (Hersteller, "Hersteller", ["hersteller", "marke", "fabrikat", "manufacturer", "brand"]),
        (Bestellnummer, "Bestellnummer", ["bestellnummer", "bestellnr", "artikelnummer", "artikelnr", "artnr", "katalognummer", "herstellernummer", "materialnummer", "orderno", "ordernumber", "partnumber", "itemno"]),
        (Lieferant, "Lieferant", ["lieferant", "händler", "haendler", "bezugsquelle", "supplier", "vendor"]),
        (Schneidstoff, "Schneidstoff", ["schneidstoff", "schneidstoffsorte", "sorte", "beschichtung", "substrate", "grade"]),
        (Schneiden, "Schneiden", ["schneiden", "schneidenzahl", "zähnezahl", "zaehnezahl", "zähne", "z", "kanten", "schneidkanten", "zefp", "nof", "flutes"]),
        (Preis, "Preis je Stück", ["preis", "preiseuro", "preisjestück", "stückpreis", "stueckpreis", "einzelpreis", "nettopreis", "ek", "ekpreis", "price", "unitprice"]),
        (Packung, "Stück je Packung", ["packung", "packungseinheit", "ve", "verpackungseinheit", "vpe", "stückjepackung", "packsize"]),
        (Meldebestand, "Meldebestand", ["meldebestand", "mindestbestand", "minbestand", "min", "reorderpoint", "minimum"]),
        (Hoechstbestand, "Höchstbestand", ["höchstbestand", "hoechstbestand", "maxbestand", "max", "maximum"]),
        (Bestellmenge, "Bestellmenge", ["bestellmenge", "orderquantity"]),
        (Bestand, "Bestand (neu)", ["bestand", "menge", "stück", "stueck", "stk", "anzahl", "lagerbestand", "quantity", "qty", "stock"]),
        (Lagerort, "Lagerort", ["lagerort", "lagerplatz", "fach", "schublade", "platz", "ort", "location"]),
        (Bemerkung, "Bemerkung", ["bemerkung", "hinweis", "notiz", "kommentar", "remark", "note"]),
    ];
}

/// <param name="Titel">Überschrift aus der Kopfzeile, sonst null.</param>
/// <param name="Beispiele">Die ersten nicht leeren Werte, damit sich die Zuordnung prüfen lässt.</param>
public sealed record Einlesespalte(string? Titel, string Feld, IReadOnlyList<string> Beispiele);

/// <param name="Nummer">Zeile der Eingabe, ab 1.</param>
/// <param name="Werte">Text je Feld; leere fehlen.</param>
public sealed record Einlesezeile(int Nummer, IReadOnlyDictionary<string, string> Werte);

public sealed record Einlesetabelle(string Trennung, bool MitKopf, IReadOnlyList<Einlesespalte> Spalten, IReadOnlyList<Einlesezeile> Zeilen, IReadOnlyList<string> Hinweise);

/// <summary>Liest eingefügte Zeilen oder eine CSV-Datei. Jede Eingabe ergibt ein Ergebnis, nichts wirft; was falsch erkannt ist, ordnet der Benutzer um.</summary>
public static partial class Tabelleneinlesen
{
    public const int MaxZeichen = 1_000_000;
    public const int MaxZeilen = 500;
    public const int MaxSpalten = 40;

    /// <param name="klassen">Für die Kürzel und Namen der Merkmale.</param>
    /// <param name="zuordnung">Vom Benutzer korrigiert: Feld je Spalte; null = erkennen.</param>
    /// <param name="mitKopf">Vom Benutzer korrigiert, ob die erste Zeile Überschriften trägt; null = erkennen.</param>
    public static Einlesetabelle Lesen(string? text, IReadOnlyList<Werkzeugklasse> klassen, IReadOnlyList<string>? zuordnung = null, bool? mitKopf = null)
    {
        ArgumentNullException.ThrowIfNull(klassen);
        var hinweise = new List<string>();
        var eingabe = (text ?? "").TrimStart('\uFEFF');
        if (eingabe.Length > MaxZeichen)
        {
            eingabe = eingabe[..MaxZeichen];
            hinweise.Add($"Die Eingabe ist länger als {MaxZeichen / 1000} KB; der Rest fehlt.");
        }
        // Manche Tabellenprogramme schreiben das Trennzeichen als erste Zeile in die Datei.
        var sep = Trennzeile().Match(eingabe);
        var trenner = sep.Success ? sep.Groups[1].Value[0] : Trennzeichen(eingabe);
        var (roh, offen) = Zerlegen(sep.Success ? eingabe[sep.Length..] : eingabe, trenner);
        if (offen)
        {
            hinweise.Add("Ein Anführungszeichen ist nicht geschlossen; die letzten Zeilen prüfen.");
        }
        var zeilen = roh.Where(z => z.Zellen.Exists(c => c.Length > 0)).ToList();
        var breite = zeilen.Count == 0 ? 0 : zeilen.Max(z => z.Zellen.FindLastIndex(c => c.Length > 0) + 1);
        if (breite > MaxSpalten)
        {
            hinweise.Add($"Mehr als {MaxSpalten} Spalten; die übrigen fehlen.");
            breite = MaxSpalten;
        }
        var merkmale = klassen.SelectMany(k => k.Merkmale).DistinctBy(m => m.Kuerzel).ToList();
        var kopf = zeilen.Count == 0 ? [] : Enumerable.Range(0, breite).Select(i => Ueberschrift(Zelle(zeilen[0].Zellen, i), merkmale)).ToList();
        var istKopf = mitKopf ?? kopf.Count(k => k is not null) >= Math.Min(2, breite);
        var daten = istKopf ? zeilen.Skip(1).ToList() : zeilen;
        if (daten.Count > MaxZeilen)
        {
            hinweise.Add($"{daten.Count} Zeilen; gelesen sind die ersten {MaxZeilen}. Den Rest danach einfügen.");
            daten = daten[..MaxZeilen];
        }
        var erlaubt = Einlesefelder.Alle.Select(f => f.Feld).Concat(merkmale.Select(m => Einlesefelder.Merkmal + m.Kuerzel)).ToHashSet(StringComparer.Ordinal);
        var felder = Enumerable.Range(0, breite).Select(i => zuordnung is { Count: > 0 } ? i < zuordnung.Count && erlaubt.Contains(zuordnung[i] ?? "") ? zuordnung[i] : Einlesefelder.Ignorieren : istKopf ? kopf[i] ?? Einlesefelder.Ignorieren : Einlesefelder.Ignorieren).ToList();
        // Ohne Kopf ist der erste Text die Bezeichnung: So bleibt am wenigsten zuzuordnen.
        if (!istKopf && zuordnung is not { Count: > 0 } && Enumerable.Range(0, breite).Where(i => daten.Exists(z => Zelle(z.Zellen, i).Any(char.IsLetter))).Cast<int?>().FirstOrDefault() is { } name)
        {
            felder[name] = Einlesefelder.Bezeichnung;
        }
        // Dasselbe Feld zweimal: Die erste Spalte gilt.
        for (var i = 0; i < felder.Count; i++)
        {
            if (felder[i].Length > 0 && felder.IndexOf(felder[i]) < i)
            {
                felder[i] = Einlesefelder.Ignorieren;
            }
        }
        return new(trenner switch { '\t' => "Tabulator", ';' => "Semikolon", '|' => "Strich", _ => "Komma" }, istKopf,
            [.. felder.Select((f, i) => new Einlesespalte(istKopf ? Werkzeugregeln.Leer(Kurz(Zelle(zeilen[0].Zellen, i))) : null, f, [.. daten.Select(z => Zelle(z.Zellen, i)).Where(c => c.Length > 0).Take(3).Select(Kurz)]))],
            [.. daten.Select(z => new Einlesezeile(z.Nummer, felder.Select((f, i) => (f, Text: Zelle(z.Zellen, i))).Where(x => x.f.Length > 0 && x.Text.Length > 0).ToDictionary(x => x.f, x => x.Text, StringComparer.Ordinal)))],
            hinweise);
    }

    /// <summary>
    /// Zahl aus einer Tabellenzelle: „12,5“, „12.5 mm“, „Ø 12“, „1.234,50 €“. Ein einzelner Punkt vor genau drei Ziffern kann beides heißen: Bei ganzen Zahlen trennt er Tausender, sonst fragt <paramref name="unklar"/> nach.
    /// </summary>
    public static decimal? Zahl(string text, bool ganz, out bool unklar)
    {
        ArgumentNullException.ThrowIfNull(text);
        unklar = false;
        if (Zahlmuster().Match(text.Trim()) is not { Success: true } m)
        {
            return null;
        }
        var z = m.Groups[1].Value;
        var (punkte, kommas) = (z.Count(c => c == '.'), z.Count(c => c == ','));
        // Trennt ein Zeichen Tausender, stehen Gruppen zu drei Ziffern da; „12.05.2026“ ist ein Datum, keine Zahl.
        if ((punkte > 1 || (punkte > 0 && kommas > 0)) && !Tausender().IsMatch(z))
        {
            return null;
        }
        if (punkte > 0 && kommas > 0)
        {
            var komma = z.LastIndexOf(',') > z.LastIndexOf('.');
            if (komma ? kommas > 1 : punkte > 1)
            {
                return null;
            }
            z = komma ? z.Replace(".", "", StringComparison.Ordinal).Replace(',', '.') : z.Replace(",", "", StringComparison.Ordinal);
        }
        else if (kommas > 0)
        {
            if (kommas > 1)
            {
                return null;
            }
            z = z.Replace(',', '.');
        }
        else if (punkte > 1)
        {
            z = z.Replace(".", "", StringComparison.Ordinal);
        }
        else if (punkte == 1 && z.Length - z.IndexOf('.') == 4 && z[0] != '0')
        {
            if (!ganz)
            {
                unklar = true;
                return null;
            }
            z = z.Replace(".", "", StringComparison.Ordinal);
        }
        return decimal.TryParse(z, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var wert) && (!ganz || wert == decimal.Truncate(wert)) ? wert : null;
    }

    /// <summary>Klasse zu einem Text: Schlüssel, Bezeichnung oder eines ihrer Wörter („Bohrer“, „Fräser VHM“ bleibt offen).</summary>
    public static Werkzeugklasse? Klasse(string? text, IReadOnlyList<Werkzeugklasse> klassen)
    {
        ArgumentNullException.ThrowIfNull(klassen);
        var gesucht = Vergleich(text ?? "");
        return gesucht.Length == 0 ? null : klassen.Where(k => !k.Gesperrt).FirstOrDefault(k => Vergleich(k.Schluessel) == gesucht || Vergleich(k.Bezeichnung) == gesucht || k.Bezeichnung.Split(',').Any(t => Vergleich(t) == gesucht));
    }

    private static string? Ueberschrift(string zelle, List<Merkmal> merkmale)
    {
        // „DC [mm]“ und „Durchmesser in mm“ meinen dasselbe wie ohne Einheit.
        var name = Vergleich(Einheit().Replace(zelle, ""));
        if (name.Length == 0)
        {
            return null;
        }
        if (merkmale.FirstOrDefault(m => Vergleich(m.Kuerzel) == name || Vergleich(m.Bezeichnung) == name) is { } merkmal)
        {
            return Einlesefelder.Merkmal + merkmal.Kuerzel;
        }
        return name is "ø" or "durchmesser" or "d" or "diameter" ? Einlesefelder.Merkmal + "DC" : Einlesefelder.Alle.FirstOrDefault(f => f.Namen.Contains(name, StringComparer.Ordinal)).Feld;
    }

    private static string Vergleich(string text) => string.Concat(text.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    private static string Zelle(List<string> zellen, int i) => i < zellen.Count ? zellen[i] : "";

    private static string Kurz(string t) => t.Length <= 40 ? t : t[..40] + "…";

    /// <summary>Tabulator gewinnt immer (Zwischenablage), dann Semikolon, Strich, Komma.</summary>
    private static char Trennzeichen(string text)
    {
        var anfang = text[..Math.Min(text.Length, 20_000)];
        return "\t;|".Where(anfang.Contains).Append(',').First();
    }

    private static (List<(int Nummer, List<string> Zellen)> Zeilen, bool Offen) Zerlegen(string text, char trenner)
    {
        var zeilen = new List<(int, List<string>)>();
        var zellen = new List<string>();
        var zelle = new StringBuilder();
        var (inText, nummer, beginn) = (false, 1, 1);
        void Ende()
        {
            // Eine Zeile voller Trennzeichen soll keine Million Zellen halten.
            if (zellen.Count <= MaxSpalten)
            {
                zellen.Add(Leerraum().Replace(zelle.ToString(), " ").Trim());
            }
            zelle.Clear();
        }
        for (var i = 0; i < text.Length; i++)
        {
            var z = text[i];
            if (inText)
            {
                if (z == '"' && i + 1 < text.Length && text[i + 1] == '"')
                {
                    zelle.Append('"');
                    i++;
                }
                else if (z == '"')
                {
                    inText = false;
                }
                else
                {
                    zelle.Append(z);
                    nummer += z == '\n' ? 1 : 0;
                }
            }
            else if (z == '"' && string.IsNullOrWhiteSpace(zelle.ToString()))
            {
                zelle.Clear();
                inText = true;
            }
            else if (z == trenner)
            {
                Ende();
            }
            else if (z is '\n' or '\r')
            {
                Ende();
                zeilen.Add((beginn, zellen));
                zellen = [];
                i += z == '\r' && i + 1 < text.Length && text[i + 1] == '\n' ? 1 : 0;
                beginn = ++nummer;
            }
            else
            {
                zelle.Append(z);
            }
        }
        if (zelle.Length > 0 || zellen.Count > 0)
        {
            Ende();
            zeilen.Add((beginn, zellen));
        }
        return (zeilen, inText);
    }

    [GeneratedRegex(@"^\s*sep=([;,|\t])\s*(\r\n|\n|\r|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Trennzeile();

    [GeneratedRegex(@"[\(\[][^\)\]]*[\)\]]|\s+in\s+\S+$|\s+(mm|€|EUR|Stk\.?)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Einheit();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Leerraum();

    [GeneratedRegex(@"^-?[1-9][0-9]{0,2}(?:(?:\.[0-9]{3})+(?:,[0-9]*)?|(?:,[0-9]{3})+(?:\.[0-9]*)?)$", RegexOptions.CultureInvariant)]
    private static partial Regex Tausender();

    [GeneratedRegex(@"^(?:Ø|ø|D|d)?\s*(-?[0-9][0-9.,]*)\s*(?:mm|°|€|EUR|Stk\.?|Stück|min|m)?$", RegexOptions.CultureInvariant)]
    private static partial Regex Zahlmuster();
}
