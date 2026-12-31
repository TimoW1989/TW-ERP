using System.Security.Principal;
using TwErp.Betrieb;
using TwErp.Betrieb.Plattform;

// Pfadschutz: Programme nie aus dem aktuellen Ordner starten.
Environment.SetEnvironmentVariable("NoDefaultCurrentDirectoryInExePath", "1");
Console.OutputEncoding = System.Text.Encoding.UTF8;

const string Hilfe = """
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

try
{
    var argumente = Argumente.Lesen(args);
    if (argumente.Befehl is null or "hilfe" or "-h")
    {
        Console.WriteLine(Hilfe);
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

    using var prozess = new ProzessMitAbbruch();
    using var gesundheit = new HttpGesundheit();
    var p = new Prozess();
    IReleaseQuelle quelle = argumente.Wert("--quelle") is { } ordner ? new OrdnerQuelle(ordner) : new GitHubQuelle(p, Dienstkonfiguration.StandardRepository);
    var werkzeuge = Werkzeugkasten.Erzeugen(p, argumente.Wert("--pg-bin") ?? Postgres.StandardBin, quelle, gesundheit);
    var ablauf = new Betriebsablauf(new Layout(argumente.Wert("--wurzel") ?? Layout.StandardWurzel), werkzeuge, Console.WriteLine);
    var ct = prozess.Token;

    switch (argumente.Befehl)
    {
        case "einrichten":
            await ablauf.EinrichtenAsync(umgebung, AppContext.BaseDirectory, ct);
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
        default:
            throw new BetriebsException($"Unbekannter Befehl '{argumente.Befehl}'.{Environment.NewLine}{Hilfe}", 2);
    }
    return 0;
}
catch (BetriebsException e)
{
    await Console.Error.WriteLineAsync(e.Message);
    return e.ExitCode;
}

/// <summary>Strg+C bricht laufende Schritte ab (der Startwächter räumt beim nächsten Aufruf auf).</summary>
internal sealed class ProzessMitAbbruch : IDisposable
{
    private readonly CancellationTokenSource _quelle = new();

    public ProzessMitAbbruch() => Console.CancelKeyPress += Abbrechen;

    public CancellationToken Token => _quelle.Token;

    private void Abbrechen(object? sender, ConsoleCancelEventArgs e)
    {
        e.Cancel = true;
        _quelle.Cancel();
    }

    public void Dispose()
    {
        Console.CancelKeyPress -= Abbrechen;
        _quelle.Dispose();
    }
}
