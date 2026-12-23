# Welle 6: `preise` Paket 2 „Zuschnitt und Regeln“

Grundlage: [Konzept Verkaufspreise](konzepte/preise.md), Abschnitte 6, 7 und 12. Alle Beträge und Sätze in den Demodaten sind erfunden; wirkliche Zuschläge pflegt der Betrieb in OVK1.

## Gebaut

- **Zuschnitt nach Maß (VK33):** Werkstoff, Sorte, Maße, Menge. Bezahlt wird das Gewicht der Platte, aus der der Zuschnitt entsteht; Hobeln ist im Preis enthalten. Abtrag, fertiges Gewicht, ganze Zuschnitte und freie Plätze stehen
  daneben, darunter die Belegzeilen, als wäre es ein eigener Auftrag.
- **Matrix (VK11 bis VK13):** Material mal Dicke, Pfeile und Enter, F2 für Staffel und Mindestpreis, Einfügen aus einem Tabellenprogramm.
- **OVK1:** Rundungsstufe, Verhalten unter dem Mindestauftragswert (auffüllen oder Pauschale), Zuschläge je Kunde und Preisgruppe. Ersetzt den Dialog „Einstellungen“ in VK12.
- **Mindestpreis** je Preiszeile und Position.
- **Interner Hinweis „größere Menge kostet weniger“** mit einem Klick zum Übernehmen (Zusatz vom 23.12.2026).

## Für das Angebot

`Belegregeln.Mengenvorteile` liefert je Position höchstens einen Hinweis (Menge, Gesamtpreis, Ersparnis), geprüft am ganzen Beleg. Das Angebot gibt `Preisergebnis.Position` ohnehin an `BelegregelnAsync` weiter; zur Anzeige genügt es,
die Liste zu lesen. An `preise` ist dafür nichts zu ändern.

- Nur auf dem Bildschirm zeigen, nie in Belegzeile, Rechenweg des Dokuments oder PDF.
- Gibt das Angebot einen Nachlass, rechnet es `Groessere` (Gesamtpreis und Ersparnis) mit um. Bei einem von Hand gesetzten Preis leert es die Liste. Passen die Beträge nicht zum Positionswert, zeigt die Auskunft nichts.

- **Ware:** `Preisergebnis.Ware` beschreibt den Zuschnitt für die Belegposition: Werkstoff, Sorte, Farbe, Neuware oder Rezyklat, Endmaß mit Dickentoleranz, Oberfläche, Kanten, Stückzahl, Fläche und Gewicht je Stück, dazu `Text` als
  fertige Zeile. Auch Standardzuschnitte liefern sie. Ein leeres Feld heißt „nicht festgelegt“; das Angebot lässt es offen oder fragt, es setzt nichts ein.
- Das Gewicht je Stück ist das nach dem Hobeln. Bezahlt wird das Gewicht davor (`Zuschnittangabe.KgJeZuschnitt`).

## Annahmen

1. Gibt es mehrere Sorten oder Farben, fragt die Auskunft nach; sie wählt nie selbst. Ohne passende Platte im Stamm muss die Dicke vorgegeben werden.
2. Kommt eine pressblanke Platte in der gewünschten Dicke infrage, fragt die Auskunft nach der Oberfläche, auch wenn es nur die pressblanke gibt. Zwischenstärken sind immer gehobelt. Über 10 mm Abtrag gibt es eine Warnung, keine Sperre.
3. Die Regel eines Kunden geht jeder allgemeinen vor, auch einer genaueren; 0 heißt ausgenommen.
4. Beträge stehen in Euro. In anderer Währung gibt es statt des Zuschlags einen Hinweis.
5. Bei Warenwert 0 wird nicht aufgefüllt.
6. Der Materialteuerungszuschlag gilt nicht für kalkulierte Teile. Zuschnitt- und Hobelpauschale gelten nur zu Preisen der Preisgruppe, nicht zu einem eigenen Stückpreis.
7. Der Mengenhinweis entfällt auch, wenn Zuschläge je kg den Vorteil aufheben, nicht nur beim Auffüllen. Gesamtpreis und Ersparnis stehen vor Zuschlägen und Mindestauftragswert.
8. Beim Zuschnitt mit mehreren Teilen nennt der Hinweis die kleinste Zahl von Teilen, die den zusätzlichen Zuschnitt braucht.
9. Bei „Pauschale“ prüft der Hinweis nur den Beginn jeder Staffelstufe. Er kann dann fehlen, obwohl eine Menge mitten in der Stufe günstiger wäre; falsch ist er nie.
10. Gibt es dieselbe Platte als Neuware und als Rezyklat, nimmt die Auskunft Neuware und nennt es im Text.
11. Dickentoleranz und Kanten sind freiwillig; ohne Angabe steht „Nicht festgelegt“ da. Sie ändern den Preis nicht.
12. Ob der Hinweis erscheint, kann einem Leser ohne Recht auf Konditionen einen Rückschluss auf den Mindestauftragswert geben; der Betrag selbst bleibt verborgen.

## Funde

- `ListenendpunktTests` ist in diesem Zweig rot: Für `/api/kalkulation/{id}/freigabevorschau` fehlt die Begründung. Auf dem Hauptzweig ist das mit `3ad5e4d` behoben und kommt beim Zusammenführen mit.
- Die Bildvorlagen `preise-einstellung-light/dark` werden nicht mehr gebraucht (der Dialog ist in OVK1 aufgegangen) und können beim Zusammenführen weg.

- Wer in ein Werkstofffeld tippt, bevor die Werkstoffe geladen sind, verliert die Eingabe. Aufgefallen in Oberflächentests unter Last, vermutlich in der gemeinsamen `Auswahlliste`; hier nicht geändert, die Tests warten auf die Liste.
- `aufgaben-startseite-light` war einmal rot, weil zwei gleich fällige Aufgaben die Plätze tauschten; im zweiten Lauf grün. Der Sortierung fehlt vermutlich ein eindeutiges letztes Merkmal.

## Testrunde als Vertrieb

Fünf Zuschnitte für Kunde 100001 nacheinander in VK33, Eingaben gezählt:

| Zuschnitt | Preis | Eingaben |
|---|---|---|
| PE1000 REIN 1.000 × 500 × 20, 4 Stk | 60,45 €, Position 241,80 €, aufgefüllt um 8,20 € | 6 Felder, 4 Klicks |
| dasselbe in 18 mm (Zwischenstärke) | wie zuvor, 2 mm Abtrag genannt | 1 Feld |
| 600 × 400 × 20, 10 Stk | 29,02 €, Position 290,20 € | 4 Felder |
| 400 × 400 × 20, 33 Stk | 19,34 €, Position 638,22 € | 2 Felder |
| PE500 1.000 × 500 × 20, 2 Stk | 34,20 €, Position 68,40 €, aufgefüllt um 181,60 € | 4 Felder |

Zusammen 17 Felder und 4 Klicks. Die Werte bleiben stehen, deshalb kostet nur der erste Zuschnitt mehr.
Gezählt vor dem Feld „Oberfläche“; seitdem kommt beim ersten Zuschnitt eine Auswahl dazu (nicht neu gezählt).
