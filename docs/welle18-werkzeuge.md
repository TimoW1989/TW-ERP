# Welle 18: Zerspanwerkzeuge (Modul `werkzeuge`, Stufe 1)

Grundlage: `docs/konzepte/werkzeuge.md` (Abschnitt 7, Stufe 1 „Finden und Wissen“). Nicht gebaut sind die Stufen danach: Exemplar, Magazin und Rüsten (`WZ25`, `WZ27`, `WZ31`), Schleifsendung (`WZ41`), Einsatz und Standzeit je Auftrag (`IWerkzeugeinsatz`), Werkzeugkosten, Dateien von Herstellern, CAM und Voreinstellgerät.

## Umfang

| T-Code | Seite |
|---|---|
| `WZ01`, `WZ02`, `WZ03` | Komponente anlegen, ändern, anzeigen; Buchen geht auch in der Anzeige |
| `WZ05` | Bestand und Suche: Text, Durchmesser, Klasse, Lagerort; Schalter Nachbestellen, Zum Schleifen, Beim Schleifer; Etiketten für mehrere; Tabelle einfügen |
| `WZ11`, `WZ12`, `WZ13` | Komplettwerkzeug mit Stückliste, Sollmaßen, passenden Maschinen, Schnittwerten je Werkstoff und den Fächern der Teile |
| `WZ21`, `WZ22`, `WZ23` | Werkzeugliste je Maschine und Programm, mit Versionen und Freigabe; Bedarf für eine Losgröße |
| `WZ51` | Bestellvorschläge je Lieferant: kopieren, als CSV laden, als bestellt merken |
| `OWZ1` | Lagerorte (drei Ebenen), Klassen mit Merkmalen, Vorgaben für den Meldebestand |

Dazu: Nummern und gescannte Etiketten im Kopffeld, Zuletzt verwendet, Aufgabe „Werkzeug nachbestellen“, Dokumente an Komponente und Komplettwerkzeug, Änderungsprotokoll, Hilfe, Demodaten, Demobenutzer `demo.werkzeug`, Rolle „Werkzeugverwalter“.

## Tabellen (Schema `werkzeuge`)

| Tabelle | Inhalt |
|---|---|
| `komponente`, `merkmal` | Stamm mit Einkauf und Meldebestand; Maße je Klasse. Der neue Bestand und das Bestellte stehen zum schnellen Suchen am Stamm |
| `lagerort`, `bestand`, `buchung` | Baum der Plätze; Menge je Platz und Zustand; Buchungen nur anhängend |
| `komplettwerkzeug`, `stuecklistenzeile`, `passende_maschine`, `schnittwert` | Zusammenbau mit Sollmaßen, Maschinen und bewährten Schnittwerten |
| `werkzeugliste`, `werkzeuglistenversion`, `werkzeuglistenzeile` | Kopf je Maschine und Programm, Versionen, Plätze |
| `werkzeugklasse`, `einstellung` | nur vom Betrieb Gepflegtes; mitgelieferte Klassen stehen im Code und sind Richtwerte |

Ein Umzug vorhandener Daten ist nicht nötig: Die Art „Werkzeug“ am Betriebsmittel bleibt für benannte Formen und Sonderwerkzeuge.

## Verträge

`IWerkzeugAuskunft` (Komponente, Komplettwerkzeug, Werkzeugliste zu Maschine und Programm oder Arbeitsgang, Rüstbedarf brutto), `IWerkzeuglistenverwendung` (implementiert von `fertigung`: Eine gebrauchte Liste lässt sich weder sperren noch löschen). Ereignisse: `werkzeuge.meldebestand.unterschritten`, `werkzeuge.werkzeugliste.freigegeben`.

## Entscheidungen

| Punkt | Entscheidung |
|---|---|
| Nachbestellen | sobald neue Stücke und Bestelltes zusammen den Meldebestand erreichen, nicht erst darunter. Gebrauchte zählen nicht |
| Menge | bis „Auffüllen bis“, sonst die Bestellmenge, immer auf volle Packungen gerundet: Bestand 11, auffüllen bis 30, Packung 10 → 20 |
| Schon bestellt | TW-ERP bestellt nichts, merkt sich aber die bestellte Menge, damit niemand doppelt bestellt. „Einlagern“ zieht sie ab, das Zurücknehmen gibt sie zurück. Fehlt nach einer Teillieferung noch etwas und wird nachbestellt, kommt die neue Menge zur offenen dazu. Trägt eine zweite Person dieselbe Menge ein, bekommt sie einen Hinweis statt eines Erfolgs; dieselbe Person darf dieselbe Anfrage wiederholen |
| Meldebestand | wird vorgeschlagen, nie von selbst gesetzt: Verbrauch je Arbeitstag × (Lieferzeit + Sicherheit), aufgerundet; erst ab 10 Arbeitstagen Verlauf. 30 Stück in 20 Tagen, 3 + 4 Tage → 11. Zurückgenommene Buchungen zählen samt ihrer Rücknahme nicht |
| Mengen, Preis | ganze Stücke; Preis je Stück, nicht je Packung |
| Nummern | vergibt das Programm: `WK-000001`, `WL-00001`, Komplettwerkzeug nach Klasse `T-10001` (Fräsen), `T-20001` (Bohren, Gewinde, Reiben), `T-30001` (Drehen), `T-90001` (übrige), damit die Nummer im Programm sprechend bleibt |
| Buchen | nie unter null; je Komponente eine Buchung nach der anderen, dieselbe zweimal gesendet zählt einmal. Buchungen ändern die Version des Stamms nicht: Wer gerade Stammdaten tippt, bekommt keinen Konflikt durch eine Entnahme |
| Zurücknehmen | als Gegenbuchung, einmal; beide Zeilen bleiben. Eigene vom selben Tag darf jeder, der bucht; alles andere und Zählungen brauchen das Recht zum Korrigieren. Ist am selben Platz danach gezählt worden, gilt die Zählung: 10, davon 3 entnommen, dann 5 gezählt; die Rücknahme der Entnahme machte daraus 8 und wird abgelehnt. Auf einen gesperrten Platz kommt auch durch eine Rücknahme nichts zurück |
| Bruch und Verschleiß | vorgewählt „war schon entnommen“, denn meist steckt das Werkzeug in der Maschine; der Bestand sinkt dann nicht noch einmal |
| Wer gebucht hat | sieht man bei eigenen Buchungen; bei fremden nur mit dem Recht zum Korrigieren |
| Scannen | Ein Fachetikett öffnet auf den Seiten zu Komponenten, Bestand und Bestellung die Komponente, auch aus einem Textfeld heraus; der Text im Feld bleibt, gebucht wird dabei nichts. Beim Zusammenstellen eines Komplettwerkzeugs kommt das Gescannte in die Stückliste, beim Schreiben einer Werkzeugliste nur ein Hinweis |
| Sperren | Eine gesperrte Komponente nimmt keinen Zugang an, Reste lassen sich entnehmen. Ein Lagerort lässt sich nicht sperren, solange dort oder darunter etwas liegt; Sperren und Entsperren gelten für alles darunter. Eine gesperrte Werkzeugliste lässt sich weder ändern noch freigeben. Steckt eine gesperrte Komponente in einem Komplettwerkzeug, bleibt es benutzbar (Reste werden aufgebraucht), WZ13 kennzeichnet sie |
| Lieferant | gehört wie der Preis zum Einkauf: Feld, Verlauf, Suche und Tabelle nur mit „Preise und Lieferanten der Werkzeuge sehen“. Wer es nicht hat, aber Stammdaten pflegt, ändert beides nicht. WZ51 setzt das Recht voraus. Die Packungsgröße sieht jeder, sie steht auf der Schachtel |
| Löschen | nur Unbenutztes |
| Werkzeugliste | je Maschine und Programm eine; Freigegebenes ändert sich nicht mehr, geändert wird in einer Kopie. An der Maschine gilt bis zur nächsten Freigabe die alte. Maschine und Programm stehen ab der ersten Freigabe fest |
| Rüstbedarf | brutto mit neuen Werkzeugen, was noch in der Maschine steckt, zählt nicht: 80 Teile × 2,4 min = 192 min, eines hält 60 min → 4 |
| Bestellnummer | je Hersteller einmal, ohne Rücksicht auf Groß- und Kleinschreibung; die Datenbank sichert es ab (`bestellkennung`, eindeutig je Mandant), auch wenn zwei dasselbe Teil zugleich anlegen |
| Tabelle einfügen | mehrdeutige Zahlen wie „1.250“ werden gemeldet, nicht geraten; Doppelte (Hersteller und Bestellnummer, ohne Rücksicht auf Groß- und Kleinschreibung) übersprungen; zwei gleichzeitige Übernahmen warten aufeinander |
| Klasse aus der Tabelle | Schlüssel, Name oder ein übliches Wort (`Klassenworte`), auch in der Mehrzahl und mit „VHM“ oder „HSS“ davor. Eigene Klassen gehen vor. Passt ein Wort zu mehreren („Fräser“) oder zu keiner, fragt die Seite einmal je Wort; die Antwort gilt für alle Zeilen |
| Meldungen zur Tabelle | nennen das Feld, wie es oben zugeordnet ist, und was in der Zelle steht: „Bestand (neu): „-5“ geht nicht. Eine ganze Zahl von 0 bis 100.000.“ |
| Maße in Listen | mit den Kürzeln aus dem Katalog (`APMX 26 mm`), damit sie auf das Etikett passen; in der Maske steht der deutsche Name und darunter das Kürzel |
| Startseite | „Werkzeuge“ und „Werkzeuge bestellen“ für alle, die sie öffnen dürfen ([Startseite](welle18-startseite.md)) |
| Arbeitsgang | steht dort eine Nummer `WL-…`, führt sie in CO02 und CO11 zu WZ23; freie Texte bleiben Text |

## Abweichungen vom Konzept

1. Das Ereignis heißt `werkzeuge.meldebestand.unterschritten`; der Unterstrich im Konzept ist im Kern nicht erlaubt.
2. Eine Systemrolle „Einkauf“ gibt es noch nicht. `werkzeuge.bestellung.vorschlagen` hat daher nur der Werkzeugverwalter (und die Verwaltung).
3. Das Merken der bestellten Menge und „Auffüllen bis“ kamen dazu; ohne sie schlüge WZ51 dieselbe Ware bis zur Lieferung täglich vor.
4. Das Konzept nennt für diese Punkte keine Werte; festgelegt sind: 60 Arbeitstage Rückblick, 3 Tage Lieferzeit, 4 Tage Sicherheit (OWZ1 änderbar); drei Ebenen Lagerort, höchstens 100 auf einmal; 500 Zeilen je eingefügter Tabelle.
5. Richtwerte für die Standgröße gibt es nur, wo das Konzept ein Beispiel nennt (Schaftfräser 60 min, Wendeplatte 45 min, Bohrer 20 m). Sonst bleibt das Feld leer, und der Bedarf steht als „–“.
6. Der Auftragsbezug einer Buchung ist in Tabelle und Schnittstelle vorgesehen, aber noch nirgends einzugeben; er kommt mit Rüsten und Einsatz.

## Klicks (gezählt in `e2e/werkzeuge.spec.ts`)

| Ablauf | Klicks | Felder |
|---|---|---|
| Fach gescannt, eines entnehmen | 2 | 0 |
| Eines zurückgeben | 2 | 0 |
| Komponente anlegen mit Bestand und Platz | 5 | Durchmesser, Bestellnummer, Menge |
| Bei einem Lieferanten nachbestellen: kopieren und merken | 2 | 0 |

Liegt ein Werkzeug an mehreren Plätzen oder in mehreren Zuständen, kommt beim Entnehmen ein Klick für „Woher“ dazu.

## Nach dem Update

1. Rolle „Werkzeugverwalter“ vergeben (PFCG, SU01). Ohne sie sieht nur die Verwaltung die Bestellvorschläge.
2. In OWZ1 Schränke, Schubladen und Fächer anlegen.
3. Vorhandene Werkzeuge über WZ05 „Tabelle einfügen“ übernehmen, Etiketten drucken und an die Fächer kleben.

## Offene Punkte mit Empfehlung

1. **Kürzel der Merkmale** folgen den üblichen Katalogbezeichnungen (ISO 13399), sind aber nicht gegen die Norm geprüft; `ZPZ` und `ZAHNFORM` sind eigene Namen. Empfehlung: vor dem Einlesen von Herstellerdateien prüfen.
2. **Richtwerte der Standgrößen** stammen aus den Beispielen des Konzepts. Empfehlung: in OWZ1 je Klasse durch eigene Erfahrung ersetzen.
3. **Lieferanten ohne Partnersatz** erscheinen nicht in „Partner zuordnen“ (BP09). Empfehlung: mit `einkauf` ergänzen.
4. **Werkzeugliste am Arbeitsgang** wird nicht von selbst aus Maschine und Programm gefüllt. Empfehlung: mit `fertigung` Paket 2.
