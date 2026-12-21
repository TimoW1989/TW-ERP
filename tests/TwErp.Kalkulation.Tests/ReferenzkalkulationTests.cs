using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;

namespace TwErp.Kalkulation.Tests;

/// <summary>
/// Referenzkalkulationen des Rechenkerns (Regelwerk 2), von Hand nachgerechnet (Konzept Kalkulation-Ausbau 3.7).
/// Ändert eine neue Version einen dieser Beträge, ist das ein Fehler, bis jemand die Referenz bewusst neu festlegt.
/// </summary>
public class ReferenzkalkulationTests
{
    private static readonly string[] HkZeilen = ["30", "40", "41", "42", "50", "60", "70"];

    private static Schemazeile Zeile(Kalkulationsergebnis e, string zeile) => e.Schema.Single(s => s.Zeile == zeile);

    private static decimal Vier(decimal x) => Math.Round(x, 4, MidpointRounding.AwayFromZero);

    // ---------- Distanzbuchse, 500 Stk, Preiseinheit 100 ----------

    private readonly Kalkulationsergebnis _buchse = Rechenkern.Berechne(Beispielkalkulation.Distanzbuchse(500));

    [Theory]
    [InlineData("10", 61.3628)]   // 500 × 0,122726 €
    [InlineData("20", 4.9090)]    // MGK 8 %
    [InlineData("30", 66.2718)]
    [InlineData("40", 66.4500)]   // 45 min / 60 × (52 + 0,60 + 36) €/h
    [InlineData("41", 512.8333)]  // 500 × 0,85 min / 60 × (52 + 2,40 + 36 × 0,5) €/h
    [InlineData("42", 0)]
    [InlineData("50", 60.0000)]   // Programmierung umgelegt
    [InlineData("60", 110.0000)]  // max(26 kg × 0,95 €; 85 €) + 25 € Transport
    [InlineData("70", 11.0000)]
    [InlineData("80", 826.5551)]
    [InlineData("90", 74.3900)]
    [InlineData("100", 49.5933)]
    [InlineData("110", 950.5384)]
    [InlineData("120", 114.0646)]
    [InlineData("130", 21.7266)]  // 2 % im Hundert
    [InlineData("140", 1086.3296)]
    public void Distanzbuchse_Schemazeilen_je_Staffelmenge_ungerundet(string zeile, double erwartet)
    {
        var z = Zeile(_buchse, zeile);
        Assert.Equal((decimal)erwartet, Vier(z.Exakt));
        Assert.Equal(Rechenkern.Cent(z.Exakt), z.Betrag);
    }

    [Fact]
    public void Distanzbuchse_Belegwert_je_Preiseinheit_und_Positionswert()
    {
        Assert.Equal(100, _buchse.Preiseinheit);
        Assert.Equal(217.27m, _buchse.PreisJePreiseinheit);   // 1.086,3296 × 100 / 500 = 217,2659
        Assert.Equal(1086.35m, _buchse.Positionswert);        // 217,27 × 5
        Assert.Equal(0.02m, Math.Round(_buchse.RundungPreiseinheit, 2));
        Assert.Null(_buchse.PreiseinheitVorschlag);
    }

    [Fact]
    public void Distanzbuchse_Mindestpreis_greift_und_steht_als_Hinweis_ohne_Betrag()
    {
        var verzinken = _buchse.Arbeitsgaenge.Single(a => a.Fremd);

        Assert.True(verzinken.MindestpreisGreift);
        Assert.Equal(110m, verzinken.Fremdkosten);
        Assert.Contains(_buchse.Hinweise, h => h.Contains("Mindestpreis greift", StringComparison.Ordinal) && !h.Contains('€'));
    }

    [Fact]
    public void Distanzbuchse_Spannbacken_separat_mit_Zuschlag_ausserhalb_des_Stueckpreises()
    {
        var separat = Assert.Single(_buchse.EinmalkostenSeparat);

        Assert.Equal(Einmalkostenart.Werkzeug, separat.Art);
        Assert.Equal(180m, separat.BetragEuro);
        Assert.Equal(18m, separat.ZuschlagEuro);
        Assert.Equal(198.00m, separat.Angebotswert);
        Assert.Equal(198.00m, _buchse.EinmalkostenSeparatSumme);
        Assert.DoesNotContain(_buchse.Schema, z => z.Zeile == "150");
    }

    [Theory]
    [InlineData(100, 363.2710, 477.4419, 477.44, 477.44)]
    [InlineData(500, 826.5551, 1086.3296, 217.27, 1086.35)]
    // Konzept 3.7 nannte 1.405,6602/1.847,4391 und 6.216,7010/8.170,5214 (Material je Stück gerundet gerechnet);
    // ungerundet nachgerechnet: Material 1.000 × 0,13254361 = 132,5436, Laufen 1.000 × 0,85 / 60 × 72,40 = 1.025,6667.
    [InlineData(1000, 1405.6603, 1847.4392, 184.74, 1847.40)]
    [InlineData(5000, 6216.7014, 8170.5218, 163.41, 8170.50)]
    public void Distanzbuchse_Staffel(int menge, double hk, double vk, double preis, double position)
    {
        var stufe = Rechenkern.Staffel(Beispielkalkulation.Distanzbuchse(), [menge]).Single();

        Assert.Equal(((decimal)hk, (decimal)vk), (Vier(stufe.Herstellkosten), Vier(stufe.VerkaufspreisExakt)));
        Assert.Equal((decimal)preis, stufe.PreisJePreiseinheit);
        Assert.Equal((decimal)position, stufe.Positionswert);
    }

    [Fact]
    public void Distanzbuchse_5000_Stk_rechnet_Verzinken_ueber_dem_Mindestpreis()
    {
        var stufe = Rechenkern.Staffel(Beispielkalkulation.Distanzbuchse(), [5000]).Single();

        // 5.000 × 0,052 kg × 0,95 €/kg = 247 € + 25 € Transport
        Assert.Equal(272.00m, stufe.Fremdkosten);
    }

    // ---------- Konsole 3 mm: centgleich zu Regelwerk 1 bei 50 Stk ----------

    [Fact]
    public void Konsole_50_Stk_bleibt_centgleich_zum_bisherigen_Preis()
    {
        var e = Rechenkern.Berechne(Beispielkalkulation.Konsole(50));

        Assert.Equal(1251.6512m, Vier(e.VerkaufspreisExakt));    // 25,0330 € je Stück
        Assert.Equal(25.03m, e.PreisJePreiseinheit);
        Assert.Equal(1251.50m, e.Positionswert);
        Assert.Equal(952.3433m, Vier(e.Herstellkosten));
    }

    [Theory]
    [InlineData("10", 232.0000)]   // 4,64 × 50
    [InlineData("20", 18.5600)]
    [InlineData("40", 92.6667)]    // (15×145 + 5×58 + 25×95 + 10×72) / 60
    [InlineData("41", 344.6667)]   // 50 × (0,62×145 + 0,8×58 + 1,1×95 + 2,4×72) / 60
    [InlineData("50", 45.0000)]    // Laserprogramm umgelegt
    [InlineData("60", 199.5000)]   // 50 × 3,99
    [InlineData("70", 19.9500)]
    [InlineData("80", 952.3433)]
    public void Konsole_50_Stk_Zeilen(string zeile, double erwartet)
    {
        var e = Rechenkern.Berechne(Beispielkalkulation.Konsole(50));
        Assert.Equal((decimal)erwartet, Vier(Zeile(e, zeile).Exakt));
    }

    [Fact]
    public void Konsole_1_Stk_rechnet_ohne_Zwischenrundung()
    {
        var e = Rechenkern.Berechne(Beispielkalkulation.Konsole(1));

        // Regelwerk 1 ergab 202,36 € (jede Zeile auf Cent gerundet); ungerundet sind es 202,3477 €.
        Assert.Equal(202.3477m, Vier(e.VerkaufspreisExakt));
        Assert.Equal(202.35m, e.PreisJePreiseinheit);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(50)]
    [InlineData(100)]
    [InlineData(500)]
    public void Konsole_Staffel_bleibt_ausser_bei_1_Stk_centgleich_zu_Regelwerk_1(int menge)
    {
        var neu = Rechenkern.Berechne(Beispielkalkulation.Konsole(menge));
        var alt = Regelwerk1.Schnappschuss(Beispielkalkulation.Konsole(menge), DateTimeOffset.UnixEpoch);

        Assert.Equal(alt.VerkaufspreisJeStueck, neu.PreisJePreiseinheit);
    }

    [Fact]
    public void Konsole_Arbeitsgangliste_mit_Ruest_und_Laufkosten_je_Los()
    {
        var e = Rechenkern.Berechne(Beispielkalkulation.Konsole(50));
        var laser = e.Arbeitsgaenge.Single(a => a.Nummer == "0010");

        // Rüsten 15 / 60 × 145 = 36,25 €; Laufen 50 × 0,62 / 60 × 145 = 74,9167 €
        Assert.Equal(36.25m, laser.Ruestkosten);
        Assert.Equal(74.9167m, Vier(laser.Laufkosten));
        Assert.Equal(0.92m, laser.ZeitJeStueckMin);
        Assert.Equal(5, e.Arbeitsgaenge.Count);
        Assert.True(e.Arbeitsgaenge.Single(a => a.Nummer == "0050").Fremd);
    }

    [Fact]
    public void Schema_zeigt_alle_Zeilen_in_Schemareihenfolge()
    {
        var e = Rechenkern.Berechne(Beispielkalkulation.Konsole());
        (string, string, ZeilenArt)[] erwartet =
        [
            ("10", "Materialeinzelkosten", ZeilenArt.Position),
            ("20", "Materialgemeinkosten", ZeilenArt.Position),
            ("30", "Materialkosten", ZeilenArt.Zwischensumme),
            ("40", "Rüstkosten", ZeilenArt.Position),
            ("41", "Laufkosten", ZeilenArt.Position),
            ("42", "Verbrauchsmaterial", ZeilenArt.Position),
            ("50", "Einmalkosten umgelegt", ZeilenArt.Position),
            ("60", "Fremdleistungen", ZeilenArt.Position),
            ("70", "Fremdleistungszuschlag", ZeilenArt.Position),
            ("80", "Herstellkosten", ZeilenArt.Zwischensumme),
            ("90", "Verwaltungsgemeinkosten", ZeilenArt.Position),
            ("100", "Vertriebsgemeinkosten", ZeilenArt.Position),
            ("110", "Selbstkosten", ZeilenArt.Zwischensumme),
            ("120", "Gewinn", ZeilenArt.Position),
            ("130", "Skonto im Hundert", ZeilenArt.Position),
            ("140", "Verkaufspreis Staffelmenge", ZeilenArt.Ergebnis),
        ];

        Assert.Equal(erwartet, e.Schema.Select(z => (z.Zeile, z.Bezeichnung, z.Art)));
        Assert.Equal(Rechenkern.Regelwerk, e.Regelwerk);
    }

    [Fact]
    public void Rechenweg_nennt_Zeiten_und_Saetze_ohne_Zwischenrundung()
    {
        var e = Rechenkern.Berechne(Beispielkalkulation.Konsole(50));

        Assert.StartsWith("0010: 15 min / 60 × (110,00 + 0,00 + 35,00) €/h", Zeile(e, "40").Rechenweg, StringComparison.Ordinal);
        Assert.StartsWith("4,64\u00a0€ je Stk × 50 Stk", Zeile(e, "10").Rechenweg, StringComparison.Ordinal);
        Assert.Equal("8 % von Zeile 10", Zeile(e, "20").Rechenweg);
    }

    [Fact]
    public void Summenzeile_zeigt_die_Rundungsdifferenz_der_angezeigten_Zeilen()
    {
        var e = Rechenkern.Berechne(Beispielkalkulation.Konsole(50));
        var summe = HkZeilen.Sum(z => Zeile(e, z).Betrag);
        var differenz = Zeile(e, "80").Betrag - summe;

        Assert.Equal(differenz == 0m ? null : differenz, Zeile(e, "80").Rundungsdifferenz);
    }

    // ---------- Welle mit Detailkalkulation ----------

    [Fact]
    public void Welle_rechnet_mit_den_Zeiten_aus_dem_Detail_und_Satz_aus_Maschine_und_Lohn()
    {
        var welle = Beispielkalkulation.Welle();
        var e = Rechenkern.Berechne(welle);
        var ag = welle.Arbeitsgaenge.Single();
        var erwartet = (ag.RuestzeitMin * 88m / 60m) + (50 * ag.StueckzeitMin * 88m / 60m);

        Assert.Equal(Vier(erwartet), Vier(e.Fertigungskosten));
        Assert.Equal(50m, ag.MaschinensatzEuro);
        Assert.Equal(38m, ag.LohnsatzEuro);
    }

    [Fact]
    public void Welle_bleibt_innerhalb_eines_Cents_zum_bisherigen_Stueckpreis()
    {
        var welle = Beispielkalkulation.Welle();
        var neu = Rechenkern.Berechne(welle);
        var alt = Regelwerk1.Schnappschuss(welle, DateTimeOffset.UnixEpoch);

        Assert.True(Math.Abs(neu.PreisJePreiseinheit - alt.VerkaufspreisJeStueck) <= 0.01m,
            $"neu {neu.PreisJePreiseinheit}, bisher {alt.VerkaufspreisJeStueck}");
    }
}
