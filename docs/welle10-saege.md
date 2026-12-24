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
