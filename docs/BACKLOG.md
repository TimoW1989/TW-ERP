# Backlog

Arbeitsliste für die selbstständige Entwicklung. Oben steht, was als Nächstes kommt.
Jeder Punkt gilt erst als erledigt, wenn die Prüfstufen grün sind (`npm run test:all`,
`tools-dotnet/freigabe.ps1`), committet und gepusht ist. Erledigtes wandert mit Datum
und Commit nach unten.

Regeln:
- **Selbst nutzen, aus Sicht der Fachanwender:** Jedes Modul hat seine eigenen Nutzer.
  Beim Bauen und nach jedem größeren Punkt TW-ERP im Browser in deren Rolle bedienen
  (realistische Aufgabe, Demomandant 900): Kalkulation → Kalkulator; Fertigungsplanung →
  Arbeitsvorbereiter/Fertigungsleiter; Werker-Terminal → Maschinenbediener mit Handschuhen;
  Vertrieb/CRM → Innendienst und Außendienst; Einkauf → Einkäufer; Lager/Logistik →
  Lagerist und Versand; Qualität → QS/Schweißaufsicht; Faktura → Buchhaltung; Personal →
  Personalsachbearbeitung; System → Administrator. Was hakt oder fehlt, kommt als neuer
  Punkt in diese Liste (Abschnitt „Aus der Nutzung“).
- **Fachliche Vorgaben des Nutzers:** Arbeitsplätze legt der Anwender selbst an; daraus
  ergeben sich die Kapazitäten. Die Plantafel kommt schon in Phase 2.
- Rückfragen an den Nutzer nur bei wirklich wichtigen Entscheidungen; sonst sinnvolle
  Annahme treffen und hier unter „Annahmen“ notieren.

## Als Nächstes

3. **Kalkulation nutzt Arbeitsplätze:** Arbeitsgang wählt einen Arbeitsplatz; Stundensatz
   kommt aus dem Stamm (übersteuerbar). Gespeicherte Kalkulationen in der Oberfläche:
   Liste, öffnen, bearbeiten, speichern, kopieren.
4. **Designsystem-Nachträge:** fehlende Tokens (Zellenpadding 5/8, 6/8, Ergebnis 15/22,
   Badge 11/16) in tokens.json und README; Widerspruch „Einheit in jeder Zelle“ im
   Brand Book auflösen (Beträge mit €, wie die Komponenten).
6. **Materialkalkulation Blech:** Tafelformate, Dichte, Zuschnitt/Verschnitt,
   Restblechbewertung; Materialstamm mit Preisen.
7. **Technologiedaten Laser/Kanten:** Schneidzeit aus Konturlänge, Einstichen und Dicke;
   Biegezeit aus Anzahl Biegungen und Teilegröße – als Vorschlag für te.
8. **Kunden und Angebot (Vertrieb):** Kundenstamm, Anfrage, Angebot mit Positionen aus
   Kalkulationen und Staffeln, PDF.
9. **Auftrag und Arbeitsplan:** Angebot → Auftrag, Arbeitsplan aus der Kalkulation.
10. **Terminierung und Plantafel (Phase 2):** Durchlaufterminierung rückwärts/vorwärts mit
    Übergangszeiten, Belastung je Arbeitsplatz gegen Kapazität, Plantafel mit Drag & Drop.
11. **Lieferschein und Rechnung** (XRechnung/ZUGFeRD).
12. **Installer und Update** für Einzelplatz und Server.

## Aus der Nutzung

- Arbeitsplatz: Kapazitätsvorschau zeigt erst nach dem Sichern den neuen Stand (live rechnen).
- Betriebskalender: Landesfeiertage je Bundesland, 24./31.12. und halbe Tage vorschlagen.
- Schichtmodelle bearbeiten (bisher nur anlegen/löschen; API kann PUT).
- Arbeitsplatzliste: gesperrte ausblenden/filtern.
- Kapazität je Arbeitsplatzgruppe und Woche als Übersicht (Vorstufe Plantafel).

## Annahmen

- Kapazität je Tag = Schichtstunden ohne Pausen × Plätze × Nutzungsgrad, kaufmännisch auf 2 Stellen; Wochen summieren die gerundeten Tage.
- Schicht über Mitternacht zählt zum Beginntag. Arbeitsplatznummer nach dem Anlegen nicht änderbar.
- Gruppen und Schichtmodelle pflegt die Transaktion OP4A, den Betriebskalender SCAL.

## Erledigt

- 2026-12-21 `eb102bd` Arbeitsplatzstamm mit Kapazitäten (Modul Fertigungsplanung, CR01/CR02/OP4A/SCAL); Plan: Plantafel in Phase 2.
- 2026-12-21 `eb8d63c` Mutationsscore Kalkulation 98 % (31 neue Testmethoden).
- 2026-12-21 `c0beed1` Portable Testversion (ZIP mit PostgreSQL-Laufzeit), Release testversion-0.1.0-1.
- 2026-12-20 `5afbbe4` Projektgerüst: Kern, Kalkulation, Datenbank, Oberfläche, Prüfstufen, CI.
