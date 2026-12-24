using TwErp.Preise.Domain;

namespace TwErp.Preise.Tests;

/// <summary>Prüfregeln beim Sichern und Freigeben.</summary>
public class ListenregelnTests
{
    private static readonly Listenkopf Kopf = new("Platten", "EUR", new(2027, 1, 1), null, null);

    private static Blattzeile Gruppe(decimal? von, decimal? bis, string? farbe = null) => new(1, null, null, new("PE1000", "REIN", "Platte", farbe, null, von, bis), "KG", 1m, [new(0, 5m)]);

    private static Blattzeile Artikel(string nummer, string? index = null) => new(1, nummer, index, null, "STK", 1m, [new(0, 5m)]);

    [Fact]
    public void Gueltige_Liste_hat_keine_Fehler() => Assert.Empty(Listenregeln.Pruefe(Kopf, [Gruppe(1, 19.9m), Gruppe(20, 30), Artikel("1"), Artikel("1", "A")]));

    [Fact]
    public void Kopf_wird_je_Feld_gemeldet() =>
        Assert.Equal(["bezeichnung", "gueltigAb", "waehrung"], Listenregeln.Pruefe(new(null, "Euro", null, null, null), []).Keys.Order());

    [Fact]
    public void Meldungen_nennen_die_Zeile_die_der_Benutzer_sieht()
    {
        Blattzeile[] zeilen = [Gruppe(20, 30), Artikel("1"), Gruppe(30, 40), Artikel("1")];
        static string[] Texte(Dictionary<string, string> f) => [f["zeilen[2].dickeVon"], f["zeilen[3].artikel"]];
        Assert.Equal(["Der Dickenbereich überschneidet sich mit der Zeile 1. Beide Grenzen zählen mit.", "Artikel 1 steht schon in der Zeile 2."], Texte(Listenregeln.Pruefe(Kopf, zeilen)));
        // Aus einer Datei: Überschrift in Zeile 1, erste Staffel über zwei Zeilen.
        Assert.Equal(["Der Dickenbereich überschneidet sich mit der Zeile 2. Beide Grenzen zählen mit.", "Artikel 1 steht schon in der Zeile 4."], Texte(Listenregeln.Pruefe(Kopf, zeilen, [2, 4, 5, 6])));
    }

    [Fact]
    public void Ende_vor_Beginn() => Assert.Contains("gueltigBis", Listenregeln.Pruefe(Kopf with { GueltigBis = new(2026, 12, 31) }, []).Keys);

    [Theory]
    [InlineData(20, 30, 30, 40, false)] // 30 gehört zu beiden
    [InlineData(20, 30, 31, 40, true)]
    [InlineData(20, 40, 25, 30, true)] // enger im weiteren
    [InlineData(20, 30, 20, 30, false)]
    [InlineData(20, 30, 25, 40, false)]
    [InlineData(20, 30, 20, 25, true)]
    public void Dickenbereiche_getrennt_oder_ineinander(int von1, int bis1, int von2, int bis2, bool erlaubt) =>
        Assert.Equal(erlaubt, !Listenregeln.Pruefe(Kopf, [Gruppe(von1, bis1), Gruppe(von2, bis2)]).ContainsKey("zeilen[1].dickeVon"));

    [Fact]
    public void Doppelte_Zeilen_nennen_die_erste()
    {
        var fehler = Listenregeln.Pruefe(Kopf, [Artikel("1"), Gruppe(1, 2), Artikel("1"), Gruppe(1, 2, "natur")]);
        Assert.Equal("Artikel 1 steht schon in der Zeile 1.", Assert.Single(fehler, f => f.Key == "zeilen[2].artikel").Value);
        Assert.Single(fehler);
    }

    [Fact]
    public void Schluessel_entweder_oder()
    {
        Assert.Contains("zeilen[0].artikel", Listenregeln.Pruefe(Kopf, [Artikel("1") with { Gruppe = Gruppe(1, 2).Gruppe }]).Keys);
        Assert.Contains("zeilen[0].artikel", Listenregeln.Pruefe(Kopf, [Artikel("1") with { Artikel = null }]).Keys);
        Assert.Contains("zeilen[0].index", Listenregeln.Pruefe(Kopf, [Gruppe(1, 2) with { Index = "A" }]).Keys);
    }

    [Fact]
    public void Dicke_nur_bei_Formen_die_eine_haben() =>
        Assert.Contains("zeilen[0].dickeVon", Listenregeln.Pruefe(Kopf, [Gruppe(1, 2) with { Gruppe = Gruppe(1, 2).Gruppe! with { Form = "StangeRund" } }]).Keys);

    [Fact]
    public void Staffel_beginnt_bei_null_steigt_und_kennt_keinen_Preis_null()
    {
        Assert.Null(Listenregeln.PruefeStaffel([new(0, 5m), new(100, 4m)]));
        Assert.Equal("Der Preis fehlt.", Listenregeln.PruefeStaffel([]));
        Assert.NotNull(Listenregeln.PruefeStaffel([new(10, 5m)]));
        Assert.NotNull(Listenregeln.PruefeStaffel([new(0, 0m)]));
        Assert.NotNull(Listenregeln.PruefeStaffel([new(0, 5m), new(100, 4m), new(100, 3m)]));
        Assert.NotNull(Listenregeln.PruefeStaffel([.. Enumerable.Range(0, 11).Select(i => new Staffelstufe(i, 5m))]));
        Assert.NotNull(Listenregeln.PruefeStaffel([new(0, 5.1234567m)]));
        Assert.Equal([0m, 10m, 100m], Listenregeln.Geordnet([new(100, 3m), new(0, 5.00m), new(10, 4m)]).Select(s => s.AbMenge));
    }

    [Fact]
    public void Stand_folgt_dem_Datum()
    {
        DateOnly ab = new(2027, 1, 1), bis = new(2027, 6, 30);
        Listenstand Am(DateOnly heute, bool abgeloest = false) => Listenregeln.Stand(Listenstatus.Freigegeben, ab, bis, abgeloest, heute);
        Assert.Equal(Listenstand.Kuenftig, Am(new(2026, 12, 31)));
        Assert.Equal(Listenstand.Gueltig, Am(ab));
        Assert.Equal(Listenstand.Gueltig, Am(bis));
        Assert.Equal(Listenstand.Abgelaufen, Am(bis.AddDays(1)));
        Assert.Equal(Listenstand.Abgeloest, Am(ab, true));
        Assert.Equal(Listenstand.Entwurf, Listenregeln.Stand(Listenstatus.Entwurf, ab, bis, false, ab));
    }

    [Fact]
    public void Schreibweisen_wie_im_Materialstamm()
    {
        Assert.True(Listenregeln.Gleich("Schwarz-Bunt", "schwarz bunt"));
        Assert.True(Listenregeln.Gleich(null, " "));
        Assert.False(Listenregeln.Gleich("REIN", null));
    }

    [Fact]
    public void Demolisten_sind_gueltig() =>
        Assert.All(Demo.Demostamm.Listen, l => Assert.Empty(Listenregeln.Pruefe(new(l.Bezeichnung, "EUR", l.GueltigAb, l.GueltigBis, null), l.Zeilen)));
}
