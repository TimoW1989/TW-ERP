using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kalkulation.Demo;
using TwErp.Kalkulation.Domain;
using TwErp.Kalkulation.Domain.Detail;
using TwErp.Kalkulation.Persistenz;
using TwErp.Kernel.Data;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Persistenz;

namespace TwErp.Kalkulation;

public sealed class KalkulationModule : IModule
{
    /// <summary>Modulkennung, zugleich Routenpräfix und Datenbankschema.</summary>
    public const string Kennung = "kalkulation";

    public ModuleManifest Manifest { get; } = new(Kennung, "Kalkulation", "0.1.0", []);

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        // Die Zuschlagskalkulation selbst ist reine Fachlogik; gespeichert wird im Schema "kalkulation".
        services.AddModulDbContext<KalkulationDbContext>();
        services.AddScoped<IDemodaten, KalkulationDemodaten>();

        // Detailkalkulation: jeder Elementtyp ist ein Plug-in (IBearbeitungselement). Weitere Technologien
        // (Fräsen, Sägen …) registrieren hier oder in einem eigenen Modul zusätzliche Typen; der Katalog sammelt alle.
        foreach (var typ in Elementkatalog.Standardtypen())
        {
            services.AddSingleton(typ);
        }
        services.AddSingleton(sp => new Elementkatalog(sp.GetServices<IBearbeitungselement>()));
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api/kalkulation").WithTags("Kalkulation");

        api.MapPost("/berechnen", (Kalkulationsauftrag auftrag) => Ausfuehren(() => Zuschlagskalkulation.Berechne(auftrag)));

        // Losgrößen kommen aus der Abfrage (?losgroessen=1&losgroessen=10), der Auftrag aus dem Body;
        // zwei Body-Parameter kann Minimal API nicht binden.
        api.MapPost("/staffel", (Kalkulationsauftrag auftrag, [FromQuery] int[] losgroessen) =>
            Ausfuehren(() => Zuschlagskalkulation.Staffel(auftrag, losgroessen)));

        api.MapGet("/beispiel", (int? losgroesse) =>
            Ausfuehren(() => Zuschlagskalkulation.Berechne(Beispielkalkulation.Konsole(losgroesse ?? 50))));

        // Eingaben des Beispielteils als Vorlage für die Oberfläche (ohne Datenbank).
        api.MapGet("/beispiel/auftrag", () => Results.Ok(Beispielkalkulation.Konsole()));

        api.MapGet("/beispiel/staffel", () =>
            Ausfuehren(() => Zuschlagskalkulation.Staffel(Beispielkalkulation.Konsole(), [1, 10, 50, 100, 500])));

        // Gespeicherte Kalkulationen je Mandant: GET/POST /api/kalkulation, GET/PUT/DELETE /api/kalkulation/{id}.
        api.MapGespeicherteKalkulationen();

        // Detailkalkulation: /detail/stamm, /detail/berechnen, Detail je Arbeitsgang, Schnittwerte, Bausteinbibliothek.
        api.MapDetailkalkulation();
    }

    private static IResult Ausfuehren<T>(Func<T> berechnung)
    {
        try
        {
            return Results.Ok(berechnung());
        }
        catch (ArgumentException ex)
        {
            return Results.Problem(title: "Kalkulation nicht möglich", detail: ex.Message.Split(" (Parameter")[0], statusCode: StatusCodes.Status400BadRequest);
        }
    }
}
