using FsCheck;
using FsCheck.Xunit;
using TwErp.Kalkulation.Domain;
using TwErp.Material.Contracts;

namespace TwErp.Kalkulation.Tests;

/// <summary>Versionen, Staffelmengen, Indexhinweis und die Rechenhilfe Oberfläche.</summary>
public class VersionsregelnTests
{
    private static readonly Teilbezug Teil = new("50000007", "A");

    [Fact]
    public void Nur_die_Version_in_Arbeit_ist_aenderbar_und_nur_ohne_Nachweiswert_loeschbar()
    {
        Assert.Null(Versionsregeln.Aenderungshindernis(new(1, Versionsstatus.InArbeit)));
        foreach (var s in new[] { Versionsstatus.Freigegeben, Versionsstatus.Abgeloest, Versionsstatus.Verworfen })
        {
            Assert.Contains("neue Version", Versionsregeln.Aenderungshindernis(new(1, s)), StringComparison.Ordinal);
        }
        Assert.Null(Versionsregeln.Loeschhindernis(new(1, Versionsstatus.Verworfen)));
        Assert.NotNull(Versionsregeln.Loeschhindernis(new(1, Versionsstatus.Freigegeben)));
        Assert.NotNull(Versionsregeln.Loeschhindernis(new(1, Versionsstatus.Abgeloest)));
    }

    [Fact]
    public void Freigabe_verlangt_Artikel_Index_und_gerechneten_Stand()
    {
        var v = new Versionsstand(1, Versionsstatus.InArbeit);
        IEnumerable<string> Felder(Teilbezug? teil, bool mitStamm = true, bool bekannt = true, string? status = "InArbeit", bool gerechnet = true, Versionsstand? stand = null) =>
            Versionsregeln.Freigabehindernisse(stand ?? v, teil, mitStamm, bekannt, status, gerechnet).Keys.Order();
        Assert.Empty(Felder(Teil));
        Assert.Empty(Felder(Teil, mitStamm: false, bekannt: false, status: null));
        Assert.Equal(["artikel"], Felder(new Teilbezug(OhneArtikel: true)));
        Assert.Equal(["artikel"], Felder(Teil, bekannt: false, status: null));
        Assert.Equal(["index"], Felder(Teil with { Index = " " }));
        Assert.Equal(["index"], Felder(Teil, status: null));
        Assert.Equal(["index"], Felder(Teil, status: "Gesperrt"));
        Assert.Equal(["ergebnis"], Felder(Teil, gerechnet: false));
        Assert.Equal(["status"], Felder(Teil, stand: new(1, Versionsstatus.Freigegeben)));
    }

    /// <summary>
    /// Beliebige Folgen von Kommandos (0 neue Version, 1 freigeben, 2 verwerfen): nie mehr als eine in Arbeit und eine freigegeben,
    /// Nummern steigen lückenlos, und was einmal fest ist, wird nie wieder änderbar.
    /// </summary>
    [Property]
    public void Statusautomat_haelt_bei_jeder_Folge(int[] kommandos)
    {
        List<Versionsstand> alle = [new(1, Versionsstatus.InArbeit)];
        foreach (var k in kommandos.Select(x => Math.Abs(x % 3)))
        {
            var vorher = alle.ToList();
            var offen = alle.FirstOrDefault(v => Versionsregeln.Aenderungshindernis(v) is null);
            if (k == 0 && Versionsregeln.Naechste(alle) is { Hindernis: null } naechste)
            {
                alle.Add(new(naechste.Nummer, Versionsstatus.InArbeit));
            }
            else if (k == 1 && offen is not null)
            {
                alle = [.. Versionsregeln.NachFreigabe(alle, offen.Nummer)];
            }
            else if (k == 2 && offen is not null)
            {
                alle = [.. alle.Select(v => v == offen ? v with { Status = Versionsstatus.Verworfen } : v)];
            }
            Assert.True(alle.Count(v => v.Status == Versionsstatus.InArbeit) <= 1);
            Assert.True(alle.Count(v => v.Status == Versionsstatus.Freigegeben) <= 1);
            Assert.Equal(Enumerable.Range(1, alle.Count), alle.Select(v => v.Nummer));
            Assert.All(vorher.Where(v => v.Status != Versionsstatus.InArbeit), v => Assert.NotEqual(Versionsstatus.InArbeit, alle.Single(n => n.Nummer == v.Nummer).Status));
            Assert.All(vorher.Where(v => v.Status is Versionsstatus.Abgeloest or Versionsstatus.Verworfen), v => Assert.Contains(v, alle));
        }
    }

    [Fact]
    public void Grund_ist_Pflicht_und_begrenzt()
    {
        Assert.NotNull(Versionsregeln.Grundfehler("  "));
        Assert.NotNull(Versionsregeln.Grundfehler(new string('x', 201)));
        Assert.Null(Versionsregeln.Grundfehler("Preisstand"));
    }

    [Property]
    public void Staffel_ist_sortiert_eindeutig_und_enthaelt_die_Hauptmenge(PositiveInt haupt, PositiveInt[] weitere)
    {
        var mengen = Staffelregeln.Mengen(haupt.Get, weitere.Select(w => w.Get));
        Assert.Contains(haupt.Get, mengen);
        Assert.Equal(mengen.Distinct().Order(), mengen);
    }

    [Fact]
    public void Staffel_ist_begrenzt()
    {
        Assert.Null(Staffelregeln.Pruefe(50, [.. Enumerable.Range(1, 9)]));
        Assert.Null(Staffelregeln.Pruefe(5, [.. Enumerable.Range(1, 10)]));
        Assert.NotNull(Staffelregeln.Pruefe(50, [.. Enumerable.Range(1, 10)]));
        Assert.NotNull(Staffelregeln.Pruefe(50, [0]));
        Assert.Null(Staffelregeln.Pruefe(50, null));
    }

    [Fact]
    public void Neuerer_Index_ist_der_juengste_nicht_gesperrte_nach_dem_kalkulierten()
    {
        Artikelindexstand[] indizes = [new("D", "Gesperrt"), new("C", "InArbeit"), new("B", "Freigegeben"), new("A", "Freigegeben")];
        Assert.Equal("C", Standregeln.NeuererIndex(indizes, "a")?.Index);
        Assert.Equal("C", Standregeln.NeuererIndex(indizes, "B")?.Index);
        Assert.Null(Standregeln.NeuererIndex(indizes, "C"));
        Assert.Null(Standregeln.NeuererIndex(indizes, null));
    }

    [Fact]
    public void Preis_faellt_erst_nach_neunzig_Tagen_auf()
    {
        var heute = new DateOnly(2026, 12, 22);
        Assert.False(Standregeln.Veraltet(heute.AddDays(-90), heute));
        Assert.True(Standregeln.Veraltet(heute.AddDays(-91), heute));
        Assert.False(Standregeln.Veraltet(null, heute));
    }

    /// <summary>
    /// Quader 500 × 40 × 20: 2 × (500·40 + 500·20 + 40·20) = 2 × 30 800 = 61 600 mm² = 0,0616 m².
    /// Rund Ø 20 × 30: π·20·30 + 2·π/4·20² = π·(600 + 200) = 2 513,274 mm² = 0,002513 m².
    /// Hülse Ø 40/25 × 30: π·(65·30 + (1600 − 625)/2) = π·2 437,5 = 7 657,632 mm² = 0,007658 m².
    /// </summary>
    [Fact]
    public void Oberflaeche_aus_Massen()
    {
        Assert.Equal(0.0616m, Oberflaechenrechnung.Berechne(new(Teilform.Quader, 500m, 40m, 20m)).OberflaecheM2);
        Assert.Equal(0.002513m, Oberflaechenrechnung.Berechne(new(Teilform.Rund, 30m, Durchmesser: 20m)).OberflaecheM2);
        Assert.Equal(0.007658m, Oberflaechenrechnung.Berechne(new(Teilform.Rund, 30m, Durchmesser: 40m, Innendurchmesser: 25m)).OberflaecheM2);
        Assert.NotNull(Oberflaechenrechnung.Berechne(new(Teilform.Quader, 500m, 40m)).Fehler);
        Assert.NotNull(Oberflaechenrechnung.Berechne(new(Teilform.Rund, 30m, Durchmesser: 40m, Innendurchmesser: 40m)).Fehler);
    }

    /// <summary>Die Reihenfolge der Maße eines Quaders ist egal, und größere Maße geben nie weniger Fläche.</summary>
    [Property]
    public void Oberflaeche_ist_symmetrisch_und_monoton(PositiveInt a, PositiveInt b, PositiveInt c)
    {
        static decimal M(PositiveInt x) => (x.Get % 5000) + 1;
        static decimal F(decimal l, decimal b, decimal h) => Oberflaechenrechnung.Berechne(new(Teilform.Quader, l, b, h)).OberflaecheM2!.Value;
        Assert.Equal(F(M(a), M(b), M(c)), F(M(c), M(a), M(b)));
        Assert.True(F(M(a) + 1m, M(b), M(c)) >= F(M(a), M(b), M(c)));
    }
}
