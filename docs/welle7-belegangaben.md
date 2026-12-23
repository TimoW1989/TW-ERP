# Welle 7: Belegangaben B1 und Belegbild

Stand 23.12.2026, Grundlage v2026.12.23. Maßgeblich sind die Konzepte [Belegangaben](konzepte/belegangaben.md) und [Angebot](konzepte/angebot.md); hier stehen Stand, Annahmen und Funde.

## Gebaut

- **Eine Quelle:** `IPositionsangaben` in `material` liefert je Artikelvorlage, Belegart und Sprache höchstens drei Zeilen und nennt Fehlendes mit Sprungziel. `OMB1` ändert Stufen und Reihenfolge je Mandant, mit Muster.
- **Artikel:** Zustand, Ausführung, Beschichtung, Farbton, Glanzgrad und Norm; Hersteller gab es schon. Was die Zeichnung nennt, steht daneben und lässt sich übernehmen.
- **Belegbild** für alle Belegarten: Konditionen immer, Lieferzeit mit Startpunkt, Alternative vor dem Titel und mit Betrag in Klammern, Staffel als Wahlmengen, Einmalkosten „einmalig, zu Pos. x“, Stückpreis groß und m² darunter,
  Ansprechpartner mit Durchwahl und E-Mail, Schluss bei der Summe, Sprachkennung und Verweise im PDF.
- **Angebot:** Sprache, Anfragenummer und -datum, englische Bezeichnung, Beistellung, Eigentum an Vorrichtungen, Abweichungen vom Artikel; Fehlendes hält das Ausgeben an, die Vorschau bleibt.

## Annahmen

- Fehlende Lieferzeit, Durchwahl oder E-Mail und fehlendes Eigentum sind Hinweise und halten nicht an.
- Zuschnittnamen heißen jetzt überall Länge × Breite × Dicke; auch die errechneten Bezeichnungen vorhandener Artikel ändern sich dadurch. Ausgegebene Belege bleiben.
- Das Anfragedatum ist der Eingang der Anfragemappe. Kunden mit anderer Sprache als Deutsch bekommen englische Belege.
- Vorhandene Angebote bleiben deutsch, weil sie so gedruckt wurden.
- Eine freie Position mit Zeichnungsnummer gilt als Fertigteil und braucht deshalb Werkstoff und Index.
- Summe, Konditionen und Schlusstext bleiben mit der letzten Position zusammen; ein kurzer Beleg hat dadurch manchmal zwei Seiten.

## Nahtstellen für `angebot` Paket 2

- `Positionsanfrage.Zuschnitt`, `Stueckzahl`, `Material`, `Preiseinheit` für Zuschnitte ohne Artikel; `Vorlage` für freie Positionen.
- `Belegposition.AlternativeZu` und `Positionsart.Alternative`; der Belegdienst hält beide Positionen zusammen und nimmt die Alternative aus der Summe.
- `Mengenzeile.Stueck` und `JeStueck` für Preise je m² oder kg.
- `position.angaben` (Stand beim Ausgeben) und `position.bezug_id`; „Neue Version“ überträgt beide Verweise auf die Kopie.
- `IBelegdruck.PruefeAsync` für alles, was vor dem Ausgeben zu melden ist.

## Funde

- Kundenzeichnungen ohne Index halten das Angebot an (F5). Ein Eintrag wie „ohne“ im Feld Index hilft; ob das reicht, zeigt der Betrieb.
- Der Bezug der Einmalkosten kommt aus der Kalkulation und lässt sich an freien Positionen nicht wählen.
- Die Zeilen neben dem Logo (OVT1) gibt es nur einmal; auf englischen Belegen stehen sie so, wie sie gepflegt sind.
- Zwei gleichzeitige Demo-Rücksetzungen endeten einmal mit 500 (Bildlauf mit zwei statt einem Worker). Im normalen Ablauf kommt das nicht vor.
- Strukturmarken für Vorleseprogramme kann die Bibliothek nicht erzeugen.

## Nicht gebaut

- Aufgabe an die Stammdatenpflege, wenn jemand den Artikel nicht ändern darf.
- Liste „Artikel mit fehlenden Belegangaben“.
- Paket B2 (Lieferschein, Einkauf); die Regeln dafür liegen schon als Daten vor.
