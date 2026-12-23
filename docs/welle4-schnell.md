# Welle 4: Preise für Fremdleistungen (KA12) und Schnellkalkulation (A3)

Stand 23.12.2026, Zweig `welle4/schnell`. Beim Zusammenführen ins Backlog bzw. Konzept übernehmen und löschen.

## Gebaut

- **KA12 „Preise Fremdleistungen“:** Arten je Mandant mit Suchbegriffen; je Art mehrere Preise mit Lieferant (Partnerwahl oder frei), Abrechnung je Stück, kg, m² oder pauschal, Staffel,
  Mindestpreis, Transport, Lieferzeit, Stand, Gültigkeit, Verlauf. Demopreise sind erfunden und so gekennzeichnet.
- **Fremdarbeitsgang:** Art wählen trägt den günstigsten gültigen Preis mit Begründung ein; andere stehen zur Wahl. Stand von damals bleibt, Abweichungen werden gemeldet. Die Oberfläche
  laut Zeichnung schlägt die Art vor (abschaltbar in SM36). Ohne gepflegte Arten ist alles wie vorher.
- **Schnellkalkulation:** Positionsliste, Kalkulation und Zeichnung (F9) nebeneinander, Preise je Staffel im Kopf, Strg+Enter zur nächsten eigenen, Alt+↑/↓ blättern.
- **KA14 „Arbeitsgangfolgen“**, in der Kalkulation F7 und „Als Folge anlegen“; **Ähnlichteile** mit Punkten und Gründen; **geschätzt/gerechnet** je Arbeitsgang, Zähler vor der Freigabe und
  vor „Angeboten“; **Sammeländerung** (Mengen, Schema, Preisstand) mit Vorschau; Auswählen und **Zuweisen mit der Tastatur** (Strg+B).
- Neue Rechte: `kalkulation.fremdleistung.sehen` (Kalkulator, AV), `kalkulation.fremdleistung.aendern` (Kalkulator), `kalkulation.arbeitsgangfolge.aendern` (Kalkulator, AV).

## Migration

`kalkulation`: `20261223034903_Fremdleistungen`, additiv: fünf Tabellen (`fremdleistungsart`, `fremdleistungspreis`, `fremdleistungsstaffel`, `arbeitsgangfolge`, `arbeitsgangfolgezeile`) und
fünf leere Spalten an `arbeitsgang` (`fremd_art`, `fremd_lieferantennummer`, `fremd_preisquelle`, `fremd_preisstand`, `fremd_staffel`). **Der Zweig `welle4/ueberfuehrung` hat ebenfalls eine
Migration in diesem Schema:** beim Zusammenführen das Modellabbild neu erzeugen.

## Gemeinsame Dateien

- Modul `kalkulation`: `KalkulationModule.cs`, `KalkulationDbContext.cs`, Modellabbild.
- Oberfläche: `App.tsx`, `lib/router.ts`, `lib/api.ts`, `lib/protokoll.ts`, `styles/app.css` (Ende), `pages/KalkulationPage.tsx`, `pages/AnfragePage.tsx`, `components/partner/Kundenname.tsx` (neu:
  `rolle`, `zelle`), `components/kalkulation/Kalkulationskopf.tsx`, `…/Teilzeile.tsx`, `components/dokumente/Zeichnungsblatt.tsx`.
- Tests: `EndpunktschutzTests`, `ListenendpunktTests`, `e2e/anfrage-ansichten.ts` und die Bilder der Kalkulation und Anfrage.

## Annahmen

1. **Staffel:** „ab Menge“ gilt einschließlich und für die ganze Menge des Loses. Lohnt es sich, bis zur nächsten Stufe mehr machen zu lassen, sagt das System nichts.
2. **Ein Lieferant je Kalkulation:** Gewählt wird bei der Losgröße; ist bei anderen Staffelmengen ein anderer günstiger, steht das als Hinweis dabei.
3. **Unvollständig verglichen:** Fehlte beim Vorschlag Gewicht oder Fläche, wird er wiederholt, sobald die Angabe da ist. Vollständige und eigene Wahl ändert sich nie von selbst.
4. **Ähnlichteil:** Die Zeiten zählen als geschätzt, auch wenn sie dort gerechnet waren. Material kommt nur mit, wenn hier noch keines steht.
5. **Sammeländerung:** höchstens 200 Positionen; freigegebene und fremde bleiben stehen und werden genannt. Das Schema ändert nur, wer es darf.
6. **„Nicht nötig“** beim Hinweis auf die Oberfläche gilt je Browser, nicht für alle.
7. KA12 und KA14 haben keine eigene Kachel, nur Transaktionscode und Verweis, wie KA13.

## Erledigte Funde aus „Aus der Nutzung“

- Zeichnung war beim Kalkulieren nicht sichtbar. – Zuweisen ging nur mit der Maus. – Lieferant am Fremdarbeitsgang war nur Freitext. – Preisfelder zeigten „1,1“ statt „1,10“.

## Praxisprobe

Sieben Teile (sechs Testzeichnungen und eine Variante), vier als Kalkulator, drei als AV; Mengen 10/50/200, ohne Material. Eine Eingabe ist ein Feldwert, ein Tastenbefehl oder ein Klick.

| Teil | Arbeitsgänge (davon fremd) | Eingaben |
|---|---|---|
| Distanzbuchse | 3 (1) | 6 |
| Lagerbolzen | 3 (1) | 6 |
| Halteplatte | 4 (1) | 8 |
| Gleitleiste | 3 | 7 |
| Abdeckblech | 4 (1) | 8 |
| Flansch | 2 | 5 |
| Grundplatte (Variante) | 4 (1) | 6 |

Bei der Grundplatte blieb eine Zeit auf dem Richtwert der Folge. Mittel 6,6 statt 16 vorher bei nur einem Arbeitsgang. Die Zeiten waren vorgegeben, nicht überlegt: Gezählt ist das Eintippen, nicht das Schätzen. Alle 21 Preise mit einer getrennten Rechnung
nachgerechnet, alle gleich.

## Funde, nicht behoben

- **MM05: Strg+S tut nichts, solange eine Zeichnung ausgelesen wird** (`VorartikelPage.tsx`, `sichern`), ohne Meldung. Beim ersten Auslesen nach dem Start dauert das länger; dadurch schlägt
  `e2e/dokumente.spec.ts` „Teil samt Zeichnung in einem Zug“ zeitweise fehl. Vorschlag: anlegen, sobald gelesen ist, oder sagen, worauf gewartet wird.
- Säge fehlt in den Demodaten (`ressourcen`), Folgen beginnen deshalb ohne Zuschnitt.

## Offen

- Lieferantennummern in `fremdleistungspreis.lieferantennummer` und `arbeitsgang.fremd_lieferantennummer` sind noch nicht am Partnerbezug angemeldet: Löschschutz und Zuordnung vorhandener
  Freitexte fehlen, bis `welle4/ueberfuehrung` zusammengeführt ist.
