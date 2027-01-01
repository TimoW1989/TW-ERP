# Welle 20: Rahmen und Abruf (Modul `auftrag`, Paket 5)

Grundlage: `docs/konzepte/auftrag.md` (Wege D und E, Abschnitte 7, 13 und 14 mit Beispiel 13, Frage 4). Der Kunde vereinbart eine Gesamtmenge zu einem festen Preis für eine Laufzeit und ruft davon nach und nach ab.

## Umfang

| Teil | Was er tut |
|---|---|
| Rahmen anlegen (`VA41`) | aus einem angenommenen Angebot mit einem Klick oder frei für einen Kunden: Gesamtmenge, Preis, Laufzeit, Mindestabrufmenge je Position. Ohne Termine |
| Rahmen ändern, anzeigen (`VA42`, `VA43`) | Liste mit Rest und Ende der Laufzeit; am Rahmen Vereinbart, Abgerufen, Geliefert, Rest und alle Abrufe |
| Abruf | eigener Auftrag. Er beginnt am Rahmen („Abruf“), in `VA01` unter „Laufende Rahmen“, am Kunden (`BP03`) oder mit `VA01 <Rahmennummer>` im Kopffeld. Ware, Preis, Bedingungen und Anschriften kommen aus dem Rahmen, die Schreibmarke steht in der Menge |
| Rest | rechnet während der Eingabe mit. Über dem Rest, außerhalb der Laufzeit oder unter der Mindestabrufmenge fragt das Programm nach dem Grund |
| Verlängern | in den letzten 30 Tagen und nach dem Ablauf mit einem Klick, das neue Ende ist vorbelegt. Es entsteht die nächste Fassung der Auftragsbestätigung |
| Aufgabe „Rahmen läuft aus“ | an den Betreuer, 30 Tage vor dem Ende, solange noch etwas übrig ist; Verlängern oder Ausschöpfen erledigt sie |
| Neuer Auftrag für ein Teil im Rahmen | `VA01` sagt es und bietet den Abruf an, damit der vereinbarte Preis nicht übersehen wird |
| Fertigung | Der Rahmen löst nichts aus und steht nicht unter „Ohne Fertigungsauftrag“. Der bestätigte Abruf läuft wie jeder Kundenauftrag |

## Klicks (gemessen in `e2e/rahmenauftrag.spec.ts`)

| Ablauf | Klicks | Felder |
|---|---|---|
| Abruf vom Rahmen aus, angelegt und bestätigt | 2 | 1 (Menge), mit Abrufnummer und Grund 3 |
| Rahmen verlängern | 1 | 0 |

## Tabellen und Schnittstellen

- Neue Spalten: `auftrag.auftrag.abrufnummer`, `.abrufgrund`, `.mindermenge_je_abruf`, `.abrufsuche` (Suchspalte), `auftrag.position.mindestabruf`. Nur dazugekommen, vorhandene Aufträge bleiben unverändert.
- `GET /api/auftrag/rahmen?partner=` (laufende Rahmen, je Ware eine Zeile, höchstens 200), `POST /api/auftrag/auftraege/{nummer}/verlaengern`, `art=Rahmen` in der Liste. Einzelheiten in [Entwicklung](ENTWICKLUNG.md).

## Entscheidungen

| Punkt | Entscheidung und Grund |
|---|---|
| Rest | Menge minus alle nicht stornierten Abrufe, auch erst erfasste. Er wird nie gespeichert, sondern jedes Mal gerechnet; so kann er nicht falsch stehen bleiben. Storno, Kürzung und Löschen geben die Menge von selbst zurück |
| Mehr als vereinbart und Freigabe | Was ein Abruf über den Rahmen hinaus holt, hat niemand vereinbart. Dieser Teil zählt in der Freigabe wie ein eigener Preis gegen den gefundenen; sonst ginge eine große Menge zum Nachlass eines kleinen Rahmens hinaus. Freigeben darf nicht, wer den Preis im Rahmen oder die Menge eingetragen hat |
| Rahmen ändert sich, während ein Abruf erfasst ist | Neuer Preis und neuer Index gelten nach dem nächsten Sichern des Abrufs; bis dahin lässt er sich nicht bestätigen |
| Gleichzeitige Abrufe | Eine Sperre je Rahmen: Der zweite rechnet erst, wenn der erste gesichert ist. Keiner bekommt den Rest doppelt |
| Mehr als der Rest | geht mit Grund, der Rest wird sichtbar negativ. Ein Verbot würde den Kunden auf einen Auftrag ohne vereinbarten Preis schieben |
| Grund für den Abruf | auch bei Eingang außerhalb der Laufzeit und unter der Mindestabrufmenge. Der ganze Rest darf immer abgerufen werden, auch wenn er kleiner ist. Den Grund sieht nur, wer Preise sieht: Er kann eine Absprache über Geld enthalten |
| Mindestabrufmenge statt Mindestauftragswert | wie in Frage 4 entschieden. Der Mindermengenzuschlag gilt je Abruf nur mit dem Haken am Rahmen, ab Werk ohne |
| Preis | immer der des Rahmens (Rang 0), am Abruf nicht änderbar. Ändert sich der Preis im Rahmen, muss ein noch nicht bestätigter Abruf ihn mit einem Klick übernehmen; bestätigte behalten ihren |
| Eine Ware je Abruf | dazu Textpositionen. Mehrere Waren sind mehrere Abrufe; Rest, Termin und Storno bleiben damit eindeutig |
| Bestellung als PDF | Fehlt sie, fragt nur der Rahmen danach. Der Vertrag liegt dort; jeder Abruf kostete sonst einen Klick mehr |
| Prüfungen | Preisfreigabe und Angaben für den Beleg einmal am Rahmen; Freigabe des Artikels, Beistellung, Erstmuster und Termin bei jedem Abruf, denn erst dann wird gefertigt |
| Status | Erfasst, Bestätigt, Ausgeschöpft (Rest höchstens null), Abgelaufen; er ergibt sich aus Menge und Tag, niemand setzt ihn |
| Vorzeitig beenden | „Ändern“ und die Menge auf das Abgerufene kürzen oder die Laufzeit verkürzen. Weniger als abgerufen geht nicht, und eine Position mit Abrufen lässt sich nicht stornieren |
| Laufzeit | vorbelegt mit einem Jahr ab Eingang; Verlängern schlägt noch einmal ein Jahr vor |
| Doppelte Bestellnummer | Abrufe tragen meist die Nummer des Rahmens. Innerhalb desselben Rahmens fällt deshalb nur dieselbe Abrufnummer auf, ohne Abrufnummer dieselbe Menge zum selben Tag |
| `VA05` | zeigt Rahmen mit Rest und Laufzeit neben den Aufträgen; ausgeschöpfte und abgelaufene nur in `VA42` und `VA43` |

## Lücken

1. **Einmalkosten am Rahmen** (z. B. ein Werkzeug) stehen im Rahmen und in seiner Bestätigung, aber in keinem Abruf. Wann sie berechnet werden, entscheidet sich mit `faktura`. Empfehlung: mit dem ersten Abruf.
2. **Mindestabrufmenge und Mindermengenzuschlag** lassen sich nach der Bestätigung nicht mehr ändern. Empfehlung: erst bauen, wenn es jemand braucht; bis dahin einen neuen Rahmen anlegen.
3. **Lieferplan des Kunden** (viele Abrufe in einer Datei) wird nicht eingelesen. Empfehlung: mit den Anbindungen.
4. **Zu große Gesamtmenge:** Wer einen Rahmen über mehr anlegt, als der Kunde braucht, bekommt den Staffelpreis der großen Menge, und die Abrufe behalten ihn, auch wenn der Kunde wenig abruft. Empfehlung: eine Auswertung „abgerufen gegen vereinbart“ zum Ende der Laufzeit, keine Sperre.
5. **Zu wenig geliefert und erledigt:** Was ein Abruf weniger liefert und trotzdem erledigt ist, geht nicht an den Rahmen zurück. Soll es zurück, den Rest des Abrufs vorher stornieren.

Kein Fall ist „Ändern ohne Preisrecht“: Das Recht, Aufträge zu ändern, setzt das Recht voraus, Preise zu sehen.

## Für die Release-Notizen

- **Was ist nach dem Update zu tun?** Nichts Pflichtiges. Laufende Rahmenverträge legt der Vertrieb in `VA41` an, am besten mit der Menge, die noch offen ist, und dem Ende der Laufzeit.
- **Rahmen (`VA41`, `VA42`, `VA43`):** Gesamtmenge, Preis und Laufzeit vereinbaren, danach abrufen. Der Rest steht immer dabei.
- **Abruf:** „Abruf“ am Rahmen, Menge eintragen, fertig. Der Preis kommt aus dem Rahmen. Ist der Abruf größer als der Rest, fragt das Programm nach dem Grund.
- **Rahmen läuft aus:** 30 Tage vorher kommt eine Aufgabe; ein Klick verlängert.
- **Neuer Auftrag:** Gibt es für das Teil einen laufenden Rahmen, sagt es das Programm.
