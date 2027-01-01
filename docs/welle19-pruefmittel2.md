# Welle 19: Interne Kalibrierung (Modul `pruefmittel`, Stufe 2)

Grundlage: [Prüfmittel](konzepte/pruefmittel.md) (5.2, 6.3, 9 Stufe 2), aufgebaut auf [Welle 17](welle17-pruefmittel.md). Nicht gebaut sind die Stufen 3 bis 5: Ausgabe und Sendung, Rückwirkungsprüfung und Intervallvorschlag, Prüfmittel am Messwert.

## Ablauf (PM11)

Prüfmittel scannen → Normal scannen → Temperatur und je Messpunkt den abgelesenen Wert → „Abschließen“ → Etikett. Zwei Klicks und je Messpunkt eine Zahl, gezählt in `e2e/messprotokoll.spec.ts`. Fällt etwas durch: justieren, „Justiert“, alles noch einmal messen; die vorgefundenen Werte bleiben stehen.

## Tabellen (Schema `pruefmittel`)

| Tabelle | Neu |
|---|---|
| `pruefmittel`, `pruefmitteltyp` | Plan: Messpunkte (Soll, eigene Grenze, Stück oder Stelle), Regel, Messunsicherheit, Temperatur, Luftfeuchte, geforderte Normale |
| `kalibriervorgang` | dieselben Vorgaben als Kopie vom Beginn der Messung, dazu Temperatur, Luftfeuchte, justiert, Entscheidungsgrund; Status `InArbeit` |
| `messwert` | je Messpunkt Soll, Grenze, vorgefunden, hinterlassen |
| `verwendetes_normal` | Normal mit Kalibrierung, Zeugnis, Labor und Frist als Kopie |

Die Migration ändert nichts an Vorhandenem. Vorhandene Prüfmittel haben noch keine Messpunkte und stehen in PM05 unter „Angaben fehlen“; Typen ab Werk bringen welche mit.

## Entscheidungen

| Punkt | Entscheidung und Grund |
|---|---|
| Urteil | rechnet nur der Server, dezimal. Ein zweites Regelwerk im Browser könnte abweichen. Jeder Wert geht mit der Eingabetaste hinaus, das Urteil kommt mit der Antwort |
| Beginn | mit dem ersten Normal. Vorher ist nichts angelegt; wer nur nachsieht, hinterlässt kein leeres Protokoll |
| Unterbrechen | höchstens ein angefangenes Protokoll je Prüfmittel; jedes Tablet setzt es fort. Ungesendetes liegt im Browser und übersteht Neuladen und fehlende Verbindung |
| Doppelt gesendet | dieselbe Sendung noch einmal ändert nichts. Ein alter Stand bekommt 409; nach „Neu laden“ gilt der fremde Wert, der eigene bleibt, wo dort noch nichts steht |
| Vorgaben | werden beim Beginn kopiert. Spätere Änderungen an Plan, Grenze oder Normal ändern kein Protokoll |
| Normal | muss kalibriert, frei und in der Frist sein, geprüft beim Scannen, Einreichen und Abschließen; maßgeblich ist der Tag der Messung. Eine übersteuerte Frist gilt hier nicht: Ein zweifelhaftes Normal macht alles zweifelhaft, was daran gemessen wurde |
| Normal fällt aus | Sind schon Werte da, lässt es sich nicht austauschen: verwerfen und neu messen. Sonst stünde im Nachweis ein Normal, an dem nie gemessen worden ist. Eine spätere Kalibrierung des Normals gilt nicht rückwirkend |
| Datum | Tag der letzten geänderten Messung, nicht der des Abschlusses |
| Während der Messung gesperrt | verwerfen und neu messen. Sonst gäbe eine Messung von vor dem Sturz das Gerät wieder frei. Das gilt auch, wenn jemand an einem schon eingereichten Protokoll noch einen Wert ändert |
| Meister und Beauftragter | Der Meister misst und gibt zur Bewertung, der Beauftragte schließt ab. Durchgefallenes ist schon mit dem Einreichen gesperrt und bleibt es, auch wenn der Meister weitermisst, Werte ändert oder neu einreicht. Frei macht es nur, wer abschließt (bestanden) oder storniert; die Seite sagt das |
| Durchgefallenes verwerfen | verlangt eine Entscheidung, auch vom Server: sperren (Vorgabe) oder nicht, dann mit Grund, der im Verlauf steht. Es zählt jeder Messpunkt, der vorgefunden oder nach dem Justieren nicht bestanden oder nicht eindeutig ist. Was schon gesperrt ist, bleibt es ohne Frage |
| Tasten am Tablet | „±“ neben jedem Messwert, weil vielen Zifferntastaturen das Minus fehlt; „-“ geht weiter. Rückfragen haben auf dieser Seite dieselben großen Knöpfe |
| Justieren | danach zählen nur neue Werte, und zwar an allen Punkten: Justieren verschiebt meist mehr als den einen |
| Nicht eindeutig (Schutzband) | gilt als nicht bestanden, bis der Beauftragte es begründet |
| Messunsicherheit | bei der einfachen Regel freiwillig mit Hinweis, beim Schutzband Pflicht |
| Temperatur | Pflicht, wenn der Plan eine Vorgabe hat; außerhalb nur Warnung, wie im Konzept |
| Regel | am Typ und am Prüfmittel, keine Einstellung für den ganzen Betrieb: Verlangt ein Kunde das Schutzband, dann für bestimmte Geräte |
| Zum Labor | Was extern kalibriert wird, lässt sich im Haus nur zwischenprüfen |
| Von Hand eintragen | bleibt möglich, auch für Kalibrierungen im Haus, die noch auf Papier stehen |
| Messpunkte im Typ | wandern mit dem Messbereich: 0–25 mm wird bei 25–50 mm zu 25 bis 50. Von Hand geänderte bleiben |
| Punkt in Zahlen | wird abgewiesen, nie gedeutet: „25.001“ kann beides heißen. Das gilt auch für Messbereich, Grenze, Messpunkte und Umgebung am Prüfmittel und am Typ; nur Preis und Monate lesen sich wie sonst im Programm |

## Nach dem Update

1. In `OPM1` je Typ die Messpunkte und das Normal prüfen; die mitgelieferten sind Richtwerte.
2. In `PM05` unter „Angaben fehlen“ bei Prüfmitteln, die im Haus kalibriert werden, „Messpunkte aus dem Typ übernehmen“.
3. Die Normale (Endmaßsatz, Einstellring) mit Zeugnis und Kalibrierdatum anlegen. Ohne ein gültiges Normal beginnt kein Protokoll.

## Offene Punkte mit Empfehlung

Gerechnet wird gegen das Nennmaß des Normals. Bis das Programm sein Istmaß kennt: beim Einstellring das Istmaß als Sollwert des Messpunkts eintragen (geht nur innerhalb des Messbereichs).

1. Messprotokoll als PDF. Empfehlung: erst bauen, wenn ein Kunde es verlangt; PM13 zeigt alles, und das Konzept nennt das Protokoll selbst den Nachweis.
2. Messpunkte vieler vorhandener Prüfmittel auf einmal übernehmen. Empfehlung: nur, wenn der Bestand über etwa 50 Geräte im Haus kalibriert.
