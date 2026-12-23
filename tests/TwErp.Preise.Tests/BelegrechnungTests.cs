using TwErp.Preise.Contracts;
using TwErp.Preise.Domain;

namespace TwErp.Preise.Tests;

/// <summary>Zuschläge und Mindestauftragswert (Konzept Preise, Abschnitt 11, Beispiele 10 bis 14), von Hand gerechnet.</summary>
public class BelegrechnungTests
{
    private static readonly DateOnly Maerz = new(2027, 3, 15);
    private static readonly DateOnly Beginn = new(2026, 1, 1);
    private static readonly Belegmaterial Rein = new("PE1000", "REIN", "Platte", "natur", "Gehobelt", 25m);
    private static readonly Mindermengenregel Keiner = new(null);

    private static Belegregeln Rechne(Mindermengenregel mindest, IReadOnlyCollection<Zuschlagsregel>? regeln = null, params Belegposition[] positionen) =>
        Belegrechnung.Rechne(new(Maerz, positionen, "K"), ["K"], regeln ?? [], mindest);

    private static Zuschlagsregel Regel(Zuschlagsart art, Zuschlagsbezug bezug, decimal wert, string? kunde = null, Geltungsbereich? bereich = null) => new(art, bezug, wert, kunde, bereich, Beginn);

    private static void Zeilen(Belegregeln e, params (Zuschlagsart, decimal, int?)[] erwartet) => Assert.Equal(erwartet, e.Zeilen.Select(z => (z.Art, z.Betrag, z.Position)));

    [Fact]
    public void Beispiel_10_auffuellen()
    {
        // 150,00 − 79,05 = 70,95.
        var e = Rechne(new(150m, Eigener: true), null, new Belegposition(1, 79.05m));
        Zeilen(e, (Zuschlagsart.Mindermenge, 70.95m, null));
        Assert.Equal((79.05m, 150m), (e.Warenwert, e.Summe));
        Assert.Equal(("Mindermengenzuschlag", "150,00 € Mindestauftragswert des Kunden − 79,05 € Warenwert"), (e.Zeilen[0].Bezeichnung, e.Zeilen[0].Rechnung));
    }

    [Theory]
    [InlineData("180", "250", "70")] // 250 − 180
    [InlineData("250", "250", null)] // genau erreicht
    [InlineData("249.99", "250", "0.01")]
    [InlineData("250.01", "250", null)]
    [InlineData("180", "400", "220")] // eigener, höherer Wert des Kunden
    [InlineData("180", "150", null)] // eigener, niedrigerer Wert
    [InlineData("180", "0", null)] // 0 = keiner
    [InlineData("180", null, null)] // ohne Kunde
    [InlineData("0", "250", null)] // nichts zu berechnen
    public void Mindestauftragswert(string warenwert, string? mindest, string? auffuellen)
    {
        var e = Rechne(new(Zahl(mindest)), null, new Belegposition(1, Zahl(warenwert)!.Value));
        Assert.Equal(Zahl(auffuellen), e.Zeilen.SingleOrDefault()?.Betrag);
        Assert.Equal(Zahl(warenwert) + (Zahl(auffuellen) ?? 0m), e.Summe);
    }

    private static decimal? Zahl(string? text) => text is null ? null : decimal.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void Saetze_gelten_auch_ohne_Betrag_und_nennen_den_Mindestauftragswert()
    {
        // Ein Beleg ohne feste Menge braucht die Regeln als Satz, nicht als Zeile; 250,01 löst nichts aus und nennt den Wert trotzdem.
        var e = Rechne(new(250m), [Regel(Zuschlagsart.Materialteuerung, Zuschlagsbezug.JeKg, 0.15m)], new Belegposition(1, 250.01m, 100m, Rein));
        Zeilen(e, (Zuschlagsart.Materialteuerung, 15m, 1));
        var satz = Assert.Single(e.Saetze);
        Assert.Equal((Zuschlagsart.Materialteuerung, Zuschlagsbezug.JeKg, 0.15m, 1), (satz.Art, satz.Bezug, satz.Wert, satz.Position));
        Assert.Equal((250m, null), (e.Mindestauftragswert!.BetragEuro, e.Mindestauftragswert.PauschaleEuro));
        Assert.Equal((250m, 10m), (Rechne(new(250m, Art: Mindermengenart.Pauschale, PauschaleEuro: 10m), null, new Belegposition(1, 1m)).Mindestauftragswert is { } m ? (m.BetragEuro, m.PauschaleEuro) : default));
        Assert.Null(Rechne(Keiner, null, new Belegposition(1, 1m)).Mindestauftragswert);
    }

    [Fact]
    public void Mehrere_Positionen_zaehlen_zusammen()
    {
        // 100 + 80 = 180 → 70. Ein leerer Beleg wird nicht aufgefüllt.
        Zeilen(Rechne(new(250m), null, new(1, 100m), new(2, 80m)), (Zuschlagsart.Mindermenge, 70m, null));
        Assert.Empty(Rechne(new(250m)).Zeilen);
    }

    [Fact]
    public void Beispiel_11_Pauschale()
    {
        // 79,05 + 25,00 = 104,05.
        var regel = new Mindermengenregel(150m, false, Mindermengenart.Pauschale, 25m);
        var e = Rechne(regel, null, new Belegposition(1, 79.05m));
        Zeilen(e, (Zuschlagsart.Mindermenge, 25m, null));
        Assert.Equal(104.05m, e.Summe);
        Assert.Empty(Rechne(regel, null, new Belegposition(1, 150m)).Zeilen);
    }

    [Fact]
    public void Beispiel_12_Energie_in_Prozent()
    {
        // 316,20 × 2,5 % = 7,905 → 7,91 €. Je kg: 46,5 × 0,10 = 4,65 €.
        var position = new Belegposition(1, 316.20m, 46.5m, Rein);
        Zeilen(Rechne(Keiner, [Regel(Zuschlagsart.Energie, Zuschlagsbezug.Prozent, 2.5m)], position), (Zuschlagsart.Energie, 7.91m, null));
        var jeKg = Rechne(Keiner, [Regel(Zuschlagsart.Energie, Zuschlagsbezug.JeKg, 0.10m)], position, new(2, 10m));
        Zeilen(jeKg, (Zuschlagsart.Energie, 4.65m, null));
        Assert.Contains("Position 2", Assert.Single(jeKg.Hinweise).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Beispiel_13_Materialteuerung()
    {
        // 46,5 kg × 0,35 = 16,275 → 16,28 €. In Prozent: 316,20 × 3 % = 9,486 → 9,49 €.
        var position = new Belegposition(1, 316.20m, 46.5m, Rein);
        var regel = Regel(Zuschlagsart.Materialteuerung, Zuschlagsbezug.JeKg, 0.35m);
        var e = Rechne(Keiner, [regel], position);
        Zeilen(e, (Zuschlagsart.Materialteuerung, 16.28m, 1));
        Assert.Equal("46,5 kg × 0,35 €", e.Zeilen[0].Rechnung);
        Zeilen(Rechne(Keiner, [regel with { Bezug = Zuschlagsbezug.Prozent, Wert = 3m }], position), (Zuschlagsart.Materialteuerung, 9.49m, 1));
        // Steckt er im Preis, steht er nicht noch einmal im Beleg. Kalkulierte Teile ohne Material bekommen keinen.
        Assert.Empty(Rechne(Keiner, [regel with { ImBeleg = false }], position).Zeilen);
        Assert.Empty(Rechne(Keiner, [regel], position with { Material = null }).Zeilen);
        // Ohne Gewicht fehlt er mit Ansage.
        var ohne = Rechne(Keiner, [regel], position with { GewichtKg = null });
        Assert.Empty(ohne.Zeilen);
        Assert.Contains("Position 1 hat kein Gewicht", Assert.Single(ohne.Hinweise).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Beispiel_14_Zuschlaege_zaehlen_nicht_zum_Mindestauftragswert()
    {
        // Energie 79,05 × 2,5 % = 1,97625 → 1,98 €. Aufgefüllt wird 150 − 79,05 = 70,95, nicht 68,97. Summe 151,98 €.
        var e = Rechne(new(150m), [Regel(Zuschlagsart.Energie, Zuschlagsbezug.Prozent, 2.5m)], new Belegposition(1, 79.05m));
        Zeilen(e, (Zuschlagsart.Energie, 1.98m, null), (Zuschlagsart.Mindermenge, 70.95m, null));
        Assert.Equal(151.98m, e.Summe);
    }

    [Fact]
    public void Pauschalen_nur_fuer_Zuschnitte_und_Hobeln_nur_wenn_gehobelt_wird()
    {
        Zuschlagsregel[] regeln = [Regel(Zuschlagsart.Hobelpauschale, Zuschlagsbezug.JePosition, 12m), Regel(Zuschlagsart.Zuschnittpauschale, Zuschlagsbezug.JeStueck, 1.50m)];
        // Position 1: 13 Zuschnitte gehobelt → 12,00 und 13 × 1,50 = 19,50. Position 2: ungehobelt → 3,00. Position 3: kein Zuschnitt.
        var e = Rechne(Keiner, regeln, new(1, 100m, 1m, Rein, 13m, true), new(2, 100m, 1m, Rein, 2m), new(3, 100m, 1m, Rein));
        Zeilen(e, (Zuschlagsart.Hobelpauschale, 12m, 1), (Zuschlagsart.Zuschnittpauschale, 19.50m, 1), (Zuschlagsart.Zuschnittpauschale, 3m, 2));
        // Ohne Regel ist beides im Preis enthalten.
        Assert.Empty(Rechne(Keiner, null, new Belegposition(1, 100m, 1m, Rein, 13m, true)).Zeilen);
    }

    [Fact]
    public void Kundenregel_geht_vor_und_null_nimmt_aus()
    {
        var alle = Regel(Zuschlagsart.Materialteuerung, Zuschlagsbezug.JeKg, 0.35m);
        var sorte = alle with { Wert = 0.50m, Bereich = new("PE1000", "rein") };
        var dicke = alle with { Wert = 0.60m, Bereich = new("PE1000", "REIN", DickeVon: 20, DickeBis: 30) };
        var fremd = alle with { Wert = 9m, Bereich = new("PE1000", DickeVon: 26) };
        decimal? Wert(IReadOnlyList<string> kunden, params Zuschlagsregel[] regeln) => Zuschlagsregeln.Finde(regeln, Zuschlagsart.Materialteuerung, kunden, Rein, Maerz)?.Wert;
        Assert.Equal(0.35m, Wert([], alle, fremd));
        Assert.Equal(0.50m, Wert([], alle, sorte));
        Assert.Equal(0.60m, Wert([], sorte, dicke, alle));
        // Kunde K ist ausgenommen, auch gegen die genauere allgemeine Regel; ohne Kunde gilt die Ausnahme nicht.
        var ausnahme = alle with { Kunde = "K", Wert = 0m };
        Assert.Equal(0m, Wert(["K"], dicke, ausnahme));
        Assert.Equal(0.60m, Wert([], dicke, ausnahme));
        Assert.Empty(Rechne(Keiner, [dicke, ausnahme], new Belegposition(1, 100m, 10m, Rein)).Zeilen);
        // Regel unter der ersetzten Nummer gilt weiter, die unter der neuen geht vor.
        Assert.Equal(1m, Wert(["NEU", "K"], alle with { Kunde = "K", Wert = 1m }, alle));
        Assert.Equal(2m, Wert(["NEU", "K"], alle with { Kunde = "K", Wert = 1m }, alle with { Kunde = "NEU", Wert = 2m }));
        // Gültigkeit: letzter Tag gehört dazu, späterer Beginn gewinnt.
        Assert.Equal(0.35m, Wert([], alle with { GueltigBis = Maerz }));
        Assert.Null(Wert([], alle with { GueltigBis = Maerz.AddDays(-1) }));
        Assert.Null(Wert([], alle with { GueltigAb = Maerz.AddDays(1) }));
        Assert.Equal(0.70m, Wert([], alle, alle with { GueltigAb = Maerz, Wert = 0.70m }));
    }

    [Fact]
    public void Fremdwaehrung_bekommt_Hinweise_statt_falscher_Betraege()
    {
        var e = Belegrechnung.Rechne(new(Maerz, [new(1, 100m, 10m, Rein), new(2, 50m, 5m, Rein)], "K", "CHF"), ["K"],
            [Regel(Zuschlagsart.Materialteuerung, Zuschlagsbezug.JeKg, 0.35m), Regel(Zuschlagsart.Energie, Zuschlagsbezug.Prozent, 2m)], new(250m));
        Zeilen(e, (Zuschlagsart.Energie, 3m, null));
        Assert.Equal(2, e.Hinweise.Count);
    }

    [Fact]
    public void Regeln_werden_am_Feld_geprueft()
    {
        IEnumerable<string> Felder(Zuschlagsregel r) => Zuschlagsregeln.Pruefe(r).Keys;
        var gut = Regel(Zuschlagsart.Materialteuerung, Zuschlagsbezug.JeKg, 0.35m, null, new("PE1000", DickeVon: 10, DickeBis: 20));
        Assert.Empty(Felder(gut));
        Assert.Equal(["bezug"], Felder(gut with { Bezug = Zuschlagsbezug.JeStueck }));
        Assert.Equal(["art"], Felder(gut with { Art = Zuschlagsart.Mindermenge }));
        Assert.Equal(["wert"], Felder(gut with { Wert = -1m }));
        Assert.Equal(["wert"], Felder(gut with { Bezug = Zuschlagsbezug.Prozent, Wert = 101m }));
        Assert.Equal(["gueltigBis"], Felder(gut with { GueltigBis = Beginn.AddDays(-1) }));
        Assert.Equal(["dickeBis"], Felder(gut with { Bereich = new("PE1000", DickeVon: 20, DickeBis: 10) }));
        Assert.Equal(["werkstoff"], Felder(gut with { Bereich = new("", "REIN") }));
        Assert.Equal(["werkstoff"], Felder(Regel(Zuschlagsart.Energie, Zuschlagsbezug.Prozent, 2m, null, new("PE1000"))));
        Assert.Equal(["imBeleg"], Felder(Regel(Zuschlagsart.Energie, Zuschlagsbezug.Prozent, 2m) with { ImBeleg = false }));
        // Gleich geschrieben oder nicht: „schwarz-bunt“ und „Schwarz Bunt“ sind dieselbe Sorte.
        Assert.Equal(Zuschlagsregeln.Schluessel(gut with { Bereich = new("PE500", "Schwarz-Bunt", DickeVon: 10.0m) }), Zuschlagsregeln.Schluessel(gut with { Bereich = new("PE500", "schwarz bunt", DickeVon: 10m) }));
        Assert.NotEqual(Zuschlagsregeln.Schluessel(gut), Zuschlagsregeln.Schluessel(gut with { Kunde = "K" }));
    }

    private static Belegposition Mit(int nr, decimal wert, params (decimal Menge, decimal Preis, decimal Kg)[] groessere) =>
        new(nr, wert, 10m, Rein) { Groessere = [.. groessere.Select(g => new Mengenvorteil(1, g.Menge, "STK", g.Preis, wert - g.Preis, "EUR", g.Kg, 0m))] };

    [Theory]
    [InlineData("0", true)]
    [InlineData("250", true)] // 260 gegen aufgefüllte 250: 10 € bleiben
    [InlineData("260", false)] // 260 gegen aufgefüllte 260
    [InlineData("400", false)] // beide aufgefüllt
    public void Mengenvorteil_nur_wenn_ihn_das_Auffuellen_nicht_aufhebt(string mindest, bool bleibt)
    {
        var e = Rechne(new(Zahl(mindest)), null, Mit(1, 260m, (34m, 240m, 11m)));
        // Betrag und Ersparnis stehen vor dem Mindestauftragswert: 260 − 240 = 20.
        Assert.Equal(bleibt ? [(34m, 240m, 20m)] : [], e.Mengenvorteile.Select(v => (v.Menge, v.Gesamtpreis, v.Ersparnis)));
        Assert.DoesNotContain(e.Zeilen, z => z.Rechnung.Contains("240", StringComparison.Ordinal));
    }

    [Fact]
    public void Mengenvorteil_misst_sich_am_ganzen_Beleg()
    {
        // Allein unter 250 € hilft weniger Warenwert nicht; mit einer zweiten Position über 250 € schon.
        Assert.Empty(Rechne(new(250m), null, Mit(1, 180m, (34m, 170m, 11m))).Mengenvorteile);
        var v = Assert.Single(Rechne(new(250m), null, new Belegposition(1, 500m), Mit(2, 180m, (34m, 170m, 11m))).Mengenvorteile);
        Assert.Equal((2, 34m, 10m), (v.Position, v.Menge, v.Ersparnis));
    }

    [Fact]
    public void Mengenvorteil_beachtet_Pauschale_und_Zuschlag_je_kg()
    {
        // Pauschale 25 € unter 250 €: 240 + 25 = 265 ist teurer als 260; 251 € ohne Pauschale nicht.
        var pauschale = new Mindermengenregel(250m, Art: Mindermengenart.Pauschale, PauschaleEuro: 25m);
        Assert.Equal(60m, Assert.Single(Rechne(pauschale, null, Mit(1, 260m, (34m, 240m, 11m), (60m, 251m, 20m))).Mengenvorteile).Menge);
        // 2 € je kg: 260 + 10 × 2 = 280 gegen 240 + 20 × 2 = 280.
        Assert.Empty(Rechne(Keiner, [Regel(Zuschlagsart.Materialteuerung, Zuschlagsbezug.JeKg, 2m)], Mit(1, 260m, (34m, 240m, 20m))).Mengenvorteile);
    }

    [Fact]
    public void Mengenvorteil_ohne_passenden_Positionswert_zaehlt_nicht()
    {
        // Der Beleg hat nachgelassen, ohne die größeren Mengen umzurechnen.
        Assert.Empty(Rechne(Keiner, null, Mit(1, 260m, (34m, 240m, 11m)) with { Positionswert = 230m }).Mengenvorteile);
    }
}
