using System.Globalization;
using TwErp.Kernel.Mengen;

namespace TwErp.Material.Domain;

/// <summary>Halbzeugform mit festen Maßfeldern (Konzept Kern-Datenmodell 3.2); Code, keine Tabelle.</summary>
public enum Halbzeugform
{
    StangeRund,
    StangeSechskant,
    StangeVierkant,
    Flach,
    Rohr,
    RohrRechteck,
    Profil,
    Blech,
    Platte,
    Granulat,
    Pulver,
    Teil,
}

/// <summary>Maße in mm; Bedeutung je Form (<see cref="Halbzeuggeometrie.Formen"/>).</summary>
public sealed record Masse(decimal? Mass1 = null, decimal? Mass2 = null, decimal? Mass3 = null, decimal? Laenge = null, decimal? Breite = null);

/// <summary>Ein Maßfeld der Form für die Oberfläche (<paramref name="Feld"/> = JSON-Name).</summary>
public sealed record Massfeld(string Feld, string Bezeichnung, bool Pflicht);

/// <summary>Beschreibung einer Form: Maßfelder, übliche Basiseinheit, Formel.</summary>
public sealed record Formbeschreibung(Halbzeugform Form, string Bezeichnung, IReadOnlyList<Massfeld> Felder, string Basiseinheit, string Formel);

/// <summary>Masse je Bezugseinheit (kg je m, m² oder Stk) mit Rechenweg zum Nachvollziehen.</summary>
public sealed record Bezugsmasse(string Einheit, decimal KgJeEinheit, string Rechenweg);

/// <summary>
/// Längen-, Flächen- und Stückgewicht aus Form, Maßen (mm) und Dichte (g/cm³): <c>kg/m = A × ρ ÷ 1 000</c>,
/// <c>kg/m² = d × ρ</c>, <c>kg/Stk = L × B × d × ρ ÷ 10⁶</c>. Rein, ohne double; Ergebnisse auf 9 Nachkommastellen
/// (Spalte <c>numeric(18,9)</c>).
/// </summary>
public static class Halbzeuggeometrie
{
    public const decimal Pi = 3.1415926535897932384626433833m;

    /// <summary>√3 / 2 für den Sechskant-Querschnitt.</summary>
    public const decimal HalbeWurzelDrei = 0.8660254037844386467637231708m;

    public const int Stellen = 9;

    public const decimal MassMax = 999_999_999m;

    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    private static Massfeld F(string feld, string bezeichnung, bool pflicht = true) => new(feld, bezeichnung, pflicht);

    public static IReadOnlyList<Formbeschreibung> Formen { get; } =
    [
        new(Halbzeugform.StangeRund, "Rundstange", [F("mass1", "Durchmesser Ø"), F("laenge", "Stangenlänge", false)], "KG", "A = π/4 · Ø²; kg/m = A · ρ ÷ 1 000"),
        new(Halbzeugform.StangeSechskant, "Sechskantstange", [F("mass1", "Schlüsselweite SW"), F("laenge", "Stangenlänge", false)], "KG", "A = √3/2 · SW²; kg/m = A · ρ ÷ 1 000"),
        new(Halbzeugform.StangeVierkant, "Vierkantstange", [F("mass1", "Breite B"), F("mass2", "Höhe H (leer = quadratisch)", false), F("laenge", "Stangenlänge", false)], "KG", "A = B · H; kg/m = A · ρ ÷ 1 000"),
        new(Halbzeugform.Flach, "Flachstange", [F("mass1", "Breite B"), F("mass2", "Dicke H"), F("laenge", "Stangenlänge", false)], "KG", "A = B · H; kg/m = A · ρ ÷ 1 000"),
        new(Halbzeugform.Rohr, "Rundrohr", [F("mass1", "Außendurchmesser Ø"), F("mass2", "Wanddicke s"), F("laenge", "Rohrlänge", false)], "KG", "A = π · (Ø − s) · s; kg/m = A · ρ ÷ 1 000"),
        new(Halbzeugform.RohrRechteck, "Rechteckrohr", [F("mass1", "Breite B"), F("mass2", "Höhe H"), F("mass3", "Wanddicke s"), F("laenge", "Rohrlänge", false)], "KG", "A = 2 · s · (B + H − 2s), ohne Eckradien; kg/m = A · ρ ÷ 1 000"),
        new(Halbzeugform.Profil, "Profil", [F("laenge", "Stangenlänge", false)], "KG", "kg/m aus der Normtabelle von Hand als Umrechnung m eintragen"),
        new(Halbzeugform.Blech, "Blech", [F("mass1", "Dicke d"), F("laenge", "Tafellänge L", false), F("breite", "Tafelbreite B", false)], "KG", "kg/m² = d · ρ; mit Tafel kg/Stk = L · B · d · ρ ÷ 10⁶"),
        new(Halbzeugform.Platte, "Platte", [F("mass1", "Dicke d"), F("laenge", "Formatlänge L", false), F("breite", "Formatbreite B", false)], "KG", "kg/m² = d · ρ; mit Format kg/Stk = L · B · d · ρ ÷ 10⁶"),
        new(Halbzeugform.Granulat, "Granulat", [], "KG", "Sack oder l (Schüttdichte) von Hand eintragen"),
        new(Halbzeugform.Pulver, "Pulver", [], "KG", "Sack oder l (Schüttdichte) von Hand eintragen"),
        new(Halbzeugform.Teil, "Teil", [], "STK", "Stückgewicht von Hand als Umrechnung kg eintragen"),
    ];

    public static Formbeschreibung Beschreibung(Halbzeugform form) => Formen.First(f => f.Form == form);

    /// <summary>Querschnitt in mm² für Stangen und Rohre (Vierkant ohne H: quadratisch), sonst null.</summary>
    public static decimal? Querschnitt(Halbzeugform form, Masse m)
    {
        ArgumentNullException.ThrowIfNull(m);
        return form switch
        {
            Halbzeugform.StangeRund when m.Mass1 is { } d => Pi / 4m * d * d,
            Halbzeugform.StangeSechskant when m.Mass1 is { } sw => HalbeWurzelDrei * sw * sw,
            Halbzeugform.StangeVierkant when m.Mass1 is { } b => b * (m.Mass2 ?? b),
            Halbzeugform.Flach when m is { Mass1: { } b, Mass2: { } h } => b * h,
            Halbzeugform.Rohr when m is { Mass1: { } d, Mass2: { } s } => Pi * (d - s) * s,
            Halbzeugform.RohrRechteck when m is { Mass1: { } b, Mass2: { } h, Mass3: { } s } => 2m * s * (b + h - 2m * s),
            _ => null,
        };
    }

    public static decimal KgJeMeter(decimal querschnittMm2, decimal dichte) => querschnittMm2 * dichte / 1_000m;

    public static decimal KgJeQuadratmeter(decimal dickeMm, decimal dichte) => dickeMm * dichte;

    public static decimal KgJeStueck(decimal laengeMm, decimal breiteMm, decimal dickeMm, decimal dichte) => laengeMm * breiteMm * dickeMm * dichte / 1_000_000m;

    /// <summary>Nur die Felder der Form bleiben stehen (andere werden null), damit gespeicherte Maße eindeutig sind.</summary>
    public static Masse Normieren(Halbzeugform form, Masse m)
    {
        ArgumentNullException.ThrowIfNull(m);
        var felder = Beschreibung(form).Felder.Select(f => f.Feld).ToHashSet();
        return new Masse(
            felder.Contains("mass1") ? m.Mass1 : null,
            felder.Contains("mass2") ? m.Mass2 : null,
            felder.Contains("mass3") ? m.Mass3 : null,
            felder.Contains("laenge") ? m.Laenge : null,
            felder.Contains("breite") ? m.Breite : null);
    }

    /// <summary>Feldfehler der Maße (JSON-Feldname → Meldung).</summary>
    public static Dictionary<string, string> Pruefe(Halbzeugform form, Masse m)
    {
        ArgumentNullException.ThrowIfNull(m);
        var fehler = new Dictionary<string, string>();
        var werte = new Dictionary<string, decimal?> { ["mass1"] = m.Mass1, ["mass2"] = m.Mass2, ["mass3"] = m.Mass3, ["laenge"] = m.Laenge, ["breite"] = m.Breite };
        foreach (var f in Beschreibung(form).Felder)
        {
            var w = werte[f.Feld];
            if (w is null)
            {
                if (f.Pflicht)
                {
                    fehler[f.Feld] = $"{f.Bezeichnung} fehlt (mm).";
                }
            }
            else if (w <= 0 || w > MassMax)
            {
                fehler[f.Feld] = $"{f.Bezeichnung} muss größer als 0 mm sein.";
            }
        }
        if (fehler.Count > 0)
        {
            return fehler;
        }
        if (form == Halbzeugform.Rohr && m.Mass2 > m.Mass1 / 2m)
        {
            fehler["mass2"] = "Die Wanddicke darf höchstens den halben Außendurchmesser betragen.";
        }
        if (form == Halbzeugform.RohrRechteck && 2m * m.Mass3 > Math.Min(m.Mass1!.Value, m.Mass2!.Value))
        {
            fehler["mass3"] = "Die Wanddicke darf höchstens die halbe Breite bzw. Höhe betragen.";
        }
        if (form is Halbzeugform.Blech or Halbzeugform.Platte && (m.Laenge is null) != (m.Breite is null))
        {
            fehler[m.Laenge is null ? "laenge" : "breite"] = "Format nur mit Länge und Breite (oder beides leer).";
        }
        return fehler;
    }

    /// <summary>Masse je m, m² und Stück, soweit die Form sie hergibt (ρ &gt; 0, Maße gültig); sonst leer.</summary>
    public static IReadOnlyList<Bezugsmasse> Bezugsmassen(Halbzeugform form, Masse m, decimal dichte)
    {
        ArgumentNullException.ThrowIfNull(m);
        if (dichte <= 0 || Pruefe(form, m).Count > 0)
        {
            return [];
        }
        var ergebnis = new List<Bezugsmasse>();
        var rho = Z(dichte, 4);
        if (Querschnitt(form, m) is { } a)
        {
            var kgm = Math.Round(KgJeMeter(a, dichte), Stellen);
            ergebnis.Add(new("M", kgm, $"A = {QuerschnittWeg(form, m)} = {Z(a, 3)} mm²; kg/m = {Z(a, 3)} · {rho} ÷ 1 000 = {Z(kgm, 4)} kg/m"));
            if (m.Laenge is { } l)
            {
                var kgs = Math.Round(KgJeMeter(a, dichte) * l / 1_000m, Stellen);
                ergebnis.Add(new("STK", kgs, $"Stange {Z(l, 0)} mm: {Z(kgm, 4)} kg/m · {Z(l / 1_000m, 3)} m = {Z(kgs, 3)} kg/Stk"));
            }
        }
        if (form is Halbzeugform.Blech or Halbzeugform.Platte && m.Mass1 is { } d)
        {
            var kgm2 = Math.Round(KgJeQuadratmeter(d, dichte), Stellen);
            ergebnis.Add(new("M2", kgm2, $"kg/m² = {Z(d, 3)} mm · {rho} = {Z(kgm2, 4)} kg/m²"));
            if (m is { Laenge: { } l, Breite: { } b })
            {
                var kgs = Math.Round(KgJeStueck(l, b, d, dichte), Stellen);
                var flaeche = l * b / 1_000_000m;
                ergebnis.Add(new("STK", kgs, $"{(form == Halbzeugform.Blech ? "Tafel" : "Platte")} {Z(l, 0)} × {Z(b, 0)} mm = {Z(flaeche, 4)} m²; kg/Stk = {Z(l, 0)} · {Z(b, 0)} · {Z(d, 3)} · {rho} ÷ 10⁶ = {Z(kgs, 4)} kg"));
            }
        }
        return ergebnis;
    }

    /// <summary>
    /// Berechnete Brücken zur <paramref name="basiseinheit"/>: je Bezugsmasse und für kg eine Brücke
    /// <c>kg_je_Basis Einheit = kg_je_Einheit Basis</c>, außer für die Dimension der Basis. Leer, wenn die Form nichts hergibt.
    /// </summary>
    public static Ergebnis<IReadOnlyList<Bruecke>> Bruecken(Halbzeugform form, Masse m, decimal dichte, string basiseinheit)
    {
        var basis = Einheiten.Finde(basiseinheit);
        if (basis is null)
        {
            return Ergebnis.Schlecht<IReadOnlyList<Bruecke>>($"Die Basiseinheit „{basiseinheit}“ ist keine feste Einheit.");
        }
        var bezug = Bezugsmassen(form, m, dichte);
        if (bezug.Count == 0)
        {
            return Ergebnis.Gut<IReadOnlyList<Bruecke>>([]);
        }
        var alle = bezug.Prepend(new Bezugsmasse("KG", 1m, "")).ToList();
        decimal? kgJeBasis = basis.Dimension == Dimension.Masse
            ? basis.Faktor / 1_000m
            : alle.FirstOrDefault(e => Einheiten.Finde(e.Einheit)!.Dimension == basis.Dimension) is { } gleich
                ? gleich.KgJeEinheit * basis.Faktor / Einheiten.Finde(gleich.Einheit)!.Faktor
                : null;
        if (kgJeBasis is not { } kb)
        {
            return Ergebnis.Schlecht<IReadOnlyList<Bruecke>>(
                $"Aus der Form {Beschreibung(form).Bezeichnung} lässt sich keine Umrechnung zur Basiseinheit {basis.Anzeige} berechnen (z. B. Format fehlt). Basiseinheit kg wählen oder die Umrechnung von Hand eintragen.");
        }
        return Ergebnis.Gut<IReadOnlyList<Bruecke>>([.. alle
            .Where(e => Einheiten.Finde(e.Einheit)!.Dimension != basis.Dimension)
            .Select(e => new Bruecke(e.Einheit, Math.Round(kb, Stellen), e.KgJeEinheit))]);
    }

    private static string QuerschnittWeg(Halbzeugform form, Masse m) => form switch
    {
        Halbzeugform.StangeRund => $"π/4 · {Z(m.Mass1!.Value, 3)}²",
        Halbzeugform.StangeSechskant => $"√3/2 · {Z(m.Mass1!.Value, 3)}²",
        Halbzeugform.StangeVierkant or Halbzeugform.Flach => $"{Z(m.Mass1!.Value, 3)} · {Z(m.Mass2 ?? m.Mass1!.Value, 3)}",
        Halbzeugform.Rohr => $"π · ({Z(m.Mass1!.Value, 3)} − {Z(m.Mass2!.Value, 3)}) · {Z(m.Mass2!.Value, 3)}",
        _ => $"2 · {Z(m.Mass3!.Value, 3)} · ({Z(m.Mass1!.Value, 3)} + {Z(m.Mass2!.Value, 3)} − 2 · {Z(m.Mass3!.Value, 3)})",
    };

    /// <summary>Zahl deutsch mit höchstens <paramref name="stellen"/> Nachkommastellen (ohne Nullen am Ende).</summary>
    public static string Z(decimal wert, int stellen) =>
        Math.Round(wert, stellen, MidpointRounding.AwayFromZero).ToString("#,##0." + new string('#', Math.Max(stellen, 1)), De).TrimEnd(',');
}
