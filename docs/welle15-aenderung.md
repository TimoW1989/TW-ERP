# Welle 15: Änderung, Storno, Teillieferung (`auftrag` Paket 3)

Notizen zum Bau. Gebauter Stand und Abweichungen vom Konzept: [Auftrag](konzepte/auftrag.md), Abschnitt 17, Nr. 38 bis 50.

## Handrechnungen

| Fall | Rechnung |
|---|---|
| 200 → 50 Stück, alter Staffelpreis soll bleiben | (18,32 − 15,50) ÷ 18,32 = 15,39 % → zweite Person |
| Zwei Schritte 20,00 → 19,20 → 18,43 | 4 % frei; (20,00 − 18,43) ÷ 20,00 = 7,85 % → zweite Person |
| 75,56 → 72,00 → 69,00 | 4,71 % frei; 8,68 % → zweite Person |
| Drei Positionen zu 200 Stück, je 20,00 → 19,00 | je 5 % und 200 €; 400 € frei, 600 € → zweite Person |
| Kalkuliert 35,22, angeboten 33,81, geändert auf 32,50 | 3,87 % gegen das Vereinbarte, zusammen 7,72 % → zweite Person |
| 5.000 € frei storniert, drei andere um je 200 € billiger | 600 € neuer Nachlass → zweite Person |
| Angebotsteil 100 → 200 Stück | 29,31 € je 10 → 586,20 € + 132,00 € = 718,20 € |
| Storno von 4 × 75,56 € aus 340,02 € | 37,78 € + 212,22 € Mindermenge = 250,00 € |
| Teillieferung | 500 = 200 + 300, geliefert 200 und 250, offen 50 |

## Zusammenführung mit `welle15/funde`

- Eine Freigaberegel (`Freigaberegel.Gruende`) und eine Prüfsumme (`AuftragEintrag.Freigabepruefsumme`). `Aenderungsfreigabe` und `Auftragsdienst.Freigabestand` sind darin aufgegangen.
- Freie Preise der ersten Bestätigung zählen jetzt in die Summe der Änderung. Hat ein Auftrag schon freie Preise über 500 €, braucht dort jeder weitere Nachlass die zweite Person.
- Freigaben an offenen Änderungen gibt es vor diesem Stand nicht; nach dem Update ist nur an unbestätigten Aufträgen neu freizugeben.

## Offen

- Vor der ersten echten Änderung oder Stornierung: Belegtexte und Stornokosten fachkundig prüfen.
- Die Prüfliste zeigt denselben Index nach erneuter Sperre aus demselben Grund nicht noch einmal.
- Von Hand erfasste Einmalkosten, die nicht aus dem Angebot stammen, zählen beim Storno nicht als Nachlass; den Storno bestätigt ohnehin nur, wer stornieren darf.
