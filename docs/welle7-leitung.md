# Welle 7: Leitungsübersicht, Nummern im Befehlsfeld, Hilfe, KA21

Vier Bedienhilfen. Keine Migration, keine neue Tabelle, kein neues Paket.

## 1. Fristen im Betrieb (Startseite)

- Recht `vorgang.leitung.sehen` (setzt `vorgang.alle.sehen` voraus), vorbelegt nur für Administrator. Ohne Recht gibt es weder Bereich noch Abruf.
- Drei Zeilen: Aufgaben, Anfragen (Angebotsfrist), Angebote (Gültigkeit). Je Zeile überfällig, heute, diese Woche und bei wem es liegt
  (höchstens drei Namen, das Überfällige zuerst). Jede Zahl von Aufgaben und Anfragen öffnet SBWP oder KA22 mit genau diesem Filter.
- Jede Quelle prüft zusätzlich ihr eigenes Leserecht. Die Antwort enthält nur Zahlen und Namen, keine Kosten und keine Preise.
- Grenzen: `Zeitgrenzen` im Kern, fest Europe/Berlin, Woche Montag bis Sonntag. „Diese Woche“ heißt ab morgen bis Sonntag; die drei Zahlen
  überschneiden sich nicht. Eine Aufgabe ist ab ihrer Uhrzeit überfällig, eine Anfrage ab dem Tag nach der Frist.
- Eine Anfrage liegt beim Kalkulator, solange eine Position ohne offene Rückfrage noch nicht fertig ist, sonst beim Vertrieb.
- `GET /api/vorgang/leitung`; Filter `faellig=Ueberfaellig|Heute|Woche` und `bei=` in den Listen der Aufgaben und Anfragen.
- „Meine Aufgaben“: Ist nichts Eigenes offen, aber bei anderen etwas überfällig und sichtbar, nennt die Seite die Zahl und verweist darauf.

## 2. Nummern im Befehlsfeld

- Nummer eingeben, Enter: Der Beleg öffnet sich. Bei mehreren Treffern steht eine Auswahl mit Art und Bezeichnung da. T-Codes gehen vor.
- Erweiterungspunkt `INummernsuche` im Kern; Anbieter in Kalkulation (Anfrage, Kalkulation), Material, Partner und Angebot.
- `GET /api/system/nummern?nummer=`. Jeder Anbieter prüft sein Leserecht; fehlt es, ist die Meldung dieselbe wie bei einer unbekannten Nummer.

## 3. Hilfe

- F1 oder „?“ im Kopf, dazu `/nhilfe` und `?` im Befehlsfeld. Links die Seite (Zweck, Schritte, Tasten, verwandte T-Codes), rechts die Suche über alle
  T-Codes, die der Benutzer aufrufen darf. Eingaben auf der Seite bleiben stehen.
- Texte stehen je T-Code in `web/src/lib/hilfe.ts`. `hilfe.test.ts` wird rot, wenn ein T-Code keinen Text hat.

## 4. KA21

Beim Anlegen gibt es nur noch „Anfrage anlegen“ (Strg+S) im Seitenkopf; er legt Kopf und Zeilen zusammen an. „Übernehmen“ steht nur noch an der
Vorschau einer bestehenden Anfrage.

## Annahmen

- Nur Administrator hat das Recht vorbelegt; einer Leitungsrolle gibt man es in PFCG.
- Damit die Startseite bei 1707×960 weiter ohne Scrollen passt, sind ihre Abstände eine Stufe kleiner (Tokens).

## Einschränkungen und offen

- **Angebote:** Die Zahlen führen zur Liste der versendeten Angebote, nach Gültigkeit sortiert, nicht auf den Zeitraum gefiltert; „bei wem“ fehlt.
  Der Browser zählt bis 200 Angebote, darüber steht „200+“. Vollständig wird es mit `faellig` in der Angebotsliste und einer `IFristenuebersicht` im Modul.
- **Bilder:** Das „?“ ändert die Kopfzeile auf allen Seiten. Neu aufgenommen sind nur Startseite, Aufgaben, Anfragenliste, KA21-Vorschau und Hilfe.
  Alle übrigen Vorlagen einmal bei der Abnahme neu aufnehmen.
- **Höhe der Startseite:** Geprüft ist Administrator mit Übersicht ohne eigene Aufgaben. Hat der Benutzer zusätzlich eigene Aufgaben und alle Kacheln,
  reicht die Seite rechnerisch rund 30 px über 960 px hinaus; auch vor dieser Welle passte sie mit eigenen Aufgaben nicht ganz.

## Messung der Startseite

Administrator, Demomandant, Release, je 30 Aufrufe im Wechsel vorher/nachher, Median: Kacheln sichtbar 123/113 ms, erster Inhalt 72/72 ms, letzte
Antwort 139/118 ms, 7/9 Abrufe. Der Unterschied liegt im Rauschen; die Übersicht selbst braucht 19 ms.
