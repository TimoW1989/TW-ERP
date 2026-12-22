using TwErp.Ressourcen.Contracts;
using TwErp.Ressourcen.Demo;
using TwErp.Ressourcen.Domain;

namespace TwErp.Ressourcen.Tests;

/// <summary>Technologie-Katalog und Zuordnung am Arbeitsplatz (Paket 5a): eigene Liste vor Vorgabe der Gruppe, leer = fehlt.</summary>
public class TechnologiezuordnungTests
{
    /// <summary>Kennungen stehen an Arbeitsplätzen und in gespeicherten Details: ergänzen ja, umbenennen nie.</summary>
    [Fact]
    public void Katalog_hat_feste_eindeutige_Kennungen()
    {
        Assert.Equal(["drehen", "fraesen", "bohren", "saegen", "hobeln", "lasern", "kanten", "schweissen", "montieren", "spritzguss", "pulverbeschichten", "plattenpressen", "sonstige"],
            Technologie.Alle.Select(t => t.Kennung));
        Assert.Equal(Technologie.Alle.Count, Technologie.Alle.Select(t => t.Bezeichnung).Distinct().Count());
        Assert.Equal("Fräsen", Technologie.Finde("fraesen")?.Bezeichnung);
        Assert.Null(Technologie.Finde("Fraesen"));
        Assert.Null(Technologie.Finde(null));
        Assert.All(Technologie.Alle, t => Assert.InRange(t.Kennung.Length, 1, Technologiezuordnung.KennungMaxLaenge));
    }

    [Theory]
    [InlineData("drehen,fraesen", "lasern", "drehen,fraesen")]
    [InlineData(null, "schweissen", "schweissen")]
    [InlineData("", "schweissen", "schweissen")]
    [InlineData(null, null, "")]
    [InlineData("drehen", null, "drehen")]
    public void Eigene_vor_Vorgabe_der_Gruppe(string? eigene, string? gruppe, string erwartet) =>
        Assert.Equal(erwartet, string.Join(',', Technologiezuordnung.Wirksam(eigene, gruppe)));

    [Fact]
    public void Text_und_Liste_sind_umkehrbar_und_behalten_die_Haupttechnologie_vorn()
    {
        Assert.Equal("fraesen,drehen", Technologiezuordnung.ZuText([" fraesen ", "", null, "drehen"]));
        Assert.Equal(["fraesen", "drehen"], Technologiezuordnung.AusText("fraesen,drehen"));
        Assert.Equal("", Technologiezuordnung.ZuText(null));
        Assert.True(Technologiezuordnung.ZuText(Technologie.Alle.Select(t => t.Kennung)).Length <= Technologiezuordnung.ListeMaxLaenge);
    }

    [Fact]
    public void Pruefung_meldet_unbekannt_doppelt_und_Sonstige_neben_anderen()
    {
        Assert.Null(Technologiezuordnung.Pruefe(null));
        Assert.Null(Technologiezuordnung.Pruefe([]));
        Assert.Null(Technologiezuordnung.Pruefe(["drehen", "fraesen"]));
        Assert.Null(Technologiezuordnung.Pruefe(["sonstige"]));
        Assert.Equal("Technologie „raeumen“ ist unbekannt.", Technologiezuordnung.Pruefe(["drehen", "raeumen"]));
        Assert.Contains("doppelt", Technologiezuordnung.Pruefe(["drehen", "drehen"]), StringComparison.Ordinal);
        Assert.Contains("steht allein", Technologiezuordnung.Pruefe(["drehen", "sonstige"]), StringComparison.Ordinal);
        Assert.Null(Technologiezuordnung.PruefeGruppe(" "));
        Assert.Null(Technologiezuordnung.PruefeGruppe("kanten"));
        Assert.Contains("unbekannt", Technologiezuordnung.PruefeGruppe("blech"), StringComparison.Ordinal);
    }

    [Fact]
    public void Jeder_Demoarbeitsplatz_hat_eine_gueltige_Technologie()
    {
        var gruppen = Demostamm.Gruppen.ToDictionary(g => g.Nummer, g => g.Technologie);
        Assert.All(Demostamm.Gruppen, g => Assert.Null(Technologiezuordnung.PruefeGruppe(g.Technologie)));
        Assert.All(Demostamm.Arbeitsplaetze, p =>
        {
            var wirksam = Technologiezuordnung.Wirksam(p.Technologien, gruppen[p.Gruppe]);
            Assert.NotEmpty(wirksam);
            Assert.Null(Technologiezuordnung.Pruefe(wirksam));
        });
        Assert.Equal("schweissen", Technologiezuordnung.Wirksam(null, gruppen["SWE"])[0]);
    }
}
