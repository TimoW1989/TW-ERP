# Welle 8: Angebot, Paket 3 „Freigabe, Nachfassen, Abschluss“

Stand 24.12.2026. Maßgeblich ist das Konzept [Angebot](konzepte/angebot.md); hier stehen Stand, Entscheidungen und offene Punkte.

## Gebaut

- **Freigabe, die sperrt:** Ohne nötige Freigabe gibt es kein endgültiges Angebot, auch nicht über die Schnittstelle. Der Knopf „Ausgeben“ heißt dann „Freigabe anfordern“. Wer freigeben darf, bekommt eine Aufgabe, entscheidet in VA22 mit „Freigeben“ oder „Zurückgeben …“ (mit Grund); danach kommt eine Aufgabe zurück.
- **Nachfassen:** 7 Arbeitstage nach dem Versand und 3 Arbeitstage vor dem Ablauf je eine Aufgabe. **VA25** zeigt offene Angebote nach Termin, dort und in VA22 hält „Nachgefasst …“ Gespräch und nächsten Termin fest.
- **Bestellung und Absage** in VA22: ganz oder je Position, Menge aus der Staffel mit einem Klick, Bestellnummer und Bestelldatum. Abgelaufen, neuer Zeichnungsindex, neuer Preisstand und Sperren stehen im Dialog und verlangen einen Grund. „Wieder öffnen …“ nimmt beides zurück.
- **Preise vereinbaren:** Nach der Bestellung schlägt ein Dialog die bestellten Preise als Preisvereinbarung vor (VK19).
- **OVA2:** Freigabegrenzen, Vier-Augen, Fristen, Gültigkeit und Umsatzsteuer.
- **Vertrag `IAngebotAnnahme`** und vier Ereignisse für das spätere Auftragsmodul. VA22 benutzt denselben Weg.

## Entscheidungen

| Frage | Entscheidung | Warum |
|---|---|---|
| Welche Gründe verlangen eine Freigabe? | Wert über 10.000 €, Nachlass über 5 %, unter der Preisgrenze immer; dazu aus dem Konzept: freier Preis ohne Vergleich über 500 € je Mengenzeile, Gültigkeit über 90 Tage, andere Zahlungsbedingung | Die ersten drei sind entschieden, der Rest steht in der Konzepttabelle und ist in OVA2 einstellbar, bis auf die Zahlungsbedingung |
| Welcher Wert zählt bei Staffel und Alternative? | der höchste mögliche, mit Alternative und Wunschpositionen | Der Kunde darf ihn so bestellen |
| Genau an der Grenze? | frei | „über“ heißt darüber |
| Preisgrenze nicht lesbar? | Jeder Nachlass braucht die Freigabe | Im Zweifel fragt das Programm |
| Was hebt eine Freigabe auf? | jeder niedrigere Preis und jeder neue Grund; ein höherer Preis nicht; eine neue Version beginnt ohne Freigabe | Freigegeben ist ein bestimmter Stand |
| Vier-Augen für Administratoren? | ja, abschaltbar in OVA2 | sonst wäre die Regel leicht zu umgehen; ein Ein-Personen-Büro braucht den Schalter |
| Wer gibt frei? | ab Werk nur die Rolle Administrator | Eine Rolle Vertriebsleitung gibt es nicht; das Recht lässt sich in PFCG jeder Rolle geben |
| „Abgelaufen“ | kein Status, nur eine Anzeige; verlängern heißt neue Version | Das PDF beim Kunden nennt das alte Datum |
| Bestellung vor „Versendet“ | möglich | Die Meldung wird oft vergessen, die Bestellung ist trotzdem da |
| Menge zwischen zwei Staffeln | Preis der erreichten Stufe; unter der kleinsten kein Preis | So ist die Staffel angeboten |
| Einmalkosten | folgen ihrem Teil | Ohne Teil kein Werkzeug |
| Dieselbe Bestellung zweimal | zweite Meldung ändert nichts (`Vorhanden`) | Das Auftragsmodul darf wiederholen |
| Anfrage | wird „Angeboten“ oder „Verloren“, solange kein anderes Angebot dazu läuft | ein Klick weniger in KA22 |
| Preisvereinbarung | Vorschlag mit allen Staffeln für ein Jahr, der Mensch bestätigt; nicht für Zuschnitte und Einmalkosten | Eine Vereinbarung bindet den Betrieb |
| Demomandant | Grenze für freie Preise aus | Die Demoangebote sollen sich ausgeben lassen |

## Von Hand gerechnet

| Fall | Rechnung | Ergebnis |
|---|---|---|
| Nachlass 18,32 → 17,00 | 1,32 / 18,32 | 7,2 %, Freigabe |
| Angebotswert | 718,20 + 9.281,80 = 10.000,00; ein Cent mehr | frei; Freigabe |
| Nachlass | 4,99 % und 5,00 %; 5,01 % | frei; Freigabe |
| Preisgrenze | (10,80 + 40,00) × 1,15 = 58,42, je Stück 5,84, je 10 Stück 58,40 | 58,40 frei, 58,39 darunter |
| Höchstwert | max(4.000; 9.000 + 500) + 600 + 50 | 10.150 |
| Staffel | 199 × 18,32; 300 × 15,50; 800 × 13,80 | 3.645,68; 4.650,00; 11.040,00 |
| Bestellwert | 100 × 35,22 / 10 + 132,00 | 484,20 |
| Fristen | Versand Di 12.01.2027 + 7 Arbeitstage; Ablauf 11.02. − 3 Arbeitstage | 21.01.; 08.02. |

## Datenbank

Eine Migration `Abschluss` im Modul Angebot, nur neue Spalten und die Tabelle `nachfassung`. Bestand: Grenzen auf Auslieferung; offene versendete Angebote bekommen als Termin Versand + 9 Kalendertage und Ablauf − 5 Kalendertage, weil SQL den Betriebskalender nicht kennt.

## Offen

- VA25 und OVA2 haben keine Kachel auf der Startseite und keinen Knopf in VA22, damit vorhandene Bildvorlagen gleich bleiben. Erreichbar über Transaktionscode, Suche, Hilfe, Aufgaben und den Link im Angebot. Eine Kachel wäre der nächste kleine Schritt.
- Die Preisgrenze kommt auf Cent je Preiseinheit gerundet aus der Kalkulation und wird umgerechnet; bei großen Preiseinheiten ist der Vergleich entsprechend grob.
- Die Bestellung des Kunden als Datei kann der Vertrag annehmen, der Dialog fragt noch nicht danach.
- `IAngebotAuskunft` kommt mit dem Auftragsmodul, Paket 4 (Auswertungen) ist nicht gebaut.
- Elf vorhandene Bildvorlagen aus `angebot.visual.ts` weichen ab und sind bewusst nicht neu erzeugt: neuer Freigabetext und Knopf „Freigabe anfordern“ (Staffel, Anzeigen), „Regenerat“ statt „Rezyklat“ aus Welle 7 (Zuschnitt, Toleranz). Die Vorlage „Toleranz“ zeigt außerdem das Datum „gültig bis“ und hängt damit am Tag.
