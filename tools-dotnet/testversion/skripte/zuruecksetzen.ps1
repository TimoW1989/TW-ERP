# Setzt den Demomandanten 900 auf die mitgelieferten Demodaten zurück (TW-ERP muss laufen).
param([switch]$Ja)
. (Join-Path $PSScriptRoot 'gemeinsam.ps1')
Write-Host ''
Write-Host '  TW-ERP Testversion: Demodaten zurücksetzen' -ForegroundColor Cyan
Write-Host ''
$lauf = Read-Laufend
if (-not $lauf -or @(Get-HostProzesse).Count -eq 0) {
    Write-Fehler 'TW-ERP läuft nicht. Bitte zuerst "TW-ERP starten" ausführen.'
    exit 1
}
if (-not $Ja) {
    Write-Host '  Alle Änderungen im Demomandanten 900 gehen verloren.' -ForegroundColor Yellow
    $antwort = Read-Host '  Wirklich zurücksetzen? (j/n)'
    if ($antwort -notmatch '^(j|ja|y|yes)$') { Write-Schritt 'Abgebrochen, nichts geändert.'; Start-Sleep 2; exit 0 }
}
try {
    $r = Invoke-RestMethod -Method Post -Uri "$($lauf.Adresse)/api/system/demo/zuruecksetzen" -Headers @{ 'X-Mandant' = '900' } -TimeoutSec 120
    Write-Ok "Demomandant $($r.mandant) wurde zurückgesetzt. Im Browser die Seite neu laden (F5)."
} catch {
    Write-Fehler "Zurücksetzen fehlgeschlagen: $($_.Exception.Message)"
    exit 1
}
Start-Sleep -Seconds 2
