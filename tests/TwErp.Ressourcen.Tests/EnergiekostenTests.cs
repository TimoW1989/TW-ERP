using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Kernel.Mengen;
using TwErp.Ressourcen.Contracts;
using TwErp.Ressourcen.Domain;

namespace TwErp.Ressourcen.Tests;

/// <summary>
/// Kostenart Energie (Kern-Datenmodell Paket B2): Energiekosten = Leistung × Zeit × Preis mit Einheiten, Preisfindung am
/// Stichtag, Zerlegung je Energieart = Summe. Referenzwerte von Hand gerechnet (Rechenweg im Kommentar).
/// </summary>
public class EnergiekostenTests
{
    private static readonly DateOnly Jan2026 = new(2026, 1, 1);
    private static readonly DateOnly Jan2027 = new(2027, 1, 1);

    private static readonly Energiepreisstand[] Preise =
    [
        new(Energieart.Strom, Jan2026, new Preis(0.24m, 1m, "KWH")),
        new(Energieart.Strom, Jan2027, new Preis(0.26m, 1m, "KWH")),
        new(Energieart.Druckluft, Jan2026, new Preis(310m, 1000m, "KWH")),
    ];

    [Fact]
    public void Konzeptbeispiel_40_kW_60_Prozent_0_28_ergibt_6_72_Euro_je_Stunde()
    {
        // 40 kW × 60 % = 24 kW mittlere Leistung; 24 kW × 1 h = 24 kWh; 24 kWh × 0,28 €/kWh = 6,72 €.
        var k = Energiekosten.Kosten(new Menge(24m, "KW"), new Menge(1m, "H"), new Preis(0.28m, 1m, "KWH"));

        Assert.True(k.Ok, k.Fehler);
        Assert.Equal(new Menge(24_000m, "WH"), k.Wert.Energie);
        Assert.Equal(6.72m, k.Wert.Euro);
    }

    [Theory]
    // 6 000 W × 45 min = 6 kW × 0,75 h = 4,5 kWh; × 0,24 € = 1,08 €
    [InlineData(6000, "W", 45, "MIN", 0.24, 1, "KWH", 1.08)]
    // 2 kW × 1 800 s = 1 kWh; Preis 310 € je 1 000 kWh ⇒ 0,31 €
    [InlineData(2, "KW", 1800, "S", 310, 1000, "KWH", 0.31)]
    // 500 W × 2 h = 1 000 Wh; Preis 0,0003 € je 1 Wh ⇒ 0,30 €
    [InlineData(500, "W", 2, "H", 0.0003, 1, "WH", 0.3)]
    public void Kosten_mit_Einheiten(decimal p, string pe, decimal t, string te, decimal betrag, decimal preismenge, string preiseinheit, decimal euro)
    {
        var k = Energiekosten.Kosten(new Menge(p, pe), new Menge(t, te), new Preis(betrag, preismenge, preiseinheit));

        Assert.True(k.Ok, k.Fehler);
        Assert.Equal(euro, k.Wert.Euro);
    }

    [Fact]
    public void Preis_in_falscher_Dimension_ist_ein_Klartextfehler()
    {
        var k = Energiekosten.Kosten(new Menge(1m, "KW"), new Menge(1m, "H"), new Preis(1m, 1m, "KG"));
        var leistung = Energiekosten.Kosten(new Menge(1m, "KWH"), new Menge(1m, "H"), new Preis(1m, 1m, "KWH"));
        var preismenge = Energiekosten.Kosten(new Menge(1m, "KW"), new Menge(1m, "H"), new Preis(1m, 0m, "KWH"));

        Assert.Contains("Einheit der Energie", k.Fehler, StringComparison.Ordinal);
        Assert.Contains("keine Einheit der Leistung", leistung.Fehler, StringComparison.Ordinal);
        Assert.Contains("Preismenge", preismenge.Fehler, StringComparison.Ordinal);
    }

    [Fact]
    public void Preisfindung_nimmt_den_juengsten_Eintrag_bis_zum_Stichtag()
    {
        Assert.Null(Energiekosten.Gueltig(Preise, Energieart.Strom, new DateOnly(2025, 12, 31)));
        Assert.Equal(0.24m, Energiekosten.Gueltig(Preise, Energieart.Strom, Jan2026)!.Preis.Betrag);
        Assert.Equal(0.24m, Energiekosten.Gueltig(Preise, Energieart.Strom, new DateOnly(2026, 12, 31))!.Preis.Betrag);
        Assert.Equal(0.26m, Energiekosten.Gueltig(Preise, Energieart.Strom, Jan2027)!.Preis.Betrag);
        Assert.Null(Energiekosten.Gueltig(Preise, Energieart.Gas, Jan2027));
    }

    [Fact]
    public void Je_Stunde_mit_Zerlegung_Preisstand_und_Rechenweg()
    {
        // Strom 2026: Betrieb 24 kW × 1 h × 0,24 = 5,76 €; Bereitschaft 6 kW → 1,44 €.
        // Druckluft: Betrieb 2 kW × 0,31 = 0,62 €; Bereitschaft ohne Angabe = 0.
        // Gas: kein Preis → 0 mit Hinweis.
        Energiebedarf[] bedarf =
        [
            new(Energieart.Strom, new Menge(40m, "KW"), new Menge(24m, "KW"), new Menge(6m, "KW")),
            new(Energieart.Druckluft, new Menge(3m, "KW"), new Menge(2m, "KW"), null),
            new(Energieart.Gas, new Menge(10m, "KW"), null, null),
        ];

        var e = Energiekosten.JeStunde(bedarf, Preise, new DateOnly(2026, 12, 21));

        Assert.Equal(5.76m + 0.62m, e.BetriebEuroJeStunde);
        Assert.Equal(1.44m, e.BereitschaftEuroJeStunde);
        Assert.Equal([Energieart.Strom, Energieart.Gas, Energieart.Druckluft], e.Zeilen.Select(z => z.Art));
        var strom = e.Zeilen[0];
        Assert.Equal(Jan2026, strom.Preis!.GueltigAb);
        Assert.Equal("Strom (Preisstand vom 01.01.2026, 0,24 € je 1 kWh): Betrieb 24 kW × 1 h = 24 kWh → 5,76 €/h; Bereitschaft 6 kW × 1 h = 6 kWh → 1,44 €/h", strom.Rechenweg);
        Assert.Single(e.Hinweise);
        Assert.Contains("Gas", e.Hinweise[0], StringComparison.Ordinal);
        Assert.Contains("21.12.2026", e.Hinweise[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Neuer_Preis_ab_Stichtag_aendert_den_Satz_und_Betrieb_ohne_Angabe_ist_die_Anschlussleistung()
    {
        Energiebedarf[] bedarf = [new(Energieart.Strom, new Menge(10m, "KW"), null, null)];

        var alt = Energiekosten.JeStunde(bedarf, Preise, new DateOnly(2026, 6, 1));
        var neu = Energiekosten.JeStunde(bedarf, Preise, Jan2027);

        Assert.Equal(2.4m, alt.BetriebEuroJeStunde);
        Assert.Equal(2.6m, neu.BetriebEuroJeStunde);
        Assert.Equal(0m, neu.BereitschaftEuroJeStunde);
        Assert.EndsWith("(Betrieb ohne Angabe: Anschlussleistung)", neu.Zeilen[0].Rechenweg, StringComparison.Ordinal);
    }

    [Fact]
    public void Ohne_Bedarf_ist_alles_null_und_ohne_Hinweis()
    {
        var e = Energiekosten.JeStunde([], Preise, Jan2027);

        Assert.Empty(e.Zeilen);
        Assert.Equal(0m, e.BetriebEuroJeStunde);
        Assert.Empty(e.Hinweise);
    }

    private static readonly Gen<decimal> Leistung =
        from a in Gen.Choose(0, 200_000)
        select a / 1000m;

    private static readonly Gen<Energiebedarf[]> Bedarf =
        from strom in Leistung
        from gas in Leistung
        from luft in Leistung
        from einheit in Gen.Elements("W", "KW")
        select new Energiebedarf[]
        {
            new(Energieart.Strom, new Menge(strom + 1m, einheit), new Menge(strom, einheit), new Menge(strom / 4m, einheit)),
            new(Energieart.Gas, new Menge(gas + 1m, einheit), new Menge(gas, einheit), null),
            new(Energieart.Druckluft, new Menge(luft + 1m, einheit), null, new Menge(luft / 2m, einheit)),
        };

    [Property]
    public Property Zerlegung_ist_die_Summe_und_nie_negativ() =>
        Prop.ForAll(Bedarf.ToArbitrary(), b =>
        {
            var e = Energiekosten.JeStunde(b, Preise, Jan2027);
            return e.BetriebEuroJeStunde == e.Zeilen.Sum(z => z.BetriebEuroJeStunde)
                && e.BereitschaftEuroJeStunde == e.Zeilen.Sum(z => z.BereitschaftEuroJeStunde)
                && e.Zeilen.All(z => z.BetriebEuroJeStunde >= z.BereitschaftEuroJeStunde && z.BereitschaftEuroJeStunde >= 0m);
        });

    [Property]
    public Property Kosten_sind_unabhaengig_von_W_oder_kW() =>
        Prop.ForAll(Leistung.ToArbitrary(), p =>
            Energiekosten.Kosten(new Menge(p, "KW"), new Menge(1m, "H"), Preise[0].Preis).Wert.Euro
            == Energiekosten.Kosten(new Menge(p * 1000m, "W"), new Menge(60m, "MIN"), Preise[0].Preis).Wert.Euro);

    [Fact]
    public void Regeln_fuer_Preis_und_Bedarf_melden_je_Feld()
    {
        Assert.Empty(Energieregeln.PruefePreis("Strom", Jan2026, 0.24m, 1m, "KWH"));
        var f = Energieregeln.PruefePreis("Wasser", null, -1m, 0m, "KG");
        Assert.Equal(["energieart", "energiepreisEuro", "gueltigAb", "preiseinheit", "preismenge"], f.Keys.Order(StringComparer.Ordinal));
        Assert.Contains("energieart", Energieregeln.PruefePreis("1", Jan2026, 1m, 1m, "KWH").Keys);

        Assert.Empty(Energieregeln.PruefeBedarf([("Strom", "KW", 40m, 24m, 6m), ("Gas", "W", 500m, null, null)]));
        var b = Energieregeln.PruefeBedarf([("Strom", "KW", 40m, 50m, 60m), ("Strom", "KWH", 1m, null, null), (null, "KW", 0m, null, null), ("Gas", "KW", 10m, 5m, 6m)]);
        Assert.Contains("energiebedarf[0].leistungBetrieb", b.Keys);
        Assert.Contains("energiebedarf[1].energieart", b.Keys);
        Assert.Contains("energiebedarf[1].einheit", b.Keys);
        Assert.Contains("energiebedarf[2].energieart", b.Keys);
        Assert.Contains("energiebedarf[2].anschlussleistung", b.Keys);
        Assert.Contains("energiebedarf[3].leistungBereitschaft", b.Keys);
        Assert.Contains("höchstens 100.000.000 W", Energieregeln.PruefeBedarf([("Strom", "W", 200_000_000m, null, null)])["energiebedarf[0].anschlussleistung"], StringComparison.Ordinal);
    }
}
