<#
.SYNOPSIS
  Freigabeprüfung der .NET-Seite: Format, Release-Build, Tests, Schwachstellen, Start-Rauchtest.
.DESCRIPTION
  Führt alle Stufen nacheinander aus, auch wenn eine fehlschlägt, und gibt am Ende eine
  Zusammenfassung aus. Exit 0 nur, wenn alle Stufen grün sind.
  Aufruf:  powershell -ExecutionPolicy Bypass -File tools-dotnet/freigabe.ps1
.PARAMETER Port
  Port für den Start-Rauchtest (Standard 5099, damit ein laufender Entwicklungsserver auf 5080 nicht stört).
#>
[CmdletBinding()]
param(
    [int]$Port = 5099
)

$ErrorActionPreference = 'Continue'
$root = [IO.Path]::GetFullPath([IO.Path]::Combine($PSScriptRoot, '..'))
$solution = Join-Path $root 'TwErp.slnx'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

$ergebnisse = [System.Collections.Generic.List[object]]::new()

function Invoke-Stufe {
    param([string]$Name, [scriptblock]$Aktion)
    Write-Host ''
    Write-Host "=== $Name" -ForegroundColor Cyan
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
    $ergebnisse.Add([pscustomobject]@{
        Stufe    = $Name
        Ergebnis = $(if ($ok) { 'OK' } else { 'FEHLER' })
        Dauer    = '{0:N1} s' -f $uhr.Elapsed.TotalSeconds
        Hinweis  = "$hinweis"
    })
}

function Assert-Exit {
    param([string]$Was)
    if ($LASTEXITCODE -ne 0) { throw "$Was fehlgeschlagen (Exit $LASTEXITCODE)." }
}

Invoke-Stufe 'Format (dotnet format --verify-no-changes)' {
    & dotnet format $solution --verify-no-changes | Out-Host
    Assert-Exit 'Formatprüfung'
    'keine Abweichungen'
}

Invoke-Stufe 'Build Release (Warnungen sind Fehler)' {
    & dotnet build $solution -c Release --nologo -v q | Out-Host
    Assert-Exit 'Build'
    '0 Warnungen'
}

Invoke-Stufe 'Tests (alle .NET-Testprojekte)' {
    $zeilen = & dotnet test $solution -c Release --no-build --nologo 2>&1 | ForEach-Object { "$_" }
    $code = $LASTEXITCODE
    $zeilen | Write-Host
    if ($code -ne 0) { throw "Tests fehlgeschlagen (Exit $code)." }
    $summe = 0
    foreach ($z in $zeilen) {
        if ($z -match '(gesamt|total):\s+(\d+)') { $summe += [int]$Matches[2] }
    }
    "$summe Tests grün"
}

Invoke-Stufe 'Schwachstellen (NuGet, transitiv)' {
    & (Join-Path $PSScriptRoot 'check-vulnerable.ps1') -Solution $solution | Out-Host
    Assert-Exit 'Schwachstellencheck'
    'keine Funde'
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
    $env:ASPNETCORE_ENVIRONMENT = $alteUmgebung
    try {
        $bereit = $false
        for ($i = 0; $i -lt 60 -and -not $bereit; $i++) {
            if ($prozess.HasExited) { throw "Host beendet sich beim Start (Exit $($prozess.ExitCode)), siehe $log" }
            try {
                $health = Invoke-WebRequest -Uri "$basis/health" -UseBasicParsing -TimeoutSec 2
                $bereit = $health.StatusCode -eq 200
            }
            catch { Start-Sleep -Milliseconds 500 }
        }
        if (-not $bereit) { throw "/health antwortet nicht innerhalb von 30 s, siehe $log" }

        $system = Invoke-RestMethod -Uri "$basis/api/system" -TimeoutSec 5
        # Production ohne Datenbank (keine User Secrets): Anmeldung gesperrt, nie Gast.
        if ($system.anmeldung -notin @('normal', 'gesperrt')) { throw "/api/system: anmeldung 'normal' oder 'gesperrt' erwartet, gefunden '$($system.anmeldung)'." }
        if ($null -ne $system.module -or $null -ne $system.mandant) { throw '/api/system verrät ohne Anmeldung Module oder Mandant.' }
        # Ohne Anmeldung: /api/system/ich und jede Fachroute 401 (ProblemDetails).
        foreach ($pfad in @('/api/system/ich', '/api/kalkulation', '/api/fertigungsplanung/arbeitsplaetze')) {
            try { $status = [int](Invoke-WebRequest -Uri "$basis$pfad" -UseBasicParsing -TimeoutSec 5).StatusCode }
            catch { $status = [int]$_.Exception.Response.StatusCode }
            if ($status -ne 401) { throw "$($pfad): 401 ohne Anmeldung erwartet, erhalten $status." }
        }
        "/health 200, /api/system: $($system.produkt) $($system.version), Anmeldung $($system.anmeldung), /api/system/ich und Fachrouten 401"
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
if ($fehler.Count -gt 0) {
    Write-Host "FREIGABE NICHT ERTEILT: $($fehler.Count) Stufe(n) rot." -ForegroundColor Red
    exit 1
}
Write-Host 'FREIGABE OK: alle Stufen grün.' -ForegroundColor Green
exit 0
