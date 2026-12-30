using TwErp.Fertigung.Contracts;
using TwErp.Fertigung.Domain;

namespace TwErp.Fertigung.Tests;

/// <summary>Von Hand gerechnet: Konzept Fertigung 13 Nr. 9 (27 Zuschnitte zu 2,85 kg = 76,95 kg) und die Fälle rund um Teilmengen und Reste.</summary>
public sealed class MaterialregelTests
{
    private static readonly Materialsoll Soll = new(27m, 76.95m, "STK", true);

    private static Chargenmenge Charge(decimal frei, decimal masse = 200m) => new(masse, "KG", masse, frei);

    [Fact]
    public void Nr9_ein_Zuschnitt_mehr_als_gerechnet()
    {
        var ist = Materialregel.VonHand(Soll, 28m, Charge(200m))!;
        Assert.Equal(79.8m, ist.MasseKg);
        Assert.Equal(new Materialabweichung(2.85m, 3.70m), Materialregel.Abweichung(76.95m, ist.MasseKg));
        Assert.Null(Materialregel.Abweichung(null, 5m));
        Assert.Equal(new Materialabweichung(-76.95m, -100m), Materialregel.Abweichung(76.95m, 0m));
    }

    [Fact]
    public void Scan_ordnet_den_Bedarf_zu_und_danach_nichts_mehr()
    {
        Assert.Equal(new Einsatzmenge(27m, "STK", 76.95m, false), Materialregel.Vorschlag(Soll, 0m, 0m, Charge(200m)));
        Assert.Null(Materialregel.Vorschlag(Soll, 27m, 76.95m, Charge(123.05m)));
    }

    /// <summary>30 kg reichen für 10 ganze Zuschnitte (28,5 kg); die zweite Charge deckt die übrigen 17 (48,45 kg).</summary>
    [Fact]
    public void Zwei_Chargen_teilen_sich_den_Bedarf_in_ganzen_Zuschnitten()
    {
        Assert.Equal(new Einsatzmenge(10m, "STK", 28.5m, false), Materialregel.Vorschlag(Soll, 0m, 0m, Charge(30m)));
        Assert.Equal(new Einsatzmenge(17m, "STK", 48.45m, false), Materialregel.Vorschlag(Soll, 10m, 28.5m, Charge(500m)));
        Assert.Null(Materialregel.Vorschlag(Soll, 0m, 0m, Charge(2.8m)));
        Assert.Null(Materialregel.Vorschlag(Soll, 0m, 0m, Charge(0m)));
    }

    [Fact]
    public void Ohne_Gewicht_zaehlt_dieselbe_Einheit_sonst_die_ganze_Charge()
    {
        // 40 von 100 Stück einer Charge von 25 kg = 10 kg.
        Assert.Equal(new Einsatzmenge(40m, "STK", 10m, false), Materialregel.Vorschlag(new(40m, null, "STK", false), 0m, 0m, new(100m, "STK", 25m, 25m)));
        // Meter gegen Kilogramm lässt sich nicht rechnen: Die freie Hälfte der Charge gehört zum Auftrag.
        Assert.Equal(new Einsatzmenge(50m, "KG", 50m, false), Materialregel.Vorschlag(new(12m, null, "M", false), 0m, 0m, Charge(50m, 100m)));
        Assert.Null(Materialregel.VonHand(new(12m, null, "M", false), 3m, Charge(50m)));
        Assert.Equal(12.5m, Materialregel.VonHand(new(0m, null, "KG", false), 12.5m, Charge(50m))!.MasseKg);
    }

    [Fact]
    public void Mehr_als_frei_ist_wird_genannt() =>
        Assert.Equal((true, false), (Materialregel.VonHand(Soll, 11m, Charge(30m))!.Ueber, Materialregel.VonHand(Soll, 10m, Charge(28.5m))!.Ueber));

    /// <summary>Für wie viele Stück das Zugeordnete reicht, bei 2,85 kg je Zuschnitt.</summary>
    [Theory]
    [InlineData(28.5, 0, 30, 10)]
    [InlineData(76.95, 0, 27, 27)]
    [InlineData(76.94, 0, 27, 26)]
    [InlineData(200, 0, 27, 27)]
    [InlineData(0, 0, 27, 0)]
    // 85,5 kg eingesetzt, 11,8 kg zurück: 73,7 kg sind weniger als ein Sechstel unter dem Bedarf von 85,5 kg.
    [InlineData(85.5, 11.8, 30, 30)]
    // 59,2 kg zurück: 26,3 kg reichen mit der Toleranz (31,56 kg) für 11 Stück zu 2,85 kg.
    [InlineData(85.5, 59.2, 30, 11)]
    public void Zugeordnetes_Material_reicht_fuer_so_viele_Stueck(double kg, double rest, int stueck, int erwartet) =>
        Assert.Equal(erwartet, Materialregel.Gedeckt(n => new(n, n * 2.85m, "STK", true), stueck, null, (decimal)kg, (decimal)rest));

    [Fact]
    public void Gedeckt_rechnet_in_der_Einheit_der_Position_wenn_das_Gewicht_fehlt()
    {
        // Vier Teile je Zuschnitt, zwei Zuschnitte da: acht Teile.
        Assert.Equal(8, Materialregel.Gedeckt(n => new((n + 3) / 4, (n + 3) / 4 * 5m, "STK", true), 30, null, 10m, 0m));
        // Zwei Schrauben je Teil, 40 da: 20 Teile. In einer anderen Einheit lässt es sich nicht rechnen, also fragt niemand.
        Assert.Equal(20, Materialregel.Gedeckt(n => new(n * 2m, null, "STK", false), 30, 40m, 0m, 0m));
        Assert.Equal(30, Materialregel.Gedeckt(n => new(n * 2m, null, "M", false), 30, null, 3m, 0m));
        // Granulat in Kilogramm: 0,5 kg je Teil.
        Assert.Equal(20, Materialregel.Gedeckt(n => new(n * 0.5m, null, "KG", false), 30, 10m, 10m, 0m));
    }

    [Fact]
    public void Rest_mindert_den_Einsatz_nur_soweit_er_eingesetzt_war()
    {
        // Platte 100 kg, 77 kg zugeordnet, 23 kg frei: 20 kg Rest waren nie eingesetzt; bei 30 kg kommen 7 kg aus dem Einsatz zurück.
        Assert.Equal(0m, Materialregel.Restabzug(20m, 23m, 77m));
        Assert.Equal(7m, Materialregel.Restabzug(30m, 23m, 77m));
        // Ganze Charge zugeordnet: Der Rest zählt voll zurück.
        Assert.Equal(12.5m, Materialregel.Restabzug(12.5m, 0m, 50m));
        Assert.Null(Materialregel.Restabzug(101m, 23m, 77m));
        // Überbuchte Charge: Frei ist nichts, nicht weniger als nichts.
        Assert.Equal(5m, Materialregel.Restabzug(5m, -3m, 53m));
    }

    [Theory]
    [InlineData("500 × 300 × 20 mm", 800, 400, 20, null)]
    [InlineData("500 × 300 × 20", 310, 505, 20.4, null)]
    [InlineData("20 × 500 × 300", 505, 310, 20, null)]
    [InlineData("500 × 300 × 20", 800, 400, 19.6, "19,6 mm dick, gebraucht werden 20 mm.")]
    [InlineData("500 × 300 × 20", 499, 400, 20, "499 × 400 mm groß, gebraucht werden 500 × 300 mm.")]
    [InlineData("500 × 300 × 20", 1200, 299.5, 20, "1.200 × 299,5 mm groß, gebraucht werden 500 × 300 mm.")]
    [InlineData("nach Zeichnung", 1, 1, 1, null)]
    [InlineData(null, 1, 1, 1, null)]
    public void Platte_passt_auch_gedreht_aber_nie_duenner(string? noetig, double l, double b, double d, string? text) =>
        Assert.Equal(text, Materialregel.ZuKlein(noetig, true, (decimal)l, (decimal)b, (decimal)d));

    [Fact]
    public void Stange_muss_lang_genug_sein()
    {
        Assert.Null(Materialregel.ZuKlein("Ø 40 × 32", false, 32m, null, null));
        Assert.Equal("31 mm lang, gebraucht werden 32 mm.", Materialregel.ZuKlein("Ø 40 × 32", false, 31m, null, null));
        Assert.Null(Materialregel.ZuKlein("Ø 40 × 32", false, null, null, null));
        Assert.Null(Materialregel.ZuKlein("Ø 40", false, 5m, null, null));
    }

    [Fact]
    public void Nur_3_1_und_3_2_muessen_am_Material_haengen()
    {
        static string? Verlangt(string? klartext, params string[] werte) => Materialregel.VerlangtesZeugnis(werte.Select(w => new Kundenforderung("Zeugnis", w, "")), klartext);
        Assert.Equal("3.1", Verlangt(null, "A31Charge"));
        Assert.Equal("3.2", Verlangt("3.1 je Lieferung", "A32Lieferung"));
        Assert.Equal("3.1", Verlangt("3.1 je Lieferung"));
        Assert.Null(Verlangt("2.2 je Lieferung", "W22Lieferung"));
        Assert.Null(Verlangt("Norm 13.1", "Keins"));
        Assert.Null(Materialregel.VerlangtesZeugnis([new("Rezyklat", "A31", "")], null));
        Assert.True(Materialregel.ZeugnisGenuegt("3.1", ["W22", "A32"]));
        Assert.True(Materialregel.ZeugnisGenuegt("3.1", ["A31"]));
        Assert.False(Materialregel.ZeugnisGenuegt("3.2", ["A31"]));
        Assert.False(Materialregel.ZeugnisGenuegt("3.1", ["W22", "Konformitaet"]));
    }

    [Theory]
    [InlineData("C45 (1.0503)", "1.0503", true)]
    [InlineData("1.0503", "1.0503", true)]
    [InlineData("pom-c", "POM-C", true)]
    [InlineData("POM-C", "POM", false)]
    [InlineData("1.4301", "1.0503", false)]
    [InlineData(null, "1.0503", false)]
    public void Werkstoff(string? position, string? charge, bool gleich) => Assert.Equal(gleich, Materialregel.GleicherWerkstoff(position, charge));

    /// <summary>Gleich wie oft geteilt, zurückgelegt und wieder gescannt wird: Einsatz plus Reste ergeben nie mehr als die Charge.</summary>
    [Fact]
    public void Einsatz_und_Reste_ueberschreiten_die_Charge_nie()
    {
        var zufall = new Random(4711);
        for (var lauf = 0; lauf < 500; lauf++)
        {
            var masse = zufall.Next(1, 4000) / 10m;
            decimal einsatz = 0m, reste = 0m;
            for (var schritt = 0; schritt < 12; schritt++)
            {
                var frei = masse - einsatz - reste;
                if (zufall.Next(2) == 0)
                {
                    var je = zufall.Next(1, 90) / 7m;
                    var soll = zufall.Next(1, 40);
                    if (Materialregel.Vorschlag(new(soll, soll * je, "STK", zufall.Next(2) == 0), 0m, einsatz, new(masse, "KG", masse, frei)) is { } v)
                    {
                        Assert.True(v.MasseKg > 0m);
                        einsatz += v.MasseKg;
                    }
                }
                else
                {
                    var rest = zufall.Next(1, 500) / 10m;
                    if (Materialregel.Restabzug(rest, frei, einsatz) is { } abzug)
                    {
                        (einsatz, reste) = (einsatz - abzug, reste + rest);
                    }
                    else
                    {
                        Assert.True(rest > frei + einsatz);
                    }
                }
                Assert.InRange(einsatz, 0m, masse + 0.01m);
                Assert.InRange(einsatz + reste, 0m, masse + (0.002m * 12));
            }
        }
    }
}
