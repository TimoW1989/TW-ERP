# Welle 17: Prüfungen vollständig auf GitHub

Notizen zum Zweig `welle17/pruefung`. Wie geprüft wird, steht in der [Teststrategie](TESTSTRATEGIE.md#prüfung-in-teilen).

## Windows

Der Workflow „Prüfung“ hat einen Teil auf einem Windows-Läufer: die Testprojekte Betrieb und Dms, danach `freigabe.ps1 -NurPaket` (Paket win-x64, Auslesen aus dem
schreibgeschützten Programmordner, Rauchtest). Drei Tests endeten unter Linux still und zählten dort als grün; sie überspringen sich jetzt mit Grund und zählen unter Windows.

Einen Windows-Rechner vor Ort braucht weiterhin, was auch bisher nur von Hand geht: Dienste `TwErp-*` anlegen und neu starten, Rechte der Dienstkonten, `initdb` auf dem abgesicherten
Ordner ([Teststrategie](TESTSTRATEGIE.md), „Nicht automatisch prüfbar“).
