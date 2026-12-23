using System.Security.Cryptography;
using System.Text;

namespace TwErp.Preise.Domain.Einlesen;

/// <summary>Bedeutung einer Spalte der Datei.</summary>
public enum Preisspalte
{
    Ignorieren,
    Artikel,
    Index,
    Werkstoff,
    Sorte,
    Form,
    Farbe,
    Oberflaeche,

    /// <summary>Genau diese Dicke: von und bis zugleich.</summary>
    Dicke,
    DickeVon,
    DickeBis,
    Einheit,
    Preismenge,
    AbMenge,
    Preis,
    Mindestpreis,
    Bemerkung,
}

/// <summary>Meldung zu einer Zeile der Datei.</summary>
/// <param name="Zeile">Zeilennummer in der Datei.</param>
/// <param name="Mehrdeutig">Die Zahl kann zweierlei heißen; keine Eingabe ist falsch, es fehlt eine Entscheidung.</param>
public sealed record Dateimeldung(int Zeile, Preisspalte Spalte, string Text, bool Mehrdeutig = false);

/// <summary>Zeile der Liste aus einer oder (Staffel) mehreren Zeilen der Datei.</summary>
public sealed record Dateipreis(IReadOnlyList<int> Dateizeilen, Blattzeile Zeile, string? Bemerkung);

/// <summary>Macht aus einer Tabelle Preiszeilen. Zeilen mit gleichem Schlüssel und verschiedenem „ab Menge“ werden zu Staffelstufen.</summary>
public static class Preisdatei
{
    private static readonly (Preisspalte Feld, string[] Namen)[] Ueberschriften =
    [
        (Preisspalte.Artikel, ["artikel", "artikelnummer", "artikelnr", "artnr", "material", "materialnummer", "teilenummer"]),
        (Preisspalte.Index, ["index", "zeichnungsindex", "revision", "rev"]),
        (Preisspalte.Werkstoff, ["werkstoff", "werkstoffnummer", "qualität", "güte"]),
        (Preisspalte.Sorte, ["sorte", "typ"]),
        (Preisspalte.Form, ["form", "halbzeug", "halbzeugform"]),
        (Preisspalte.Farbe, ["farbe"]),
        (Preisspalte.Oberflaeche, ["oberfläche", "ausführung"]),
        (Preisspalte.Dicke, ["dicke", "dickemm", "stärke", "stärkemm"]),
        (Preisspalte.DickeVon, ["dickevon", "dickevonmm", "stärkevon", "stärkevonmm", "vonmm"]),
        (Preisspalte.DickeBis, ["dickebis", "dickebismm", "stärkebis", "stärkebismm", "bismm"]),
        (Preisspalte.Einheit, ["einheit", "me", "mengeneinheit", "preiseinheittext"]),
        (Preisspalte.Preismenge, ["preisje", "je", "pe", "preiseinheit", "preismenge"]),
        (Preisspalte.AbMenge, ["ab", "abmenge", "menge", "staffel", "staffelmenge", "mengeab"]),
        (Preisspalte.Preis, ["preis", "preis€", "preiseur", "€", "einzelpreis", "nettopreis", "listenpreis", "vkpreis", "verkaufspreis", "ep"]),
        (Preisspalte.Mindestpreis, ["mindestpreis", "mindestbetrag"]),
        (Preisspalte.Bemerkung, ["bemerkung", "text", "hinweis"]),
    ];

    private static readonly Dictionary<string, string> Einheiten = new(StringComparer.Ordinal)
    {
        ["kg"] = "KG",
        ["kilo"] = "KG",
        ["m2"] = "M2",
        ["m²"] = "M2",
        ["qm"] = "M2",
        ["m"] = "M",
        ["lfm"] = "M",
        ["stk"] = "STK",
        ["stück"] = "STK",
        ["stueck"] = "STK",
        ["st"] = "STK",
        ["pce"] = "STK",
    };

    /// <summary>Bedeutung je Überschrift; was niemand kennt, wird ignoriert, eine Bedeutung gibt es nur einmal (die erste Spalte gewinnt).</summary>
    public static IReadOnlyList<Preisspalte> Vorschlag(IReadOnlyList<string> kopf)
    {
        ArgumentNullException.ThrowIfNull(kopf);
        var vergeben = new HashSet<Preisspalte>();
        return [.. kopf.Select(k =>
        {
            var treffer = Ueberschriften.FirstOrDefault(u => u.Namen.Contains(Kurz(k))).Feld;
            return treffer != Preisspalte.Ignorieren && vergeben.Add(treffer) ? treffer : Preisspalte.Ignorieren;
        })];
    }

    /// <summary>Kennung einer Kopfzeile, unter der die Zuordnung gemerkt wird: gleiche Überschriften in gleicher Reihenfolge.</summary>
    public static string Kennung(IReadOnlyList<string> kopf) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\u001F', kopf.Select(Kurz)))));

    private static string Kurz(string text) => new([.. text.Where(z => char.IsLetterOrDigit(z) || z == '€').Select(char.ToLowerInvariant)]);

    /// <summary>Warum sich mit dieser Zuordnung nichts einlesen lässt, sonst null.</summary>
    public static string? Zuordnungsfehler(IReadOnlyList<Preisspalte> spalten)
    {
        ArgumentNullException.ThrowIfNull(spalten);
        return spalten.Where(s => s != Preisspalte.Ignorieren).GroupBy(s => s).FirstOrDefault(g => g.Count() > 1) is { } doppelt ? $"„{Name(doppelt.Key)}“ ist mehreren Spalten zugeordnet."
            : !spalten.Contains(Preisspalte.Preis) ? "Die Spalte mit dem Preis zuordnen."
            : !spalten.Contains(Preisspalte.Artikel) && !spalten.Contains(Preisspalte.Werkstoff) ? "Die Spalte mit dem Artikel oder dem Werkstoff zuordnen."
            : spalten.Contains(Preisspalte.Dicke) && (spalten.Contains(Preisspalte.DickeVon) || spalten.Contains(Preisspalte.DickeBis)) ? "Entweder „Dicke“ oder „Dicke von“ und „Dicke bis“ zuordnen."
            : null;
    }

    public static string Name(Preisspalte s) => s switch
    {
        Preisspalte.Oberflaeche => "Oberfläche",
        Preisspalte.DickeVon => "Dicke von",
        Preisspalte.DickeBis => "Dicke bis",
        Preisspalte.Preismenge => "Preis je",
        Preisspalte.AbMenge => "ab Menge",
        _ => s.ToString(),
    };

    /// <param name="basis">Einheit, wenn die Datei keine Spalte dafür hat.</param>
    public static (IReadOnlyList<Dateipreis> Preise, IReadOnlyList<Dateimeldung> Meldungen) Lies(IReadOnlyList<Dateizeile> zeilen, IReadOnlyList<Preisspalte> spalten, Punktbedeutung? punkt, string basis)
    {
        ArgumentNullException.ThrowIfNull(zeilen);
        ArgumentNullException.ThrowIfNull(spalten);
        var meldungen = new List<Dateimeldung>();
        var ort = spalten.Select((s, i) => (s, i)).Where(x => x.s != Preisspalte.Ignorieren).ToDictionary(x => x.s, x => x.i);
        var gruppen = new Dictionary<string, (List<int> Zeilen, Blattzeile Erste, string? Bemerkung, List<Staffelstufe> Stufen)>(StringComparer.Ordinal);
        foreach (var d in zeilen)
        {
            string? Text(Preisspalte s) => ort.TryGetValue(s, out var i) && i < d.Zellen.Count ? Listenregeln.Leer(d.Zellen[i]) : null;
            decimal? Zahl(Preisspalte s)
            {
                if (Text(s) is not { } t)
                {
                    return null;
                }
                var z = Zahlenregel.Lies(t, punkt);
                if (z.Fehler is not null)
                {
                    meldungen.Add(new(d.Nummer, s, z.Fehler, z.Alternativen is not null));
                }
                return z.Wert is { } w ? Listenregeln.Kurz(w) : null;
            }
            var (artikel, werkstoff) = (Text(Preisspalte.Artikel), Text(Preisspalte.Werkstoff));
            if (artikel is null && werkstoff is null)
            {
                meldungen.Add(new(d.Nummer, ort.ContainsKey(Preisspalte.Artikel) ? Preisspalte.Artikel : Preisspalte.Werkstoff, "Artikel oder Werkstoff fehlt."));
            }
            var (dicke, von, bis) = (Zahl(Preisspalte.Dicke), Zahl(Preisspalte.DickeVon), Zahl(Preisspalte.DickeBis));
            // Steht der Artikel da, gilt er; Werkstoff und Maße daneben beschreiben ihn nur.
            var gruppe = artikel is not null || werkstoff is null ? null
                : new Preisgruppe(werkstoff, Text(Preisspalte.Sorte), Formen(ort, Text(Preisspalte.Form)) ?? "", Text(Preisspalte.Farbe), Text(Preisspalte.Oberflaeche), dicke ?? von, dicke ?? bis);
            var einheit = basis;
            if (ort.ContainsKey(Preisspalte.Einheit))
            {
                if (Text(Preisspalte.Einheit) is not { } e || !Einheiten.TryGetValue(e.Trim('.').ToLowerInvariant(), out einheit!))
                {
                    meldungen.Add(new(d.Nummer, Preisspalte.Einheit, Text(Preisspalte.Einheit) is { } falsch ? $"Die Einheit „{falsch}“ ist unbekannt; möglich sind kg, m², m und Stk." : "Die Einheit fehlt."));
                    einheit = basis;
                }
            }
            var bisher = meldungen.Count;
            var (je, ab, preis, mindest) = (Zahl(Preisspalte.Preismenge), Zahl(Preisspalte.AbMenge), Zahl(Preisspalte.Preis), Zahl(Preisspalte.Mindestpreis));
            if (preis is null && !meldungen.Skip(bisher).Any(m => m.Spalte == Preisspalte.Preis))
            {
                meldungen.Add(new(d.Nummer, Preisspalte.Preis, "Der Preis fehlt."));
            }
            var zeile = new Blattzeile(0, artikel, artikel is null ? null : Text(Preisspalte.Index), gruppe, einheit, je ?? 1m, [], mindest);
            // Ohne Preis bleibt eine Lücke; die Meldung verhindert, dass die Zeile gesichert wird.
            var stufe = new Staffelstufe(ab ?? 0m, preis ?? 0m);
            var schluessel = $"{zeile.Artikel}\u001F{zeile.Index}\u001F{(gruppe is null ? "" : string.Join('\u001F', new[] { gruppe.Werkstoff, gruppe.Sorte, gruppe.Form, gruppe.Farbe, gruppe.Oberflaeche }.Select(Listenregeln.Schluessel)))}\u001F{gruppe?.DickeVon}\u001F{gruppe?.DickeBis}";
            if (artikel is null && werkstoff is null)
            {
                schluessel = $"\u001E{d.Nummer}";
            }
            if (!gruppen.TryGetValue(schluessel, out var g))
            {
                gruppen[schluessel] = ([d.Nummer], zeile, Text(Preisspalte.Bemerkung), [stufe]);
                continue;
            }
            if (g.Stufen.FindIndex(s => s.AbMenge == stufe.AbMenge) is >= 0 and var doppelt)
            {
                meldungen.Add(new(d.Nummer, ort.ContainsKey(Preisspalte.AbMenge) ? Preisspalte.AbMenge : Preisspalte.Artikel, $"Steht schon in Zeile {g.Zeilen[doppelt]} der Datei."));
            }
            else if (g.Erste.Basis != zeile.Basis || g.Erste.Preismenge != zeile.Preismenge || g.Erste.Mindestpreis != zeile.Mindestpreis)
            {
                meldungen.Add(new(d.Nummer, Preisspalte.AbMenge, $"Einheit, „Preis je“ und Mindestpreis müssen in allen Stufen gleich sein (siehe Zeile {g.Zeilen[0]})."));
            }
            g.Zeilen.Add(d.Nummer);
            g.Stufen.Add(stufe);
        }
        return ([.. gruppen.Values.Select((g, i) => new Dateipreis(g.Zeilen, g.Erste with { Nr = i + 1, Staffel = Listenregeln.Geordnet(g.Stufen) }, g.Bemerkung))], meldungen);
    }

    /// <summary>Fehlt die Spalte ganz, sind es Platten; das steht als Hinweis über der Vorschau. Eine leere Zelle bleibt ein Fehler.</summary>
    private static string? Formen(Dictionary<Preisspalte, int> ort, string? text) =>
        !ort.ContainsKey(Preisspalte.Form) ? "Platte" : text is null ? null : string.Equals(text, "platten", StringComparison.OrdinalIgnoreCase) ? "Platte" : char.ToUpperInvariant(text[0]) + text[1..];
}
