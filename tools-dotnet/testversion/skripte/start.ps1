# Startet die TW-ERP-Testversion: eigene PostgreSQL-Instanz (daten\pg) und TW-ERP-Host, öffnet den Browser.
param([switch]$OhneBrowser)
. (Join-Path $PSScriptRoot 'gemeinsam.ps1')
$Host.UI.RawUI.WindowTitle = 'TW-ERP Testversion'

Write-Host ''
Write-Host '  TW-ERP Testversion' -ForegroundColor Cyan
Write-Host '  ==================' -ForegroundColor Cyan
Write-Host ''

# Läuft TW-ERP schon (z. B. zweites Fenster)? Dann nur den Browser öffnen.
$alt = Read-Laufend
if ($alt -and (Get-Process -Id $alt.HostPid -ErrorAction SilentlyContinue) -and @(Get-HostProzesse).Count -gt 0) {
    Write-Ok "TW-ERP läuft bereits: $($alt.Adresse)"
    if (-not $OhneBrowser) { Start-Process $alt.Adresse }
    Start-Sleep -Seconds 3
    exit 0
}

if (-not (Test-Path $HostExe) -or -not (Test-Path $PgCtl)) {
    Write-Fehler 'Programmdateien fehlen. Bitte das ZIP vollständig entpacken (nicht direkt aus dem ZIP starten).'
    exit 1
}

# Saubere Ausgangslage: Reste eines abgebrochenen Laufs beenden.
Stop-TwErpHost
New-Item -ItemType Directory -Force $Logs | Out-Null

$hostProzess = $null
try {
    # 1. Datenbank einrichten (nur beim ersten Start)
    $pgPort = Get-FreierPort 55432
    if (-not (Test-Path (Join-Path $PgDaten 'PG_VERSION'))) {
        Write-Schritt 'Erster Start: Datenbank wird eingerichtet (dauert etwa eine Minute) ...'
        if (Test-Path $PgDaten) { Remove-Item $PgDaten -Recurse -Force }
        $bytes = New-Object byte[] 24
        $rng = [Security.Cryptography.RandomNumberGenerator]::Create(); $rng.GetBytes($bytes); $rng.Dispose()
        $passwort = -join ($bytes | ForEach-Object { $_.ToString('x2') })
        $pwDatei = Join-Path $Daten 'initdb.tmp'
        Write-Utf8Datei $pwDatei $passwort
        try {
            $initdb = Join-Path $PgBin 'initdb.exe'
            $rc = Invoke-Versteckt $initdb ("-D `"$PgDaten`" -U twerp --pwfile=`"$pwDatei`" -A scram-sha-256 " +
                '-E UTF8 --locale=C --locale-provider=icu --icu-locale=de-DE') 300
        } finally { Remove-Item $pwDatei -Force -ErrorAction SilentlyContinue }
        if ($rc -ne 0) { throw "Einrichtung der Datenbank fehlgeschlagen (initdb, Code $rc)." }
        Add-Content -Path (Join-Path $PgDaten 'postgresql.conf') -Encoding ASCII -Value @(
            '', '# TW-ERP Testversion: nur lokal erreichbar', "listen_addresses = 'localhost'")
        $verbindung = @{ Passwort = $passwort; Neu = $true }
        Write-Ok 'Datenbank eingerichtet.'
    } else {
        if (-not (Test-Path $Konfig)) { throw "Verbindungsdatei fehlt ($Konfig). Ordner daten löschen und neu starten." }
        $cs = (Get-Content $Konfig -Raw -Encoding UTF8 | ConvertFrom-Json).ConnectionStrings.TwErp
        $verbindung = @{ Passwort = ([regex]::Match($cs, 'Password=([^;]*)')).Groups[1].Value; Neu = $false }
        Write-Ok 'Vorhandene Daten werden verwendet.'
    }

    # 2. PostgreSQL starten
    if (Test-PgLaeuft) { Write-Schritt 'Datenbank lief noch, wird neu gestartet ...'; Stop-Pg }
    Write-Schritt "Datenbank wird gestartet (Port $pgPort) ..."
    $rc = Invoke-Versteckt $PgCtl "start -D `"$PgDaten`" -l `"$(Join-Path $Logs 'postgres.log')`" -o `"-p $pgPort`" -w -t 60" 90
    if ($rc -ne 0) { throw "Datenbank startet nicht (Code $rc). Details: daten\logs\postgres.log" }
    Write-Ok 'Datenbank läuft.'

    # Verbindungsdatei für den Host (Passwort nur hier, nur auf diesem Rechner)
    $json = [ordered]@{
        ConnectionStrings = [ordered]@{ TwErp = "Host=localhost;Port=$pgPort;Database=twerp;Username=twerp;Password=$($verbindung.Passwort)" }
        Datenbank         = [ordered]@{ MigrationBeimStart = $true; DemoBeimStart = $true }
        Logging           = @{ LogLevel = @{ 'Microsoft.EntityFrameworkCore' = 'Warning' } }
    } | ConvertTo-Json -Depth 3
    Write-Utf8Datei $Konfig $json

    if ($verbindung.Neu) {
        $env:PGPASSWORD = $verbindung.Passwort
        try { $rc = Invoke-Versteckt (Join-Path $PgBin 'createdb.exe') "-h localhost -p $pgPort -U twerp twerp" 60 }
        finally { Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue }
        if ($rc -ne 0) { throw "Datenbank twerp konnte nicht angelegt werden (Code $rc)." }
    }

    # 3. TW-ERP starten (Migrationen und Demodaten legt der Host beim Start an)
    $webPort = Get-FreierPort 5080
    $adresse = "http://localhost:$webPort"
    if ($webPort -ne 5080) { Write-Schritt "Port 5080 ist belegt, TW-ERP nutzt Port $webPort." }
    Write-Schritt 'TW-ERP wird gestartet ...'
    $env:ASPNETCORE_ENVIRONMENT = 'Production'
    $env:DOTNET_ENVIRONMENT = 'Production'
    if (-not ('TwErpKonsole' -as [type])) {
        Add-Type -TypeDefinition @'
using System; using System.Diagnostics; using System.IO; using System.Runtime.InteropServices; using System.Text;
public static class TwErpKonsole {
    public delegate bool Handler(int art);
    [DllImport("kernel32.dll")] static extern bool SetConsoleCtrlHandler(Handler h, bool add);
    static Handler _h; static string _pgCtl, _pgDaten, _laufend; static int _pid; static StreamWriter _log;
    // Host ohne Konsolenfenster starten, Ausgabe in eine Logdatei.
    public static Process Starten(string exe, string argumente, string ordner, string logDatei) {
        _log = new StreamWriter(logDatei, true, new UTF8Encoding(false)); _log.AutoFlush = true;
        var psi = new ProcessStartInfo(exe, argumente);
        psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.WorkingDirectory = ordner;
        psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
        psi.StandardOutputEncoding = Encoding.UTF8; psi.StandardErrorEncoding = Encoding.UTF8;
        var p = new Process(); p.StartInfo = psi;
        p.OutputDataReceived += (s, e) => { if (e.Data != null) lock (_log) _log.WriteLine(e.Data); };
        p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (_log) _log.WriteLine(e.Data); };
        p.Start(); p.BeginOutputReadLine(); p.BeginErrorReadLine();
        return p;
    }
    // Fenster schließen / Abmelden: Host und Datenbank in der verbleibenden Zeit sauber stoppen.
    public static void Registrieren(string pgCtl, string pgDaten, string laufend, int pid) {
        _laufend = laufend; _pgCtl = pgCtl; _pgDaten = pgDaten; _pid = pid; _h = Behandeln; SetConsoleCtrlHandler(_h, true);
    }
    static bool Behandeln(int art) {
        if (art < 2) return false; // Strg+C/Strg+Untbr: PowerShell räumt im finally auf
        try { Process.GetProcessById(_pid).Kill(); } catch { }
        try {
            var psi = new ProcessStartInfo(_pgCtl, "stop -D \"" + _pgDaten + "\" -m fast -w -t 4");
            psi.UseShellExecute = false; psi.CreateNoWindow = true;
            Process.Start(psi).WaitForExit(4500);
        } catch { }
        try { File.Delete(_laufend); } catch { }
        return false;
    }
}
'@
    }
    $logDatei = Join-Path $Logs 'twerp.log'
    Add-Content $logDatei -Encoding UTF8 -Value "===== Start $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') ====="
    $hostProzess = [TwErpKonsole]::Starten($HostExe, "--urls $adresse", $Programm, $logDatei)
    @{ HostPid = $hostProzess.Id; Adresse = $adresse; PgPort = $pgPort } | ConvertTo-Json | Set-Content $Laufend -Encoding UTF8
    [TwErpKonsole]::Registrieren($PgCtl, $PgDaten, $Laufend, $hostProzess.Id)

    $uhr = [Diagnostics.Stopwatch]::StartNew(); $bereit = $false
    while ($uhr.Elapsed.TotalSeconds -lt 180 -and -not $hostProzess.HasExited) {
        try {
            $r = Invoke-WebRequest "$adresse/health" -UseBasicParsing -TimeoutSec 5
            if ($r.StatusCode -eq 200) { $bereit = $true; break }
        } catch { }
        Start-Sleep -Milliseconds 700
    }
    if (-not $bereit) {
        Get-Content $logDatei -Tail 15 -ErrorAction SilentlyContinue | ForEach-Object { Write-Host "    $_" }
        throw 'TW-ERP startet nicht. Details: daten\logs\twerp.log'
    }
    Write-Ok "TW-ERP läuft: $adresse (Demomandant 900)"
    if (-not $OhneBrowser) { Start-Process $adresse }

    Write-Host ''
    Write-Host "  Im Browser öffnen: $adresse" -ForegroundColor Cyan
    Write-Host '  Zum Beenden dieses Fenster schließen oder Strg+C drücken.' -ForegroundColor Yellow
    Write-Host ''
    while (-not $hostProzess.HasExited) { Start-Sleep -Milliseconds 500 }
    Write-Schritt 'TW-ERP wurde beendet.'
}
catch {
    Write-Fehler $_.Exception.Message
    $script:fehler = $true
}
finally {
    Write-Schritt 'TW-ERP und Datenbank werden beendet ...'
    if ($hostProzess -and -not $hostProzess.HasExited) { try { $hostProzess.Kill() } catch { } }
    Stop-TwErpHost
    Stop-Pg
    Remove-Laufend
    Write-Ok 'Beendet. Die Daten bleiben im Ordner daten erhalten.'
}
if ($script:fehler) { exit 1 }
Start-Sleep -Seconds 2
