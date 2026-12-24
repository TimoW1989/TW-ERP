using TwErp.Angebot.Domain;
using TwErp.Preise.Contracts;

namespace TwErp.Angebot.Tests;

/// <summary>Zuschläge, Auffüllen, Mindestpreis und Mengenhinweis im Angebot (Konzept Preise, Abschnitt 11, Beispiele 10 bis 14), von Hand gerechnet.</summary>
public class ZuschlagTests
{
    private static readonly Zuschlagssatz Teuerung = new(Zuschlagsart.Materialteuerung, "Materialteuerungszuschlag", Zuschlagsbezug.JeKg, 0.35m, 10);
    private static readonly Zuschlagssatz Energie = new(Zuschlagsart.Energie, "Energiezuschlag", Zuschlagsbezug.Prozent, 2.5m, null);

    private static Belegregeln Regeln(decimal warenwert, IReadOnlyList<Zuschlagszeile> zeilen, IReadOnlyList<Zuschlagssatz> saetze, Mindestauftragssatz? mindest = null) =>
        new(zeilen, warenwert, warenwert + zeilen.Sum(z => z.Betrag), []) { Saetze = saetze, Mindestauftragswert = mindest };

    [Fact]
    public void Auffuellen_und_Energie_zaehlen_in_Summe_und_Steuer()
    {
        // Ein Zuschnitt 79,05; auf 150,00 fehlen 70,95; Energie 2,5 % auf 79,05 = 1,976 → 1,98. Netto 151,98; 19 % = 28,876 → 28,88; Endbetrag 180,86.
        var zeilen = Angebotszuschlaege.Zeilen(Regeln(79.05m, [new(Zuschlagsart.Energie, "Energiezuschlag", "", 1.98m, null), new(Zuschlagsart.Mindermenge, "Mindermengenzuschlag", "", 70.95m, null)], [Energie], new(150m, null))).ToList();
        Assert.Equal(["Energiezuschlag 2,5\u00a0% auf den Warenwert", "Mindermengenzuschlag (Mindestauftragswert 150,00\u00a0€)"], zeilen.Select(z => z.Text));
        Assert.Equal(["Energy surcharge 2.5\u00a0% of the value of goods", "Small order surcharge (minimum order value 150.00\u00a0€)"], zeilen.Select(z => z.TextEn));
        Assert.Equal([false, true], zeilen.Select(z => z.Mindermenge));
        Assert.Equal(new(151.98m, false, 151.98m, 28.88m, 180.86m), Summenregel.Berechne([new([79.05m])], 19m, zeilen.Sum(z => z.Betrag ?? 0m)));
    }

    [Fact]
    public void Materialteuerung_nennt_Satz_und_Position()
    {
        // 4 Stk zu 11,625 kg = 46,5 kg × 0,35 = 16,275 → 16,28; 316,20 + 16,28 = 332,48.
        var zeile = Assert.Single(Angebotszuschlaege.Zeilen(Regeln(316.20m, [new(Zuschlagsart.Materialteuerung, "Materialteuerungszuschlag", "", 16.28m, 10)], [Teuerung])));
        Assert.Equal(("Materialteuerungszuschlag 0,35\u00a0€ je kg zu Position 10", "Material price surcharge 0.35\u00a0€ per kg for item 10", (int?)10), (zeile.Text, zeile.TextEn, zeile.Position));
        Assert.Equal(332.48m, Summenregel.Berechne([new([316.20m])], zuschlaege: 16.28m).Netto);
    }

    [Fact]
    public void Alternative_zaehlt_weder_in_die_Summe_noch_mit_ihrem_Zuschlag_nennt_ihn_aber()
    {
        var satz = Assert.Single(Angebotszuschlaege.AnPositionen(Regeln(316.20m, [new(Zuschlagsart.Materialteuerung, "Materialteuerungszuschlag", "", 16.28m, 10), new(Zuschlagsart.Energie, "Energiezuschlag", "", 7.91m, null)], [Teuerung, Energie])));
        Assert.Equal((Zuschlagsort.Position, "zuzüglich Materialteuerungszuschlag 0,35\u00a0€ je kg = 16,28\u00a0€", null), (satz.Ort, satz.Text, satz.Betrag));
        Assert.Equal(888.50m, Summenregel.Berechne([new([888.50m]), new([316.20m], Zaehlweise.Alternative)]).Netto);
    }

    [Fact]
    public void Staffelangebot_nennt_die_Regeln_als_Text_und_den_Mindestauftragswert_nur_wenn_er_greifen_kann()
    {
        var regeln = Regeln(79.05m, [], [Teuerung, Energie], new(250m, null));
        Assert.Equal(["Materialteuerungszuschlag zu Position 10: 0,35\u00a0€ je kg.", "Energiezuschlag: 2,5\u00a0% auf den Warenwert.",
            "Mindestauftragswert 250,00\u00a0€ netto: Liegt der Warenwert darunter, berechnen wir die Differenz als Mindermengenzuschlag."], Angebotszuschlaege.Saetze(regeln, 79.05m).Select(s => s.Text));
        Assert.All(Angebotszuschlaege.Saetze(regeln, 79.05m), s => Assert.True(s is { Ort: Zuschlagsort.Text, Betrag: null }));
        Assert.Equal(2, Angebotszuschlaege.Saetze(regeln, 250m).Count());
        Assert.Contains("berechnen wir 25,00\u00a0€ Mindermengenzuschlag", Angebotszuschlaege.Saetze(Regeln(79.05m, [], [], new(150m, 25m)), 79.05m).Single().Text, StringComparison.Ordinal);
        // Ohne Summe zählt auch kein Zuschlag.
        Assert.Equal(new(null, true, 720.80m, null, null), Summenregel.Berechne([new([79.05m, 720.80m])], 19m, 70.95m));
    }

    [Theory]
    [InlineData(50, 7, 1, "7.15")] // 50 ÷ 7 = 7,1428 → aufgerundet 7,15; × 7 = 50,05
    [InlineData(50, 4, 1, "12.50")]
    [InlineData(50, 200, 100, "25.00")] // 50 × 100 ÷ 200
    [InlineData(50, 3, 1, "16.67")]
    public void Mindestpreis_wird_zum_Preis_je_Preiseinheit(int mindest, int menge, int preiseinheit, string preis)
    {
        var p = Preisrechnung.FuerMindestpreis(mindest, menge, preiseinheit);
        Assert.Equal(decimal.Parse(preis, System.Globalization.CultureInfo.InvariantCulture), p);
        Assert.InRange(Preisrechnung.Positionswert(p, menge, preiseinheit), mindest, mindest + (0.01m * menge / preiseinheit));
    }

    [Fact]
    public void Mengenhinweis_rechnet_mit_dem_Nachlass_der_Zeile()
    {
        // 11,625 kg je Stück, ab 100 kg 6,20 statt 6,80 €/kg: 8 Stk (93 kg) × 79,05 = 632,40; 9 Stk (104,625 kg) × 72,08 = 648,72: teurer. Bei 6,00 €/kg: 69,75 × 9 = 627,75, gespart 4,65.
        Mengenvorteil neun = new(0, 9m, "STK", 627.75m, 4.65m, "EUR", 104.625m, 9m);
        Assert.Equal([neun], Mengenhinweis.Umrechnen([neun], 632.40m, 1, null));
        // 5 %: 79,05 → 75,0975 → 75,10 × 8 = 600,80; 69,75 → 66,2625 → 66,26 × 9 = 596,34; gespart 4,46.
        Assert.Equal((596.34m, 4.46m), Assert.Single(Mengenhinweis.Umrechnen([neun], 600.80m, 1, 5m).Select(m => (m.Gesamtpreis, m.Ersparnis))));
        // Kostet die Zeile schon weniger, gibt es nichts zu melden.
        Assert.Empty(Mengenhinweis.Umrechnen([neun], 600m, 1, null));
    }
}
