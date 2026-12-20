# TouchAction

Der große Statusknopf am Werker-Terminal: Rüsten, Bearbeiten, Unterbrechen, Störung melden, Fertig melden.

- Mindestens `--touch-primary` (64px) hoch und über die volle Spaltenbreite, bedienbar mit Handschuhen.
- Der aktuelle Status ist **gefüllt** (`pressed`), alle anderen umrandet. Der Punkt links zeigt den Zustand auch ohne Farbe.
- Feste Zuordnung: Rüsten = neutral, Bearbeiten = information, Unterbrechen = warning, Störung = negative, Fertig = positive.
- Schrift `touch-button`, Abstand zwischen Knöpfen mindestens `--space-2`, damit nichts versehentlich getroffen wird.
- Unterbrechen und Störung fragen danach den Grund ab (Liste, keine Freitexteingabe).
