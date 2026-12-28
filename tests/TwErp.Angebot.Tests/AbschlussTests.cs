using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Angebot.Domain;

namespace TwErp.Angebot.Tests;

/// <summary>Annahme, Absage und Nachfassen ohne Datenbank (Konzept Angebot, Abschnitte 7 und 8).</summary>
public class AbschlussTests
{
    private static readonly Annahmestufe[] Staffel = [new(50, "STK", 18.32m, 1), new(200, "STK", 15.50m, 1), new(500, "STK", 13.80m, 1)];

    private static Angebotsposten Posten(int nummer, Zaehlweise weise = Zaehlweise.Normal, Guid? bezug = null, bool einmal = false, params Annahmestufe[] stufen) =>
        new(Guid.CreateVersion7(), nummer, einmal, weise, bezug, stufen.Length > 0 ? stufen : [new(10, "STK", 5m, 1)]);

    [Theory]
    [InlineData(50, 50, "916.00", false)] // 50 × 18,32
    [InlineData(199, 50, "3645.68", true)] // 199 × 18,32
    [InlineData(200, 200, "3100.00", false)] // 200 × 15,50
    [InlineData(300, 200, "4650.00", true)] // 300 × 15,50
    [InlineData(500, 500, "6900.00", false)] // 500 × 13,80
    [InlineData(800, 500, "11040.00", true)] // 800 × 13,80
    public void Zwischen_zwei_Staffeln_gilt_der_Preis_der_erreichten(int menge, int stufe, string wert, bool hinweis)
    {
        var b = Assert.Single(Abschlussregeln.Annahme([Posten(10, stufen: Staffel)], [new(10, menge)]).Bestellt);
        Assert.Equal((stufe, decimal.Parse(wert, System.Globalization.CultureInfo.InvariantCulture), hinweis), ((int)b.Stufe.Menge, b.Wert, b.Hinweis is not null));
    }

    [Fact]
    public void Unter_der_kleinsten_Menge_gibt_es_keinen_Preis_und_die_Staffel_will_eine_Menge()
    {
        Assert.StartsWith("Unter 50", Abschlussregeln.Annahme([Posten(10, stufen: Staffel)], [new(10, 49)]).Fehler[10], StringComparison.Ordinal);
        Assert.Equal("Bitte die bestellte Menge wählen.", Abschlussregeln.Annahme([Posten(10, stufen: Staffel)], [new(10)]).Fehler[10]);
        Assert.Equal(10m, Assert.Single(Abschlussregeln.Annahme([Posten(10)], [new(10)]).Bestellt).Menge);
        Assert.True(Abschlussregeln.Annahme([Posten(10)], [new(10, 0)]).Fehler.ContainsKey(10));
        Assert.True(Abschlussregeln.Annahme([Posten(10)], [new(20)]).Fehler.ContainsKey(20));
        Assert.True(Abschlussregeln.Annahme([Posten(10)], [new(10), new(10)]).Fehler.ContainsKey(10));
        Assert.True(Abschlussregeln.Annahme([Posten(10)], []).Fehler.ContainsKey(0));
    }

    [Fact]
    public void Alternative_ersetzt_die_Hauptposition_und_nie_beide()
    {
        var haupt = Posten(10);
        var alt = Posten(20, Zaehlweise.Alternative, haupt.Id);
        var zweite = Posten(30);
        Assert.True(Abschlussregeln.Annahme([haupt, alt], [new(20)]).Vollstaendig);
        Assert.True(Abschlussregeln.Annahme([haupt, alt], [new(10), new(20)]).Fehler.ContainsKey(20));
        var teil = Abschlussregeln.Annahme([haupt, alt, zweite], [new(20)]);
        Assert.False(teil.Vollstaendig);
        Assert.Equal([zweite.Id], teil.NichtBestellt);
    }

    [Fact]
    public void Einmalkosten_kommen_mit_ihrem_Teil_und_Wunschpositionen_fehlen_nicht()
    {
        var teil = Posten(10);
        var werkzeug = Posten(20, bezug: teil.Id, einmal: true, stufen: new Annahmestufe(1, "STK", 450m, 1));
        var wunsch = Posten(30, Zaehlweise.Optional);
        var andere = Posten(40);
        var b = Abschlussregeln.Annahme([teil, werkzeug, wunsch], [new(10)]);
        // 10 × 5,00 + 450,00 = 500,00.
        Assert.Equal((500m, true), (b.Wert, b.Vollstaendig));
        Assert.Equal([10, 20], b.Bestellt.Select(x => x.Nummer));
        Assert.True(Abschlussregeln.Annahme([teil, werkzeug], [new(20)]).Fehler.ContainsKey(20));
        Assert.Equal([40], Abschlussregeln.Annahme([teil, werkzeug, andere], [new(40)]).Bestellt.Select(x => x.Nummer));
    }

    [Theory]
    [InlineData(180, "200 Stk wären 197,60 € günstiger")] // 180 × 18,32 = 3.297,60; 200 × 15,50 = 3.100,00
    [InlineData(170, "200 Stk wären 14,40 € günstiger")] // 170 × 18,32 = 3.114,40
    [InlineData(169, null)] // 169 × 18,32 = 3.096,08
    [InlineData(200, null)]
    [InlineData(450, "500 Stk wären 75,00 € günstiger")] // 450 × 15,50 = 6.975,00; 500 × 13,80 = 6.900,00
    [InlineData(445, null)] // 445 × 15,50 = 6.897,50
    [InlineData(700, null)]
    public void Groessere_Menge_ist_guenstiger(int menge, string? text)
    {
        var b = Assert.Single(Abschlussregeln.Annahme([Posten(10, stufen: Staffel)], [new(10, menge)]).Bestellt);
        var vorteil = Mengenhinweis.Naechste(Staffel, b.Menge, b.Wert, 1, "EUR");
        Assert.Equal(text, vorteil is null ? null : Mengenhinweis.Text(vorteil).Replace('\u00a0', ' '));
    }

    [Fact]
    public void Was_schon_bestellt_ist_geht_kein_zweites_Mal_auch_nicht_als_Alternative()
    {
        var haupt = Posten(10);
        var alt = Posten(20, Zaehlweise.Alternative, haupt.Id) with { Bestellt = true };
        var teil = Posten(30);
        var werkzeug = Posten(40, bezug: teil.Id, einmal: true, stufen: new Annahmestufe(1, "STK", 450m, 1));
        Angebotsposten[] angebot = [haupt, alt, teil, werkzeug];
        Assert.Equal("Position 20 ist schon bestellt.", Abschlussregeln.Annahme(angebot, [new(20)]).Fehler[20]);
        Assert.Equal("Position 20 ist schon bestellt; Position 10 ist dazu die Alternative.", Abschlussregeln.Annahme(angebot, [new(10)]).Fehler[10]);
        var rest = Abschlussregeln.Annahme(angebot, [new(30)]);
        Assert.Equal((true, 0), (rest.Vollstaendig, rest.NichtBestellt.Count));
        Assert.Equal([30, 40], rest.Bestellt.Select(x => x.Nummer));
    }

    /// <summary>Beliebige Bestellungen nacheinander: Jede Position und je Gruppe eine kommt höchstens einmal, und am Ende ist entweder alles bestellt oder etwas offen.</summary>
    [Property]
    public Property Nacheinander_bestellt_ist_nichts_doppelt() => Prop.ForAll(
        Gen.Choose(0, 5).ListOf().Select(x => x.ToArray()).ListOf().Select(x => x.ToArray()).ToArbitrary(), wuensche =>
        {
            var a = Posten(10);
            var c = Posten(30);
            List<Angebotsposten> angebot = [a, Posten(20, Zaehlweise.Alternative, a.Id), c, Posten(40, bezug: c.Id, einmal: true), Posten(50, Zaehlweise.Optional), Posten(60)];
            List<int> bestellt = [];
            var vollstaendig = false;
            foreach (var w in wuensche)
            {
                var befund = Abschlussregeln.Annahme(angebot, [.. w.Select(i => new Bestellwunsch((i + 1) * 10))]);
                if (befund.Fehler.Count > 0)
                {
                    continue;
                }
                bestellt.AddRange(befund.Bestellt.Select(b => b.Nummer));
                vollstaendig = befund.Vollstaendig;
                angebot = [.. angebot.Select(p => p with { Bestellt = p.Bestellt || befund.Bestellt.Any(b => b.Id == p.Id) })];
            }
            return bestellt.Distinct().Count() == bestellt.Count && !(bestellt.Contains(10) && bestellt.Contains(20)) && bestellt.Contains(30) == bestellt.Contains(40)
                && vollstaendig == ((bestellt.Contains(10) || bestellt.Contains(20)) && bestellt.Contains(30) && bestellt.Contains(60));
        });

    [Fact]
    public void Absage_braucht_einen_Grund_und_Sonstiges_einen_Text()
    {
        Assert.Empty(Abschlussregeln.Grundfehler("Preis", null));
        Assert.True(Abschlussregeln.Grundfehler(null, null).ContainsKey("grund"));
        Assert.True(Abschlussregeln.Grundfehler("Laune", null).ContainsKey("grund"));
        Assert.True(Abschlussregeln.Grundfehler("Sonstiges", "  ").ContainsKey("text"));
        Assert.Empty(Abschlussregeln.Grundfehler("Sonstiges", new string('x', 200)));
        Assert.True(Abschlussregeln.Grundfehler("Preis", new string('x', 201)).ContainsKey("text"));
    }

    [Theory]
    [InlineData("4500-123 / a", "4500123A")]
    [InlineData(" - ", null)]
    [InlineData(null, null)]
    public void Dieselbe_Bestellnummer_trotz_anderer_Schreibweise(string? nummer, string? schluessel) => Assert.Equal(schluessel, Abschlussregeln.Bestellschluessel(nummer));

    [Fact]
    public void Nachfassen_am_Termin_und_vor_dem_Ablauf()
    {
        // Versand Di 12.01.2027 + 7 Arbeitstage: 13., 14., 15., 18., 19., 20., 21.01. Gültig bis Do 11.02.; 3 Arbeitstage davor ist Mo 08.02.
        DateOnly termin = new(2027, 1, 21), ab = new(2027, 2, 8);
        Assert.Null(Nachfassregel.Faellig(termin.AddDays(-1), termin, ab, null));
        Assert.Equal(("nachfassen", termin), Nachfassregel.Faellig(termin, termin, ab, null));
        Assert.Null(Nachfassregel.Faellig(ab.AddDays(-1), null, ab, termin));
        Assert.Equal(("ablauf", ab), Nachfassregel.Faellig(ab, null, ab, termin));
        Assert.Equal(("ablauf", ab), Nachfassregel.Faellig(ab.AddDays(30), null, ab, termin));
        Assert.Null(Nachfassregel.Faellig(ab.AddDays(1), null, ab, ab));
        Assert.Null(Nachfassregel.Faellig(ab, null, null, null));
    }

    [Theory]
    [InlineData(Angebotsstatus.Entwurf, Angebotsstatus.Angenommen, false)]
    [InlineData(Angebotsstatus.Freigegeben, Angebotsstatus.Angenommen, true)]
    [InlineData(Angebotsstatus.Versendet, Angebotsstatus.TeilweiseAngenommen, true)]
    [InlineData(Angebotsstatus.Versendet, Angebotsstatus.Abgesagt, true)]
    [InlineData(Angebotsstatus.Abgeloest, Angebotsstatus.Angenommen, false)]
    [InlineData(Angebotsstatus.Abgesagt, Angebotsstatus.Versendet, true)]
    [InlineData(Angebotsstatus.Abgesagt, Angebotsstatus.Entwurf, false)]
    public void Statuswechsel(Angebotsstatus von, Angebotsstatus nach, bool darf) => Assert.Equal(darf, Angebotsregeln.DarfWechseln(von, nach));

    /// <summary>Die Stufe ist immer die größte angebotene, die nicht über der bestellten Menge liegt; gerundet wird nur der Wert.</summary>
    [Property(MaxTest = 1000)]
    public Property Stufe_ist_die_groesste_erreichte() => Prop.ForAll(Gen.Choose(1, 2000).ToArbitrary(), menge =>
    {
        var b = Abschlussregeln.Annahme([Posten(10, stufen: Staffel)], [new(10, menge)]);
        return menge < 50 ? b.Fehler.Count == 1 && b.Bestellt.Count == 0
            : b.Bestellt[0].Stufe.Menge <= menge && !Staffel.Any(s => s.Menge <= menge && s.Menge > b.Bestellt[0].Stufe.Menge) && b.Wert == menge * b.Bestellt[0].Stufe.Preis;
    });

    [Theory]
    [InlineData("60.5", "Nur ganze Zahlen.")]
    [InlineData("99000000000", "Die Menge ist zu groß.")]
    [InlineData("0", "Die Menge muss größer 0 sein.")]
    public void Bestellt_werden_ganze_Stueck_und_der_Grund_stimmt(string menge, string erwartet) =>
        Assert.Equal(erwartet, Abschlussregeln.Annahme([Posten(10, stufen: Staffel)], [new(10, decimal.Parse(menge, System.Globalization.CultureInfo.InvariantCulture))]).Fehler[10]);

    [Theory]
    [InlineData("Anrufer GmbH\nBeispielweg 1\n12345 Musterstadt", true)]
    [InlineData("Anrufer GmbH\nPostfach 12\n12345 Musterstadt", true)]
    [InlineData("Anrufer GmbH\n12345 Musterstadt", false)]
    [InlineData("Anrufer GmbH\nEinkauf\nMusterstadt", false)]
    public void Anschrift_reicht_fuer_einen_Brief(string anschrift, bool vollstaendig) => Assert.Equal(vollstaendig, Angebotsregeln.AnschriftVollstaendig(anschrift));
}
