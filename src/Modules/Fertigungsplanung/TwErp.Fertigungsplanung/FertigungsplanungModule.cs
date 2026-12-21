using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Fertigungsplanung.Contracts;
using TwErp.Fertigungsplanung.Domain;
using TwErp.Fertigungsplanung.Persistenz;
using TwErp.Kernel.Data;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Persistenz;

namespace TwErp.Fertigungsplanung;

/// <summary>
/// Fertigungsplanung (Arbeitsvorbereitung): Arbeitsplätze und Gruppen, Schichtmodelle, Betriebskalender
/// und die daraus folgende Kapazität. Der Anwender legt seinen Maschinenpark selbst an.
/// </summary>
public sealed class FertigungsplanungModule : IModule
{
    /// <summary>Modulkennung, zugleich Routenpräfix und Datenbankschema.</summary>
    public const string Kennung = "fertigungsplanung";

    public ModuleManifest Manifest { get; } = new(Kennung, "Fertigungsplanung", "0.1.0", []);

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModulDbContext<FertigungsplanungDbContext>();
        services.AddScoped<IDemodaten, FertigungsplanungDemodaten>();
        // Öffentlicher Vertrag für andere Module (z. B. Kalkulation): Arbeitsplätze mit Satz.
        services.AddScoped<IArbeitsplatzAuskunft, ArbeitsplatzAuskunft>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/fertigungsplanung").WithTags("Fertigungsplanung");

        // Ohne Datenbank nutzbar: Bundesländer und Feiertagsvorschlag eines Jahres (optional mit Landesfeiertagen).
        api.MapGet("/feiertage/bundeslaender", () => Results.Ok(Bundeslaender.Alle));
        api.MapGet("/feiertage/vorschlag", (int? jahr, string? bundesland, bool? heiligabendSilvester) =>
            FeiertagsParameter.Lesen(jahr, bundesland) is { Fehler: { } fehler }
                ? fehler
                : Results.Ok(Feiertage.Vorschlag(jahr!.Value, FeiertagsParameter.Land(bundesland), heiligabendSilvester ?? false)));

        var gespeichert = api.MapGroup("").ErfordertDatenbankUndMandant();
        gespeichert.MapStammdaten();
        gespeichert.MapArbeitsplaetze();
        gespeichert.MapKapazitaet();
    }
}
