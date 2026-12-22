namespace TwErp.Kalkulation.Domain.Detail;

/// <summary>Schnittwerte einer Fräsbearbeitung für ein Werkzeug mit Durchmesser <paramref name="D"/>.</summary>
/// <param name="Vc">Schnittgeschwindigkeit in m/min.</param>
/// <param name="Fz">Vorschub je Zahn in mm.</param>
/// <param name="Z">Zähnezahl.</param>
/// <param name="Ap">Zustellung in mm; 0, wenn die Bearbeitung keine hat (Schlichten: Tiefe je Umlauf nach <see cref="Elementrechnung.Schlichtlagen"/>).</param>
/// <param name="Ae">Arbeitseingriff in mm; 0, wenn ihn das Aufmaß bestimmt (Schlichten).</param>
public sealed record Fraesdaten(decimal D, decimal Vc, decimal Fz, int Z, decimal Ap, decimal Ae);

/// <summary>Rechenschritte des Fräsens: Werte je Fräserklasse, Vorschub mit den Grenzen der Maschine, Bahn- und Eintauchzeit.</summary>
public sealed partial class Elementrechnung
{
    /// <summary>Wirkungsgrad zwischen Antrieb und Schneide für die Leistungsprüfung beim Fräsen.</summary>
    public const decimal Wirkungsgrad = 0.8m;

    /// <summary>Eintauchen auf einer Rampe mit 3°: Weg je mm Zustellung = 1 / tan 3°.</summary>
    public const decimal Rampenweg = 19.081m;

    /// <summary>Schlichten einer Wand je Umlauf höchstens so tief (Vielfaches des Fräser-Ø, Schneidenlänge).</summary>
    public const decimal Schlichttiefe = 1.5m;

    /// <summary>Ab dieser Tiefe (Vielfaches des Fräser-Ø) wird das Werkzeug lang und schwingt.</summary>
    public const decimal MaxFraestiefe = 4m;

    /// <summary>Eingabe, sonst Maß aus dem Kopf; fehlt beides, Fehler.</summary>
    /// <param name="woher">„Rohteil“ oder „Fertigteil“ für Rechenweg und Meldung.</param>
    public decimal WertOderKopf(string name, string woher, string kopffeld)
    {
        if (Optional(name) is { } w)
        {
            return w;
        }
        if (Kopf.Wert(kopffeld) is { } mass)
        {
            Schritt($"{Bez(name)} = {Z(mass)} mm ({woher})");
            return mass;
        }
        Fehler($"{Bez(name)} fehlt (oder {woher} im Kopf eintragen).", name);
        return 0m;
    }

    /// <summary>Eingabe, sonst Maß des Fertigteils, sonst des Rohteils.</summary>
    public decimal WertOderTeil(string name, string teilfeld, string rohteilfeld) =>
        Kopf.Wert(teilfeld) is null ? WertOderKopf(name, "Rohteil", rohteilfeld) : WertOderKopf(name, "Fertigteil", teilfeld);

    /// <summary>Kantenlänge eines Teils: Eingabe, sonst Umfang des Fertigteils, sonst des Rohteils. Bei mehreren Teilen je Zuschnitt sagt das Rohteil nichts über das Teil.</summary>
    public decimal LaengeOderUmfang(string name)
    {
        if (Optional(name) is { } w)
        {
            return w;
        }
        if (Kopf.Wert(Spannkopf.TeilL) is { } tl && Kopf.Wert(Spannkopf.TeilB) is { } tb)
        {
            Schritt($"{Bez(name)} = Umfang Fertigteil = 2 · ({Z(tl)} + {Z(tb)}) = {Z(2m * (tl + tb))} mm");
            return 2m * (tl + tb);
        }
        if (Spannkopf.Teilung(Kopf).TeileJeZuschnitt > 1)
        {
            Fehler($"{Bez(name)} fehlt: Bei mehreren Teilen je Zuschnitt die Länge für ein Teil oder das Fertigteil im Kopf eintragen.", name);
            return 0m;
        }
        if (Kopf.Wert(Spannkopf.RohteilL) is { } l && Kopf.Wert(Spannkopf.RohteilB) is { } b)
        {
            Schritt($"{Bez(name)} = Umfang Rohteil = 2 · ({Z(l)} + {Z(b)}) = {Z(2m * (l + b))} mm");
            return 2m * (l + b);
        }
        Fehler($"{Bez(name)} fehlt (oder Fertigteil L und B im Kopf eintragen).", name);
        return 0m;
    }

    /// <summary>
    /// vc, fz, z, ap und ae für einen Fräser: Tabelle (Werkstoffgruppe und Schneidstoff aus dem Kopf), bei Schaftfräsern fz und ap
    /// mal Faktor der Fräserklasse. Mit <paramref name="eingabeVorrang"/> ersetzen die Felder des Elements die fertigen Werte.
    /// </summary>
    public Fraesdaten Fraeswerte(string bearbeitung, decimal d, bool schaftfraeser = true, bool eingabeVorrang = true)
    {
        var name = Detail.Schnittwerte.FindeBearbeitung(bearbeitung)?.Bezeichnung ?? bearbeitung;
        decimal? Ein(string feld) => eingabeVorrang ? Optional(feld) : null;
        if (Werkstoffgruppe.Length == 0 || Schneidstoff.Length == 0)
        {
            Fehler($"{name}: erst Werkstoffgruppe und Schneidstoff im Kopf wählen.", KopfFehlt);
            return new Fraesdaten(d, 1m, 0.1m, 1, 1m, d);
        }
        if (Quelle.Finde(Werkstoffgruppe, bearbeitung, Schneidstoff) is not { FzMm: { } fzTabelle, Zaehne: { } zTabelle } t)
        {
            Fehler($"Keine Schnittwerte für {Werkstoffgruppe}/{Schneidstoff} {name} (vc, fz und z nötig): Tabelle pflegen (KA11).");
            return new Fraesdaten(d, 1m, 0.1m, 1, 1m, d);
        }
        var teile = new List<string> { $"vc = {Z(t.VcMMin)} m/min", $"fz = {Z(fzTabelle)} mm", $"z = {zTabelle}" };
        if (t.ApMm is { } apText)
        {
            teile.Add($"ap = {Z(apText)} mm");
        }
        if (t.AeProzent is { } aeText)
        {
            teile.Add($"ae = {Z(aeText)} % von Ø");
        }
        Schritt($"{name}: {string.Join(", ", teile)} (Tabelle {Werkstoffgruppe}/{Schneidstoff}, {t.Herkunft})");

        decimal faktorFz = 1m, faktorAp = 1m;
        if (schaftfraeser && (Ein("fz") is null || (t.ApMm is not null && Ein("ap") is null)))
        {
            var klasse = Fraeserklasse(d);
            faktorFz = Richtwert(Fraestechnologie.Fraeserklassen, "fz", klasse);
            faktorAp = Richtwert(Fraestechnologie.Fraeserklassen, "ap", klasse);
        }
        var fz = Ein("fz") ?? fzTabelle * faktorFz;
        var ap = Ein("ap") ?? (t.ApMm ?? 0m) * faktorAp;
        var ae = Ein("ae") ?? (t.AeProzent ?? 0m) / 100m * d;
        var w = new Fraesdaten(d, Ein("vc") ?? t.VcMMin, fz, (int)(Ein("z") ?? zTabelle), ap, ae);
        var eingaben = Fraesfelder.Where(f => Ein(f) is not null).ToList();
        Schritt($"Fräser Ø {Z(d)}: vc = {Z(w.Vc)} m/min, fz = {Z(w.Fz, 4)} mm, z = {w.Z}{(ap > 0m ? $", ap = {Z(ap)} mm" : "")}{(ae > 0m ? $", ae = {Z(ae)} mm" : "")}{(eingaben.Count > 0 ? $" (Eingabe: {string.Join(", ", eingaben)})" : "")}");
        if (bearbeitung != "fraesen-schlichten" && (ap <= 0m || ae <= 0m))
        {
            Fehler($"{name}: ap oder ae fehlt in der Tabelle {Werkstoffgruppe}/{Schneidstoff} – am Element eintragen oder Tabelle pflegen (KA11).", ap <= 0m ? "ap" : "ae");
        }
        if (ae > d)
        {
            Fehler($"ae {Z(ae)} mm ist größer als der Fräser-Ø {Z(d)} mm.", "ae");
        }
        return w;
    }

    /// <summary>Klasse der Tabelle „Fräserklassen“ zum Durchmesser.</summary>
    public static string Fraeserklasse(decimal d) => d switch
    {
        <= 3m => "bis 3 mm",
        <= 4m => "bis 4 mm",
        <= 6m => "bis 6 mm",
        <= 8m => "bis 8 mm",
        <= 10m => "bis 10 mm",
        <= 12m => "bis 12 mm",
        <= 16m => "bis 16 mm",
        <= 20m => "bis 20 mm",
        _ => "über 20 mm",
    };

    /// <summary>Größter üblicher Schaftfräser bis zum angegebenen Maß; null, wenn selbst der kleinste zu groß ist.</summary>
    public static decimal? Normfraeser(decimal hoechstens) =>
        Normreihe.FirstOrDefault(d => d <= hoechstens);

    private static readonly string[] Fraesfelder = ["vc", "fz", "z", "ap", "ae"];

    private static readonly decimal?[] Normreihe = [20m, 16m, 12m, 10m, 8m, 6m, 5m, 4m, 3m];

    /// <summary>
    /// Vorschubgeschwindigkeit vf = fz · z · n in mm/min, begrenzt durch n max, größten Vorschub und Antriebsleistung der Maschine:
    /// Q = ae · ap · vf / 1000 (cm³/min), P = Q · kc / (60 000 · η). Reicht die Leistung nicht, sinkt vf im selben Verhältnis.
    /// </summary>
    public decimal Vorschubgeschwindigkeit(Fraesdaten w, decimal ap, decimal ae)
    {
        ArgumentNullException.ThrowIfNull(w);
        var n = Drehzahl(w.Vc, w.D);
        var vf = w.Fz * w.Z * n;
        Schritt($"vf = fz · z · n = {Z(w.Fz, 4)} · {w.Z} · {N(n)} = {N(vf)} mm/min");
        if (vf <= 0m)
        {
            Fehler("fz muss größer 0 sein.", "fz");
            return 1m;
        }
        if (Maschine.VorschubMaxMmMin is { } max && vf > max)
        {
            Schritt($"vf begrenzt auf {N(max)} mm/min ({Maschine.Herkunft})");
            Warnung($"Vorschub {N(vf)} mm/min über dem größten Vorschub {N(max)} mm/min: gerechnet mit {N(max)} mm/min.", "fz");
            vf = max;
        }
        if (Detail.Schnittwerte.Gruppe(Werkstoffgruppe) is { } g)
        {
            var q = ae * ap * vf / 1000m;
            var p = q * g.KcNmm2 / (60_000m * Wirkungsgrad);
            Schritt($"Q = ae · ap · vf / 1000 = {Z(ae)} · {Z(ap)} · {N(vf)} / 1000 = {Z(q, 1)} cm³/min; P = Q · kc / (60 000 · η) = {Z(q, 1)} · {N(g.KcNmm2)} / (60.000 · {Z(Wirkungsgrad)}) = {Z(p, 2)} kW");
            if (Maschine.LeistungKw is { } pMax && p > pMax)
            {
                vf = vf * pMax / p;
                Schritt($"vf begrenzt durch die Antriebsleistung {Z(pMax, 1)} kW ({Maschine.Herkunft}) auf {N(vf)} mm/min");
                Warnung($"Schnittleistung {Z(p, 1)} kW über der Antriebsleistung {Z(pMax, 1)} kW: gerechnet mit vf {N(vf)} mm/min; oder kleineres ap wählen (etwa {Z(ap * pMax / p, 1)} mm).", "ap");
            }
        }
        return vf;
    }

    /// <summary>th = Weg · Schnitte / vf mit Rechenweg.</summary>
    public decimal Bahnzeit(decimal weg, int schnitte, decimal vf, string wegtext)
    {
        var th = weg * schnitte / vf;
        Schritt($"th = {wegtext} · Schnitte / vf = {Z(weg)} · {schnitte} / {N(vf)} = {Z(th, 3)} min");
        return th;
    }

    /// <summary>Eintauchen ins Volle je Zustellung auf einer 3°-Rampe mit halbem Vorschub.</summary>
    public decimal Eintauchzeit(decimal ap, int zustellungen, decimal vf)
    {
        var weg = ap * Rampenweg;
        var th = weg * zustellungen / (vf / 2m);
        Schritt($"Eintauchen: Rampe 3° = ap / tan 3° = {Z(ap)} · {Z(Rampenweg, 2)} = {Z(weg)} mm; {Z(weg)} · {zustellungen} / ({N(vf)} / 2) = {Z(th, 3)} min");
        return th;
    }

    /// <summary>Umläufe beim Schlichten einer Wand: ⌈Tiefe / (1,5 · Ø)⌉.</summary>
    public int Schlichtlagen(decimal tiefe, decimal d)
    {
        var i = (int)Math.Max(1m, Math.Ceiling(tiefe / (Schlichttiefe * d)));
        Schritt($"Umläufe Schlichten = ⌈Tiefe / (1,5 · Ø)⌉ = ⌈{Z(tiefe)} / {Z(Schlichttiefe * d)}⌉ = {i}");
        return i;
    }

    /// <summary>Hinweis bei großer Frästiefe im Verhältnis zum Ø.</summary>
    public void PruefeFraestiefe(decimal tiefe, decimal d)
    {
        if (tiefe > MaxFraestiefe * d)
        {
            Warnung($"Tiefe über 4 × Fräser-Ø ({Z(tiefe / d, 1)} × Ø): langes Werkzeug schwingt – größeren Fräser wählen oder vc und fz senken.", "tiefe");
        }
    }
}
