# Welle 19: Rüsten (Modul `werkzeuge`, Stufe 2)

Grundlage: `docs/konzepte/werkzeuge.md` (Abschnitte 4.2 bis 4.5 und 7, Stufe 2 „Rüsten“). Nicht gebaut sind die Stufen danach: gerechneter Reststand (`IWerkzeugeinsatz`), Schleifsendung (`WZ41`), Werkzeugkosten je Auftrag, Dateien von Voreinstellgerät und Steuerung.

## Umfang

| T-Code | Seite |
|---|---|
| `WZ25` | Rüsten: Karte scannen oder Auftrag der Maschine antippen; was fehlt, was nicht reicht, was schon steckt, was heraus kann; einsetzen, zusammenbauen, „Liste abschließen“ |
| `WZ27` | Werkzeugmagazin: belegte und freie Plätze je Maschine; Platzzahl festlegen |
| `WZ31` | Werkzeugausgabe: Halter, Fach oder Karte scannen; zusammenbauen, messen, einsetzen, entladen, Bruch und Verschleiß melden, zurücknehmen |

Dazu: Knopf „Werkzeuge rüsten“ beim Rückmelden (CO11), Halternummern und Halteretiketten im Kopffeld, Etikett für den Halter, Auftrag im Buchungsverlauf der Komponente (WZ03), Aufgaben „Ursache prüfen“ nach einem Bruch und „Vorschlag zur Werkzeugliste“, Hilfe, Demodaten.

## Tabellen (Schema `werkzeuge`)

| Tabelle | Inhalt |
|---|---|
| `exemplar`, `exemplarteil` | der gekennzeichnete Halter und die Teile, die gerade darin stecken; Ort ist entweder ein Lagerort oder ein Platz im Magazin |
| `exemplarbewegung` | Verlauf, nur anhängend, mit dem Stand davor zum Zurücknehmen |
| `magazin` | Zahl der Plätze je Maschine |
| `buchung` | neue Spalte: zu welcher Bewegung des Halters sie gehört |

Die Migration legt nur an und ändert keine Daten der Stufe 1.

## Verträge

`IRuestauftraege` (Erweiterungspunkt, implementiert von `fertigung`): Arbeitsgang zu einer Karte, wartende Arbeitsgänge einer Maschine. Ereignis `werkzeuge.exemplar.verschlissen`. Recht `werkzeuge.ruesten.buchen` für Werker, Meister, Arbeitsvorbereitung und Werkzeugverwalter.

## Entscheidungen

| Punkt | Entscheidung |
|---|---|
| Halter | Das Kennzeichen bleibt am Halter, das Werkzeug darin wechselt. Ein neues Etikett ist erst ab dem ersten Zusammenbau bekannt; bleibt das Feld leer, vergibt TW-ERP die Nummer `H-00001` |
| Magazin | Plätze 1 bis n, wie an der Steuerung. Ohne eingerichtetes Magazin lässt sich nichts einsetzen |
| Rüstliste | rechnet Bedarf der Werkzeugliste gegen den Reststand im Magazin: 102 Teile × 1,2 min = 122,4 min, da sind 20 min, es fehlen 102,4 min; eines hält 45 min → 3 einsetzen. Ein gesperrtes Werkzeug zählt nie als vorhanden, ein leer gefahrenes (Rest 0) wie ein verbrauchtes. Steckt eines mit unbekanntem Reststand, heißt die Zeile „Steckt, Rest unbekannt“, und „Alles da“ erscheint nicht. Nennt die Werkzeugliste den Eingriff gar nicht oder nur an einem Teil der Zeilen, sagt TW-ERP nicht, dass es reicht |
| Reststand | wird eingegeben oder mit einer Meldung gesetzt, nie geraten. Gerechnet wird er erst mit Stufe 3. Voll ist er nur bei einer neu entnommenen Schneide, auch bei „Platte gewechselt“. Fehlt nach einem Bruch noch eine andere Schneide, macht der Wechsel das Werkzeug nicht wieder brauchbar |
| Zusammenbauen | bucht die Teile aus dem vorgeschlagenen Fach; „war schon entnommen“ bucht nichts. Je Komponente ein Platz. Eine gebrauchte Schneide schlägt TW-ERP nie von selbst vor |
| Messwert neben dem Soll | Rückfrage statt Ablehnung |
| Einsetzen | Platz aus der Werkzeugliste, sonst der erste freie. Steht das Werkzeug nicht in der Liste, fragt TW-ERP, welches es ersetzt; für die Rüstliste zählt es dann als dieses |
| Liste abschließen | heißt nicht „Rüsten fertig“, denn das beendet in CO11 die Rüstzeit. Läuft sie für diesen Arbeitsgang noch und darf der Benutzer melden, bietet WZ25 danach „Rüstzeit beenden“ an; sonst geht es wie bisher zum Rückmelden. Von selbst endet sie nie. Die Zahl der Klicks bleibt gleich |
| Etikett am neuen Halter | steht auch im Schritt „Einsetzen“, der mit Rüstliste gleich auf das Zusammenbauen folgt |
| Abweichung | „Liste abschließen“ fragt einmal: „nur dieses Mal“ oder „der Arbeitsvorbereitung vorschlagen“ (Aufgabe an der Werkzeugliste). Die Liste selbst ändert sich nie von allein |
| Bruch, Verschleiß | Das gebrochene Teil ist verbraucht und mindert den Bestand nicht noch einmal. Verschlissenes bleibt bis zum Entladen im Halter und lässt sich nicht als „bereit“ weglegen |
| Auftrag | Die gescannte Karte gilt für alles danach. Ohne Karte zählt eine Meldung für den Arbeitsgang, der an der Maschine läuft, wenn es genau einer ist; ein unterbrochener zählt nicht. Hat der Auftrag mehrere offene Arbeitsgänge, gilt der an der Maschine des Geräts. Nennt weder das Gerät noch der Arbeitsgang eine Maschine, fragt WZ31 danach; die Wahl gilt nur für diese Karte |
| Arbeitsgang beendet | Ist er inzwischen fertig gemeldet, entfallen oder der Auftrag beendet, fragt TW-ERP vor jeder Buchung nach, statt still darauf zu buchen; bestätigt gilt sie. Ohne Rückfrage gehen Zurücknehmen, Entladen und Zerlegen: Das geschieht meist erst nach dem Ende und verbraucht nichts mehr |
| Bruch am Fach ohne Karte | bleibt ohne Auftrag: Das Gerät am Schrank gehört zu keiner Maschine. Wer den Auftrag braucht, scannt vorher die Karte |
| Anderer Auftrag läuft noch | Die Rüstliste nennt ihn mit Nummer und sagt, dass sein Verbrauch vom Rest nicht abgezogen ist |
| Entladen | vier Ziele, vorbelegt nach Reststand; jedes Teil dorthin, wo es herkam, sonst dorthin, wo die meisten liegen |
| Zurücknehmen | nur die letzte Buchung des Halters, eigene vom selben Tag, sonst mit dem Recht zum Korrigieren. Halter, Platz und Bestand stehen danach wie davor. Ist inzwischen gezählt worden, gilt die Zählung |
| Gleichzeitig | gesperrt wird in fester Reihenfolge (Halter, Magazin, Komponenten, Lagerorte); der Platz ist außerdem in der Datenbank eindeutig. Dieselbe Buchung zweimal gesendet zählt einmal |
| Rechte | Wer rüstet, sieht die Arbeitsgänge der Maschine ohne Kunde, Preis und Vorgabezeit, auch der Werkzeugverwalter, der sonst keine Aufträge sieht. Warum ein Auftrag angehalten ist, steht nur bei dem, der Aufträge sehen darf; sonst heißt es „auf Halt“. Preise und Lieferanten sehen weiter nur die Rollen, die sie bisher sahen |
| Scannen | Gescannt wird überall auf der Seite, auch während ein Feld oder Knopf den Fokus hat. Unbekanntes landet im Suchfeld und löst nichts aus |
| Verbindlichkeit | Die Rüstliste ist eine Hilfe und keine Freigabe; „Liste abschließen“ geht auch, wenn etwas fehlt |

## Abweichungen vom Konzept

1. Der Reststand sinkt mit der Fertigung noch nicht von selbst; das gehört zu Stufe 3. Bis dahin trägt ihn ein, wer misst oder meldet.
2. „Platte gewechselt“ braucht einen Tipp mehr als die übrigen Meldungen: Er zeigt, aus welchem Fach die neue kommt.
3. Das Etikett am Halter trägt nur Kennzeichen und Code. Länge und Radius ändern sich mit jeder Messung, die T-Nummer mit jedem Umbau; das Kennzeichen bleibt.
4. Der Knopf am Arbeitsgang heißt „Werkzeuge rüsten“ und erscheint, wenn eine Werkzeugliste oder ein Programm dort steht.

## Klicks (gezählt in `e2e/ruesten.spec.ts`)

| Ablauf | Klicks | Felder |
|---|---|---|
| Fehlendes Werkzeug zusammenbauen und einsetzen | 3 | Länge, Radius |
| Bruch am Magazin melden | 3 | 0 |
| Verbrauchtes entladen, Teile zurück | 2 | 0 |

Ein fertiges Werkzeug scannen statt antippen spart einen Klick.

## Nach dem Update

1. In WZ27 je Maschine die Zahl der Magazinplätze eintragen.
2. Etiketten für die Halter drucken: Der erste Zusammenbau vergibt die Nummer, danach „Etikett drucken“. Das Etikett muss Kühlschmierstoff und Reinigung aushalten.
3. Was gerade in den Maschinen steckt, einmal in WZ31 zusammenbauen („war schon entnommen“) und einsetzen. Der Bestand im Schrank ändert sich dabei nicht.
4. Selbst gebaute Rollen brauchen das neue Recht „Werkzeuge zusammenbauen, messen, einsetzen …“ (PFCG).

## Offene Punkte mit Empfehlung

1. **Magazine mit eigener Platzzählung** (mehrere Revolver, Kettenmagazin mit Buchstaben) sind nicht abgebildet. Empfehlung: erst ergänzen, wenn eine solche Maschine dazukommt.
2. **Einrichtblatt auf Papier** gibt es nicht. Empfehlung: nur bauen, wenn an der Maschine kein Gerät steht.
3. **Vorrat des laufenden Auftrags abziehen:** Heute steht an der Rüstliste nur, welcher Auftrag an der Maschine noch läuft. Empfehlung: abziehen, sobald der Reststand gerechnet wird (Stufe 3).

## Für die Release-Notizen (Version nach v2027.1.1)

- **Rüsten (WZ25):** Karte scannen, und TW-ERP zeigt, welche Werkzeuge im Magazin fehlen oder für den Auftrag nicht mehr reichen.
- **Werkzeugmagazin (WZ27) und Werkzeugausgabe (WZ31):** Halter bekommen ein Kennzeichen; einsetzen, entladen, Bruch und Verschleiß melden per Scan, auch ohne Scanner. Verbrauch steht am Auftrag.
- Nach dem Update je Maschine die Zahl der Magazinplätze eintragen (WZ27). Neues Recht „Werkzeuge zusammenbauen, messen, einsetzen …“; die mitgelieferten Rollen haben es schon.
