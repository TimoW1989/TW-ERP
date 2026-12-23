# Welle 5: `preise` Paket 1 und Mindestauftragswert

Stand 23.12.2026, Zweig `welle5/preise`. Konzept: [preise.md](konzepte/preise.md); Mindestauftragswert: [partner.md](konzepte/partner.md).

## Gebaut

- **Kern:** `Geldrundung` (kaufmännisch, Stufen 0,01 bis 1,00). `kalkulation` rundet unverändert selbst (Umstellung in Paket 4).
- **Vertrag `material`:** `ArtikelInfo` nennt Sorte, Farbe und Nenndicke.
- **`preise`:** Preislisten mit Versionen, Staffeln, Freigabe und Rückzug, Preisfindung mit Rechenweg, `VK11`, `VK12`, `VK13`, `VK33`, Einstellungen, Demolisten
  500000 bis 500002 (Demowerte, keine Preise eines Betriebs).
- **`partner`:** Mindestauftragswert (netto) am Kunden, Standard des Mandanten in `OBB8` (ab Werk 250 €), Vertrag, Import, Demokunde 100002 mit eigenem Wert 150 €.
- **Launchpad:** Die Kacheln `VK33` und `VK12` stehen in der Gruppe „Kalkulation und Preise“; eine eigene Gruppe brachte bei 1707×960 Seitenscrollen.

Migrationen: `preise` `20261223061112_Anfang`, `partner` `20261223064530_Mindestauftragswert`.

## Regeln, die das Konzept offen ließ

- Es gilt die höchste freigegebene Version mit „gültig ab“ bis zum Stichtag. Ist sie abgelaufen, lebt eine ältere nicht wieder auf; nach einem Rückzug gilt die
  vorige wieder.
- Mehrere Listen gleichen Rangs: spätere Gültigkeit vor höherer Nummer; was der einen fehlt, liefert die nächste.
- Dickengrenzen zählen beidseitig mit. Bereiche sind getrennt oder ineinander, sonst wird abgewiesen; der engste gewinnt.
- Ein gehobelter Zuschnitt wird mit dem Gewicht der Platte vor dem Hobeln berechnet.
- Fremde Währung wird gemeldet, nicht umgerechnet. Die Preisart „Einsatzmaterial“ gibt es im Datenmodell, bedient wird sie erst mit Paket 4.
- Mindestauftragswert: immer in Euro, auch bei Kunden mit anderer Währung. Ein eigener Wert von genau 250 € bleibt ein eigener Wert und folgt dem Standard nicht.

## Entscheidungen aus §13 im Code

| Frage | Stelle | Andere Antwort später |
|---|---|---|
| 1 Kilopreis | Einstellung „Einheit neuer Zeilen“ | nur Einstellung |
| 2 abgelaufenes Kundenblatt | Einstellung | nur Einstellung |
| 3 Bestelleingang | Der Aufrufer übergibt den Stichtag | **keine Einstellung**; entscheidet `auftrag` |
| 4 auffüllen, Betrag am Kunden | Betrag gebaut (`partner`) | **Rechenart und Belegzeile fehlen noch** (Paket 2) |
| 5 Freigabe | Recht, ab Werk Administrator; zweite Person als Einstellung | nur Recht oder Einstellung |

## Funde

- Eine Preisgruppe schützt ihren Werkstoff nicht vor dem Löschen: `material` hat dafür keinen Erweiterungspunkt.
- Wurde ein Kunde durch einen anderen ersetzt, findet die Auskunft Blätter der alten Nummer nur, wenn nach der alten Nummer gefragt wird.
- Die Rolle Vertrieb darf den Kundenstamm schon heute ändern; für das neue Feld war keine Rechteänderung nötig.
- Ein T-Code, der auf die schon offene Seite führt, lädt sie nicht neu (Verhalten der App, älter als dieses Paket).

## Eingaben (Rundgang bei 1280 px)

| Schritt | Eingaben |
|---|---|
| Kundenblatt mit zwei Preisgruppen anlegen (Vertrieb) | 10 Felder, 1 Klick, Tastatur, Strg+S |
| Freigeben (Administrator) | 1 Feld, 2 Klicks, Enter |
| Neue Version ab 01.07.2027 mit zwei neuen Preisen | 4 Felder, 1 Klick, Strg+S |
| Neue Version freigeben | 1 Feld, 2 Klicks, Enter |
| Kundenpreis finden | 4 Felder, 0 Klicks |
