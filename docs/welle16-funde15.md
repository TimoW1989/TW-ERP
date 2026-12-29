# Testrunde auf v2026.12.34: Vertriebsinnendienst am Telefon, Urlaubsvertretung in der Arbeitsvorbereitung

Stand 29.12.2026, gespielt an der laufenden Anwendung mit Demodaten. Vorherige Runden: Kalkulation, Arbeitsvorbereitung, erster Arbeitstag, Systemverwalter, Meister, Lager, Umgehen der Freigaberegeln.
Einstufung: schwer = falsche Zahl, Datenverlust, Rechteverletzung, Sackgasse; mittel; klein.

## Durchgespielt

1. **Vormittag, Vertrieb:** Zuschnitt in `VK33` nur mit der Tastatur, daraus Angebot mit Lagerartikel und kalkuliertem Drehteil (drei Staffeln, Programmierung einmalig), PDF. Bestellung mit anderen Mengen und Terminen, Auftrag, Rückfrage der
   Arbeitsvorbereitung beantwortet, Auftragsbestätigung Version 1.
2. **Kunde ändert zweimal:** erst doppelte Menge, früherer Termin und Aufteilung in zwei Lieferungen; dann, solange das noch offen war, Storno einer Position. Version 2.
3. **Nachmittag, Arbeitsvorbereitung als Vertretung:** Fremdleistung, Rückfrage, Zusage, Stand der Fertigung, Teillieferung, Überlieferung, Liefertag in der Zukunft, Rücknahme.
4. **Reststorno** nach der Teillieferung, bestätigt vom Administrator, Version 3. Halt.
5. **„Wann kommt mein Teil?“** über Befehlsfeld und `VA05` mit Bestellnummer, Zeichnung, Artikel, Bezeichnung und Kunde.
6. **Telefonauftrag** in `VA01`, 1280 px und dunkel: gesperrter Kunde, Regenerat gegen die Vorgabe, freie Position mit 200 Zeichen ohne Leerzeichen, unsinnige Mengen, fehlender Besteller, zwei Reiter.

## Mittel

### 1. Änderung nach der Bestätigung: Ein Klick sagt früher zu, als möglich ist (behoben)

Nachstellen: Bestätigter Auftrag, Drehteil 60 Stk, 15 Arbeitstage Lieferzeit und 3 Tage Fremdleistung. Der Kunde will 120 Stk und wünscht den 22.01.2027. Arbeitsvorbereitung öffnet die Änderung und klickt „Stand und Termine melden“.

- Vorher: Vorbelegt war der Wunsch 22.01., obwohl der früheste Termin der 25.01. ist. Der Klick sagte ihn zu, ohne Hinweis und ohne Grund; er stand danach in der Auftragsbestätigung Version 2. Vor der ersten Bestätigung lehnt das Programm
  denselben Tag ohne Grund ab ([Auftrag](konzepte/auftrag.md), Abschnitt 6).
- Jetzt: Vorbelegt ist nie ein Tag vor dem frühesten Termin. Er steht neben dem Wunsch („gewünscht 22.01.2027, frühestens 25.01.2027“). Früher geht mit Grund; das Feld heißt dann „Grund für den frühen Termin“.
- Früheste Tage: Bei mehr Stück, einem anderen Teil oder einer neuen Position zählt die Lieferzeit ab heute, sonst ab der ersten Bestätigung. Ohne Mehrmenge und anderes Teil bleibt der schon zugesagte Tag ohne Grund zulässig.

### 2. Geänderte Auftragsbestätigung bleibt liegen (offen, Entscheidung nötig)

Bestätigt der Administrator einen Storno, entsteht die neue Version, aber der Vertrieb bekommt keine Aufgabe, sie zu versenden. Nur `VA05` nennt „Wartet auf: Vertrieb“; in der Aufgabenliste und auf der Startseite steht nichts. In der Testrunde
blieben Version 2 und 3 „nicht versendet“, während schon geliefert wurde.
Empfehlung: Aufgabe „Auftragsbestätigung versenden“ für den Betreuer, sobald eine Version ausgegeben und nicht versendet ist, erledigt durch „Versendet“.

### 3. Wunsch am Samstag wird Montag, obwohl Freitag ginge (offen, bewusste Regel)

Wunsch 09.01.2027 (Samstag), möglich ab 08.01.: Vorgeschlagen wird Montag, 11.01. Der Kunde bekommt die Ware nach seinem Termin.
Empfehlung: den Arbeitstag davor vorschlagen, wenn er nicht vor dem frühesten Termin liegt, sonst wie bisher den danach.

### 4. `VK33` nennt am Preis ein Gewicht ohne Bezeichnung (offen)

Neben dem Positionspreis steht „69,16224 kg“. Das ist das Gewicht vor dem Hobeln, nach dem der Preis rechnet; geliefert werden 62,25 kg. Wer am Telefon nach dem Gewicht gefragt wird, liest das falsche vor.
Empfehlung: dort das Fertiggewicht mit zwei Nachkommastellen, das berechnete Gewicht nur in der Herkunft des Preises.

### 5. Suche der Arbeitsvorbereitung in `VA05` findet laufende Aufträge nicht (offen)

Die Liste ist auf „Wartet auf: Arbeitsvorbereitung“ vorbelegt. Die Vertretung sucht die Bestellnummer am Telefon und liest „Kein Auftrag passt zu Suche und Filter“. „Filter zurücksetzen“ löscht auch das Suchwort, sie tippt es neu.
Das Befehlsfeld findet den Auftrag sofort. Empfehlung: Trifft die Suche nur außerhalb der Vorbelegung, „1 Treffer in allen laufenden Aufträgen“ anbieten; „Filter zurücksetzen“ lässt das Suchwort stehen.

## Klein (nur notiert)

| Wo | Was | Empfehlung |
|---|---|---|
| Auftrag, Rückfrage | Langes Wort ohne Leerzeichen wird abgeschnitten | umbrechen wie bei der Bezeichnung |
| Stand der Fertigung | Leer gemeldet heißt „Noch nicht begonnen“, auch wenn schon geliefert ist | dann „Teilweise geliefert“ |
| Storno bei Teillieferung | Ein Reststorno braucht Vertrieb, Arbeitsvorbereitung und Administrator | so gewollt; Dauer beobachten |
| Preis nach Reststorno | Herkunft wechselt von „Angebot“ zu „Kundenblatt“, der Preis ist derselbe | Herkunft lassen, wenn der Preis gleich bleibt |
| `VA05` | Lieferscheinnummer ist nicht suchbar | aufnehmen, sobald es Lieferscheine gibt |
| `VA05` | „3 von 3 Aufträge“ | „Aufträgen“ |
| Menge | „-3“ und „0“ melden „Die Menge fehlt“ | „Die Menge muss größer als 0 sein“ |
| Auftragssperre | Sagt nicht, wer die Sperre aufheben kann | Zuständigkeit und Weg zum Kunden nennen |
| Regenerat | Als passende Neuware wird die ganze Platte genannt, nicht der Zuschnitt | auf „Zuschnitt“ verweisen |
| Rücknahme | „Position 30, 100:“ ohne Einheit | „100 Stk“ |
| Protokoll | Technische Namen („Prüfsumme des PDF“); neue Lieferung nach einer Rücknahme liest sich wie eine Änderung der alten | verständliche Namen, Lieferungen getrennt zählen |
| Abgleich | Frühere Zusage als gewünscht zählt als Abweichung und steht im Beleg; auch zu stornierten Positionen steht sie weiter am Auftrag | nur spätere nennen |
| Auftragsbestätigung | Lieferanschrift ohne „Werk Süd“; Anlieferzeiten stehen nur am Partner | klären, ob die Bezeichnung auf den Beleg gehört |
| Aufgabe „Preis weitergeben“ | Bleibt offen, obwohl angeboten und bestellt | mit dem Angebot erledigen |
| Aufgabenliste | Geordnet nach Wunschtermin: „heute, 15:00“ steht unter „18.01.“ | Terminaufgaben sind im Bau, nur zur Kenntnis |
| Angebot | „Vielen Dank für Ihre Anfrage Telefon Fr. Beispiel“ | Text für Anfragen am Telefon |
| `VK33` | „2 mm Abtrag beidseitig“ lässt offen, ob je Seite oder zusammen | „zusammen 2 mm“ |

Arbeitsvorbereitung und Preise: Am Auftrag, in der Änderung, in Liste, Suche und Schnittstelle stehen keine. Einen Klick weiter (Angebot, Kalkulation, Preisliste) sieht die Rolle sie; das ist bekannt und so eingerichtet.

## Von Hand nachgerechnet, alles richtig

- Zuschnitt: 0,64 × 0,415 × 0,020 × 930 = 4,94016 kg × 6,50 = 32,11 €; × 16 = 513,76 €. Fertig 18 mm: 4,446 kg, × 16 = 71,14 kg, × 6 = 26,68 kg.
- Regenerat: 0,5 × 0,3 × 0,020 × 930 = 2,79 kg, × 5 = 13,95 kg; 5 × 15,90 = 79,50 €, Mindestauftragswert 250 ergibt 170,50 € Zuschlag; mit 3 × 200,00 sind es 679,50 € ohne Zuschlag.
- Drehteil: 385,77 × 1,15 × 1,12 ÷ 0,98 = 507,01 für 50 Stk = 10,14 je Stk; 60 × 101,40 ÷ 10 = 608,40; 120 × 91,76 ÷ 10 = 1.101,12 €.
- Auftrag: Version 1 513,76 + 31,25 + 608,40 + 198,00 = 1.351,41; Version 2 ohne Ringe 513,76 + 1.101,12 + 198,00 = 1.812,88; Version 3 192,66 + 1.101,12 + 198,00 = 1.491,78 €.
- Termine ab 29.12.2026, 01.01. frei: + 3 = 04.01., + 5 = 06.01., + 15 = 20.01., + 18 = 25.01.2027. Überlieferung 5 % von 120 = höchstens 126.

## Gut gelöst

- Doppelklicks legen nichts doppelt an. Die Zurück-Taste fragt bei ungesicherten Eingaben, eine veraltete Seite erklärt sich, und die Eingaben bleiben stehen.
- Das Befehlsfeld führt mit der Bestellnummer direkt in den Auftrag, mit der Zeichnung in eine kurze Auswahl.
- Die Auftragsbestätigung ab Version 2 zeigt jede Änderung alt gegen neu. DEMOBELEG steht auf jeder Seite, als Wasserzeichen und im Dateinamen.
- Regenerat gegen die Kundenvorgabe hält den Auftrag an und nennt gleich die zwei Auswege.

## Nicht geprüft

Echter E-Mail-Versand, Beistellung, englische Belege, fremde Währung, Drucken auf Papier, Anfrageseite (im Umbau), Ausdauer mit vielen Aufträgen.
