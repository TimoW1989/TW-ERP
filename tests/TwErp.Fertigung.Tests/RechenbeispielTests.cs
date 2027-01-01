using TwErp.Fertigung.Contracts;
using TwErp.Fertigung.Domain;
using TwErp.Kalkulation.Domain;
using TwErp.Kernel.Mengen;
using Materialbedarf = TwErp.Fertigung.Domain.Materialbedarf;

namespace TwErp.Fertigung.Tests;

/// <summary>Von Hand gerechnete Beispiele aus dem Konzept Fertigung, Abschnitt 13. Ausgangslage: Los 100, 2 Einstellteile, 3 % Ausschuss.</summary>
public sealed class RechenbeispielTests
{
    private static readonly int Fertigungsmenge = Losrechnung.Fertigungsmenge(100, 2, 3m);

    /// <summary>Ein Werktag in der Mitte der Woche; an ihm hängt keine Rechnung.</summary>
    private static DateTimeOffset Um(int stunde, int minute, int tag = 0) => new DateTimeOffset(2027, 3, 10, 0, 0, 0, TimeSpan.Zero).AddDays(tag).AddHours(stunde).AddMinutes(minute);

    [Fact]
    public void Nr1_Fertigungsmenge() => Assert.Equal(105, Fertigungsmenge);

    [Fact]
    public void Nr2_Sollzeit_Drehen() => Assert.Equal(297m, Zeitrechnung.Soll(45m, 2.4m, Fertigungsmenge));

    [Fact]
    public void Nr3_Sollzeit_Fraesen_je_Aufspannung() => Assert.Equal(192m, Zeitrechnung.Soll(30m, 6m, Fertigungsmenge, 4));

    [Fact]
    public void Nr4_Istzeit_Drehen_ohne_Pause()
    {
        var schicht = new Arbeitsfenster(Um(6, 0), Um(14, 0), Um(9, 0), Um(9, 15));
        var ist = Zeitrechnung.Ist(Um(7, 10), Um(12, 40), [schicht]);
        Assert.Equal(315m, ist);
        Assert.Equal(new Zeitabweichung(18m, 6.06m), Zeitrechnung.Abweichung(297m, ist));
    }

    [Fact]
    public void Nr5_Ausschussquote_und_Eingang_des_naechsten_Gangs()
    {
        var drehen = new Mengenstand(101, 4, 0, 0);
        Assert.Equal(3.81m, Mengenregeln.Ausschussquote(drehen));
        Assert.Equal(101, Mengenregeln.Offen(Fertigungsmenge, drehen.Gut, Mengenstand.Leer));
    }

    [Fact]
    public void Nr6_Soll_bei_gemeldeter_Menge()
    {
        var soll = Zeitrechnung.Soll(30m, 6m, new Mengenstand(98, 3, 0, 0).Summe, 4);
        Assert.Equal(186m, soll);
        Assert.Equal(19m, Zeitrechnung.Abweichung(soll, 205m).Minuten);
        Assert.Equal(10.2m, Math.Round(Zeitrechnung.Abweichung(soll, 205m).Prozent!.Value, 1));
        Assert.Equal(13m, Zeitrechnung.Abweichung(192m, 205m).Minuten);
    }

    [Fact]
    public void Nr7_Fehlmenge()
    {
        Assert.Equal(5, Mengenregeln.Nachfertigung(100, 98, 0m, 2, 3m));
        Assert.Equal(0, Mengenregeln.Nachfertigung(100, 98, 5m, 2, 3m));
        Assert.Equal(0, Mengenregeln.Nachfertigung(100, 95, 5m, 2, 3m));
        Assert.NotEqual(0, Mengenregeln.Nachfertigung(100, 94, 5m, 2, 3m));
    }

    /// <summary>100 bestellt: 97 gut → 3. Mit 2 Einstellteilen und 3 % werden 105 gefertigt; davon 4 Ausschuss bleiben 101 → nichts. Mehr als bestellt fehlt nie. 5 % weniger angenommen: 100 × 0,95 = 95 reicht, bei 94 fehlen 6, nicht 1.</summary>
    [Theory]
    [InlineData(100, 97, 0, 3)]
    [InlineData(21, 18, 0, 3)]
    [InlineData(100, 101, 0, 0)]
    [InlineData(100, 100, 0, 0)]
    [InlineData(100, 110, 0, 0)]
    [InlineData(100, 95, 5, 0)]
    [InlineData(100, 94, 5, 6)]
    [InlineData(100, 0, 0, 100)]
    public void Fehlmenge_ist_was_zur_Auftragsmenge_fehlt(int menge, int gut, int unterlieferung, int fehlt) => Assert.Equal(fehlt, Mengenregeln.Fehlmenge(menge, gut, unterlieferung));

    [Fact]
    public void Nr8_Teillos_kostet_ein_zweites_Ruesten()
    {
        var (rest, eil, ganz) = (Zeitrechnung.Soll(30m, 6m, 61, 4), Zeitrechnung.Soll(30m, 6m, 40, 4), Zeitrechnung.Soll(30m, 6m, 101, 4));
        Assert.Equal((126m, 90m, 186m), (rest, eil, ganz));
        Assert.Equal(30m, rest + eil - ganz);
    }

    [Fact]
    public void Nr9_Materialbedarf()
    {
        var kg = 50m * 30m * 2m * 0.95m / 1000m;
        Assert.Equal(2.85m, kg);
        Assert.Equal(new Materialbedarf(27m, 76.95m), Mengenregeln.Zuschnitte(Fertigungsmenge, 4, kg, 0m));
        Assert.Equal(3.70m, Math.Round(((28m * kg) - 76.95m) / 76.95m * 100m, 2));
    }

    [Fact]
    public void Nr10_Umlage_nach_Flaeche() => Assert.Equal([54m, 27m, 9m], Zeitrechnung.Umlage(90m, [12m, 6m, 2m]));

    [Fact]
    public void Nr11_Umlage_nach_Sollzeit() => Assert.Equal([14.6875m, 23.5m, 8.8125m], Zeitrechnung.Umlage(47m, [12.5m, 20m, 7.5m]));

    [Fact]
    public void Nr12_Personenzeit() => Assert.Equal(157.5m, Zeitrechnung.Personenzeit(315m, 0.5m));

    [Fact]
    public void Nr13_Auftrag_gesamt() => Assert.Equal(new Zeitabweichung(31m, 6.34m), Zeitrechnung.Abweichung(297m + 192m, 315m + 205m));

    /// <summary>
    /// Kalkulation und Fertigung rechnen dieselbe Sollzeit, sonst wäre jede Nachkalkulation falsch. Beide teilen sich den Rechenweg; deshalb stehen Menge und Zeiten (17 min + Anzahl × 1,3 min je Teil,
    /// Zuschnitt und Aufspannung) von Hand gerechnet da. Verglichen nur miteinander fiele ein gemeinsamer Fehler nicht auf.
    /// </summary>
    [Theory]
    [InlineData(1, 0, 0, 1, 1, 1, 18.3, 18.3, 18.3)]
    [InlineData(100, 2, 3, 4, 4, 105, 153.5, 52.1, 52.1)] // 27 Zuschnitte
    [InlineData(7, 1, 12.5, 3, 5, 9, 28.7, 20.9, 19.6)] // 0,875 Ausschuss → 1; 3 Zuschnitte, 2 Aufspannungen
    [InlineData(999, 10, 0.1, 8, 6, 1010, 1330, 182.1, 236.7)] // 0,999 Ausschuss → 1; 127 Zuschnitte, 169 Aufspannungen
    public void Rechnet_wie_die_Kalkulation(int los, int einstell, double ausschuss, int jeZuschnitt, int jeAufspannung, int erwartet, double jeTeilMin, double jeZuschnittMin, double jeAufspannungMin)
    {
        var menge = Rechenkern.Fertigungsmenge(los, einstell, (decimal)ausschuss);
        Assert.Equal((erwartet, erwartet), (menge, Losrechnung.Fertigungsmenge(los, einstell, (decimal)ausschuss)));
        foreach (var (bezug, je, soll) in new[] { (Zeitbezug.JeTeil, 1, jeTeilMin), (Zeitbezug.JeZuschnitt, jeZuschnitt, jeZuschnittMin), (Zeitbezug.JeAufspannung, jeAufspannung, jeAufspannungMin) })
        {
            var gang = new Arbeitsgang("0010", "Sägen", 17m, 1.3m, 60m, Zeitbezug: bezug, TeileJeAufspannung: bezug == Zeitbezug.JeAufspannung ? jeAufspannung : null);
            Assert.Equal((decimal)soll, 17m + (Rechenkern.Laufmenge(gang, [menge], jeZuschnitt) * 1.3m));
            Assert.Equal((decimal)soll, Zeitrechnung.Soll(17m, 1.3m, menge, je));
        }
    }

    [Fact]
    public void Ueber_das_Schichtende_ruht_ein_bemannter_Vorgang()
    {
        Arbeitsfenster[] tage = [new(Um(6, 0), Um(14, 0)), new(Um(6, 0, 1), Um(14, 0, 1))];
        Assert.Equal(120m, Zeitrechnung.Ist(Um(13, 0), Um(7, 0, 1), tage));
        Assert.Equal(18m * 60m, Zeitrechnung.Ist(Um(13, 0), Um(7, 0, 1), tage, mannlos: true));
    }

    [Fact]
    public void Wer_laenger_bleibt_bekommt_die_Zeit()
    {
        Arbeitsfenster[] tage = [new(Um(6, 0), Um(14, 0)), new(Um(6, 0, 1), Um(14, 0, 1))];
        Assert.Equal(90m, Zeitrechnung.Ist(Um(13, 0), Um(14, 30), tage));
        Assert.Equal(60m, Zeitrechnung.Ist(Um(5, 30), Um(6, 30), tage));
        Assert.Equal(60m, Zeitrechnung.Ist(Um(20, 0), Um(21, 0), tage));
        Assert.Equal(0m, Zeitrechnung.Ist(Um(7, 0), Um(7, 0), tage));
        Assert.Equal(60m, Zeitrechnung.Ist(Um(7, 0), Um(8, 0), []));
    }
}
