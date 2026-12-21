# Gemeinsame Pfade und Hilfsfunktionen der Testversion (wird von start/beenden/zuruecksetzen geladen).
$ErrorActionPreference = 'Stop'
$App       = Split-Path $PSScriptRoot -Parent
$PgBin     = Join-Path $App 'pgsql\bin'
$PgCtl     = Join-Path $PgBin 'pg_ctl.exe'
$Programm  = Join-Path $App 'programm'
$HostExe   = Join-Path $Programm 'TwErp.Host.exe'
$Konfig    = Join-Path $Programm 'appsettings.Local.json'
$Daten     = Join-Path $App 'daten'
$PgDaten   = Join-Path $Daten 'pg'
$Logs      = Join-Path $Daten 'logs'
$Laufend   = Join-Path $Daten 'laufend.json'

function Write-Schritt([string]$Text) { Write-Host "  - $Text" }
function Write-Ok([string]$Text) { Write-Host "  OK  $Text" -ForegroundColor Green }
function Write-Fehler([string]$Text) { Write-Host "  FEHLER  $Text" -ForegroundColor Red }

function Write-Utf8Datei([string]$Pfad, [string]$Inhalt) {
    # Ohne BOM: postgresql.conf verträgt keine BOM.
    [IO.File]::WriteAllText($Pfad, $Inhalt, (New-Object Text.UTF8Encoding($false)))
}

function Test-PortFrei([int]$Port) {
    $belegt = [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners() |
        Where-Object { $_.Port -eq $Port }
    if ($belegt) { return $false }
    foreach ($adresse in @([Net.IPAddress]::Loopback, [Net.IPAddress]::IPv6Loopback)) {
        $l = New-Object Net.Sockets.TcpListener($adresse, $Port)
        try { $l.Start() } catch { return $false } finally { try { $l.Stop() } catch { } }
    }
    return $true
}

function Get-FreierPort([int]$Start) {
    for ($p = $Start; $p -lt $Start + 100; $p++) { if (Test-PortFrei $p) { return $p } }
    throw "Kein freier Port ab $Start gefunden."
}

function Invoke-Versteckt([string]$Exe, [string]$Argumente, [int]$TimeoutSekunden = 120) {
    # Startet ohne Konsolenfenster und ohne Bindung an dieses Fenster (Strg+C/Schließen steuern wir selbst).
    $psi = New-Object Diagnostics.ProcessStartInfo($Exe, $Argumente)
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $p = [Diagnostics.Process]::Start($psi)
    if (-not $p.WaitForExit($TimeoutSekunden * 1000)) { try { $p.Kill() } catch { }; return -1 }
    return $p.ExitCode
}

function Test-PgLaeuft { (Invoke-Versteckt $PgCtl "status -D `"$PgDaten`"" 30) -eq 0 }

function Stop-Pg {
    if ((Test-Path $PgDaten) -and (Test-PgLaeuft)) {
        [void](Invoke-Versteckt $PgCtl "stop -D `"$PgDaten`" -m fast -w -t 30" 40)
    }
}

function Get-HostProzesse {
    # Nur Host-Prozesse aus diesem App-Ordner.
    Get-Process -Name 'TwErp.Host' -ErrorAction SilentlyContinue | Where-Object {
        try { $_.Path -and $_.Path.StartsWith($Programm, [StringComparison]::OrdinalIgnoreCase) } catch { $false }
    }
}

function Stop-TwErpHost {
    foreach ($p in @(Get-HostProzesse)) {
        try { $p.Kill(); [void]$p.WaitForExit(10000) } catch { }
    }
}

function Read-Laufend {
    if (-not (Test-Path $Laufend)) { return $null }
    try { Get-Content $Laufend -Raw -Encoding UTF8 | ConvertFrom-Json } catch { $null }
}

function Remove-Laufend { try { [IO.File]::Delete($Laufend) } catch { } }
