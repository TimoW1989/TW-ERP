# Welle 11: Preise, Suche, Belege (Funde der Testrunde)

## Gebaut

| Nr. | Ergebnis |
|---|---|
| 1 | Partnersuche: genaue Nummer, Nummernanfang, Name, Ort, Rest, Telefon. Treffer nur über das Telefon ist Vorschlag und wird nie mit Enter oder Tab übernommen. Gesperrte stehen mit Grund da und sind nicht wählbar. Artikelsuche ebenso: genaue Nummer zuerst, gesperrte gekennzeichnet. |
| 2 | „Preise neu holen“ auch für Mengen, die noch keinen Preis haben. Gibt es inzwischen einen, steht das statt des alten Grundes da. |
| 3 | Neue Listenversion aus CSV: „Gültig ab“ ist leer und Pflicht, „Gültig bis“ leer. Vor der Freigabe stehen alle abgelösten Versionen da und was danach gilt, auch Lücken. |
| 4, 5 | CSV: eine Meldung je Doppelung mit beiden Zeilen, unbekannte Einheit ist ein Fehler, keine Folgemeldungen, Mindestpreis in der Vorschau, englische Überschriften und Einheiten, „1,234.50“ bei Dezimalpunkt. Mehrdeutiges bleibt ein Fehler. |
| 6 | VK19 nennt den Beginn, wenn er in der Zukunft liegt. |
| 7 | BP02: Das Angebot prüft Sperren bereits. |
| 8 | „SG118“ findet SG-118, SG.118 und SG 118. Maße („2.5“, „60.3x5“) bleiben Maße. |
| 9 | Fläche und Gewicht je Stück mit zwei Stellen, wenn Angabe × Stückzahl die gedruckte Summe ergibt, sonst mit drei. |
| 10 | § 14 UStG nur noch bei Rechnung und Gutschrift. Eine Preisliste braucht nur einen Empfängernamen. |
| 11 | „/n ka31“ wie „/nKA31“. |

## Annahmen

- Kennungen: Getrennt wird, wo Buchstabe und Ziffer aneinanderstoßen oder schon ein Trennzeichen steht. Bis neun Suchmuster je Wort, alle über den Trigramm-Index; ein regulärer Ausdruck läse die ganze Tabelle. Reine Buchstabenwörter und reine Zahlen ohne Trennzeichen bleiben, wie sie sind.
- Ausgegebene Belege ändern sich nicht: Ihr PDF liegt im Dokumentenspeicher und wird nicht neu erzeugt.
- Je Meter bleiben zwei Stellen.

## Offen

- Ändert sich am selben Tag ein schon vorhandener Listenpreis, weist das Angebot nicht darauf hin.
