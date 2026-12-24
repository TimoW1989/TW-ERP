# Welle 11: Kalkulation, Rechte, Verwaltung

Notizen zu den Funden der Testrunde vom 24.12.2026. Beim Abschluss der Welle gehen offene Punkte ins Backlog.

## Rechte: Kosten ohne Rückschluss

- Rechnen mit freien Eingaben (`/berechnen`, `/staffel`, `/schemata/probe`) braucht `kalkulation.details.sehen`. In der Oberfläche nutzen es nur
  Seiten, auf denen jemand kalkuliert; Vertrieb und „Nur lesen“ sehen den gesicherten Stand und fragen andere Mengen über `/{id}/staffel`.
- Ungerundete Preise zählen zu den Kostenfeldern, auch der Wert in `IKalkulationAuskunft` (`VerkaufspreisUngerundet`).
- Folge für eigene Rollen: Wer bisher nur „Kalkulationen anzeigen“ hatte und trotzdem frei gerechnet hat, braucht jetzt „Sätze, Zuschläge,
  Gewinn und Kosten sehen“. Mitgelieferte Rollen betrifft das nicht.
- Regel, Grenzen und was bleibt: [Benutzerverwaltung 3.2](konzepte/benutzerverwaltung.md).
