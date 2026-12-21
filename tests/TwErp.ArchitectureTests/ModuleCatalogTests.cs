using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Modules;

namespace TwErp.ArchitectureTests;

public class ModuleCatalogTests
{
    private sealed class TestModul(string id, params string[] dependsOn) : IModule
    {
        public ModuleManifest Manifest { get; init; } = new(id, id, "1.0.0", dependsOn);
        public void RegisterServices(IServiceCollection services, IConfiguration configuration) { }
        public void MapEndpoints(IEndpointRouteBuilder endpoints) { }
    }

    private static TestModul Umbenannt(string id, params string[] frueher)
    {
        var modul = new TestModul(id);
        return new TestModul(id) { Manifest = modul.Manifest with { FruehereKennungen = frueher } };
    }

    [Fact]
    public void Module_werden_nach_Abhaengigkeiten_sortiert()
    {
        var catalog = new ModuleCatalog([
            new TestModul("fertigung", "auftrag", "kalkulation"),
            new TestModul("auftrag", "kalkulation"),
            new TestModul("kalkulation"),
        ]);

        Assert.Equal(["kalkulation", "auftrag", "fertigung"], catalog.Modules.Select(m => m.Manifest.Id));
    }

    [Fact]
    public void Fehlende_Abhaengigkeit_verhindert_den_Start()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new ModuleCatalog([new TestModul("fertigung", "auftrag")]));
        Assert.Contains("'auftrag'", ex.Message);
    }

    [Fact]
    public void Kreis_wird_erkannt()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new ModuleCatalog([
            new TestModul("a", "b"),
            new TestModul("b", "a"),
        ]));
        Assert.Contains("Kreis", ex.Message);
    }

    [Fact]
    public void Doppeltes_Modul_wird_abgelehnt()
    {
        Assert.Throws<InvalidOperationException>(() => new ModuleCatalog([new TestModul("a"), new TestModul("A")]));
    }

    [Fact]
    public void Fruehere_Kennung_schreibt_Schluessel_auf_die_neue_um()
    {
        var catalog = new ModuleCatalog([Umbenannt("ressourcen", "fertigungsplanung"), new TestModul("kalkulation")]);

        Assert.Equal(["fertigungsplanung"], catalog.FruehereKennungen("ressourcen"));
        Assert.Empty(catalog.FruehereKennungen("kalkulation"));
        Assert.Equal("ressourcen.arbeitsplatz.sehen", catalog.Umgeschrieben("fertigungsplanung.arbeitsplatz.sehen"));
        Assert.Null(catalog.Umgeschrieben("ressourcen.arbeitsplatz.sehen"));
        Assert.Null(catalog.Umgeschrieben("kalkulation.kalkulation.sehen"));
        Assert.Null(catalog.Umgeschrieben("fertigungsplanungx.a.b"));
        Assert.Null(catalog.Umgeschrieben("fertigungsplanung"));
    }

    [Theory]
    [InlineData("kalkulation", "heute die Kennung")]
    [InlineData("benutzer", "heute die Kennung")]
    [InlineData("Alt-Name", "nur aus a-z")]
    public void Ungueltige_fruehere_Kennung_verhindert_den_Start(string frueher, string meldung)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new ModuleCatalog([Umbenannt("ressourcen", frueher), new TestModul("kalkulation")]));
        Assert.Contains(meldung, ex.Message);
    }

    [Fact]
    public void Fruehere_Kennung_nur_einmal()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new ModuleCatalog([Umbenannt("a", "alt"), Umbenannt("b", "alt")]));
        Assert.Contains("mehrfach", ex.Message);
    }
}
