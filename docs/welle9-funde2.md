# Welle 9: Funde aus der Testrunde zu v2026.12.25

## Druckansichten

Zwei Seiten drucken über den Browser: die Preisliste (`#/preislisten-druck/<Nummer>/<Version>`, aus VK12 und VK13) und das Blatt zum Verschnittplan (KA31, „Druckansicht“).
Angebote und andere Belege entstehen als PDF am Server und sind nicht betroffen.

- Ursache: `.tw-app` ist so hoch wie das Fenster und `.tw-main` scrollt darin. Beim Drucken blieb das so, gedruckt wurde nur die erste Bildschirmhöhe.
- Im Druck hat jetzt jede Seite natürliche Höhe. Tabellenköpfe wiederholen sich, Zeilen, Zeichnung und Schlusstext bleiben ganz, Überschriften stehen nie allein am Seitenende.
- Ein Verschnittplan darf zwischen den Zeilen der Schnittfolge umbrechen; als Ganzes unteilbar passte er nicht auf ein Blatt.
- Neue Druckansicht: `tw-vk-druckseite` und `tw-vk-blatt` verwenden und in `e2e/druck.spec.ts` mit langem Inhalt aufnehmen. `e2e/pdftext.ts` liest den Text der gedruckten Seiten.

## Text, der zu keinem Eintrag gehört

- `Auswahlliste` mit `filter` verwarf halb getippten Text beim Verlassen und bei Strg+S ohne Hinweis. Jetzt bleibt er stehen, das Feld nennt den Grund, und Sichern (Strg+S, Strg+Enter,
  Absenden, hervorgehobener Knopf) hält auf dieser Seite oder in diesem Dialog an. Esc verwirft ihn, ein geleertes Feld gilt als leer. Vollständig Getipptes wird wie bisher übernommen.
- Das gilt für alle Felder dieser Art, auch in Tabellen (dort steht die Meldung unter der Zelle). Ausgenommen sind Felder, die sofort wirken statt gesichert zu werden (`wirktSofort`): Filter in der Artikelliste
  und in den Schnittwerten, „Zuweisen an“ in KA22 und die Vorlage in OMB1.
- `Partnerwahl` meldete „Noch kein Partner gewählt“, ließ das Sichern aber zu. Jetzt hält auch sie an, außer wo der Name allein genügt.

## Änderungen einer Anfrage (KA22)

- Der Verlauf liest Kopf und Positionen zusammen, neueste zuerst, zuerst 50 Einträge. Die Einträge gab es schon, nur zeigte die Seite allein den Kopf.
- Kosten stehen im Protokoll weder am Kopf noch an der Position. Es gilt das Recht, die Anfrage zu sehen.

## Kleineres

- Detailkalkulation: Ein leeres Pflichtmaß meldet das Feld, statt die Rechnung abzubrechen; die übrigen Zeiten bleiben stehen.
- Preismenge: Neben jedem Preis steht, wofür er gilt („je 100 Stk“), auch bei der Eingabe.
- Protokoll: 6,50 und 6,5 sind in gespeicherten Staffeln dieselbe Zahl und keine Änderung mehr.
- Preisliste einlesen: Meldungen nennen die Zeile der Datei, bei einer Staffel deren erste.
- Welche Presse kann das (OP4P): Geeignete Pressen stehen nach Zeit je Platte, ohne Zeit dahinter, bei Gleichstand nach Nummer. Ist eine Platte pressblank zu dünn, obwohl die Toleranz bis zur Presse
  reicht, erklärt der Grund das. Die Eignung selbst rechnet weiter mit der bestellten Dicke.
