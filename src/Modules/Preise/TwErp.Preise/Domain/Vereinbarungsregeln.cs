using TwErp.Preise.Contracts;

namespace TwErp.Preise.Domain;

/// <summary>Vereinbarter Preis zu genau einem Kunden, Artikel und Index, wie er gesichert werden soll.</summary>
/// <param name="Aus">Beleg als Text, z. B. „Angebot 2000001/2“.</param>
public sealed record Vereinbarung(string? Kunde, string? Artikel, string? Index, string Waehrung, string Einheit, decimal Preismenge, IReadOnlyList<Staffelstufe> Staffel, DateOnly? GueltigAb, DateOnly? GueltigBis,
    string? Belegart, string? Belegnummer, string? Bemerkung = null, decimal? MaterialgewichtKg = null, decimal? Materialbasispreis = null);

/// <summary>Prüfregeln der Vereinbarungen; Fehler je Feld.</summary>
public static class Vereinbarungsregeln
{
    public const string Nummernkreis = "preise.vereinbarung";
    public const string Nummernformat = "V-{N:6}";
    public const int NummerVon = 1;
    public const int NummerBis = 999_999;
    public const int BelegMaxLaenge = 40;
    public const int BemerkungMaxLaenge = 200;

    public static Dictionary<string, string> Pruefe(Vereinbarung v)
    {
        ArgumentNullException.ThrowIfNull(v);
        var fehler = new Dictionary<string, string>();
        if (v.Kunde is null)
        {
            fehler["kunde"] = "Der Kunde fehlt.";
        }
        if (v.Artikel is null)
        {
            fehler["artikel"] = "Der Artikel fehlt.";
        }
        if (v.Index?.Length > Listenregeln.SchluesselMaxLaenge)
        {
            fehler["index"] = $"Höchstens {Listenregeln.SchluesselMaxLaenge} Zeichen.";
        }
        if (v.Waehrung.Length != 3 || !v.Waehrung.All(char.IsAsciiLetterUpper))
        {
            fehler["waehrung"] = "Die Währung als Kürzel mit drei Buchstaben angeben, z. B. EUR.";
        }
        if (!Listenregeln.Basen.Contains(v.Einheit))
        {
            fehler["einheit"] = "Der Preis gilt je kg, m², m oder Stück.";
        }
        if (v.Preismenge is <= 0 or > Listenregeln.PreismengeMax || decimal.Round(v.Preismenge, 6) != v.Preismenge)
        {
            fehler["preismenge"] = "Die Preismenge muss größer als 0 und höchstens 1.000.000 sein.";
        }
        if (Listenregeln.PruefeStaffel(v.Staffel, abNull: false) is { } staffel)
        {
            fehler["stufen"] = staffel;
        }
        else if (v.Staffel.Any(s => decimal.Round(s.Preis, 2) != s.Preis))
        {
            // Was der Kunde zugesagt bekam, darf kein Runden mehr verändern.
            fehler["stufen"] = "Ein vereinbarter Preis hat höchstens zwei Nachkommastellen; bei kleinen Preisen je 100 oder 1.000 angeben.";
        }
        if (v.GueltigAb is null)
        {
            fehler["gueltigAb"] = "„Gültig ab“ fehlt.";
        }
        else if (v.GueltigBis < v.GueltigAb)
        {
            fehler["gueltigBis"] = "„Gültig bis“ liegt vor „Gültig ab“.";
        }
        if (v.Belegart is null || v.Belegnummer is null)
        {
            fehler["beleg"] = "Bitte angeben, worin der Preis vereinbart ist, z. B. Bestellung 4711.";
        }
        else if (v.Belegart.Length > BelegMaxLaenge || v.Belegnummer.Length > BelegMaxLaenge)
        {
            fehler["beleg"] = $"Höchstens {BelegMaxLaenge} Zeichen.";
        }
        if (v.Bemerkung?.Length > BemerkungMaxLaenge)
        {
            fehler["bemerkung"] = $"Höchstens {BemerkungMaxLaenge} Zeichen.";
        }
        if (v.MaterialgewichtKg is <= 0 or > Listenregeln.MengeMax || v.Materialbasispreis is <= 0 or > Listenregeln.PreisMax)
        {
            fehler["material"] = "Materialgewicht und Basispreis müssen größer als 0 sein.";
        }
        return fehler;
    }

    /// <summary>
    /// Alter und neuer Preis je Menge, ab der sich einer von beiden ändert. Unter der kleinsten Menge der neuen Vereinbarung gilt die alte weiter, unter der der alten gab es keine: Beides fehlt hier.
    /// </summary>
    /// <param name="bisherJe">Preismenge der bestehenden Vereinbarung; verglichen wird je Preismenge der neuen.</param>
    public static IReadOnlyList<Verdraengungsstufe> Vergleiche(IReadOnlyList<Staffelstufe> bisher, decimal bisherJe, IReadOnlyList<Staffelstufe> neu, decimal neuJe)
    {
        ArgumentNullException.ThrowIfNull(bisher);
        ArgumentNullException.ThrowIfNull(neu);
        static decimal? Preis(IReadOnlyList<Staffelstufe> stufen, decimal menge) => stufen.Where(s => s.AbMenge <= menge).MaxBy(s => s.AbMenge)?.Preis;
        return [.. bisher.Concat(neu).Select(s => s.AbMenge).Distinct().Order().Select(m => (Menge: m, Alt: Preis(bisher, m), Neu: Preis(neu, m))).Where(x => x is { Alt: not null, Neu: not null })
            .Select(x => new Verdraengungsstufe(x.Menge, x.Alt!.Value * neuJe / bisherJe, x.Neu!.Value))];
    }

    /// <summary>Beide Grenztage zählen mit: Endet die eine am 30.06. und beginnt die andere am 30.06., überschneiden sie sich an diesem Tag.</summary>
    public static bool Ueberschneiden(DateOnly ab1, DateOnly? bis1, DateOnly ab2, DateOnly? bis2) => (bis1 is null || ab2 <= bis1) && (bis2 is null || ab1 <= bis2);
}
