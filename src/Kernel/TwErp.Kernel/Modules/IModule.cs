using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace TwErp.Kernel.Modules;

/// <summary>
/// Vertrag jedes Fachmoduls. Ein Modul registriert seine Dienste und Endpunkte
/// selbst; der Host kennt nur diese Schnittstelle.
/// </summary>
public interface IModule
{
    ModuleManifest Manifest { get; }

    void RegisterServices(IServiceCollection services, IConfiguration configuration);

    void MapEndpoints(IEndpointRouteBuilder endpoints);
}
