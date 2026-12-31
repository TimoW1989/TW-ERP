namespace TwErp.Kernel.Mengen;

/// <summary>Brücke der Artikelumrechnung: <paramref name="Zaehler"/> <paramref name="Einheit"/> = <paramref name="Nenner"/> Basiseinheit.</summary>
public sealed record Bruecke(string Einheit, decimal Zaehler, decimal Nenner);

/// <summary>
/// Umrechnung eines Artikels als Stern um die Basiseinheit: höchstens eine Brücke je fremder Dimension bzw. je
/// Zähleinheit, immer zur Basiseinheit. Widersprüchliche Ringe (Stk ↔ kg, kg ↔ m², Stk ↔ m²) sind so ausgeschlossen.
/// </summary>
public sealed record Artikelumrechnung(string Basiseinheit, IReadOnlyList<Bruecke> Bruecken)
{
    /// <summary>Nur die Basiseinheit, ohne Brücken.</summary>
    public static Artikelumrechnung Nur(string basiseinheit) => new(basiseinheit, []);
}

/// <summary>Fehler der Pflege einer Artikelumrechnung; <paramref name="Bruecke"/> ist der Index der Brücke oder null (Basiseinheit).</summary>
public sealed record Umrechnungsfehler(int? Bruecke, string Meldung);

/// <summary>Preis je Preismenge: 12,50 € je 100 STK (Preiseinheit aus BL 3).</summary>
public readonly record struct Preis(decimal Betrag, decimal Preismenge, string Einheit)
{
    /// <summary><c>Betrag × Menge (in Preiseinheit) ÷ Preismenge</c>, ungerundet; die Menge darf jede erreichbare Einheit haben.</summary>
    public Ergebnis<decimal> Je(Menge menge, Artikelumrechnung? umrechnung = null, string? artikel = null)
    {
        if (Preismenge <= 0)
        {
            return Ergebnis.Schlecht<decimal>("Die Preismenge muss größer als 0 sein.");
        }
        var weg = Umrechner.Plan(menge.Einheit, Einheit, umrechnung, artikel);
        if (!weg.Ok)
        {
            return Ergebnis.Schlecht<decimal>(weg.Fehler!);
        }
        // Umrechnung und Preis in einem Bruch: 11 Platten zu 10/7 kg sind 15,714… kg; mit dieser gerundeten Menge weitergerechnet würden aus 3,025 € 3,0249… € und damit ein Cent weniger.
        var (z, n) = weg.Wert;
        decimal[] zaehler = [.. z, Betrag];
        decimal[] nenner = [.. n, Preismenge];
        return Rechnen.Sicher(() => Rechnen.Bruch(menge.Wert, zaehler, nenner));
    }
}

/// <summary>
/// Umrechnung fest (gleiche Dimension) oder über die Artikelumrechnung. Weg: Quelle → (fest) → Brückeneinheit → Basis →
/// Brückeneinheit → (fest) → Ziel, als ein Bruch gerechnet (erst multiplizieren, dann teilen), daher ohne Rundungsdrift.
/// </summary>
public static class Umrechner
{
    public static Ergebnis<Menge> Umrechnen(Menge menge, string zielKennung, Artikelumrechnung? umrechnung = null, string? artikel = null)
    {
        var weg = Plan(menge.Einheit, zielKennung, umrechnung, artikel);
        if (!weg.Ok)
        {
            return Ergebnis.Schlecht<Menge>(weg.Fehler!);
        }
        var (z, n) = weg.Wert;
        return Rechnen.Sicher(() => new Menge(Rechnen.Bruch(menge.Wert, z, n), Normiert(zielKennung)));
    }

    /// <summary>
    /// Stationen des Weges zum Nachvollziehen (Quelle, Brückeneinheiten, Basis, Ziel; ohne Wiederholungen). Jede Station ist
    /// unabhängig aus der Quelle gerechnet, die letzte gleicht <see cref="Umrechnen"/>.
    /// </summary>
    public static Ergebnis<IReadOnlyList<Menge>> Weg(Menge menge, string zielKennung, Artikelumrechnung? umrechnung = null, string? artikel = null)
    {
        var quelle = Normiert(menge.Einheit);
        var ziel = Normiert(zielKennung);
        var ergebnis = Umrechnen(menge, ziel, umrechnung, artikel);
        if (!ergebnis.Ok)
        {
            return Ergebnis.Schlecht<IReadOnlyList<Menge>>(ergebnis.Fehler!);
        }
        var stationen = new List<string> { quelle };
        if (umrechnung is not null && !FestGleicheDimension(quelle, ziel))
        {
            var basis = Normiert(umrechnung.Basiseinheit);
            foreach (var s in new[] { Brueckeneinheit(quelle, umrechnung), basis, Brueckeneinheit(ziel, umrechnung) })
            {
                if (s is not null)
                {
                    stationen.Add(s);
                }
            }
        }
        stationen.Add(ziel);
        var weg = new List<Menge>();
        foreach (var s in stationen.Where((s, i) => i == 0 || !string.Equals(s, stationen[i - 1], StringComparison.OrdinalIgnoreCase)))
        {
            var m = s == ziel ? ergebnis.Wert : Umrechnen(menge, s, umrechnung, artikel).Wert;
            weg.Add(m);
        }
        return Ergebnis.Gut<IReadOnlyList<Menge>>(weg);
    }

    /// <summary>Prüft die Pflege: Basiseinheit fest, Brückeneinheiten bekannt, Zähler/Nenner &gt; 0, Stern (je Dimension bzw. Zähleinheit eine Brücke).</summary>
    public static IReadOnlyList<Umrechnungsfehler> Pruefe(Artikelumrechnung umrechnung, Func<string, bool> zaehleinheitBekannt)
    {
        ArgumentNullException.ThrowIfNull(umrechnung);
        ArgumentNullException.ThrowIfNull(zaehleinheitBekannt);
        var fehler = new List<Umrechnungsfehler>();
        var basis = Einheiten.Finde(umrechnung.Basiseinheit);
        if (basis is null)
        {
            fehler.Add(new(null, $"Die Basiseinheit „{umrechnung.Basiseinheit}“ muss eine feste Einheit sein (z. B. kg, Stk, m)."));
        }
        var belegt = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < umrechnung.Bruecken.Count; i++)
        {
            var b = umrechnung.Bruecken[i];
            var fest = Einheiten.Finde(b.Einheit);
            if (fest is null && !zaehleinheitBekannt(b.Einheit?.Trim() ?? ""))
            {
                fehler.Add(new(i, $"Die Einheit „{b.Einheit}“ gibt es nicht (weder fest noch als eigene Zähleinheit)."));
                continue;
            }
            if (b.Zaehler <= 0 || b.Nenner <= 0)
            {
                fehler.Add(new(i, $"Umrechnung {Einheiten.Anzeige(b.Einheit!)}: Zähler und Nenner müssen größer als 0 sein."));
            }
            if (basis is not null && fest is not null && fest.Dimension == basis.Dimension)
            {
                fehler.Add(new(i, $"{fest.Anzeige} hat dieselbe Dimension wie die Basiseinheit {basis.Anzeige}; diese Umrechnung ist fest und braucht keine Brücke."));
                continue;
            }
            var platz = fest is not null ? "dim:" + fest.Dimension : "zae:" + b.Einheit!.Trim();
            if (!belegt.TryAdd(platz, i))
            {
                fehler.Add(new(i, fest is not null
                    ? $"Für die Dimension {fest.Dimension} gibt es schon eine Umrechnung (je Dimension nur eine Brücke zur Basiseinheit)."
                    : $"Für {b.Einheit} gibt es schon eine Umrechnung."));
            }
        }
        return fehler;
    }

    private static string Normiert(string kennung) => Einheiten.Finde(kennung)?.Kennung ?? kennung.Trim().ToUpperInvariant();

    private static bool FestGleicheDimension(string a, string b) =>
        Einheiten.Finde(a) is { } x && Einheiten.Finde(b) is { } y && x.Dimension == y.Dimension;

    /// <summary>Brückeneinheit, über die <paramref name="kennung"/> die Basis erreicht (null: Basis selbst oder gleiche Dimension).</summary>
    private static string? Brueckeneinheit(string kennung, Artikelumrechnung u)
    {
        if (FestGleicheDimension(kennung, u.Basiseinheit) || string.Equals(kennung, u.Basiseinheit, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        return Finde(kennung, u) is { } b ? Normiert(b.Einheit) : null;
    }

    private static Bruecke? Finde(string kennung, Artikelumrechnung u)
    {
        var fest = Einheiten.Finde(kennung);
        return fest is not null
            ? u.Bruecken.FirstOrDefault(b => Einheiten.Finde(b.Einheit)?.Dimension == fest.Dimension)
            : u.Bruecken.FirstOrDefault(b => string.Equals(b.Einheit?.Trim(), kennung.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Gesamtbruch Quelle → Ziel (Zähler- und Nennerfaktoren).</summary>
    internal static Ergebnis<(List<decimal> Z, List<decimal> N)> Plan(string quelle, string ziel, Artikelumrechnung? u, string? artikel)
    {
        if (string.IsNullOrWhiteSpace(quelle) || string.IsNullOrWhiteSpace(ziel))
        {
            return Ergebnis.Schlecht<(List<decimal>, List<decimal>)>("Die Einheit fehlt.");
        }
        if (string.Equals(quelle.Trim(), ziel.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return Ergebnis.Gut<(List<decimal>, List<decimal>)>(([], []));
        }
        if (FestGleicheDimension(quelle, ziel))
        {
            return Ergebnis.Gut<(List<decimal>, List<decimal>)>(([Einheiten.Finde(quelle)!.Faktor], [Einheiten.Finde(ziel)!.Faktor]));
        }
        if (u is null)
        {
            return Ergebnis.Schlecht<(List<decimal>, List<decimal>)>(
                $"{Einheiten.Anzeige(quelle)} und {Einheiten.Anzeige(ziel)} lassen sich nur mit einer Artikelumrechnung umrechnen.");
        }
        var von = ZurBasis(quelle, u, artikel);
        if (!von.Ok)
        {
            return Ergebnis.Schlecht<(List<decimal>, List<decimal>)>(von.Fehler!);
        }
        var nach = ZurBasis(ziel, u, artikel);
        if (!nach.Ok)
        {
            return Ergebnis.Schlecht<(List<decimal>, List<decimal>)>(nach.Fehler!);
        }
        // Quelle → Basis, dann Basis → Ziel (Kehrwert des Ankers des Ziels).
        return Ergebnis.Gut<(List<decimal>, List<decimal>)>(([.. von.Wert.Z, .. nach.Wert.N], [.. von.Wert.N, .. nach.Wert.Z]));
    }

    private static Ergebnis<(List<decimal> Z, List<decimal> N)> ZurBasis(string kennung, Artikelumrechnung u, string? artikel)
    {
        var basis = Einheiten.Finde(u.Basiseinheit);
        if (basis is null)
        {
            return Ergebnis.Schlecht<(List<decimal>, List<decimal>)>($"Die Basiseinheit „{u.Basiseinheit}“ ist keine feste Einheit.");
        }
        var fest = Einheiten.Finde(kennung);
        if (fest is not null && fest.Dimension == basis.Dimension)
        {
            return Ergebnis.Gut<(List<decimal>, List<decimal>)>(([fest.Faktor], [basis.Faktor]));
        }
        var b = Finde(kennung, u);
        if (b is null || b.Zaehler <= 0 || b.Nenner <= 0)
        {
            var wer = artikel is null ? "Für diesen Artikel" : $"Für Artikel {artikel}";
            return Ergebnis.Schlecht<(List<decimal>, List<decimal>)>($"{wer} fehlt die Umrechnung {Einheiten.Anzeige(kennung)} ↔ {basis.Anzeige}.");
        }
        var bruecke = Einheiten.Finde(b.Einheit);
        // kennung → Brückeneinheit (fest) → Basis: × Nenner ÷ Zähler.
        return bruecke is null
            ? Ergebnis.Gut<(List<decimal>, List<decimal>)>(([b.Nenner], [b.Zaehler]))
            : Ergebnis.Gut<(List<decimal>, List<decimal>)>(([fest!.Faktor, b.Nenner], [bruecke.Faktor, b.Zaehler]));
    }
}
