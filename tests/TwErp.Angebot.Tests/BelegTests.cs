using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Angebot.Demo;
using TwErp.Angebot.Domain;
using TwErp.Angebot.Persistenz;
using TwErp.Druck.Contracts;
using TwErp.Kalkulation.Contracts;
using TwErp.Kernel.Mengen;
using TwErp.Partner.Contracts;

namespace TwErp.Angebot.Tests;

/// <summary>Vom gespeicherten Angebot zum Beleg: dieselben Zahlen, nichts Internes; dazu Fehlendes, Anschrift und Demodaten.</summary>
public class BelegTests
{
    private static readonly DateOnly Tag = new(2027, 1, 12);
    private static readonly Zeichnungsteilangaben Angaben = new(new ServiceCollection().BuildServiceProvider());

    private static AngebotEintrag Angebot() => new()
    {
        Id = Guid.NewGuid(),
        Nummer = "2000007",
        Versionsnummer = 2,
        Partner = "100001",
        Kunde = "Demokunde",
        Anfrage = 1000009,
        Kundenreferenz = "4711",
        Betreuer = "Demo Vertrieb",
        Angebotsdatum = Tag,
        GueltigBis = Angebotsregeln.GueltigBis(Tag, 30),
        Anschrift = "Demokunde GmbH\nMusterstraße 1\n00001 Musterstadt",
        Zahlungsbedingung = "30 Tage netto",
        Fusstext = "Mit freundlichen Grüßen",
    };

    private static PositionEintrag Position(AngebotEintrag a, int nummer, Angebotspositionsart art, params (decimal Menge, int Pe, decimal? Je, decimal? Nachlass, decimal? Hand)[] zeilen)
    {
        var p = new PositionEintrag { Id = Guid.NewGuid(), AngebotId = a.Id, Nummer = nummer, Art = art, Bezeichnung = $"Teil {nummer}" };
        a.Positionen.Add(p);
        foreach (var (menge, pe, je, nachlass, hand) in zeilen)
        {
            var z = new MengenzeileEintrag { Id = Guid.NewGuid(), AngebotId = a.Id, PositionId = p.Id, Positionsnummer = nummer, Menge = menge, Preiseinheit = pe, Grundpreis = je, Nachlass = nachlass };
            z.Rechnen(hand);
            a.Mengenzeilen.Add(z);
        }
        return p;
    }

    [Fact]
    public void Summe_im_Beleg_ist_die_gespeicherte_und_die_der_Positionen()
    {
        var a = Angebot();
        var p = Position(a, 10, Angebotspositionsart.Kalkulation, (50, 1, 18.32m, 3m, null));
        (p.Artikel, p.ArtikelIndex, p.Zeichnungsnummer, p.KundenSachnummer, p.Kalkulation, p.Kalkulationsversion, p.LieferzeitAt) = ("Z-1", "B", "Z-1", "K-9", 77, 3, 15);
        Position(a, 20, Angebotspositionsart.Frei, (1, 1, null, null, 316.20m)).Preisgrund = "geheimer Grund";
        Position(a, 30, Angebotspositionsart.Einmalkosten, (1, 1, 450m, null, null));
        Position(a, 40, Angebotspositionsart.Text);
        a.Summieren();

        // 17,77 × 50 = 888,50; + 316,20 + 450,00 = 1.654,70.
        Assert.Equal(1654.70m, a.Netto);
        var beleg = Angebotsbeleg.Erzeugen(a, Belegzustand.Endgueltig, Angaben);
        var summe = Assert.Single(beleg.Summe);
        Assert.Equal((1654.70m, Summenart.Positionen), (summe.Betrag, summe.Art));
        Assert.Equal(1654.70m, beleg.Positionen.SelectMany(x => x.Mengen).Sum(m => m.Wert));
        Assert.Equal(new Mengenzeile(new(50, "STK"), new(17.77m, 1, "STK"), 888.50m, "15 Arbeitstage"), beleg.Positionen[0].Mengen[0]);
        Assert.Equal(["Zeichnung Z-1, Index B · Ihre Sachnummer K-9"], beleg.Positionen[0].Unterzeilen);
        Assert.Equal((2, "2000007", "EUR"), (beleg.Version, beleg.Nummer, beleg.Waehrung));
        Assert.Contains(new Belegangabe("Gültig bis", "11.02.2027"), beleg.Bezug);
        Assert.StartsWith(Angebotsbeleg.Nettohinweis, beleg.Fusstext, StringComparison.Ordinal);

        // Weder Ausgangspreis und Nachlass noch Herkunft und Grund stehen im Beleg.
        var alles = System.Text.Json.JsonSerializer.Serialize(beleg);
        Assert.All(["18.32", "geheimer Grund", "Nachlass", "Kalkulation", "77"], t => Assert.DoesNotContain(t, alles.Replace("17.77", "", StringComparison.Ordinal), StringComparison.Ordinal));
    }

    [Fact]
    public void Staffel_ohne_Summe_und_Endbetrag_ohne_Nettohinweis()
    {
        var a = Angebot();
        Position(a, 10, Angebotspositionsart.Kalkulation, (50, 1, 18.32m, null, null), (200, 1, 15.50m, null, null));
        a.Steuersatz = 19m;
        a.Summieren();
        Assert.Empty(Angebotsbeleg.Erzeugen(a, Belegzustand.Endgueltig, Angaben).Summe);

        var b = Angebot();
        Position(b, 10, Angebotspositionsart.Frei, (1, 1, null, null, 1654.70m));
        b.Steuersatz = 19m;
        b.Summieren();
        var beleg = Angebotsbeleg.Erzeugen(b, Belegzustand.Endgueltig, Angaben);
        Assert.Equal([1654.70m, 314.39m, 1969.09m], beleg.Summe.Select(s => s.Betrag));
        Assert.DoesNotContain(Angebotsbeleg.Nettohinweis, beleg.Fusstext, StringComparison.Ordinal);
    }

    [Fact]
    public void Entwurf_zeigt_offene_Preise_und_nennt_was_fehlt()
    {
        var a = Angebot();
        Position(a, 10, Angebotspositionsart.Kalkulation, (50, 1, 18.32m, null, null), (75, 1, null, null, null));
        a.Summieren();
        var p = Angebotsbeleg.Erzeugen(a, Belegzustand.Entwurf, Angaben).Positionen[0];
        Assert.Single(p.Mengen);
        Assert.Equal(["75 Stk: Preis offen"], p.Unterzeilen);
        Assert.StartsWith("Preis fehlt bei Position 10.", Assert.Single(Angebotsdienst.Fehlendes(a, Tag)), StringComparison.Ordinal);

        a.Anschrift = "";
        Assert.Equal(3, Angebotsdienst.Fehlendes(a, a.GueltigBis.AddDays(1)).Count);
        Assert.Contains("keine Position", Assert.Single(Angebotsdienst.Fehlendes(Angebot(), Tag)), StringComparison.Ordinal);
    }

    [Fact]
    public void Preiseinheit_wechseln_rechnet_aus_dem_ungerundeten_Preis()
    {
        var z = new MengenzeileEintrag { Menge = 500, Preiseinheit = 1, Grundpreis = 3.1327m };
        z.Rechnen(null);
        Assert.Equal((3.13m, 1565.00m, false), (z.Preis!.Value, z.Wert!.Value, z.Abweichend));
        z.Preiseinheit = 100;
        z.Rechnen(null);
        Assert.Equal((313.27m, 1566.35m, false), (z.Preis.Value, z.Wert.Value, z.Abweichend));
        // 313,27 × 0,95 = 297,6065 → 297,61; × 5 = 1.488,05.
        z.Nachlass = 5m;
        z.Rechnen(null);
        Assert.Equal((297.61m, 1488.05m, true), (z.Preis.Value, z.Wert.Value, z.Abweichend));
    }

    [Fact]
    public void Nicht_kalkulierte_Menge_bekommt_keinen_Preis()
    {
        var k = new KalkulationInfo(1, 1, false, "x", "A", "B", null, 1, 50, [new(50, 18.32m, 916m, 1m, null) { VerkaufspreisUngerundet = 916.02m }], [], default, "");
        Assert.Equal(18.3204m, Angebotsdienst.JeEinheit(k, 50));
        Assert.Null(Angebotsdienst.JeEinheit(k, 75));
    }

    [Fact]
    public void Anschrift_aus_der_Rechnungsadresse()
    {
        static KundeInfo Kunde(AdresseInfo? r) => new("1", null, "Demo GmbH", "Werk 2", "Demo", default, [], "DE", "de", "EUR", r, null, null, null, null, null, null!, []);
        Assert.Equal("Demo GmbH\nWerk 2\nWeg 1\n00001 Ort", Angebotsdienst.Anschrift(Kunde(new(1, null, null, "Weg 1", null, "00001", "Ort", "DE", null, null))));
        Assert.Equal("Rechnungsstelle\nWeg 1\nHaus B\n1000 Ort\nDENMARK", Angebotsdienst.Anschrift(Kunde(new(1, null, "Rechnungsstelle", "Weg 1", "Haus B", "1000", "Ort", "DK", null, null))));
        Assert.Equal("", Angebotsdienst.Anschrift(Kunde(null)));
        Assert.Equal("", Angebotsdienst.Anschrift(null));
    }

    [Fact]
    public void Demodaten_gehen_auf()
    {
        // 18,32×50 = 916,00; 313,27×500÷100 = 1.566,35; 450,00: Summe 2.932,35.
        Assert.Equal(2932.35m, Demostamm.Angebote[0].Positionen.Sum(p => p.Mengen.Sum(m => Preisrechnung.Positionswert(m.Preis, m.Menge, m.Preiseinheit))));
        Assert.All(Demostamm.Angebote, a => Assert.All(a.Positionen, p => Assert.All(p.Mengen, m => Assert.Contains(m.Preiseinheit, Preisrechnung.Preiseinheiten))));
    }

    [Fact]
    public void Ablehnung_des_Belegdiensts_nennt_jede_fehlende_Angabe_einzeln()
    {
        const string grundlage = "§ 35a GmbHG";
        var ergebnis = new Druckergebnis(null, null, 0, [], [$"Es fehlt: Registergericht ({grundlage}), Pflege unter OX02.", "Die Anschrift ist zu lang."])
        {
            Demobeleg = true,
            Fehlend = [new("Registergericht", grundlage, "#/t/OX02?feld=registergericht")],
        };
        var ausgabe = Belegausgabe.Aus(ergebnis);
        Assert.Null(ausgabe.Pdf);
        var problem = Assert.IsType<ProblemHttpResult>(AngebotEndpunkte.KeinBeleg(ausgabe)).ProblemDetails;
        Assert.Equal(string.Join(" ", ergebnis.Fehler), problem.Detail);
        // Was die Firmendaten betrifft, springt ins Feld; alles andere steht nur als Text da.
        Assert.Equal([new(ergebnis.Fehler[0], "#/t/OX02?feld=registergericht"), new(ergebnis.Fehler[1], null)], Assert.IsAssignableFrom<IReadOnlyList<Belegmangel>>(problem.Extensions["fehlend"]));
        var fertig = Belegausgabe.Aus(new([1], "ab", 1, [], []) { Demobeleg = true, Dateiname = "DEMOBELEG_Angebot_2000007_V2.pdf" });
        Assert.Equal(("DEMOBELEG_Angebot_2000007_V2.pdf", true), (fertig.Dateiname, fertig.Demobeleg));
    }
}
