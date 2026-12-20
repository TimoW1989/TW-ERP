# CalcSchema

Das Kalkulationsschema als Zuschlagskalkulation: jede Zeile mit Basis, Satz und Betrag, Zwischensummen hervorgehoben, Verkaufspreis am Ende in `--accent`.

- Das Herz der Kalkulation: der Rechenweg muss ohne Klick lesbar sein. `note` erklärt eine Zeile in einer Zeile („45,00 € je Los / 50 Stk“).
- `kind: 'subtotal'` für Materialkosten, Herstellkosten, Selbstkosten; `kind: 'total'` nur für den Verkaufspreis.
- Beträge je Stück, zwei Nachkommastellen; Sätze in Prozent mit einer Nachkommastelle.
- Der Verbraucher rechnet. Die Komponente zeigt nur an und rundet nicht selbst nach.
