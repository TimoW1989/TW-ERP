# Beendet TW-ERP-Host und die PostgreSQL-Instanz der Testversion (z. B. wenn das Startfenster hängt).
. (Join-Path $PSScriptRoot 'gemeinsam.ps1')
Write-Host ''
Write-Host '  TW-ERP Testversion beenden' -ForegroundColor Cyan
Write-Host ''
$laeuft = @(Get-HostProzesse).Count -gt 0
if ($laeuft) { Write-Schritt 'TW-ERP wird beendet ...'; Stop-TwErpHost }
if ((Test-Path $PgDaten) -and (Test-PgLaeuft)) { $laeuft = $true; Write-Schritt 'Datenbank wird beendet ...'; Stop-Pg }
Remove-Laufend
if ($laeuft) { Write-Ok 'TW-ERP ist beendet.' } else { Write-Ok 'TW-ERP lief nicht.' }
Start-Sleep -Seconds 2
