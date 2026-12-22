# Welle 2: Kalkulation Paket 3

Stand 22.12.2026, Zweig `welle2/kalkulation`. Grundlage: [Kalkulation – Ausbau](konzepte/kalkulation-ausbau.md) Paket 3, Backlog 2e Punkt 8.

## Gebaut

1. **Kopf:** Artikel mit Index (auch Vorartikel), Kunde als Text, Status, Versionen mit Grund, Staffelmengen mit Hauptmenge. „Ohne Artikel“ nur ausdrücklich und für den Altbestand.
2. **Freigabe** mit `kalkulation.kalkulation.freigeben` (Kalkulator, Administrator), danach unveränderlich; neue Version, Verwerfen mit Grund, Versionsvergleich. Vertrag
   `TwErp.Kalkulation.Contracts` und Ereignis `kalkulation.kalkulation.freigegeben`.
3. **Materialposition:** Zuschnitt aus Artikel oder Werkstoff, Gewicht über `IHalbzeugrechner` (Material), Teile je Zuschnitt, Ausgangsdicke und Endstärke, Kaufteile; te je Teil, je
   Zuschnitt, je Aufspannung. Werkstoffgruppe, Rohteil und Teile je Zuschnitt stehen in einem neuen Detail schon da; umgekehrt schlägt das Detail sein Rohteil fürs Material vor.
4. **Richtpreis je Werkstoff** (KA13) mit Stand, Feldrecht und Verlauf.
5. **Wiederholteil** mit Alter, Preisen damals und heute, Abweichungen; ein Knopf übernimmt.
6. **Löschschutz** (`IArtikelverwendung`), Berichtigen durch den Vertrieb nur vor der ersten Kalkulation, offene Kalkulationen je Index (`IIndexverwendung`) am Artikel.
7. Oberfläche aus Maßen, Zeichnung des kalkulierten Index in KA02, Arbeitsgänge verschiebbar (Strg+↑/↓), Liste mit Artikel, Kunde, Status, Zähler auf der Kachel, Aufgabe an den
   Vertrieb nach der Freigabe (abschaltbar in SM36), „Kalkulieren“ am Artikel.

Migration M6: `Versionen` (Schema `kalkulation`), sonst keine.

## Annahmen (ins Backlog)

- Zum Freigeben genügt ein Index in Arbeit; ein Vorartikel hat noch keinen freigegebenen. Der Kalkulator gibt Preise frei, nicht Zeichnungen.
- Archivieren verhindert nur eine Version in Arbeit; Löschen verhindert jede Version. Sonst ließe sich kein kalkulierter Vorartikel je archivieren.
- Freigegebene und abgelöste Versionen lassen sich nie löschen, auch nicht vom Administrator.
- Hinweis auf alte Materialpreise ab 90 Tagen, großer Abtrag ab 10 mm; beides fest im Programm (Abtrag pflegbar mit der Technologie Hobeln).
- Zeit je Zuschnitt zählt die Zuschnitte der ersten Zuschnittposition.
- Aufgabe „Preis weitergeben“ verschwindet nach 30 Tagen von selbst.
- `kalkulation.preisgrenze.sehen` haben Kalkulator und AV, der Vertrieb nicht (Frage 6).

## Gemessen (Gleitleiste PE 1000, 500 × 40 × 20, vier je Zuschnitt, als `demo.kalkulator`)

| Aufgabe | Eingaben | Ausgangswert |
|---|---|---|
| Neu aus Vorartikel, 2 Arbeitsgänge, 3 Staffelmengen, ohne Detail | 13 Felder, 3 Knöpfe | 12–24 Felder, ohne gespeicherte Staffel und ohne Gewicht |
| dasselbe mit Fräsdetail und Zwischenstärke | 25 Felder, 4 Knöpfe | rund 42 Felder (Drehteil) |
| Wiederholteil | 1 Feld (Artikel), 1 Knopf | alles neu |
| Neue Version, andere Menge | 1 Knopf, Grund, 1 Feld | – |

Gezählt in `e2e/kalkulation-versionen.spec.ts`. Das Drehteil des Ausgangswerts ist nicht dieselbe Aufgabe; der Vergleich ist eine Größenordnung.

## Offen

- Abweichendes Fertigungslos je Staffelzeile (Konzept 3.1) und „gültig bis“ an der Version.
- Mengenergebnisse der Detailkalkulation gibt es heute nur als Rohteil (Fräsen, Bohren, Drehen); weitere kommen mit Sägen und Pressen.
- Umrechnung eines Kaufteils über seine Artikeleinheiten (z. B. Preis je Karton) fehlt; die Einheit wählt der Kalkulator.
- Bildvorlagen (Visual) sind nicht erneuert: betroffen sind Kalkulationsseite, Kalkulationsliste, Startseite (Zähler), Artikel (Knopf „Kalkulieren“), Automatiken.

## Funde

- Eine Auswahlliste darf nicht in einem `label` stehen: Der Klick auf einen Eintrag öffnet sie sofort wieder.
- Die Datenbanktests brauchen beinahe alle Verbindungen des lokalen Servers. In einem von vier vollen Läufen waren sie erschöpft (Fehler 53300, betroffen
  `VorartikelDatenbankTests` und wohl deshalb `KalkulationsschemaDatenbankTests`); die Wiederholung war grün. Am Wellenende nicht neben anderen Läufen starten.
