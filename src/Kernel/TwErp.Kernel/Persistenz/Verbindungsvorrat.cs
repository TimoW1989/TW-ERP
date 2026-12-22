using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace TwErp.Kernel.Persistenz;

/// <summary>
/// Kennzeichen eines Endpunkts, der in seiner Transaktion eine zweite Datenbankverbindung braucht (Nummernkreis, Auskunft eines anderen
/// Moduls). Ein Test meldet jeden Endpunkt, der das ohne Kennzeichen tut.
/// </summary>
/// <param name="EigeneGrenze">Der Endpunkt begrenzt sich selbst (Dateiempfang) und zählt nicht zum gemeinsamen Vorrat.</param>
public sealed record ZweiVerbindungenMetadata(bool EigeneGrenze);

/// <summary>
/// Hält für die zweite Verbindung immer genug frei: Belegten gleichzeitig so viele dieser Anfragen den Pool, wie er fasst, wartete jede auf
/// die zweite Verbindung und keine gäbe ihre erste her. Höchstens ein Drittel des Pools steht ihnen gleichzeitig offen, der Rest wartet kurz.
/// </summary>
public sealed class Verbindungsvorrat(int poolgrenze) : IDisposable
{
    public static readonly TimeSpan Wartezeit = TimeSpan.FromSeconds(10);

    private readonly SemaphoreSlim _plaetze = new(Plaetze(poolgrenze));

    public static int Plaetze(int poolgrenze) => Math.Max(1, poolgrenze / 3);

    public Task<bool> BelegenAsync(CancellationToken ct) => _plaetze.WaitAsync(Wartezeit, ct);

    public void Freigeben() => _plaetze.Release();

    public void Dispose() => _plaetze.Dispose();
}

public static class Verbindungsgrenze
{
    /// <summary>Antwort, wenn keine Verbindung frei wurde: 503 in Klartext mit <c>Retry-After</c>; lesende Anfragen wiederholt die Oberfläche selbst.</summary>
    public static IResult Ausgelastet(HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(http);
        http.Response.Headers.RetryAfter = "1";
        return Results.Problem(
            title: "Server ausgelastet",
            detail: "Der Server ist gerade ausgelastet. Bitte in ein paar Sekunden noch einmal versuchen.",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }

    /// <summary>Kennzeichnet einen Endpunkt, der in seiner Transaktion eine zweite Verbindung braucht, und begrenzt ihn.</summary>
    public static RouteHandlerBuilder ZweiVerbindungen(this RouteHandlerBuilder builder, bool eigeneGrenze = false)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.WithMetadata(new ZweiVerbindungenMetadata(eigeneGrenze));
        return eigeneGrenze ? builder : builder.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            var vorrat = http.RequestServices.GetRequiredService<Verbindungsvorrat>();
            if (!await vorrat.BelegenAsync(http.RequestAborted))
            {
                return Ausgelastet(http);
            }
            try
            {
                return await next(context);
            }
            finally
            {
                vorrat.Freigeben();
            }
        });
    }
}
