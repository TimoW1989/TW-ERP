using FsCheck.Xunit;
using TwErp.Pruefmittel.Contracts;
using TwErp.Pruefmittel.Domain;

namespace TwErp.Pruefmittel.Tests;

/// <summary>Rechenregeln aus Abschnitt 6.3 des Konzepts Prüfmittel. Alle Erwartungen sind von Hand gerechnet; der Rechenweg steht dabei.</summary>
public sealed class BewertungTests
{
    private const Punkturteil Gut = Punkturteil.Bestanden;
    private const Punkturteil Offen = Punkturteil.NichtEindeutig;
    private const Punkturteil Schlecht = Punkturteil.NichtBestanden;
    private static readonly decimal[] SollMessschraube = [25m, 40m, 50m];

    /// <summary>Referenzfall 1: G = 0,03, U = 0,01, Soll 100,00. Schutzband bestanden bis 0,03 − 0,01 = 0,02.</summary>
    [Theory]
    [InlineData("100.03", "0.03", 100, Gut, Offen)] // genau auf der Grenze
    [InlineData("99.97", "-0.03", 100, Gut, Offen)] // dasselbe mit Minus
    [InlineData("100.04", "0.04", 133, Schlecht, Schlecht)] // 0,04 / 0,03 = 1,333
    [InlineData("99.96", "-0.04", 133, Schlecht, Schlecht)]
    [InlineData("100.02", "0.02", 67, Gut, Gut)] // genau auf dem Schutzband; 0,02 / 0,03 = 0,667
    [InlineData("100.020001", "0.020001", 67, Gut, Offen)] // ein Millionstel darüber
    [InlineData("100.030001", "0.030001", 101, Schlecht, Schlecht)] // 100,003 %: nicht als 100 % anzeigen
    [InlineData("100.029999", "0.029999", 99, Gut, Offen)] // 99,997 %: ebenso wenig
    [InlineData("100", "0", 0, Gut, Gut)]
    public void Messschieber_am_Endmass_100(string ist, string abweichung, int auslastung, Punkturteil einfach, Punkturteil schutzband)
    {
        var e = Bewertung.Punkt(100.00m, D(ist), 0.03m, 0.01m, Entscheidungsregel.Einfach);
        Assert.Equal((D(abweichung), auslastung, einfach), (e.Abweichung, e.Auslastung, e.Urteil));
        Assert.Equal(auslastung == 100, e.GrenzeErreicht);
        var s = Bewertung.Punkt(100.00m, D(ist), 0.03m, 0.01m, Entscheidungsregel.Schutzband);
        Assert.Equal((D(abweichung), auslastung, schutzband), (s.Abweichung, s.Auslastung, s.Urteil));
    }

    /// <summary>Referenzfall 2: Messschraube 25–50, G = 0,004. 0,001/0,004 = 25 %, 0,003/0,004 = 75 %, 0,005/0,004 = 125 %, nach dem Justieren 25, 25 und 50 %.</summary>
    [Fact]
    public void Messschraube_vor_und_nach_dem_Justieren()
    {
        Punktbewertung[] Spalte(params decimal[] ist) => [.. SollMessschraube.Zip(ist, (soll, i) => Bewertung.Punkt(soll, i, 0.004m, 0.001m, Entscheidungsregel.Einfach))];
        var vorgefunden = Spalte(25.001m, 40.003m, 50.005m);
        Assert.Equal([0.001m, 0.003m, 0.005m], vorgefunden.Select(p => p.Abweichung));
        Assert.Equal([25, 75, 125], vorgefunden.Select(p => p.Auslastung));
        Assert.Equal(Schlecht, Bewertung.Gesamt(vorgefunden.Select(p => p.Urteil)));
        var hinterlassen = Spalte(24.999m, 40.001m, 50.002m);
        Assert.Equal([-0.001m, 0.001m, 0.002m], hinterlassen.Select(p => p.Abweichung));
        Assert.Equal([25, 25, 50], hinterlassen.Select(p => p.Auslastung));
        Assert.Equal(Gut, Bewertung.Gesamt(hinterlassen.Select(p => p.Urteil)));
    }

    /// <summary>Referenzfall 4: 1,03 − 1,00 ist mit Gleitkommazahlen 0,030000000000000027 und fiele durch.</summary>
    [Fact]
    public void Dezimal_gerechnet_ist_die_Grenze_genau_getroffen()
    {
        var p = Bewertung.Punkt(1.00m, 1.03m, 0.03m, null, Entscheidungsregel.Einfach);
        Assert.Equal((0.03m, Gut, true), (p.Abweichung, p.Urteil, p.GrenzeErreicht));
        Assert.True(1.03 - 1.00 > 0.03);
    }

    /// <summary>Referenzfall 5: G = 0,02 + 0,00005 · 300 = 0,02 + 0,015 = 0,035. Ein eigener Wert am Messpunkt geht vor.</summary>
    [Theory]
    [InlineData("300.03", Gut)]
    [InlineData("300.035", Gut)]
    [InlineData("300.04", Schlecht)]
    [InlineData("299.96", Schlecht)]
    public void Grenze_mit_Laengenanteil(string ist, Punkturteil urteil)
    {
        var allgemein = new Fehlergrenze(0.02m, 0.00005m);
        Assert.Equal(0.035m, Kalibrierplan.Grenze(new(300m), allgemein));
        Assert.Equal(0.01m, Kalibrierplan.Grenze(new(300m, 0.01m), allgemein));
        Assert.Null(Kalibrierplan.Grenze(new(300m), null));
        Assert.Equal(urteil, Bewertung.Punkt(300m, D(ist), 0.035m, null, Entscheidungsregel.Einfach).Urteil);
    }

    /// <summary>Negatives Soll (Temperatur −20 °C, G = 0,02 + 0,001 · 20 = 0,04): Der Längenanteil zählt mit dem Betrag, die Abweichung mit Vorzeichen: −20,04 − (−20) = −0,04.</summary>
    [Fact]
    public void Negatives_Soll()
    {
        Assert.Equal(0.04m, Kalibrierplan.Grenze(new(-20m), new(0.02m, 0.001m)));
        var p = Bewertung.Punkt(-20m, -20.04m, 0.04m, null, Entscheidungsregel.Einfach);
        Assert.Equal((-0.04m, 100, Gut), (p.Abweichung, p.Auslastung, p.Urteil));
        // −19,95 − (−20) = +0,05; 0,05 / 0,04 = 125 %
        var q = Bewertung.Punkt(-20m, -19.95m, 0.04m, null, Entscheidungsregel.Einfach);
        Assert.Equal((0.05m, 125, Schlecht), (q.Abweichung, q.Auslastung, q.Urteil));
    }

    /// <summary>In µm gilt dasselbe wie in mm: 30 µm von 30 µm ist die Grenze, 31 µm liegt darüber (31 / 30 = 103,3 %).</summary>
    [Fact]
    public void Einheit_aendert_das_Urteil_nicht()
    {
        Assert.Equal((100, Gut), (Bewertung.Punkt(1000m, 1030m, 30m, 10m, Entscheidungsregel.Einfach).Auslastung, Bewertung.Punkt(1m, 1.03m, 0.03m, 0.01m, Entscheidungsregel.Einfach).Urteil));
        Assert.Equal((103, Schlecht), (Bewertung.Punkt(1000m, 1031m, 30m, 10m, Entscheidungsregel.Einfach).Auslastung, Bewertung.Punkt(1m, 1.031m, 0.03m, 0.01m, Entscheidungsregel.Einfach).Urteil));
    }

    /// <summary>Ohne Messunsicherheit oder mit einer größer als die Grenze (0,03 − 0,04 &lt; 0) ist beim Schutzband nichts eindeutig bestanden.</summary>
    [Fact]
    public void Schutzband_ohne_brauchbare_Unsicherheit_besteht_nie()
    {
        Assert.Equal(Offen, Bewertung.Punkt(1m, 1m, 0.03m, null, Entscheidungsregel.Schutzband).Urteil);
        Assert.Equal(Offen, Bewertung.Punkt(1m, 1m, 0.03m, 0.04m, Entscheidungsregel.Schutzband).Urteil);
        Assert.Equal(Schlecht, Bewertung.Punkt(1m, 1.031m, 0.03m, null, Entscheidungsregel.Schutzband).Urteil);
    }

    /// <summary>U ≤ G / 3: 0,03 / 3 = 0,01 ist genau genug, 0,010001 nicht; 0,004 / 3 = 0,00133.</summary>
    [Theory]
    [InlineData("0.01", "0.03", false)]
    [InlineData("0.010001", "0.03", true)]
    [InlineData("0.001", "0.004", false)]
    [InlineData("0.002", "0.004", true)]
    public void Normal_zu_ungenau(string unsicherheit, string grenze, bool zuUngenau) => Assert.Equal(zuUngenau, Bewertung.NormalZuUngenau(D(unsicherheit), D(grenze)));

    [Fact]
    public void Gesamturteil_ist_das_schlechteste()
    {
        Assert.Null(Bewertung.Gesamt([]));
        Assert.Equal(Gut, Bewertung.Gesamt([Gut, Gut]));
        Assert.Equal(Offen, Bewertung.Gesamt([Gut, Offen, Gut]));
        Assert.Equal(Schlecht, Bewertung.Gesamt([Offen, Schlecht, Gut]));
    }

    /// <summary>250,1 statt 25,01: A = 225,1, das 7.503-Fache von 0,03. Das Zehnfache selbst (0,30) ist noch kein Tippfehler.</summary>
    [Fact]
    public void Tippfehler_faellt_auf()
    {
        Assert.True(Bewertung.WohlVertippt(Bewertung.Punkt(25m, 250.1m, 0.03m, null, Entscheidungsregel.Einfach)));
        Assert.False(Bewertung.WohlVertippt(Bewertung.Punkt(25m, 25.3m, 0.03m, null, Entscheidungsregel.Einfach)));
        // Auch der größte zulässige Wert gegen die kleinste Grenze rechnet noch.
        Assert.Equal(99_999, Bewertung.Punkt(-1_000_000m, 1_000_000m, 0.000001m, null, Entscheidungsregel.Einfach).Auslastung);
    }

    [Property]
    public bool Vorzeichen_der_Abweichung_aendert_das_Urteil_nie(int soll, int a, ushort g, ushort u, bool schutzband)
    {
        var (s, d, regel) = (soll / 1000m, a / 1000m, schutzband ? Entscheidungsregel.Schutzband : Entscheidungsregel.Einfach);
        var (plus, minus) = (Bewertung.Punkt(s, s + d, (g + 1) / 1000m, (u + 1) / 1000m, regel), Bewertung.Punkt(s, s - d, (g + 1) / 1000m, (u + 1) / 1000m, regel));
        return plus.Urteil == minus.Urteil && plus.Auslastung == minus.Auslastung && plus.Abweichung == -minus.Abweichung;
    }

    [Property]
    public bool Groessere_Abweichung_wird_nie_besser(ushort a, ushort mehr, ushort g, ushort u, bool schutzband)
    {
        var regel = schutzband ? Entscheidungsregel.Schutzband : Entscheidungsregel.Einfach;
        Punktbewertung Bei(int betrag) => Bewertung.Punkt(10m, 10m + (betrag / 1000m), (g + 1) / 1000m, (u + 1) / 1000m, regel);
        var (klein, gross) = (Bei(a), Bei(a + mehr));
        return gross.Urteil >= klein.Urteil && gross.Auslastung >= klein.Auslastung;
    }

    /// <summary>Das Schutzband ist nie nachsichtiger, und die Prozentzahl widerspricht dem Urteil nie.</summary>
    [Property]
    public bool Schutzband_ist_strenger_und_Prozent_passen_zum_Urteil(ushort a, ushort g, ushort u)
    {
        var (ist, grenze, unsicher) = (a / 1000m, (g + 1) / 1000m, (u + 1) / 1000m);
        var einfach = Bewertung.Punkt(0m, ist, grenze, unsicher, Entscheidungsregel.Einfach);
        return Bewertung.Punkt(0m, ist, grenze, unsicher, Entscheidungsregel.Schutzband).Urteil >= einfach.Urteil && (einfach.Auslastung <= 100) == (einfach.Urteil == Gut);
    }

    /// <summary>Anders als ein Prüfmittel ist ein Normal auch mit übersteuerter Frist nicht brauchbar.</summary>
    [Fact]
    public void Normal_muss_frei_und_in_der_Frist_sein()
    {
        var tag = new DateOnly(2027, 3, 15);
        Pruefmittelstand Stand(Pruefmittelstatus status = Pruefmittelstatus.Frei, DateOnly? faellig = null, Pruefmittelklasse klasse = Pruefmittelklasse.Normal) => new(klasse, status, "Heruntergefallen", faellig ?? tag, tag.AddDays(10));
        Assert.Null(Pruefmittelregeln.NormalHindernis(Stand(), tag));
        Assert.Contains("überfällig", Pruefmittelregeln.NormalHindernis(Stand(faellig: tag.AddDays(-1)), tag), StringComparison.Ordinal);
        Assert.Null(Pruefmittelregeln.Hindernis(Stand(faellig: tag.AddDays(-1)), tag));
        Assert.Contains("Heruntergefallen", Pruefmittelregeln.NormalHindernis(Stand(Pruefmittelstatus.Gesperrt), tag), StringComparison.Ordinal);
        Assert.NotNull(Pruefmittelregeln.NormalHindernis(Stand(Pruefmittelstatus.Ungeprueft), tag));
        Assert.Contains("kein Normal", Pruefmittelregeln.NormalHindernis(Stand(klasse: Pruefmittelklasse.Ueberwacht), tag), StringComparison.Ordinal);
    }

    /// <summary>Jede mitgelieferte Vorgabe lässt sich sofort benutzen: Punkte im Messbereich, jeder mit Grenze, Normale aus dem Katalog.</summary>
    [Fact]
    public void Vorgaben_ab_Werk_sind_brauchbar()
    {
        foreach (var t in Typkatalog.AbWerk.Where(t => t.Plan is not null))
        {
            Assert.All(t.Plan!.Punkte, p => Assert.True(p.Soll >= t.Von && p.Soll <= t.Bis && Kalibrierplan.Grenze(p, t.Fehlergrenze) > 0m, $"{t.Schluessel} {p.Soll}"));
            Assert.All(t.Plan.Normale, n => Assert.Equal(Pruefmittelklasse.Normal, Typkatalog.AbWerk.Single(x => x.Schluessel == n).Klasse));
        }
        // Eigene Zeilen aus Stufe 1 kennen noch keine Vorgabe und behalten die ab Werk; eine gepflegte, auch leere, gilt.
        var alt = Typkatalog.AbWerk.Single(t => t.Schluessel == "MESSSCHIEBER") with { Bezeichnung = "Schieblehre", Plan = null };
        Assert.Equal([0m, 30m, 41.3m, 131.4m], Typkatalog.Mit([alt]).Single(t => t.Schluessel == "MESSSCHIEBER").Plan!.Punkte.Select(p => p.Soll));
        Assert.Empty(Typkatalog.Mit([alt with { Plan = Kalibrierplan.Leer }]).Single(t => t.Schluessel == "MESSSCHIEBER").Plan!.Punkte);
    }

    private static decimal D(string s) => decimal.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
}
