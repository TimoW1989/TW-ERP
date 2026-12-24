using TwErp.Kalkulation.Domain.Detail;

namespace TwErp.Kalkulation.Tests;

/// <summary>Elemente gegen das Rohteil im Kopf: Unmögliches ist ein Fehler am Feld, Überlauf ein Hinweis, gleich groß erlaubt.</summary>
public class RohteilgrenzenTests
{
    private const string Fehler = "Fehler";
    private const string Hinweis = "Warnung";
    private const string Nichts = "";

    /// <summary>„tiefe=50 breite=20“ als Elementeingabe.</summary>
    private static Elementeingabe E(string typ, string werte) => new(typ, null, null, werte.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(w => w.Split('=')).ToDictionary(w => w[0], w => (decimal?)decimal.Parse(w[1], System.Globalization.CultureInfo.InvariantCulture)));

    private static Detailergebnis Rechne(string technologie, Dictionary<string, decimal?> kopf, Elementeingabe e, string? achsen = null, bool umgespannt = false)
    {
        var k = Zerspanungskopf.Neu("P2", "HM");
        k = k with { Werte = kopf, Auswahl = new Dictionary<string, string?>(k.Auswahl) { ["achsen"] = achsen } };
        IReadOnlyList<Aufspannung> aufspannungen = umgespannt ? [new(null, 20m, 0m, []), new(null, 20m, 0m, [e])] : [new(null, 20m, 0m, [e])];
        return Detailrechner.Berechne(new Detailauftrag(k, aufspannungen, Technologie: technologie, Regelwerk: 1));
    }

    private static void Pruefe(Detailergebnis r, string schwere, string feld)
    {
        var amMass = r.Elemente.Single().Meldungen.Where(m => m.Text.Contains("Rohteil", StringComparison.Ordinal) || m.Text.Contains("Ausgangs-Ø", StringComparison.Ordinal)).ToList();
        if (schwere == Nichts)
        {
            Assert.Empty(amMass);
        }
        else
        {
            var m = Assert.Single(amMass);
            Assert.Equal((schwere, feld), (m.Schwere.ToString(), m.Parameter));
            Assert.Contains(m, r.Meldungen);
        }
        Assert.Equal(schwere != Fehler, r.Rechenbar);
    }

    [Theory]
    // Ausgangs-Ø 50, Rohteillänge 100
    [InlineData("gewindedrehen", "d=70 laenge=20 steigung=2", Fehler, "d")]
    [InlineData("gewindedrehen", "d=50 laenge=20 steigung=2", Nichts, "")]
    [InlineData("gewindedrehen", "d=50 laenge=20 steigung=2 innen=1", Fehler, "d")]
    [InlineData("gewindebohren", "d=70 tiefe=20 steigung=2", Fehler, "d")]
    [InlineData("bohren-zentrisch", "d=55 tiefe=20", Fehler, "d")]
    [InlineData("bohren-zentrisch", "d=20 tiefe=100 durchgang=1", Nichts, "")]
    [InlineData("bohren-zentrisch", "d=20 tiefe=110 durchgang=1", Hinweis, "tiefe")]
    [InlineData("bohren-zentrisch", "d=20 tiefe=300", Fehler, "tiefe")]
    [InlineData("laengsdrehen", "dBis=40 laenge=5000", Fehler, "laenge")]
    [InlineData("laengsdrehen", "dBis=40 laenge=100", Nichts, "")]
    [InlineData("laengsdrehen", "dBis=40 laenge=102", Hinweis, "laenge")]
    [InlineData("laengsdrehen", "dVon=52 dBis=40 laenge=50", Hinweis, "dVon")]
    [InlineData("laengsdrehen", "dVon=90 dBis=40 laenge=50", Fehler, "dVon")]
    [InlineData("plandrehen", "dAussen=54", Hinweis, "dAussen")]
    [InlineData("plandrehen", "dAussen=80", Fehler, "dAussen")]
    [InlineData("abstechen", "d=90", Fehler, "d")]
    [InlineData("abstechen", "d=50", Nichts, "")]
    [InlineData("kegel", "dGross=60 dKlein=30 laenge=20", Fehler, "dGross")]
    [InlineData("einstich", "d=60 tiefe=2 breite=3", Fehler, "d")]
    [InlineData("fase", "d=60", Fehler, "d")]
    [InlineData("ausdrehen", "dVon=30 dBis=40 laenge=200", Fehler, "laenge")]
    public void Drehen(string typ, string werte, string schwere, string feld) =>
        Pruefe(Rechne("drehen", new() { ["ausgangsdurchmesserMm"] = 50m, ["rohteillaengeMm"] = 100m }, E(typ, werte)), schwere, feld);

    [Fact]
    public void Drehlaenge_ohne_Rohteillaenge_ist_ein_Hinweis()
    {
        var kopf = new Dictionary<string, decimal?> { ["ausgangsdurchmesserMm"] = 50m };
        Pruefe(Rechne("drehen", kopf, E("laengsdrehen", "dBis=40 laenge=5000")), Hinweis, "laenge");
        Pruefe(Rechne("drehen", kopf, E("laengsdrehen", "dBis=40 laenge=600")), Nichts, "");
    }

    [Theory]
    // Rohteil 120 × 80 × 20
    [InlineData("tasche", "laenge=300 breite=200 tiefe=10", Fehler, "laenge")]
    [InlineData("tasche", "laenge=80 breite=120 tiefe=20", Nichts, "")]
    [InlineData("tasche", "laenge=130 breite=60 tiefe=10 dFraeser=12", Hinweis, "laenge")]
    [InlineData("tasche", "laenge=60 breite=40 tiefe=50", Fehler, "tiefe")]
    [InlineData("tasche", "laenge=60 breite=40 tiefe=21", Hinweis, "tiefe")]
    [InlineData("kreistasche", "d=100 tiefe=10", Fehler, "d")]
    [InlineData("gewindebohren", "d=10 tiefe=60", Fehler, "tiefe")]
    [InlineData("gewindebohren", "d=10 tiefe=20", Nichts, "")]
    [InlineData("bohren", "d=10 tiefe=25 durchgang=1", Hinweis, "tiefe")]
    [InlineData("bohren", "d=90 tiefe=20", Fehler, "d")]
    [InlineData("senken", "d=90", Hinweis, "d")]
    [InlineData("schulterfraesen", "laenge=130 breite=10 tiefe=5", Hinweis, "laenge")]
    [InlineData("schulterfraesen", "laenge=400 breite=10 tiefe=5", Hinweis, "laenge")]
    [InlineData("schulterfraesen", "laenge=400 breite=60 tiefe=5", Fehler, "laenge")]
    [InlineData("nutfraesen", "laenge=80 breite=10 tiefe=40", Fehler, "tiefe")]
    [InlineData("planfraesen", "laenge=130 breite=90", Hinweis, "laenge")]
    [InlineData("planfraesen", "laenge=1200 breite=80", Fehler, "laenge")]
    [InlineData("konturfraesen", "laenge=900 tiefe=21", Hinweis, "tiefe")]
    [InlineData("konturfraesen", "laenge=900 tiefe=20", Nichts, "")]
    public void Fraesen(string typ, string werte, string schwere, string feld) => Pruefe(Rechne("fraesen", Platte(), E(typ, werte)), schwere, feld);

    [Fact]
    public void Von_der_Seite_zaehlt_das_groesste_Mass()
    {
        // Stirnseitige Bohrung 60 tief in 120 × 80 × 20: angestellt oder nach dem Umspannen möglich.
        Pruefe(Rechne("fraesen", Platte(), E("bohren", "d=10 tiefe=60"), achsen: "3+2"), Hinweis, "tiefe");
        Pruefe(Rechne("fraesen", Platte(), E("bohren", "d=10 tiefe=60"), umgespannt: true), Hinweis, "tiefe");
        Pruefe(Rechne("fraesen", Platte(), E("bohren", "d=10 tiefe=200"), achsen: "3+2"), Fehler, "tiefe");
        Pruefe(Rechne("fraesen", Platte(), E("tasche", "laenge=300 breite=200 tiefe=10"), umgespannt: true), Fehler, "laenge");
    }

    [Fact]
    public void Ohne_Rohteil_im_Kopf_keine_Pruefung()
    {
        Pruefe(Rechne("fraesen", [], E("tasche", "laenge=300 breite=200 tiefe=50 dFraeser=20")), Nichts, "");
        Pruefe(Rechne("drehen", [], E("bohren-zentrisch", "d=55 tiefe=500")), Nichts, "");
    }

    [Fact]
    public void Zeiten_aendern_sich_durch_einen_Hinweis_nicht()
    {
        var mit = Rechne("fraesen", Platte(), E("bohren", "d=10 tiefe=25"));
        var ohne = Rechne("fraesen", [], E("bohren", "d=10 tiefe=25"));
        Assert.Equal((ohne.TeMin, ohne.TrMin), (mit.TeMin, mit.TrMin));
    }

    private static Dictionary<string, decimal?> Platte() => new() { ["rohteilLMm"] = 120m, ["rohteilBMm"] = 80m, ["rohteilHMm"] = 20m };
}
