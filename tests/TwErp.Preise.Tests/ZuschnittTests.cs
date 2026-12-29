using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Kernel.Mengen;
using TwErp.Preise.Contracts;
using TwErp.Preise.Domain;

namespace TwErp.Preise.Tests;

/// <summary>Zuschnitt nach Maß: Ausgangsplatte, Zwischenstärke, ganze Zuschnitte, Mindestpreis (Konzept Preise, Abschnitt 11; Konzept Platten, Abschnitte 2, 3 und 7).</summary>
public class ZuschnittTests
{
    private static readonly DateOnly Maerz = new(2027, 3, 15);
    private static readonly Zuschnittanfrage Mass = new(1000m, 500m, Werkstoff: "PE1000", Sorte: "REIN");

    private static Platte Platte(string nummer, decimal dicke, string? farbe = "natur", bool pressblank = false, bool neuware = true, decimal? laenge = 3000m, decimal? breite = 1250m) =>
        new(nummer, dicke, farbe, pressblank, neuware, laenge, breite);

    /// <summary>1.000 × 500 mm aus <paramref name="dicke"/> mm: 100 × 50 × Dicke in cm × 0,93.</summary>
    private static Preisartikel Zuschnitt(decimal dicke) =>
        new("30000009", null, "PE1000", "REIN", "Platte", "natur", "Gehobelt", dicke, new("STK", [new("KG", 100m * 50m * dicke / 10m * 0.93m / 1000m, 1m), new("M2", 0.5m, 1m)]), NachMass: true);

    private static Preisblatt Liste(params Blattzeile[] zeilen) => new("500000", 1, null, "EUR", new(2026, 1, 1), null, zeilen);

    private static readonly Blattzeile Kilopreis = new(1, null, null, new("PE1000", "REIN", "Platte", null, null, 20, 30), "KG", 1m, [new(0, 6.80m), new(100, 6.20m)]);

    [Fact]
    public void Beispiel_8_Zwischenstaerke_kostet_wie_die_Platte_davor()
    {
        // 23 mm gibt es nicht; die nächste Platte ist 25 mm. 11,625 kg × 6,80 = 79,05 €; × 4 = 316,20 € wie bei 25 mm. Mit 23 mm wären es 10,695 kg und 72,73 €.
        var z = Mass with { StaerkeMm = 23m };
        var platte = Zuschnittregeln.Waehle([Platte("3", 30m), Platte("1", 20m), Platte("2", 25m)], z);
        Assert.Equal("2", platte?.Nummer);
        var p = Preisfindung.Finde(new(Maerz, new(4, "STK"), Zuschnitt(platte!.DickeMm)), [Liste(Kilopreis)]).Preis!;
        Assert.Equal((79.05m, 316.20m, 46.5m), (p.Betrag, p.Positionswert, p.GewichtKg));

        var h = Assert.Single(Zuschnittregeln.Hinweise(new("2", 25m, 23m, 2m, 4, 1, 0, 11.625m, 42.78m, null), platte, z));
        Assert.Equal((Preishinweisart.Zwischenstaerke, false, "23 mm entstehen aus 25 mm: 2 mm Abtrag, zusammen auf beiden Seiten, an 4 Zuschnitten. Bezahlt werden 25 mm."), (h.Art, h.Warnung, h.Text));
    }

    [Fact]
    public void Ausgangsplatte_ist_die_duennste_die_reicht()
    {
        var z = Mass with { StaerkeMm = 20m };
        Assert.Equal("2", Zuschnittregeln.Waehle([Platte("1", 19.9m), Platte("3", 25m), Platte("2", 20m)], z)?.Nummer);
        Assert.Null(Zuschnittregeln.Waehle([Platte("1", 19.9m)], z));
        // Pressblank wird weder gehobelt noch ungefragt genommen.
        Assert.Equal("3", Zuschnittregeln.Waehle([Platte("1", 20m, pressblank: true), Platte("3", 25m)], z)?.Nummer);
        Assert.Equal("1", Zuschnittregeln.Waehle([Platte("1", 20m, pressblank: true), Platte("3", 20m)], z with { Oberflaeche = "Pressblank" })?.Nummer);
        Assert.Null(Zuschnittregeln.Waehle([Platte("1", 25m, pressblank: true)], z with { Oberflaeche = "Pressblank" }));
        // Bei gleicher Dicke: passendes Format, dann Neuware, dann die kleinere Nummer.
        Assert.Equal("9", Zuschnittregeln.Waehle([Platte("1", 20m, laenge: 900m, breite: 900m), Platte("9", 20m)], z)?.Nummer);
        Assert.Equal("9", Zuschnittregeln.Waehle([Platte("1", 20m, neuware: false), Platte("9", 20m)], z)?.Nummer);
        Assert.Equal("1", Zuschnittregeln.Waehle([Platte("9", 20m), Platte("1", 20m)], z)?.Nummer);
        Assert.Equal("9", Zuschnittregeln.Waehle([Platte("1", 20m), Platte("9", 20m, farbe: "Schwarz")], z with { Farbe = "schwarz" })?.Nummer);
        // Vorgegebene Dicke gilt genau.
        Assert.Equal("3", Zuschnittregeln.Waehle([Platte("2", 20m), Platte("3", 25m)], z with { AusgangsdickeMm = 25m })?.Nummer);
        Assert.Null(Zuschnittregeln.Waehle([Platte("2", 20m)], z with { AusgangsdickeMm = 25m }));
    }

    [Fact]
    public void Verlangte_Neuware_ist_bindend_und_der_Vorschlag_nimmt_die_schwarze_Platte_aus_REIN()
    {
        // Lager wie in der Vorführung: Regenerat schwarz, Neuware natur, Neuware schwarz und eine Sorte mit Zusatz.
        Platte regenerat = Platte("30000003", 20m, "schwarz", neuware: false) with { Sorte = "Schwarz" };
        Platte[] lager = [Platte("30000001", 20m) with { Sorte = "REIN" }, regenerat, Platte("30000020", 20m, "schwarz") with { Sorte = "REIN EL" }, Platte("30000039", 20m, "schwarz", laenge: 2050m, breite: 1020m) with { Sorte = "REIN" }];
        var z = Mass with { Sorte = "Schwarz", StaerkeMm = 20m, Rezyklat = "Neuware" };
        Assert.Null(Zuschnittregeln.Waehle([regenerat], z));
        Assert.Equal("30000003", Zuschnittregeln.Waehle([regenerat], z with { Rezyklat = null })?.Nummer);
        Assert.Null(Zuschnittregeln.Waehle([Platte("1", 20m)], z with { Rezyklat = "Rezyklat" }));
        Assert.Equal("30000039", Zuschnittregeln.Alternative(lager, z, "schwarz")?.Nummer);
        // 2.100 mm passen nicht auf 2.050 × 1.020: dann die andere schwarze Neuware. Eine verlangte Farbe wird nie getauscht.
        Assert.Equal("30000020", Zuschnittregeln.Alternative(lager, z with { LaengeMm = 2100m }, "schwarz")?.Nummer);
        Assert.Null(Zuschnittregeln.Alternative(lager, z with { Farbe = "blau" }, "schwarz"));
        Assert.Null(Zuschnittregeln.Alternative([regenerat], z, "schwarz"));

        // Eine vorgegebene Platte, die etwas anderem Verlangten widerspricht.
        Assert.Equal("Die Platte 30000003 ist Regenerat, verlangt ist Neuware.", Zuschnittregeln.Widerspruch(regenerat, "PE1000", z));
        Assert.Equal("Die Platte 30000003 ist Schwarz, verlangt ist REIN.", Zuschnittregeln.Widerspruch(regenerat, "PE1000", z with { Sorte = "REIN" }));
        Assert.Equal("Die Platte 30000003 ist schwarz, verlangt ist blau.", Zuschnittregeln.Widerspruch(regenerat, "PE1000", z with { Farbe = "blau" }));
        Assert.Equal("Die Platte 30000003 ist PE500, verlangt ist PE1000.", Zuschnittregeln.Widerspruch(regenerat, "PE500", z));
        Assert.Null(Zuschnittregeln.Widerspruch(regenerat, "PE1000", z with { Rezyklat = "Rezyklat", Farbe = "Schwarz" }));
        Assert.Null(Zuschnittregeln.Widerspruch(regenerat, "PE1000", new(1m, 1m)));
        Assert.Contains("rezyklat", Zuschnittregeln.Pruefe(z with { Rezyklat = "Mahlgut" }, false).Keys);
    }

    [Property]
    public Property Eine_ausdruecklich_verlangte_Angabe_wird_nie_uebergangen() => Prop.ForAll(
        (from platten in (from d in Gen.Choose(1, 4)
                          from f in Gen.Elements("natur", "schwarz")
                          from neu in ArbMap.Default.GeneratorFor<bool>()
                          from press in ArbMap.Default.GeneratorFor<bool>()
                          from nr in Gen.Choose(1, 99)
                          select Platte($"{nr}", d * 10m, f, press, neu) with { Sorte = neu ? "REIN" : "Schwarz" }).ArrayOf()
         from verlangt in Gen.Elements("Neuware", "Rezyklat")
         from farbe in Gen.Elements<string?>(null, "natur", "schwarz")
         from oberflaeche in Gen.Elements<string?>(null, "Gehobelt", "Pressblank")
         from staerke in Gen.Choose(1, 40)
         select (platten, z: Mass with { StaerkeMm = staerke, Farbe = farbe, Oberflaeche = oberflaeche, Rezyklat = verlangt })).ToArbitrary(), x =>
        new[] { Zuschnittregeln.Waehle(x.platten, x.z), Zuschnittregeln.Alternative(x.platten, x.z, "schwarz") }.OfType<Platte>().All(p =>
            p.Neuware == (x.z.Rezyklat == "Neuware") && (x.z.Farbe is null || p.Farbe == x.z.Farbe) && p.Pressblank == (x.z.Oberflaeche == "Pressblank") && p.DickeMm >= x.z.StaerkeMm));

    [Theory]
    [InlineData(50, 4, 13, 2)] // Konzept Platten: 50 ÷ 4 = 12,5 → 13; 13 × 4 = 52, 2 frei.
    [InlineData(52, 4, 13, 0)]
    [InlineData(1, 6, 1, 5)]
    [InlineData(7, 1, 7, 0)]
    public void Ganze_Zuschnitte(int teile, int je, int zuschnitte, int frei) => Assert.Equal((zuschnitte, frei), Zuschnittregeln.Anzahl(teile, je));

    [Fact]
    public void Eingaben_und_Hinweise()
    {
        Assert.Equal(["laengeMm", "breiteMm", "teileJeZuschnitt", "werkstoff", "staerkeMm"], Zuschnittregeln.Pruefe(new(0, -1, TeileJeZuschnitt: 0), false).Keys);
        Assert.Empty(Zuschnittregeln.Pruefe(new(1000, 500), true));
        Assert.Contains("ausgangsdickeMm", Zuschnittregeln.Pruefe(new(1000, 500, AusgangsdickeMm: 20), true).Keys);
        Assert.Equal("30 mm lassen sich nicht aus 25 mm hobeln.", Zuschnittregeln.Pruefe(Mass with { StaerkeMm = 30, AusgangsdickeMm = 25 }, false)["staerkeMm"]);
        Assert.NotNull(Zuschnittregeln.Verhaeltnis(18, 20, pressblank: true));
        Assert.Null(Zuschnittregeln.Verhaeltnis(20, 20, pressblank: true));

        static Zuschnittangabe Angabe(decimal staerke) => new("1", 30m, staerke, 30m - staerke, 1, 1, 0, 1m, 1m, null);
        // Genau 10 mm sind noch kein Grund zum Pressen, wie in der Kalkulation.
        Assert.DoesNotContain(Zuschnittregeln.Hinweise(Angabe(20m), Platte("1", 30m), Mass), h => h.Art == Preishinweisart.AbtragGross);
        Assert.Contains(Zuschnittregeln.Hinweise(Angabe(19.9m), Platte("1", 30m), Mass), h => h is { Art: Preishinweisart.AbtragGross, Warnung: true });
        Assert.Contains(Zuschnittregeln.Hinweise(Angabe(30m), Platte("1", 30m, laenge: 999m, breite: 999m), Mass), h => h.Art == Preishinweisart.Plattenformat);
        // Quer passt er.
        Assert.Empty(Zuschnittregeln.Hinweise(Angabe(30m), Platte("1", 30m, laenge: 500m, breite: 1000m), Mass));
    }

    [Fact]
    public void Preise_fuer_die_ganze_Platte_gelten_nicht_fuer_den_Zuschnitt()
    {
        var stueck = new Blattzeile(2, "30000009", null, null, "STK", 1m, [new(0, 500m)]);
        var fall = new Preisfall(Maerz, new(4, "STK"), Zuschnitt(25m));
        Assert.Equal(79.05m, Preisfindung.Finde(fall, [Liste(Kilopreis, stueck)]).Preis!.Betrag);
        Assert.Contains("nur einen Preis je Stk", Preisfindung.Finde(fall, [Liste(stueck with { Nr = 1 })]).KeinPreis, StringComparison.Ordinal);
        // Ein m²-Preis des Plattenartikels schon: 0,5 m² × 150 = 75,00 €.
        Assert.Equal(75m, Preisfindung.Finde(fall, [Liste(Kilopreis, stueck with { Basis = "M2", Staffel = [new(0, 150m)] })]).Preis!.Betrag);
        Assert.Contains("PE1000", Preisfindung.Finde(fall with { Artikel = Zuschnitt(50m) with { Nummer = "" } }, [Liste(Kilopreis)]).KeinPreis, StringComparison.Ordinal);
    }

    [Fact]
    public void Mindestpreis_hebt_den_Positionswert()
    {
        // 1 Stk: 79,05 € < 90 €. 2 Stk: 158,10 € > 90 €.
        var liste = Liste(Kilopreis with { Mindestpreis = 90m });
        var fall = new Preisfall(Maerz, new(1, "STK"), Zuschnitt(25m));
        var e = Preisfindung.Finde(fall, [liste]);
        Assert.Equal((79.05m, 90m, 90m), (e.Preis!.Betrag, e.Preis.Positionswert, e.Preis.Mindestpreis));
        Assert.Equal("Mindestpreis je Position: 90,00 € statt 79,05 €.", Assert.Single(e.Hinweise).Text);
        Assert.Equal("90,00 €", e.Rechenweg[^1].Ergebnis);
        var zwei = Preisfindung.Finde(fall with { Menge = new(2, "STK") }, [liste]).Preis!;
        Assert.Equal((158.10m, null), (zwei.Positionswert, zwei.Mindestpreis));
        // Genau erreicht ist nicht angehoben.
        Assert.Null(Preisfindung.Finde(fall, [Liste(Kilopreis with { Mindestpreis = 79.05m })]).Preis!.Mindestpreis);
    }

    [Fact]
    public void Zuschlag_im_Preis_steht_vor_der_Rundung()
    {
        // (6,80 + 0,35) × 11,625 = 83,11875 → 83,12 €; auf 5 Cent 83,10 €. 2 %: 79,05 × 1,02 = 80,631 → 80,63 €.
        var fall = new Preisfall(Maerz, new(1, "STK"), Zuschnitt(25m));
        var kg = new Zuschlagsregel(Zuschlagsart.Materialteuerung, Zuschlagsbezug.JeKg, 0.35m, null, null, new(2026, 1, 1), ImBeleg: false);
        var e = Preisfindung.Finde(fall, [Liste(Kilopreis)], teuerung: kg);
        Assert.Equal((83.11875m, 83.12m), (e.Preis!.Ungerundet, e.Preis.Betrag));
        Assert.EndsWith("mit Materialteuerungszuschlag", e.Preis.Herkunft.Text, StringComparison.Ordinal);
        Assert.Contains(e.Rechenweg, s => s.Bezeichnung == "Materialteuerungszuschlag");
        Assert.Equal(83.10m, Preisfindung.Finde(fall, [Liste(Kilopreis)], rundung: Rundungsstufe.FuenfCent, teuerung: kg).Preis!.Betrag);
        Assert.Equal(80.63m, Preisfindung.Finde(fall, [Liste(Kilopreis)], teuerung: kg with { Bezug = Zuschlagsbezug.Prozent, Wert = 2m }).Preis!.Betrag);
        // Als Belegzeile oder mit 0 bleibt der Preis, wie er ist.
        Assert.Equal(79.05m, Preisfindung.Finde(fall, [Liste(Kilopreis)], teuerung: kg with { ImBeleg = true }).Preis!.Betrag);
        Assert.Equal(79.05m, Preisfindung.Finde(fall, [Liste(Kilopreis)], teuerung: kg with { Wert = 0m }).Preis!.Betrag);
        // Fremdwährung: kein Zuschlag in Euro, aber ein Hinweis.
        var chf = Preisfindung.Finde(fall, [Liste(Kilopreis) with { Waehrung = "CHF" }], teuerung: kg);
        Assert.Equal(79.05m, chf.Preis!.Betrag);
        Assert.Contains(chf.Hinweise, h => h is { Art: Preishinweisart.ZuschlagFehlt, Warnung: true });
    }

    [Theory]
    [InlineData(34, 1, 34)]
    [InlineData(14, 4, 53)] // 13 × 4 = 52 Teile kommen noch aus 13 Zuschnitten
    [InlineData(1, 4, 1)]
    public void Kleinste_Zahl_von_Teilen_zu_ganzen_Zuschnitten(int zuschnitte, int je, int teile)
    {
        Assert.Equal(teile, Zuschnittregeln.KleinsteTeile(zuschnitte, je));
        Assert.Equal(zuschnitte, Zuschnittregeln.Anzahl(teile, je).Zuschnitte);
    }

    [Fact]
    public void Nach_der_Oberflaeche_wird_gefragt_sobald_pressblank_infrage_kommt()
    {
        var z = Mass with { StaerkeMm = 20m };
        Platte[] beide = [Platte("1", 20m), Platte("5", 20m, pressblank: true), Platte("2", 25m)];
        Assert.True(Zuschnittregeln.OberflaecheOffen(beide, z));
        Assert.True(Zuschnittregeln.OberflaecheOffen([beide[1]], z));
        Assert.True(Zuschnittregeln.OberflaecheOffen(beide, z with { StaerkeMm = null, AusgangsdickeMm = 20m }));
        Assert.False(Zuschnittregeln.OberflaecheOffen(beide, z with { Oberflaeche = "Gehobelt" }));
        Assert.False(Zuschnittregeln.OberflaecheOffen(beide, z with { Oberflaeche = "Pressblank" }));
        // Zwischenstärke, andere Dicke, andere Farbe oder vorgegebene dickere Platte: nur gehobelt möglich.
        Assert.False(Zuschnittregeln.OberflaecheOffen(beide, z with { StaerkeMm = 18m }));
        Assert.False(Zuschnittregeln.OberflaecheOffen([beide[0], beide[2]], z));
        Assert.False(Zuschnittregeln.OberflaecheOffen(beide, z with { Farbe = "schwarz" }));
        Assert.False(Zuschnittregeln.OberflaecheOffen(beide, z with { AusgangsdickeMm = 25m }));
    }

    [Theory]
    [InlineData("Gehobelt", null, false, "Gehobelt")]
    [InlineData("Pressblank", null, false, "Pressblank")]
    [InlineData("Pressblank", "Pressblank", false, "Pressblank")]
    [InlineData(null, "Pressblank", false, "Pressblank")]
    [InlineData(null, null, true, "Gehobelt")]
    [InlineData("Gehobelt", null, true, "Gehobelt")]
    [InlineData(null, null, false, null)] // nicht geraten
    [InlineData("Gehobelt", "Pressblank", false, null)]
    [InlineData("Pressblank", "Gehobelt", false, null)]
    [InlineData("Pressblank", null, true, null)]
    [InlineData(null, "Pressblank", true, null)]
    public void Oberflaeche_steht_fest_oder_der_Grund(string? platte, string? wunsch, bool gehobelt, string? erwartet)
    {
        var (oberflaeche, grund) = Zuschnittregeln.Oberflaeche("Platte", platte, wunsch, gehobelt);
        Assert.Equal(erwartet, oberflaeche);
        Assert.Equal(erwartet is null, grund is not null);
        Assert.Equal((null, null), Zuschnittregeln.Oberflaeche("Blech", null, null, false));
    }

    [Fact]
    public void Pressblank_und_gehobelt_haben_eigene_Preise()
    {
        // 1.000 × 500 × 20 mm = 9,3 kg. Gehobelt 9,3 × 6,80 = 63,24 €; pressblank 9,3 × 6,10 = 56,73 €.
        var liste = Liste(Kilopreis with { Gruppe = Kilopreis.Gruppe! with { Oberflaeche = "Gehobelt" } },
            Kilopreis with { Nr = 2, Gruppe = Kilopreis.Gruppe with { Oberflaeche = "Pressblank" }, Staffel = [new(0, 6.10m)] });
        decimal? Preis(string oberflaeche) => Preisfindung.Finde(new(Maerz, new(1, "STK"), Zuschnitt(20m) with { Oberflaeche = oberflaeche }), [liste]).Preis?.Betrag;
        Assert.Equal((63.24m, 56.73m), (Preis("Gehobelt"), Preis("Pressblank")));
    }

    [Fact]
    public void Naechste_Dicke_ist_die_duennste_gehobelte_darueber()
    {
        Platte P(decimal dicke, bool pressblank = false, string farbe = "natur") => new($"P{dicke}", dicke, farbe, pressblank, true, null, null);
        Platte[] platten = [P(40m), P(20m), P(22m, pressblank: true), P(25m, farbe: "schwarz"), P(30m)];
        Assert.Equal([25m, 30m, null], new[] { Zuschnittregeln.NaechsteDicke(platten, 20m, null), Zuschnittregeln.NaechsteDicke(platten, 20m, "natur"), Zuschnittregeln.NaechsteDicke(platten, 40m, null) });
    }

    [Fact]
    public void Ware_nennt_alles_was_feststeht_und_erfindet_nichts()
    {
        // 1,0 × 0,5 m = 0,5 m²; 10.000 cm³ × 18/20 × 0,93 = 8,37 kg.
        var w = new Zuschnittware("PE1000", "REIN", "natur", "Neuware", 1000m, 500m, 18m, 0.2m, "Gehobelt", "Gefast", 4m, 0m, 8.37m, "");
        var voll = Zuschnittregeln.Ware(w);
        Assert.Equal(("PE1000 REIN natur, Neuware, 1.000 × 500 × 18 ± 0,2 mm, gehobelt, Kanten gefast", 0.5m), (voll.Text, voll.FlaecheJeStueckM2));
        Assert.Equal("PE1000, 1.000 × 500 × 18 mm, pressblank", Zuschnittregeln.Ware(w with { Sorte = null, Farbe = null, Rezyklat = null, DickentoleranzMm = null, Kante = null, Oberflaeche = "Pressblank" }).Text);
        Assert.Equal("PE1000, 1.000 × 500 (DIN ISO 2768-m) × 18 −0/+4 mm, pressblank", Zuschnittregeln.Ware(w with { Sorte = null, Farbe = null, Rezyklat = null, DickentoleranzMm = 4m, DickentoleranzMinusMm = 0m, LaengeBreiteNorm = "DIN ISO 2768-m", Kante = null, Oberflaeche = "Pressblank" }).Text);
        Assert.Equal(["dickentoleranzMm"], Zuschnittregeln.Pruefe(Mass with { StaerkeMm = 20, DickentoleranzMm = 0, DickentoleranzMinusMm = 0 }, false).Keys);
        Assert.Empty(Zuschnittregeln.Pruefe(Mass with { StaerkeMm = 20, DickentoleranzMm = 0, DickentoleranzMinusMm = 0.4m }, false));
        Assert.Equal(["oberflaeche", "kante", "dickentoleranzMm"], Zuschnittregeln.Pruefe(Mass with { StaerkeMm = 20, Oberflaeche = "poliert", Kante = "rund", DickentoleranzMm = 20 }, false).Keys);
    }
}
