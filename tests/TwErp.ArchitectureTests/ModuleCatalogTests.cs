using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Modules;

namespace TwErp.ArchitectureTests;

public class ModuleCatalogTests
{
    private sealed class TestModul(string id, params string[] dependsOn) : IModule
    {
        public ModuleManifest Manifest { get; } = new(id, id, "1.0.0", dependsOn);
        public void RegisterServices(IServiceCollection services, IConfiguration configuration) { }
        public void MapEndpoints(IEndpointRouteBuilder endpoints) { }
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
}
