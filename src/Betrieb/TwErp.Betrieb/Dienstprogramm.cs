using System.Runtime.Versioning;
using System.ServiceProcess;
using TwErp.Betrieb.Plattform;

namespace TwErp.Betrieb;

/// <summary>Einstieg des Betriebsdienstes (<c>twerp-betrieb dienst</c>), gestartet nur von der Windows-Dienststeuerung.</summary>
internal static class Dienstprogramm
{
    private const long MaxLog = 2 << 20;

    private static readonly Lock Logsperre = new();

    /// <summary>Kalender-Version dieses Programms, gleich der des Hosts im selben Release.</summary>
    public static string Version { get; } = typeof(Dienstprogramm).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    public static int Starten(Layout layout)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw LinuxRechte.NichtUnterstuetzt();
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

    [SupportedOSPlatform("windows")]
    private sealed class Diensthuelle : ServiceBase
    {
        private static readonly TimeSpan Takt = TimeSpan.FromSeconds(2);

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

        protected override void OnStart(string[] args) => _arbeit = Task.Run(ArbeitenAsync);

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

        private async Task ArbeitenAsync()
        {
            void Melde(string zeile) => Protokollieren(_layout, zeile);
            var ct = _ende.Token;
            try
            {
                var konfig = Dienstkonfiguration.Laden(_layout.BetriebKonfig);
                using var gesundheit = new HttpGesundheit();
                using var quelle = new HttpsQuelle(konfig.Repository);
                var werkzeuge = Werkzeugkasten.Erzeugen(new Prozess(), konfig.PgBin ?? Postgres.StandardBin, quelle, gesundheit);
                var dienst = new Betriebsdienst(_layout, werkzeuge, konfig, quelle, new WindowsAuftragsablage(), Version, Melde);
                Melde($"Betriebsdienst {Version} gestartet.");
                using var puls = new Timer(_ => dienst.LebenszeichenSchreiben(), null, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10));
                while (!ct.IsCancellationRequested)
                {
                    if (await dienst.TaktAsync(ct))
                    {
                        // Ohne „beendet“ zu melden: Windows startet den Dienst nach seiner Neustartregel – mit der neuen Kopie.
                        Environment.Exit(ExitNeustart);
                    }
                    await Task.Delay(Takt, ct);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                Melde("Betriebsdienst beendet.");
            }
#pragma warning disable CA1031 // Letzte Stelle: Ursache festhalten, dann startet Windows den Dienst neu.
            catch (Exception e)
#pragma warning restore CA1031
            {
                Melde($"Betriebsdienst abgebrochen: {e.GetType().Name}: {e.Message}");
                Environment.Exit(1);
            }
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
