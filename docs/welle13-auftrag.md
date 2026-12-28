# Welle 13: Aufträge und Auftragsbestätigung (Paket 1)

Notizen für Freigabe und Backlog. Fachlich gilt das [Konzept](konzepte/auftrag.md), Abweichungen stehen dort in Abschnitt 17.

## Neuigkeiten für Anwender

- **Auftrag aus dem Angebot:** Am angenommenen Angebot legt „Auftrag anlegen“ den Auftrag mit Mengen, Preisen und Bestellung an.
- **Auftrag ohne Angebot:** `VA01`, Kunde wählen, Bestellnummer, Artikel oder Zuschnitt und Menge eintragen. Der Preis kommt aus einem noch gültigen Angebot oder aus der Preisliste, mit dem Stand vom Bestelleingang.
- **Bestellung am Telefon:** „Bestellt“ auf „am Telefon“ stellen und den Namen des Bestellers notieren. Zuschnitte und Lagerartikel sagt der Vertrieb selbst zu.
- **Termine:** Das Programm schlägt den Versandtag aus Lieferzeit und Betriebskalender vor. Die Arbeitsvorbereitung sagt alle Vorschläge mit einem Klick zu oder trägt andere Tage ein.
- **Auftragsbestätigung:** „Bestätigen“ (Strg+Enter) erzeugt das PDF und legt es am Auftrag ab. Danach stehen Preise und Termine fest.
- **Überblick:** `VA05` zeigt die laufenden Aufträge und bei wem sie gerade liegen.
- **Doppelte Bestellung:** Steht die Bestellnummer schon in einem anderen Auftrag desselben Kunden, fragt das Programm nach dem Grund.
- **Aufträge einstellen (`OVA1`):** übliche Lieferzeiten, wer zusagt, Umsatzsteuer in der Auftragsbestätigung.
- **Belegangaben (`OMB1`):** „aus Platte …“ und die eigene Artikelnummer sind jetzt zwei Angaben. „aus Platte …“ ist ab Werk aus. Bisherige Einstellungen gelten für beide weiter.

## Entscheidungen

Fachlich:

- „Bestätigen“ fragt nur zurück, wenn es Hinweise gibt, zum Beispiel eine fehlende Bestellung als PDF.
- Beim Bestätigen gilt für Selbstzusagen der Wunschtag, frühestens der früheste Termin.
- Eine andere Zahlungsbedingung als beim Kunden oder im Angebot braucht eine Freigabe, wie im Angebot.
- Wer einen Preis des Auftrags eingetragen hat, gibt ihn nicht frei, auch nicht als Administrator.
- Regeneratvorgabe des Kunden und fehlende Bestellung halten nicht an, sie warnen.
- Die Arbeitsvorbereitung sieht weder Preise noch das PDF; die Termine stehen im Auftrag.

Technisch:

- Zusagen haben eine eigene Version je Einteilung. Vertrieb und Arbeitsvorbereitung können gleichzeitig arbeiten.
- Alle Tabellen aus Abschnitt 13 des Konzepts gibt es schon; gefüllt werden nur die von Paket 1.
- Einmalkosten und Staffel rechnet weiter nur das Modul Angebot (`IAngebotAuskunft`).

## Offen

- Fachkundig prüfen, bevor die erste echte Auftragsbestätigung hinausgeht: alle Belegtexte (ab Werk nur gekennzeichnete Beispiele).
- Grenzen 5 % und 500 € sind fest; einstellbar mit Paket 2.
- Gebaut werden später: Abgleich mit der Bestellung und Aufgaben (Paket 2), Änderung, Storno und Teillieferung (3), Kundenblatt und Wiederholteil (4), Rahmen (5).
- BACKLOG „Nummer unserer Platte auf dem Beleg“ (Welle 8) ist erledigt.

## Abnahme Teil A (28.12.)

Behoben, die Serverfehler je mit einem Test, der vorher rot war:

- Angebot in anderer Währung: Der Betrag galt ungerechnet als Preis des Auftrags. Jetzt gibt es keinen Preis, der Grund steht dabei.
- Wer nur die Preiseinheit änderte (je 10 statt je 100), galt nicht als Preisbearbeiter und konnte selbst freigeben.
- Mehrere Bestätigungen zugleich gaben einen Serverfehler, jetzt eine Konfliktmeldung. Ein Termin, den der Vertrieb noch nicht gesehen hat, geht nicht hinaus.
- Der vorgeschlagene Versandtag konnte ein Samstag sein und ließ sich dann nicht zusagen. Ein verstrichener Termin wird durch den neuen Vorschlag ersetzt.
- Die Lieferzeit des Angebots gilt vor der des letzten Auftrags.
- „Galt nur bis“ nennt den letzten Gültigkeitstag; vorher stand er als Ablauftag da.
- Kam die Zusage oder Freigabe, während die Seite des Vertriebs offen stand, meldete „Bestätigen“ weiter offene Punkte. Jetzt wird nachgeladen.
- Zuschnitt ohne Oberfläche zeigte vier offene Punkte, jetzt zwei (Preis und Oberfläche).
- Ein Preis von Hand rechnet sofort; der Grund wird erst beim Sichern verlangt.
- Die Arbeitsvorbereitung sagt mit Strg+Enter zu.

Offen aus der Abnahme:

- **Modul Angebot, vor der ersten echten Fremdwährung:** Kalkulierte Preise stehen in Euro und kommen ungerechnet in ein Angebot in anderer Währung (35,22 € werden 35,22 DKK). Listenpreise meldet das Angebot richtig. Der Auftrag übernimmt den angenommenen Preis.
- Die Grenze von 500 € für Preise ohne Vergleich gilt als Zahl auch in Fremdwährung.
- „Artikel anlegen und hier zuordnen“ steht bei der Arbeitsvorbereitung, die am Auftrag nichts zuordnen darf.
- Die Arbeitsvorbereitung findet wartende Aufträge nur über `VA05` (Aufgaben kommen mit Paket 2).
- Einmalkosten lassen sich im Auftrag nur aus einem Angebot übernehmen.
- Zwei gleiche telefonische Bestellungen ohne Nummer erkennt das Programm nicht als doppelt.
- Angehängte Dateien allein gelten beim Verlassen der Seite nicht als ungesichert.
