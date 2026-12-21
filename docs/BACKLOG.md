# Backlog

Arbeitsliste für die selbstständige Entwicklung. Oben steht, was als Nächstes kommt.
Jeder Punkt gilt erst als erledigt, wenn die Prüfstufen grün sind (`npm run test:all`,
`tools-dotnet/freigabe.ps1`), committet und gepusht ist. Erledigtes wandert mit Datum
und Commit nach unten.

Regeln:
- **Selbst nutzen:** Nach jedem größeren Punkt TW-ERP im Browser in der Rolle eines
  Kalkulators oder Arbeitsvorbereiters bedienen (realistische Aufgabe, Demomandant 900).
  Was hakt oder fehlt, kommt als neuer Punkt in diese Liste (Abschnitt „Aus der Nutzung“).
- **Fachliche Vorgaben des Nutzers:** Arbeitsplätze legt der Anwender selbst an; daraus
  ergeben sich die Kapazitäten. Die Plantafel kommt schon in Phase 2.
- Rückfragen an den Nutzer nur bei wirklich wichtigen Entscheidungen; sonst sinnvolle
  Annahme treffen und hier unter „Annahmen“ notieren.

## Als Nächstes

1. **Plan nachziehen:** Plantafel nach Phase 2 verschieben, Arbeitsplatzstamm mit
   Kapazitäten als eigenen Baustein im Plan (Claude Docs) und in der Roadmap.
2. **Arbeitsplatzstamm (Modul Fertigungsplanung/AV):** Arbeitsplätze und Arbeitsplatzgruppen
   anlegen, ändern, sperren: Nummer, Bezeichnung, Gruppe, Kostenstelle, Maschinenstundensatz
   und Lohnstundensatz, Anzahl paralleler Plätze, Nutzungsgrad, Schichtmodell
   (Schichten je Wochentag mit Uhrzeiten und Pausen), Betriebskalender (Feiertage,
   Betriebsurlaub). Daraus: Kapazität in Stunden je Tag/Woche. Persistenz, API, Oberfläche
   (Liste + Detail, Transaktion /nCR01 o. Ä.), Demodaten (Laser, Kantpresse, Schweißplatz,
   Entgraten, Drehen, Fräsen).
3. **Kalkulation nutzt Arbeitsplätze:** Arbeitsgang wählt einen Arbeitsplatz; Stundensatz
   kommt aus dem Stamm (übersteuerbar). Gespeicherte Kalkulationen in der Oberfläche:
   Liste, öffnen, bearbeiten, speichern, kopieren.
4. **Designsystem-Nachträge:** fehlende Tokens (Zellenpadding 5/8, 6/8, Ergebnis 15/22,
   Badge 11/16) in tokens.json und README; Widerspruch „Einheit in jeder Zelle“ im
   Brand Book auflösen (Beträge mit €, wie die Komponenten).
5. **Mutationsscore .NET** (Kalkulation) auf mindestens 80 %.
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

(noch leer)

## Annahmen

(noch leer)

## Erledigt

- 2026-12-20 `5afbbe4` Projektgerüst: Kern, Kalkulation, Datenbank, Oberfläche, Prüfstufen, CI.
