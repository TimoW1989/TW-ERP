# Welle 14: Funde der Testrunde zu v2026.12.32

| Fund | Ursache | Jetzt |
|---|---|---|
| 1 `VA05` findet weder Zeichnung noch Bezeichnung | Die Suchspalte kannte nur Auftrag, Kunde, Bestellnummer, Angebot und Artikel | Suche auch nach Zeichnungsnummer, Bezeichnung, Kunden-Sachnummer und Besteller; Nummern auch ohne Trennzeichen („B2027002“ findet „B-2027-002“), in derselben `gin`-Suchspalte |
| 2 `VA05` nennt nur den frühesten Termin | `Min` über die Einteilungen | „01.02. – 15.02.2027 (2 Termine)“, je Position mit einem Klick in der Zeile; „der erste vorbei“, solange spätere folgen |
| 3 Der Rest einer Teilbestellung galt als abgesagt | Das Modell kannte je Angebot nur eine Bestellung | „Rest noch offen“ (ohne Grund) neben „Rest abgesagt“. Der offene Rest bleibt im Nachfassen und lässt sich bestellen; je Bestellung ein Auftrag |
| 4 Bestellte Angebote waren bei gezielter Suche unsichtbar | Der Status engte auch die Suche ein, ohne es zu sagen | „3 Treffer in anderen Ständen anzeigen“ in `VA22` und `VA25`; „Filter zurücksetzen“ behält die Suche, ohne Filter steht dort „Suche leeren“. Suche auch nach Zeichnung, Bezeichnung, Sachnummer |
| 5 180 Stück teurer als 200 | Der Mengenhinweis des Angebots fehlte bei der Bestellung | „200 Stk wären 197,60 € günstiger“ im Bestelldialog und an der Auftragsposition, nur intern; die Menge ändert niemand von selbst |
| 6 Kleines | – | Alter Preis immer mit „je 10“; an der Position steht, dass die Annahme den Preis aus der Preisliste geholt hat; Änderungsprotokoll in Klartext und nach dem Sichern aktuell |

## Entscheidungen

- **Teilbestellung je Position.** Bestellt der Kunde von einer Position weniger als angeboten, ist die Position bestellt; für die übrige Menge gibt es keinen angebotenen Preis.
- **Nichts doppelt:** Eine bestellte Position steht nicht noch einmal zur Wahl, ebenso wenig ihre Alternativen. Zwei gleichzeitige Bestellungen zum selben Rest: Die zweite bekommt 409.
- **Nach dem Ablauf** nimmt das Angebot nur noch eine Bestellung mit Datum innerhalb der Gültigkeit an. Sonst braucht der Rest ein neues Angebot; er fällt aus dem Nachfassen.
- **Wieder öffnen** nimmt die letzte Bestellung zurück, nicht die früheren.
- **Bestand:** Teilbestellungen von vorher behalten ihren abgesagten Rest. Eine einzelne Absage lässt sich zurücknehmen, solange das Angebot gilt; dann ist die Position wieder offen.
- **Mengenhinweis:** genannt wird die kleinste angebotene Menge, die insgesamt weniger kostet. 180 × 18,32 = 3.297,60 €, 200 × 15,50 = 3.100,00 €, also 197,60 €.
- **Protokoll:** `tests/protokollfelder.json` nennt jedes protokollierte Feld aller Module. Ein neues Feld ohne Klartext lässt `protokollfelder.test.ts` scheitern.

## Zusammenführen mit dem Abgleich (Paket 2 des Auftrags)

- Beide Zweige haben eine Migration im Schema `auftrag`: hier `AuftragssucheUndTeilbestellung`, dort `Abgleich`. Der `ModelSnapshot` braucht beide Seiten; danach `dotnet ef migrations has-pending-model-changes`.
- `tests/protokollfelder.json` neu schreiben und den neuen Feldern in `web/src/lib/protokoll.ts` einen Namen geben.
