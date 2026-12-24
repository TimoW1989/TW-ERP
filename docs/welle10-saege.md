# Welle 10: Verschnittplan an der Säge

Notizen zum Paket, bis sie in Konzept und Teststrategie aufgehen.

## 1 Schnitte länger als die Säge

- **Ursache:** Die Suche rechnet auf dem besäumten Maß und fasst Teile gern zu einem langen Streifen über die volle Plattenbreite zusammen. Besäumt
  wurde danach je Streifen, also mit dessen ganzer Länge (10.245 mm). Geprüft wurden nur die einzelnen Teile.
- **Lösung:** `Querteilung` teilt überlange Streifen schon im ersten Durchgang quer auf und lässt Nachbarn zusammen, solange sie unter den längsten
  Schnitt passen. `Saegeprobe` sägt die fertige Folge nach und lässt keinen Plan durch, der eine Grenze verletzt.
- **Stückzahlen** je Pressplatte (Breite 2080, Rand 15, Fuge 5), vorher und nachher gleich, auf beiden Beispielsägen:

| Pressplatte | 2050 × 1020 | 3050 × 1250 | aufgefüllt neben 3 × 1000 × 500 |
|---|---|---|---|
| 12250 | 11 | 4 | 10 × 2050 × 1020 |
| 6140 | 5 | 2 | 4 × 2050 × 1020 |
| 4140 | 4 | 1 | 3 × 2050 × 1020 |

- **Der Rest fällt vorn weg,** wenn der letzte Streifen nicht an den Anschlag passt. So misst der Anschlag immer das Stück, das abfällt.
- Pläne, die schon in einer Kalkulation stehen, bleiben, wie sie sind.

## 2 bis 7, 11 Blatt und Zeichnung

- **Anschlag:** Beim Besäumen steckte die Fuge im Maß, sonst nicht. Jetzt misst der Anschlag immer das Stück, das abfällt (10 statt 15 mm bei Fuge 5). Der
  Besäumrand bleibt der gesamte Abtrag je Seite. Ist er höchstens so breit wie die Fuge, steht der Anschlag auf 0.
- **Warnungen** standen nur auf der Seite; das Blatt hat jetzt den Abschnitt „Bitte beachten“.
- **Vorher** (drehen, wenden) kommt aus der letzten Lage dieses Stücks, die der Rechenkern mitführt.
- **Klemmseiten je Stufe** unter der Zeichnung sind entfallen, weil es je Stufe mehrere geben kann.
- **Jede Zeile** nennt Länge × Breite des aufgelegten Stücks; S1, S2 … in der Zeichnung sind die Streifen der Schnittfolge.
- **Reste** mit echtem Maß, „nicht besäumt“ und nutzbarem Maß.
- **Kleine Teile:** gedreht, sonst als Liste unter der Zeichnung.

## 8, 9, 10, 12

- „Keine passende Lagerplatte in 18 mm“ meinte die fertige, „Lagerplatte im Rest“ die ungehobelte Dicke; beide Texte nennen ihre Dicke jetzt.
- `Ressourcennummernsuche` findet Arbeitsplätze und Betriebsmittel. Suchbegriffe führen zu CR02 und CF02, im Fund stehen Wege zur Pflege.
- Das Materialfeld in KA01 ordnet beim Verlassen einen eindeutigen Kurznamen zu; sonst steht die Meldung am Feld.
- `Eingabefehler` macht aus einer unlesbaren Anfrage eine 400 mit Feldname. Das gilt für alle Schnittstellen, nicht nur für KA31.
