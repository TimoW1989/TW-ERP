using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TwErp.Kernel.Automatik;
using TwErp.Kernel.Persistenz;
using TwErp.Kernel.Tenancy;
using TwErp.Vorgang.Contracts;
using TwErp.Vorgang.Persistenz;

namespace TwErp.Vorgang;

/// <summary>Einstellungen des Fristenwächters (<c>Vorgang:*</c>).</summary>
/// <param name="Aktiv">Hintergrunddienst läuft (<c>Vorgang:Waechter</c>, Standard true; Tests rufen ihn ausdrücklich).</param>
/// <param name="Intervall">Abstand der Fristprüfung (<c>Vorgang:IntervallSekunden</c>, Standard 60).</param>
/// <param name="Abgleich">Abstand des vollständigen Abgleichs aller Automatiken (<c>Vorgang:AbgleichMinuten</c>, Standard 10).</param>
public sealed record WaechterOptionen(bool Aktiv, TimeSpan Intervall, TimeSpan Abgleich)
{
    public static WaechterOptionen Lesen(IConfiguration konfiguration)
    {
        ArgumentNullException.ThrowIfNull(konfiguration);
        return new WaechterOptionen(
            konfiguration.GetValue("Vorgang:Waechter", true),
            TimeSpan.FromSeconds(Math.Max(1, konfiguration.GetValue("Vorgang:IntervallSekunden", 60))),
            TimeSpan.FromMinutes(Math.Max(1, konfiguration.GetValue("Vorgang:AbgleichMinuten", 10))));
    }
}

/// <summary>
/// Gesammelte Anstöße bis zum nächsten Abgleich. Nur im Speicher dieser Host-Instanz: was verloren geht, holt der regelmäßige
/// Durchlauf nach.
/// </summary>
internal sealed class Aufgabenanstoss : IAufgabenanstoss, IAutomatikbeobachter, IDisposable
{
    /// <summary>Darüber lohnt die Auswahl nicht mehr (Import, Zurücksetzen): dann der ganze Bestand der Automatik.</summary>
    internal const int Hoechstens = 500;

    private readonly Lock _sperre = new();
    private readonly SemaphoreSlim _signal = new(0);
    private Dictionary<(string Mandant, string Automatik), HashSet<string>?> _offen = [];

    public void Geschaltet(string mandant, string kennung) => Anstossen(mandant, kennung, null);

    public void Anstossen(string mandant, string automatik, IReadOnlyCollection<string>? schluessel)
    {
        if (schluessel is { Count: 0 })
        {
            return;
        }
        lock (_sperre)
        {
            var leer = _offen.Count == 0;
            if (!_offen.TryGetValue((mandant, automatik), out var bisher))
            {
                _offen[(mandant, automatik)] = schluessel is null || schluessel.Count > Hoechstens ? null : [.. schluessel];
            }
            else if (bisher is not null)
            {
                bisher.UnionWith(schluessel ?? []);
                if (schluessel is null || bisher.Count > Hoechstens)
                {
                    _offen[(mandant, automatik)] = null;
                }
            }
            if (leer)
            {
                _signal.Release();
            }
        }
    }

    /// <summary>true, sobald etwas ansteht; false nach Ablauf der Zeit.</summary>
    internal Task<bool> WartenAsync(TimeSpan hoechstens, CancellationToken ct) => _signal.WaitAsync(hoechstens, ct);

    internal Dictionary<(string Mandant, string Automatik), HashSet<string>?> Nehmen()
    {
        lock (_sperre)
        {
            var offen = _offen;
            _offen = [];
            return offen;
        }
    }

    public void Dispose() => _signal.Dispose();
}

/// <summary>
/// Fristenwächter: gleicht je Mandant die Aufgaben der Automatiken mit dem Stand der Module ab und eskaliert überschrittene Fristen.
/// Eine Sperre in der Datenbank lässt je Mandant nur einen Durchlauf zu, auch wenn mehrere Host-Instanzen laufen; der eindeutige
/// Schlüssel der Aufgabe ist das zweite Netz. Ein Fehler in einer Automatik oder einem Mandanten hält die übrigen nicht auf.
/// </summary>
public sealed partial class Fristenwaechter(IServiceProvider dienste, DatenbankOptionen datenbank, WaechterOptionen optionen, TimeProvider zeit, ILogger<Fristenwaechter> log)
{
    private const string Zweck = "Fristenwächter";

    /// <summary>
    /// Ein Durchlauf über alle Mandanten. Den vollständigen Abgleich macht er nur, wenn der letzte lange genug her ist oder
    /// <paramref name="abgleichen"/> ihn verlangt; die Fristen prüft er immer. Läuft im Mandanten schon einer, überspringt er ihn.
    /// </summary>
    public async Task<Waechterergebnis> LaufAsync(bool abgleichen = false, CancellationToken ct = default)
    {
        var summe = new Waechterergebnis();
        if (!datenbank.IstKonfiguriert)
        {
            return summe;
        }
        IReadOnlyList<Mandant> mandanten;
        await using (var scope = dienste.CreateAsyncScope())
        {
            mandanten = await scope.ServiceProvider.GetRequiredService<IMandantVerzeichnis>().AlleAsync(ct);
        }
        foreach (var m in mandanten.Where(m => !m.Gesperrt))
        {
            try
            {
                summe += await UnterSperreAsync(m.Nummer, TimeSpan.Zero, (db, sp) => MandantAsync(db, sp, m.Nummer, abgleichen, ct), ct) ?? new Waechterergebnis();
            }
#pragma warning disable CA1031 // Ein Mandant darf die übrigen nicht aufhalten; der nächste Durchlauf versucht es erneut.
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
#pragma warning restore CA1031
            {
                Gescheitert(log, m.Nummer, "Durchlauf", ex.GetType().Name, ex.Message);
                summe += new Waechterergebnis(Fehler: 1);
            }
        }
        return summe;
    }

    /// <summary>
    /// Gezielter Abgleich einer Automatik nach einer Änderung; null, wenn der Mandant so lange belegt blieb, dass der Aufrufer es später
    /// noch einmal versuchen soll.
    /// </summary>
    public Task<Waechterergebnis?> AbgleichenAsync(string mandant, string automatik, IReadOnlyCollection<string>? schluessel, CancellationToken ct = default) =>
        UnterSperreAsync(mandant, TimeSpan.FromSeconds(10), (_, _) => QuelleAsync(mandant, automatik, schluessel, ct), ct);

    private async Task<Waechterergebnis> MandantAsync(VorgangDbContext db, IServiceProvider sp, string mandant, bool abgleichen, CancellationToken ct)
    {
        var jetzt = zeit.GetUtcNow();
        var lauf = await db.Waechterlaeufe.FirstOrDefaultAsync(ct);
        if (lauf is null)
        {
            lauf = new WaechterlaufEintrag { MandantNummer = mandant };
            db.Waechterlaeufe.Add(lauf);
        }
        lauf.LetzterLauf = jetzt;
        var summe = new Waechterergebnis();
        if (abgleichen || lauf.LetzterAbgleich is not { } zuletzt || jetzt - zuletzt >= optionen.Abgleich || jetzt < zuletzt)
        {
            var fehler = new List<string>();
            foreach (var automatik in sp.GetServices<IAufgabenquelle>().Select(q => q.Automatik).Distinct().ToList())
            {
                try
                {
                    summe += await QuelleAsync(mandant, automatik, null, ct);
                }
#pragma warning disable CA1031 // Eine Automatik darf die übrigen und die Fristen nicht aufhalten; der Fehler steht am Lauf und im Log.
                catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
#pragma warning restore CA1031
                {
                    Gescheitert(log, mandant, automatik, ex.GetType().Name, ex.Message);
                    fehler.Add($"{automatik} ({ex.GetType().Name})");
                }
            }
            try
            {
                await using var eigener = Systemkontext.Beginnen(dienste, mandant, Zweck);
                summe += new Waechterergebnis(Erledigt: await eigener.ServiceProvider.GetRequiredService<Rueckfragendienst>().HinfaelligeAsync(ct));
            }
#pragma warning disable CA1031 // Wie bei einer Automatik: Der Fehler steht am Lauf und im Log, die Fristen laufen weiter.
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
#pragma warning restore CA1031
            {
                Gescheitert(log, mandant, "Rückfragen", ex.GetType().Name, ex.Message);
                fehler.Add($"Rückfragen ({ex.GetType().Name})");
            }
            lauf.LetzterAbgleich = jetzt;
            var text = string.Join(", ", fehler);
            lauf.Fehler = text.Length == 0 ? null : text.Length > 500 ? text[..500] : text;
            summe += new Waechterergebnis(Fehler: fehler.Count);
        }
        await db.SaveChangesAsync(ct);
        return summe + new Waechterergebnis(Eskaliert: await sp.GetRequiredService<Aufgabendienst>().EskalierenAsync(ct));
    }

    /// <summary>Alle Quellen einer Automatik, jede in ihrem eigenen Systemkontext: am Protokoll steht, welche Automatik gehandelt hat.</summary>
    private async Task<Waechterergebnis> QuelleAsync(string mandant, string automatik, IReadOnlyCollection<string>? schluessel, CancellationToken ct)
    {
        await using var scope = Systemkontext.AlsAutomatik(dienste, mandant, automatik);
        var sp = scope.ServiceProvider;
        var summe = new Waechterergebnis();
        var quellen = sp.GetServices<IAufgabenquelle>().Where(q => q.Automatik == automatik).ToList();
        if (quellen.Count == 0)
        {
            return summe;
        }
        var aktiv = await sp.GetRequiredService<IAutomatiken>().IstAktivAsync(automatik, ct);
        foreach (var quelle in quellen)
        {
            summe += await sp.GetRequiredService<Aufgabendienst>().AbgleichenAsync(quelle, schluessel, aktiv, ct);
        }
        return summe;
    }

    /// <summary>
    /// Arbeit unter der Sperre des Mandanten. Sie hängt an der Transaktion und fällt auch dann weg, wenn der Host mitten im Lauf stirbt.
    /// Nur versuchen, nicht in der Datenbank warten: Wartende hielten sonst Verbindungen fest.
    /// </summary>
    private async Task<Waechterergebnis?> UnterSperreAsync(string mandant, TimeSpan geduld, Func<VorgangDbContext, IServiceProvider, Task<Waechterergebnis>> arbeit, CancellationToken ct)
    {
        var uhr = Stopwatch.StartNew();
        while (true)
        {
            await using (var scope = Systemkontext.Beginnen(dienste, mandant, Zweck))
            {
                var db = scope.ServiceProvider.GetRequiredService<VorgangDbContext>();
                await using var transaktion = await db.Database.BeginTransactionAsync(ct);
                var schluessel = $"{db.Schema}|waechter|{mandant}";
                if (await db.Database.SqlQuery<bool>($"SELECT pg_try_advisory_xact_lock(hashtextextended({schluessel}, 0)) AS \"Value\"").SingleAsync(ct))
                {
                    var ergebnis = await arbeit(db, scope.ServiceProvider);
                    await transaktion.CommitAsync(ct);
                    return ergebnis;
                }
            }
            if (uhr.Elapsed >= geduld)
            {
                return null;
            }
            await Task.Delay(Random.Shared.Next(20, 80), ct);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Fristenwächter, Mandant {Mandant}, {Was}: {Fehler}: {Meldung}")]
    private static partial void Gescheitert(ILogger log, string mandant, string was, string fehler, string meldung);
}

/// <summary>Hintergrunddienst des Hosts: regelmäßige Durchläufe und gezielte Abgleiche, sobald ein Modul etwas geändert hat.</summary>
internal sealed partial class Waechterdienst(Fristenwaechter waechter, Aufgabenanstoss anstoss, WaechterOptionen optionen, DatenbankOptionen datenbank, ILogger<Waechterdienst> log) : BackgroundService
{
    /// <summary>
    /// Kurz sammeln: Mehrere Änderungen in Folge ergeben einen Abgleich, und eine Änderung, die noch in einer offenen Transaktion steckt,
    /// ist danach gespeichert.
    /// </summary>
    private static readonly TimeSpan Sammeln = TimeSpan.FromMilliseconds(400);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!optionen.Aktiv || !datenbank.IstKonfiguriert)
        {
            return;
        }
        var naechster = Stopwatch.StartNew();
        var faellig = TimeSpan.Zero;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var rest = faellig - naechster.Elapsed;
                if (await anstoss.WartenAsync(rest > TimeSpan.Zero ? rest : TimeSpan.Zero, stoppingToken))
                {
                    await Task.Delay(Sammeln, stoppingToken);
                    foreach (var ((mandant, automatik), schluessel) in anstoss.Nehmen())
                    {
                        await GezieltAsync(mandant, automatik, schluessel, stoppingToken);
                    }
                }
                if (naechster.Elapsed >= faellig)
                {
                    await waechter.LaufAsync(ct: stoppingToken);
                    naechster.Restart();
                    faellig = optionen.Intervall;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // Der Dienst läuft weiter; die Ursache steht im Log, der nächste Durchlauf versucht es erneut.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                Gescheitert(log, ex.GetType().Name, ex.Message);
                naechster.Restart();
                faellig = optionen.Intervall;
            }
        }
    }

    private async Task GezieltAsync(string mandant, string automatik, HashSet<string>? schluessel, CancellationToken ct)
    {
        try
        {
            if (await waechter.AbgleichenAsync(mandant, automatik, schluessel, ct) is null)
            {
                anstoss.Anstossen(mandant, automatik, schluessel);
            }
        }
#pragma warning disable CA1031 // Ein gescheiterter Anstoß hält die übrigen nicht auf; der regelmäßige Abgleich holt ihn nach.
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
#pragma warning restore CA1031
        {
            Gescheitert(log, ex.GetType().Name, ex.Message);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Fristenwächter: {Fehler}: {Meldung}")]
    private static partial void Gescheitert(ILogger log, string fehler, string meldung);
}
