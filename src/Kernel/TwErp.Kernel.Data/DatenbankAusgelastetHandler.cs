using System.Net.Sockets;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Npgsql;
using TwErp.Kernel.Persistenz;

namespace TwErp.Kernel.Data;

/// <summary>
/// Keine Datenbankverbindung bekommen (Pool leer, Server lehnt ab oder startet gerade): 503 in Klartext statt eines technischen Fehlers.
/// Nur Fehler beim Verbinden; bricht eine laufende Abfrage ab, ist offen, ob gesichert wurde, das bleibt ein Fehler.
/// </summary>
internal sealed partial class DatenbankAusgelastetHandler(ILogger<DatenbankAusgelastetHandler> log) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (Grund(exception) is not { } grund || httpContext.Response.HasStarted)
        {
            return false;
        }
        KeineVerbindung(log, grund, httpContext.Request.Method, httpContext.Request.Path);
        await Verbindungsgrenze.Ausgelastet(httpContext).ExecuteAsync(httpContext);
        return true;
    }

    /// <summary>Grund ohne Verbindungsdaten; null, wenn es kein Fehler beim Verbinden ist.</summary>
    internal static string? Grund(Exception? fehler)
    {
        for (var e = fehler; e is not null; e = e.InnerException)
        {
            switch (e)
            {
                case KeineVerbindungFreiException:
                    return "Vorrat belegt";
                case PostgresException { SqlState: PostgresErrorCodes.TooManyConnections or PostgresErrorCodes.CannotConnectNow } p:
                    return p.SqlState;
                case NpgsqlException { InnerException: TimeoutException } n when n.Message.Contains("connection pool", StringComparison.OrdinalIgnoreCase):
                    return "Pool ausgeschöpft";
                case NpgsqlException { InnerException: SocketException { SocketErrorCode: SocketError.ConnectionRefused } }:
                    return "Server nicht erreichbar";
            }
        }
        return null;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Keine Datenbankverbindung ({Grund}) für {Methode} {Pfad}")]
    private static partial void KeineVerbindung(ILogger log, string grund, string methode, string pfad);
}
