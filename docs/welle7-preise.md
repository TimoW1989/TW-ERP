# Welle 7: Preise, Paket 3 „Vereinbarung und Pflege“

Stand 23.12.2026, Zweig `welle7/preise3` auf v2026.12.23. Regeln: [Konzept](konzepte/preise.md), Endpunkte: `ENTWICKLUNG.md` „Verkaufspreise“, Tests: `TESTSTRATEGIE.md`.

## Was gebaut ist

- **Vereinbarte Preise (VK19):** Preis für Kunde, Artikel und Index mit Staffel, Zeitraum und dem Beleg, aus dem er stammt. Er geht Kundenblatt und Standard vor, auch wenn er höher ist, und wird
  nicht noch einmal gerundet. Beenden statt löschen, mit Grund. Überschneidung und Beginn in der Vergangenheit fragt der Dialog vorher ab.
- **Preise gemeinsam ändern (VK15, nur Administrator):** Prozent oder Betrag je Einheit, Vorschau alt und neu je Zeile, dann je Liste ein Entwurf. Zurücknehmen geht, bis eine der neuen Versionen
  freigegeben ist. Nichts wirkt rückwirkend, auch nicht bei einer späten Freigabe.
- **Einlesen aus CSV:** neue Liste oder neue Version. Spalten werden erkannt und je Kopfzeile gemerkt, Fehler stehen an der Zeile. „1.250“ hält an, bis gesagt ist, was der Punkt bedeutet.
  Die Datei liegt danach als Original an der Liste.
- **Ablauf:** Aufgabe vor dem Ende eines Kundenblatts (Vorwarnzeit in OVK1, ab Werk 30 Tage); eine Folgeversion erledigt sie. Der Text nennt keinen Preis.
- **Am Kunden (BP02):** Abschnitt „Preise“ mit Blättern und Vereinbarungen, nur mit `preise.liste.sehen`.
- **Druckansicht** der Liste aus dem Browser, ohne Bemerkungen und Bearbeiter; was nicht gilt, trägt einen deutlichen Vermerk.
- **Ereignis** `preise.liste.gueltig` bei der Freigabe, mit dem Beginn, ohne Preise.

## Nahtstelle für das Angebot

`IPreisvereinbarung` in `TwErp.Preise.Contracts`:

1. Nach der Annahme je Position einen `Vereinbarungswunsch` bilden (Preis so, wie er auf dem Beleg steht) und mit `VorschlagenAsync` zeigen, was entstünde.
2. Nach dem Bestätigen `AnlegenAsync`: alle oder keine, eigene Transaktion, also nach dem Sichern des Angebots. Ein zweiter Aufruf für dieselbe Belegposition legt nichts an (`Vorhanden`).
3. `ZuAsync` liefert die Vereinbarungen zu Kunde und Artikel für „zuletzt vereinbarter Preis“; das Recht prüft hier der Aufrufer.

## Von Hand gerechnet

Zuschnitt des Konzepts: 11,625 kg je Stück, Standard 6,80 €/kg, Kundenblatt 6,50 €/kg bis 30.06.2027.

| Fall | Rechnung | Ergebnis |
|---|---|---|
| Beispiel 6, 4 Stück am 15.03.2027 | 11,625 × 6,50 = 75,5625 → 75,56; × 4 | 302,24 € |
| Beispiel 7, am 01.07.2027 | abgelaufen: 11,625 × 6,80 = 79,05; × 4 | 316,20 € mit Warnung |
| Beispiel 8, 23 mm aus 25 mm | Gewicht der 25-mm-Platte, nicht 10,695 kg | 316,20 € |
| Beispiel 9, Rundungsstufe 0,05 | 75,5625 → 75,55; × 4 | 302,20 € |
| Vereinbart 72,90 € je Stück, 4 Stück | 4 × 72,90, das Kundenblatt gäbe 302,24 | 291,60 € |
| Vereinbart 80,00 €, 10 Stück | teurer als 755,60 (Kundenblatt) und 720,80 (Standard), gilt trotzdem | 800,00 € |
| Staffel ab 50 und ab 100, 75 Stück | 75 × 60,00 | 4.500,00 € |
| Vereinbart 6,00 €/kg, 4 Stück | 11,625 × 6 = 69,75; × 4 | 279,00 € |
| Preisrunde +4 % | 6,80 × 1,04 = 7,072; 6,20 × 1,04 = 6,448 | 7,07 und 6,45 € |
| Preisrunde −3 % | 12,50 × 0,97 = 12,125, kaufmännisch | 12,13 € |

## Gemessen (200 Listen, 50.000 Zeilen, Entwicklungsrechner, Debug)

| Vorgang | Zeit |
|---|---|
| Preisauskunft | Median 42,9 ms, höchstens 59,1 ms (Ziel: Median unter 50 ms) |
| Preisauskunft, 50 Blätter desselben Kunden mit 12.500 Zeilen | Median 43,1 ms, höchstens 86,7 ms |
| VK15: Vorschau aller 200 Listen | 1,5 s |
| VK15: 200 Entwürfe mit 50.000 Zeilen anlegen | 16,9 s |
| VK15: zurücknehmen | 0,1 s |

## Annahmen

1. Eine Vereinbarung gilt erst ab ihrer kleinsten Menge; darunter gelten Kundenblatt und Standard, die Auskunft weist darauf hin.
2. Bei Überschneidung gilt die mit dem späteren Beginn, bei gleichem Beginn die jüngere. Gesperrt wird nichts, nur gewarnt.
3. Eine Vereinbarung für einen Zeichnungsindex gilt nicht für den nächsten; die Auskunft nennt sie als Hinweis.
4. VK15 braucht das Freigaberecht; Vertrieb darf Listen anlegen und einlesen, aber keine Preisrunde fahren.
5. Vereinbaren und Beenden darf der Vertrieb ohne Freigabe, weil ein Beleg dahintersteht.

## Offen

- **PDF der Preisliste über den Belegdienst und Ablage im dms:** braucht eine Belegart „Preisliste“ im Modul `druck`. Bis dahin Druckansicht im Browser, „Als PDF speichern“ im Druckdialog.
- Aufgabe vor dem Ende einer einzelnen Vereinbarung und ein eigener Hinweis auf lange unveränderte Standardpreise (VK15 zeigt „Preise seit“ und sortiert danach).
- Gleitklausel: Materialgewicht und Basispreis werden aufbewahrt, gerechnet wird nicht.

## Ungeprüft

- Echte Preisblätter von Kunden; die CSV-Beispiele sind erfunden. XLSX liest das System nicht.
- Viele Benutzer gleichzeitig; Ausdruck auf Papier.
