# Welle 6: Verträge (Paket V) und Angebot Paket 1

Stand 23.12.2026, Zweig `welle6/angebot`. Beim Zusammenführen ins Backlog übernehmen und löschen.

## Gebaut

- **V:** `IAnfragemappe`; `KalkulationInfo` mit Partnernummer, Lieferzeit, Preisstand, Einsatzgewicht und ungerundetem Verkaufspreis; `KundeInfo` mit Ansprechpartnern und
  Betreuer, Bedingungen mit Belegtext. Alles zusätzlich, bestehende Nutzer unverändert, keine Migration.
- **1:** Modul `angebot` (Schema, API, `VA21`–`VA23`, Knopf in `KA22`, Kachel): Umfang wie im Konzept, Abschnitt 13. Eine Migration `Anfang`.
- Gemeinsame Dateien: `TwErp.slnx`, Host (`Program.cs`, `csproj`), `KalkulationVertrag`, `Kalkulationsnachweise`, `KalkulationModule`, `PartnerVertrag`, `PartnerAuskunft`, Oberfläche (`App`, `router`, `pfad`,
  `zuletzt`, `protokoll`, Startseite, `AnfragePage`, `ModulePage`, `lib/api`, `app.css`), Architekturtests, `DruckDatenbankTests`
  (Testobjekt ersetzt jetzt das echte Angebot), `a11y.spec`, `app.spec` und 14 vorhandene Bildvorlagen (Startseite, SM01, KA22).

- **Angaben zum Artikel** an jeder Position, höchstens drei Zeilen: Werkstoff (Kurzname und Nummer) mit Oberfläche laut Zeichnung · Zeichnung mit Index und Kunden-Sachnummer · Gewicht je Stück. Stand beim
  Übernehmen, am Angebot änderbar. Fehlt Zeichnungsnummer, Werkstoff oder Oberfläche, steht das unter „Vor dem Ausgeben“; gesperrt wird noch nichts, im PDF fehlt die Angabe einfach.

## Annahmen

1. Ein Angebot entsteht nur aus einer Anfrage (ohne Anfrage: Paket 2). Ein zweites zur selben Anfrage nur nach Rückfrage.
2. Preiseinheit: die kleinste, bei der das Runden weniger als 0,05 % ausmacht, nie größer als die Menge.
3. Bei neuer Kalkulationsversion wirkt ein Nachlass in % auf den neuen Preis, ein Preis von Hand bleibt stehen. Übernommen wird erst auf Klick.
4. Eine nicht kalkulierte Menge bekommt keinen geschätzten Preis und hält das Ausgeben an.
5. Nicht machbare Positionen stehen als Text im Angebot („bieten wir nicht an“); der Grund bleibt intern.
6. Endbetrag nur mit Schalter und nur im Steuerfall „Inland“.
7. Stammsatzsperre hält Anlegen und Ausgeben an; die Auftragssperre warnt, und das Protokoll vermerkt es.
8. Ohne `druck` oder `dms` lässt sich ein Angebot ausgeben, dann ohne PDF.

9. Beim Werkstoff gilt der Text der Zeichnung. Die Nummer aus dem Stamm kommt nur dazu, wenn der Text genau diesen Werkstoff nennt („42CrMo4+QT (1.7225)“, aber „C45E“ ohne die Nummer von C45).
10. Eine Baugruppe braucht keinen Werkstoff, ihre Oberfläche schon. Freie Positionen ohne Zeichnung gelten als Leistung, ihnen fehlt nichts.
11. Wechselt mit einer neuen Kalkulation der Index, kommen die Angaben neu aus der Anfrage; sonst bleiben sie stehen.

## Bis Paket 3 nicht gesperrt

Freigabegrenzen (10.000 €, 5 % Nachlass) stehen als Hinweis am Angebot und in der Rückfrage beim Ausgeben; `freigabe.sperrt` ist immer `false`. Es gibt noch kein „Abgelaufen“ als Status, kein Nachfassen,
keine Annahme und Absage, keine Ereignisse. Die Mappe wird von Hand auf „Angeboten“ gesetzt.

## Offen

- Seite für die Einstellungen (nur API); englischer Beleg; „E-Mail vorbereiten“ (Paket 4).

## Zusammenführen mit `firmendaten`

Nur `Belegausgabe.Aus` (`src/Modules/Angebot/TwErp.Angebot/Persistenz/Belegausgabe.cs`) liest ein `Druckergebnis`. Dort ersetzen und `Ersatzname` löschen:

```csharp
public static Belegausgabe Aus(Druckergebnis e, Beleg b) => new(e.Pdf, e.Pruefsumme, e.Dateiname ?? "", e.Demobeleg,
    [.. e.Fehler.Select(f => new Belegmangel(f, e.Fehlend.FirstOrDefault(x => f.Contains(x.Bezeichnung, StringComparison.Ordinal))?.Sprungziel))]);
```

- Alles dahinter steht: Der Name geht in Ablage und Vorschau, `Demobeleg` wird an der Version gespeichert (Spalte in `Anfang`) und beim Ausgeben gemeldet, die Ablehnung zeigt jede fehlende Angabe
  einzeln mit Link.
- Tests mit dem Namen `Angebot_<Nummer>.pdf` bekommen im Demomandanten den Zusatz `DEMOBELEG_`: `e2e/angebot.spec.ts`. Tests, die endgültig ausgeben, brauchen dort vollständige Firmendaten.
- Der Textbaustein `ANG-KOPF` (`DruckDemodaten`, Modul `druck`) sagt weiter „freibleibend“ (englisch „subject to confirmation“), auch im Stand von `firmendaten`. Das widerspricht „gültig bis“ und gehört dort
  geändert; die Demoangebote hier sagen es nicht mehr.

## Nächste Welle: Belegangaben (`docs/konzepte/belegangaben.md`)

Alles liegt hinter `IPositionsangaben` in `src/Modules/Angebot/TwErp.Angebot/Persistenz/Positionsangaben.cs` (Übernehmen, Zeilen, Fehlend). Der gleichnamige Vertrag aus `material` ersetzt die Klasse
`Zeichnungsteilangaben`; die Spalten `artikelart`, `werkstoff`, `oberflaeche`, `gewicht_kg` an der Position halten den Stand von damals. Fertigungsteile nach „Werkstoff laut Zeichnung“ und zugeordnetem
Werkstoff unterscheidet erst der Katalog.

## Funde

- `ListenendpunktTests` ist im Ausgangsstand 4753e47 rot (`/api/kalkulation/{id}/freigabevorschau` ohne Eintrag); behoben erst in 3ad5e4d.
- Auch beim Kalkulieren aus einer Anfrage mit Stammkunden entsteht keine Partnerzuordnung zur Kalkulation; `KalkulationInfo.Partner` liest die Nummer deshalb ersatzweise aus der Anfrage.
- **Entwicklungsdatenbank, Schemas ohne Präfix:** Ein Teststart am 23.12.2026 lief versehentlich ohne `TW_E2E_SCHEMA`. Er hat dort `druck/Initial`, `partner/Mindestauftragswert` und
  `kalkulation/Fremdleistungen` angewandt und brach dann an `kalkulation.partnerzuordnung` ab („existiert bereits“): Der Bestand kennt die Migration unter der alten Kennung `20261223035150`, der Code unter
  `20261223045411`. Demodaten wurden nicht zurückgesetzt, nichts wurde zurückgenommen. Bis das bereinigt ist, startet der Host ohne Präfix nicht.
