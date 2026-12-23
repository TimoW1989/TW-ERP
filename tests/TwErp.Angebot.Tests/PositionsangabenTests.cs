using Microsoft.Extensions.DependencyInjection;
using TwErp.Angebot.Domain;
using TwErp.Angebot.Persistenz;
using TwErp.Kalkulation.Contracts;
using TwErp.Kernel.Mengen;
using TwErp.Material.Contracts;

namespace TwErp.Angebot.Tests;

/// <summary>Angaben zum Artikel an der Position: was übernommen wird, was im Beleg steht und was als fehlend gemeldet wird.</summary>
public class PositionsangabenTests
{
    private static readonly Artikelumrechnung Stueck = null!;

    private sealed class Stamm(params ArtikelInfo[] artikel) : IArtikelAuskunft, IWerkstoffAuskunft
    {
        private static readonly WerkstoffInfo[] Werkstoffe = [new("1.0503", "C45", "Stahl", 7.85m, "P2", false), new("1.7225", "42CrMo4", "Stahl", 7.85m, "P3", false)];

        public Task<IReadOnlyList<ArtikelInfo>> LesenAsync(IReadOnlyCollection<string> nummern, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<ArtikelInfo>>([.. artikel.Where(a => nummern.Contains(a.Nummer))]);

        public Task<IReadOnlyList<ArtikelInfo>> SucheAsync(string text, int max, bool mitVorartikeln = false, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<ArtikelInfo>> PlattenAsync(string werkstoff, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<WerkstoffInfo>> AlleAsync(CancellationToken ct = default) => throw new NotSupportedException();

        public Task<WerkstoffInfo?> AusTextAsync(string text, CancellationToken ct = default) => throw new NotSupportedException();

        Task<IReadOnlyList<WerkstoffInfo>> IWerkstoffAuskunft.LesenAsync(IReadOnlyCollection<string> nummern, CancellationToken ct) => Task.FromResult<IReadOnlyList<WerkstoffInfo>>([.. Werkstoffe.Where(w => nummern.Contains(w.Nummer))]);
    }

    private static Zeichnungsteilangaben Angaben(params ArtikelInfo[] artikel)
    {
        var stamm = new Stamm(artikel);
        return new(new ServiceCollection().AddSingleton<IArtikelAuskunft>(stamm).AddSingleton<IWerkstoffAuskunft>(stamm).BuildServiceProvider());
    }

    private static ArtikelInfo Artikel(string? werkstoff, string art = "Fertigteil", Zeichnungsangaben? zeichnung = null) =>
        new("Z-1", "Buchse", art, werkstoff, "Teil", 0m, "Neuware", false, Stueck, "STK", null, null, false, Zeichnungsteil: true, LautZeichnung: zeichnung);

    private static Mappenposition Quelle(string? werkstoff, string? oberflaeche = null, decimal? kg = null) =>
        new(1, "Z-1", "B", false, "Z-1", "Buchse", "K-9", werkstoff, [50], 50, null, 15, Mappenpositionsstatus.Freigegeben, 77, 1, null) { Oberflaeche = oberflaeche, GewichtKg = kg };

    private static PositionEintrag Position(Angebotspositionsart art = Angebotspositionsart.Kalkulation) => new() { Art = art, Artikel = "Z-1", ArtikelIndex = "B", Zeichnungsnummer = "Z-1", KundenSachnummer = "K-9", Bezeichnung = "Buchse" };

    [Fact]
    public async Task Vollstaendige_Angaben_stehen_in_drei_Zeilen()
    {
        var (angaben, p) = (Angaben(Artikel("1.0503")), Position());
        await angaben.UebernehmenAsync(p, Quelle("C45", "brüniert", 0.15m), default);
        Assert.Equal(["C45 (1.0503) · brüniert", "Zeichnung Z-1, Index B · Ihre Sachnummer K-9", "0,15\u00a0kg/Stk"], angaben.Angaben(p).Zeilen);
        Assert.Empty(angaben.Angaben(p).Fehlend);
    }

    [Fact]
    public async Task Ohne_Angabe_in_der_Anfrage_gilt_die_Zeichnung_am_Artikel()
    {
        var (angaben, p) = (Angaben(Artikel(null, zeichnung: new("PA6", "natur", 0.02m))), Position());
        await angaben.UebernehmenAsync(p, Quelle(null), default);
        Assert.Equal(("PA6", "natur", 0.02m), (p.Werkstoff, p.Oberflaeche, p.GewichtKg));
    }

    [Fact]
    public async Task Fehlendes_wird_gemeldet_und_steht_nicht_im_Beleg()
    {
        var (angaben, p) = (Angaben(Artikel(null)), Position());
        await angaben.UebernehmenAsync(p, Quelle(null), default);
        Assert.Equal(["Werkstoff", "Oberfläche"], angaben.Angaben(p).Fehlend);
        Assert.Equal(["Zeichnung Z-1, Index B · Ihre Sachnummer K-9"], angaben.Angaben(p).Zeilen);
    }

    [Fact]
    public async Task Baugruppe_braucht_keinen_Werkstoff()
    {
        var (angaben, p) = (Angaben(Artikel(null, Zeichnungsteilangaben.Baugruppe)), Position());
        await angaben.UebernehmenAsync(p, Quelle(null, "lackiert", 1.0824m), default);
        Assert.Empty(angaben.Angaben(p).Fehlend);
        Assert.Equal(["lackiert", "Zeichnung Z-1, Index B · Ihre Sachnummer K-9", "1,0824\u00a0kg/Stk"], angaben.Angaben(p).Zeilen);
    }

    [Fact]
    public void Einmalkosten_Text_und_freie_Leistung_ohne_Zeichnung_fehlt_nichts()
    {
        var angaben = Angaben();
        Assert.Empty(angaben.Angaben(Position(Angebotspositionsart.Einmalkosten)).Zeilen);
        Assert.Empty(angaben.Angaben(Position(Angebotspositionsart.Einmalkosten)).Fehlend);
        Assert.Empty(angaben.Angaben(Position(Angebotspositionsart.Text)).Fehlend);
        Assert.Empty(angaben.Angaben(new PositionEintrag { Art = Angebotspositionsart.Frei, Bezeichnung = "Prüfprotokoll" }).Fehlend);
        Assert.Equal(["Werkstoff", "Oberfläche"], angaben.Angaben(new PositionEintrag { Art = Angebotspositionsart.Frei, Bezeichnung = "Platte", Zeichnungsnummer = "Z-2" }).Fehlend);
    }

    /// <summary>Früher stand dann „Zeichnung“ mit der Artikelnummer im Beleg.</summary>
    [Fact]
    public void Ohne_Zeichnungsnummer_steht_nie_die_Artikelnummer_als_Zeichnung()
    {
        var p = Position();
        (p.Zeichnungsnummer, p.Werkstoff, p.Oberflaeche) = (null, "C45 (1.0503)", "blank");
        var a = Angaben().Angaben(p);
        Assert.Equal(["C45 (1.0503) · blank", "Ihre Sachnummer K-9"], a.Zeilen);
        Assert.Equal(["Zeichnungsnummer"], a.Fehlend);
    }

    [Theory]
    [InlineData("C45", "1.0503", "C45", "C45 (1.0503)")]
    [InlineData("42CrMo4+QT", "1.7225", "42CrMo4", "42CrMo4+QT (1.7225)")]
    [InlineData("C45 (1.0503)", "1.0503", "C45", "C45 (1.0503)")]
    [InlineData("1.0503", "1.0503", "C45", "C45 (1.0503)")]
    [InlineData("C45E", "1.0503", "C45", "C45E")] // anderer Werkstoff (1.1191): die Nummer wäre falsch
    [InlineData("Baustahl", "1.0503", "C45", "Baustahl")]
    [InlineData(" ", "1.0503", "C45", "C45 (1.0503)")]
    [InlineData(null, "REIN", "REIN", "REIN")]
    [InlineData("PA6", null, null, "PA6")]
    [InlineData(null, null, null, null)]
    public void Werkstoff_mit_Kurzname_und_Nummer_nur_wenn_beide_denselben_meinen(string? zeichnung, string? nummer, string? name, string? erwartet) =>
        Assert.Equal(erwartet, Zeichnungsteilangaben.Werkstofftext(zeichnung, nummer, name));
}
