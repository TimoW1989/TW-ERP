# Welle 1 – Paket 5b Fräsen (mit Bohren)

Zuarbeit für das Zusammenführen: Stand, Annahmen und Funde. Nach dem Übertragen ins Backlog löschen.

## Stand (22.12.2026)

- Fräsen und Bohren rechnen als eigene Technologien; Umfang und Formeln: `docs/konzepte/detailkalkulation-technologien.md`, Abschnitt 9.
- Migrationen: `ressourcen` `20261222201642_Arbeitsraum` (sechs Spalten am Arbeitsplatz), `kalkulation` `20261222201647_Fraesrichtwerte` (nur Daten).
- Drehen: 126 Referenzfälle zeichengleich, Demopreise unverändert, keine neuen Demokalkulationen.
- Bedienung als `demo.kalkulator` auf 2201 (`e2e/fraesen.spec.ts`), Eingaben im Detaildialog einschließlich „übernehmen“:

| Teil | te | tr | Eingaben | ohne Fertigteilmaße |
|---|---|---|---|---|
| Halteplatte EN AW-6082 200 × 80 × 15, 4 × Ø 9, Rohteil 205 × 85 × 18, zwei Aufspannungen | 3,54 min | 50 min | 21 | 24 und Umfang, Aufmaß im Kopf gerechnet |
| Gleitleiste PE 1000 500 × 40 × 20, 6 × Ø 6,6, vier aus 520 × 200 × 22 auf Vakuumplatte | 5,47 min | 50 min | 19 | 21 und Umfang im Kopf gerechnet |

## Annahmen

- A-F1: Die Richtwerte (Schnittwerte, Fräserklassen, Neben- und Wechselzeiten) sind Startwerte aus allgemein üblichen Bereichen und noch an keinem
  echten Teil geprüft. Vor der Verwendung für Angebote mit ein paar nachkalkulierten Teilen abgleichen (Kalibrierfaktor in CR02).
- A-F2: Alle Teile einer Aufspannung werden mit einem Werkzeug bearbeitet, bevor gewechselt wird. Beide Aufspannungen haben gleich viele Teile.
- A-F3: Reicht die Leistung nicht, rechnet Fräsen mit kleinerem Vorschub weiter (Drehen warnt wie bisher nur).
- A-F4: Werkstückwechsel: Vorgabe am Arbeitsplatz und Richtwert gelten je Zuschnitt, die Eingabe an der Aufspannung für alle Zuschnitte zusammen.
- A-F5: Innenkontur rechnet die Konturlänge statt der kürzeren Mittelpunktbahn; mehrere seitliche Umläufe außen rechnen alle mit der Bahn am Fertigmaß.
- A-F6: Die Vakuumplatte steht als L × B am Arbeitsplatz. Das Konzept Plattenbearbeitung sieht sie als Betriebsmittel vor; umziehen, sobald
  Betriebsmittel Maße haben.

## Funde und Offenes

- Die bisherigen Fräsrichtwerte für Aluminium und Kunststoff waren aus Stahl abgeleitet (PE: fz 0,048 mm, vier Zähne) und viel zu klein; bisher nutzte
  sie keine Rechnung. Die Migration ersetzt nur Zeilen mit Herkunft „Richtwert“.
- KW/KT beim Bohren und Drehen sind weiter aus Stahl abgeleitet und eher vorsichtig; ein neuer Ansatz änderte Drehzeiten (eigene Entscheidung).
- Abtrag beim Planfräsen kommt nicht aus Roh- und Fertigteil, weil unklar ist, wie er sich auf die Seiten verteilt.
- Eine Aufspannung mit anderer Teilezahl (erst Zuschnitt, dann Einzelteile) braucht ein eigenes Feld je Aufspannung.
- Bohren: Eine Nebenzeit je Schnitt am Arbeitsplatz geht vor die Positionierart; am Arbeitsplatz für Anriss- und CNC-Arbeit dann im Kopf übersteuern.
- KA11 zeigt durch die eigenen Tabellen jetzt die Auswahl „Tabelle“; Richtwertzeilen stehen in der Reihenfolge der Definition statt alphabetisch.
- Fehlt noch: Gewindefräsen, Zentrieren, Aufbohren, Bohrbild als Baustein.
- Visual-Tests: zwei Worker gleichzeitig stören sich beim Zurücksetzen des Demomandanten (`--workers=1`).

## Geänderte gemeinsame Dateien

`docs/TESTSTRATEGIE.md` (ein Abschnitt), `web/src/lib/api.ts`, `web/src/lib/protokoll.ts`, `e2e/fixtures.ts`, `e2e/a11y.spec.ts`, Vertrag
`ArbeitsplatzInfo`. Kernel, `App.tsx`, Startseite, `ENTWICKLUNG.md`, `ARCHITEKTUR.md` und `BACKLOG.md` sind unverändert.
