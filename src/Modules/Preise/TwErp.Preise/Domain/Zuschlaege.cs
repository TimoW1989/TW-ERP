using System.Globalization;
using TwErp.Preise.Contracts;

namespace TwErp.Preise.Domain;

/// <summary>Worauf sich der Wert einer Zuschlagsregel bezieht.</summary>
public enum Zuschlagsbezug
{
    /// <summary>€ je kg.</summary>
    JeKg,
    Prozent,

    /// <summary>€ je Zuschnitt.</summary>
    JeStueck,

    /// <summary>€ einmal je Position.</summary>
    JePosition,
}

/// <summary>Preisgruppe, für die ein Zuschlag gilt. Anders als in einer Preisliste heißt leer überall „alle“, auch bei Sorte und Form.</summary>
public sealed record Geltungsbereich(string Werkstoff, string? Sorte = null, string? Form = null, string? Farbe = null, string? Oberflaeche = null, decimal? DickeVon = null, decimal? DickeBis = null);

/// <summary>Zuschlag des Mandanten. Ab Werk gibt es keinen.</summary>
/// <param name="Wert">In € oder %; 0 nimmt einen Kunden oder eine Preisgruppe vom Zuschlag aus.</param>
/// <param name="Kunde">Partnernummer; null = alle Kunden.</param>
/// <param name="Bereich">null = jedes Material.</param>
/// <param name="ImBeleg">Eigene Zeile im Beleg; sonst steckt der Zuschlag im Preis (nur Materialteuerung).</param>
/// <param name="Belegtext">Bezeichnung der Zeile; null = <see cref="Zuschlagsregeln.Name"/>.</param>
public sealed record Zuschlagsregel(Zuschlagsart Art, Zuschlagsbezug Bezug, decimal Wert, string? Kunde, Geltungsbereich? Bereich, DateOnly GueltigAb, DateOnly? GueltigBis = null, bool ImBeleg = true, string? Belegtext = null)
{
    public string Bezeichnung => Belegtext ?? Zuschlagsregeln.Name(Art);
}

/// <summary>Prüfung und Auswahl der Zuschlagsregeln: fester Katalog, je Art eine Rechenweise, nie eine freie Formel.</summary>
public static class Zuschlagsregeln
{
    public const int BelegtextMaxLaenge = 80;
    public const int BemerkungMaxLaenge = 200;
    public const decimal BetragMax = 1_000_000m;

    /// <summary>Arten, die als Regel gepflegt werden; die Mindermenge folgt aus dem Kundenstamm.</summary>
    public static IReadOnlyDictionary<Zuschlagsart, IReadOnlyList<Zuschlagsbezug>> Arten { get; } = new Dictionary<Zuschlagsart, IReadOnlyList<Zuschlagsbezug>>
    {
        [Zuschlagsart.Materialteuerung] = [Zuschlagsbezug.JeKg, Zuschlagsbezug.Prozent],
        [Zuschlagsart.Energie] = [Zuschlagsbezug.Prozent, Zuschlagsbezug.JeKg],
        [Zuschlagsart.Hobelpauschale] = [Zuschlagsbezug.JeStueck, Zuschlagsbezug.JePosition],
        [Zuschlagsart.Zuschnittpauschale] = [Zuschlagsbezug.JeStueck, Zuschlagsbezug.JePosition],
    };

    public static string Name(Zuschlagsart art) => art switch
    {
        Zuschlagsart.Materialteuerung => "Materialteuerungszuschlag",
        Zuschlagsart.Energie => "Energiezuschlag",
        Zuschlagsart.Hobelpauschale => "Hobelpauschale",
        Zuschlagsart.Zuschnittpauschale => "Zuschnittpauschale",
        _ => "Mindermengenzuschlag",
    };

    /// <summary>
    /// Die eine Regel, die für Kunde, Material und Tag gilt. Eine Regel des Kunden geht jeder allgemeinen vor (so nimmt der Wert 0 ihn aus), dann die genauere Preisgruppe:
    /// Sorte vor Oberfläche vor Farbe vor Form, dann der engere Dickenbereich, zuletzt der spätere Beginn. Regeln, die auch dann noch gleich sind, lässt
    /// <see cref="Schluessel"/> nicht zu.
    /// </summary>
    /// <param name="kunden">Wirksame Nummer des Kunden zuerst, danach die Nummern, die er ersetzt; leer ohne Kunde.</param>
    public static Zuschlagsregel? Finde(IEnumerable<Zuschlagsregel> regeln, Zuschlagsart art, IReadOnlyList<string> kunden, Belegmaterial? material, DateOnly stichtag)
    {
        ArgumentNullException.ThrowIfNull(regeln);
        ArgumentNullException.ThrowIfNull(kunden);
        var rang = kunden.Select((k, i) => (k, i)).ToDictionary(x => x.k, x => x.i, StringComparer.Ordinal);
        return regeln
            .Where(r => r.Art == art && r.GueltigAb <= stichtag && !(r.GueltigBis < stichtag) && (r.Kunde is null || rang.ContainsKey(r.Kunde)) && (r.Bereich is null || Passt(r.Bereich, material)))
            .OrderBy(r => r.Kunde is null ? int.MaxValue : rang[r.Kunde])
            .ThenByDescending(r => Genauigkeit(r.Bereich)).ThenBy(r => Spanne(r.Bereich)).ThenByDescending(r => r.Bereich?.DickeVon ?? 0m).ThenByDescending(r => r.GueltigAb).FirstOrDefault();
    }

    internal static bool Passt(Geltungsbereich b, Belegmaterial? m)
    {
        return m is not null && Listenregeln.Gleich(b.Werkstoff, m.Werkstoff) && Feld(b.Sorte, m.Sorte) && (b.Form is null || b.Form == m.Form) && Feld(b.Farbe, m.Farbe) && (b.Oberflaeche is null || b.Oberflaeche == m.Oberflaeche)
            && ((b.DickeVon is null && b.DickeBis is null) || (m.DickeMm is { } d && d >= (b.DickeVon ?? 0m) && d <= (b.DickeBis ?? decimal.MaxValue)));
        static bool Feld(string? verlangt, string? hat) => verlangt is null || Listenregeln.Gleich(verlangt, hat);
    }

    private static int Genauigkeit(Geltungsbereich? b) =>
        b is null ? -1 : (b.Sorte is null ? 0 : 8) + (b.Oberflaeche is null ? 0 : 4) + (b.Farbe is null ? 0 : 2) + (b.Form is null ? 0 : 1);

    private static decimal Spanne(Geltungsbereich? b) => (b?.DickeBis ?? Listenregeln.DickeMax * 2) - (b?.DickeVon ?? 0m);

    /// <summary>Zwei Regeln mit gleichem Schlüssel ließen offen, welche gilt; die Datenbank hält ihn eindeutig.</summary>
    public static string Schluessel(Zuschlagsregel r)
    {
        ArgumentNullException.ThrowIfNull(r);
        var b = r.Bereich;
        return string.Join('|', new[] { r.Art.ToString(), r.Kunde, Listenregeln.Schluessel(b?.Werkstoff), Listenregeln.Schluessel(b?.Sorte), Listenregeln.Schluessel(b?.Oberflaeche), Listenregeln.Schluessel(b?.Farbe), b?.Form, Zahl(b?.DickeVon), Zahl(b?.DickeBis), r.GueltigAb.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) });
        static string? Zahl(decimal? d) => d is { } w ? Listenregeln.Kurz(w).ToString(CultureInfo.InvariantCulture) : null;
    }

    /// <summary>Fehler je Feld; leer = in Ordnung.</summary>
    public static Dictionary<string, string> Pruefe(Zuschlagsregel r)
    {
        ArgumentNullException.ThrowIfNull(r);
        var fehler = new Dictionary<string, string>();
        if (!Arten.TryGetValue(r.Art, out var bezuege))
        {
            fehler["art"] = "Bitte aus der Liste wählen.";
        }
        else if (!bezuege.Contains(r.Bezug))
        {
            fehler["bezug"] = "Dieser Bezug passt nicht zur Art.";
        }
        var hoechstens = r.Bezug == Zuschlagsbezug.Prozent ? 100m : BetragMax;
        if (r.Wert < 0 || r.Wert > hoechstens || decimal.Round(r.Wert, 4) != r.Wert)
        {
            fehler["wert"] = $"Eine Zahl von 0 bis {Preistext.Zahl(hoechstens)} mit höchstens vier Nachkommastellen; 0 = kein Zuschlag.";
        }
        if (r.GueltigBis < r.GueltigAb)
        {
            fehler["gueltigBis"] = "„Gültig bis“ liegt vor „Gültig ab“.";
        }
        if (r.Belegtext?.Length > BelegtextMaxLaenge)
        {
            fehler["belegtext"] = $"Höchstens {BelegtextMaxLaenge} Zeichen.";
        }
        if (!r.ImBeleg && r.Art != Zuschlagsart.Materialteuerung)
        {
            fehler["imBeleg"] = "Nur ein Materialteuerungszuschlag kann im Preis stecken.";
        }
        if (r.Bereich is { } b)
        {
            Pruefe(b, r.Art, fehler);
        }
        return fehler;
    }

    private static void Pruefe(Geltungsbereich b, Zuschlagsart art, Dictionary<string, string> fehler)
    {
        if (art == Zuschlagsart.Energie)
        {
            fehler["werkstoff"] = "Ein Energiezuschlag gilt für den ganzen Beleg, nicht je Preisgruppe.";
        }
        else if (b.Werkstoff.Length == 0)
        {
            fehler["werkstoff"] = "Der Werkstoff fehlt.";
        }
        foreach (var (feld, wert) in new[] { ("werkstoff", b.Werkstoff), ("sorte", b.Sorte), ("form", b.Form), ("farbe", b.Farbe), ("oberflaeche", b.Oberflaeche) })
        {
            if (wert?.Length > Listenregeln.SchluesselMaxLaenge)
            {
                fehler.TryAdd(feld, $"Höchstens {Listenregeln.SchluesselMaxLaenge} Zeichen.");
            }
        }
        if (b.DickeVon is <= 0 or > Listenregeln.DickeMax || b.DickeBis is <= 0 or > Listenregeln.DickeMax)
        {
            fehler["dickeVon"] = "Die Dicke in mm muss größer als 0 sein.";
        }
        else if (b.DickeBis < b.DickeVon)
        {
            fehler["dickeBis"] = "„Dicke bis“ ist kleiner als „Dicke von“.";
        }
    }
}
