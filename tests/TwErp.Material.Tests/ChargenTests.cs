using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Kernel.Mengen;
using TwErp.Material.Contracts;
using TwErp.Material.Domain;

namespace TwErp.Material.Tests;

/// <summary>Rezyklatanteil, Rezyklatsperre, Chargenmasse und Nummern: von Hand gerechnete Referenzfälle (Konzept 8, Paket B).</summary>
public class ChargenTests
{
    private static readonly Abnehmer OhneRezyklat = new("K1", "Kunde ohne Regenerat", Rezyklatvorgabe.KeinRezyklat);

    private static Rezyklatweg Rechne(Chargenstufe stufe, Rezyklatart artikel, decimal? eingabe, params Elternanteil[] eltern)
    {
        var r = Rezyklatrechnung.Rechne(stufe, artikel, eltern, eingabe);
        Assert.True(r.Ok, r.Fehler);
        return r.Wert;
    }

    [Fact]
    public void Pressung_aus_80_kg_Neuware_und_20_kg_Mahlgut_hat_20_Prozent_mit_Rechenweg()
    {
        // (80 × 0 + 20 × 100) ÷ 100 = 20 %
        var weg = Rechne(Chargenstufe.Pressung, Rezyklatart.Rezyklat, null, new Elternanteil("26-1", Chargenstufe.Zukauf, 80m, 0m), new("26-2", Chargenstufe.Mahlgut, 20m, 100m));
        Assert.Equal(20m, weg.AnteilProzent);
        Assert.Equal((100m, 20m, "Gewichtet"), (weg.SummeMasseKg, weg.SummeRezyklatKg, weg.Art));
        Assert.Equal("Σ(m · a) ÷ Σ m = (80 kg × 0 % + 20 kg × 100 %) ÷ 100 kg = 20 kg Regenerat ÷ 100 kg = 20 %", weg.Text);
        Assert.Equal([0m, 20m], weg.Zeilen.Select(z => z.RezyklatKg));
    }

    [Fact]
    public void Zuschnitt_erbt_20_Prozent_Mahlgut_aus_Neuware_ist_100_Zukauf_traegt_Eingabe_oder_Kennzeichen()
    {
        Assert.Equal(20m, Rechne(Chargenstufe.Zuschnitt, Rezyklatart.Rezyklat, null, new Elternanteil("26-3", Chargenstufe.Platte, 27.9m, 20m)).AnteilProzent);
        var mahlgut = Rechne(Chargenstufe.Mahlgut, Rezyklatart.Mahlgut, null, new Elternanteil("26-11", Chargenstufe.Platte, 43m, 0m));
        Assert.Equal((100m, "Mahlgut"), (mahlgut.AnteilProzent, mahlgut.Art));
        // Direkt zurückgeführter Anguss: Mahlgut-Artikel in einer anderen Stufe zählt ebenfalls 100 %.
        Assert.Equal(100m, Rechne(Chargenstufe.Mischung, Rezyklatart.Mahlgut, null, new Elternanteil("26-12", Chargenstufe.Pressung, 2m, 0m)).AnteilProzent);
        Assert.Equal(12.5m, Rechne(Chargenstufe.Zukauf, Rezyklatart.Rezyklat, 12.5m).AnteilProzent);
        Assert.Equal((100m, "Kennzeichen"), (Rechne(Chargenstufe.Zukauf, Rezyklatart.Rezyklat, null).AnteilProzent, Rechne(Chargenstufe.Zukauf, Rezyklatart.Rezyklat, null).Art));
        Assert.Equal(0m, Rechne(Chargenstufe.Zukauf, Rezyklatart.Neuware, null).AnteilProzent);
    }

    [Theory]
    [InlineData(Chargenstufe.Zukauf, Rezyklatart.Neuware, 5.0, false, "Neuware (Sorte REIN)")]
    [InlineData(Chargenstufe.Pressung, Rezyklatart.Neuware, null, true, "Neuware (Sorte REIN) und nimmt keine Charge mit Regenerat an: 50 % aus 26-2.")]
    [InlineData(Chargenstufe.Pressung, Rezyklatart.Rezyklat, 5.0, true, "aus den Eltern-Chargen berechnet")]
    [InlineData(Chargenstufe.Mahlgut, Rezyklatart.Mahlgut, 100.0, false, "Mahlgut zählt immer")]
    [InlineData(Chargenstufe.Zukauf, Rezyklatart.Rezyklat, 100.5, false, "zwischen 0 und 100 %")]
    [InlineData(Chargenstufe.Zukauf, Rezyklatart.Rezyklat, -1.0, false, "zwischen 0 und 100 %")]
    public void Unzulaessige_Anteile_melden_Klartext(Chargenstufe stufe, Rezyklatart artikel, double? eingabe, bool mitEltern, string meldung)
    {
        Elternanteil[] eltern = mitEltern ? [new("26-1", Chargenstufe.Zukauf, 1m, 0m), new("26-2", Chargenstufe.Mahlgut, 1m, 100m)] : [];
        var r = Rezyklatrechnung.Rechne(stufe, artikel, eltern, eingabe is { } e ? (decimal)e : null);
        Assert.False(r.Ok);
        Assert.Contains(meldung, r.Fehler, StringComparison.Ordinal);
    }

    [Fact]
    public void Bezugsmasse_null_oder_Anteil_ausserhalb_ist_ein_Fehler()
    {
        Assert.False(Rezyklatrechnung.Rechne(Chargenstufe.Mischung, Rezyklatart.Rezyklat, [new("x", Chargenstufe.Zukauf, 0m, 0m)], null).Ok);
        Assert.False(Rezyklatrechnung.Rechne(Chargenstufe.Mischung, Rezyklatart.Rezyklat, [new("x", Chargenstufe.Zukauf, 1m, 101m)], null).Ok);
    }

    [Fact]
    public void KeinRezyklat_weist_Zuschnitt_ab_nennt_Mahlgut_und_laesst_reine_Kette_zu()
    {
        var zuschnitt = new Rezyklatknoten("26-6", Chargenstufe.Zuschnitt, Rezyklatart.Rezyklat, 20m, true);
        List<Rezyklatknoten> vorfahren =
        [
            new("26-1", Chargenstufe.Zukauf, Rezyklatart.Neuware, 0m, false),
            new("26-2", Chargenstufe.Mahlgut, Rezyklatart.Mahlgut, 100m, false),
            new("26-3", Chargenstufe.Pressung, Rezyklatart.Rezyklat, 20m, true),
        ];
        var befund = Rezyklatregel.PruefeCharge(OhneRezyklat, zuschnitt, vorfahren);
        Assert.False(befund.Zulaessig);
        Assert.Equal(["26-2"], befund.Ursachen);
        Assert.Equal("Gesperrt für Kunde ohne Regenerat (kein Regenerat): Charge 26-6 enthält 20 % Regenerat aus 26-2.", befund.Begruendung);

        var rein = Rezyklatregel.PruefeCharge(OhneRezyklat, new("26-12", Chargenstufe.Zuschnitt, Rezyklatart.Neuware, 0m, true), [new("26-1", Chargenstufe.Zukauf, Rezyklatart.Neuware, 0m, false)]);
        Assert.True(rein.Zulaessig);
        Assert.Empty(rein.Ursachen);
        Assert.True(Rezyklatregel.PruefeCharge(OhneRezyklat with { Vorgabe = Rezyklatvorgabe.Keine }, zuschnitt, vorfahren).Zulaessig);
        // Kennzeichen genügt: Rezyklat-Sorte mit 0 % (z. B. Anfahrware aus Neuware) ist trotzdem gesperrt.
        var schwarz = Rezyklatregel.PruefeCharge(OhneRezyklat, new("26-20", Chargenstufe.Platte, Rezyklatart.Rezyklat, 0m, true), [new("26-1", Chargenstufe.Zukauf, Rezyklatart.Neuware, 0m, false)]);
        Assert.False(schwarz.Zulaessig);
        Assert.Equal(["26-20"], schwarz.Ursachen);
    }

    [Fact]
    public void Artikelpruefung_nach_Kennzeichen()
    {
        Assert.True(Rezyklatregel.PruefeArtikel(OhneRezyklat, "30000001", Rezyklatart.Neuware).Zulaessig);
        var rc = Rezyklatregel.PruefeArtikel(OhneRezyklat, "30000003", Rezyklatart.Rezyklat);
        Assert.False(rc.Zulaessig);
        Assert.Equal(["30000003"], rc.Ursachen);
        Assert.Contains("Mahlgut", Rezyklatregel.PruefeArtikel(OhneRezyklat, "10000005", Rezyklatart.Mahlgut).Begruendung, StringComparison.Ordinal);
        Assert.True(Rezyklatregel.PruefeArtikel(OhneRezyklat with { Vorgabe = Rezyklatvorgabe.Keine }, "30000003", Rezyklatart.Rezyklat).Zulaessig);
    }

    private static readonly Artikelumrechnung KgBasis = new("KG", []);

    [Fact]
    public void Zuschnitt_aus_Mass_und_Dichte_nicht_gewogen()
    {
        // 500 × 300 × 20 mm × 0,93 g/cm³ ÷ 10⁶ = 2,79 kg/Stk; 10 Stk = 27,9 kg
        var m = Chargenmassen.Rechne(Halbzeugform.Platte, new Masse(20m), 0.93m, KgBasis, new Menge(10m, "STK"), 500m, 300m, null, null);
        Assert.True(m.Ok, m.Fehler);
        Assert.Equal((27.9m, "Berechnet"), (m.Wert.MasseKg, m.Wert.Herkunft));
        Assert.Equal("500 × 300 × 20 mm × 0,93 g/cm³ ÷ 10⁶ = 2,79 kg/Stk; 10 Stk × 2,79 kg = 27,9 kg", m.Wert.Rechenweg);
        var gewogen = Chargenmassen.Rechne(Halbzeugform.Platte, new Masse(20m), 0.93m, KgBasis, new Menge(10m, "STK"), 500m, 300m, null, 28m);
        Assert.Contains("aus Maß und Dichte berechnet (27,9 kg)", gewogen.Fehler, StringComparison.Ordinal);
        // Eigene Dicke an der Charge übersteuert die Artikeldicke: 500 × 300 × 10 × 0,93 ÷ 10⁶ = 1,395 kg
        Assert.Equal(1.395m, Chargenmassen.Rechne(Halbzeugform.Platte, new Masse(20m), 0.93m, KgBasis, new Menge(1m, "STK"), 500m, 300m, 10m, null).Wert.MasseKg);
    }

    [Fact]
    public void Stangenabschnitt_Umrechnung_und_Handeingabe()
    {
        // Ø 40: π/4 · 1600 · 7,85 ÷ 1 000 = 9,8646 kg/m; 120 mm ⇒ 1,18376 kg je Stück, 50 Stk ⇒ 59,188 kg
        var abschnitt = Chargenmassen.Rechne(Halbzeugform.StangeRund, new Masse(40m), 7.85m, KgBasis, new Menge(50m, "STK"), 120m, null, null, null);
        Assert.Equal(59.188m, Math.Round(abschnitt.Wert.MasseKg, 3));
        var umrechnung = new Artikelumrechnung("KG", [new Bruecke("M", 1m, 9.8646m)]);
        var meter = Chargenmassen.Rechne(Halbzeugform.StangeRund, new Masse(40m), 7.85m, umrechnung, new Menge(36m, "M"), null, null, null, null);
        Assert.Equal((355.1256m, "Umrechnung"), (meter.Wert.MasseKg, meter.Wert.Herkunft));
        Assert.Equal("36 m × 9,8646 kg/m = 355,1256 kg (Umrechnung des Artikels)", meter.Wert.Rechenweg);
        Assert.Equal(0.5m, Chargenmassen.Rechne(Halbzeugform.Granulat, new Masse(), 0m, KgBasis, new Menge(500m, "G"), null, null, null, null).Wert.MasseKg);
        var teil = Chargenmassen.Rechne(Halbzeugform.Teil, new Masse(), 0m, new Artikelumrechnung("STK", []), new Menge(5m, "STK"), null, null, null, 3.5m);
        Assert.Equal((3.5m, "Eingegeben"), (teil.Wert.MasseKg, teil.Wert.Herkunft));
        Assert.Contains("Länge und Breite", Chargenmassen.Rechne(Halbzeugform.Teil, new Masse(), 0m, new Artikelumrechnung("STK", []), new Menge(5m, "STK"), null, null, null, null).Fehler, StringComparison.Ordinal);
        Assert.False(Chargenmassen.Rechne(Halbzeugform.Teil, new Masse(), 0m, KgBasis, new Menge(0m, "KG"), null, null, null, null).Ok);
        Assert.False(Chargenmassen.Rechne(Halbzeugform.Platte, new Masse(20m), 0.93m, KgBasis, new Menge(1m, "STK"), -5m, 300m, null, null).Ok);
    }

    [Fact]
    public void Bezugsmasse_Masseeinheit_anteilig_Umrechnung_Eingabe()
    {
        var u = new Artikelumrechnung("KG", [new Bruecke("M", 1m, 9.8646m)]);
        Assert.Equal(1.5m, Chargenmassen.Bezug(new Menge(1500m, "G"), new Menge(2m, "STK"), 141.825m, u, null).Wert);
        Assert.Equal(70.9125m, Chargenmassen.Bezug(new Menge(1m, "STK"), new Menge(2m, "STK"), 141.825m, u, null).Wert);
        Assert.Equal(64.1199m, Chargenmassen.Bezug(new Menge(6.5m, "M"), new Menge(355.1256m, "KG"), 355.1256m, u, null).Wert);
        Assert.Equal(3m, Chargenmassen.Bezug(new Menge(1m, "M2"), new Menge(1m, "STK"), 1m, u, 3m).Wert);
        Assert.False(Chargenmassen.Bezug(new Menge(1m, "M2"), new Menge(1m, "STK"), 1m, u, null).Ok);
        Assert.False(Chargenmassen.Bezug(new Menge(0m, "KG"), new Menge(1m, "KG"), 1m, u, null).Ok);
        Assert.False(Chargenmassen.Bezug(new Menge(1m, "KG"), new Menge(1m, "KG"), 1m, u, 0m).Ok);
    }

    [Fact]
    public void Nummernvorschlag_und_Nummernregel()
    {
        Assert.Equal(9, Chargenregeln.HoechsteLaufnummer(2026, ["26-000001", "26-000009", "25-000100", "26-abc", "26-0000001", "26-00007"]));
        Assert.Equal(0, Chargenregeln.HoechsteLaufnummer(2027, ["26-000009"]));
        Assert.Equal("27-000001", TwErp.Kernel.Nummern.Nummernformat.Formatieren(Chargenregeln.Nummernformat, 2027, 1));
        Assert.Null(Chargenregeln.NummerFehler("26-000001"));
        Assert.NotNull(Chargenregeln.NummerFehler("26 1"));
        Assert.NotNull(Chargenregeln.NummerFehler("26/1"));
        Assert.NotNull(Chargenregeln.NummerFehler(" "));
        Assert.NotNull(Chargenregeln.NummerFehler(new string('9', 21)));
        Assert.Equal(("Zugang", "Mahlgut", "Produktion"), (Chargentexte.Herkunft(Chargenstufe.Zukauf).ToString(), Chargentexte.Herkunft(Chargenstufe.Mahlgut).ToString(), Chargentexte.Herkunft(Chargenstufe.Zuschnitt).ToString()));
        Assert.Equal("Reststück", Chargentexte.Stufe(Chargenstufe.Reststueck));
    }
}
