using System.Runtime.InteropServices;
using System.Security.Principal;
using TwErp.Betrieb;
using TwErp.Betrieb.Plattform;

// Pfadschutz: Programme nie aus dem aktuellen Ordner starten.
Environment.SetEnvironmentVariable("NoDefaultCurrentDirectoryInExePath", "1");
if (OperatingSystem.IsLinux())
{
    Environment.SetEnvironmentVariable("PATH", Linux.Suchpfad);
    Linux.RechtevorgabeSetzen();
}
Console.OutputEncoding = System.Text.Encoding.UTF8;

const string HilfeWindows = """
    twerp-betrieb – Einrichtung und Updates von TW-ERP (Prod/Dev)

      twerp-betrieb einrichten    --umgebung prod|dev
      twerp-betrieb status        --umgebung prod|dev
      twerp-betrieb aktualisieren --umgebung prod|dev --version JJJJ.M.N [--quelle <ordner>] [--ohne-dev] [--erneut]
      twerp-betrieb zurueck       --umgebung prod|dev [--bestaetigt]
      twerp-betrieb sichern       --umgebung prod|dev
      twerp-betrieb ruecksichern  --umgebung prod|dev --datei <sicherung.dump> [--bestaetigt]
      twerp-betrieb version

    Weitere Schalter: --wurzel <pfad> (Standard C:\TW-ERP), --pg-bin <pfad> (PostgreSQL-Programme).
    einrichten legt auch den Betriebsdienst TwErp-Betrieb für das Update über die Oberfläche an („dienst“ startet nur Windows).
    einrichten, aktualisieren, zurueck und sichern brauchen Administratorrechte. Anleitung: docs/BETRIEB.md
    """;
const string HilfeLinux = """
    twerp-betrieb – Einrichtung, Sicherung und Updates von TW-ERP (Prod/Dev)

      twerp-betrieb einrichten    --umgebung prod|dev [--adresse <name>] [--partner <name>] [--version JJJJ.M.N]
      twerp-betrieb status        --umgebung prod|dev
      twerp-betrieb aktualisieren --umgebung prod|dev --version JJJJ.M.N [--quelle <ordner>] [--ohne-dev] [--erneut]
      twerp-betrieb zurueck       --umgebung prod|dev [--bestaetigt]
      twerp-betrieb sichern       --umgebung prod|dev [--naechtlich]
      twerp-betrieb ruecksichern  --umgebung prod|dev --datei <sicherung.dump> [--bestaetigt]
      twerp-betrieb zertifikat    --umgebung prod|dev --art oeffentlich [--adresse <name>] [--anbieter <kennung> --zugang <NAME,NAME>] [--probe]
      twerp-betrieb zertifikat    --umgebung prod|dev --art eigen [--adresse <name>]
      twerp-betrieb zertifikat    --umgebung prod|dev
      twerp-betrieb version

    --naechtlich: holt eine ausgefallene nächtliche Sicherung nach und löscht überzählige wie der Zeitplan.
    --adresse: Name, unter dem Browser TW-ERP aufrufen (z. B. erp.example). --partner: Name der anderen Umgebung auf einer anderen Maschine.
    ruecksichern ersetzt alle Daten der Umgebung durch die der Sicherung, auch einer aus einer Windows-Installation, und gleicht danach ab.
    zertifikat --art oeffentlich: Zertifikat für die eigene Domain, dem jedes Gerät schon vertraut; --art eigen: zurück zur eigenen
    Zertifizierungsstelle; ohne --art: verlängern, falls es an der Zeit ist. --anbieter: Kennung des DNS-Anbieters bei lego, --zugang: Namen der
    Zugangsdaten dafür (https://go-acme.github.io/lego/dns/). Ihre Werte fragt der Befehl verdeckt ab, nie gehören sie in die Befehlszeile.
    --probe: nur ausprobieren. Selten nötig: --dns-server <ip>, --acme-server <adresse>.
    Weitere Schalter: --wurzel <pfad> (Standard /opt/twerp), --pg-bin <pfad> (PostgreSQL-Programme).
    Alles außer status und version braucht root (su - oder sudo -i). Anleitung: docs/BETRIEB.md
    """;

var hilfe = OperatingSystem.IsWindows() ? HilfeWindows : HilfeLinux;

try
{
    var argumente = Argumente.Lesen(args);
    if (argumente.Befehl is null or "hilfe" or "-h")
    {
        Console.WriteLine(hilfe);
        return argumente.Befehl is null ? 2 : 0;
    }
    if (argumente.Befehl == "version")
    {
        Console.WriteLine(Dienstprogramm.Version);
        return 0;
    }
    if (argumente.Befehl == "dienst")
    {
        return Dienstprogramm.Starten(new Layout(argumente.Wert("--wurzel") ?? Layout.StandardWurzel));
    }
    var umgebung = argumente.Wert("--umgebung") ?? throw new BetriebsException("--umgebung prod|dev fehlt.", 2);
    if (argumente.Befehl is "einrichten" or "aktualisieren" or "zurueck" or "sichern" or "ruecksichern" && OperatingSystem.IsWindows()
        && !new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
    {
        throw new BetriebsException("Bitte als Administrator ausführen (Eingabeaufforderung bzw. PowerShell „Als Administrator ausführen“).", 2);
    }

    if (OperatingSystem.IsLinux() && argumente.Befehl is not "status" && !Environment.IsPrivilegedProcess)
    {
        throw new BetriebsException("Bitte als root ausführen, vorher wechseln mit su - oder sudo -i.", 2);
    }

    using var prozess = new ProzessMitAbbruch();
    using var gesundheit = new HttpGesundheit();
    var p = new Prozess();
    using var https = new HttpsQuelle(Dienstkonfiguration.StandardRepository);
    IReleaseQuelle quelle = argumente.Wert("--quelle") is { } ordner ? new OrdnerQuelle(ordner)
        : OperatingSystem.IsWindows() ? new GitHubQuelle(p, Dienstkonfiguration.StandardRepository) : https;
    var werkzeuge = Werkzeugkasten.Erzeugen(p, argumente.Wert("--pg-bin") ?? Postgres.StandardBin, quelle, gesundheit);
    var ablauf = new Betriebsablauf(new Layout(argumente.Wert("--wurzel") ?? Layout.StandardWurzel), werkzeuge, Console.WriteLine);
    var ct = prozess.Token;

    switch (argumente.Befehl)
    {
        case "einrichten":
            await ablauf.EinrichtenAsync(umgebung, AppContext.BaseDirectory,
                new Serverangaben(argumente.Wert("--adresse"), argumente.Wert("--partner"), argumente.Wert("--version")), ct);
            break;
        case "status":
            await ablauf.StatusAsync(umgebung, ct);
            break;
        case "aktualisieren":
            await ablauf.AktualisierenAsync(umgebung, argumente.Wert("--version") ?? throw new BetriebsException("--version fehlt.", 2),
                argumente.Schalter("--ohne-dev"), argumente.Schalter("--erneut"), ct);
            break;
        case "zurueck":
            await ablauf.ZurueckAsync(umgebung, argumente.Schalter("--bestaetigt"), ct);
            break;
        case "sichern":
            await ablauf.SichernAsync(umgebung, argumente.Schalter("--naechtlich"), ct);
            break;
        case "ruecksichern":
            await ablauf.RuecksichernAsync(umgebung, argumente.Wert("--datei") ?? throw new BetriebsException("--datei fehlt.", 2), argumente.Schalter("--bestaetigt"), ct);
            break;
        case "zertifikat":
            await ablauf.ZertifikatAsync(umgebung, new Zertifikatsangaben(
                argumente.Wert("--art") switch { null => null, "oeffentlich" => true, "eigen" => false, _ => throw new BetriebsException("--art oeffentlich|eigen", 2) },
                argumente.Wert("--adresse"), argumente.Wert("--anbieter"),
                argumente.Wert("--zugang")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                argumente.Wert("--acme-server"), argumente.Wert("--dns-server"), argumente.Schalter("--probe")), (name, abbruch) => Geheimeingabe.FragenAsync(p, name, abbruch), ct);
            break;
        default:
            throw new BetriebsException($"Unbekannter Befehl '{argumente.Befehl}'.{Environment.NewLine}{hilfe}", 2);
    }
    return 0;
}
catch (BetriebsException e)
{
    await Console.Error.WriteLineAsync(e.Message);
    return e.ExitCode;
}
catch (OperationCanceledException)
{
    await Console.Error.WriteLineAsync("Abgebrochen.");
    return 130;
}
catch (Exception e) when (e is IOException or UnauthorizedAccessException)
{
    // Zum Beispiel eine volle Platte: Die Meldung genügt, Aufrufliste und Absturzbericht helfen niemandem.
    await Console.Error.WriteLineAsync(e.Message);
    return 1;
}

/// <summary>Strg+C, unter Linux auch ein geschlossenes Fenster und das Anhalten durch systemd, bricht laufende Schritte ab (der Startwächter räumt beim nächsten Aufruf auf).</summary>
internal sealed class ProzessMitAbbruch : IDisposable
{
    private readonly CancellationTokenSource _quelle = new();

    private readonly List<PosixSignalRegistration> _signale = [];

    public ProzessMitAbbruch()
    {
        Console.CancelKeyPress += Abbrechen;
        if (OperatingSystem.IsLinux())
        {
            foreach (var signal in new[] { PosixSignal.SIGHUP, PosixSignal.SIGTERM })
            {
                _signale.Add(PosixSignalRegistration.Create(signal, s =>
                {
                    // Ein zweites Signal beendet sofort.
                    s.Cancel = !_quelle.IsCancellationRequested;
                    _quelle.Cancel();
                }));
            }
        }
    }

    public CancellationToken Token => _quelle.Token;

    private void Abbrechen(object? sender, ConsoleCancelEventArgs e)
    {
        e.Cancel = true;
        _quelle.Cancel();
    }

    public void Dispose()
    {
        Console.CancelKeyPress -= Abbrechen;
        _signale.ForEach(s => s.Dispose());
        _quelle.Dispose();
    }
}
