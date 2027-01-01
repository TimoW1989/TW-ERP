<#
.SYNOPSIS
  Freigabeprüfung der .NET-Seite: Format, Release-Build, Tests, Schwachstellen, Paket, Start-Rauchtest.
.DESCRIPTION
  Format, Build und Schwachstellen laufen nebeneinander, danach die Tests für sich allein, dann Paket und Rauchtest. Nach einer roten
  Stufe ist Schluss (mit -Alles läuft der Rest trotzdem). Am Ende steht eine Zusammenfassung. Exit 0 nur, wenn alle Stufen grün sind.
  Aufruf:  powershell -ExecutionPolicy Bypass -File tools-dotnet/freigabe.ps1
  Unter macOS und Linux:  pwsh tools-dotnet/freigabe.ps1  (PowerShell 7). Das Paket win-x64 und die Tests, die Windows brauchen, prüft dann GitHub: Ohne grünen Lauf
  für genau diesen Commit ist die Stufe rot.
.PARAMETER Port
  Port für den Start-Rauchtest (Standard 5099, damit ein laufender Entwicklungsserver auf 5080 nicht stört).
.PARAMETER Nachweis
  Tests nicht wiederholen, die für genau diesen Commit schon grün waren: test-all (npm run test:all auf diesem Rechner, unveränderter
  Arbeitsordner) oder github (Workflow "Prüfung"; die Testprojekte, die Windows brauchen, laufen unter Windows trotzdem hier). Fehlt der Nachweis, ist
  die Stufe rot. Ohne Angabe laufen alle Tests.
.PARAMETER NurPaket
  Nur Paket und Rauchtest, mit eigenem Build des Hosts: der Windows-Teil des Workflows "Prüfung".
.PARAMETER Alles
  Nach einer roten Stufe weitermachen.
#>
[CmdletBinding()]
param(
    [int]$Port = 5099,
    [ValidateSet('', 'test-all', 'github')]
    [string]$Nachweis = '',
    [switch]$NurPaket,
    [switch]$Alles
)

$ErrorActionPreference = 'Continue'
$root = [IO.Path]::GetFullPath([IO.Path]::Combine($PSScriptRoot, '..'))
$solution = Join-Path $root 'TwErp.slnx'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

$windows = $env:OS -eq 'Windows_NT'
# Dieselbe PowerShell für Unterskripte: powershell.exe oder pwsh.
$dieseShell = (Get-Process -Id $PID).Path

$ergebnisse = [System.Collections.Generic.List[object]]::new()

function Add-Ergebnis {
    param([string]$Name, [string]$Ergebnis, [datetime]$Beginn, [double]$Sekunden, [string]$Hinweis)
    $ergebnisse.Add([pscustomobject]@{
        Stufe    = $Name
        Ergebnis = $Ergebnis
        Beginn   = $Beginn.ToString('HH:mm:ss')
        Dauer    = '{0:N1} s' -f $Sekunden
        Hinweis  = $Hinweis
    })
    $farbe = switch ($Ergebnis) { 'OK' { 'Green' } 'FEHLER' { 'Red' } default { 'Yellow' } }
    Write-Host ('--- {0}: {1} nach {2:N1} s. {3}' -f $Name, $Ergebnis, $Sekunden, $Hinweis) -ForegroundColor $farbe
}

# Nach Rot nicht weiter, außer mit -Alles.
function Test-Abbruch { (-not $Alles) -and @($ergebnisse | Where-Object Ergebnis -eq 'FEHLER').Count -gt 0 }

function Invoke-Stufe {
    param([string]$Name, [scriptblock]$Aktion)
    if (Test-Abbruch) { Add-Ergebnis $Name 'AUSGELASSEN' (Get-Date) 0 'nach roter Stufe nicht gelaufen'; return }
    Write-Host ''
    Write-Host "=== $(Get-Date -Format HH:mm:ss) $Name" -ForegroundColor Cyan
    $beginn = Get-Date
    $uhr = [Diagnostics.Stopwatch]::StartNew()
    $ok = $false
    $hinweis = ''
    try {
        $hinweis = & $Aktion
        $ok = $true
    }
    catch {
        $hinweis = $_.Exception.Message
    }
    $uhr.Stop()
    Add-Ergebnis $Name $(if ($ok) { 'OK' } else { 'FEHLER' }) $beginn $uhr.Elapsed.TotalSeconds "$hinweis"
}

# Mehrere Programme nebeneinander, jedes mit eigener Ausgabedatei; gezeigt wird die Ausgabe am Stück, sobald eines fertig ist.
function Invoke-Nebeneinander {
    param([object[]]$Stufen)
    if (Test-Abbruch) { foreach ($s in $Stufen) { Add-Ergebnis $s.Name 'AUSGELASSEN' (Get-Date) 0 'nach roter Stufe nicht gelaufen' }; return }
    $laufend = [System.Collections.Generic.List[object]]::new()
    try {
        foreach ($s in $Stufen) {
            Write-Host "=== $(Get-Date -Format HH:mm:ss) $($s.Name) (nebeneinander)" -ForegroundColor Cyan
            $log = [IO.Path]::GetTempFileName()
            $p = Start-Process -FilePath $s.Programm -ArgumentList $s.Angaben -WorkingDirectory $root -PassThru -NoNewWindow -RedirectStandardOutput $log -RedirectStandardError "$log.err"
            # Ohne diesen Zugriff vergisst Windows PowerShell den Endwert.
            $null = $p.Handle
            $laufend.Add([pscustomobject]@{ Stufe = $s; Prozess = $p; Log = $log; Beginn = Get-Date; Uhr = [Diagnostics.Stopwatch]::StartNew() })
        }
        while ($laufend.Count -gt 0) {
            Start-Sleep -Milliseconds 300
            foreach ($l in @($laufend | Where-Object { $_.Prozess.HasExited })) {
                $laufend.Remove($l) | Out-Null
                $l.Prozess.WaitForExit()
                Write-Host ''
                Get-Content $l.Log, "$($l.Log).err" -Encoding UTF8 | Write-Host
                $ok = $l.Prozess.ExitCode -eq 0
                Add-Ergebnis $l.Stufe.Name $(if ($ok) { 'OK' } else { 'FEHLER' }) $l.Beginn $l.Uhr.Elapsed.TotalSeconds $(if ($ok) { $l.Stufe.Hinweis } else { "Exit $($l.Prozess.ExitCode)" })
                Remove-Item $l.Log, "$($l.Log).err" -ErrorAction SilentlyContinue
            }
            if (Test-Abbruch) { break }
        }
    }
    finally {
        # Rest beenden, auch bei Strg+C: nur die hier gestarteten Prozesse samt Kindern.
        foreach ($l in $laufend) {
            if (-not $l.Prozess.HasExited) { if ($windows) { & taskkill /T /F /PID $l.Prozess.Id 2>$null | Out-Null } else { $l.Prozess.Kill($true) }; $l.Prozess.WaitForExit(10000) | Out-Null }
            Add-Ergebnis $l.Stufe.Name 'AUSGELASSEN' $l.Beginn $l.Uhr.Elapsed.TotalSeconds 'nach roter Stufe abgebrochen'
            Remove-Item $l.Log, "$($l.Log).err" -ErrorAction SilentlyContinue
        }
    }
}

# Was der Host beim Start gemeldet hat, steht sonst nur in einer Datei, die auf GitHub mit dem Rechner verschwindet. Zugangsdaten bleiben draußen.
function Show-Startprotokoll {
    param([string]$Log)
    foreach ($teil in @(@('Ausgabe', $Log), @('Fehler', "$Log.err"))) {
        Write-Host "--- Startprotokoll ($($teil[0]), letzte 80 Zeilen)" -ForegroundColor Yellow
        if (-not (Test-Path $teil[1])) { Write-Host '(keine Datei)'; continue }
        $zeilen = @(Get-Content $teil[1] -Tail 80 -Encoding UTF8 -ErrorAction SilentlyContinue)
        if ($zeilen.Count -eq 0) { Write-Host '(leer)' }
        foreach ($z in $zeilen) {
            # Verbindungszeichenfolgen ganz, sonst den Wert hinter Kennwort, Schlüssel oder Token und Zugangsdaten in Adressen.
            $z = $z -replace '(?i)\b(host|server|data source)\s*=\s*[^;]+;.*', '(Verbindung ausgeblendet)'
            $z = $z -replace '(?i)(pass(word|wort)?|pwd|kennwort|secret|geheimnis|token|api-?key|user(name| id)?)("?\s*[=:]\s*)("[^"]*"|[^\s;,]+)', '$1$4***'
            $z = $z -replace '(?i)\b(user|benutzer) "[^"]*"', '$1 ***'
            Write-Host ($z -replace '://[^/@\s]+@', '://***@')
        }
    }
}

function Assert-Exit {
    param([string]$Was)
    if ($LASTEXITCODE -ne 0) { throw "$Was fehlgeschlagen (Exit $LASTEXITCODE)." }
}

if ($NurPaket) {
    Invoke-Stufe 'Build des Hosts (Release)' {
        & dotnet build (Join-Path $root 'src/Host/TwErp.Host/TwErp.Host.csproj') -c Release --nologo -v q | Out-Host
        Assert-Exit 'Build'
        ''
    }
}
else {
    # Einmal vorab, damit die drei Stufen danach nur noch lesen, was hier entsteht.
    Invoke-Stufe 'Pakete wiederherstellen' {
        & dotnet restore $solution -v q | Out-Host
        Assert-Exit 'Wiederherstellen'
        ''
    }

    # Format arbeitet mit der Debug-Einstellung und schreibt nichts, der Build schreibt nur nach Release, der Schwachstellencheck wartet auf nuget.org.
    Invoke-Nebeneinander @(
        @{ Name = 'Build Release (Warnungen sind Fehler)'; Programm = 'dotnet'; Angaben = @('build', "`"$solution`"", '-c', 'Release', '--no-restore', '--nologo', '-v', 'q'); Hinweis = '0 Warnungen' }
        @{ Name = 'Format (dotnet format --verify-no-changes)'; Programm = 'dotnet'; Angaben = @('format', "`"$solution`"", '--verify-no-changes', '--no-restore'); Hinweis = 'keine Abweichungen' }
        @{ Name = 'Schwachstellen (NuGet, transitiv)'; Programm = $dieseShell; Angaben = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$(Join-Path $PSScriptRoot 'check-vulnerable.ps1')`"", '-Solution', "`"$solution`""); Hinweis = 'keine Funde' }
    )

    Invoke-Stufe 'Tests (alle .NET-Testprojekte)' {
        $ziele = @($solution)
        $herkunft = ''
        if ($Nachweis) {
            # Ohne Windows gehört zum Nachweis von GitHub auch, was sonst hier liefe.
            $art = if ($Nachweis -eq 'github' -and -not $windows) { 'windows' } else { $Nachweis }
            $herkunft = & node (Join-Path $root 'tools/nachweis.mjs') $art 2>&1 | ForEach-Object { "$_" }
            if ($LASTEXITCODE -ne 0) { throw "Kein Nachweis: $herkunft" }
            Write-Host $herkunft
            # Die Testprojekte, die Windows brauchen, laufen hier trotzdem (WINDOWS in tools/pruefung.mjs).
            $ziele = @(if ($Nachweis -eq 'github' -and $windows) { 'Betrieb', 'Dms' | ForEach-Object { Join-Path $root "tests/TwErp.$_.Tests/TwErp.$_.Tests.csproj" } })
        }
        $summe = 0
        foreach ($ziel in $ziele) {
            # Höchstens zwei Testprojekte zugleich: Alle auf einmal überlasten den Rechner, und Datenbanktests laufen in die Zeitgrenze.
            $zeilen = & dotnet test $ziel -c Release --no-build --nologo -m:2 2>&1 | ForEach-Object { "$_" }
            $code = $LASTEXITCODE
            $zeilen | Write-Host
            if ($code -ne 0) { throw "Tests fehlgeschlagen (Exit $code)." }
            foreach ($z in $zeilen) {
                if ($z -match '(gesamt|total):\s+(\d+)') { $summe += [int]$Matches[2] }
            }
        }
        (@($(if ($ziele) { "$summe Tests grün" }), $herkunft) | Where-Object { $_ }) -join '; '
    }
}

# Das Paket verhält sich anders als der Build: eigene Laufzeit, andere Dateiliste, im Betrieb nur lesbar. Der Leseprozess ist darauf empfindlich,
# weil er eingesperrt startet; deshalb liest er hier eine Zeichnung aus dem fertigen Programmordner.
Invoke-Stufe 'Paket win-x64: Auslesen aus schreibgeschütztem Programmordner' {
    if (-not $windows) {
        # Programme und Dateirechte von Windows gibt es hier nicht; der Workflow führt dafür genau diese Stufe aus (freigabe.ps1 -NurPaket).
        $herkunft = & node (Join-Path $root 'tools/nachweis.mjs') windows 2>&1 | ForEach-Object { "$_" }
        if ($LASTEXITCODE -ne 0) { throw "Kein Nachweis: $herkunft" }
        return "nicht hier gelaufen; $herkunft"
    }
    $paket = Join-Path $root 'artifacts/freigabe-paket'
    if (Test-Path $paket) { & icacls $paket /reset /T /C /Q | Out-Null; Remove-Item -Recurse -Force $paket }
    try {
        & dotnet publish (Join-Path $root 'src/Host/TwErp.Host/TwErp.Host.csproj') -c Release -r win-x64 --self-contained true -o $paket -p:DebugType=none -p:SatelliteResourceLanguages=de --nologo -v q | Out-Host
        Assert-Exit 'Veröffentlichen'
        foreach ($datei in @('twerp-auslesen.deps.json', 'THIRD-PARTY-NOTICES.txt', 'auslesen/deu.traineddata')) {
            if (-not (Test-Path (Join-Path $paket $datei))) { throw "$datei fehlt im Paket." }
        }
        & node (Join-Path $root 'tools/lizenzen.mjs') pruefen $paket | Out-Host
        Assert-Exit 'Lizenzhinweise (npm run lizenzen)'
        # Nur „Benutzer“ (S-1-5-32-545), nur lesen und ausführen: weniger hat der Dienst im Betrieb auch nicht.
        & icacls $paket /inheritance:r /grant:r '*S-1-5-32-545:(OI)(CI)RX' /Q | Out-Null
        Assert-Exit 'Schreibschutz'
        $ausgabe = & dotnet run --project (Join-Path $root 'tools-dotnet/auslesemessung') -c Release -- --paket $paket (Join-Path $root 'e2e/dateien/02-lagerbolzen.pdf')
        Assert-Exit "Auslesen im Paket ($ausgabe)"
        "$ausgabe"
    }
    finally {
        if (Test-Path $paket) { & icacls $paket /reset /T /C /Q | Out-Null; Remove-Item -Recurse -Force $paket -ErrorAction SilentlyContinue }
    }
}

Invoke-Stufe 'Start-Rauchtest (Host im Release)' {
    $bin = Join-Path $root 'src/Host/TwErp.Host/bin/Release/net10.0'
    $dll = Join-Path $bin 'TwErp.Host.dll'
    if (-not (Test-Path $dll)) { throw "$dll fehlt – Build gelaufen?" }
    $basis = "http://127.0.0.1:$Port"
    $alteUmgebung = $env:ASPNETCORE_ENVIRONMENT
    $env:ASPNETCORE_ENVIRONMENT = 'Production'
    $log = Join-Path ([IO.Path]::GetTempPath()) "twerp-rauchtest-$Port.log"
    $prozess = Start-Process -FilePath 'dotnet' -ArgumentList @("`"$dll`"", '--urls', $basis) `
        -WorkingDirectory $bin -PassThru -NoNewWindow -RedirectStandardOutput $log -RedirectStandardError "$log.err"
    # Ohne diesen Zugriff vergisst Windows PowerShell den Endwert.
    $null = $prozess.Handle
    $env:ASPNETCORE_ENVIRONMENT = $alteUmgebung
    try {
        $bereit = $false
        for ($i = 0; $i -lt 60 -and -not $bereit; $i++) {
            if ($prozess.HasExited) { $prozess.WaitForExit(); throw "Host beendet sich beim Start (Exit $($prozess.ExitCode)), Startprotokoll oben" }
            try {
                $health = Invoke-WebRequest -Uri "$basis/health" -UseBasicParsing -TimeoutSec 2
                $bereit = $health.StatusCode -eq 200
            }
            catch { Start-Sleep -Milliseconds 500 }
        }
        if (-not $bereit) { throw "/health antwortet nicht innerhalb von 30 s, Startprotokoll oben" }

        $system = Invoke-RestMethod -Uri "$basis/api/system" -TimeoutSec 5
        # Production ohne Datenbank (keine User Secrets): Anmeldung gesperrt, nie Gast.
        if ($system.anmeldung -notin @('normal', 'gesperrt')) { throw "/api/system: anmeldung 'normal' oder 'gesperrt' erwartet, gefunden '$($system.anmeldung)'." }
        if ($null -ne $system.module -or $null -ne $system.mandant) { throw '/api/system verrät ohne Anmeldung Module oder Mandant.' }
        # Ohne Anmeldung: /api/system/ich und jede Fachroute 401 (ProblemDetails).
        foreach ($pfad in @('/api/system/ich', '/api/kalkulation', '/api/ressourcen/arbeitsplaetze')) {
            try { $status = [int](Invoke-WebRequest -Uri "$basis$pfad" -UseBasicParsing -TimeoutSec 5).StatusCode }
            catch { $status = [int]$_.Exception.Response.StatusCode }
            if ($status -ne 401) { throw "$($pfad): 401 ohne Anmeldung erwartet, erhalten $status." }
        }
        "/health 200, /api/system: $($system.produkt) $($system.version), Anmeldung $($system.anmeldung), /api/system/ich und Fachrouten 401"
    }
    catch {
        Show-Startprotokoll $log
        throw
    }
    finally {
        if (-not $prozess.HasExited) { Stop-Process -Id $prozess.Id -Force -ErrorAction SilentlyContinue }
        $prozess.WaitForExit(10000) | Out-Null
    }
}

Write-Host ''
Write-Host '=== Zusammenfassung Freigabe (.NET)' -ForegroundColor Cyan
$ergebnisse | Format-Table -AutoSize -Wrap | Out-String -Width 200 | Write-Host
$fehler = @($ergebnisse | Where-Object Ergebnis -ne 'OK')
$rot = @($ergebnisse | Where-Object Ergebnis -eq 'FEHLER')
if ($fehler.Count -gt 0) {
    Write-Host "FREIGABE NICHT ERTEILT: $($rot.Count) Stufe(n) rot, $($fehler.Count - $rot.Count) nicht gelaufen." -ForegroundColor Red
    exit 1
}
Write-Host 'FREIGABE OK: alle Stufen grün.' -ForegroundColor Green
exit 0
