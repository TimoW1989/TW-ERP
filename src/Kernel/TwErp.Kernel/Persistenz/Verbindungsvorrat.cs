using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace TwErp.Kernel.Persistenz;

/// <summary>
/// Kennzeichen eines Endpunkts, der in seiner Transaktion eine zweite Datenbankverbindung braucht (Nummernkreis, Auskunft eines anderen
/// Moduls). Ein Test meldet jeden Endpunkt, der das ohne Kennzeichen tut.
/// </summary>
/// <param name="EigeneGrenze">Der Dienst dahinter begrenzt selbst (Dateiempfang, Vorartikel), der Endpunkt belegt keinen Platz.</param>
public sealed record ZweiVerbindungenMetadata(bool EigeneGrenze);

/// <summary>Kein Platz im <see cref="Verbindungsvorrat"/>; der Host antwortet 503.</summary>
public sealed class KeineVerbindungFreiException() : Exception("Innerhalb der Wartezeit wurde kein Platz für eine zweite Datenbankverbindung frei.");

/// <summary>
/// Hält für die zweite Verbindung immer genug frei: Belegten gleichzeitig so viele dieser Anfragen den Pool, wie er fasst, wartete jede auf
/// die zweite Verbindung und keine gäbe ihre erste her. Höchstens ein Drittel des Pools steht ihnen gleichzeitig offen, der Rest wartet kurz.
/// </summary>
public sealed class Verbindungsvorrat(int poolgrenze) : IDisposable
{
    public static readonly TimeSpan Wartezeit = TimeSpan.FromSeconds(10);

    private readonly SemaphoreSlim _plaetze = new(Plaetze(poolgrenze));

    public static int Plaetze(int poolgrenze) => Math.Max(1, poolgrenze / 3);

    /// <summary>
    /// Vor dem Beginn der Transaktion belegen, danach freigeben. Dienste hinter einem Vertrag belegen selbst: Ihr Aufrufer weiß nichts von
    /// der zweiten Verbindung. Wird in der Wartezeit nichts frei: <see cref="KeineVerbindungFreiException"/> (503).
    /// </summary>
    public async Task<IDisposable> BelegenAsync(CancellationToken ct) =>
        await _plaetze.WaitAsync(Wartezeit, ct) ? new Platz(_plaetze) : throw new KeineVerbindungFreiException();

    public void Dispose() => _plaetze.Dispose();

    private sealed class Platz(SemaphoreSlim plaetze) : IDisposable
    {
        private int _frei;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _frei, 1) == 0)
            {
                plaetze.Release();
            }
        }
    }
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
            using var platz = await http.RequestServices.GetRequiredService<Verbindungsvorrat>().BelegenAsync(http.RequestAborted);
            return await next(context);
        });
    }
}
