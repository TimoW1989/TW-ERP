using TwErp.Werkzeuge.Contracts;
using TwErp.Werkzeuge.Domain;

namespace TwErp.Werkzeuge.Tests;

/// <summary>Meldebestand, Bestellmenge, Bedarf und Texte; alle Werte von Hand gerechnet.</summary>
public sealed class WerkzeugregelnTests
{
    /// <summary>Rechnung 3 im Konzept: 30 Stück in 20 Tagen, 3 Tage Lieferzeit, 4 Tage Sicherheit → 1,5 × 7 = 10,5.</summary>
    [Theory]
    [InlineData(30, 20, 3, 4, 11)]
    [InlineData(20, 20, 3, 4, 7)]
    [InlineData(1, 60, 3, 4, 1)]
    [InlineData(30, 20, 0, 0, 0)]
    [InlineData(0, 20, 3, 4, null)]
    [InlineData(-2, 20, 3, 4, null)]
    [InlineData(5, 0, 3, 4, null)]
    public void Meldebestand_aus_Verbrauch(int verbrauch, int tage, int lieferzeit, int sicherheit, int? erwartet) => Assert.Equal(erwartet, Werkzeugregeln.Meldebestand(verbrauch, tage, lieferzeit, sicherheit));

    [Theory]
    [InlineData(11, 0, 11, 30, null, 10, 20)] // Konzept: Bedarf 19 → zwei Packungen
    [InlineData(12, 0, 11, 30, null, 10, 0)]
    [InlineData(11, 20, 11, 30, null, 10, 0)] // schon bestellt
    [InlineData(3, 5, 11, 30, null, 10, 30)] // Teillieferung offen: 30 − 8 = 22
    [InlineData(4, 0, 4, null, 6, 5, 10)]
    [InlineData(4, 0, 4, null, null, 1, 1)]
    [InlineData(0, 0, 10, null, 2, 1, 11)] // die übliche Menge reicht nicht über den Meldebestand
    [InlineData(0, 0, 0, null, null, 1, 1)]
    [InlineData(0, 0, null, 30, 10, 1, 0)]
    public void Bestellvorschlag_in_ganzen_Packungen(int bestand, int bestellt, int? melden, int? hoechst, int? menge, int packung, int erwartet) =>
        Assert.Equal(erwartet, Werkzeugregeln.Bestellvorschlag(bestand, bestellt, melden, hoechst, menge, packung));

    [Theory]
    [InlineData("192", "60", 4)] // 80 × 2,4 min
    [InlineData("7.04", "20", 1)] // 80 × 4 × 0,022 m
    [InlineData("60", "60", 1)]
    [InlineData("60.001", "60", 2)]
    [InlineData("192", null, 1)]
    [InlineData(null, "60", 1)]
    public void Anzahl_gleicher_Werkzeuge(string? bedarf, string? standgroesse, int erwartet) => Assert.Equal(erwartet, Werkzeugregeln.Anzahl(D(bedarf), D(standgroesse)));

    private static decimal? D(string? t) => t is null ? null : decimal.Parse(t, System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void Kurztext_folgt_der_Reihe_der_Klasse()
    {
        var klasse = Klassenkatalog.AbWerk.First(k => k.Schluessel == "BOHRER").Merkmale;
        Assert.Equal("Ø 8,5 mm, LU 47 mm, SIG 140°, TCHA H9, XY 3", Werkzeugregeln.Kurztext([("XY", 3m, null), ("TCHA", null, "H9"), ("SIG", 140m, null), ("LU", 47.0m, null), ("DC", 8.50m, null), ("OAL", null, null)], klasse));
    }

    [Fact]
    public void Mitgelieferte_Klassen_sind_brauchbar()
    {
        Assert.Equal(13, Klassenkatalog.AbWerk.Count);
        Assert.Equal(13, Klassenkatalog.AbWerk.DistinctBy(k => k.Schluessel).Count());
        Assert.All(Klassenkatalog.AbWerk, k =>
        {
            Assert.InRange(k.Merkmale.Count, 1, 15);
            Assert.Equal(k.Merkmale.Count, k.Merkmale.DistinctBy(m => m.Kuerzel).Count());
            Assert.All(k.Merkmale, m => Assert.Matches("^[A-Z][A-Z0-9]{0,9}$", m.Kuerzel));
            Assert.True(k.Standgroesse is null || k.Standgroessenart is not null, k.Schluessel);
        });
        // Dasselbe Kürzel meint in jeder Klasse dasselbe, sonst wäre die Suche nach Maß falsch.
        Assert.All(Klassenkatalog.AbWerk.SelectMany(k => k.Merkmale).GroupBy(m => m.Kuerzel), g => Assert.Single(g.Select(m => (m.Einheit, m.IstText)).Distinct()));
    }

    [Theory]
    [InlineData(Werkzeugart.Schaftfraeser, "werkzeuge.komplettwerkzeug.fraesen")]
    [InlineData(Werkzeugart.Gewindewerkzeug, "werkzeuge.komplettwerkzeug.bohren")]
    [InlineData(Werkzeugart.Wendeschneidplatte, "werkzeuge.komplettwerkzeug.drehen")]
    [InlineData(Werkzeugart.Saegeblatt, "werkzeuge.komplettwerkzeug.sonstige")]
    public void Nummernbereich_nach_Art(Werkzeugart art, string kreis) => Assert.Equal(kreis, Werkzeugregeln.Typkreis(art));
}
