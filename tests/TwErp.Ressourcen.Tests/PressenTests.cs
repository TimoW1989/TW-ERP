using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Ressourcen.Domain;

namespace TwErp.Ressourcen.Tests;

/// <summary>Presszeiten (OP4P) und „Welche Presse kann das?“: Rohdicke, Zyklus, Dickenbereiche und Gründe; Zahlen von Hand gerechnet.</summary>
public class PressenTests
{
    private static readonly Presse Lang = new("1", "12 × 2", false, 2, 10m, 100m);
    private static readonly Presse Kurz = new("3", "4 × 2", false, 1, 10m, 200m);
    private static readonly Pressform FormLang = new("F1", "Form lang", "1", 12_250, 2_080);
    private static readonly Pressform FormKurz = new("F3", "Form kurz", "3", 4_100, 2_080);
    private static readonly Presszeit Alle = new(null, 10m, 100m, 15m, 22m, 11m, 33m, 15m);

    private static Dickenbereich B(double von, double bis) => new((decimal)von, (decimal)bis);

    private static IReadOnlyList<Pressenurteil> Waehle(decimal roh, decimal? l = null, decimal? b = null, Presse[]? pressen = null, Pressform[]? formen = null, params Presszeit[] zeiten) =>
        Pressenwahl.Waehle(new(roh, l, b), pressen ?? [Lang, Kurz], formen ?? [FormLang, FormKurz], zeiten);

    [Theory]
    [InlineData(20, false, 2, 20)] // pressblank: gepresst wird die bestellte Dicke
    [InlineData(20, true, 2, 22)] // 20 + 2
    [InlineData(20, true, 3.5, 23.5)] // eigene Vorgabe aus OMB2
    [InlineData(20, true, 1, 22)] // nie weniger als 2 mm insgesamt
    [InlineData(20, true, 2.25, 22.3)] // 22,25 auf 0,1 aufgerundet
    [InlineData(98, true, 2, 100)]
    [InlineData(98.1, true, 2, 100.1)]
    public void Rohdicke(double fertig, bool gehobelt, double zugabe, double roh) =>
        Assert.Equal((decimal)roh, Presszeitregeln.Rohdicke((decimal)fertig, gehobelt, (decimal)zugabe));

    [Fact]
    public void Rohdicke_ohne_Vorgabe_rechnet_mit_2_mm() => Assert.Equal(22m, Presszeitregeln.Rohdicke(20m, true, null));

    [Fact]
    public void Zyklus_ist_die_Belegung_und_die_Vorbereitung_laeuft_daneben()
    {
        // 22 + 11 + 33 + 15 = 81 min; 15 min Vorbereitung liegen im laufenden Zyklus. 81 ÷ 3 = 27, 81 ÷ 2 = 40,5, 81 ÷ 7 = 11,571…
        Assert.Equal((81m, 81m, false), (Alle.BelegungMin, Alle.ZyklusMin, Alle.VorbereitungBestimmt));
        Assert.Equal((27m, 40.5m, 11.6m, (decimal?)null), (Alle.JePlatteMin(3), Alle.JePlatteMin(2), Alle.JePlatteMin(7), Alle.JePlatteMin(null)));
    }

    [Fact]
    public void Dauert_die_Vorbereitung_laenger_bestimmt_sie_den_Zyklus()
    {
        var z = Alle with { VorbereitungMin = 90m };
        Assert.Equal((81m, 90m, true, 45m), (z.BelegungMin, z.ZyklusMin, z.VorbereitungBestimmt, z.JePlatteMin(2)));
        Assert.False((Alle with { VorbereitungMin = 81m }).VorbereitungBestimmt);
    }

    [Fact]
    public void Genau_100_mm_geht_auf_der_langen_Presse_100_1_nur_auf_der_kurzen()
    {
        Assert.All(Waehle(100m), u => Assert.True(u.Geeignet));
        var urteile = Waehle(100.1m);
        Assert.Equal([("3", true), ("1", false)], urteile.Select(u => (u.Presse.Nummer, u.Geeignet)));
        Assert.Equal(["Zu dick: Rohdicke 100,1 mm, die Presse geht bis 100 mm."], urteile[1].Gruende);
    }

    [Fact]
    public void Untere_Grenze_zaehlt_mit()
    {
        Assert.True(Waehle(10m)[0].Geeignet);
        Assert.Equal("Zu dünn: Rohdicke 9,9 mm, die Presse beginnt bei 10 mm.", Assert.Single(Waehle(9.9m)[0].Gruende));
    }

    [Fact]
    public void Pressblank_zu_duenn_erklaert_warum_die_Toleranz_nicht_hilft()
    {
        const string zuDuenn = "Zu dünn: Rohdicke 8 mm, die Presse beginnt bei 10 mm.";
        string Grund(decimal roh, decimal? bis) => Assert.Single(Assert.Single(Pressenwahl.Waehle(new(roh, null, null, bis), [Lang], [FormLang], [])).Gruende);
        Assert.Equal(zuDuenn + " Eine Platte mit 10 mm läge zwar noch in der Toleranz bis 12 mm, geprüft wird aber die bestellte Dicke: Dafür 10 mm eingeben.", Grund(8m, 12m));
        // Gehobelt oder auch mit Toleranz zu dünn: kein Zusatz.
        Assert.Equal(zuDuenn, Grund(8m, null));
        Assert.Equal("Zu dünn: Rohdicke 5,9 mm, die Presse beginnt bei 10 mm.", Grund(5.9m, 9.9m));
    }

    [Fact]
    public void Geeignete_nach_Zeit_je_Platte_die_Nummer_nur_bei_Gleichstand()
    {
        Presse P(string nummer, int? etagen) => Lang with { Nummer = nummer, Etagen = etagen };
        // 81 min je Zyklus: „2“ 27, „1“ 40,5, „4“ 40,5; „0“ ohne Etagen, also ohne Zeit; „00“ gesperrt.
        var pressen = new[] { P("00", 5) with { Gesperrt = true }, P("0", null), P("4", 2), P("1", 2), P("2", 3) };
        var formen = pressen.Select(p => FormLang with { Nummer = $"F{p.Nummer}", Presse = p.Nummer }).ToList();
        Assert.Equal(["2", "1", "4", "0", "00"], Pressenwahl.Waehle(new(20m, null, null), pressen, formen, [Alle]).Select(u => u.Presse.Nummer));
    }

    [Fact]
    public void Format_passt_auch_gedreht_sonst_steht_die_groesste_Form_im_Grund()
    {
        Assert.All(Waehle(20m, 2_080m, 4_100m), u => Assert.True(u.Geeignet));
        var kurz = Waehle(20m, 4_101m, 1_000m).Single(u => u.Presse.Nummer == "3");
        Assert.Equal(["Das Format 4.101 × 1.000 mm passt in keine Form (größte: 4.100 × 2.080 mm)."], kurz.Gruende);
    }

    [Fact]
    public void Alle_Gruende_stehen_da()
    {
        var gesperrt = Lang with { Gesperrt = true };
        Assert.Equal(["Die Presse ist gesperrt.", "Zu dick: Rohdicke 150 mm, die Presse geht bis 100 mm.", "Der Presse ist keine Pressform zugeordnet (CF02)."],
            Waehle(150m, 3_000m, 2_000m, [gesperrt], []).Single().Gruende);
        Assert.Equal(["Der Dickenbereich ist nicht gepflegt (CR02)."], Waehle(20m, pressen: [Lang with { DickeVonMm = null, DickeBisMm = null }]).Single().Gruende);
        Assert.Equal(["Keine passende Form ist verfügbar: F1 in Wartung."], Waehle(20m, pressen: [Lang], formen: [FormLang with { Status = "in Wartung" }]).Single().Gruende);
    }

    [Fact]
    public void Kleinste_passende_Form_zuerst()
    {
        var formen = new[] { FormLang, FormLang with { Nummer = "F2", LaengeMm = 6_100 }, FormLang with { Nummer = "F0", LaengeMm = 2_000 } };
        Assert.Equal(["F2", "F1"], Waehle(20m, 5_000m, 2_000m, [Lang], formen).Single().Formen.Select(f => f.Nummer));
    }

    [Fact]
    public void Zeit_der_Presse_geht_vor_die_fuer_alle_und_fehlende_schliesst_nicht_aus()
    {
        var eigene = Alle with { Presse = "1", DickeVonMm = 20m, DickeBisMm = 30m, HeizenMin = 50m };
        Assert.Equal(109m, Waehle(25m, zeiten: [Alle, eigene]).Single(u => u.Presse == Lang).Zeit!.ZyklusMin); // 50 + 11 + 33 + 15
        Assert.Equal(81m, Waehle(25m, zeiten: [Alle, eigene]).Single(u => u.Presse == Kurz).Zeit!.ZyklusMin);
        Assert.Equal(81m, Waehle(30.1m, zeiten: [Alle, eigene]).Single(u => u.Presse == Lang).Zeit!.ZyklusMin);
        var ohne = Waehle(150m, zeiten: [Alle])[0];
        Assert.Equal((true, (Presszeit?)null), (ohne.Geeignet, ohne.Zeit));
    }

    [Fact]
    public void Ueberlappung_zaehlt_beide_Grenzen_mit()
    {
        Assert.Equal("Für 10 bis 50 mm gibt es schon eine Zeile. Beide Grenzen zählen mit: Nach 50 mm beginnt der nächste Bereich bei 50,1 mm.", Presszeitregeln.Ueberlappung(B(50, 80), [B(10, 50)]));
        Assert.Null(Presszeitregeln.Ueberlappung(B(50.1, 80), [B(10, 50), B(80.1, 90)]));
        Assert.NotNull(Presszeitregeln.Ueberlappung(B(5, 200), [B(10, 50)]));
        Assert.NotNull(Presszeitregeln.Ueberlappung(B(20, 30), [B(10, 50)]));
    }

    [Fact]
    public void Luecken_vor_zwischen_und_nach_den_Bereichen()
    {
        Assert.Equal([B(10, 19.9), B(50.1, 59.9), B(80.1, 100)], Presszeitregeln.Luecken(B(10, 100), [B(60, 80), B(20, 50)]));
        Assert.Empty(Presszeitregeln.Luecken(B(10, 100), [B(5, 50), B(50.1, 100)]));
        Assert.Equal([B(10, 100)], Presszeitregeln.Luecken(B(10, 100), [B(1, 9.9), B(100.1, 200)]));
        Assert.Empty(Presszeitregeln.Luecken(B(10, 100), [B(1, 200), B(20, 30)]));
    }

    [Property(MaxTest = 300)]
    public Property Jede_Dicke_liegt_entweder_in_einem_Bereich_oder_in_einer_Luecke()
    {
        var bereich = Gen.Choose(1, 300).SelectMany(von => Gen.Choose(von, 320).Select(bis => new Dickenbereich(von / 10m, bis / 10m)));
        return Prop.ForAll(bereich.ListOf().ToArbitrary(), liste =>
        {
            var luecken = Presszeitregeln.Luecken(new(0.1m, 30m), liste);
            return Enumerable.Range(1, 300).Select(i => i / 10m)
                .All(d => liste.Any(b => b.VonMm <= d && d <= b.BisMm) != luecken.Any(l => l.VonMm <= d && d <= l.BisMm));
        });
    }

    [Fact]
    public void Pflege_meldet_jedes_falsche_Feld()
    {
        var gut = new Presszeitwerte("PE1000", 10m, 50m, 0m, 20m, 0m, 0m, 0m, null);
        Assert.Empty(Presszeitregeln.Pruefe(gut));
        Assert.Equal(["dickeBisMm"], Presszeitregeln.Pruefe(gut with { DickeBisMm = 9.9m }).Keys);
        Assert.Equal(["bemerkung", "dickeVonMm", "entnahmeMin", "heizenMin", "kuehlenMin", "vorbereitungMin", "werkstoff"], Presszeitregeln.Pruefe(gut with
        {
            Werkstoff = null,
            DickeVonMm = 10.05m,
            VorbereitungMin = null,
            HeizenMin = 0m,
            KuehlenMin = -1m,
            EntnahmeMin = 1_440.1m,
            Bemerkung = new string('x', 201),
        }).Keys.Order(StringComparer.Ordinal));
    }
}
