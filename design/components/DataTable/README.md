# DataTable

Die dichte Liste im ALV-Stil: Kopfzeile, Zeilen in `--control-compact`, Zahlen rechtsbündig mit Tabellenziffern, optionale Summenzeile.

- Zahlen und Beträge immer `align: 'end'`; Beträge mit `currency`, Mengen mit `digits`.
- Erste Spalte ist der Schlüssel (Position, Arbeitsgang), zweite der Name.
- Auswahl: Klick oder Enter markiert eine Zeile (`--accent-soft`, Balken in `--accent`). Mehrfachauswahl, Sortieren, Filtern und Spalten ausblenden liefert später die Tabelle der UI5 Web Components mit denselben Farben.
- `zebra` nur bei sehr breiten Tabellen mit vielen Spalten.
