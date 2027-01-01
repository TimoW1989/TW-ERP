# Welle 20: Ausgabe und Versand (Modul `pruefmittel`, Stufe 3)

Grundlage: [Prüfmittel](konzepte/pruefmittel.md) (5.3, 5.4, 9 Stufe 3), aufgebaut auf [Welle 17](welle17-pruefmittel.md) und [Welle 19](welle19-pruefmittel2.md). Nicht gebaut sind die Stufen 4 und 5: Rückwirkungsprüfung und Intervallvorschlag, Prüfmittel am Messwert.

## Abläufe

- **Ausgabe und Rückgabe (`PM21`):** Etikett scannen → ausgegeben. Dasselbe Etikett später scannen → zurück. Kein Klick. Auffälliges zwei Klicks: „Auffällig“, Grund.
- **Sendung (`PM31`):** „Sendung zusammenstellen“ → „Versenden und Begleitschein drucken“. Zwei Klicks. Weiteres wird dazugescannt oder in `PM05` angekreuzt.
- **Rücklauf:** Etiketten scannen, kein Klick. Zeugnisse auf einmal hineinziehen; je Zeugnis drei Klicks und die Werte.

Gezählt in `e2e/pruefmittelversand.spec.ts`.

## Tabellen (Schema `pruefmittel`)

| Tabelle | Neu |
|---|---|
| `ausleihe` | wer hat was, seit wann, an welchem Platz, wann und wie zurück; höchstens eine offene je Prüfmittel (eindeutiger Index) |
| `sendung` | Nummer `PS-JJJJ-NNNNN`, Labor, Anschrift, Rücktermin, Versandtag, Storno mit Grund |
| `sendungsposition` | Prüfmittel mit Angaben als Stand vom Versand, gewünschte Leistung, Stand, Kosten; höchstens eine offene je Prüfmittel (eindeutiger Index) |
| `kalibriervorgang` | Spalte `sendung` |

Die Migration ändert nichts an Vorhandenem.

## Rechte

| Recht | Werker | Meister | AV | Beauftragter |
|---|---|---|---|---|
| `pruefmittel.ausgabe.buchen` | ja | ja | ja | ja |
| `pruefmittel.sendung.bearbeiten` | – | – | ja | ja |
| Storno nach dem Versand (`pruefmittel.kalibrierung.abschliessen`) | – | – | – | ja |
| Kosten (`pruefmittel.kosten.sehen`) | – | – | ja | ja |

## Entscheidungen

| Punkt | Entscheidung und Grund |
|---|---|
| Ohne Ausgabe | Kein Schalter. Wer `PM21` nicht nutzt, sieht nur den Eintrag unter „Alle Funktionen“; keine Prüfung und keine Aufgabe verlangt eine Ausgabe |
| Ausgeben oder zurücknehmen | entscheidet das Programm am Stand des Prüfmittels. Zwei Betriebsarten wären ein Klick mehr und eine Fehlerquelle |
| Derselbe Code gleich noch einmal | fragt nach, statt die Buchung umzudrehen: Scanner lesen leicht doppelt. Hängt nicht an der Zeit, sondern daran, ob etwas anderes dazwischen war. Ebenso nach einem Verbindungsabbruch |
| An wen | Vorgabe ist, wer angemeldet ist, und der gemerkte Platz des Geräts. Ein geänderter Name bleibt stehen und steht groß in jeder Meldung. Kein Ausweis: Es gibt noch keinen |
| Normal | wird nicht ausgegeben (Konzept 5.4) |
| Rückgabe | geht immer, auch wenn es inzwischen gesperrt oder überfällig ist; die Seite sagt dann „Bitte beiseitelegen“ |
| Außer Haus | folgt aus der Sendung und wird nicht von Hand gesetzt. Was früher ohne Sendung auf „außer Haus“ stand, bleibt so und kommt wie bisher mit „Wieder da“ zurück |
| Rücklauf | sperrt, bis eine Kalibrierung ab dem Versandtag bestanden ist. Ist der Versand nachträglich gebucht, zählt nur, was nach der Buchung eingetragen wurde. Eine Sperre von vorher überlebt die Reise |
| Zeugnis vor dem Paket | lässt sich schon eintragen; frei wird das Prüfmittel erst mit dem Rücklauf |
| Verloren unterwegs | heißt „Kommt nicht zurück“. Taucht es doch auf, bucht der Scan es zurück, ebenso „Wieder da“ am Prüfmittel; frei wird es erst kalibriert. Ein Zeugnis allein bringt es nicht zurück |
| Verschrottet beim Labor | ausmustern geht auch unterwegs |
| Teilrücklauf | jede Position hat ihren eigenen Stand; die Sendung ist erledigt, wenn alles zurück oder verloren und bewertet ist |
| Zweimal gescannter Rücklauf | ist kein Fehler: „war schon zurück“ |
| Antwort geht verloren | Die Seite sagt „Vielleicht ist es gebucht“ und führt zum Stand, statt „nicht gebucht“ zu behaupten |
| Storno | Entwurf verwirft, wer Sendungen bearbeitet, ohne Grund. Nach dem Versand nur der Beauftragte mit Grund, ganz oder einzeln („War nicht dabei“). Es stellt den Stand davor her und macht nichts frei, was gesperrt war |
| Zeugnis zuordnen | Vorschlag aus dem Dateinamen: Nummer oder Seriennummer ab vier Zeichen, nur wenn eindeutig. Eingetragen wird nach dem Blick eines Menschen (F16) |
| Datum der Laborkalibrierung | bleibt leer: Es steht im Zeugnis und ist fast nie heute |
| Kosten | stehen einmal: bei einer Sendung an der Position, sonst am Vorgang. Die Rechnung wird centgenau gleichmäßig verteilt oder je Prüfmittel eingetragen. Wird danach eines storniert, geht sein Anteil an die übrigen: Bezahlt ist bezahlt |
| Kostenübersicht | eigene Seite unter `PM31`, nur mit dem Feldrecht; ohne das Recht antwortet der Server 403 |
| Startseite | beide Codes nur im Verzeichnis, nicht unter „Häufig“ (B13). Die lange Gruppe steht bei Bedarf auf zwei Spalten ([Welle 19](welle19-werkzeuge2.md)); eine Zeile Reserve bleibt |
| Aufgaben | Rücktermin überschritten → „Beim Labor nachfragen“; zurück ohne Kalibrierung → „Zeugnis eintragen“. Beide erledigen sich selbst |
| Begleitschein | nennt Nummer, Seriennummer, Messbereich, Fehlergrenze und Leistung, keine Kosten. Er wird nicht abgelegt, weil die Angaben vom Versand festgehalten sind und er sich jederzeit gleich drucken lässt |
| Ersatzbedarf | Der Entwurf sagt es, wenn ein Prüfmittel ausgegeben oder das letzte seiner Art am Arbeitsplatz ist |

## Nach dem Update

1. Nichts muss eingerichtet werden. Eigene Rollen brauchen in `PFCG` die neuen Rechte „Prüfmittel ausgeben und zurücknehmen“ und „Prüfmittel ans Labor senden und zurückbuchen“.
2. Beim Prüfmittel (`PM02`) das Labor eintragen, wo außer Haus kalibriert wird; danach schlägt `PM31` die Sendung vor. Die Anschrift einmal in der ersten Sendung eintragen.
3. Was gerade beim Labor ist und auf „außer Haus“ steht, wie bisher mit „Wieder da“ zurückbuchen.

## Offene Punkte mit Empfehlung

1. **Intern nachkalibriert nach dem Rücklauf:** Wird ein Rückläufer ohne Zeugnis im Haus bewertet, bleibt die Position in der Sendung „ohne Zeugnis“ offen. Empfehlung: „Zeugnis entfällt“ mit Grund, sobald es einmal vorkommt.
2. **Zeugnis lesen:** Nummern im Text des Zeugnisses wertet das Programm nicht aus. Empfehlung: mit der Texterkennung im `dms`; der Dateiname reicht bis dahin meist.
3. **Code auf dem Begleitschein** fehlt. Empfehlung: weglassen, bis ein Labor ihn nutzt; den Rücklauf bucht das Etikett am Gerät.
4. **Ausweis scannen** statt Namen wählen. Empfehlung: mit `terminal`.
5. **Prüfmittel als Bedarf am Arbeitsgang** und **Istmaß des Normals** (offen aus [Welle 17](welle17-pruefmittel.md) und [Welle 19](welle19-pruefmittel2.md)) gehören nicht zu Ausgabe und Versand. Empfehlung: Bedarf mit Stufe 4, Istmaß als kleines eigenes Paket.
