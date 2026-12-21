# TW-ERP

Modulares ERP für Fertigungsbetriebe: von der Anfrage über Kalkulation, Arbeitsvorbereitung und Fertigung bis zur Rechnung, mit starker Kalkulation im Zentrum. Läuft als Serverinstallation mit Zugriff aus dem Browser, getrennt in Produktiv- und Entwicklungsumgebung. Klassische ERP-Optik mit Transaktionscodes.

„TW-ERP“ ist der Arbeitsname. Im Code heißt der Namensraum neutral `TwErp`, damit eine spätere Umbenennung nur Oberfläche und Installer betrifft.

## Unterlagen

- Projektplan und GUI-Entwürfe liegen in privaten Unterlagen.
- Designsystem: Dateien in `design/`.

## Entscheidungen (Stand 20.12.2026)

| Thema | Entscheidung |
| --- | --- |
| Technik | C#/.NET 10, ASP.NET Core, PostgreSQL, React + TypeScript mit UI5 Web Components |
| Architektur | Modularer Monolith: Kern plus Fachmodule mit eigenem Schema, Verträgen und Ereignissen |
| Optik | Shell-Kopfleiste und Objektseiten, dichte Tabellen, Transaktionscodes |
| MVP | Phase 0 bis 2: Kalkulation, Angebot, Auftrag, Arbeitsplan, Lieferschein, Rechnung, Buchhaltungsexport |
| Betrieb | Kein eigener Betrieb, kein Pilotbetrieb: Demomandant ist die Testumgebung, Validierung über Referenzkalkulationen |
| Installation | Installer mit optionalem Demomandanten, Updates per Betriebswerkzeug und Migrationen, Pflicht-Backup |

## Ordner

- `design/` Designsystem: `tokens.json`, Brand Book `README.md`, Referenzkomponenten unter `components/`
- `docs/` Fachkonzepte, Referenzkalkulationen, Architekturentscheidungen

## Rechte

Alle Rechte vorbehalten. Der Quelltext ist einsehbar, aber nicht zur Nutzung, Weitergabe oder Änderung lizenziert.
