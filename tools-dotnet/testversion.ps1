<#
.SYNOPSIS
  Baut die portable Testversion: artifacts/testversion/TW-ERP-Testversion-<Version>-win-x64.zip
.DESCRIPTION
  Oberfläche (npm), Host self-contained win-x64 (dotnet publish), PostgreSQL-Laufzeit aus der
  lokalen Installation (nur bin, lib, share), Startskripte und LIESMICH.txt aus tools-dotnet/testversion.
  Zielrechner braucht weder .NET noch PostgreSQL noch Administratorrechte.
  Aufruf:  powershell -ExecutionPolicy Bypass -File tools-dotnet/testversion.ps1
.PARAMETER PostgresPfad
  Lokale PostgreSQL-Installation, aus der die Laufzeit kopiert wird.
.PARAMETER OhneWebBuild
  Oberfläche nicht neu bauen (vorhandenes wwwroot verwenden).
#>
[CmdletBinding()]
param(
    [string]$PostgresPfad = 'C:\Program Files\PostgreSQL\18',
    [switch]$OhneWebBuild
)

$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') { throw 'Die Testversion enthält PostgreSQL für Windows und wird nur unter Windows gebaut.' }
$root = [IO.Path]::GetFullPath([IO.Path]::Combine($PSScriptRoot, '..'))
$vorlage = Join-Path $PSScriptRoot 'testversion'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

$version = ([regex]::Match((Get-Content (Join-Path $root 'Directory.Build.props') -Raw), '<Version>([^<]+)</Version>')).Groups[1].Value
if (-not $version) { throw 'Version nicht in Directory.Build.props gefunden.' }
$name = "TW-ERP-Testversion-$version-win-x64"
$ausgabe = Join-Path $root 'artifacts\testversion'
$stufe = Join-Path $ausgabe $name
$zip = Join-Path $ausgabe "$name.zip"

function Invoke-Pruefen([string]$Was) { if ($LASTEXITCODE -ne 0) { throw "$Was fehlgeschlagen (Code $LASTEXITCODE)." } }
function Copy-Robo([string]$Von, [string]$Nach, [string[]]$Zusatz) {
    & robocopy $Von $Nach /E /NFL /NDL /NJH /NJS /NP /R:1 /W:1 @Zusatz | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "Kopieren $Von fehlgeschlagen (robocopy $LASTEXITCODE)." }
    $global:LASTEXITCODE = 0
}

if (-not (Test-Path (Join-Path $PostgresPfad 'bin\postgres.exe'))) { throw "PostgreSQL nicht gefunden: $PostgresPfad" }
if (Test-Path $stufe) { Remove-Item $stufe -Recurse -Force }
if (Test-Path $zip) { Remove-Item $zip -Force }
New-Item -ItemType Directory -Force $stufe | Out-Null

Push-Location $root
try {
    if (-not $OhneWebBuild) {
        Write-Host '=== Oberfläche bauen (npm)' -ForegroundColor Cyan
        if (-not (Test-Path (Join-Path $root 'node_modules'))) { & npm.cmd ci --no-audit --no-fund; Invoke-Pruefen 'npm ci' }
        & npm.cmd run build; Invoke-Pruefen 'npm run build'
    }
    if (-not (Test-Path (Join-Path $root 'src\Host\TwErp.Host\wwwroot\index.html'))) { throw 'Gebaute Oberfläche fehlt (wwwroot\index.html).' }

    Write-Host '=== Host veröffentlichen (self-contained win-x64)' -ForegroundColor Cyan
    & dotnet publish (Join-Path $root 'src\Host\TwErp.Host\TwErp.Host.csproj') -c Release -r win-x64 --self-contained true `
        -o (Join-Path $stufe 'programm') -p:DebugType=none -p:SatelliteResourceLanguages=de --nologo -v:q
    Invoke-Pruefen 'dotnet publish'
    if (-not (Test-Path (Join-Path $stufe 'programm\wwwroot\index.html'))) { throw 'Oberfläche fehlt im Publish (programm\wwwroot).' }
    Remove-Item (Join-Path $stufe 'programm\appsettings.Development.json'), (Join-Path $stufe 'programm\appsettings.Local.json') -ErrorAction SilentlyContinue

    Write-Host '=== PostgreSQL-Laufzeit kopieren' -ForegroundColor Cyan
    $pg = Join-Path $stufe 'pgsql'
    Copy-Robo (Join-Path $PostgresPfad 'bin') (Join-Path $pg 'bin') @('/XF', '*.pdb', '*.lib', 'stackbuilder.exe', 'wx*.dll', 'test_*.exe')
    Copy-Robo (Join-Path $PostgresPfad 'lib') (Join-Path $pg 'lib') @('/XF', '*.pdb', '*.lib', '*.a')
    Copy-Robo (Join-Path $PostgresPfad 'share') (Join-Path $pg 'share') @('/XD', (Join-Path $PostgresPfad 'share\doc'), (Join-Path $PostgresPfad 'share\locale'))
    if (Test-Path (Join-Path $PostgresPfad 'share\locale\de')) { Copy-Robo (Join-Path $PostgresPfad 'share\locale\de') (Join-Path $pg 'share\locale\de') @() }
    # Visual-C++-Laufzeit app-lokal, damit postgres.exe auch ohne installiertes Redistributable startet.
    foreach ($dll in 'vcruntime140.dll', 'vcruntime140_1.dll', 'msvcp140.dll') {
        $quelle = Join-Path $env:SystemRoot "System32\$dll"
        if (Test-Path $quelle) { Copy-Item $quelle (Join-Path $pg "bin\$dll") } else { Write-Warning "$dll nicht gefunden." }
    }
    Copy-Item (Join-Path $PostgresPfad 'server_license.txt') (Join-Path $pg 'LIZENZ-PostgreSQL.txt')
    $dritt = Join-Path $PostgresPfad 'commandlinetools_3rd_party_licenses.txt'
    if (Test-Path $dritt) { Copy-Item $dritt (Join-Path $pg 'LIZENZEN-Drittanbieter.txt') }

    Write-Host '=== Startskripte und LIESMICH' -ForegroundColor Cyan
    Copy-Item (Join-Path $vorlage '*') $stufe -Recurse -Force
    $liesmich = Join-Path $stufe 'LIESMICH.txt'
    [IO.File]::WriteAllText($liesmich, ([IO.File]::ReadAllText($liesmich) -replace '\{VERSION\}', $version), (New-Object Text.UTF8Encoding($true)))

    Write-Host '=== ZIP erstellen' -ForegroundColor Cyan
    # Einträge selbst schreiben: Windows PowerShell 5.1 (.NET Framework) legt sonst Pfade mit \ an.
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    $archiv = [IO.Compression.ZipFile]::Open($zip, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($datei in Get-ChildItem $stufe -Recurse -File) {
            $eintrag = $name + '/' + $datei.FullName.Substring($stufe.Length + 1).Replace('\', '/')
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archiv, $datei.FullName, $eintrag, [IO.Compression.CompressionLevel]::Optimal)
        }
    } finally { $archiv.Dispose() }
    $mb = [math]::Round((Get-Item $zip).Length / 1MB, 1)
    Write-Host "Fertig: $zip ($mb MB)" -ForegroundColor Green
}
finally { Pop-Location }
