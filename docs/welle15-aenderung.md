# Welle 15: Änderung, Storno, Teillieferung (`auftrag` Paket 3)

Notizen zum Bau. Gebauter Stand und Abweichungen vom Konzept: [Auftrag](konzepte/auftrag.md), Abschnitt 17, Nr. 24 bis 36.

## Handrechnungen

| Fall | Rechnung |
|---|---|
| 200 → 50 Stück, alter Staffelpreis soll bleiben | (18,32 − 15,50) ÷ 18,32 = 15,39 % → zweite Person |
| Zwei Schritte 20,00 → 19,20 → 18,43 | 4 % frei; (20,00 − 18,43) ÷ 20,00 = 7,85 % → zweite Person |
| 75,56 → 72,00 → 69,00 | 4,71 % frei; 8,68 % → zweite Person |
| Drei Positionen zu 200 Stück, je 20,00 → 19,00 | je 5 % und 200 €; 400 € frei, 600 € → zweite Person |
| Angebotsteil 100 → 200 Stück | 29,31 € je 10 → 586,20 € + 132,00 € = 718,20 € |
| Storno von 4 × 75,56 € aus 340,02 € | 37,78 € + 212,22 € Mindermenge = 250,00 € |
| Teillieferung | 500 = 200 + 300, geliefert 200 und 250, offen 50 |

## Offen

- Vergleich mit dem Standardpreis vor dem Nachlass im Angebot: Das Angebot nennt dem Auftrag nur den angebotenen Preis. Bei neuer Menge misst die Änderung deshalb am gefundenen Preis (`Fundpreis`). Sobald der Auftrag
  den Standardpreis kennt, gehört er an diese eine Stelle: `Auftragsdienst.Preisstaende` und `Auftragsdienst.Preisbestand`.
- Vor der ersten echten Änderung oder Stornierung: Belegtexte und Stornokosten fachkundig prüfen.
- Die Prüfliste zeigt denselben Index nach erneuter Sperre aus demselben Grund nicht noch einmal.
