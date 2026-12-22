namespace TwErp.Kalkulation.Domain.Detail;

/// <summary>Wertspalte einer Richtwerttabelle mit Pflegegrenzen (einschließlich).</summary>
public sealed record Richtwertspalte(string Name, string Bezeichnung, string? Einheit, decimal Min, decimal Max, int Stellen = 2);

/// <summary>Mitgelieferte Zeile einer Richtwerttabelle.</summary>
public sealed record Richtwertvorgabe(IReadOnlyList<string> Schluessel, IReadOnlyDictionary<string, decimal> Werte);

/// <summary>
/// Definition einer Richtwerttabelle einer Technologie (z. B. Schneidgeschwindigkeit je Werkstoff × Dicke × Gas): Schlüssel,
/// Spalten und mitgelieferte Richtwerte. Die Werte je Mandant stehen in <c>kalkulation.richtwert</c> (Pflege in KA11).
/// </summary>
/// <param name="Kennung">Stabiler Schlüssel innerhalb der Technologie.</param>
/// <param name="Bezeichnung">Anzeige, z. B. „Kühlzeiten“.</param>
/// <param name="Schluessel">Überschriften der Schlüsselspalten, 1 bis <see cref="MaxSchluessel"/>.</param>
/// <param name="Spalten">Wertspalten.</param>
/// <param name="Richtwerte">Allgemeine Startwerte.</param>
/// <param name="Hinweis">Hinweis über der Tabelle in KA11.</param>
public sealed record Richtwerttabelle(
    string Kennung,
    string Bezeichnung,
    IReadOnlyList<string> Schluessel,
    IReadOnlyList<Richtwertspalte> Spalten,
    IReadOnlyList<Richtwertvorgabe> Richtwerte,
    string? Hinweis = null)
{
    public const int MaxSchluessel = 4;
}

/// <summary>Zeile, wie die Rechnung sie verwendet (auch als Stand vom Übernehmen gespeichert).</summary>
/// <param name="Technologie">Kennung der Technologie.</param>
/// <param name="Tabelle">Kennung der Tabelle.</param>
/// <param name="Schluessel">Schlüsselwerte in der Reihenfolge der Tabelle.</param>
/// <param name="Werte">Werte nach Spaltenname.</param>
/// <param name="Herkunft">„Richtwert“ oder „Firma“, wie bei den Schnittwerten.</param>
/// <param name="Hinweis">Freitext, z. B. Quelle.</param>
public sealed record Richtwertzeile(
    string Technologie,
    string Tabelle,
    IReadOnlyList<string> Schluessel,
    IReadOnlyDictionary<string, decimal> Werte,
    string Herkunft = Schnittwerte.HerkunftRichtwert,
    string? Hinweis = null);

/// <summary>Alle Werte einer Rechnung: Schnittwerte der Zerspanung und die Richtwerttabellen der Technologien.</summary>
public interface IRichtwertquelle : ISchnittwertquelle
{
    Richtwertzeile? Finde(string technologie, string tabelle, IReadOnlyList<string> schluessel);
}

/// <summary>Werte aus Schnittwerttabelle und Richtwertzeilen; fehlt eine Zeile, gilt der mitgelieferte Richtwert der Technologie.</summary>
public sealed class Richtwertbestand(ISchnittwertquelle schnittwerte, IEnumerable<Richtwertzeile>? zeilen = null, IEnumerable<IDetailtechnologie>? technologien = null) : IRichtwertquelle
{
    private readonly Dictionary<string, Richtwertzeile> _zeilen = Mitgeliefert(technologien ?? []).Concat(zeilen ?? [])
        .GroupBy(Schluessel, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(g => g.Key, g => g.Last(), StringComparer.OrdinalIgnoreCase);

    public Schnittwert? Finde(string werkstoffgruppe, string bearbeitung, string schneidstoff) => schnittwerte.Finde(werkstoffgruppe, bearbeitung, schneidstoff);

    public Richtwertzeile? Finde(string technologie, string tabelle, IReadOnlyList<string> schluessel) => _zeilen.GetValueOrDefault(Schluessel(technologie, tabelle, schluessel));

    /// <summary>Richtwerte aller Tabellen der Technologien (Startbestand eines Mandanten).</summary>
    public static IEnumerable<Richtwertzeile> Mitgeliefert(IEnumerable<IDetailtechnologie> technologien) =>
        from t in technologien
        from tabelle in t.Tabellen
        from r in tabelle.Richtwerte
        select new Richtwertzeile(t.Kennung, tabelle.Kennung, r.Schluessel, r.Werte, Schnittwerte.HerkunftRichtwert, Schnittwerte.RichtwertHinweis);

    public static string Schluessel(Richtwertzeile zeile)
    {
        ArgumentNullException.ThrowIfNull(zeile);
        return Schluessel(zeile.Technologie, zeile.Tabelle, zeile.Schluessel);
    }

    public static string Schluessel(string technologie, string tabelle, IReadOnlyList<string> schluessel) => string.Join('|', [technologie, tabelle, .. schluessel]);
}

/// <summary>
/// Quelle der Rechnung: zuerst der Stand vom Übernehmen, dann die aktuelle Tabelle. Merkt sich die verwendeten Zeilen (neuer
/// Stand beim Übernehmen) und vergleicht den Stand mit der aktuellen Tabelle.
/// </summary>
internal sealed class Wertprotokoll(IReadOnlyList<Schnittwert>? schnittwertstand, IReadOnlyList<Richtwertzeile>? richtwertstand, IRichtwertquelle aktuell) : IRichtwertquelle
{
    private const string StandText = ", Stand vom Übernehmen";

    private readonly Dictionary<(string, string, string), Schnittwert> _schnittstand = (schnittwertstand ?? [])
        .Where(z => z is not null)
        .GroupBy(z => Schluessel(z.Werkstoffgruppe, z.Bearbeitung, z.Schneidstoff))
        .ToDictionary(g => g.Key, g => g.First());

    private readonly Dictionary<string, Richtwertzeile> _richtstand = (richtwertstand ?? [])
        .Where(z => z is not null)
        .GroupBy(Richtwertbestand.Schluessel, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

    private readonly HashSet<(string, string, string)> _gemerkt = [];
    private readonly List<Schnittwert> _schnittwerte = [];
    private readonly Dictionary<string, Richtwertzeile> _richtwerte = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<Schnittwert> VerwendeteSchnittwerte => _schnittwerte;

    public IReadOnlyList<Richtwertzeile> VerwendeteRichtwerte => [.. _richtwerte.Values];

    public Schnittwert? Finde(string werkstoffgruppe, string bearbeitung, string schneidstoff)
    {
        var schluessel = Schluessel(werkstoffgruppe, bearbeitung, schneidstoff);
        var ausStand = _schnittstand.TryGetValue(schluessel, out var z);
        var zeile = ausStand ? z : aktuell.Finde(werkstoffgruppe, bearbeitung, schneidstoff);
        if (zeile is not null && _gemerkt.Add(schluessel))
        {
            _schnittwerte.Add(zeile);
        }
        return ausStand ? zeile! with { Herkunft = zeile!.Herkunft + StandText } : zeile;
    }

    public Richtwertzeile? Finde(string technologie, string tabelle, IReadOnlyList<string> schluessel)
    {
        var s = Richtwertbestand.Schluessel(technologie, tabelle, schluessel);
        var ausStand = _richtstand.TryGetValue(s, out var z);
        var zeile = ausStand ? z : aktuell.Finde(technologie, tabelle, schluessel);
        if (zeile is not null)
        {
            _richtwerte.TryAdd(s, zeile);
        }
        return ausStand ? zeile! with { Herkunft = zeile!.Herkunft + StandText } : zeile;
    }

    /// <summary>Verwendete Schnittwerte aus dem Stand, die in der aktuellen Tabelle anders sind.</summary>
    public IReadOnlyList<Schnittwertaenderung> Schnittwertaenderungen()
    {
        var liste = new List<Schnittwertaenderung>();
        foreach (var alt in _schnittwerte.Where(v => _schnittstand.ContainsKey(Schluessel(v.Werkstoffgruppe, v.Bearbeitung, v.Schneidstoff))))
        {
            if (aktuell.Finde(alt.Werkstoffgruppe, alt.Bearbeitung, alt.Schneidstoff) is not { } neu)
            {
                continue;
            }
            var teile = new List<string>();
            void Vergleiche(string name, decimal? a, decimal? n, string einheit)
            {
                if (a != n)
                {
                    teile.Add($"{name} {Wert(a)} → {Wert(n)}{einheit}");
                }
            }
            Vergleiche("vc", alt.VcMMin, neu.VcMMin, " m/min");
            Vergleiche("f", alt.FMmU, neu.FMmU, " mm");
            Vergleiche("ap", alt.ApMm, neu.ApMm, " mm");
            Vergleiche("fz", alt.FzMm, neu.FzMm, " mm");
            Vergleiche("z", alt.Zaehne, neu.Zaehne, "");
            Vergleiche("ae", alt.AeProzent, neu.AeProzent, " %");
            if (teile.Count > 0)
            {
                var name = Schnittwerte.FindeBearbeitung(alt.Bearbeitung)?.Bezeichnung ?? alt.Bearbeitung;
                liste.Add(new Schnittwertaenderung(alt.Werkstoffgruppe, alt.Bearbeitung, alt.Schneidstoff, $"{alt.Werkstoffgruppe}/{alt.Schneidstoff} {name}: {string.Join(", ", teile)}"));
            }
        }
        return liste;
    }

    /// <summary>Verwendete Richtwertzeilen aus dem Stand, die in der aktuellen Tabelle anders sind, als Text je Zeile.</summary>
    public IReadOnlyList<string> Richtwertaenderungen(IReadOnlyList<Richtwerttabelle> tabellen)
    {
        var liste = new List<string>();
        foreach (var alt in _richtwerte.Where(v => _richtstand.ContainsKey(v.Key)).Select(v => v.Value))
        {
            if (aktuell.Finde(alt.Technologie, alt.Tabelle, alt.Schluessel) is not { } neu || tabellen.FirstOrDefault(t => t.Kennung == alt.Tabelle) is not { } tabelle)
            {
                continue;
            }
            decimal? Von(Richtwertzeile zeile, Richtwertspalte s) => zeile.Werte.TryGetValue(s.Name, out var w) ? w : null;
            var teile = tabelle.Spalten.Where(s => Von(alt, s) != Von(neu, s))
                .Select(s => $"{s.Bezeichnung} {Wert(Von(alt, s))} → {Wert(Von(neu, s))}{(s.Einheit is null ? "" : " " + s.Einheit)}")
                .ToList();
            if (teile.Count > 0)
            {
                liste.Add($"{tabelle.Bezeichnung} {string.Join(" / ", alt.Schluessel)}: {string.Join(", ", teile)}");
            }
        }
        return liste;
    }

    private static string Wert(decimal? w) => w is { } x ? Elementrechnung.Z(x, 4) : "leer";

    private static (string, string, string) Schluessel(string wg, string b, string s) =>
        (wg.ToUpperInvariant(), b.ToLowerInvariant(), s.ToUpperInvariant());
}
