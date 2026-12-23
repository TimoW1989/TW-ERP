# Platten, Zuschnitte und Teile aus Platten

Stand 22.12.2026. Ergänzt [Artikelanlage](artikelanlage.md), [Kalkulation](kalkulation-ausbau.md),
[Detailkalkulation je Technologie](detailkalkulation-technologien.md) und das
[Kern-Datenmodell](kern-datenmodell.md). Grundlage sind Angaben des Nutzers aus der Praxis; mit „Annahme“
Gekennzeichnetes ist noch nicht bestätigt.

## 1 Worum es geht

1. Platten werden mit Übermaß gepresst und danach auf Stärke **kalibriert** (gehobelt).
2. Nicht jede Stärke wird gepresst. Eine **Zwischenstärke** (z. B. 23 mm) entsteht durch Hobeln der nächstdickeren
   Platte (z. B. 25 mm). Preisbasis ist die **Ausgangsplatte**, nicht die Endstärke.
3. Hobeln und Sägen gibt es in **beiden Reihenfolgen**; welche passt, hängt von der Menge ab.
4. Kunststoff-Fertigteile entstehen aus einem **Zuschnitt**, der **ein oder mehrere Teile** enthält (Aufspannung auf
   Vakuumplatten).

## 2 Vier Dicken, die nie vermischt werden

| Begriff | Bedeutung | Wo gespeichert | Wofür |
|---|---|---|---|
| **Nenndicke** | Dicke, unter der die Platte geführt wird | Plattenartikel | Artikel, Preis, Bestand |
| **Rohdicke** | Pressdicke = Nenndicke + Aufmaß | Detailkalkulation Pressen, Charge „Pressung“ | Einsatzgewicht, Presszeit |
| **Ausgangsdicke** | Nenndicke der Platte, aus der gearbeitet wird | Position bzw. Materialposition | Materialpreis, Materialverbrauch |
| **Endstärke** | Dicke nach dem Hobeln auf Kundenwunsch | Position bzw. Materialposition | Liefergewicht, Bezeichnung, Prüfmaß |

- Ohne Zwischenstärke ist Endstärke = Ausgangsdicke. Eine Endstärke über der Ausgangsdicke wird abgelehnt.
- Das Aufmaß ist ein Richtwert je Werkstoff und Dicke, Pflege in KA11, kein fester Wert im Programm.
- **Bestandsrelevant ist die Nenndicke.**
- **Oberfläche als Merkmal des Plattenartikels: gehobelt (Regelfall) oder pressblank.** Pressblanke Platten werden
  selten, aber bewusst ungehobelt verkauft, weil die Oberfläche deutlich glatter ist. Sie sind ein eigener Artikel
  (gleiche Sorte, Farbe, Dicke, andere Oberfläche) mit eigenem Preis; die Oberfläche steht in Bezeichnung, Angebot und
  Lieferschein. Hobeln ist daran nicht erlaubt, ohne die Oberfläche auf „gehobelt“ zu setzen; als Ausgangsplatte für
  Zwischenstärken wird sie nicht vorgeschlagen. Beim Pressen entfallen Aufmaß und Kalibrieren, die Dickentoleranz ist
  gröber (Annahme).
- Zum Hobeln vorgesehene Rohplatten bleiben Ware in Arbeit.

## 3 Zwischenstärke ist kein Artikel

Wie der Zuschnitt je Maß ist die Zwischenstärke eine **Position auf dem Plattenartikel**: Artikel 25 mm, Zuschnittmaß
L × B, Endstärke 23 mm. So entstehen keine Einmal-Artikel. Wiederkehrende Fälle dürfen Standardzuschnitt (Art 4) sein;
der `ausgangsartikel` bleibt die dickere Platte, `endstaerke` kommt als eigenes Feld dazu.

- **Abtrag abwägen statt hart sperren:** Auch 30 auf 22 mm ist üblich, weil sonst eine ganze Platte im Pressformat
  (Abschnitt 6) für wenige Zuschnitte gepresst werden müsste. 40 oder 50 auf 22 mm lohnt nicht.
  Das System stellt beide Wege gegenüber: Hobeln mit Mehrmaterial durch die größere Ausgangsdicke, Pressen mit
  Menge der ganzen Platte und dem Rest, der auf Lager geht. Ab einer je Werkstoff gepflegten Hinweisgrenze
  (Vorgabe 10 mm, Annahme) erscheint „Abtrag groß, Pressen prüfen“; gesperrt wird nicht.
- **Immer beidseitig hobeln:** Einseitiger Abtrag lässt die Platte durch Materialspannungen rund werden. Der Abtrag
  wird auf beide Seiten verteilt, das Wenden gehört zu jeder Planzeit. Das gilt für Platten und Zuschnitte.
- Eingabe der gewünschten Stärke genügt: Gibt es sie nicht, schlägt das System die **nächstdickere** Platte derselben
  Sorte, Farbe und Regenerat-Einordnung vor, zuerst mit Bestand (sobald `lager` da ist).
- Preis: Material **immer nach Ausgangsdicke** (bestätigt 22.12.2026). Das Hobeln wird **nicht aus Durchgängen
  berechnet**, weil deren Zahl vom Abtrag abhängt und vorab nicht bekannt ist. Vorgabe ist „im Preis enthalten“; der
  Vertrieb kann je Position eine Pauschale eintragen. Weil beidseitiges Hobeln aufwendig ist, zeigt die Position den
  Aufwand (Abtrag, Stückzahl, beidseitig) neben dem Preis, damit die Entscheidung bewusst fällt.
- Charge und Zeugnis laufen von der Ausgangsplatte durch.

## 4 Technologie „Hobeln/Kalibrieren“

Eigene Technologie neben Pressen und Sägen, weil sie an drei Stellen vorkommt: nach dem Pressen, für Zwischenstärken
und in der Fertigung von Teilen. „Dicke kalibrieren“ beim Plattenpressen verweist auf dieselben Regeln.

| | |
|---|---|
| Kopf | Werkstoff, Werkstückmaß L × B, Ausgangsdicke, Endstärke, Werkstücke je Los |
| Elemente | Planzeit Hobeln beidseitig, Auflegen/Wenden/Abnehmen; je Los: Einrichten |
| Regeln | **Erfahrungswerte statt Durchgänge:** Planzeit je Platte bzw. Zuschnitt nach Abtragsstufe und Größe, von Hand übersteuerbar; `Abtrag = Ausgangsdicke − Endstärke`; Späne = Fläche × Abtrag × Dichte |
| Prüfungen | Hinweisgrenze Abtrag, Arbeitsbreite und Mindestlänge der Maschine, Endstärke ≤ Ausgangsdicke, Oberfläche nicht pressblank |
| Tabellen | Planzeit je Abtragsstufe und Größe, Hinweisgrenze Abtrag je Werkstoff – leer ausgeliefert, vom Betrieb gepflegt |

Mit Rückmeldungen aus der Fertigung (`fertigung`) können die Planzeiten später aus Ist-Zeiten vorgeschlagen werden.

**Hobelspäne gehen als Mahlgut zurück ins Regenerat** (bestätigt 22.12.2026), auch die Späne von Neuware-Platten. Das
System weist die Menge je Sorte und Farbe aus; mit `lager` wird sie als Zugang Mahlgut gebucht. Im Preis wird sie
nicht gutgeschrieben (Annahme), weil der Zuschnitt mit der vollen Ausgangsdicke berechnet wird.

## 5 Reihenfolge Hobeln und Sägen

`P` = benötigte Platten `= aufrunden(Zuschnitte / Zuschnitte je Platte)`, `Z` = Zuschnitte.

| | Hobeln → Sägen | Sägen → Hobeln |
|---|---|---|
| Hobelgänge | `P` Platten | `Z` Zuschnitte |
| Handhabung | wenige große Teile | viele kleine Teile |
| Reststück | hat Endstärke, schwer wieder verwendbar | behält Ausgangsdicke |
| Typisch | viele Zuschnitte, ganze Platten | wenige Zuschnitte aus einer Platte |

Weil sich die Hobelzeit nicht verlässlich vorausberechnen lässt, vergleicht das System keine Kosten, sondern schlägt
nach Menge vor: füllen die Zuschnitte ganze Platten (Vorgabe: letzte Platte mindestens zur Hälfte genutzt), dann
Hobeln → Sägen, sonst Sägen → Hobeln, damit der Rest seine Ausgangsdicke behält. Unterschreitet der Zuschnitt die
Mindestlänge des Hobels, ist nur Hobeln → Sägen möglich. Die Reihenfolge bleibt von Hand änderbar, der Rest mit
Endstärke wird ausgewiesen.

## 6 Pressformate

Übliche Pressformate sind **4 × 2, 6 × 2, 6 × 2,5 und 8 × 2 m** (Nutzer 22.12.2026); am Markt gibt es Pressen bis
12 × 2 m. Formate sind deshalb **Daten, keine feste Liste**:

- Die **Pressform** (Betriebsmittel) trägt Innenmaß L × B und größte Rahmenhöhe, die **Presse** (Arbeitsplatz) Etagen,
  Formen je Etage, größten spezifischen Druck und größte Temperatur. Platten je Pressung = Etagen × Formen.
- **Pressformat ist nicht Verkaufsformat:** Eine Pressplatte wird nach dem Besäumen in ein oder mehrere Verkaufs- oder
  Lagerformate geteilt. Der Plattenartikel führt das Lagerformat, die Pressung das Pressformat; Aufteilung und Rest
  stehen in der Pressplanung.
- Der Vergleich „Hobeln oder Pressen“ (Abschnitt 3) rechnet mit dem kleinsten passenden Pressformat und zeigt, wie viel
  davon als Rest auf Lager ginge.
- **Pressprogramm** (Druck- und Temperaturverlauf je Werkstoff und Dicke) ist eine Vorgabe je Artikel und Presse;
  Ablage mit `technik`, Protokoll je Charge später über `maschinendaten`.

## 7 Fertigteile: Teile je Zuschnitt

Die Materialposition der Kalkulation (Paket 3) erhält:

- Ausgangsartikel, **Zuschnittmaß L × B**, Ausgangsdicke, optional Endstärke,
- **Teile je Zuschnitt** (ganzzahlig, mindestens 1; Eingabe, später Vorschlag aus Teilmaß, Abstand und Rand),
- daraus `Zuschnitte = aufrunden(zu fertigende Teile / Teile je Zuschnitt)`; `Material je Los = Zuschnitte ×
  Zuschnittkosten`. Je Stück wird durch die Losmenge geteilt, deshalb unterscheidet sich der Wert je Staffel.

Beispiel: 50 Teile, 4 Teile je Zuschnitt → 13 Zuschnitte, 2 Plätze bleiben frei. Zuschnitt 500 × 300 × 25 mm, Dichte
0,93 g/cm³ → 3,4875 kg je Zuschnitt, 45,3375 kg je Los, 0,90675 kg je Teil (statt 0,871875 kg ohne Aufrunden).

**Arbeitsgänge** erhalten einen Zeitbezug: je Teil, **je Zuschnitt** oder je Aufspannung. Sägen und Hobeln zählen je
Zuschnitt (oder je Platte), Entgraten und Prüfen je Teil. In der Detailkalkulation Fräsen gilt
`Teile je Aufspannung = Zuschnitte je Aufspannung × Teile je Zuschnitt`; Werkstückwechsel und Werkzeugwechsel verteilen
sich darauf. Vakuumplatten sind Betriebsmittel mit nutzbarer Fläche, gegen die das Zuschnittmaß geprüft wird.

## 8 Einordnung in Module und Pakete

| Modul / Paket | Ergänzung |
|---|---|
| `material`, N2 (umgesetzt 22.12.2026) | Nenndicke und Oberfläche (gehobelt/pressblank) am Plattenartikel, `endstaerke` am Standardzuschnitt (pressblanke Platte mit Endstärke abgelehnt); Chargenweg Platte → gehobelter Zuschnitt → Teil |
| `ressourcen` | Technologie Hobeln im Katalog (umgesetzt mit 5a); mit der jeweiligen Technologie (5b–5d): Arbeitsraumdaten (Breite, Mindestlänge, Dickenbereich); Fläche der Vakuumplatte; Innenmaß der Pressform, Etagen und Formen der Presse |
| Detailkalkulation 5b Fräsen | Teile je Zuschnitt, Zuschnitte je Aufspannung |
| Detailkalkulation 5c Sägen | zusammen mit **Hobeln** bauen, Vergleich der Reihenfolge |
| Detailkalkulation 5d Pressen | Rohdicke aus Aufmaß, Kalibrieren über die Technologie Hobeln |
| Kalkulation Paket 3 | Materialposition mit Zuschnittmaß, Teile je Zuschnitt, Ausgangsdicke/Endstärke; Zeitbezug am Arbeitsgang |
| Anfragemappe A2/A3 | Zuschnittmaß und Teile je Zuschnitt schon in der Schnellkalkulation |
| `preise`, `angebot` | Zuschnitt mit Endstärke, Preis nach Ausgangsdicke, optionale Hobelpauschale; eigener Preis für pressblank |
| `technik`, `fertigung`, `lager` | Reihenfolge als Arbeitsplanvariante; Rest mit tatsächlicher Dicke zurückbuchen |

Tests: Aufrunden je Staffel, ein Teil je Zuschnitt = heutiges Ergebnis, Endstärke = Ausgangsdicke ergibt kein
Hobeln, Abtrag über der Hinweisgrenze meldet, sperrt aber nicht, mehr Teile je Zuschnitt erhöhen nie den Materialeinsatz je Los, beide Reihenfolgen liefern dieselbe
Liefermenge.

## 9 Entscheidungen (22.12.2026)

1. Material nach Ausgangsdicke, Späne ins Regenerat.
2. Hobeln wird nicht aus Durchgängen berechnet; Vorgabe „im Preis enthalten“ (Annahme aus der Aussage des Nutzers).
3. Pressblanke Platten gibt es selten; sie sind wegen der glatteren Oberfläche ein eigenes Verkaufsprodukt.
4. Großer Abtrag wird abgewogen, nicht gesperrt: 30 auf 22 mm kommt vor, 40 oder 50 auf 22 mm lohnt nicht. Hinweisgrenze
   10 mm (Annahme, pflegbar).
5. Platten und Zuschnitte werden immer beidseitig gehobelt, sonst verziehen sie sich.
