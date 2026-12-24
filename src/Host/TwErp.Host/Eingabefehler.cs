using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;

namespace TwErp.Host;

/// <summary>
/// Eine Anfrage, die sich nicht lesen lässt (2,5 Stück, Text statt Zahl), ist ein Fehler der Eingabe und keiner des Servers: 400 mit dem Feld und einem Satz,
/// was dort stehen muss, in derselben Form wie jede andere Feldmeldung.
/// </summary>
internal sealed class Eingabefehler : IExceptionHandler
{
    private const string Titel = "Eingabe nicht lesbar";

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not BadHttpRequestException e || httpContext.Response.HasStarted)
        {
            return false;
        }
        var antwort = e.InnerException is JsonException { Path: ['$', '.', .. var feld] } j
            ? Results.ValidationProblem(new Dictionary<string, string[]> { [feld] = [Meldung(j)] }, title: Titel, detail: $"{feld}: {Meldung(j)}")
            : Results.Problem(title: Titel, detail: "Die Anfrage ist unvollständig oder hat nicht die erwartete Form.", statusCode: e.StatusCode);
        await antwort.ExecuteAsync(httpContext);
        return true;
    }

    /// <summary>Was erwartet war, steht nur im Text der inneren Ausnahme: „… out of bounds for an Int32“, „… as a number“.</summary>
    private static string Meldung(JsonException e) =>
        (e.InnerException?.Message ?? "") switch
        {
            var m when m.Contains("Int32", StringComparison.Ordinal) || m.Contains("Int64", StringComparison.Ordinal) => "Hier gehört eine ganze Zahl hin.",
            var m when m.Contains("number", StringComparison.Ordinal) || m.Contains("Decimal", StringComparison.Ordinal) => "Hier gehört eine Zahl hin.",
            _ => "Diese Angabe hat nicht die erwartete Form.",
        };
}
