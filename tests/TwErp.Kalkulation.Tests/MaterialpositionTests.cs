using FsCheck;
using FsCheck.Xunit;
using TwErp.Kalkulation.Domain;

namespace TwErp.Kalkulation.Tests;

/// <summary>
/// Materialposition mit Teilen je Zuschnitt, Ausgangsdicke und Endstärke, Zeitbezug je Zuschnitt und je Aufspannung (Konzept
/// Plattenbearbeitung 2, 3, 7). Jeder Sollwert ist von Hand gerechnet, der Weg steht am Test.
/// </summary>
public class MaterialpositionTests
{
    private static Materialposition Platte(int teile = 4, decimal preis = 4m, decimal verschnitt = 0m, decimal? endstaerke = null) => new(
        "Platte PE 1000 25 mm", Form: "Platte", Mass1: 25m, Laenge: 500m, Breite: 300m, Endstaerke: endstaerke, DichteGcm3: 0.93m,
        TeileJeZuschnitt: teile, VerschnittProzent: verschnitt, PreisEuro: preis, KgJeZuschnitt: 3.4875m);

    private static Kalkulationsauftrag Auftrag(int menge, IReadOnlyList<Materialposition>? material, params Arbeitsgang[] arbeitsgaenge) =>
        new("Teil", menge, 0m, null, arbeitsgaenge, [], [], Materialpositionen: material);

    private static decimal Zeile(Kalkulationsergebnis e, string nummer) => e.Schema.Single(z => z.Zeile == nummer).Exakt;

    /// <summary>
    /// Beispiel des Konzepts: 50 Teile, 4 je Zuschnitt → 50 / 4 = 12,5 → 13 Zuschnitte, 13 × 4 − 50 = 2 Plätze frei.
    /// 500 × 300 × 25 mm × 0,93 g/cm³ = 3,4875 kg; × 13 = 45,3375 kg; / 50 = 0,90675 kg je Teil. × 4,00 €/kg = 181,35 €.
    /// </summary>
    [Fact]
    public void Fuenfzig_Teile_bei_vier_je_Zuschnitt_brauchen_dreizehn_Zuschnitte()
    {
        var e = Rechenkern.Berechne(Auftrag(50, [Platte()]));
        var m = Assert.Single(e.Material!);
        Assert.Equal((13, 2, 45.3375m), (m.Zuschnitte, m.FreiePlaetze, m.EinsatzKg));
        Assert.Equal(0.90675m, m.EinsatzKg / 50);
        Assert.Equal(181.35m, m.KostenJeLos);
        Assert.Equal(3.627m, m.KostenJeStueck);
        Assert.Equal(181.35m, Zeile(e, "10"));
        Assert.Contains("13 Zuschnitte (50 Stk ÷ 4, aufgerundet) × 3,4875 kg", m.Kostenweg, StringComparison.Ordinal);
        Assert.Contains(e.Hinweise, h => h.Contains("13 Zuschnitte, 2 Plätze bleiben frei", StringComparison.Ordinal));
        Assert.Null(m.AbtragMm);
    }

    /// <summary>Staffel: je Menge eigenes Aufrunden. 1 → 1, 4 → 1, 5 → 2, 50 → 13, 100 → 25 Zuschnitte × 13,95 € (3,4875 kg × 4 €).</summary>
    [Theory]
    [InlineData(1, 1)]
    [InlineData(4, 1)]
    [InlineData(5, 2)]
    [InlineData(50, 13)]
    [InlineData(100, 25)]
    public void Je_Staffelmenge_wird_eigens_aufgerundet(int menge, int zuschnitte) =>
        Assert.Equal(zuschnitte * 13.95m, Zeile(Rechenkern.Berechne(Auftrag(menge, [Platte()])), "10"));

    /// <summary>
    /// Zwischenstärke 23 aus 25 mm: Material nach Ausgangsdicke 25 mm, also dieselben 181,35 € wie ohne Hobeln. Abtrag 25 − 23 = 2 mm;
    /// Späne 13 × 3,4875 kg × 2 / 25 = 3,627 kg.
    /// </summary>
    [Fact]
    public void Zwischenstaerke_rechnet_das_Material_nach_der_Ausgangsdicke()
    {
        var e = Rechenkern.Berechne(Auftrag(50, [Platte(endstaerke: 23m)]));
        var m = Assert.Single(e.Material!);
        Assert.Equal((181.35m, 2m, 3.627m), (m.KostenJeLos, m.AbtragMm, m.SpaeneKg));
        Assert.Contains(e.Hinweise, h => h.Contains("23 mm aus 25 mm, Abtrag 2 mm beidseitig hobeln", StringComparison.Ordinal));
    }

    /// <summary>Großer Abtrag wird gemeldet, nicht gesperrt (Grenze 10 mm); gleiche Stärke heißt kein Hobeln.</summary>
    [Fact]
    public void Abtrag_ueber_der_Hinweisgrenze_meldet_und_sperrt_nicht()
    {
        Assert.Contains(Rechenkern.Berechne(Auftrag(4, [Platte(endstaerke: 14.9m)])).Hinweise, h => h.Contains("Pressen statt Hobeln prüfen", StringComparison.Ordinal));
        Assert.DoesNotContain(Rechenkern.Berechne(Auftrag(4, [Platte(endstaerke: 15m)])).Hinweise, h => h.Contains("Pressen", StringComparison.Ordinal));
        var gleich = Rechenkern.Berechne(Auftrag(4, [Platte(endstaerke: 25m)]));
        Assert.Null(gleich.Material![0].AbtragMm);
        Assert.Empty(gleich.Hinweise);
    }

    /// <summary>Verschnitt 5 %: 13 × 3,4875 × 1,05 = 47,604375 kg × 4 € = 190,4175 €.</summary>
    [Fact]
    public void Verschnitt_schlaegt_auf_den_Einsatz() =>
        Assert.Equal(190.4175m, Zeile(Rechenkern.Berechne(Auftrag(50, [Platte(verschnitt: 5m)])), "10"));

    /// <summary>
    /// Preis je Zuschnitt 13 × 12,50 = 162,50 €; je m² 13 × 0,5 × 0,3 = 1,95 m² × 80 = 156 €; je m 13 × 0,5 = 6,5 m × 9 = 58,50 €.
    /// </summary>
    [Theory]
    [InlineData("STK", 12.5, 162.5)]
    [InlineData("M2", 80, 156)]
    [InlineData("M", 9, 58.5)]
    public void Preis_je_Zuschnitt_Flaeche_oder_Laenge(string einheit, decimal preis, decimal soll) =>
        Assert.Equal(soll, Zeile(Rechenkern.Berechne(Auftrag(50, [Platte() with { Einheit = einheit, PreisEuro = preis }])), "10"));

    /// <summary>
    /// Kaufteile: 50 × 6 Schrauben × 0,08 € = 24 €. Dazu Zuschnitt 181,35 € und pauschal 50 × 0,10 € = 5 € → 210,35 €.
    /// </summary>
    [Fact]
    public void Feste_Menge_je_Teil_und_Pauschale_kommen_zum_Zuschnitt_dazu()
    {
        var schrauben = new Materialposition("Schraube M8", Materialart.Menge, Einheit: "STK", MengeJeTeil: 6m, PreisEuro: 0.08m);
        var e = Rechenkern.Berechne(Auftrag(50, [Platte(), schrauben]) with { MaterialeinzelkostenJeStueck = 0.10m });
        Assert.Equal((300m, 24m, null), (e.Material![1].Einsatz, e.Material[1].KostenJeLos, e.Material[1].Zuschnitte));
        Assert.Equal(210.35m, Zeile(e, "10"));
    }

    [Fact]
    public void Beigestelltes_Material_kostet_nichts_und_behaelt_sein_Gewicht()
    {
        var m = Rechenkern.Berechne(Auftrag(50, [Platte() with { Beigestellt = true, PreisEuro = null }])).Material![0];
        Assert.Equal((0m, 45.3375m), (m.KostenJeLos, m.EinsatzKg));
    }

    /// <summary>
    /// 50 Stk mit 2 Einstellteilen je Los. Lose zu 30: nF 32 und 22 → 8 + 6 = 14; zu 24: 26, 26, 4 → 7 + 7 + 1 = 15 (über alles
    /// gerechnet wären es ⌈56/4⌉ = 14); zu 10: fünfmal ⌈12/4⌉ = 15.
    /// </summary>
    [Theory]
    [InlineData(30, 14)]
    [InlineData(24, 15)]
    [InlineData(10, 15)]
    public void Jedes_Los_beginnt_mit_einem_neuen_Zuschnitt(int los, int zuschnitte) =>
        Assert.Equal(zuschnitte, Rechenkern.Berechne(Auftrag(50, [Platte()]) with { Einstellteile = 2 }, 50, los).Material![0].Zuschnitte);

    /// <summary>
    /// Zeitbezug, 60 €/h = 1 €/min: Sägen 2 min je Zuschnitt × 13 = 26 €; Fräsen 6 min je Aufspannung zu 8 Teilen × ⌈50/8⌉ = 7 → 42 €;
    /// Entgraten 0,5 min je Teil × 50 = 25 €. Summe Laufen 93 €. Zeit je Stück beim Sägen (10 + 26) / 50 = 0,72 min.
    /// </summary>
    [Fact]
    public void Zeiten_je_Zuschnitt_je_Aufspannung_und_je_Teil()
    {
        var e = Rechenkern.Berechne(Auftrag(50, [Platte()],
            new("0010", "Sägen", 10m, 2m, 60m, Zeitbezug: Zeitbezug.JeZuschnitt),
            new("0020", "Fräsen", 0m, 6m, 60m, Zeitbezug: Zeitbezug.JeAufspannung, TeileJeAufspannung: 8),
            new("0030", "Entgraten", 0m, 0.5m, 60m)));
        Assert.Equal([26m, 42m, 25m], e.Arbeitsgaenge.Select(a => a.Laufkosten));
        Assert.Equal(93m, Zeile(e, "41"));
        Assert.Equal(0.72m, e.Arbeitsgaenge[0].ZeitJeStueckMin);
        Assert.Contains("13 Zuschnitte × 2 min", e.Arbeitsgaenge[0].Kostenweg, StringComparison.Ordinal);
        Assert.Contains("7 Aufspannungen × 6 min", e.Arbeitsgaenge[1].Kostenweg, StringComparison.Ordinal);
    }

    [Fact]
    public void Fehlende_und_unmoegliche_Angaben_melden_die_Position()
    {
        static string Fehler(Kalkulationsauftrag a) => Assert.Throws<ArgumentException>(() => Rechenkern.Berechne(a)).Message;
        Assert.Contains("Materialposition 1: Die Endstärke 26 mm ist größer als die Ausgangsdicke 25 mm.", Fehler(Auftrag(1, [Platte(endstaerke: 26m)])), StringComparison.Ordinal);
        Assert.Contains("Materialposition 1: Der Preis fehlt.", Fehler(Auftrag(1, [Platte() with { PreisEuro = null }])), StringComparison.Ordinal);
        Assert.Contains("Teile je Zuschnitt", Fehler(Auftrag(1, [Platte(teile: 0)])), StringComparison.Ordinal);
        Assert.Contains("fehlt das Gewicht", Fehler(Auftrag(1, [Platte() with { KgJeZuschnitt = null }])), StringComparison.Ordinal);
        Assert.Contains("Einheit „XY“", Fehler(Auftrag(1, [new("x", Materialart.Menge, Einheit: "XY", PreisEuro: 1m)])), StringComparison.Ordinal);
        Assert.Contains("Endstärke gibt es nur bei Platte und Blech", Fehler(Auftrag(1, [Platte(endstaerke: 20m) with { Form = "StangeRund" }])), StringComparison.Ordinal);
        Assert.Contains("Zeit je Zuschnitt braucht eine Materialposition", Fehler(Auftrag(1, null, new Arbeitsgang("0010", "Sägen", 0m, 1m, 60m, Zeitbezug: Zeitbezug.JeZuschnitt))), StringComparison.Ordinal);
        Assert.Contains("Teile je Aufspannung fehlen", Fehler(Auftrag(1, null, new Arbeitsgang("0010", "Fräsen", 0m, 1m, 60m, Zeitbezug: Zeitbezug.JeAufspannung))), StringComparison.Ordinal);
    }

    /// <summary>
    /// Verschnitt auch beim Kaufteil: 50 × 6 × 1,10 = 330 Stk × 0,08 € = 26,40 €, je Stück 0,528 €. Granulat 50 × 0,2 kg × 1,05 = 10,5 kg × 3 € =
    /// 31,50 €; sein Gewicht ist die Menge selbst, das der Schrauben ist unbekannt.
    /// </summary>
    [Fact]
    public void Kaufteil_mit_Verschnitt()
    {
        var schrauben = Materialrechnung.Berechne(new("Schraube", Materialart.Menge, Einheit: "STK", MengeJeTeil: 6m, PreisEuro: 0.08m, VerschnittProzent: 10m), [50], 50);
        Assert.Equal((330m, 26.40m, 0.528m, null), (schrauben.Einsatz, schrauben.KostenJeLos, schrauben.KostenJeStueck, schrauben.EinsatzKg));
        Assert.Equal("50 Stk × 6 Stk × 1,1 × 0,08\u00a0€/Stk", schrauben.Kostenweg);
        var granulat = Materialrechnung.Berechne(new("Granulat", Materialart.Menge, Einheit: "KG", MengeJeTeil: 0.2m, PreisEuro: 3m, VerschnittProzent: 5m), [50], 50);
        Assert.Equal((10.5m, 31.5m, 10.5m), (granulat.Einsatz, granulat.KostenJeLos, granulat.EinsatzKg));
    }

    /// <summary>
    /// Drei Lose 26 + 26 + 4 = 56 Teile, 7 + 7 + 1 = 15 Zuschnitte, 60 Plätze, 4 frei; Verschnitt 5 %: 15 × 3,4875 × 1,05 = 54,928125 kg × 4 € =
    /// 219,7125 €. Zwei gleiche Lose zu 10: 3 + 3 = 6 Zuschnitte.
    /// </summary>
    [Fact]
    public void Mehrere_Lose_mit_Verschnitt_und_Rechenweg()
    {
        var m = Materialrechnung.Berechne(Platte(verschnitt: 5m), [26, 26, 4], 50);
        Assert.Equal((15, 4, 54.928125m, 219.7125m), (m.Zuschnitte, m.FreiePlaetze, m.EinsatzKg, m.KostenJeLos));
        Assert.Equal("15 Zuschnitte (26 + 26 + 4 Stk ÷ 4, aufgerundet) × 3,4875 kg × 1,05 × 4,00\u00a0€/kg", m.Kostenweg);
        Assert.StartsWith("6 Zuschnitte (2 × 10 Stk ÷ 4, aufgerundet)", Materialrechnung.Berechne(Platte(), [10, 10], 20).Kostenweg, StringComparison.Ordinal);
        Assert.Equal("1 Zuschnitt × 9,00\u00a0€/Stk", Materialrechnung.Berechne(Platte(teile: 1, preis: 9m) with { Einheit = "STK" }, [1], 1).Kostenweg);
        // Ein eingetragener Preis zählt bei beigestelltem Material nicht.
        var kunde = Materialrechnung.Berechne(Platte(teile: 1) with { Beigestellt = true }, [2], 2);
        Assert.Equal((0m, "2 Zuschnitte × 3,4875 kg (beigestellt)"), (kunde.KostenJeLos, kunde.Kostenweg));
    }

    [Fact]
    public void Grenzen_gelten_einschliesslich()
    {
        Materialposition Menge(decimal menge) => new("x", Materialart.Menge, Einheit: "STK", MengeJeTeil: menge, PreisEuro: 1m);
        Materialposition[] erlaubt =
        [
            Platte(preis: 0m), Platte(preis: Rechenkern.Grenzen.Betrag), Platte(verschnitt: Rechenkern.Grenzen.Prozent), Platte(teile: Materialrechnung.TeileJeZuschnittMax),
            Platte() with { Laenge = Materialrechnung.MassMaxMm }, Platte() with { KgJeZuschnitt = Rechenkern.Grenzen.GewichtOderFlaeche },
            Platte() with { KgJeZuschnitt = 0m, Einheit = "STK" }, Menge(Rechenkern.Grenzen.GewichtOderFlaeche),
        ];
        Assert.All(erlaubt, p => Assert.Null(Materialrechnung.Pruefe(p, 1)));

        (Materialposition Position, string Text)[] verboten =
        [
            (Platte() with { Bezeichnung = " " }, "Die Bezeichnung fehlt"), (Platte(preis: -0.01m), "Der Preis muss"), (Platte(preis: Rechenkern.Grenzen.Betrag + 1m), "Der Preis muss"),
            (Platte(verschnitt: -1m), "Der Verschnitt muss"), (Platte(verschnitt: Rechenkern.Grenzen.Prozent + 1m), "Der Verschnitt muss"),
            (Platte() with { KgJeZuschnitt = -1m }, "unplausibel"), (Platte() with { KgJeZuschnitt = Rechenkern.Grenzen.GewichtOderFlaeche + 1m }, "unplausibel"),
            (Platte() with { KgJeZuschnitt = 0m }, "fehlt das Gewicht"), (Menge(0m), "Die Menge je Teil"), (Menge(Rechenkern.Grenzen.GewichtOderFlaeche + 1m), "Die Menge je Teil"),
            (Platte(teile: Materialrechnung.TeileJeZuschnittMax + 1), "Teile je Zuschnitt"), (Platte() with { Breite = 0m }, "Maße müssen"),
            (Platte() with { Laenge = Materialrechnung.MassMaxMm + 1m }, "Maße müssen"), (Platte() with { Einheit = "M2", Breite = null }, "fehlen Länge und Breite"),
            (Platte() with { Einheit = "M2", Laenge = null }, "fehlen Länge und Breite"), (Platte() with { Einheit = "M", Laenge = null }, "fehlt die Länge"),
        ];
        Assert.All(verboten, v => Assert.Contains(v.Text, Materialrechnung.Pruefe(v.Position, 1), StringComparison.Ordinal));
    }

    /// <summary>Staffel: sortiert, ohne Dubletten, mit der Hauptmenge; höchstens zehn einschließlich dieser.</summary>
    [Fact]
    public void Staffelmengen_mit_Hauptmenge()
    {
        Assert.Equal([10, 50, 200], Staffelregeln.Mengen(50, [200, 10, 50, 10]));
        Assert.Equal([50], Staffelregeln.Mengen(50, null));
        Assert.Null(Staffelregeln.Pruefe(10, [.. Enumerable.Range(1, 10)]));
        Assert.Contains("Höchstens 10", Staffelregeln.Pruefe(11, [.. Enumerable.Range(1, 10)]), StringComparison.Ordinal);
        Assert.Contains("größer 0", Staffelregeln.Pruefe(10, [5, 0, 20]), StringComparison.Ordinal);
        Assert.Null(Staffelregeln.Pruefe(10, [Rechenkern.Grenzen.Menge]));
        Assert.Contains("höchstens 10.000.000 Stück", Staffelregeln.Pruefe(10, [5, Rechenkern.Grenzen.Menge + 1]), StringComparison.Ordinal);
    }

    // ---- Eigenschaften ----

    [Property]
    public void Mehr_Teile_je_Zuschnitt_erhoehen_nie_den_Einsatz(PositiveInt menge, PositiveInt teile)
    {
        var (m, t) = ((menge.Get % 5000) + 1, (teile.Get % 50) + 1);
        Assert.True(Materialrechnung.Zuschnitte(m, t + 1) <= Materialrechnung.Zuschnitte(m, t));
    }

    [Property]
    public void Zuschnitte_reichen_immer_und_nie_einer_zu_viel(PositiveInt menge, PositiveInt teile)
    {
        var (m, t) = (menge.Get, (teile.Get % 200) + 1);
        var z = Materialrechnung.Zuschnitte(m, t);
        Assert.True(z * (long)t >= m && (z - 1) * (long)t < m);
        var b = Materialrechnung.Berechne(Platte(teile: t), [m], m);
        Assert.InRange(b.FreiePlaetze!.Value, 0, t - 1);
    }

    /// <summary>Ein Teil je Zuschnitt rechnet wie bisher: Position = Pauschale aus Gewicht × Preis.</summary>
    [Property]
    public void Ein_Teil_je_Zuschnitt_ist_die_Pauschale_von_frueher(PositiveInt menge, PositiveInt cent)
    {
        var m = (menge.Get % 5000) + 1;
        var preis = cent.Get / 100m;
        var neu = Rechenkern.Berechne(Auftrag(m, [Platte(teile: 1, preis: preis)]));
        var alt = Rechenkern.Berechne(Auftrag(m, null) with { MaterialeinzelkostenJeStueck = 3.4875m * preis });
        Assert.Equal(alt.VerkaufspreisExakt, neu.VerkaufspreisExakt);
        Assert.Equal(alt.PreisJePreiseinheit, neu.PreisJePreiseinheit);
    }

    /// <summary>Die Endstärke ändert nie den Preis, nur Abtrag und Späne; diese wachsen mit dem Abtrag und bleiben unter dem Einsatz.</summary>
    [Property]
    public void Endstaerke_aendert_nie_den_Preis(PositiveInt menge, PositiveInt zehntel)
    {
        var m = (menge.Get % 2000) + 1;
        var end = ((zehntel.Get % 249) + 1) / 10m;
        var ohne = Rechenkern.Berechne(Auftrag(m, [Platte()]));
        var mit = Rechenkern.Berechne(Auftrag(m, [Platte(endstaerke: end)]));
        Assert.Equal(ohne.VerkaufspreisExakt, mit.VerkaufspreisExakt);
        Assert.InRange(mit.Material![0].SpaeneKg!.Value, 0m, mit.Material[0].EinsatzKg!.Value);
    }

    /// <summary>Je Zuschnitt oder je Aufspannung mit einem Teil ist je Teil.</summary>
    [Property]
    public void Zeitbezug_mit_einem_Teil_ist_je_Teil(PositiveInt menge, PositiveInt minuten)
    {
        var m = (menge.Get % 5000) + 1;
        var te = (minuten.Get % 1000) / 100m;
        decimal Preis(Zeitbezug z) => Rechenkern.Berechne(Auftrag(m, [Platte(teile: 1)], new Arbeitsgang("0010", "AG", 5m, te, 60m, 30m, Zeitbezug: z, TeileJeAufspannung: 1))).VerkaufspreisExakt;
        Assert.Equal(Preis(Zeitbezug.JeTeil), Preis(Zeitbezug.JeZuschnitt));
        Assert.Equal(Preis(Zeitbezug.JeTeil), Preis(Zeitbezug.JeAufspannung));
    }
}
