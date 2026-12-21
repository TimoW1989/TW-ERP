using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TwErp.Kernel.Ereignisse;
using TwErp.Kernel.Modules;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;

namespace TwErp.Kernel.Data.Ereignisse;

/// <summary>Einstellungen des Zustellers (<c>Ereignisse:*</c>).</summary>
/// <param name="Aktiv">Hintergrunddienst läuft (<c>Ereignisse:Zusteller</c>, Standard true; Tests stellen ausdrücklich zu).</param>
/// <param name="Intervall">Abstand der Durchläufe (<c>Ereignisse:IntervallMillisekunden</c>, Standard 2000).</param>
/// <param name="MaxVersuche">Danach Totliste (<c>Ereignisse:MaxVersuche</c>, Standard 10).</param>
public sealed record EreignisOptionen(bool Aktiv, TimeSpan Intervall, int MaxVersuche)
{
    public static EreignisOptionen Lesen(IConfiguration konfiguration)
    {
        ArgumentNullException.ThrowIfNull(konfiguration);
        return new EreignisOptionen(
            konfiguration.GetValue("Ereignisse:Zusteller", true),
            TimeSpan.FromMilliseconds(Math.Max(100, konfiguration.GetValue("Ereignisse:IntervallMillisekunden", 2000))),
            Math.Max(1, konfiguration.GetValue("Ereignisse:MaxVersuche", 10)));
    }
}

/// <summary>
/// Stellt Ereignisse aus den Ausgangsbüchern aller Schemas zu (Zielmodell „Ereignisse“): je Zeile alle registrierten
/// <see cref="IEreignisbehandler{T}"/>, jeder in einem eigenen Systemkontext des Mandanten aus der Zeile. Ein Fehler
/// lässt die Zeile offen (Wiederholung mit wachsendem Abstand, danach Totliste); Behandler, die schon erfolgreich waren,
/// sehen das Ereignis erneut und überspringen es über ihr Eingangsbuch.
/// </summary>
public sealed partial class Ereigniszusteller(
    IServiceProvider dienste,
    ModuleCatalog katalog,
    DatenbankOptionen datenbank,
    EreignisOptionen optionen,
    ILogger<Ereigniszusteller> log,
    TimeProvider? zeit = null)
{
    private static readonly MethodInfo Aufruf = typeof(Ereigniszusteller).GetMethod(nameof(RufeAsync), BindingFlags.NonPublic | BindingFlags.Static)!;

    private readonly TimeProvider _zeit = zeit ?? TimeProvider.System;

    /// <summary>Ein Durchlauf über alle Schemas; Ergebnis: zugestellte und fehlgeschlagene Zeilen.</summary>
    public async Task<(int Zugestellt, int Fehlgeschlagen)> ZustellenAsync(CancellationToken ct = default)
    {
        if (!datenbank.IstKonfiguriert)
        {
            return (0, 0);
        }
        var (gut, schlecht) = (0, 0);
        await using var scope = dienste.CreateAsyncScope();
        foreach (var buch in scope.ServiceProvider.GetServices<IAusgangsbuch>())
        {
            var jetzt = _zeit.GetUtcNow();
            var (g, s) = await buch.BearbeitenAsync(jetzt, 100, optionen.MaxVersuche, e => EinzelnAsync(buch.Schema, e, ct), ct);
            gut += g;
            schlecht += s;
            await buch.AufraeumenAsync(jetzt.AddDays(-7), jetzt.AddDays(-30), ct);
        }
        return (gut, schlecht);
    }

    private async Task<string?> EinzelnAsync(string schema, Ausgangsereignis zeile, CancellationToken ct)
    {
        try
        {
            if (!katalog.Ereignisarten.TryGetValue(zeile.Art, out var typ))
            {
                throw new InvalidOperationException($"Ereignisart {zeile.Art} ist keinem installierten Modul bekannt.");
            }
            var ereignis = JsonSerializer.Deserialize(zeile.Daten, typ, Ereignisjson.Optionen)
                ?? throw new InvalidOperationException($"Ereignis {zeile.Id} ohne Daten.");
            var kontext = new Ereigniskontext(zeile.Id, zeile.Art, zeile.Version, zeile.MandantNummer, zeile.Zeit, zeile.Ausloeser, zeile.Versuche + 1);
            var schnittstelle = typeof(IEreignisbehandler<>).MakeGenericType(typ);
            var zweck = $"Ereignis {zeile.Art}";

            int anzahl;
            await using (var probe = Systemkontext.Beginnen(dienste, zeile.MandantNummer, zweck))
            {
                anzahl = probe.ServiceProvider.GetServices(schnittstelle).Count();
            }
            for (var i = 0; i < anzahl; i++)
            {
                // Je Behandler ein eigener Scope: eigener DbContext, eigene Transaktion, Mandant aus dem Ereignis.
                await using var scope = Systemkontext.Beginnen(dienste, zeile.MandantNummer, zweck);
                var behandler = scope.ServiceProvider.GetServices(schnittstelle).ElementAt(i)!;
                await (Task)Aufruf.MakeGenericMethod(typ).Invoke(null, [behandler, ereignis, kontext, ct])!;
            }
            Zugestellt(log, zeile.Art, zeile.Id, schema, anzahl);
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            var ursache = ex is TargetInvocationException { InnerException: { } innen } ? innen : ex;
            Fehlgeschlagen(log, zeile.Art, zeile.Id, schema, zeile.Versuche + 1, ursache.GetType().Name);
            return $"{ursache.GetType().Name}: {ursache.Message}";
        }
    }

    private static Task RufeAsync<T>(object behandler, object ereignis, Ereigniskontext kontext, CancellationToken ct)
        where T : IEreignis =>
        ((IEreignisbehandler<T>)behandler).BehandelnAsync((T)ereignis, kontext, ct);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Ereignis {Art} {Id} aus {Schema} an {Anzahl} Behandler zugestellt.")]
    private static partial void Zugestellt(ILogger log, string art, Guid id, string schema, int anzahl);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ereignis {Art} {Id} aus {Schema}: Versuch {Versuch} fehlgeschlagen ({Fehler}).")]
    private static partial void Fehlgeschlagen(ILogger log, string art, Guid id, string schema, int versuch, string fehler);
}

/// <summary>Hintergrunddienst des Hosts: ruft den Zusteller im Abstand von <see cref="EreignisOptionen.Intervall"/> auf.</summary>
internal sealed partial class Zustellerdienst(Ereigniszusteller zusteller, EreignisOptionen optionen, DatenbankOptionen datenbank, ILogger<Zustellerdienst> log)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!optionen.Aktiv || !datenbank.IstKonfiguriert)
        {
            return;
        }
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await zusteller.ZustellenAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // Der Dienst läuft weiter; die Ursache steht im Log, der nächste Durchlauf versucht es erneut.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                Durchlauf(log, ex.GetType().Name, ex.Message);
            }
            try
            {
                await Task.Delay(optionen.Intervall, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Ereigniszusteller: Durchlauf fehlgeschlagen ({Fehler}: {Meldung}).")]
    private static partial void Durchlauf(ILogger log, string fehler, string meldung);
}

/// <summary>Registrierung von Ausgangsbuch-Zustellung und Hintergrunddienst.</summary>
public static class EreignisDienste
{
    /// <summary>Zusteller samt Hintergrunddienst; die Ausgangsbücher registriert <c>AddModulDbContext</c> je Schema.</summary>
    public static IServiceCollection AddEreigniszustellung(this IServiceCollection services)
    {
        services.AddSingleton(sp => EreignisOptionen.Lesen(sp.GetRequiredService<IConfiguration>()));
        services.AddSingleton<Ereigniszusteller>();
        services.AddHostedService<Zustellerdienst>();
        return services;
    }
}
