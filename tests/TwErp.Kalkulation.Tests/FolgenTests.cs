using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Folgen;

namespace TwErp.Kalkulation.Tests;

/// <summary>Arbeitsgangfolgen, Ähnlichteile und die Herkunft der Zeiten (Paket A3).</summary>
public class FolgenTests
{
    private static Teilmerkmale M(string? kunde = null, string[]? werkstoffe = null, string? gruppe = null, string? verfahren = null, decimal? kg = null, params decimal[] masse) => new(kunde, werkstoffe ?? [], gruppe, verfahren, kg, masse);

    [Fact]
    public void Gleiches_Teil_hat_hundert_Punkte_und_nennt_jeden_Grund()
    {
        var teil = M("Muster GmbH", ["1.0503"], "P2", "drehteil", 0.15m, 40m, 25m);
        var w = Aehnlichkeit.Vergleiche(teil, teil);
        Assert.Equal(100, w.Punkte);
        Assert.Equal(["gleiches Verfahren", "Werkstoff 1.0503", "gleiche Maße", "gleiches Gewicht", "gleicher Kunde"], w.Gruende);
    }

    [Fact]
    public void Aehnlich_von_Hand_gerechnet()
    {
        // Verfahren 30; Werkstoff anders, gleiche Gruppe 15; Maße 40×25 zu 50×25: schlechtestes Verhältnis 0,8 → 15 × 0,6 = 9;
        // Gewicht 0,15 zu 0,20 kg: 0,75 → 15 × 0,5 = 7,5 → 8; anderer Kunde 0. Summe 62.
        var w = Aehnlichkeit.Vergleiche(M("A", ["1.0503"], "P2", "drehteil", 0.15m, 40m, 25m), M("B", ["1.7225"], "P2", "drehteil", 0.20m, 25m, 50m));
        Assert.Equal(62, w.Punkte);
        Assert.Equal(["gleiches Verfahren", "Werkstoffgruppe P2", "ähnliche Maße (25 × 50)", "ähnliches Gewicht (0,2 kg)"], w.Gruende);
    }

    [Fact]
    public void Kunde_allein_ist_kein_Vorschlag_und_Fehlendes_zaehlt_nicht()
    {
        Assert.True(Aehnlichkeit.Vergleiche(M("A"), M("a")).Punkte < Aehnlichkeit.Mindestpunkte);
        Assert.Equal(0, Aehnlichkeit.Vergleiche(M(), M()).Punkte);
        // Ab dem doppelten Maß ist nichts mehr ähnlich; verschieden viele Maße lassen sich nicht vergleichen.
        Assert.Equal(0, Aehnlichkeit.Vergleiche(M(masse: 40m), M(masse: 80m)).Punkte);
        Assert.Equal(0, Aehnlichkeit.Vergleiche(M(masse: [40m, 25m]), M(masse: 40m)).Punkte);
    }

    [Theory]
    [InlineData("C45 (1.0503)", "1.0503", true)]
    [InlineData("C45 (1.0503)", "C45", true)]
    [InlineData("42CrMo4+QT", "42CrMo4", true)]
    [InlineData("EN AW-6082 T6", "EN AW-6082", true)]
    [InlineData("PE 1000 natur", "PE1000", true)]
    [InlineData("PA 6 G", "PA6", true)]
    [InlineData("S235JR", "S355JR", false)]
    [InlineData("EN AW-6082 T6", "EN AW-7075 T6", false)]
    [InlineData("PE 1000 natur", "PE500 natur", false)]
    public void Werkstoff_in_verschiedenen_Schreibweisen(string a, string b, bool gleich)
    {
        Assert.Equal(gleich ? Aehnlichkeit.Werkstoffpunkte : 0, Aehnlichkeit.Vergleiche(M(werkstoffe: [a]), M(werkstoffe: [b])).Punkte);
        Assert.Equal(gleich ? Aehnlichkeit.Werkstoffpunkte : 0, Aehnlichkeit.Vergleiche(M(werkstoffe: [b]), M(werkstoffe: [a])).Punkte);
    }

    [Theory]
    [InlineData("Distanzbuchse Ø40 × 25", new[] { 40.0, 25 })]
    [InlineData("Halteplatte 200x80x15", new[] { 200.0, 80, 15 })]
    [InlineData("Welle Ø40×120 C45", new[] { 40.0, 120 })]
    [InlineData("Bolzen Ø 12,5", new[] { 12.5 })]
    [InlineData("Platte 2.000 × 1.000 × 20", new[] { 2000.0, 1000, 20 })]
    [InlineData("Scheibe Ø12.5 × 0.125", new[] { 12.5, 0.125 })]
    [InlineData("Halter 3", new double[0])]
    [InlineData("Lagerbolzen", new double[0])]
    [InlineData(null, new double[0])]
    public void Masse_aus_der_Bezeichnung(string? text, double[] masse) => Assert.Equal(masse.Select(m => (decimal)m), Aehnlichkeit.MasseAus(text));

    private static readonly Gen<Teilmerkmale> MerkmalGen =
        from kunde in Gen.Elements(null, "A", "B")
        from stoff in Gen.Elements(null, "1.0503", "1.4301", "PE1000")
        from gruppe in Gen.Elements(null, "P2", "M", "KT")
        from verfahren in Gen.Elements(null, "drehteil", "fraesteil")
        from kg in Gen.Choose(0, 5_000)
        from n in Gen.Choose(0, 3)
        from masse in Gen.Choose(1, 5_000).ArrayOf(n)
        select new Teilmerkmale(kunde, stoff is null ? [] : [stoff], gruppe, verfahren, kg == 0 ? null : kg / 100m, [.. masse.Select(m => m / 10m)]);

    [Property(MaxTest = 500)]
    public Property Punkte_sind_symmetrisch_begrenzt_und_immer_begruendet() =>
        Prop.ForAll((from a in MerkmalGen from b in MerkmalGen select (a, b)).ToArbitrary(), t =>
        {
            var (hin, her) = (Aehnlichkeit.Vergleiche(t.a, t.b), Aehnlichkeit.Vergleiche(t.b, t.a));
            return hin.Punkte == her.Punkte && hin.Punkte is >= 0 and <= 100 && (hin.Punkte == 0) == (hin.Gruende.Count == 0)
                && hin.Punkte <= Aehnlichkeit.Vergleiche(t.a, t.a).Punkte;
        });

    // ---------- Folgen ----------

    [Fact]
    public void Folge_wird_je_Feld_geprueft()
    {
        Assert.Empty(Folgenregeln.Pruefe(Beispielkalkulation.Folgen[0]));
        Assert.All(Beispielkalkulation.Folgen, f => Assert.Empty(Folgenregeln.Pruefe(f)));
        Assert.Equal(["bezeichnung", "zeilen"], Folgenregeln.Pruefe(null).Keys.Order());
        var fehler = Folgenregeln.Pruefe(new("F", "unbekannt", [new("", "Drehen", RuestzeitMin: -1m), new("0020", "", StueckzeitMin: -1m, Zeitbezug: Zeitbezug.JeAufspannung), new("0030", "Verzinken", RuestzeitMin: -1m, FremdArt: "VERZINKEN")]));
        Assert.Equal(["verfahren", "zeilen[0].nummer", "zeilen[0].ruestzeitMin", "zeilen[1].bezeichnung", "zeilen[1].stueckzeitMin", "zeilen[1].teileJeAufspannung"], fehler.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Gerechnet_ist_nur_was_unveraendert_aus_dem_Detail_kommt()
    {
        var detail = Beispielkalkulation.WelleDetail();
        var h = Zeitherkunft.Aus([
            new("0010", "Drehen", 10m, 1m, 50m, Detail: detail),
            new("0020", "Drehen", 10m, 1m, 50m, Detail: detail, ZeitenUebersteuert: true),
            new("0030", "Entgraten", 0m, 1m, 50m),
            new("0040", "Verzinken", 0m, 0m, 0m, Fremd: new Fremdbezug(Abrechnungsbasis.Pauschal, 10m)),
        ]);
        Assert.Equal((3, 2, 1), (h.Eigene, h.Geschaetzt, h.Gerechnet));
    }
}
