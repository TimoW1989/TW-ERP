using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.ServiceProcess;
using TwErp.Betrieb.Plattform;

namespace TwErp.Betrieb;

/// <summary>Einstieg des Betriebsdienstes (<c>twerp-betrieb dienst</c>), gestartet nur von der Dienststeuerung (Windows) bzw. systemd (Linux).</summary>
internal static class Dienstprogramm
{
    private const long MaxLog = 2 << 20;

    private static readonly Lock Logsperre = new();

    /// <summary>Kalender-Version dieses Programms, gleich der des Hosts im selben Release.</summary>
    public static string Version { get; } = typeof(Dienstprogramm).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    public static int Starten(Layout layout)
    {
        if (OperatingSystem.IsLinux())
        {
            return UnterSystemd(layout);
        }
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException();
        }
        if (Environment.UserInteractive)
        {
            throw new BetriebsException($"„dienst“ startet nur die Windows-Dienststeuerung (Dienst {Layout.Betriebsdienst}). Einrichten: twerp-betrieb einrichten --umgebung prod", 2);
        }
        using var huelle = new Diensthuelle(layout);
        ServiceBase.Run(huelle);
        return huelle.ExitCode;
    }

    /// <summary>Protokoll des Dienstes; bei 2 MB beginnt ein neues, das vorige bleibt.</summary>
    internal static void Protokollieren(Layout layout, string zeile)
    {
        lock (Logsperre)
        {
            try
            {
                var datei = new FileInfo(layout.BetriebLog);
                if (datei.Exists && datei.Length > MaxLog)
                {
                    datei.MoveTo(layout.BetriebLog + ".alt", overwrite: true);
                }
                File.AppendAllText(layout.BetriebLog, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {zeile}{Environment.NewLine}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Ohne Protokoll weiterarbeiten: ein laufendes Update ist wichtiger.
            }
        }
    }

    /// <summary>systemd beendet mit SIGTERM: Ein laufendes Update bricht ab, der Startwächter räumt beim nächsten Start auf.</summary>
    [SupportedOSPlatform("linux")]
    private static int UnterSystemd(Layout layout)
    {
        if (Environment.GetEnvironmentVariable("INVOCATION_ID") is null)
        {
            throw new BetriebsException($"„dienst“ startet nur das System (Dienst {Layout.Betriebsdienst}). Einrichten: twerp-betrieb einrichten --umgebung prod", 2);
        }
        using var ende = new CancellationTokenSource();
        using var signal = PosixSignalRegistration.Create(PosixSignal.SIGTERM, s =>
        {
            s.Cancel = true;
            ende.Cancel();
        });
        ArbeitenAsync(layout, new LinuxAuftragsablage(), ende.Token).GetAwaiter().GetResult();
        return 0;
    }

    private static async Task ArbeitenAsync(Layout layout, IAuftragsablage ablage, CancellationToken ct)
    {
        void Melde(string zeile) => Protokollieren(layout, zeile);
        try
        {
            var konfig = Dienstkonfiguration.Laden(layout.BetriebKonfig);
            using var gesundheit = new HttpGesundheit();
            using var quelle = new HttpsQuelle(konfig.Repository);
            var werkzeuge = Werkzeugkasten.Erzeugen(new Prozess(), konfig.PgBin ?? Postgres.StandardBin, quelle, gesundheit);
            var dienst = new Betriebsdienst(layout, werkzeuge, konfig, quelle, ablage, Version, Melde);
            Melde($"Betriebsdienst {Version} gestartet.");
            using var puls = new Timer(_ => dienst.LebenszeichenSchreiben(), null, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10));
            while (!ct.IsCancellationRequested)
            {
                if (await dienst.TaktAsync(ct))
                {
                    // Ohne „beendet“ zu melden: das System startet den Dienst nach seiner Neustartregel – mit der neuen Kopie.
                    Environment.Exit(ExitNeustart);
                }
                await Task.Delay(Takt, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            Melde("Betriebsdienst beendet.");
        }
#pragma warning disable CA1031 // Letzte Stelle: Ursache festhalten, dann startet das System den Dienst neu.
        catch (Exception e)
#pragma warning restore CA1031
        {
            Melde($"Betriebsdienst abgebrochen: {e.GetType().Name}: {e.Message}");
            Environment.Exit(1);
        }
    }

    private static readonly TimeSpan Takt = TimeSpan.FromSeconds(2);

    [SupportedOSPlatform("windows")]
    private sealed class Diensthuelle : ServiceBase
    {
        private readonly Layout _layout;
        private readonly CancellationTokenSource _ende = new();
        private Task _arbeit = Task.CompletedTask;

        public Diensthuelle(Layout layout)
        {
            _layout = layout;
            ServiceName = Layout.Betriebsdienst;
            CanShutdown = true;
            AutoLog = false;
        }

        protected override void OnStart(string[] args) => _arbeit = Task.Run(() => ArbeitenAsync(_layout, new WindowsAuftragsablage(), _ende.Token));

        protected override void OnStop() => Beenden();

        protected override void OnShutdown() => Beenden();

        /// <summary>
        /// Ein laufendes Update wird abgebrochen (samt gestarteter Programme); die Lauf-Marke bleibt, der Startwächter stellt beim
        /// nächsten Start den alten Stand her.
        /// </summary>
        private void Beenden()
        {
            RequestAdditionalTime(30_000);
            _ende.Cancel();
            _arbeit.Wait(TimeSpan.FromSeconds(25));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _ende.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    private const int ExitNeustart = 3;
}
