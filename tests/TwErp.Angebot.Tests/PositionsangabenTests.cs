using Microsoft.Extensions.DependencyInjection;
using TwErp.Angebot.Domain;
using TwErp.Angebot.Persistenz;
using TwErp.Material.Contracts;

namespace TwErp.Angebot.Tests;

/// <summary>Was das Angebot das Modul Material fragt, was es davon speichert und wo es ohne auskommt. Die Regeln selbst prüft TwErp.Material.Tests.</summary>
public class PositionsangabenTests
{
    /// <summary>Antwortet mit dem Werkstofftext der Position, sonst dem des Artikels.</summary>
    private sealed class Material(string? werkstoffAmArtikel) : IPositionsangaben
    {
        public List<Positionsanfrage> Anfragen { get; } = [];

        public Task<IReadOnlyList<Positionsangaben>> AngabenAsync(IReadOnlyList<Positionsanfrage> anfragen, CancellationToken ct = default)
        {
            Anfragen.AddRange(anfragen);
            return Task.FromResult<IReadOnlyList<Positionsangaben>>([.. anfragen.Select(a => (a.WerkstoffText ?? werkstoffAmArtikel) is { } w
                ? new Positionsangaben([new("werkstoff", "Werkstoff", w, Angabenstufe.Pflicht, 1)], [w], [], [], "1/0")
                : new Positionsangaben([], [], [new("werkstoff", "Werkstoff", "#/t/MM02?artikel=Z-1&feld=werkstoff", "Z-1")], [], "1/0"))]);
        }
    }

    private static Angebotsangaben Dienst(IPositionsangaben? material) =>
        new((material is null ? new ServiceCollection() : new ServiceCollection().AddSingleton(material)).BuildServiceProvider());

    private static (AngebotEintrag A, PositionEintrag P) Angebot(Angebotspositionsart art = Angebotspositionsart.Kalkulation, string? werkstoff = null)
    {
        var a = new AngebotEintrag { Id = Guid.NewGuid(), Partner = "100001" };
        var p = new PositionEintrag { Id = Guid.NewGuid(), Nummer = 10, Art = art, Artikel = "Z-1", ArtikelIndex = "B", Zeichnungsnummer = "Z-1", KundenSachnummer = "K-9", Bezeichnung = "Buchse", Werkstoff = werkstoff };
        a.Positionen.Add(p);
        a.Mengenzeilen.Add(new() { Id = Guid.NewGuid(), PositionId = p.Id, Menge = 50 });
        return (a, p);
    }

    [Fact]
    public async Task Fragt_mit_Artikel_Index_und_Kunde_des_Angebots()
    {
        var material = new Material("C45 (1.0503)");
        var (a, p) = Angebot();
        a.Sprache = "en";
        var stand = (await Dienst(material).LesenAsync(a, default))[p.Id];
        var anfrage = Assert.Single(material.Anfragen);
        Assert.Equal((Belegzweck.Angebot, "Z-1", "B", "100001", true, "STK", 50m), (anfrage.Zweck, anfrage.Artikel, anfrage.Index, anfrage.Partner, anfrage.Englisch, anfrage.Preiseinheit, anfrage.Menge));
        Assert.Equal(["C45 (1.0503)"], stand.Angaben.Zeilen);
        Assert.Empty(stand.Abweichungen);
    }

    [Fact]
    public async Task Abweichung_vom_Artikel_wird_gezeigt_Leeren_uebernimmt_ihn()
    {
        var (a, p) = Angebot(werkstoff: "42CrMo4");
        var stand = (await Dienst(new Material("C45")).LesenAsync(a, default))[p.Id];
        Assert.Equal(["42CrMo4"], stand.Angaben.Zeilen);
        Assert.Equal(new Angabenabweichung("werkstoff", "42CrMo4", "C45"), Assert.Single(stand.Abweichungen));
        p.Werkstoff = null;
        Assert.Equal(["C45"], (await Dienst(new Material("C45")).LesenAsync(a, default))[p.Id].Angaben.Zeilen);
        // Weiß der Artikel nichts, weicht nichts ab.
        p.Werkstoff = "42CrMo4";
        Assert.Empty((await Dienst(new Material(null)).LesenAsync(a, default))[p.Id].Abweichungen);
    }

    [Fact]
    public async Task Ausgegebene_Version_zeigt_den_Stand_von_damals()
    {
        var (a, p) = Angebot();
        p.Angaben = (await Dienst(new Material("C45")).LesenAsync(a, default))[p.Id].Angaben.AlsJson();
        a.Status = Angebotsstatus.Freigegeben;
        var material = new Material("inzwischen anders");
        var stand = (await Dienst(material).LesenAsync(a, default))[p.Id];
        Assert.Equal(["C45"], stand.Angaben.Zeilen);
        Assert.Equal(("werkstoff", "C45", "1/0"), (stand.Angaben.Angaben[0].Kennung, stand.Angaben.Angaben[0].Text, stand.Angaben.Katalogstand));
        Assert.Empty(material.Anfragen);
        // Vor dem Katalog ausgegeben: die Werte der Position, wie sie damals im Beleg standen.
        (p.Angaben, p.Werkstoff, p.Oberflaeche, p.GewichtKg) = (null, "C45 (1.0503)", "brüniert", 0.15m);
        Assert.Equal(["C45 (1.0503) · brüniert", "Zeichnung Z-1, Index B · Ihre Sachnummer K-9", "0,15\u00a0kg/Stk"], (await Dienst(material).LesenAsync(a, default))[p.Id].Angaben.Zeilen);
    }

    [Theory]
    [InlineData(Angebotspositionsart.Einmalkosten, "Z-1", false)]
    [InlineData(Angebotspositionsart.Text, "Z-1", false)]
    [InlineData(Angebotspositionsart.Frei, null, false)]
    [InlineData(Angebotspositionsart.Frei, "Z-1", true)]
    [InlineData(Angebotspositionsart.Kalkulation, null, true)]
    public async Task Nur_Teile_brauchen_Angaben(Angebotspositionsart art, string? zeichnung, bool gefragt)
    {
        var (a, p) = Angebot(art);
        (p.Zeichnungsnummer, p.Artikel) = (zeichnung, art == Angebotspositionsart.Frei ? null : "Z-1");
        var material = new Material(null);
        var stand = (await Dienst(material).LesenAsync(a, default))[p.Id];
        Assert.Equal((gefragt, gefragt), (material.Anfragen.Count == 1, stand.Fehlend.Count == 1));
        Assert.Equal(art == Angebotspositionsart.Frei && gefragt ? "fertigteil-sonstig" : null, material.Anfragen.FirstOrDefault()?.Vorlage);
        Assert.True(art != Angebotspositionsart.Einmalkosten || stand.Angaben.Zeilen.Count == 0);
    }

    [Fact]
    public async Task Ohne_das_Modul_Material_steht_im_Beleg_was_an_der_Position_steht()
    {
        var (a, p) = Angebot(werkstoff: "C45");
        a.Sprache = "en";
        var stand = (await Dienst(null).LesenAsync(a, default))[p.Id];
        Assert.Equal(["C45", "Drawing Z-1, revision B · Your part no. K-9"], stand.Angaben.Zeilen);
        Assert.Empty(stand.Fehlend);
    }

    [Theory]
    [InlineData("Einmalkosten zu Position 20", 20)]
    [InlineData("Einmalkosten zu Position 20, nach Aufwand", null)]
    [InlineData(null, null)]
    public void Alter_Bezug_der_Einmalkosten(string? text, int? position) => Assert.Equal(position, Angebotsangaben.AlterBezug(text));
}
