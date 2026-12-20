<#
.SYNOPSIS
  Sicherheitsprüfung: bekannte Schwachstellen in NuGet-Paketen (direkt und transitiv).
.DESCRIPTION
  Ruft "dotnet list package --vulnerable --include-transitive" für die Solution auf.
  Exit 0 = keine Funde, Exit 1 = Schwachstellen gefunden oder Prüfung fehlgeschlagen.
#>
[CmdletBinding()]
param(
    [string]$Solution = ([IO.Path]::GetFullPath([IO.Path]::Combine($PSScriptRoot, '..', 'TwErp.slnx')))
)

$ErrorActionPreference = 'Stop'

# JSON-Ausgabe ist sprachunabhängig (die Textausgabe ist je nach SDK-Sprache deutsch oder englisch).
$ausgabe = & dotnet list $Solution package --vulnerable --include-transitive --format json
if ($LASTEXITCODE -ne 0) {
    $ausgabe | Out-String | Write-Host
    Write-Host 'Schwachstellencheck: Prüfung fehlgeschlagen (Restore ausgeführt?).' -ForegroundColor Red
    exit 1
}

$bericht = ($ausgabe | Out-String) | ConvertFrom-Json
$funde = @()
foreach ($projekt in @($bericht.projects)) {
    foreach ($fw in @($projekt.frameworks)) {
        foreach ($paket in @($fw.topLevelPackages) + @($fw.transitivePackages)) {
            if ($null -eq $paket -or $null -eq $paket.vulnerabilities) { continue }
            foreach ($v in @($paket.vulnerabilities)) {
                $funde += [pscustomobject]@{
                    Projekt  = Split-Path $projekt.path -Leaf
                    Paket    = $paket.id
                    Version  = $paket.resolvedVersion
                    Schwere  = $v.severity
                    Hinweis  = $v.advisoryurl
                }
            }
        }
    }
}

if ($funde.Count -gt 0) {
    $funde | Sort-Object Paket, Projekt -Unique | Format-Table -AutoSize | Out-String | Write-Host
    Write-Host "Schwachstellencheck: $($funde.Count) Fund(e)." -ForegroundColor Red
    exit 1
}

Write-Host 'Schwachstellencheck: keine bekannten Schwachstellen.' -ForegroundColor Green
exit 0
