using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Tenancy;

namespace TwErp.Kernel.Persistenz;

/// <summary>
/// Vorprüfung für Endpunkte, die gespeicherte Daten lesen oder schreiben:
/// 503 ohne Datenbank, 400 bei ungültigem <c>X-Mandant</c>, 404 bei unbekanntem Mandanten.
/// </summary>
public static class PersistenzFilter
{
    public static TBuilder ErfordertDatenbankUndMandant<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter(async (context, next) =>
        {
            var problem = await PruefeAsync(context.HttpContext);
            return problem ?? await next(context);
        });

    /// <summary>Liefert die Fehlerantwort oder null, wenn Datenbank und Mandant passen.</summary>
    public static async Task<IResult?> PruefeAsync(HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(http);
        var dienste = http.RequestServices;

        if (!dienste.GetRequiredService<DatenbankOptionen>().IstKonfiguriert)
        {
            return Results.Problem(
                title: "Keine Datenbank konfiguriert",
                detail: $"Die Verbindungszeichenfolge 'ConnectionStrings:{DatenbankOptionen.Verbindungsname}' fehlt. "
                    + "Berechnungen funktionieren weiter, gespeicherte Daten erst mit Datenbank (siehe docs/ENTWICKLUNG.md, Abschnitt Datenbank).",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        var kontext = dienste.GetRequiredService<MandantKontext>();
        if (kontext.HeaderWert is { } wert && !MandantKontext.IstGueltig(wert))
        {
            return Results.Problem(
                title: "Ungültiger Mandant",
                detail: $"Der Header {MandantKontext.Header} muss 1 bis 10 Ziffern oder Buchstaben enthalten.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        var mandant = await dienste.GetRequiredService<IMandantVerzeichnis>().FindeAsync(kontext.Nummer, http.RequestAborted);
        if (mandant is null)
        {
            return Results.Problem(
                title: "Mandant unbekannt",
                detail: $"Mandant {kontext.Nummer} ist nicht angelegt.",
                statusCode: StatusCodes.Status404NotFound);
        }

        return null;
    }
}
