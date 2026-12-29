# Welle 16: Auftrag Paket 4

Notizen zum Bau; die Regeln stehen in [auftrag.md](konzepte/auftrag.md) Abschnitt 17, Nr. 51 bis 57.

## Gebaut (29.12.2026)

- **`VA06` Versandtermine:** `Terminuebersicht`, Seite `TerminePage`, Kachel mit Zahl der überfälligen. Aus der Zeile öffnet „Lieferung melden“ den Auftrag mit dem Formular (`#/lieferung-melden/<nr>`).
- **Aufgaben:** `Terminwaechter` mit zwei Automatiken, `auftrag.lieferung.erinnern` und `auftrag.termin.melden`.
- **Kunde:** `Kundenblatt`, Karte „Aufträge“ in `BP02`/`BP03`.
- **Wiederholteil:** `Wiederholung`, `#/auftrag-wiederholen/<nr>`, Karte „Zuletzt bestellt“ in `VA01`.
- **Kalender:** `IBetriebskalender.ArbeitstageNachAsync` zählt viele Tage mit einer Abfrage; eine andere Implementierung braucht nichts zu ändern.
- **Migration `Terminindex`:** nur Indizes auf `einteilung`: neu `(mandant_nummer, bestaetigter_termin)` für die Termintreue; der vorhandene auf offene Lieferungen trägt jetzt Position und Auftrag mit, sonst läse die Zählung in `VA06` die ganze Tabelle.

## Entscheidungen beim Bau

1. Kein eigenes Recht für `VA06`: Die Arbeitsvorbereitung braucht sie täglich, Beträge schützt der Feldfilter.
2. Eine Aufgabe „droht“ ohne bekanntes Hindernis gibt es nicht; sie wäre bei jedem Auftrag dieselbe und würde weggeklickt.
3. Ein Preis von Hand wird beim Wiederholen nicht übernommen, sondern als Hinweis mit dem damaligen Grund genannt.
4. Der Bezug zum früheren Auftrag steht im Protokoll. Bei Teilen aus mehreren Aufträgen nennt es den ersten.
5. „Zuletzt bestellt“ steht in `VA01` unter Summe und Offenem: Die Summe muss beim Erfassen im Blick bleiben.
6. In `VA06` brechen Kunde und Teil um, damit „Lieferung melden“ bei 1280 px ohne Schieben erreichbar ist.

## Prüfstand (29.12.2026)

- Auftragstests gegen PostgreSQL 96 von 96 (zwei davon nach einer Korrektur am Test einzeln wiederholt), Vitest 2120, Architektur 155, Auftrag 137, Host-Tests Auftrag 46, E2E Auftrag 15, a11y der neuen Ansichten 8.
- **Aufwand bei 100.000 offenen Lieferungen:** Seite samt Zählung, Überfälliges und Rückstand unter 6.000 angefassten Zeilen, Suche und Kunde unter 3.000. „Alle“ ohne Filter zählt weiterhin alles.
- **Bilder neu:** `auftrag-versandtermine-*`, `auftrag-wiederholen-*`, `auftrag-kunde-*`.
- **Bilder abweichend, nicht erneuert:** `auftrag-neu`, `auftrag-bestaetigt`, `auftrag-antrag`, `auftrag-teilgeliefert` (Knopf „Noch einmal bestellen“, Karte „Zuletzt bestellt“), Startseite (Kachel `VA06`), Partnerseiten (Karte „Aufträge“).

## Offen

- Auftragseingang und Auftragsbestand je Monat, Auswertung der Terminverschiebungen, Aufgabe „unbestätigt älter als Frist“, Preisvereinbarung aus dem Auftrag.
