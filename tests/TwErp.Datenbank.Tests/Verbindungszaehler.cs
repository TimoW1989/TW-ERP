using System.Collections.Concurrent;
using System.Data.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using TwErp.Kernel.Persistenz;

namespace TwErp.Datenbank.Tests;

/// <summary>
/// Zählt in allen Datenbanktests die gleichzeitig offenen Verbindungen je Anfrage: mehr als zwei sind nie erlaubt, zwei nur an
/// Endpunkten mit <c>.ZweiVerbindungen()</c>. Sonst scheitert die Anfrage mit 500 und dem Endpunkt im Protokoll.
/// </summary>
internal sealed class Verbindungszaehler(IHttpContextAccessor http) : DbConnectionInterceptor
{
    private sealed class Stand
    {
        public int Offen;
    }

    private readonly ConcurrentDictionary<DbConnection, Stand> _offen = new();

    private void Oeffnen(DbConnection verbindung)
    {
        if (http.HttpContext is not { } anfrage)
        {
            return;
        }
        Stand stand;
        lock (anfrage.Items)
        {
            stand = anfrage.Items[nameof(Verbindungszaehler)] as Stand ?? new Stand();
            anfrage.Items[nameof(Verbindungszaehler)] = stand;
        }
        var offen = Interlocked.Increment(ref stand.Offen);
        var erlaubt = anfrage.GetEndpoint()?.Metadata.GetMetadata<ZweiVerbindungenMetadata>() is null ? 1 : 2;
        if (offen > erlaubt)
        {
            Interlocked.Decrement(ref stand.Offen);
            throw new InvalidOperationException(
                $"{anfrage.Request.Method} {(anfrage.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText} öffnet eine {offen}. Verbindung, während die vorige noch belegt ist: "
                + "vor der Transaktion lesen oder den Endpunkt mit .ZweiVerbindungen() kennzeichnen (docs/ENTWICKLUNG.md, „Datenbankverbindungen“).");
        }
        _offen[verbindung] = stand;
    }

    private void Schliessen(DbConnection verbindung)
    {
        if (_offen.TryRemove(verbindung, out var stand))
        {
            Interlocked.Decrement(ref stand.Offen);
        }
    }

    public override InterceptionResult ConnectionOpening(DbConnection connection, ConnectionEventData eventData, InterceptionResult result)
    {
        Oeffnen(connection);
        return result;
    }

    public override ValueTask<InterceptionResult> ConnectionOpeningAsync(DbConnection connection, ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
        Oeffnen(connection);
        return new(result);
    }

    public override void ConnectionClosed(DbConnection connection, ConnectionEndEventData eventData) => Schliessen(connection);

    public override Task ConnectionClosedAsync(DbConnection connection, ConnectionEndEventData eventData)
    {
        Schliessen(connection);
        return Task.CompletedTask;
    }

    public override void ConnectionFailed(DbConnection connection, ConnectionErrorEventData eventData) => Schliessen(connection);

    public override Task ConnectionFailedAsync(DbConnection connection, ConnectionErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Schliessen(connection);
        return Task.CompletedTask;
    }

    /// <summary>Hängt den Zähler und den <see cref="Abfragemesser"/> an jeden DbContext, den der Host angemeldet hat.</summary>
    public static void Einbauen(IServiceCollection dienste)
    {
        dienste.AddSingleton<Verbindungszaehler>();
        dienste.AddSingleton<Abfragemesser>();
        foreach (var kontext in dienste.Select(d => d.ServiceType).Where(t => typeof(DbContext).IsAssignableFrom(t) && !t.IsAbstract).Distinct().ToList())
        {
            typeof(Verbindungszaehler).GetMethod(nameof(Anhaengen))!.MakeGenericMethod(kontext).Invoke(null, [dienste]);
        }
    }

    public static void Anhaengen<TContext>(IServiceCollection dienste)
        where TContext : DbContext =>
        dienste.ConfigureDbContext<TContext>((sp, o) => o.AddInterceptors(sp.GetRequiredService<Verbindungszaehler>(), sp.GetRequiredService<Abfragemesser>(), Uebersetzungszaehler.Einziger));
}
