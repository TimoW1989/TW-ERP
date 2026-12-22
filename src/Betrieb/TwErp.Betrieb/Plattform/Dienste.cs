using System.Runtime.Versioning;
using System.ServiceProcess;

namespace TwErp.Betrieb.Plattform;

/// <summary>Windows-Dienste: Anlegen mit sc.exe (virtuelles Konto, verzögerter Autostart, Neustart bei Fehler), sonst ServiceController.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsDienste(IProzess prozess) : IDienste
{
    private static readonly TimeSpan Wartezeit = TimeSpan.FromSeconds(60);

    private static string Sc => Path.Combine(Environment.SystemDirectory, "sc.exe");

    public Task<bool> ExistiertAsync(string name, CancellationToken ct = default) =>
        Task.FromResult(ServiceController.GetServices().Any(d => string.Equals(d.ServiceName, name, StringComparison.OrdinalIgnoreCase)));

    public async Task AnlegenAsync(DienstDefinition dienst, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dienst);
        (await prozess.AusfuehrenAsync(Sc, ScArgumente.Anlegen(dienst), ct: ct)).Pruefen("sc create " + dienst.Name);
        // Quelle für die Ereignisanzeige: der Dienst selbst darf sie nicht anlegen.
        if (!System.Diagnostics.EventLog.SourceExists(dienst.Name))
        {
            System.Diagnostics.EventLog.CreateEventSource(dienst.Name, "Application");
        }
        (await prozess.AusfuehrenAsync(Sc, ["description", dienst.Name, "TW-ERP, Konfiguration: " + dienst.Argumente], ct: ct)).Pruefen("sc description");
        // Nach Absturz neu starten, Zähler täglich zurücksetzen.
        (await prozess.AusfuehrenAsync(Sc, ["failure", dienst.Name, "reset=", "86400", "actions=", $"restart/{dienst.NeustartNachMs}/restart/{dienst.NeustartNachMs}/restart/60000"], ct: ct)).Pruefen("sc failure");
    }

    public async Task StartenAsync(string name, CancellationToken ct = default)
    {
        using var dienst = new ServiceController(name);
        if (dienst.Status is not (ServiceControllerStatus.Running or ServiceControllerStatus.StartPending))
        {
            dienst.Start();
        }
        await Task.Run(() => dienst.WaitForStatus(ServiceControllerStatus.Running, Wartezeit), ct);
    }

    public async Task StoppenAsync(string name, CancellationToken ct = default)
    {
        using var dienst = new ServiceController(name);
        if (dienst.Status is not (ServiceControllerStatus.Stopped or ServiceControllerStatus.StopPending))
        {
            dienst.Stop();
        }
        await Task.Run(() => dienst.WaitForStatus(ServiceControllerStatus.Stopped, Wartezeit), ct);
    }

    public async Task<string> ZustandAsync(string name, CancellationToken ct = default)
    {
        if (!await ExistiertAsync(name, ct))
        {
            return "fehlt";
        }
        using var dienst = new ServiceController(name);
        return dienst.Status switch
        {
            ServiceControllerStatus.Running => "läuft",
            ServiceControllerStatus.Stopped => "gestoppt",
            var s => s.ToString(),
        };
    }
}

/// <summary>Argumente für sc.exe (plattformunabhängig testbar).</summary>
public static class ScArgumente
{
    /// <summary>Argumente für <c>sc create</c> .</summary>
    public static IReadOnlyList<string> Anlegen(DienstDefinition dienst)
    {
        ArgumentNullException.ThrowIfNull(dienst);
        var liste = new List<string>
        {
            "create", dienst.Name,
            "binPath=", $"\"{dienst.Programm}\" {dienst.Argumente}",
            "start=", dienst.Sofortstart ? "auto" : "delayed-auto",
            "DisplayName=", dienst.Anzeigename,
        };
        if (dienst.Konto is not null)
        {
            liste.AddRange(["obj=", dienst.Konto]);
        }
        if (dienst.Abhaengig is not null)
        {
            liste.AddRange(["depend=", dienst.Abhaengig]);
        }
        return liste;
    }
}

/// <summary>systemd (Paket 3): Steuern geht schon, Anlegen der Units übernimmt das Einrichtungsskript auf dem Linux-Server.</summary>
public sealed class SystemdDienste(IProzess prozess) : IDienste
{
    public async Task<bool> ExistiertAsync(string name, CancellationToken ct = default) =>
        (await prozess.AusfuehrenAsync("systemctl", ["cat", name], ct: ct)).ExitCode == 0;

    public Task AnlegenAsync(DienstDefinition dienst, CancellationToken ct = default) =>
        throw new BetriebsException("Dienste unter Linux legt das Einrichtungsskript an (Paket 3).");

    public async Task StartenAsync(string name, CancellationToken ct = default) =>
        (await prozess.AusfuehrenAsync("systemctl", ["start", name], ct: ct)).Pruefen("systemctl start " + name);

    public async Task StoppenAsync(string name, CancellationToken ct = default) =>
        (await prozess.AusfuehrenAsync("systemctl", ["stop", name], ct: ct)).Pruefen("systemctl stop " + name);

    public async Task<string> ZustandAsync(string name, CancellationToken ct = default) =>
        (await prozess.AusfuehrenAsync("systemctl", ["is-active", name], ct: ct)).Ausgabe.Trim();
}
