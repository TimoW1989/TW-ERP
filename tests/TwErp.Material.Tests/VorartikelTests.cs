using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using TwErp.Material.Domain;

namespace TwErp.Material.Tests;

/// <summary>Vorartikel: Schlüssel der Dublettenprüfung, Statusübergänge, was zur Freigabe fehlt.</summary>
public class VorartikelTests
{
    [Theory]
    [InlineData("Z-2041-07", "Z204107")]
    [InlineData(" z 2041.07 ", "Z204107")]
    [InlineData("z‑2041–07", "Z204107")]
    [InlineData("A_12/3", "A_12/3")]
    [InlineData("-- .", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Zeichnungsschluessel_ohne_Leerzeichen_Punkte_Bindestriche(string? eingabe, string? erwartet) =>
        Assert.Equal(erwartet, Vorartikelregeln.Zeichnungsschluessel(eingabe));

    [Theory]
    [InlineData("  Muster   GmbH ", "MUSTER GMBH")]
    [InlineData("Muster GmbH & Co. KG", "MUSTER GMBH & CO. KG")]
    [InlineData(" ", null)]
    public void Kundenschluessel_ohne_Gross_Klein_und_doppelte_Leerzeichen(string eingabe, string? erwartet) =>
        Assert.Equal(erwartet, Vorartikelregeln.Kundenschluessel(eingabe));

    [Property]
    public bool Normalisierung_ist_idempotent(NonNull<string> s) =>
        Vorartikelregeln.Zeichnungsschluessel(Vorartikelregeln.Zeichnungsschluessel(s.Get)) == Vorartikelregeln.Zeichnungsschluessel(s.Get)
        && Vorartikelregeln.Kundenschluessel(Vorartikelregeln.Kundenschluessel(s.Get)) == Vorartikelregeln.Kundenschluessel(s.Get);

    /// <summary>Eine Zeichnungsnummer in zwei zufälligen Schreibweisen (Trenner, Groß/Klein) ergibt denselben Schlüssel, eine andere Nummer nie.</summary>
    [Property]
    public Property Zwei_Schreibweisen_sind_eine_Zeichnung()
    {
        var zeichen = Gen.Elements("ABCXYZ0123456789/_".ToCharArray());
        var trenner = Gen.Elements("", " ", "-", ".", "–", " - ");
        var schreibweise = Gen.Choose(0, 1);
        var gen =
            from kern in Gen.ListOf(zeichen, 8)
            from t1 in Gen.ListOf(trenner, 8)
            from t2 in Gen.ListOf(trenner, 8)
            from g in Gen.ListOf(schreibweise, 8)
            select (Kern: string.Concat(kern), A: Schreibe(kern, t1, g), B: Schreibe(kern, t2, [.. g.Select(x => 1 - x)]));
        return Prop.ForAll(gen.ToArbitrary(), f =>
            Vorartikelregeln.Zeichnungsschluessel(f.A) == Vorartikelregeln.Zeichnungsschluessel(f.B)
            && Vorartikelregeln.Zeichnungsschluessel(f.A) == f.Kern
            && Vorartikelregeln.Zeichnungsschluessel(f.A + "1") != f.Kern);

        static string Schreibe(IEnumerable<char> kern, IEnumerable<string> trenner, IEnumerable<int> gross) =>
            string.Concat(kern.Zip(trenner, gross).Select(x => (x.Third == 1 ? x.First : char.ToLowerInvariant(x.First)) + x.Second));
    }

    [Fact]
    public void Statusautomat_zurueck_zum_Vorartikel_nur_aus_dem_Archiv()
    {
        var erlaubt = from von in Enum.GetValues<Artikelstatus>() from nach in Enum.GetValues<Artikelstatus>() where Vorartikelregeln.DarfWechseln(von, nach) select $"{von}>{nach}";
        Assert.Equal(["Vorartikel>Freigegeben", "Vorartikel>Archiviert", "Freigegeben>Archiviert", "Archiviert>Vorartikel"], erlaubt);
    }

    private sealed class Zeile(string index, Indexstatus status) : IIndexzeile
    {
        public string Index { get; } = index;

        public Indexstatus Status { get; set; } = status;

        public bool Aktuell { get; set; }

        public string? Sperrgrund { get; set; }
    }

    [Fact]
    public void Freigabe_braucht_Gewicht_und_den_bestellten_Index_freigegeben()
    {
        IIndexzeile[] indizes = [new Zeile("A", Indexstatus.Freigegeben), new Zeile("B", Indexstatus.InArbeit)];
        static Dictionary<string, string> F(IIndexzeile[] i, string? index = null, bool gewicht = true, Artikelstatus status = Artikelstatus.Vorartikel, bool gesperrt = false) =>
            Vorartikelregeln.Freigabehindernisse(status, gesperrt, new Dictionary<string, string>(), gewicht, i, index);

        Assert.Empty(F(indizes));
        Assert.Empty(F(indizes, "a"));
        Assert.Contains("in Arbeit", F(indizes, "B")["index"], StringComparison.Ordinal);
        Assert.Contains("gibt es", F(indizes, "C")["index"], StringComparison.Ordinal);
        Assert.Contains("Kein Zeichnungsindex", F([indizes[1]])["index"], StringComparison.Ordinal);
        Assert.Equal(["index", "stueckgewichtKg"], F([], gewicht: false).Keys.Order());
        Assert.Equal(["status"], F(indizes, status: Artikelstatus.Freigegeben).Keys);
        Assert.Equal(["status"], F(indizes, status: Artikelstatus.Archiviert).Keys);
        Assert.Equal(["gesperrt"], F(indizes, gesperrt: true).Keys);
        Assert.Equal(["index", "werkstoff"], Vorartikelregeln.Freigabehindernisse(Artikelstatus.Vorartikel, false, new Dictionary<string, string> { ["werkstoff"] = "fehlt" }, true, [], null).Keys.Order());
    }

    [Theory]
    [InlineData(Artikelstatus.Vorartikel, false, true, false, true)]
    [InlineData(Artikelstatus.Vorartikel, false, false, true, true)]
    [InlineData(Artikelstatus.Vorartikel, false, false, false, false)]
    [InlineData(Artikelstatus.Vorartikel, true, true, true, false)]
    [InlineData(Artikelstatus.Freigegeben, false, true, true, false)]
    [InlineData(Artikelstatus.Archiviert, false, true, true, false)]
    public void Berichtigen_darf_der_Erfasser_bis_zur_Freigabe(Artikelstatus status, bool gesperrt, bool selbst, bool darfAendern, bool erwartet) =>
        Assert.Equal(erwartet, Vorartikelregeln.DarfBerichtigen(status, gesperrt, selbst, darfAendern));

    [Fact]
    public void Loeschen_nur_frisch_angelegt_nie_freigegeben_nicht_wieder_angefragt()
    {
        var angelegt = new DateTimeOffset(2026, 12, 22, 8, 0, 0, TimeSpan.Zero);
        string? H(double stunden, Artikelstatus status = Artikelstatus.Vorartikel, DateTimeOffset? angefragt = null, DateTimeOffset? index = null) =>
            Vorartikelregeln.Loeschhindernis(status, angelegt, angefragt ?? angelegt, [index, null], angelegt.AddHours(stunden));

        Assert.Null(H(0));
        Assert.Null(H(24));
        Assert.Contains("24 Stunden", H(24.01), StringComparison.Ordinal);
        // MM01 legt den Artikel samt freigegebenem Index im selben Augenblick an: ein Irrtum lässt sich noch löschen.
        Assert.Null(H(1, Artikelstatus.Freigegeben, index: angelegt));
        Assert.Contains("nach einer Freigabe", H(1, Artikelstatus.Freigegeben, index: angelegt.AddMinutes(1)), StringComparison.Ordinal);
        // Aus dem Archiv zurückgeholt: Vorartikel, aber schon einmal freigegeben gewesen.
        Assert.Contains("nach einer Freigabe", H(1, index: angelegt.AddMinutes(1)), StringComparison.Ordinal);
        Assert.Contains("wieder angefragt", H(1, angefragt: angelegt.AddMinutes(1)), StringComparison.Ordinal);
        Assert.Contains("archiviert", H(1, Artikelstatus.Archiviert), StringComparison.Ordinal);
    }

    /// <summary>Mit der Anfrageposition entfällt nur, was nie freigegeben oder gesperrt war; der letzte Index bleibt immer.</summary>
    [Fact]
    public void Mit_der_Position_entfaellt_nur_ein_unberuehrter_Vorartikel()
    {
        static Zeile I(string index, Indexstatus status = Indexstatus.InArbeit) => new(index, status);

        Assert.Null(Vorartikelregeln.Verbleib(Artikelstatus.Vorartikel, false, [I("A"), I("B")]));
        Assert.Equal("Er ist freigegeben.", Vorartikelregeln.Verbleib(Artikelstatus.Freigegeben, false, [I("A")]));
        Assert.Equal("Er ist archiviert.", Vorartikelregeln.Verbleib(Artikelstatus.Archiviert, false, [I("A")]));
        Assert.Equal("Er ist gesperrt.", Vorartikelregeln.Verbleib(Artikelstatus.Vorartikel, true, [I("A")]));
        Assert.Equal("Index A ist freigegeben.", Vorartikelregeln.Verbleib(Artikelstatus.Vorartikel, false, [I("A", Indexstatus.Freigegeben), I("B")]));

        Assert.Null(Vorartikelregeln.IndexVerbleib(I("B"), 2));
        Assert.Equal("Er ist der einzige am Artikel.", Vorartikelregeln.IndexVerbleib(I("B"), 1));
        Assert.Equal("Er ist freigegeben.", Vorartikelregeln.IndexVerbleib(I("B", Indexstatus.Freigegeben), 2));
    }

    [Theory]
    [InlineData(false, false, null, true)]
    [InlineData(true, false, null, false)]
    [InlineData(true, false, "  ", false)]
    [InlineData(true, false, "Zeichnung falsch", true)]
    [InlineData(true, true, null, true)]
    public void Sperren_braucht_einen_Grund_alte_Sperren_nicht(bool gesperrt, bool schonGesperrt, string? grund, bool gueltig) =>
        Assert.Equal(gueltig, Vorartikelregeln.Sperrgrundfehler(gesperrt, schonGesperrt, grund) is null);

    [Fact]
    public void Sperrgrund_hoechstens_200_Zeichen()
    {
        Assert.Null(Vorartikelregeln.Sperrgrundfehler(true, false, new string('x', 200)));
        Assert.NotNull(Vorartikelregeln.Sperrgrundfehler(true, true, new string('x', 201)));
    }

    [Fact]
    public void Archivgrenze_zaehlt_Kalendermonate() =>
        Assert.Equal(new DateTimeOffset(2024, 12, 22, 8, 0, 0, TimeSpan.Zero), Vorartikelregeln.Archivgrenze(new(2026, 12, 22, 8, 0, 0, TimeSpan.Zero), Vorartikelregeln.ArchivfristMonate));
}
