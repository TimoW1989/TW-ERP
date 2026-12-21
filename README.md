# TW-ERP

Modulares ERP für Fertigungsbetriebe: von der Anfrage über Kalkulation, Arbeitsvorbereitung und Fertigung bis zur Rechnung, mit starker Kalkulation im Zentrum. Läuft als Serverinstallation mit Zugriff aus dem Browser, getrennt in Produktiv- und Entwicklungsumgebung. Optik im SAP-Stil.

„TW-ERP“ ist der Arbeitsname. Im Code heißt der Namensraum neutral `TwErp`, damit eine spätere Umbenennung nur Oberfläche und Installer betrifft.

## Unterlagen

- Projektplan und GUI-Entwürfe liegen in privaten Unterlagen.
- Designsystem: Dateien in `design/`.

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
