namespace TwErp.Kalkulation.Domain.Detail;

/// <summary>Werkstoffgruppe nach ISO 513 mit Richtwert der spezifischen Schnittkraft kc (für die Leistungsprüfung).</summary>
public sealed record Werkstoffgruppe(string Kennung, string Bezeichnung, decimal KcNmm2, string Beispiele);

/// <summary>Bearbeitung als Schlüssel der Schnittwerttabelle; <paramref name="Technologie"/> gruppiert die Pflegeseite.</summary>
public sealed record Bearbeitung(string Kennung, string Bezeichnung, string Technologie);

/// <summary>
/// Eine Zeile der Schnittwerttabelle. Drehen/Bohren nutzen f (je Umdrehung, beim Bohren bezogen auf Ø 10 mm),
/// Fräsen fz, z und ae; nicht benötigte Spalten bleiben leer.
/// </summary>
/// <param name="VcMMin">Schnittgeschwindigkeit vc in m/min.</param>
/// <param name="FMmU">Vorschub f in mm/U (Bohren, Senken, Reiben: bei Ø 10 mm, skaliert mit √(d/10)).</param>
/// <param name="ApMm">Schnitttiefe ap in mm (Gewindedrehen: Zustellung je Schnitt; Schaftfräser: bei Ø 12 mm).</param>
/// <param name="FzMm">Vorschub je Zahn fz in mm (Fräsen; Schaftfräser: bei Ø 12 mm, Faktor je Fräserklasse).</param>
/// <param name="Zaehne">Zähnezahl z des Standardwerkzeugs (Fräsen).</param>
/// <param name="AeProzent">Arbeitseingriff ae in % des Werkzeug-Ø (Fräsen).</param>
/// <param name="Herkunft">"Richtwert" (allgemeiner Startwert) oder "Firma" (eigener Wert).</param>
public sealed record Schnittwert(
    string Werkstoffgruppe,
    string Bearbeitung,
    string Schneidstoff,
    decimal VcMMin,
    decimal? FMmU,
    decimal? ApMm,
    decimal? FzMm = null,
    int? Zaehne = null,
    decimal? AeProzent = null,
    string Herkunft = Schnittwerte.HerkunftRichtwert,
    string? Hinweis = null);

/// <summary>Liefert Schnittwerte zu Werkstoffgruppe, Bearbeitung und Schneidstoff.</summary>
public interface ISchnittwertquelle
{
    Schnittwert? Finde(string werkstoffgruppe, string bearbeitung, string schneidstoff);
}

/// <summary>Tabelle aus Zeilen; eigene Zeilen (Mandant) überdecken die Richtwerte.</summary>
public sealed class Schnittwerttabelle : ISchnittwertquelle
{
    private readonly Dictionary<(string, string, string), Schnittwert> _zeilen;

    public Schnittwerttabelle(IEnumerable<Schnittwert> zeilen, ISchnittwertquelle? rueckfall = null)
    {
        ArgumentNullException.ThrowIfNull(zeilen);
        _zeilen = zeilen.ToDictionary(z => Schluessel(z.Werkstoffgruppe, z.Bearbeitung, z.Schneidstoff));
        Rueckfall = rueckfall;
    }

    private ISchnittwertquelle? Rueckfall { get; }

    public Schnittwert? Finde(string werkstoffgruppe, string bearbeitung, string schneidstoff) =>
        _zeilen.TryGetValue(Schluessel(werkstoffgruppe, bearbeitung, schneidstoff), out var z) ? z : Rueckfall?.Finde(werkstoffgruppe, bearbeitung, schneidstoff);

    private static (string, string, string) Schluessel(string wg, string b, string s) =>
        (wg.ToUpperInvariant(), b.ToLowerInvariant(), s.ToUpperInvariant());
}

/// <summary>
/// Stammlisten und allgemeine Richtwerte der Zerspanung. Die Richtwerte sind Startwerte aus üblichen
/// Herstellerempfehlungen (Hartmetall beschichtet bzw. HSS/HSS-E) und werden firmenspezifisch angepasst.
/// </summary>
public static class Schnittwerte
{
    public const string HerkunftRichtwert = "Richtwert";
    public const string HerkunftFirma = "Firma";
    public const string RichtwertHinweis = "Richtwert, firmenspezifisch anpassen";

    /// <summary>
    /// Werkstoffgruppen: ISO 513 mit P und N feiner aufgeteilt (Zerspanbarkeit unterscheidet sich innerhalb der Hauptgruppe
    /// deutlich), dazu Kunststoffe. Bezugswert der Richtwerte ist P2 (C45); die übrigen Gruppen leiten sich über Faktoren ab.
    /// </summary>
    public static IReadOnlyList<Werkstoffgruppe> Werkstoffgruppen { get; } =
    [
        new("P1", "Automaten- und Baustahl", 1800m, "11SMnPb30, S235JR, S355J2"),
        new("P2", "C-Stahl, Einsatzstahl", 2100m, "C45, C35, 16MnCr5"),
        new("P3", "Legierter Stahl, vergütet", 2400m, "42CrMo4, 34CrNiMo6, 30CrNiMo8"),
        new("P4", "Werkzeugstahl", 2600m, "1.2312, 1.2379, 1.2842 (geglüht)"),
        new("M", "Rostfreier Stahl", 2500m, "1.4301, 1.4571"),
        new("K", "Gusseisen", 1200m, "EN-GJL-250, EN-GJS-400"),
        new("N1", "Aluminium-Knetlegierung", 800m, "AlMgSi1, AlMg4,5Mn, AlZnMgCu1,5"),
        new("N2", "Aluminium-Guss", 900m, "AlSi10Mg, AlSi7Mg, AlSi9Cu3"),
        new("N3", "Kupfer, Messing, Bronze", 1000m, "CuZn39Pb3, Cu-ETP, CuSn8"),
        new("S", "Warmfeste Legierungen, Titan", 2900m, "Inconel 718, Ti6Al4V"),
        new("H", "Gehärteter Stahl", 3800m, "gehärtet 45–65 HRC"),
        // Kunststoffe (keine ISO-513-Gruppe): vorsichtige Richtwerte – Wärme und Spanbildung begrenzen, nicht die Leistung.
        new("KW", "Kunststoff weich (thermoplastisch)", 150m, "PE, PE-HD, PP"),
        new("KT", "Kunststoff technisch", 300m, "PA, POM, PET"),
    ];

    /// <summary>Frühere Hauptgruppen und ihre Nachfolger (Migration und verständliche Meldung).</summary>
    public static IReadOnlyDictionary<string, string> Abgeloest { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["P"] = "P2",
        ["N"] = "N1",
    };

    public static IReadOnlyList<string> Schneidstoffe { get; } = ["HM", "HSS"];

    public static IReadOnlyList<Bearbeitung> Bearbeitungen { get; } =
    [
        new("schruppen", "Drehen Schruppen", "Drehen"),
        new("schlichten", "Drehen Schlichten", "Drehen"),
        new("einstechen", "Einstechen", "Drehen"),
        new("abstechen", "Abstechen", "Drehen"),
        new("gewindedrehen", "Gewindedrehen", "Drehen"),
        new("bohren", "Bohren", "Bohren/Gewinde"),
        new("senken", "Senken", "Bohren/Gewinde"),
        new("reiben", "Reiben", "Bohren/Gewinde"),
        new("gewindebohren", "Gewindebohren", "Bohren/Gewinde"),
        new("gewindeformen", "Gewindeformen", "Bohren/Gewinde"),
        new("planfraesen", "Planfräsen", "Fräsen"),
        new("umfangsfraesen", "Umfangs-/Konturfräsen", "Fräsen"),
        new("nutfraesen", "Nutfräsen", "Fräsen"),
        new("fraesen-schlichten", "Fräsen Schlichten", "Fräsen"),
    ];

    public static Werkstoffgruppe? Gruppe(string kennung) =>
        Werkstoffgruppen.FirstOrDefault(g => string.Equals(g.Kennung, kennung, StringComparison.OrdinalIgnoreCase));

    public static Bearbeitung? FindeBearbeitung(string kennung) =>
        Bearbeitungen.FirstOrDefault(b => string.Equals(b.Kennung, kennung, StringComparison.OrdinalIgnoreCase));

    /// <summary>Basis P2 (C45): vc HM, vc HSS, f bzw. fz HM, HSS, ap HM, HSS, z HM, HSS, ae %.</summary>
    private static readonly Dictionary<string, (decimal VcHm, decimal VcHss, decimal? FHm, decimal? FHss, decimal? ApHm, decimal? ApHss, int? ZHm, int? ZHss, decimal? Ae)> Basis = new()
    {
        ["schruppen"] = (200m, 40m, 0.30m, 0.25m, 2.5m, 1.5m, null, null, null),
        ["schlichten"] = (260m, 50m, 0.12m, 0.10m, 0.5m, 0.3m, null, null, null),
        ["einstechen"] = (120m, 30m, 0.08m, 0.05m, null, null, null, null, null),
        ["abstechen"] = (110m, 25m, 0.06m, 0.04m, null, null, null, null, null),
        ["gewindedrehen"] = (120m, 25m, null, null, 0.12m, 0.08m, null, null, null),
        ["bohren"] = (80m, 25m, 0.20m, 0.15m, null, null, null, null, null),
        ["senken"] = (60m, 18m, 0.10m, 0.08m, null, null, null, null, null),
        ["reiben"] = (15m, 8m, 0.20m, 0.15m, null, null, null, null, null),
        ["gewindebohren"] = (25m, 12m, null, null, null, null, null, null, null),
        ["gewindeformen"] = (40m, 20m, null, null, null, null, null, null, null),
        ["planfraesen"] = (220m, 35m, 0.15m, 0.10m, 2.0m, 1.5m, 5, 10, 75m),
        ["umfangsfraesen"] = (160m, 30m, 0.06m, 0.04m, 8.0m, 5.0m, 4, 3, 30m),
        ["nutfraesen"] = (140m, 25m, 0.04m, 0.03m, 4.0m, 2.0m, 3, 2, 100m),
        ["fraesen-schlichten"] = (180m, 35m, 0.05m, 0.035m, null, null, 4, 4, null),
    };

    /// <summary>
    /// Faktoren je Werkstoffgruppe auf vc, f/fz und ap (P2 = 1). Vorsichtig gewählt: P3/P4 haben höhere Festigkeit
    /// bzw. Karbide (vc und f niedriger), N2 (Si-haltiger Guss) verschleißt stärker als Knetlegierung, N3 läuft langsamer als Alu.
    /// </summary>
    private static readonly Dictionary<string, (decimal Vc, decimal F, decimal Ap)> Faktor = new()
    {
        ["P1"] = (1.15m, 1.0m, 1.0m),
        ["P2"] = (1.0m, 1.0m, 1.0m),
        ["P3"] = (0.75m, 0.9m, 0.8m),
        ["P4"] = (0.6m, 0.8m, 0.7m),
        ["M"] = (0.7m, 0.9m, 0.8m),
        ["K"] = (1.0m, 1.1m, 1.0m),
        ["N1"] = (3.0m, 1.2m, 1.5m),
        ["N2"] = (2.0m, 1.1m, 1.2m),
        ["N3"] = (1.5m, 1.0m, 1.2m),
        ["S"] = (0.25m, 0.7m, 0.5m),
        ["H"] = (0.4m, 0.5m, 0.2m),
        ["KW"] = (1.5m, 0.8m, 1.2m),
        ["KT"] = (1.25m, 0.8m, 1.2m),
    };

    /// <summary>
    /// Fräsen von Aluminium und Kunststoff: Aus Stahl abgeleitete Zahnvorschübe wären viel zu klein (Kunststoff schmiert und schmilzt,
    /// statt Späne zu bilden). Deshalb eigene Faktoren und höchstens so viele Zähne am Schaftfräser, dass die Spankammer groß genug
    /// bleibt. Nur Fräsen; Drehen und Bohren behalten <see cref="Faktor"/>.
    /// </summary>
    private static readonly Dictionary<string, (decimal Vc, decimal Fz, decimal Ap, int MaxZaehne)> Fraesfaktor = new()
    {
        ["N1"] = (3.0m, 1.5m, 1.5m, 3),
        ["N2"] = (2.0m, 1.3m, 1.2m, 3),
        ["KW"] = (2.5m, 2.5m, 1.5m, 2),
        ["KT"] = (2.0m, 2.0m, 1.5m, 2),
    };

    private static readonly Lazy<IReadOnlyList<Schnittwert>> RichtwertListe = new(ErzeugeRichtwerte);

    /// <summary>Alle Richtwerte: 13 Werkstoffgruppen × 14 Bearbeitungen × 2 Schneidstoffe.</summary>
    public static IReadOnlyList<Schnittwert> Richtwerte => RichtwertListe.Value;

    /// <summary>Richtwerte als Quelle (Rückfall, wenn der Mandant keine eigene Zeile hat).</summary>
    public static ISchnittwertquelle Richtwertquelle { get; } = new Schnittwerttabelle(RichtwertListe.Value);

    private static List<Schnittwert> ErzeugeRichtwerte()
    {
        var liste = new List<Schnittwert>();
        foreach (var g in Werkstoffgruppen)
        {
            foreach (var b in Bearbeitungen)
            {
                var k = Faktor[g.Kennung];
                var maxZaehne = int.MaxValue;
                if (b.Technologie == "Fräsen" && Fraesfaktor.TryGetValue(g.Kennung, out var eigen))
                {
                    k = (eigen.Vc, eigen.Fz, eigen.Ap);
                    maxZaehne = b.Kennung == "planfraesen" ? int.MaxValue : eigen.MaxZaehne;
                }
                var w = Basis[b.Kennung];
                foreach (var s in Schneidstoffe)
                {
                    var hm = s == "HM";
                    var vc = Vc((hm ? w.VcHm : w.VcHss) * k.Vc);
                    var f = Mal(hm ? w.FHm : w.FHss, k.F, 3);
                    var ap = Mal(hm ? w.ApHm : w.ApHss, k.Ap, 2);
                    var fraesen = b.Technologie == "Fräsen";
                    liste.Add(new Schnittwert(
                        g.Kennung, b.Kennung, s, vc,
                        FMmU: fraesen ? null : f,
                        ApMm: ap,
                        FzMm: fraesen ? f : null,
                        Zaehne: (hm ? w.ZHm : w.ZHss) is { } z ? Math.Min(z, maxZaehne) : null,
                        AeProzent: w.Ae,
                        Herkunft: HerkunftRichtwert,
                        Hinweis: RichtwertHinweis));
                }
            }
        }
        return liste;
    }

    /// <summary>vc ab 20 m/min auf 5 gerundet, darunter auf ganze m/min (mindestens 1).</summary>
    private static decimal Vc(decimal vc) =>
        vc >= 20m ? Math.Round(vc / 5m, MidpointRounding.AwayFromZero) * 5m : Math.Max(1m, Math.Round(vc, MidpointRounding.AwayFromZero));

    private static decimal? Mal(decimal? wert, decimal faktor, int stellen) =>
        wert is { } w ? Math.Round(w * faktor, stellen, MidpointRounding.AwayFromZero) : null;
}
