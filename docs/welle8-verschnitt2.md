# Welle 8: Verschnittplan, Übernahme (Paket V2)

Stand 24.12.2026. Maßgeblich ist das Konzept [Verschnittplan](konzepte/verschnittplan.md), Abschnitt 3; der Rechenkern steht in [Paket V1](welle8-verschnitt.md).

## Gebaut

- **Angebot (VA22, VA23) und Preisauskunft (VK33):** „Verschnittplan zeigen“ öffnet KA31 mit Werkstoff, Dicke, Maßen und Stückzahlen. Verschiedene Platten (Werkstoff, Sorte, Farbe,
  Regenerat, Oberfläche, Dicke) sind eigene Blätter. Nur Auskunft: Kein Preis und keine Position ändert sich.
- **KA31 → Angebot:** „Ins Angebot“ legt aus den Zuschnitten ein neues Angebot an. Preise kommen aus der Preisfindung.
- **Kalkulation:** „Rohmaß finden“ am Material eines Kunststoffteils, „Übernehmen“ trägt Rohmaß, Plattendicke, Endstärke, Teile je Zuschnitt und Verschnitt ein. Die Herkunft
  steht an der Zeile und wird mitgesichert. „Zurücknehmen“ stellt den alten Stand her.
- **Demodaten:** Zusatzpaket „Säge und Hobel“ (SCC4 „Testdaten ergänzen“).

Klicks: Angebot → Plan einer, zurück einer (oder F3). Kalkulation → Plan → übernommen zwei, dazu Aufmaß und, falls nötig, Format. KA31 → Angebot zwei und der Name.

## Kein doppelter Verschnitt

Der Kilopreis im Verkauf enthält den Verschnitt, deshalb bekommt das Angebot nichts aus dem Plan. In der Kalkulation steht der Einsatz: Zuschnitte plus Abfall, verwertbare Reste
zählen nicht. Der Satz aus dem Plan ersetzt den von Hand.

Beispiel, 12 Teile 495 × 295 × 18 mm, 5 mm Aufmaß, PE1000 (0,93 g/cm³), 5,00 €/kg:

| | Rechnung | Einsatz | Kosten |
| --- | --- | --- | --- |
| vorher, 10 % von Hand | 0,505 × 0,305 × 20 × 0,93 = 2,864865 kg; × 12 × 1,10 | 37,816 kg | 189,08 € |
| aus Plan 2050 × 1020 | Abfall 48.900 ÷ 1.848.300 mm² = 2,65 %; 34,37838 kg × 1,0265 | 35,289 kg | 176,45 € |

## Entscheidungen

- KA31 liegt über der aufrufenden Seite, statt dorthin zu wechseln: So geht nichts Ungesichertes verloren.
- Bei einem Preis je Zuschnitt wird der Verschnitt 0, weil er dort schon im Preis steckt. Ein Preis von Hand bleibt stehen.
- Der Artikel wird nur gesetzt, wenn genau eine Lagerplatte zum Format passt; sonst bleibt der Werkstoff, mit Hinweis.
- Geplant wird für die Menge je Los mit Einstellteilen und Ausschuss. Ändert sie sich später, steht ein Hinweis an der Zeile; der Satz wird nicht still neu gerechnet.
- Alternativen zählen im Angebot nicht mit, bei Staffelmengen gilt die größte. Beides steht am Blatt.
- Fertigmaße kommen aus dem Artikel, sonst aus der Bezeichnung („505 × 305 × 20“), sonst sind sie einzutragen. Ein vorhandenes Rohmaß wird nie als Fertigmaß vorgeschlagen.
- Säge und Hobel sind ein Zusatzpaket und nicht im Demostamm: Kapazitäten und Bildvorlagen bleiben, wie sie sind.

- KA31 → Angebot setzt „gehobelt“, wenn der Plan hobelt oder es im Format eine gehobelte Platte gibt; sonst fragt das Angebot nach der Oberfläche.

## Bildvorlagen

Neu: `verschnitt-aus-angebot`, `verschnitt-aus-kalkulation`. Nicht erneuert, weil nur ein Knopf dazukam: `preise-zuschnitt`, `preise-mengenhinweis` („Verschnittplan zeigen“) und
`kalkulation-wiederholteil` („Rohmaß finden“). Bei der nächsten Abnahme mitnehmen.

## Nicht gebaut

- Bearbeitungszugabe für gefaste Kanten: nur Hinweis.
- Übernahme mehrerer Fertigteile aus einem Plan (Sammelplan, V3), Lager (V4), Aufkleber (V5), Metall.
- Eigener Verschnitt je Staffelmenge: Für alle Mengen gilt derselbe Satz.
