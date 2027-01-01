# Welle 17: Fertigungsauftrag (Modul `fertigung`, Paket 1)

Grundlage: `docs/konzepte/fertigung.md` (Abschnitt 14, Paket 1), dazu die Vorkehrungen aus `docs/konzepte/qualitaet.md` 7.1 und `docs/konzepte/werkzeuge.md` 6.3.

## Schritte

1. Domäne: Mengen, Zeiten, Status, Sperren, Übernahme; Rechenbeispiele aus Abschnitt 13 des Konzepts als Tests.
2. Verträge der Nachbarn: Arbeitsplan einer Kalkulationsversion, Auskunft und Bindung am Auftrag, Schichtzeiten.
3. Persistenz (Schema `fertigung`), Migration, Nummernkreis.
4. Endpunkte, Rechte, Ereignisbehandler, Aufgaben, Automatik „Fertigungsaufträge aus Aufträgen anlegen“.
5. Seiten CO01, CO02, CO03, CO05, CO11, OCO1; Hilfe und Launchpad.
6. Auftragskarte (100 × 150 mm) mit Scancode.
7. Demodaten, Architektur-, Datenbank-, Web- und E2E-Tests, Suchpläne.

## Tabellen

| Tabelle | Inhalt |
|---|---|
| `fertigungsauftrag` | Kopf mit Momentaufnahme: Teil, Menge, Einstellteile, Ausschuss %, Termin, Herkunft (Auftrag, Position, Einteilung, Kalkulation, Version), Kundenvorgaben, offene Kundenänderung, Kartenstand |
| `arbeitsgang` | Folge, Arbeitsplatz, Zeiten, Bedienanteil, Programmname, Werkzeugliste, Prüfmitteltyp, Mengen je Topf, Ist-Zeiten |
| `pruefpflicht` | Liste am Arbeitsgang: Art, Pflicht, Herkunft |
| `materialposition` | Bedarf je Werkstoff oder Unterteil |
| `halt` | je Auslöser höchstens ein offener Halt, mit Grund |
| `karte` | je Behälter eine gedruckte Karte mit Stand; eine neue macht die alten ungültig |
| `rueckmeldung`, `rueckmeldung_zeile` | nur anfügen; eindeutiger Meldeschlüssel, Phase, Zeiten, Sammelgang; Mengen als Zeilen mit Topf und Grundschlüssel |
| `grund` | Katalog Ausschuss, Nacharbeit, Störung, Unterbrechung; sperren statt löschen |
| `einstellung` | je Arbeitsplatzgruppe: nur „Fertig“ melden, Name erfassen |
| `ohne_auftrag` | Position eines Kundenauftrags, die keinen Fertigungsauftrag braucht (Papier, Zukauf), mit Name und Zeitpunkt; Zurücknehmen löscht die Zeile, das Protokoll behält beides |

## Verträge

`IFertigungsauftragAuskunft`, `IFertigungshalt` (Halt und Klärung als Befehl), `IRueckmeldemaske` und `IRueckmeldesperre` (Erweiterungspunkte für Qualität und Werkzeuge). Ereignisse: `fertigung.fertigungsauftrag.freigegeben`, `.geaendert`, `.abgebrochen`, `.fertig`, `fertigung.arbeitsgang.gemeldet`, `fertigung.ausschuss.gemeldet`.

Neu bei den Nachbarn: `IArbeitsplanAuskunft` (kalkulation, ohne Sätze und Kosten), `IAuftragAuskunft` und `IAuftragsbindung` (auftrag), `ISchichtzeiten` (ressourcen).

## Entscheidungen

| Punkt | Entscheidung |
|---|---|
| Korrektur | nur als Gegenbuchung mit Grund; die alte Meldung bleibt stehen |
| Gleichzeitige Meldung | Auftragszeile wird gesperrt; gleicher Meldeschlüssel gibt dieselbe Antwort; veralteter Stand gibt 409 mit dem aktuellen Stand |
| Rüsten und Fertigen | „Rüsten fertig“ trennt die Phasen; wer es auslässt, meldet „ungetrennt“, damit es bei zwei Klicks bleibt |
| Ist-Zeit | Pausen und Lücken zwischen Schichten zählen nicht, mannlose Läufe laufen durch |
| Kundenänderung | Termin wirkt sofort; Menge nur vor der Freigabe und nur ohne eigene Menge der Arbeitsvorbereitung, sonst entscheidet sie |
| Kundenwunsch | steht am Auftrag, bis die Arbeitsvorbereitung ihn übernimmt oder ablehnt; so lange keine Freigabe. Verglichen wird mit dem zuletzt berücksichtigten Kundenstand (`kundenstand`), deshalb überstehen eigene Mengen und Termine jedes Ereignis, und Abgelehntes fragt erst nach einer neuen Änderung wieder |
| Mehrmenge nach „Fertig“ | fertige Arbeitsgänge gehen als „Unterbrochen“ weiter, wenn am ersten Stück fehlen |
| Mehrmenge nach dem Abschluss | wird selbsttätig ein neuer Fertigungsauftrag über den Rest; mit offener Kundenänderung lässt sich nicht abschließen |
| Aufträge von vor dem Update | bekommen **keinen** Fertigungsauftrag von selbst, egal ob bestätigt oder teilgeliefert: Angelegt wird auf ein Ereignis des Auftrags hin, und die alten sind zugestellt (nur ein beim Update noch offenes Ereignis wirkt nach). Was schon mit Papier in der Halle läuft, erscheint so nicht doppelt. `CO05`, „Ohne Fertigungsauftrag“, nennt sie und legt gewählte gemeinsam an. In `CO01` legt „Fehlende anlegen“ je Auftrag den Rest an, ohne Geliefertes; ebenso die nächste Änderung oder ein Halt. Geprüft mit dem Update von v2026.12.36 am 29.12. |
| Kundenaufträge ohne Fertigungsauftrag | `CO05` listet jede bestätigte Position mit offenem Rest, der für mindestens eine Teillieferung ein geltender Fertigungsauftrag fehlt, mit genau dieser Menge: ältere, bei ausgeschalteter Automatik bestätigte und bewusst Abgebrochenes. Freie Teile (die legt die Automatik nie an) stehen unter einem eigenen Schalter und zählen auf der Startseite nicht mit: Ob sie gefertigt oder zugekauft werden, weiß das Programm nicht. Handelsware nicht. Angelegt wird mit demselben Abgleich wie überall; ohne Arbeitsplan entsteht nichts, der Grund steht je Position da |
| Nach einem Abbruch | legt kein Ereignis neu an, ein Mensch in `CO01` oder `CO05` schon |
| Ausgeblendet | „Kein Fertigungsauftrag nötig“ gilt auch für die Automatik und „Fehlende anlegen“; von Hand einzeln anlegen geht weiter. Legt im selben Augenblick jemand an, gilt nur eines von beidem |
| Überfällig | eine Regel im Server (`Auftragsliste.Ueberfaellig`): Endtermin vor dem heutigen Betriebstag, Auftrag weder fertig noch beendet. `CO05`, Arbeitsvorrat in `CO11` und die Zahl auf der Kachel zeigen dasselbe; der Endtermin von heute ist nicht überfällig |
| Mengen getippt, nächste Karte gescannt | Der Scan hängt nie. An der neuen Karte steht einmal, was liegen blieb; „Zurück zum Auftrag“ füllt die Felder wieder. Behalten wird es für genau eine folgende Karte |
| Fokus nach dem Scan | wechselt im selben Schritt, in dem die Karte erscheint, und nie, solange im Scanfeld etwas steht oder eine Taste schon unten ist. Sonst ginge das erste Zeichen des nächsten Scans verloren |
| Fertig mit Fehlmenge | Am Gerät steht neben der Gutmenge, wie viele fehlen: Soll ist die Auftragsmenge, höchstens das, was vom Arbeitsgang davor kam. Gemeldet wird ohne zusätzlichen Klick. Die Aufgabe „Fehlmenge entscheiden“ rechnet die kleinste Gutmenge der fertig gemeldeten Arbeitsgänge gegen die Auftragsmenge ohne erlaubte Unterlieferung. Beispiel: 50 bestellt, 47 gut, 0 % → 3 fehlen; bei 10 % genügen 45, keine Aufgabe. Sie endet mit der Nachfertigung, einer kleineren Menge oder dem Abschluss; ab dann zeigt `CO05` den offenen Rest, nichts steht doppelt da |
| Arbeitsplan übernehmen | `CO02` schlägt bis zu fünf frühere Fertigungsaufträge desselben Artikels vor: gleicher Index zuerst, dann der jüngste; ein anderer Index steht deutlich dabei. Übernommen werden Arbeitsgänge mit Plätzen, Zeiten und Texten, nicht Mengen, Meldungen, Chargen, Termine und Material. Nur vor der Freigabe; vorhandene Arbeitsgänge nur nach „Ersetzen“. Gesperrte oder gelöschte Arbeitsplätze nennt die Prüfung vor der Freigabe. Die Werkzeugliste gilt in ihrer heutigen Fassung |
| Abschließen mit Fehlmenge | geht, aber erst nach einer Rückfrage mit Gutmenge und Nacharbeit; für den Rest entsteht kein neuer Fertigungsauftrag |
| Änderung des Kunden, Stand ohne Eingabe | gilt, was die Werkstatt gemeldet hat, z. B. „Position 10: 40 von 100 gefertigt“; nur ohne Rückmeldung „Noch nicht begonnen“ |
| Neuer Index | ersetzt den Arbeitsplan nur, solange keine Rückmeldung daran hängt, auch keine zurückgenommene |
| Von Hand angelegt | zählt mit seiner Menge, jedes Stück einmal, der Reihe nach je Teillieferung: Bei 60 von 100 legen Automatik, „Fehlende anlegen“ und `CO05` nur die übrigen 40 an. Am Rest steht, was wer schon deckt. Ein Storno des Kunden erreicht auch ihn |
| Kundenänderung neben einem von Hand angelegten | trifft nur den Rest (100 → 130: aus 40 werden 70). Wird der Rest null, bricht das Programm ihn vor der Freigabe ab; danach fragt es: „Von diesem Auftrag ist nichts mehr nötig.“ Will der Kunde später wieder mehr, entsteht von selbst ein neuer |
| Selbsttätigen gekürzt, dafür von Hand angelegt | beides zusammen deckt die Position: Aus 75 + 25 werden bei 120 dann 95 + 25. Eine Kürzung ohne Ersatz bleibt Entscheidung der Arbeitsvorbereitung |
| Von Hand zusätzlich angelegt | bleibt Zusatz, solange der Kunde nichts ändert, denn dafür gibt es Gründe (Ersatz für Ausschuss, Reserve). Will der Kunde mehr, zählt der Zusatz zuerst |
| Von Hand angelegter wird größer, kleiner oder abgebrochen | der selbsttätige Rest gleicht sofort aus (60 → 45 → 60 ergibt wieder 100); nach der Freigabe oder mit eigener Menge der Arbeitsvorbereitung als Frage |
| Kunde will weniger, als von Hand eingeplant ist | fragt am von Hand angelegten, den jüngsten zuerst, auch vor der Freigabe. Ohne Menschen ändert sich seine Menge nie |
| Schon Geliefertes | wird nicht noch einmal gefertigt. Festgehalten ist je Fertigungsauftrag, wie viel aus ihm versandt ist: Die ältesten liefern zuerst, jeder erst nach der Freigabe; was keiner hat, kam aus dem Lager. Das gilt auch, wenn er danach abgebrochen wird |
| Lieferung aus dem Lager vor der Freigabe | ändert zunächst nichts, es steht „mehr eingeplant als bestellt“ da. Spätestens die Freigabe gleicht ab: Ein selbsttätiger wird kleiner oder entfällt, am von Hand angelegten fragt es. Freigegeben wird er dabei noch nicht; die Ablehnung nennt die neue Menge. Eine Karte über zu viele Stück entsteht so nicht |
| Lieferung aus dem Lager nach der Freigabe | rechnet das Programm dem freigegebenen zu, auch wenn dort noch nichts gemeldet ist. Es kann nicht unterscheiden, ob Teile ohne Meldung hinausgingen oder aus dem Lager kamen |
| Frage nach einer Kundenänderung | nennt Bestellmenge und Anteil: „Bestellt sind jetzt 130 St. Dieser Auftrag braucht davon 70 St.“ |
| Mehr oder weniger eingeplant als bestellt | steht in `CO01`, `CO02` und in `CO05` unter „Menge weicht ab“, mit Stückzahl. Gezählt sind alle geltenden Fertigungsaufträge der Position, abgeschlossene mit ihren guten Stück, ohne Versandtes |
| Weiteren anlegen in `CO01` | fragt nach der Menge und schlägt den offenen Rest vor, gerechnet wie in `CO05`. Ist alles gedeckt, bleibt das Feld leer und nennt, was deckt; mehr geht nur mit einer eingetragenen Menge. Den ersten legt weiter ein Klick an, ohne schon Geliefertes |
| Von Hand und Automatik im selben Augenblick | zusammen die bestellte Menge; war die Automatik schneller, als die Seite `CO01` zeigt, wird das Anlegen abgewiesen und nennt den vorhandenen. Ebenso, wenn der Kunde die Menge inzwischen geändert hat: Am Feld stehen die neue Bestellmenge und was noch fehlt |
| Umleiten am Gerät | Tippt der Scanner, während „Fertig“ den Fokus hat, landet der Code im Scanfeld; ein Enter bucht nie den vorigen Auftrag |
| Scancode | eigener kleiner QR-Erzeuger statt neuer Bibliothek; ein Format für alle Objektarten im Kern |

## Offene Punkte mit Empfehlung

1. Das Schichtmodell kennt nur die Dauer der Pause, nicht ihre Uhrzeit. Empfehlung: bis dahin die Mitte der Schicht annehmen, später den Pausenbeginn am Schichtmodell pflegen.
2. Kamera des Handys als Scanner: nur wo der Browser Codes selbst erkennt. Empfehlung: Handscanner bleibt der Regelfall.
3. Selbsttätige Freigabe für Wiederholteile mit unverändertem Arbeitsplan: nicht gebaut. Empfehlung: nach drei Monaten Betrieb entscheiden, wie im Konzept vorgesehen.
4. `IRueckmeldemaske` hat noch keinen Anbieter; das Gerät zeigt ihre Felder erst, wenn das erste Modul sie liefert.

## Für die Release-Notizen

- **Was ist nach dem Update zu tun?** (Arbeitsvorbereitung)
  - Neu bestätigte Kundenaufträge bekommen ihren Fertigungsauftrag von selbst. Ältere nicht, damit nichts doppelt gefertigt wird, was schon mit Papier läuft.
  - Öffnen Sie einmal `CO05` und dort „Ohne Fertigungsauftrag“. Die Liste zeigt alle bestätigten Positionen, von denen noch etwas zu liefern ist, die dringendsten zuerst.
  - **Läuft schon mit Papier?** Ankreuzen und „Kein Fertigungsauftrag nötig“. Die Position verschwindet aus der Liste; unter „Ausgeblendet“ steht, wer das wann entschieden hat, und dort lässt es sich zurücknehmen. Erledigen Sie das bald: Ändert sich der Kundenauftrag vorher, legt das Programm den Fertigungsauftrag an.
  - **Noch nicht begonnen?** Ankreuzen und „Fertigungsaufträge anlegen“. Danach steht je Position die neue Nummer da oder der Grund, warum es nicht ging, zum Beispiel ein fehlender Arbeitsplan. Schon Geliefertes wird abgezogen.
  - Freigegeben wird wie immer erst von Ihnen. Ist die Liste leer, ist nichts mehr zu tun; auf der Startseite steht sonst an der Kachel „Fertigungsaufträge“, wie viele fehlen.
- **Freie Teile ohne Artikel** bekommen auch künftig keinen Fertigungsauftrag von selbst, weil das Programm nicht weiß, ob sie gefertigt oder gekauft werden. Sie stehen in derselben Ansicht unter dem Schalter „Freie Teile“. Zugekauftes ankreuzen und „Kein Fertigungsauftrag nötig“.
