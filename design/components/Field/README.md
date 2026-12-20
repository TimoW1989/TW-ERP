# Field

Ein Eingabefeld mit Beschriftung darüber, optionaler Einheit und Meldung darunter.

- Zahlen sind **rechtsbündig** (`align="end"`) und haben ihre **Einheit im Feld** (`unit`), nicht in der Beschriftung: „Blechdicke“ mit Einheit „mm“.
- Pflichtfelder tragen `required` (rotes Sternchen). Fehler zeigen `state="error"` plus `message`, die sagt, was zu tun ist: „Losgröße muss größer 0 sein.“
- Warnungen (`state="warning"`) blockieren nicht: „Stundensatz weicht 20 % vom Standard ab.“
- Nur lesbare Werte (`readOnly`) liegen auf `--surface-alt`, z. B. berechnete Felder in der Kalkulation.
- Zahlen im deutschen Format eingeben und anzeigen: 1.234,56. Der Verbraucher prüft und wandelt.
