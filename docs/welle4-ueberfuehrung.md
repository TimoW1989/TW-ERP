# Welle 4: Überführung und CSV-Import (Partner, Paket 3)

Stand 23.12.2026, Zweig `welle4/ueberfuehrung`. Beim Zusammenführen ins Backlog bzw. Konzept übernehmen und löschen.

## Gebaut

- **BP09 „Kunden zuordnen“:** Kundennamen aus Artikeln, Vorartikeln, Betriebsmitteln, Kalkulationen und Anfragen, Schreibweisen gruppiert, Vorschläge mit Grund, Vorschau, Ausführen, Läufe mit Rücknahme, neuer Partner direkt aus dem Namen.
- **Konflikt Kunde + Zeichnung:** beide Artikel nebeneinander, ein Mensch wählt den gültigen; der andere wird gesperrt mit „Ersetzt durch“. Zusammengelegt wird nichts.
- **Partnernummer an Belegen:** neue Erfassungen in MM01/MM02, MM05, CF01/CF02, KA01/KA02 und KA21 speichern sie; darunter stehen Sperre und „kein Rezyklat“. Freitext bleibt.
- **BP08 „Partner einlesen“:** CSV mit Vorschau, Fehlern je Zeile, Dublettenprüfung, gemerkter Spaltenzuordnung, Vorlage, Protokoll der Läufe. Eigenes Recht `partner.import.ausfuehren` (Administrator, Vertrieb).
- **Nicht gebaut:** Kundenblatt (Paket 4). Es braucht einen Erweiterungspunkt und Abschnitte in fünf Modulen und gehört in eine eigene Welle.

## Migrationen (alle additiv)

| Schema | Migration | Inhalt |
|---|---|---|
| `kalkulation` | `Partnerzuordnung` | **eine neue Tabelle** `partnerzuordnung`, keine bestehende Tabelle berührt. Bei zweiter Migration im selben Schema: Modellabbild neu erzeugen |
| `material` | `Partnerzuordnung` | Spalten `partner`, `partner_lauf`; der eindeutige Index Kunde + Zeichnung gilt nur noch ohne Partnernummer, dazu einer mit Partnernummer; zwei Suchindizes |
| `ressourcen` | `Partnerzuordnung` | Spalten `partner`, `partner_lauf` am Betriebsmittel |
| `partner` | `Ueberfuehrung` | `zuordnungslauf`, `zuordnungszeile`, `importlauf`, `importzuordnung` |

## Gemeinsame Dateien

- Kern: `Objekte/Partnerbezug.cs` (erweitert, `IPartnerverzeichnis` und `Partnerangabe` neu), `Kernel.Data/Partnertraeger.cs` (neu).
- Modul `kalkulation`: neu nur `Persistenz/Partnerbezug.cs`; Registrierung in `KalkulationModule.cs` (3 Stellen) und `KalkulationDbContext.cs` (1 Zeile), dazu Migration und Modellabbild.
- Oberfläche: `App.tsx`, `lib/router.ts`, `styles/app.css` (am Ende), `pages/KalkulationPage.tsx` (3 Stellen), `components/kalkulation/Kalkulationskopf.tsx` (eine Eigenschaft), `…/Teilzeile.tsx` (1 Zeile), `lib/kalkulationFormular.ts` (1 Feld).
- Tests: `EndpunktschutzTests`, `ListenendpunktTests`, `RessourcenUmzugDatenbankTests`, `e2e/a11y.spec.ts`, `e2e/rahmen.spec.ts`.

## Annahmen

1. **Import darf der Vertrieb**, zuordnen nur der Administrator (Tabelle im Konzept). Beides lässt sich in PFCG anders verteilen.
2. **Vertrieb und Konflikte:** Klären verlangt `material.artikel.aendern`. Wer zuordnet, ohne Artikel ändern zu dürfen, sieht den Konflikt, aber keinen Knopf.
3. **Bekannte Namen an neuen Vorartikeln:** Nennt eine Anfrage nur den Namen, trägt der neue Vorartikel die Nummer, wenn der Name schon eindeutig zugeordnet oder genau ein Kurzname ist. Der Hinweis steht am Ergebnis, abschaltbar in SM36 (`material.kunde.zuordnen`). Vorhandene Artikel ändert das nie.
4. **Bestandskunden** legt der Import als Interessent an; „vollständige gleich aktiv anlegen“ ist ein bewusster Haken.
5. **Gleich heißt gleich:** dieselbe Buchungsnummer oder derselbe Name am selben Ort. Alles Ähnliche (anderer Ort, gleiche USt-IdNr., gleiche Telefonnummer, ähnlicher Name bei gleicher PLZ) ist ein Prüffall und bleibt ohne Entscheidung aus.
6. **Rücknahme** hebt nur die Zuordnung auf. Ein zum Klären gesperrter Artikel bleibt gesperrt (eigene, begründete Entscheidung; aufheben in MM02).

## Funde

- `Namensform.Falten` warf bei Emojis: Ein Partner mit einem im Namen ergab 500. Behoben, Test ergänzt.
- `Aenderungsprotokoll.Erfassen` vergleicht je Sichern alle Sätze miteinander (quadratisch). 5.000 Partner in einem Sichern brauchten über eine Minute; Import und Zuordnung sichern deshalb in Portionen innerhalb einer Transaktion. Der Kern selbst ist unverändert.
- Heißen zwei Partner gleich, wählte der Kundenname den zuletzt geladenen. Jetzt steht die Nummer mit in der Auswahl.

## Offen

- `Listenuebernahme.cs` (Kalkulation) gibt die Partnernummer der Anfrage nicht weiter, weil dort in dieser Welle nur eine eigene Datei erlaubt war. Annahme 3 fängt das ab, außer zwei Partner haben denselben Kurznamen; dann steht der Name in BP09. Eine Zeile: in `Auftrag(…)` `Partner = kopf.Partner` setzen, ebenso `BekannteAsync` um die Nummer erweitern.
- Fremdleistungspreise und Fremdarbeitsgänge nennen Lieferanten weiter als Text; BP09 kann sie aufnehmen, sobald das Modul sie über `IPartnerbezug` mit Bezug „Lieferant“ meldet.
- Eigentümer an Chargen gibt es im Modell noch nicht (Konzept, Abschnitt 1).
