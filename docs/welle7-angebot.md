# Welle 7: Angebot, Paket 2 „Zuschnitt und Artikel“

Stand 23.12.2026, Grundlage v2026.12.23 mit Belegangaben, Nachkalkulation, Leitungsübersicht und Kundenpreisen dieser Welle. Maßgeblich ist das Konzept [Angebot](konzepte/angebot.md); hier stehen Stand, Annahmen und Funde.

## Gebaut

- **Zuschnitt nach Maß und Lagerartikel** mit Preis und Herkunft aus der Preisauskunft; weitere Zuschnitte übernehmen das Material des vorigen. Zuschläge und das Auffüllen auf den Mindestauftragswert stehen als eigene Zeilen.
- **Ohne Anfrage:** VK33 „Ins Angebot“ (ein Klick), VA21 „Ohne Anfrage“ mit Kunde oder nur mit Namen; der Stammsatz lässt sich in VA22 zuordnen, dann gelten dessen Preise und Bedingungen.
- **Alternative und „auf Wunsch“:** an die Hauptposition gebunden, Betrag in Klammern, nicht in der Summe. Beim Zuschnitt legt „Alternative anlegen“ eine Kopie an.
- **Mengenhinweis** („36 statt 35 Stk kosten insgesamt 41,15 EUR weniger“) mit Übernahme; nur mit Recht auf Preislisten und Änderungsrecht, nie im Beleg.
- **Nachlass** einmal je Position für alle Mengen, jede Zeile bleibt änderbar, eine neue Menge erbt ihn.
- **„Kein Regenerat“:** Warnung an Zuschnitt und Artikel, sie hält nicht an.
- **Nachkalkulation:** „in der Anfrage geändert“ und „neuere Version verfügbar“ stehen an der Position; am ausgegebenen Angebot legt ein Klick eine neue Version mit neuen Mengen und Preisen an, der Nachlass bleibt.
- **Fristen:** Filter „Fällig“ und „bei“ in VA22; die Leitungsübersicht zählt Angebote am Server mit derselben Abfrage.
- **Belegbild:** Spalten nach Inhalt, Quadratmeter einmal, „Ihre Anfrage … vom …“ in einer Zeile, Toleranzen stehen am Maß: „1000 × 625 (DIN ISO 2768-m) × 20 mm ± 0,2“.
- **Toleranzen:** Vorgaben an einer Stelle (OMB1, „Toleranzen ohne andere Vereinbarung“): Dicke gehobelt ± 0,2 mm, pressblank −0/+4 mm, Länge und Breite von Zuschnitten nach DIN ISO 2768-m. Je Position änderbar, die Dicke auch unsymmetrisch („-0/+0,5“), Länge und Breite als ±.
- **Andere Dickentoleranz am gehobelten Zuschnitt:** VK33 und VA22 melden „Andere Toleranz: Ausgangsdicke prüfen“ und zeigen die übliche und die nächste vorhandene Platte mit Preis. Ohne Wahl lässt sich das Angebot nicht ausgeben. Das Endmaß im Beleg bleibt.

## Aufwand am Telefon

Bekannter Kunde, ein Zuschnitt, vom leeren VK33 bis zum fertigen PDF: **acht Eingaben** (Kunde, Werkstoff, Sorte, Länge, Breite, Stärke, Oberfläche, Menge) und **vier Klicks** („Zuschnitt nach Maß“, „Ins Angebot“, „Ausgeben“, Bestätigen). `e2e/angebot-telefon.spec.ts` zählt mit.

## Von Hand gerechnet

Demopreise PE 1000 REIN 20 mm: 6,80 €/kg, ab 100 kg 6,20; Kunde 100001 6,50; PE 500 3,60 und 0,15 €/kg Teuerung. Dieselben Zahlen prüfen die Datenbanktests, zwei davon auch im PDF.

| Beleg | Rechnung | Netto |
|---|---|---|
| 1 Zuschnitt 1000 × 625 × 20 | 11,625 kg × 6,80 = 79,05; auf 150,00 fehlen 70,95 | 150,00 |
| derselbe, 4 Stk, 3 % Nachlass | 79,05 × 0,97 = 76,68; × 4 | 306,72 |
| PE 500, 10 Stk | 42,75 × 10 = 427,50; 118,75 kg × 0,15 = 17,81 | 445,31 |
| Lagerartikel 10 Stk und 500 Stk je 100 | 10 × 14,50 + 5 × 11,80 | 204,00 |
| Zeichnungsteil, Werkzeug, Zuschnitt, Alternative | 170,80 + 132,00 + 4 × 75,56; Alternative 302,24 zählt nicht | 605,04 |
| Mengenhinweis 500 × 300 × 20 | 35 × 18,97 = 663,95; 36 × 17,30 = 622,80 | spart 41,15 |
| 1000 × 625 × 20 −0/+0,5 aus Platte 20 mm oder 25 mm | 11,625 kg × 6,80 = 79,05; 14,53125 kg × 6,80 = 98,81 | Wahl des Vertriebs |

## Annahmen

- Alternativen und Wahlpositionen lösen keine Zuschläge aus und zählen nicht zum Mindestauftragswert. Einmalkosten zählen dafür ebenfalls nicht.
- Ein Staffelangebot hat keine Summe; Zuschläge und Mindestauftragswert stehen dann als Satz bei den Konditionen.
- Ein geholter Listenpreis bleibt stehen, bis jemand Ware oder Menge ändert oder „Preise neu holen“ klickt; hat sich die Liste geändert, steht ein Hinweis da.
- Ohne Stammsatz gelten Standardpreise und kein Mindestauftragswert.
- Mehrere Teile je Zuschnitt (VK33): Im Angebot zählt der Zuschnitt, die Teile stehen als Text dabei. Gerechnet wird mit den Preisen von heute, auch wenn in VK33 ein anderer Stichtag stand.
- Preisregel und Herkunft sehen nur Benutzer mit Recht auf Preislisten, den Mindestauftragswert am Bildschirm nur solche mit Recht auf Konditionen. Die Zeile im PDF liest jeder, der das Angebot sehen darf.
- Ohne Angabe druckt der Beleg „Kanten sägerau“ (Vorgabe der Belegangaben); das Feld sagt das.
- Jede Abweichung von der Vorgabe verlangt die Wahl der Platte, auch eine gröbere; nur gehobelt, weil pressblanke Platten nicht gehobelt werden. Auch die übliche Platte ist eine gültige Wahl.
- Eine getroffene Wahl bleibt bei einer weiteren Änderung der Toleranz stehen und ist als gewählt zu sehen; ein neuer Zuschnitt fragt neu.
- Eine ganze Platte nennt keine Norm für Länge und Breite, sie hat ihr Format. Eine Toleranz am Artikel geht vor die Vorgabe.

## Datenbank

Zwei Migrationen. `Toleranzvorgaben` (Modul Material): fünf leere Spalten an `einstellung`; leer heißt Auslieferung. `Zuschnitt` (Modul Angebot: Spalten an `position`, `preisstand` an `mengenzeile`, `zuschlaege` an `angebot`). Vorhandene Positionen zählen als „Normal“, ausgegebene Angebote behalten Summe, Zeilen und PDF.

## Funde

- `OMB1` hatte keinen Hilfetext; beim Zusammenführen von Belegangaben und Leitungsübersicht war `npm test` deshalb rot. Ergänzt.
- Werte des Mindestauftragswerts wirken jetzt auch auf Angebote aus Zeichnungsteilen: Ein kleines Teileangebot wird aufgefüllt. Vor dem Ausgeben eines alten Entwurfs nennt ein Hinweis die Änderung.
- Sichern direkt nach einer Eingabe rechnete noch einmal mit der eben abgelösten Version (409 in der Konsole, ohne Folge für die Werte). Beim Sichern ruht das Rechnen jetzt.

## Nicht gebaut

- Sperrende Freigabe, Nachfassen, Absage und Annahme (Paket 3).
- Aus VK33 in ein vorhandenes Angebot; weitere Zuschnitte kommen in VA22 dazu.
- Hobelzugabe: Der Wert ist nicht bekannt, das Programm schlägt nur die nächste vorhandene Dicke vor und rechnet nichts dazu.
- Rest des Pakets „Toleranzen“ (Welle 8): Kalkulation von Fertigteilen, andere Norm oder unsymmetrisches Maß für Länge und Breite je Position, unsymmetrische Toleranz am Artikel.
- Vorgegebene Platte je Zuschnitt in VA22 (die Schnittstelle kann es, die Seite bietet nur die Dicke der Platte).
