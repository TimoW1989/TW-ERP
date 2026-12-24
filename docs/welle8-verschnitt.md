# Welle 8: Verschnittplan (Paket V1)

Stand 24.12.2026. Maßgeblich sind die Konzepte [Verschnittplan](konzepte/verschnittplan.md) und [Pressen](konzepte/pressen.md); hier stehen Stand, Annahmen und Lücken.

## Gebaut

- Rechenkern, Zuschnittvorgaben `OMB2`, Grenzen von Plattensäge und Hobel in `CR02`, Verschnittplan `KA31` für Zuschnitte und Fertigteile, Druckansicht.
- Formate: alle Lagerplatten der passenden Dicke, dazu Pressplatten und Reste von Hand.

## Annahmen

- Fugenstaffel steht in `OMB2`, nicht an der Säge: Sie gilt auch, solange keine Säge gepflegt ist. Ohne Säge plant das System mit höchstens drei Schnittstufen.
- Plattendicke ohne Vorgabe: Platte in Endstärke, wenn es sie gehobelt gibt; sonst die dünnste ab Endstärke plus Hobelzugabe. Pressblanke Platten zählen nicht als fertig.
- „Fertigteile“ hobelt von selbst beidseitig, „Zuschnitte“ nicht; der Haken ist änderbar.
- Empfehlung: alles gedeckt, dann kleinster Abfall in ganzen Prozent der Zuschnittfläche, dann kleinste eingesetzte Fläche, dann wenigste Schnitte.
- „Bestmöglich“ bezieht sich auf die Zahl der Platten. Bei einem einzigen Maß ist zusätzlich die Stückzahl je Platte bewiesen, solange die Suche nicht abbricht.
- Mehrere Teile je Zuschnitt: Verglichen werden die sechs gedrungensten Anordnungen.

## Nicht gebaut

- Sammelplan über Aufträge (V3), Lager und Reste aus dem Bestand (V4), Aufkleber (V5), Pressen-Stammdaten.
- Mehrere Platten im Paket sägen, Klemmrand, kleinste Auflage, Rest und Lagerplatte in einem Plan.
- Keine Kachel auf der Startseite (sie würde dadurch scrollen); Aufruf über den T-Code oder die Suche.
- Übernahme nach Angebot und Kalkulation und die Beispielsäge kamen mit V2: [Verschnittplan, Übernahme](welle8-verschnitt2.md).
