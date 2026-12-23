using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Druck.Contracts;
using TwErp.Druck.Persistenz;
using TwErp.Kernel.Data;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Objekte;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Sicherheit;

namespace TwErp.Druck;

/// <summary>
/// Belegdienst (docs/konzepte/angebot.md, Abschnitt 8): macht aus einem neutralen Beleg ein PDF mit dem Briefkopf des Mandanten und hält die
/// Textbausteine. Plattformmodul: Es kennt weder Fachmodule noch die Ablage der Dokumente.
/// </summary>
public sealed class DruckModule : IModule
{
    /// <summary>Modulkennung, zugleich Routenpräfix und Datenbankschema.</summary>
    public const string Kennung = "druck";

    public ModuleManifest Manifest { get; } = new(Kennung, "Belegdruck", "0.1.0", [], DruckBerechtigungen.Alle, new Dictionary<string, IReadOnlyList<string>>())
    {
        Schicht = Schicht.Plattform,
        Transaktionscodes = [new("OVT1", "Briefkopf und Textbausteine", DruckBerechtigungen.VorlageAendern)],
    };

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModulDbContext<DruckDbContext>();
        services.AddScoped<IDemodaten, DruckDemodaten>();
        services.AddScoped<IBelegdruck, Belegdruck>();
        services.AddScoped<IBelegtexte, Belegtexte>();
        services.AddScoped<IPartnerbezug, DruckPartnerbezug>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/druck").WithTags("Belegdruck");
        api.MapGet("/stamm", () => Results.Ok(DruckEndpunkte.Stamm())).Berechtigung(DruckBerechtigungen.VorlageAendern);
        api.MapGroup("").ErfordertDatenbankUndMandant().MapDruck();
    }
}

/// <summary>Berechtigungen des Moduls. Ab Werk hat sie nur der Administrator.</summary>
public static class DruckBerechtigungen
{
    public const string VorlageAendern = "druck.vorlage.aendern";

    public static IReadOnlyList<Berechtigung> Alle { get; } =
    [
        new(VorlageAendern, "Briefkopf und Textbausteine der Belege pflegen (OVT1)", "Belege"),
    ];
}
