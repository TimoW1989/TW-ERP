# Welle 7: Lagerplatten als Testartikel, Begriff „Regenerat“

Stand 23.12.2026.

## Testartikel anlegen

1. In der Entwicklungsumgebung als Systemverwalter anmelden und in den Demo-Mandanten (900) wechseln.
2. **Mandanten (SCC4)** öffnen, Karte „Testdaten ergänzen“, Knopf **„Lagerplatten anlegen“**.
3. Die Meldung nennt, wie viele Artikel angelegt wurden und wie viele es schon gab. Ein zweiter Klick legt nichts doppelt an.

Die Platten kommen nur auf Knopfdruck, nicht beim Update und nicht beim Zurücksetzen. Zurücksetzen löscht sie mit allen anderen Daten des
Demo-Mandanten; danach noch einmal klicken. In der Produktivumgebung und in echten Mandanten gibt es das Paket nicht.

## Inhalt

377 gehobelte Platten, 6 bis 100 mm dick:

- 272 Lagerplatten in 2050 × 1020 und 3050 × 1250 mm: PE 1000 (167), PE 500 (81) und PE 1000/PE 500 gemischt (24).
- 105 Platten aus Sonderwerkstoffen in 2050 × 1020 mm, 15 bis 60 mm: PE 9000 in acht Sorten, PE 1000 antistatisch und schwarz-bunt, PE 500 elektrisch
  leitfähig, mit Bor und UV-stabilisiert, PP-H natur und grau. „PE 8000“ findet PE 9000 mit; der zweite Name steht in der Werkstoffbezeichnung.

Welche Dicken es je Farbe gibt, steht als Tabelle in `Demo/Lagerplatten.cs`. Zwei davon sind im frischen Demo-Mandanten schon da (30000001, 30000003).

Der Sortenstamm wird ergänzt, nie überschrieben: REIN bekommt die Farben schwarz, grün und blau, neu sind Sorten wie „REIN
antistatisch (AST)“ und „REIN elektrisch leitfähig (EL)“ (zwei verschiedene Sorten) und die Werkstoffe „PE-GEMISCHT“ und „PE9000“.

## Annahmen

- **Dichte des gemischten Materials: 0,94 g/cm³, angenommen.** Mitte zwischen PE 1000 (0,93) und PE 500 (0,95), weil das Mischungsverhältnis nicht bekannt
  ist. Der Fehler bleibt unter rund 1 %. „Dichte angenommen“ steht auch im Namen des Werkstoffs; änderbar in MW02.
- Alle Platten sind gehobelt und Neuware ist die Sorte REIN, auch die farbigen.
- **Dichte des Grundwerkstoffs angenommen**, weil keine belegt ist: PE 1000 leitfähig und antistatisch (0,93), PE 500 leitfähig und mit Bor (0,95), PE 9000
  leitfähig, mit Öl, FR und HT (0,93). Zusätze ändern die Dichte etwas. In `Demo/Lagerplatten.cs` steht dort `DichteAngenommen`.
- Belegte abweichende Dichten stehen am Artikel: PE 9000 antistatisch und mit MoS2 0,95, mit Mikroglaskugeln 0,96; PE 1000 schwarz-bunt 0,95; PE 500
  UV-stabilisiert 0,96; PP-H 0,92.
- **Dickentoleranz fehlt noch.** Entschieden ist für ganze gehobelte Platten: bis 30 mm ± 0,2, über 30 bis 120 mm ± 0,3, über 120 mm ± 0,5 (Zuschnitte
  bleiben ± 0,2). Der Plattenartikel hat dafür heute kein Feld; die Vorlage „Pressplatte“ lehnt eine Dickentoleranz ab. Das gehört ins Paket Toleranzen.

## Gewicht von Hand

| Platte | Rechnung | Gewicht |
|---|---|---|
| PE 1000 natur 10 mm, 2050 × 1020 | 2,05 × 1,02 × 0,010 m = 0,02091 m³ × 930 kg/m³ | 19,4463 kg |
| PE 500 natur 50 mm, 3050 × 1250 | 3,05 × 1,25 × 0,050 m = 0,190625 m³ × 950 kg/m³ | 181,0938 kg |
| gemischt 20 mm, 2050 × 1020 | 2,05 × 1,02 × 0,020 m = 0,04182 m³ × 940 kg/m³ (Annahme) | 39,3108 kg |
| PE 1000 elektrisch leitfähig 8 mm, 2050 × 1020 | 2,05 × 1,02 × 0,008 m = 0,016728 m³ × 930 kg/m³ (Annahme) | 15,5570 kg |
| PE 1000 schwarz-bunt 20 mm, 2050 × 1020 | 0,04182 m³ × 950 kg/m³ | 39,7290 kg |
| PP-H grau 15 mm, 2050 × 1020 | 2,05 × 1,02 × 0,015 m = 0,031365 m³ × 920 kg/m³ | 28,8558 kg |

## Regenerat

Der frühere Begriff `Rezyklat` heißt überall, wo Menschen lesen, „Regenerat“: Oberfläche, Meldungen, Belege, Hilfe, Doku.

- Gespeicherte Schlüsselwerte, Spalten, API-Felder und Ids heißen weiter `rezyklat`. Die Suche findet mit beiden Wörtern dasselbe.
- Artikelbezeichnungen sind gespeichert. Eine Migration ändert darin nur `(Rezyklat)` in „(Regenerat)“. Frei geschriebener Text bleibt.
- **Belege bleiben, wie sie sind:** Angebote (auch gesicherte Entwürfe), Kalkulationen und PDF behalten ihre eigene Bezeichnung.
- Englische Belege nennen wie bisher „recycled material“.
- Nach dem Zusammenführen anderer Zweige: `node tools/regenerat.mjs`, danach `npm test`.
