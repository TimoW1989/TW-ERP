# Welle 7: zuverlässige Testsammlung

Stand 23.12.2026, nach dem Zusammenführen aller Pakete.

## Ursache der langsamen Preisauskunft: EF übersetzte Abfragen dauernd neu

Die Preisauskunft brauchte allein 60 bis 80 ms, in der ganzen Sammlung rund 1.000 ms. Ausgeschlossen durch Messung unter Last: Warteschlange der Threads (0 ms), Verbindungsvorrat (0 ms), Weg zur
Datenbank (`select 1` 0,5 ms), Abfrageplan und Statistik (alt und frisch fast gleich viele Seiten).

Ursache: EF Core hält übersetzte Abfragen in einem Speicher mit 10.240 Einheiten; ein Datenmodell belegt 100, eine Abfrage samt SQL 20. Ist er voll, übersetzt EF dieselbe
Abfrage bei jedem Aufruf neu, ohne Meldung.

- **Gemessen in der Testsammlung:** Alle Hosts eines Testlaufs teilten sich diesen einen Speicher, jeder mit eigenen Datenmodellen, weil jeder sein eigenes Schemapräfix hat.
- **Im Betrieb nur gerechnet:** Ein Host allein hat rund 830 Abfragestellen, also bis zu 17.000 Einheiten, wenn alle benutzt werden. Beobachtet ist es dort nicht: Nach 88 E2E-Tests war der alte Host bei der
  Demo-Rücksetzung nicht langsamer als der neue.

Lösung: `Uebersetzungsspeicher` (Kern) mit 100.000 Einheiten je Host, für alle Module gemeinsam. Dazu holt die Preisauskunft Kunde, Regeln und Einstellung je Anfrage nur noch einmal: 20 statt 30 Befehle.

| Preisauskunft bei 136 gleichzeitig laufenden Datenbanktests | vorher | nachher |
| --- | --- | --- |
| Neu übersetzte Abfragen in 15 Auskünften | 297 | 0 |
| Median | 400 ms (mit weiterer Nebenlast bis 899 ms) | 55 ms |
| Kürzeste | 299 ms | 34 ms |

Beide Spalten mit 20 Befehlen, Unterschied ist nur der Speicher.

## Zeittests

| Test | Ursache | Neu |
| --- | --- | --- |
| `Auskunft_bleibt_bei_vollem_Bestand_schnell`, `Volle_Listen_Auskunft_und_Preisrunde` (Auskunft) | siehe oben; feste Grenze von 1.000 ms | höchstens 22 Befehle, 900 Seiten, 350 gelieferte Zeilen, nichts neu übersetzt, mit alter und frischer Statistik; Rechenzeit im Host als Verhältnis zur Auskunft ohne Kunden (gemessen 2,7 bis 3,4, Grenze 8) |
| `Volle_Listen…` (Preisrunde) | Dauer nur ausgegeben | höchstens 80 Befehle (gemessen 66); je Liste höchstens doppelt so lange wie bei 20 Listen im selben Lauf (gemessen 0,3 bis 0,6) |
| `Nach_der_Frist_ist_der_Leseprozess_beendet` | Die Uhr lief schon, während der Test seine Datei mit mehreren GB packte (rund 2 s allein). Der Leseprozess selbst endet 20 ms nach der Frist. | Datei vorher; Überziehung höchstens 15 % der Lesezeit derselben Datei ohne Frist |

Die 200 Entwürfe mit 50.000 Zeilen dauern 16 s, davon je etwa die Hälfte Rechnen im Host und Einfügen in 50 Stapeln. Der Aufwand wächst mit der Zahl der Zeilen, nicht schneller; für einen seltenen Vorgang bleibt das so.

Absichtlich verschlechtert, jeder Test wurde rot:

| Verschlechterung | Meldung |
| --- | --- |
| Kunde und Einstellung wieder mehrfach laden | 29 Befehle |
| Zwei Indizes der Preiszeilen gelöscht | 1.479 Seiten |
| 100 ms Rechnen je Auskunft mit Kunde | 22- bzw. 32-fache Zeit |
| Eine Abfrage je Liste in der Preisrunde | 266 Befehle |
| Aufwand der Preisrunde wächst mit dem Quadrat der Listen | 511 ms je Liste bei 200, 165 ms bei 20 |
| Übersetzungsspeicher wieder in Werksgröße | 19 Abfragen neu übersetzt |
| Rücksetzungen nicht einreihen | 200, 500, 500, 500 |
| Prozess nach der Frist nicht beenden | Datei zu Ende gelesen statt „zu lange“ |

## Wackler

- **404 auf ein Vorschaubild** (`anfragen.spec.ts`): Ein aus der Seite genommenes `<img>` lädt im Browser weiter, die Datei ist da aber schon weggelassen oder umgezogen. Auch ein Mensch sah etwas: Beim
  Sichern erschien kurz „Zu dieser Datei gibt es kein Bild“, obwohl alles in Ordnung war. Jetzt bricht das Entfernen den Abruf ab, und während die Datei umzieht, holt die Seite kein fehlendes Bild.
- **500 bei zwei gleichzeitigen Demo-Rücksetzungen:** Beide legten dieselben Schlüssel an. Jetzt laufen sie nacheinander. Eine begonnene läuft zu Ende, auch wenn der Aufrufer aufgibt; vorher blieb dann ein halb
  zurückgesetzter Mandant stehen.
- **Rücksetzung über 10 Sekunden:** Die erste nach dem Start ist reine Rechenzeit (Übersetzen von Code und Abfragen), gemessen 3,4 bis 11 s je nach Nebenlast, einmal 16,7 s; auf Sperren in der Datenbank wartet
  sie nicht. Sie läuft in E2E und Bildtests schon in `global-setup` mit eigener Frist von 60 s. Jede weitere brauchte 1,1 s, davon 0,5 s für das Nachprüfen der Passwörter aller Demobenutzer.
  Ein schon geprüfter Hash wird jetzt nicht erneut geprüft: 0,6 s; vier gleichzeitige 2,1 s statt 6,2 s bis zur letzten Antwort. Das Protokoll nennt die Zeit je Modul.
- **Vitest unter Last:** Testing Library wartet ab Werk nur 1 s auf ein Element. Zentral auf 4 s gesetzt (`tools/vitest-einrichtung.mjs`); die Frist sagt nur, wann ein fehlendes Element als fehlend gilt.

## Nahtfehler

- Die Belegarten (OMB1) hatten keinen Hilfetext, drei Tests waren rot.
- Startseite bei 1707 × 960: Hat der Administrator eine eigene Aufgabe, war sie 33 px zu hoch, weil die achte Kachel unter „System“ allein in einer Reihe stand. Kacheln jetzt 194 statt 200 px
  breit, acht passen nebeneinander. Der bisherige Test maß oft, bevor die Aufgaben geladen waren; der neue wartet darauf (`e2e/leitung.spec.ts`). Die Bildvorlagen der Startseite und der Modulseite
  ändern sich dadurch, erneuern muss sie die Abnahme.
- Migrationen: aus leerer Datenbank in jedem Datenbanktest; von v2026.12.23 mit Daten (Bestand aus 90 E2E-Tests des alten Standes, 138 Tabellen, 2.340 Zeilen): keine Tabelle verliert eine Zeile,
  danach lief die ganze E2E auf denselben Schemas.

## Offen

- Ein echter Systemverwalter sieht zusätzlich „Mandanten“ und „Update“, also zehn Kacheln unter „System“ und damit eine Reihe mehr. Mit Fristen und eigenen Aufgaben scrollt die
  Startseite dort noch (gerechnet: rund 33 px, nicht gemessen).
- Modul `angebot`, hier nicht geändert: `belegangaben.spec.ts` „VA22: Fehlender Werkstoff…“ (einmal 409) und `angebot.spec.ts` „KA22 → VA22…“ (einmal Dialog „Angebot /1“ ohne Nummer), beide im zweiten Versuch grün.

## Werkzeuge

`tools-dotnet/testen.mjs` und `tools-dotnet/sperre.mjs`, beschrieben in `docs/ENTWICKLUNG.md` „Gezielt testen und schwere Läufe sperren“.
