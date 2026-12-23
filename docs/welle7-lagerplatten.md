# Welle 7: Lagerplatten als Testartikel

Stand 23.12.2026.

## Testartikel anlegen

1. In der Entwicklungsumgebung als Systemverwalter anmelden und in den Demo-Mandanten (900) wechseln.
2. **Mandanten (SCC4)** öffnen, Karte „Testdaten ergänzen“, Knopf **„Lagerplatten anlegen“**.
3. Die Meldung nennt, wie viele Artikel angelegt wurden und wie viele es schon gab. Ein zweiter Klick legt nichts doppelt an.

Die Platten kommen nur auf Knopfdruck, nicht beim Update und nicht beim Zurücksetzen. Zurücksetzen löscht sie mit allen anderen Daten des
Demo-Mandanten; danach noch einmal klicken. In der Produktivumgebung und in echten Mandanten gibt es das Paket nicht.

## Inhalt

272 gehobelte Platten in 2050 × 1020 und 3050 × 1250 mm, 6 bis 100 mm dick: PE 1000 (167), PE 500 (81) und PE 1000/PE 500 gemischt (24). Welche Dicken
es je Farbe gibt, steht als Tabelle in `Demo/Lagerplatten.cs`. Zwei davon sind im frischen Demo-Mandanten schon da (30000001, 30000003).

Der Sortenstamm wird ergänzt, nie überschrieben: REIN bekommt die Farben schwarz, grün und blau, neu sind die Sorte „REIN elektrisch leitfähig“
(PE 1000) und der Werkstoff „PE-GEMISCHT“.

## Annahmen

- **Dichte des gemischten Materials: 0,94 g/cm³, angenommen.** Mitte zwischen PE 1000 (0,93) und PE 500 (0,95), weil das Mischungsverhältnis nicht bekannt
  ist. Der Fehler bleibt unter rund 1 %. „Dichte angenommen“ steht auch im Namen des Werkstoffs; änderbar in MW02.
- Alle Platten sind gehobelt und Neuware ist die Sorte REIN, auch die farbigen.
- Für elektrisch leitfähiges PE 1000 gilt die Dichte von PE 1000. Der Leitzusatz macht es in Wirklichkeit etwas schwerer.
- Keine Dickentoleranz hinterlegt: Welche für ganze gehobelte Platten gilt, ist offen.

## Gewicht von Hand

| Platte | Rechnung | Gewicht |
|---|---|---|
| PE 1000 natur 10 mm, 2050 × 1020 | 2,05 × 1,02 × 0,010 m = 0,02091 m³ × 930 kg/m³ | 19,4463 kg |
| PE 500 natur 50 mm, 3050 × 1250 | 3,05 × 1,25 × 0,050 m = 0,190625 m³ × 950 kg/m³ | 181,0938 kg |
| gemischt 20 mm, 2050 × 1020 | 2,05 × 1,02 × 0,020 m = 0,04182 m³ × 940 kg/m³ (Annahme) | 39,3108 kg |
| PE 1000 elektrisch leitfähig 8 mm, 2050 × 1020 | 2,05 × 1,02 × 0,008 m = 0,016728 m³ × 930 kg/m³ | 15,5570 kg |
