# TW-ERP

ERP für Lohnfertigung (Drehen, Fräsen, Schweißen) und Blechbearbeitung (Lasern, Kanten), mit starker Kalkulation im Zentrum. Läuft als Einzelplatz und als Serverinstallation. Optik im SAP-Stil.

„TW-ERP“ ist der Arbeitsname. Ein Marketingname wird erst vor einem Verkauf festgelegt (mit Markenrecherche). Im Code heißt der Namensraum deshalb neutral `TwErp`, damit eine spätere Umbenennung nur Oberfläche und Installer betrifft.

## Unterlagen

- Projektplan: https://claude.ai/artifact/WNZdWywSo8ZugPPjCkBLYZ
- GUI-Entwürfe: https://claude.ai/artifact/TXdbXpLtESCb2VXPv1cKR6
- Designsystem: https://claude.ai/artifact/MeP1smT1NoEDPwBLBEQrZf (Kopie der Dateien in `design/`)

## Entscheidungen (Stand 20.12.2026)

| Thema | Entscheidung |
| --- | --- |
| Technik | C#/.NET 10, ASP.NET Core, PostgreSQL, React + TypeScript mit SAP UI5 Web Components |
| Architektur | Modularer Monolith: Kern plus Fachmodule mit eigenem Schema, Verträgen und Ereignissen |
| Optik | Fiori-Shell und Objektseiten, dichte Tabellen, Transaktionscodes |
| MVP | Phase 0 bis 2: Kalkulation, Angebot, Auftrag, Arbeitsplan, Lieferschein, Rechnung, DATEV |
| Betrieb | Kein eigener Betrieb, kein Pilotbetrieb: Demomandant ist die Testumgebung, Validierung über Referenzkalkulationen |
| Installation | Installer mit optionalem Demomandanten, Updates per Velopack und Migrations-Bundles, Pflicht-Backup |

## Ordner

- `design/` Designsystem: `tokens.json`, Brand Book `README.md`, Referenzkomponenten unter `components/`
- `docs/` Fachkonzepte, Referenzkalkulationen, Architekturentscheidungen

## Rechte

Alle Rechte vorbehalten. Der Quelltext ist einsehbar, aber nicht zur Nutzung, Weitergabe oder Änderung lizenziert.
