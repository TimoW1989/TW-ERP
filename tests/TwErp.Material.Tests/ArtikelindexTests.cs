using TwErp.Material.Domain;

namespace TwErp.Material.Tests;

/// <summary>Zeichnungsindex: mehrere freigegeben (Kunden bestellen ältere Stände), genau einer aktuell, sperren nur bewusst.</summary>
public sealed class ArtikelindexTests
{
    private sealed class Zeile(string index, Indexstatus status, bool aktuell = false) : IIndexzeile
    {
        public string Index { get; } = index;

        public Indexstatus Status { get; set; } = status;

        public bool Aktuell { get; set; } = aktuell;

        public string? Sperrgrund { get; set; }
    }

    [Fact]
    public void Freigeben_macht_neuen_Index_aktuell_und_laesst_alten_freigegeben()
    {
        var a = new Zeile("A", Indexstatus.Freigegeben, aktuell: true);
        var b = new Zeile("B", Indexstatus.InArbeit);

        Assert.Null(Indexregeln.Freigeben([a, b], b));

        Assert.Equal((Indexstatus.Freigegeben, false), (a.Status, a.Aktuell));
        Assert.Equal((Indexstatus.Freigegeben, true), (b.Status, b.Aktuell));
        Assert.Contains("schon freigegeben", Indexregeln.Freigeben([a, b], b), StringComparison.Ordinal);
    }

    [Fact]
    public void Aktuell_nur_freigegebene_und_immer_genau_einer()
    {
        var a = new Zeile("A", Indexstatus.Freigegeben);
        var b = new Zeile("B", Indexstatus.Freigegeben, aktuell: true);
        var c = new Zeile("C", Indexstatus.InArbeit);

        Assert.Null(Indexregeln.Aktuell([a, b, c], a));
        Assert.Equal([true, false, false], new[] { a, b, c }.Select(z => z.Aktuell));
        Assert.Contains("in Arbeit", Indexregeln.Aktuell([a, b, c], c), StringComparison.Ordinal);
    }

    [Fact]
    public void Sperren_mit_Grund_nicht_den_aktuellen_und_wieder_freigeben()
    {
        var a = new Zeile("A", Indexstatus.Freigegeben);
        var b = new Zeile("B", Indexstatus.Freigegeben, aktuell: true);

        Assert.Contains("aktuell", Indexregeln.Sperren(b, "alt"), StringComparison.Ordinal);
        Assert.Equal("Der Sperrgrund fehlt.", Indexregeln.Sperren(a, " "));
        Assert.Null(Indexregeln.Sperren(a, " Werkzeug verschrottet "));
        Assert.Equal((Indexstatus.Gesperrt, "Werkzeug verschrottet"), (a.Status, a.Sperrgrund));

        Assert.Null(Indexregeln.Freigeben([a, b], a));
        Assert.Equal((Indexstatus.Freigegeben, false, (string?)null), (a.Status, a.Aktuell, a.Sperrgrund));
        Assert.True(b.Aktuell);
    }

    [Fact]
    public void Neu_braucht_Index_eindeutig_und_Grund_loeschen_nur_in_Arbeit()
    {
        Assert.Equal(["index", "aenderungsgrund"], Indexregeln.PruefeNeu(" ", null, null, []).Keys);
        Assert.Contains("gibt es", Indexregeln.PruefeNeu("b", "Fase", null, ["A", "B"])["index"], StringComparison.Ordinal);
        Assert.Contains("10 Zeichen", Indexregeln.PruefeNeu("12345678901", "x", null, [])["index"], StringComparison.Ordinal);
        Assert.Empty(Indexregeln.PruefeNeu("C", "Toleranz", "h7", ["A", "B"]));

        Assert.Null(Indexregeln.Loeschen(new Zeile("C", Indexstatus.InArbeit)));
        Assert.Contains("Nachweis", Indexregeln.Loeschen(new Zeile("A", Indexstatus.Freigegeben)), StringComparison.Ordinal);
    }

    [Fact]
    public void Zeichnungsteil_braucht_Zeichnungsnummer()
    {
        var w = new Artikelwerte("900", "Buchse", Artikelart.Fertigteil, Halbzeugform.Teil, new Masse(null, null, null, null, null), null, null, "STK", "STK", null, null, [],
            Zeichnungsteil: true);
        var (fehler, _) = Artikelregeln.Pruefe(w, _ => false);

        Assert.True(fehler.ContainsKey("zeichnungsnummer"));
        Assert.False(Artikelregeln.Pruefe(w with { Zeichnungsnummer = "Z-1" }, _ => false).Fehler.ContainsKey("zeichnungsnummer"));
    }
}
