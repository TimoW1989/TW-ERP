# Konzept Kalkulation – Ausbau (Backlog 3 bis 6)

Stand 22.12.2026; Pakete 1 bis 3 umgesetzt. Umsetzungsvorlage für die Backlog-Punkte 3 (Rechenkern berichtigen), 4 (Schema als Daten
je Mandant, Ergebnis-Schnappschuss), 5 (Kalkulationskopf, Versionen, Staffeln, Baugruppenbaum, Fremdleistung als
Arbeitsgang) und 6 (Detailkalkulation Fräsen). Sicht: Kalkulator in der Lohnfertigung (Drehen, Fräsen, Blech,
Schweißen, Kunststoffzerspanung, Fremdleistungen wie Verzinken und Beschichten). Bezug:
[LEITPLANKEN.md](../LEITPLANKEN.md), [ARCHITEKTUR.md](../ARCHITEKTUR.md) (Zielmodell),
[kern-datenmodell.md](kern-datenmodell.md), [vorgangskommunikation.md](vorgangskommunikation.md),
[benutzerverwaltung.md](benutzerverwaltung.md). Die Fragen am Ende (Abschnitt 11) sind am 21.12.2026 nach Empfehlung
entschieden.

## 1 Ziel

Eine Kalkulation, die ein Kalkulator ohne Nebenrechnung in einer Tabelle führt und die der Vertrieb unverändert in
ein Angebot übernimmt:

1. **Richtig rechnen:** intern ungerundet, auf Losbasis, mit Preiseinheit für Kleinteile; Sätze getrennt nach
   Maschine, Lohn und Energie sowie nach Rüsten und Laufen; Einmalkosten wahlweise ausgewiesen statt versteckt.
2. **Fremdleistung als Arbeitsgang** an ihrer Stelle in der Fertigungsfolge, abgerechnet je Stück, kg, m² oder
   pauschal, mit Mindestpreis und Transport.
3. **Schema als Daten:** jeder Mandant legt Zeilen, Basen und Sätze seines Kalkulationsschemas selbst fest.
4. **Beleg statt Rechenblatt:** Kopf mit Kunde, Anfrage, Zeichnung und Index, Status und Versionen; jede gesicherte
   Version trägt ihr Ergebnis als Schnappschuss („Stand von damals“, B7).
5. **Staffeln und Baugruppen:** Staffelmengen am Kopf, mehrstufiger Baum aus Baugruppen, Fertigungs- und Kaufteilen.
6. **Fräsen** in der Detailkalkulation, gleichwertig zum Drehen, auch für Kunststoffe.

Nicht Ziel: Zuschnitt- und Halbzeugverkauf (kalkuliert der Vertrieb über `preise` im Angebot, siehe 6.3),
Nachkalkulation, Druck/PDF (Backlog 7), Blech- und Schweiß-Technologiedaten (Backlog 12), Stammarbeitsplan
(`technik`).

## 2 Ist-Stand und Defizite

Ist (Code `src/Modules/Kalkulation`): `Zuschlagskalkulation.Berechne` rechnet ein festes Schema mit 14 Zeilen
(10–140) je Stück; gespeichert werden Kopf (`kalkulation`), `arbeitsgang` (tr, te, ein Stundensatz, Arbeitsplatz,
Detail als jsonb) und `fremdleistung` (Betrag je Stück). Detailkalkulation Drehen mit Elementtypen als Plug-ins
(`IBearbeitungselement`), Schnittwerten je Mandant (KA11) und Bausteinbibliothek.

| Nr | Defizit | Folge | Punkt |
|---|---|---|---|
| D1 | Jede Schemazeile wird je Stück auf Cent gerundet, Zuschläge rechnen auf gerundete Basen. | Widerspricht F8; bei Kleinteilen (Material 0,12 € je Stück) Fehler im Prozentbereich, Rundungsdrift in der Staffel. | 3 |
| D2 | Keine Preiseinheit. | Teile unter 1 € lassen sich nicht sauber anbieten (je 100, je 1000). | 3 |
| D3 | Ein Gesamtsatz je Arbeitsgang. | Mehrmaschinenbedienung, Einrichterlohn, mannlose Laufzeit und Energie nicht abbildbar; `IEnergieAuskunft` hat keinen Nutzer. | 3 |
| D4 | Sondereinzelkosten nur als ein Betrag je Los, immer umgelegt. | Werkzeug- und Vorrichtungskosten lassen sich nicht getrennt anbieten; bei mehreren Losen falsch vervielfacht. | 3 |
| D5 | Fremdleistung nur als Betrag je Stück, ohne Stellung in der Fertigungsfolge. | Kein Mindestpreis, keine Abrechnung nach Gewicht oder Fläche; für Arbeitsplan und Termin fehlt die Reihenfolge. | 3, 5 |
| D6 | Schema und Zuschlagsarten fest im Code. | Andere Zuschlagsstruktur (Fertigungsgemeinkosten, Provision, Verpackung, Rabatt) nur per Programmänderung. | 4 |
| D7 | Ergebnis wird bei jedem Öffnen neu gerechnet. | Eine Regel- oder Stammänderung ändert alte Kalkulationen still (B7). | 4 |
| D8 | Kopf ohne Kunde, Anfrage, Zeichnung und Index, Status, Version; Losgröße ist ein einzelnes Feld, Staffel nur als Abfrage. | F5 nicht erfüllt; kein Bezug für Angebot; angebotene Stände nicht festgehalten. | 5 |
| D9 | Material ist ein Betrag mit Freitext. | Kein Bezug zu Werkstoff, Halbzeug und Gewicht; keine Baugruppen und Kaufteile. | 5, 8 |
| D10 | Detailkalkulation kennt nur Drehen, Kopf ist auf Rundmaterial zugeschnitten; keine Kunststoffgruppen. | Frästeile und Kunststoffteile nur mit geschätzten Zeiten. | 6 |

## 3 Fachmodell

### 3.1 Begriffe und Entitäten

Alle Tabellen im Schema `kalkulation`, mandanteneigen (`IMandantEigen`), Kopf `[Protokolliert]`, Kinder
`[ProtokollTeil]`. Zwischen Modulen nur fachliche Schlüssel (T5).

| Entität | Tabelle | Inhalt |
|---|---|---|
| Kalkulation (Kopf) | `kalkulation` | Nummer (Nummernkreis `kalkulation.kalkulation`, unveränderlich), Bezeichnung, Kunde (Partnernummer aus `partner`, bis dahin Text – wie beim Betriebsmittel), Anfrage (Referenz des Kunden, Datum, später Bezug zur Anfrage in `angebot`), Verweis auf die aktuelle Version. |
| Version | `version` | laufende Nummer je Kalkulation (Anzeige „1042/2“), Status, Änderungsgrund, Preiseinheit, Schema (Kennung + Version), Satzübersteuerungen, Mehrmengenregel, gültig bis (Preisbindung), Regelwerk, Ergebnis-Schnappschuss, freigegeben von/am, Zeilenversion für B9. |
| Staffelzeile | `staffel` | Menge (Stück), optional abweichendes Fertigungslos (Rahmenmenge in mehreren Losen), Kennzeichen Hauptmenge. |
| Knoten | `knoten` | Baum je Version: Art (Baugruppe, Fertigungsteil, Kaufteil), Elternknoten, Position, Menge je Elternteil, Bezeichnung, Artikelbezug (Artikelnummer + Index) bzw. Zeichnungsnummer + Index, Fertiggewicht (kg) und Oberfläche (m²) je Stück als Bezugsgrößen für Fremdleistung und Beschichtung. Die Wurzel ist das kalkulierte Teil. |
| Materialposition | `materialposition` | je Knoten: Artikel aus `material` (Halbzeug, Kaufteil) oder Freitext; Einsatzmenge je Stück mit Einheit (Kernel-`Menge`), Rohmaß und berechnete Masse mit Rechenweg (F9), Verschnitt %, Preis (Kernel-`Preis`: Betrag je Preismenge und Einheit) mit Herkunft und Stand, Kennzeichen „beigestellt“ (Preis 0), Schrottgutschrift optional. |
| Arbeitsgang | `arbeitsgang` | je Knoten: Nummer, Art (Eigen, Fremd), Bezeichnung, Reihenfolge. Eigen: Arbeitsplatz, tr, te, Sätze (3.3), Verbrauchsmaterial je Stück, Baustein (Detailkalkulation oder Kostenbaustein) als jsonb. Fremd: Leistungsart, Abrechnungsbasis, Preis, Mindestpreis, Transport je Los, Lieferzeit in Arbeitstagen, Lieferant (später `partner`). |
| Einmalkosten | `einmalkosten` | je Version: Art (Programmierung, Vorrichtung, Werkzeug, Erstmuster/Prüfbericht, Sonstiges), Bezeichnung, Betrag oder Zeit × Satz, Verrechnung (3.5), optional Betriebsmittelnummer aus `ressourcen`, Eigentum (eigen, Kunde). |
| Kalkulationsschema | `schema`, `schemazeile` | siehe Abschnitt 4. |
| Fremdleistungsart | `fremdleistungsart` | Vorschlagswerte je Mandant: Bezeichnung, Abrechnungsbasis, Richtpreis, Mindestpreis, Transport, Lieferzeit; Herkunft „Richtwert / Firma“ (B6). Einkaufskonditionen gehören später nach `einkauf`; diese Tabelle bleibt Vorschlag für die Vorkalkulation. |

**Artikel und Index (F3–F5):** Der Knoten speichert Artikelnummer und Index als Werttyp (Zielmodell: `Artikelbezug`).
Bei gewähltem Artikel schlägt die Kalkulation den aktuellen Index vor; wählbar ist jeder freigegebene Index (F4).
Gesperrte Indizes sind für neue Versionen nicht wählbar, bestehende Versionen behalten ihren Stand. Zur Pflicht des
Artikels in der Anfragephase siehe Frage 5.

**Status der Version:** `in Arbeit → freigegeben → abgelöst`; daneben `verworfen`. Nur „in Arbeit“ ist änderbar.
Freigeben verlangt: mindestens eine Staffelzeile, Zeichnungsnummer und Index an der Wurzel, keine Fehlermeldung des
Rechenkerns, Schnappschuss geschrieben. Eine freigegebene Version wird nie geändert; „Neue Version“ kopiert sie nach
„in Arbeit“ mit Pflichtfeld Änderungsgrund (Menge, Index, Preisstand, Kundenwunsch …). Wird die neue Version
freigegeben, wird die bisherige „abgelöst“ – sie bleibt lesbar, weil Angebote auf Nummer **und** Version verweisen.
„Als Vorlage“ kopiert in eine neue Kalkulation (neue Nummer, Stammwerte werden wie bei neuen Arbeitsgängen frisch
gezogen).

### 3.2 Mengengerüst

Gerechnet wird je Staffelzeile mit Menge `m` (bestellte Stück) und Fertigungslos `n` (Vorgabe `n = m`). Anzahl Lose
`L = ⌈m / n⌉`; das letzte Los kann kleiner sein. Je Los gilt die Fertigungsmenge

`nF = n + Einstellteile + ⌈n × Ausschuss %⌉` (Vorgabe beider Werte 0, also `nF = n`).

Material und Laufzeiten fallen für `nF` an, Rüsten je Los, Einmalkosten einmal je Staffelmenge, verkauft werden `m`
Stück. In Baugruppen gilt für einen Unterknoten `m(Kind) = m(Eltern) × Menge je Elternteil`, jeweils mit eigener
Mehrmenge.

### 3.3 Sätze je Arbeitsgang

Aus dem Arbeitsplatzstamm (`ressourcen`) übernimmt der Arbeitsgang beim Anlegen einzeln und als „Stand von damals“:

| Größe | Quelle | Wirkung |
|---|---|---|
| Maschinensatz `MS` €/h | Arbeitsplatz (Maschinenstundensatz) | Rüsten und Laufen |
| Lohnsatz `LS` €/h | Arbeitsplatz (Lohnstundensatz) | Laufen, mal Bedienanteil |
| Rüstlohnsatz `LR` €/h | Vorgabe = `LS`, übersteuerbar (Einrichter) | Rüsten |
| Bedienanteil `b` | Vorgabe 1; 0,5 = ein Bediener an zwei Maschinen; 0 = mannlos | Faktor auf `LS` beim Laufen |
| Energie Betrieb `EB`, Bereitschaft `ES` €/h | `IEnergieAuskunft` am Stichtag der Kalkulation | Laufen bzw. Rüsten |

Jede Größe ist einzeln übersteuerbar; die Herkunft (Stamm / übersteuert / Altbestand) ist sichtbar, Abweichungen zum
heutigen Stamm werden angezeigt und nur per Knopf übernommen (B6, B7, bestehende Regel `Arbeitsplatzzuordnung`).

**Energie (Annahme A1):** Energie wird nur dann getrennt gerechnet, wenn am Arbeitsplatz der Schalter „Energie
getrennt rechnen“ gesetzt ist (neu in `ressourcen`, Vorgabe aus). Ohne Schalter gilt wie bisher: Energie steckt im
Maschinensatz, `EB = ES = 0`. Der Schalter verhindert Doppelzählung bei Plätzen, deren Energiebedarf zwar gepflegt,
deren Maschinensatz aber nicht bereinigt ist. Stichtag der Energiepreise ist das Anlagedatum der Version; er steht im
Schnappschuss („Preisstand vom …“).

### 3.4 Rechenregeln

Alle Beträge sind `decimal`, **je Los bzw. je Staffelmenge und ungerundet** (F8).

```
Material je Los        KM = Σ Positionen: Einsatzmenge je Stk × (1 + Verschnitt) × nF × Preis − Schrottgutschrift
Rüstkosten je Los      KR = tr / 60 × (MS + ES + LR)
Laufkosten je Los      KL = nF × te / 60 × (MS + EB + LS × b)
Verbrauch je Los       KV = nF × Verbrauchsmaterial je Stück
Fremdleistung je Los   KF = max(Bezugsmenge × Preis, Mindestpreis) + Transport
                       Bezugsmenge: nF (je Stück) · nF × Fertiggewicht (je kg) · nF × Oberfläche (je m²) · 1 (pauschal)
Einmalkosten umgelegt  KE = Betrag × m / Umlagemenge     (Umlagemenge = m oder feste Amortisationsmenge ≥ m)
Staffelmenge           K… (m) = Σ über die L Lose; Einmalkosten einmal
```

Preis und Menge laufen über `Preis.Je` und `Umrechner` des Kerns (F7); die Masse eines Rohteils kommt aus Maß und
Dichte über die Halbzeuggeometrie des Moduls `material` (F9), nicht aus einer eigenen Formel der Kalkulation. Der
Mindestpreis einer Fremdleistung gilt je Los (ein Los = eine Lieferung zum Fremdbearbeiter); mehrere
Fremdarbeitsgänge derselben Art werden nicht zusammengefasst.

Das Schema (Abschnitt 4) verknüpft diese Kostenarten zu Zeilen: Zuschläge rechnen auf die **ungerundete** Basis,
Summen addieren ungerundete Zeilen. Ein Zuschlag „im Hundert“ rechnet `Basis / (1 − Satz) − Basis`.

Baugruppen: Unterknoten werden bis zu ihren **Herstellkosten** gerechnet und gehen als Kostenart „Unterteile“ in den
Elternknoten ein; Verwaltungs-, Vertriebsgemeinkosten, Gewinn und Skonto fallen nur an der Wurzel an (Frage 3).
Kaufteile sind Materialpositionen des Knotens und tragen dessen Materialgemeinkosten.

### 3.5 Einmalkosten

Je Position eine Verrechnungsart:

| Verrechnung | Wirkung | Vorgabe für |
|---|---|---|
| separat ausweisen | nicht im Stückpreis; eigene Zeile im Ergebnis und später im Angebot, mit eigenem Zuschlagssatz aus dem Schema (Zeilenart „Einmalkosten separat“) | Vorrichtung, Werkzeug |
| umlegen auf Staffelmenge | `Betrag × m / m`, also voll in jeder Staffelmenge | Programmierung, Erstmuster |
| umlegen auf Amortisationsmenge `N` | anteilig `m / N`; Rest ist Risiko des Hauses und wird als Hinweis gezeigt | Serienwerkzeuge |

Bei Eigentum „Kunde“ und separater Ausweisung entsteht später ein Betriebsmittel im Kundeneigentum
(`ressourcen`, erst mit `auftrag`); die Kalkulation speichert nur die Angabe.

### 3.6 Rundung und Preiseinheit

| Regel | Inhalt |
|---|---|
| R1 | Gerechnet wird ungerundet (`decimal`, 28 Stellen); in der Datenbank `numeric(18,6)` für Beträge, `numeric(14,4)` für Zeiten und Sätze. |
| R2 | Gerundet wird genau an zwei Stellen: **Anzeige** (jede Zeile kaufmännisch auf Cent, `MidpointRounding.AwayFromZero`; Umschalter „genau“ zeigt vier Nachkommastellen) und **Belegwert**. |
| R3 | Belegwert ist der **Verkaufspreis je Preiseinheit**: `P = Runden(VK(m) / m × PE, 2)` mit `PE ∈ {1, 10, 100, 1000}` Stück. Er ist der einzige gerundete Wert, der weitergegeben wird. |
| R4 | Positionswert `= Runden(P × m / PE, 2)`. Er darf vom ungerundeten `VK(m)` abweichen; die Differenz steht im Rechenweg („Rundung Preiseinheit“). |
| R5 | Angezeigte Zwischensummen sind die gerundete exakte Summe, nicht die Summe gerundeter Zeilen. Weicht beides ab, zeigt die Zeile den Hinweis „Rundungsdifferenz 0,01 €“ (B5: der Rechenweg bleibt erklärbar). |
| R6 | Zeiten: Elementzeiten der Detailkalkulation bleiben auf 0,0001 min, te und tr auf 0,01 min (bestehende Regel); die Kostenrechnung rundet Zeiten nicht weiter. |
| R7 | Die Vorgabe der Preiseinheit folgt dem Preis: unter 1 € je Stück Vorschlag 100, unter 0,10 € Vorschlag 1000; der Kalkulator entscheidet. |

Das Regelwerk des Rechenkerns bekommt eine Versionsnummer (`Rechenkern.Regelwerk`, heute 1, neu 2); sie steht in
jedem Schnappschuss, wie beim `Detailrechner`.

### 3.7 Beispielrechnung (neue Referenz „Distanzbuchse“)

Distanzbuchse Ø20 × 30 aus Automatenstahl, galvanisch verzinkt, Staffelmenge 500 Stück in einem Los, Preiseinheit
100 Stück, Mehrmenge 0. Zuschläge wie im Standardschema (MGK 8 %, Fremdleistung 10 %, VwGK 9 %, VtGK 6 %, Gewinn
12 %, Skonto 2 % im Hundert).

Eingaben:

- Material: Rundstahl Ø20, Abschnitt 33 mm (30 + 3 Abstich), Dichte 7,85 g/cm³, 1,45 €/kg, Verschnitt 4 %.
  Masse = π/4 × 2,0² cm² × 3,3 cm × 7,85 g/cm³ = 81,383 g = 0,081383 kg.
- AG 0010 Drehen CNC (eigen): tr 45 min, te 0,85 min; MS 52,00, LS 36,00, LR 36,00 €/h, Bedienanteil 0,5
  (Stangenlader); Energie getrennt: Betrieb 2,40, Bereitschaft 0,60 €/h.
- AG 0020 Verzinken (fremd): 0,95 €/kg, Mindestpreis 85,00 € je Los, Transport 25,00 € je Los; Fertiggewicht
  0,052 kg je Stück.
- Einmalkosten: Programmierung 60,00 € (umlegen auf Staffelmenge); Spannbacken 180,00 € (separat ausweisen).

| Zeile | Rechenweg | Betrag je Los (exakt) | Anzeige |
|---|---|---:|---:|
| 10 Materialeinzelkosten | 0,081383 kg × 1,04 × 1,45 €/kg × 500 | 61,3628 | 61,36 |
| 20 Materialgemeinkosten | 8 % von Zeile 10 | 4,9090 | 4,91 |
| 30 Materialkosten | 10 + 20 | 66,2718 | 66,27 |
| 40 Rüstkosten | 45 min / 60 × (52,00 + 0,60 + 36,00) | 66,4500 | 66,45 |
| 41 Laufkosten | 500 × 0,85 min / 60 × (52,00 + 2,40 + 36,00 × 0,5) | 512,8333 | 512,83 |
| 50 Einmalkosten umgelegt | Programmierung 60,00 × 500 / 500 | 60,0000 | 60,00 |
| 60 Fremdleistungen | max(500 × 0,052 kg × 0,95 = 24,70; 85,00) + 25,00 → Mindestpreis greift | 110,0000 | 110,00 |
| 70 Fremdleistungszuschlag | 10 % von Zeile 60 | 11,0000 | 11,00 |
| 80 Herstellkosten | 30 + 40 + 41 + 50 + 60 + 70 | 826,5551 | 826,56 |
| 90 Verwaltungsgemeinkosten | 9 % von Zeile 80 | 74,3900 | 74,39 |
| 100 Vertriebsgemeinkosten | 6 % von Zeile 80 | 49,5933 | 49,59 |
| 110 Selbstkosten | 80 + 90 + 100 | 950,5384 | 950,54 |
| 120 Gewinn | 12 % von Zeile 110 | 114,0646 | 114,06 |
| 130 Skonto | 2 % im Hundert: 1.064,6030 / 0,98 − 1.064,6030 | 21,7266 | 21,73 |
| 140 Verkaufspreis Staffelmenge | 110 + 120 + 130 | 1.086,3296 | 1.086,33 |

Belegwerte: `P = Runden(1.086,3296 / 500 × 100, 2) = 217,27 €` je 100 Stück; Positionswert `5 × 217,27 =
1.086,35 €` (Rundung Preiseinheit +0,02 €). Separat: Spannbacken 180,00 € zuzüglich Zuschlag laut Schema. Zum
Vergleich: ein auf Cent gerundeter Stückpreis (2,17 €) ergäbe 1.085,00 € – 1,33 € weniger; die alte Regel hätte
zusätzlich das Material mit 0,12 statt 0,1227 € je Stück angesetzt (−2,2 %).

Staffel derselben Kalkulation (für Referenztests):

| Menge | Fremdleistung je Los | Herstellkosten | VK Staffelmenge (exakt) | Preis je 100 Stück | Positionswert |
|---:|---:|---:|---:|---:|---:|
| 100 | 110,00 (Mindestpreis) | 363,2710 | 477,4419 | 477,44 | 477,44 |
| 500 | 110,00 (Mindestpreis) | 826,5551 | 1.086,3296 | 217,27 | 1.086,35 |
| 1.000 | 110,00 (Mindestpreis) | 1.405,6603 | 1.847,4392 | 184,74 | 1.847,40 |
| 5.000 | 272,00 (247,00 + 25,00) | 6.216,7014 | 8.170,5218 | 163,41 | 8.170,50 |

**Bestehende Referenz „Konsole“:** Mit dem neuen Regelwerk bleiben bei Losgröße 50 alle angezeigten Zeilen
centgleich (Verkaufspreis 25,03 €, exakt 25,0330). In der Staffel 1/10/50/100/500 ändert sich nur der Preis bei
Losgröße 1 von 202,36 auf 202,35 €. Die Referenz wird bewusst neu festgelegt (Q5).

### 3.8 Kostenbausteine

Neben der Detailkalkulation (liefert Zeiten) gibt es Kostenbausteine (Zielmodell: Erweiterungspunkt
`IKostenbaustein`). Ein Baustein hängt an einem eigenen Arbeitsgang, beschreibt seine Eingaben wie ein
Bearbeitungselement und liefert `tr`, `te`, Verbrauchsmaterial je Stück, Rechenweg und Meldungen. Erster Baustein:

**Pulverbeschichtung im Haus** – Eingaben: Oberfläche je Stück (vom Knoten), Schichtdicke µm, Pulverdichte g/cm³,
Auftragswirkungsgrad %, Pulverpreis €/kg, Farbwechselzeit je Los, Teile je Gehänge bzw. Takt.

```
Pulver je Stück [kg] = Fläche [m²] × Schichtdicke [µm] × Dichte [g/cm³] / 1000 / Wirkungsgrad
Beispiel: 0,12 m² × 80 µm × 1,5 g/cm³ / 1000 / 0,60 = 0,024 kg → × 6,50 €/kg = 0,156 € je Stück
tr = Farbwechsel (entfällt, wenn „Farbe läuft durch“);  te = Taktzeit / Teile je Gehänge
```

Alle Vorgabewerte sind Richtwerte mit Herkunft (B6). Schweißen (Nahtlänge, Drahtverbrauch) und Blech (Schnittlänge,
Biegungen) folgen als weitere Bausteine mit Backlog 12; das Modell hier verbaut sie nicht (Verbrauchsmaterial und
Zeiten je Arbeitsgang genügen).

### 3.9 Detailkalkulation Fräsen

Der Rahmen bleibt (`Detailauftrag`, Aufspannungen, Elemente, Schnittwertstand, Vorgaben je Arbeitsplatz,
Kalibrierfaktor). Erweiterungen:

- **Kopf:** Technologie (Drehen / Fräsen) bestimmt die Rohteilangabe: Ausgangs-Ø bzw. Rohteil L × B × H. Bestehende
  Details ohne Angabe gelten als Drehen (Grundlage mit Paket 5a umgesetzt).
- **Elementtypen** (Technologie „Fräsen“): Planfräsen, Konturfräsen (außen/innen), Rechtecktasche, Kreistasche, Nut,
  Fase/Kante brechen; Bohren, Senken, Reiben, Gewindebohren und -formen werden wiederverwendet (auf der Fräsmaschine
  ohne Bezug zum Werkstück-Ø, mit Positionierzeit je Bohrung). Angestellte Bearbeitung (4./5. Achse) zählt als
  Schwenkzeit je Seite in der Nebenzeit; Simultanbearbeitung ist nicht Teil dieses Pakets.
- **Formeln:** `n = vc × 1000 / (π × D)` (begrenzt durch n max des Arbeitsplatzes), `vf = fz × z × n`,
  Bahnelemente `th = (Weg + Anlauf + Überlauf) × Schnitte / vf` mit Schnitten aus Tiefe / ap und Breite / ae;
  Taschen über das Zeitspanvolumen `Q = ae × ap × vf / 1000` cm³/min, `th = Volumen / Q` plus Schlichtbahn für Wand
  und Boden. Leistungsprüfung `P = Q × kc / (60 000 × η)` gegen die Antriebsleistung; bei Überschreitung Warnung und
  Vorschlag für ein kleineres ap (wie beim Drehen).
- **Schnittwerte:** Die Tabelle hat `fz`, Zähnezahl und `ae %` bereits. Neue Bearbeitungen (Planfräsen, Schruppen,
  Schlichten, Nutfräsen) je Werkstoffgruppe und Schneidstoff als Richtwerte; Korrekturfaktor für `fz` nach
  Fräser-Ø-Klasse, ebenfalls Richtwert und in KA11 übersteuerbar.
- **Kunststoffe:** neue Zerspanungsgruppen für Thermoplaste (weich, technisch, verstärkt) in der Schnittwerttabelle
  und in `Zerspanungsgruppe.Alle` des Material-Vertrags (beide müssen übereinstimmen, bestehender Host-Test).
  Entgraten und Temperieren kommen als Planzeitbausteine in die Bibliothek.
- **Ort im Code:** wie Drehen als Baustein in `Domain/Detail/<Technologie>` des Moduls `kalkulation`. Die Auslagerung in einen
  Technologie-Baustein `zerspanung` (Zielmodell 4T) folgt, sobald `IBearbeitungselement` im Vertrag der Kalkulation
  steht und ein zweiter Baustein (Blech) dazukommt (Annahme A4).

## 4 Schema als Daten

### 4.1 Modell

`schema`: Kennung (z. B. `STANDARD`), Bezeichnung, Version, Status (Entwurf / aktiv / abgelöst), gültig ab,
Kennzeichen Vorgabe des Mandanten. `schemazeile`: Nummer, Bezeichnung, Zeilenart, Parameter, Satzvorgabe, „Satz in
der Kalkulation übersteuerbar“, Rolle, Kennzeichen „im Angebot ausweisen“.

Zeilenarten – ein fester Baukasten, kein Formeleditor (Frage 1):

| Zeilenart | Parameter | Beispiel |
|---|---|---|
| Kostenart | eine oder mehrere Kostenarten aus dem Mengengerüst: Material, Rüsten, Laufen (wahlweise getrennt nach Maschine, Lohn, Energie), Verbrauchsmaterial, Fremdleistung, Einmalkosten umgelegt, Unterteile | „Materialeinzelkosten“, „Fertigungslohn“ |
| Zuschlag vom Hundert | Basis = Liste früherer Zeilen, Satz % | MGK, Fertigungsgemeinkosten auf Lohn, VwGK, Gewinn |
| Zuschlag im Hundert | Basis, Satz % | Skonto, Vertreterprovision, Kundenrabatt |
| Festbetrag | je Stück, je Los oder je Staffelmenge | Verpackung, Prüfprotokoll |
| Summe | Liste oder Bereich früherer Zeilen | Herstellkosten, Selbstkosten |
| Einmalkosten separat | Satz % auf separat ausgewiesene Einmalkosten | „Werkzeugkosten“ |

Rollen kennzeichnen Zeilen, die andere Funktionen lesen: `Herstellkosten`, `Selbstkosten`, `Barverkaufspreis`,
`Verkaufspreis`. Staffel, Baugruppenrechnung (Herstellkosten der Unterteile), Vertrag und Feldrechte hängen an den
Rollen, nicht an Zeilennummern.

Prüfungen beim Aktivieren (Fehler am Feld, B8): Zeilennummern eindeutig; Basen und Summen nennen nur frühere Zeilen
(damit zyklenfrei); jede Rolle höchstens einmal, `Herstellkosten` und `Verkaufspreis` genau einmal; **jede Kostenart
kommt in genau einer Kostenart-Zeile vor** (sonst fielen Kosten unter den Tisch oder zählten doppelt); jede Zeile
außer der letzten fließt in eine spätere Zeile ein; Sätze zwischen 0 und unter 100 % bei „im Hundert“.

### 4.2 Verwendung

- Jeder Mandant erhält beim Einrichten und bei der Migration das Schema `STANDARD` Version 1, das dem heutigen
  festen Schema entspricht (Zeilen 10–140, Fertigung getrennt in Rüsten und Laufen, dazu „Einmalkosten separat“).
- Eine Version der Kalkulation speichert Kennung und Version ihres Schemas und je übersteuerbarer Zeile den
  verwendeten Satz mit Herkunft (Schema / übersteuert).
- Ein aktives Schema wird nicht geändert; Ändern erzeugt eine neue Schemaversion (Entwurf → aktiv, die alte wird
  abgelöst). Bestehende Kalkulationen bleiben auf ihrer Schemaversion; „Auf aktuelles Schema umstellen“ ist ein Knopf
  in einer Version „in Arbeit“ und zeigt vorher die Preisdifferenz je Staffel.
- Mehrere Schemata je Mandant sind möglich (z. B. Lohnarbeit mit beigestelltem Material); eines ist Vorgabe für neue
  Kalkulationen.
- Der Rechenkern ist eine reine Funktion `Berechne(Mengengerüst, Schema, Sätze) → Ergebnis` in `Domain/`
  (persistenzfrei, T6); das Schema kommt als Werttyp hinein. Paket 1 baut diese Funktion bereits gegen das
  Standardschema als Konstante, Paket 2 legt es in die Datenbank.

## 5 Versionierung und Schnappschuss

Beim Sichern einer Version rechnet der **Server** und schreibt das Ergebnis als jsonb an die Version:

| Teil | Inhalt |
|---|---|
| Kopf | Regelwerk des Rechenkerns und des Detailrechners, Schema (Kennung, Version), Zeitpunkt, Benutzer, Stichtag der Stammwerte |
| je Staffelzeile | Mengengerüst (m, n, L, nF), alle Schemazeilen mit exaktem und angezeigtem Betrag, Basis, Satz und Rechenweg; Kosten je Knoten und Arbeitsgang; Preis je Preiseinheit, Positionswert, Rundungsdifferenz; separat ausgewiesene Einmalkosten |
| Stände | übernommene Sätze je Arbeitsgang, Energiepreise mit „gültig ab“, Materialpreise mit Herkunft, Schnittwertstand der Details (besteht) |

Regeln:

1. Anzeige (KA03), Liste, Vertrag `IKalkulationAuskunft` und später das Angebot lesen **nur den Schnappschuss**.
2. In KA02 rechnet die Oberfläche weiter live über `/berechnen` (ohne zu sichern); maßgeblich ist, was der Server
   beim Sichern schreibt.
3. „Neu rechnen“ in einer Version „in Arbeit“ zieht auf Wunsch aktuelle Stammwerte und zeigt die Differenz je
   Staffel, bevor sie übernommen wird (B7). Freigegebene Versionen bieten nur „Neue Version“.
4. Ändert sich das Regelwerk, bleiben alte Schnappschüsse unverändert und zeigen „gerechnet mit Regelwerk 1“.
5. Eigenschaft für Tests: Schnappschuss neu berechnet aus den gespeicherten Eingaben mit demselben Regelwerk ist
   bitgleich (Determinismus).
6. Feldrechte wirken auch im Schnappschuss, weil der Feldfilter Feldnamen in jeder Tiefe entfernt; die Feldnamen des
   Schnappschusses stehen deshalb in den Feldlisten des Manifests (Test wie `PaketBDatenbankTests`).
7. Das Änderungsprotokoll hält alt/neu der Eingaben; der Schnappschuss ist `[OhneWert]` (nur „geändert“), wie das
   Detail.

## 6 Abhängigkeiten

### 6.1 Verträge und Module

| Partner | Richtung | Inhalt | Wann |
|---|---|---|---|
| `ressourcen` | Kalkulation nutzt | `IArbeitsplatzAuskunft`: `ArbeitsplatzInfo` zusätzlich mit `MaschinensatzEuro`, `LohnsatzEuro` (beide `[Feldrecht]` `ressourcen.saetze.sehen`) und „Energie getrennt“; `IEnergieAuskunft` (erster Nutzer); `IBetriebsmittelAuskunft` für Einmalkosten mit Betriebsmittel | Paket 1 |
| `material` | Kalkulation nutzt (neu in `Nutzt`) | `IArtikelAuskunft` (Artikel, Index, Umrechnung), `IWerkstoffAuskunft` (Dichte, Zerspanungsgruppe als Vorschlag im Detail); Masse aus Maß und Dichte über eine Auskunft des Moduls statt eigener Formel | Paket 3 |
| `material` | Kalkulation abonniert | Ereignis `material.artikelindex.freigegeben`: Versionen „in Arbeit“ und freigegebene Versionen mit älterem Index bekommen das Kennzeichen „neuer Index verfügbar“ (Vorstufe zu F6; später `IIndexverwendung`) | Paket 3 |
| `partner` | Kalkulation nutzt | `IKundenAuskunft`: Kunde am Kopf, Lieferant am Fremdarbeitsgang; bis dahin Text | mit `partner` |
| `preise` | Kalkulation nutzt (gebaut) | `IEinsatzpreisAuskunft`: Preis des Einsatzmaterials (eigene Preisart für Material in der Bearbeitung, getrennt vom Verkaufspreis des Halbzeugs, auch kundenbezogen) mit Herkunft und Rechenweg; bis dahin Eingabe von Hand mit Herkunft „manuell“ | mit `preise` |
| `angebot` | nutzt Kalkulation | neuer Vertrag `TwErp.Kalkulation.Contracts`: `IKalkulationAuskunft` (freigegebene Version: Nummer/Version, Artikelbezug, Kunde, Preiseinheit, je Staffel Preis und Positionswert, separat ausgewiesene Einmalkosten, gültig bis; Kosten und Preisgrenze unter `[Feldrecht]`), Ereignis `kalkulation.kalkulation.freigegeben` | Paket 3 |
| `technik` | nutzt Kalkulation | Arbeitsplan aus einer freigegebenen Version: Knoten → Stückliste, Arbeitsgänge mit Reihenfolge, Arbeitsplatz, tr/te, Fremdarbeitsgang mit Lieferzeit; deshalb stehen Fremdleistungen in der Arbeitsgangfolge | mit `technik` |
| `dms` | Kalkulation speichert Verweise | Anfrageunterlagen am Objektbezug der Kalkulation; die Zeichnung hängt am Artikelindex (F2, F3). Bis `dms` keine Dateien | mit `dms` |
| `vorgang` | Kalkulation meldet Typen an | `kalkulation.rueckfrage_zeichnung`, `kalkulation.machbarkeit`, `kalkulation.fremdleistung_anfragen` (Antwort: Preis, Mindestpreis, Lieferzeit – wird per Knopf in den Fremdarbeitsgang übernommen), `kalkulation.index_neu_bewerten`; Bezug Kalkulation/Version, Artikel + Index | mit `vorgang` |

Schichtregel: `kalkulation` (Vorgaben) referenziert nur Stammdaten; `angebot` und `technik` kennen den Vertrag der
Kalkulation, nicht umgekehrt. Alle fremden Verträge werden optional aufgelöst (T4): ohne `material` bleibt die
Materialposition Freitext, ohne `ressourcen` werden Sätze eingegeben.

### 6.2 Manifest, Rechte, Feldrechte

Nummernkreise: unverändert `kalkulation.kalkulation`; die Version ist eine laufende Nummer je Kalkulation und
braucht keinen Kreis. Schemata und Fremdleistungsarten tragen vom Anwender vergebene Kennungen.

Transaktionscodes: `KA01`/`KA02`/`KA03` bleiben (Version wählbar, „Neue Version“ und „Freigeben“ als Aktionen),
`KA11` Schnittwerte (um Fräsen erweitert); neu `KS01`/`KS02`/`KS03` Kalkulationsschema, `KA12`
Fremdleistungsarten. Kacheln: keine neue Kachel, wenn das Launchpad dadurch scrollt (B13); Aufruf über T-Code und
Link aus KA02.

| Recht | Zweck | Rollenvorschlag |
|---|---|---|
| `kalkulation.kalkulation.freigeben` | Version freigeben, verwerfen | Kalkulator, Administrator |
| `kalkulation.schema.sehen` / `.aendern` | Schema anzeigen / pflegen und aktivieren | sehen: Kalkulator, Nur lesen; ändern: Administrator, Kalkulator |
| `kalkulation.fremdleistungsart.sehen` / `.aendern` | Vorschlagswerte | Kalkulator; sehen auch Arbeitsvorbereitung |
| `kalkulation.details.sehen` (Feld, besteht) | Sätze, Zuschläge, Schemazeilen, Kosten; erweitert um die neuen Satz-, Energie-, Material- und Fremdpreisfelder sowie die Kostenfelder des Schnappschusses | Kalkulator, Administrator |
| `kalkulation.preisgrenze.sehen` (Feld, neu) | Selbstkosten und Marge je Staffel als Preisuntergrenze, ohne Rechenweg | Frage 6 |

Ohne Feldrecht bleiben sichtbar: Kopf, Artikel und Index, Zeiten, Fertigungsfolge, Preis je Preiseinheit und
Positionswert je Staffel, separat ausgewiesene Einmalkosten (als Angebotswert), Lieferzeit der Fremdarbeitsgänge.
Sätze aus `ressourcen` behalten ihr Feldrecht `ressourcen.saetze.sehen` über die Vertragsgrenze. Schreiben und
Rechnen mit freien Eingaben setzen `details.sehen` voraus; für Benutzer ohne Feldrecht rechnet der Server nur aus den
gespeicherten Werten und nur im Bereich der gesicherten Mengen ([Benutzerverwaltung 3.2](benutzerverwaltung.md)).

### 6.3 Abgrenzung

- **Zuschnitte und Halbzeugverkauf:** erfasst und bepreist der Vertrieb als Position im Angebot über `preise`
  (Preislisten, Kundenpreise, Mengenregeln). Die Kalkulation liefert dafür nichts und kennt keine Verkaufspreislisten;
  sie fragt `preise` nur nach dem Preis ihres Einsatzmaterials.
- **Mindermengenzuschlag und Mindestauftragswert im Verkauf:** Regel in `preise`/`angebot`. In der Kalkulation gibt
  es Mindestpreise nur bei Fremdleistungen (Einkaufsseite).
- **Einkaufskonditionen:** `einkauf`; `fremdleistungsart` bleibt Vorschlag der Vorkalkulation.
- **Arbeitsplan:** `technik` übernimmt aus der freigegebenen Version; die Kalkulation führt keinen Stammarbeitsplan.

## 7 Migrationsweg

Bestehende Installationen (Stand v2026.12.x) werden je Paket mit einer EF-Migration und, wo gerechnet werden muss,
mit einer einmaligen Startaufgabe im Systemkontext je Mandant überführt. Nichts wird still neu bewertet.

| Schritt | Paket | Vorher → Nachher |
|---|---|---|
| M1 | 1 | `arbeitsgang.stundensatz_euro` → `maschinensatz_euro` (ganzer Betrag), Lohnsatz 0, Bedienanteil 1, Energie 0, Herkunft „Altbestand (Satz ungeteilt)“; rechnerisch gleich. Der Abgleich mit dem Stamm bietet die Aufteilung per Knopf an. |
| M2 | 1 | `fremdleistung` (Betrag je Stück) → Fremdarbeitsgang, Basis „je Stück“, Mindestpreis und Transport 0, Nummer hinter dem letzten Arbeitsgang; Tabelle `fremdleistung` entfällt. |
| M3 | 1 | Sondereinzelkosten je Los → Einmalkosten „Sonstiges“, Verrechnung „umlegen“, Kennzeichen „je Los“ (Altbedeutung bleibt, solange ein Los je Staffel gilt). Preiseinheit 1, Mehrmenge 0. |
| M4 | 1 | Startaufgabe schreibt für jede vorhandene Kalkulation einen Schnappschuss mit **Regelwerk 1** (alter Rechenkern bleibt dafür eingefroren im Code, bis kein unterstützter Stand ihn mehr braucht). Öffnen in KA02 zeigt „gerechnet mit Regelwerk 1“ und bietet „Neu rechnen“ mit Differenz. |
| M5 | 2 | je Mandant Schema `STANDARD` v1; `zuschlaege` (jsonb) → Satzübersteuerungen je Zeile (MGK → 20, Fremdleistung → 70, VwGK → 90, VtGK → 100, Gewinn → 120, Skonto → 130). |
| M6 | 3 | Kopf → Kopf + Version 1 im Status „in Arbeit“ mit Änderungsgrund „Übernahme Altbestand“; `losgroesse` → eine Staffelzeile (Hauptmenge); Bezeichnung → Wurzelknoten (Fertigungsteil); `material` (jsonb) → eine Materialposition Freitext mit Betrag je Stück; Arbeitsgänge hängen am Wurzelknoten. Zeichnungsnummer und Index bleiben leer und werden erst beim Freigeben verlangt. |
| M7 | 5 | Detail-jsonb ohne Technologie gilt als Drehen (kein Datenumbau); neue Zerspanungsgruppen und Fräs-Richtwerte kommen über „Richtwerte übernehmen“ (KA11), nicht still. |

Demodaten (nur Mandant 900, T17) werden je Paket neu aufgebaut: Konsole (Blech, Schweißen, Fremdbeschichtung),
Welle (Drehen mit Detail), neu Distanzbuchse (Preiseinheit, Fremdleistung nach kg), eine Schweißbaugruppe mit zwei
Unterteilen und einem Kaufteil, ein Frästeil aus Aluminium und eines aus Kunststoff. Rückweg bei Fehlern ist die
Sicherung des Betriebswerkzeugs, keine Rückmigration. Migrationstest nach dem Muster
`RessourcenUmzugDatenbankTests`: Stand v2026.12.5 aufbauen, migrieren, Verkaufspreise aller Kalkulationen vor und
nach vergleichen.

## 8 Pakete

Reihenfolge 1 → 2 → 3 → 4 → 5. Paket 5 (5a Grundlage, 5b Fräsen) hängt nur an Paket 1 und ist vorgezogen (22.12.2026). Jedes Paket: alle Prüfstufen grün, Doku im selben Commit (ARCHITEKTUR, ENTWICKLUNG,
TESTSTRATEGIE, BACKLOG), danach Bedienung als `demo.kalkulator` mit einer realistischen Aufgabe (B3).

### Paket 1 – Rechenkern (Backlog 3)

Inhalt: Rechenkern als Funktion über Mengengerüst und Schema-Werttyp (Standardschema als Konstante), Regelwerk 2;
Rundungsregeln R1–R7, Preiseinheit; getrennte Sätze, Bedienanteil, Energie mit Schalter am Arbeitsplatz
(Vertragserweiterung `ressourcen`); Arbeitsgangart Fremd mit Basis, Mindestpreis, Transport; Einmalkosten mit
Verrechnungsart; Verbrauchsmaterial; Mehrmenge; Fertiggewicht und Oberfläche am Teil; Migration M1–M4; KA01/KA02
angepasst (Spalten Rüsten/Laufen, Fremdarbeitsgang in der Folge, Einmalkosten-Karte, Umschalter „genau“).

Abnahme: (1) Referenz Distanzbuchse stimmt in jeder Zeile und in der Staffel 100/500/1.000/5.000; (2) Referenz
Konsole neu festgelegt; (3) Mindestpreis greift bis zur Grenzmenge und nicht darüber; (4) Altbestand zeigt nach der
Migration denselben Verkaufspreis wie vorher; (5) ohne `details.sehen` fehlen alle Satz- und Kostenfelder; (6)
Arbeitsplatz ohne Schalter rechnet ohne Energiezeile.

Testideen – Referenz: Distanzbuchse, Konsole, Welle; Fremdleistung nach kg, m², pauschal je mit und ohne
Mindestpreis; Bedienanteil 0 / 0,5 / 1; zwei Lose in einer Staffelmenge. FsCheck:

- Preis je Stück fällt nicht mit steigender Menge (bei gleichem Los = Menge).
- Zerlegung: Summe der Kostenarten aller Knoten = Herstellkosten; `VK = Herstellkosten × Π Faktoren` des Standardschemas.
- Skalierung: alle Preise und Sätze × k ⇒ Ergebnis × k; Preiseinheit ändert `VK(m)` nicht.
- `|Positionswert − VK(m)| ≤ 0,005 × m / PE + 0,005` und Preis je PE hat höchstens zwei Nachkommastellen.
- Fremdleistung: `KF ≥ Mindestpreis + Transport`, monoton in der Menge, stetig an der Grenzmenge.
- Bedienanteil 1, Energie 0, `LR = LS`, Summe der Sätze = alter Gesamtsatz ⇒ Fertigungskosten wie Regelwerk 1 (ungerundet).
- Einmalkosten separat ändern den Stückpreis nicht; umgelegt auf `N ≥ m` nie mehr als der Betrag.
- Mehrmenge 0 ⇒ `nF = n`; Kosten monoton in Ausschuss und Einstellteilen.

Mutationstests über der Bruchschwelle (Q5).

**Stand 21.12.2026: umgesetzt.** Abweichungen und Festlegungen bei der Umsetzung:

- Einmalkosten tragen nur einen Betrag (keine Zeit × Satz); der Zuschlag auf separat ausgewiesene Einmalkosten ist
  ein eigener Satz (neu 10 %, migrierte Kalkulationen 0 %, damit der Altbestand gleich bleibt).
- Verbrauchsmaterial steht als eigene Zeile 42 im Standardschema (bisher im Laufsatz verborgen).
- Der Schnappschuss Regelwerk 1 (M4) entsteht in einer Startaufgabe (Schalter `Kalkulation:AltbestandBeimStart`);
  fehlt er noch, rechnet das Lesen mit dem eingefrorenen Regelwerk 1 nach. Jedes Sichern rechnet mit Regelwerk 2.
- Energie-Stichtag ist bis zu den Versionen (Paket 3) das Anlagedatum der Kalkulation.
- Migrierte Fremdleistungen bekommen die nächste freie Zehnernummer hinter dem letzten Arbeitsgang.
- Bedienanteil, Rüstlohn, Energie und Transport stehen in einer Zusatzzeile unter dem Arbeitsgang (Tabellenbreite
  bei 1707 px); die Listenspalte „VK je Stk“ heißt „Preis“ mit eigener Spalte „PE Stk“ und Positionswert.
- Die Staffelwerte in 3.7 waren von Hand gerechnet und sind berichtigt (der Rechenkern ist die Referenz, die Tests
  halten jede Zeile fest).

### Paket 2 – Schema als Daten und Schnappschuss (Backlog 4)

Inhalt: Tabellen `schema`, `schemazeile`; KS01–KS03 mit Prüfungen und Proberechnung an einer Beispielkalkulation;
Standardschema je Mandant (M5); Satzübersteuerung je Zeile mit Herkunft; Schnappschuss beim Sichern, KA03 und Liste
lesen ihn; „Neu rechnen“ und „Auf aktuelles Schema umstellen“ mit Differenzanzeige; Rechte `schema.*`.

Abnahme: (1) ein zweites Schema mit Fertigungsgemeinkosten auf Lohn und Provision im Hundert rechnet die
Handreferenz; (2) ungültige Schemata (Vorwärtsbezug, fehlende oder doppelte Kostenart, fehlende Rolle) werden mit
Meldung am Feld abgelehnt; (3) Schemaänderung ändert keine gesicherte Kalkulation; (4) Stammsatzänderung ändert
keinen Schnappschuss; (5) Feldfilter wirkt im Schnappschuss.

Testideen – Referenz: Standardschema = Ergebnis aus Paket 1 (bitgleich); zweites Schema von Hand. FsCheck:
zufällige gültige Schemata (Generator baut nur Rückwärtsbezüge) rechnen ohne Ausnahme und deterministisch; Summe
aller Kostenart-Zeilen = Summe des Mengengerüsts; Zuschlag mit Satz 0 ändert nichts; Reihenfolge unabhängiger Zeilen
ist ohne Einfluss; Schnappschuss ↔ Neuberechnung bitgleich; Serialisierung des Schnappschusses verlustfrei.
Datenbank: Mandantentrennung der Schemata, Migrationstest M5.

**Stand 21.12.2026: umgesetzt (nicht committet).** Abweichungen und Festlegungen bei der Umsetzung:

- Zeilenart `Festbetrag` (je Stück, je Los, je Staffelmenge) kam dazu, z. B. Verpackung; Unterteile folgen mit
  Paket 4. Rüsten und Laufen gibt es als Gesamtkostenart und geteilt in Maschine, Lohn, Energie (für Gemeinkosten
  auf Lohn); STANDARD nutzt die Gesamtkostenarten und rechnet so bitgleich wie Paket 1.
- Die Kalkulation speichert Schema (Kennung + Version) und nur die übersteuerten Sätze; die Herkunft je Zeile
  ergibt sich daraus. M5 überträgt nur Zuschläge, die von den Vorgaben abweichen; die Down-Migration stellt die
  Zuschläge aus Vorgaben und Übersteuerungen wieder her.
- Entwürfe werden beim Sichern nur formal geprüft, fachlich beim Aktivieren (400 mit Meldung am Feld); die Probe
  zeigt alle Meldungen schon während der Eingabe. Aktive und abgelöste Versionen sind unveränderlich, Änderungen
  über „Neue Version“ (höchstens ein Entwurf je Kennung). „Gültig ab“ ist Information, keine Stichtagsrechnung.
- Rollen Materialkosten und Selbstkosten sind optional (Kennzahlen fallen dann auf Kostenart Material bzw. HK
  zurück); Herstellkosten und Verkaufspreis sind Pflicht. Zusätzlich geprüft: jede Zeile fließt genau einmal in den
  Verkaufspreis (sonst „fällt unter den Tisch“ bzw. „doppelt gezählt“), Summen nur als Zuschlagsbasis sind erlaubt.
- Der Schnappschuss Regelwerk 2 enthält das vollständige Ergebnis; KA02 zeigt bei abgelöster Version „Auf …
  umstellen“, danach den neu gerechneten Preis neben dem gesicherten mit Differenz. Ein eigener Knopf „Neu
  rechnen“ entfällt: Sichern rechnet neu.
- Nicht eigens getestet: Abnahme (4) „Stammsatzänderung ändert keinen Schnappschuss“ (gleicher Mechanismus wie (3))
  und die FsCheck-Idee „Reihenfolge unabhängiger Zeilen ohne Einfluss“.

### Paket 3 – Kopf, Versionen, Staffeln, Artikel und Index (Backlog 5, Teil 1; Backlog 8 soweit nötig)

Inhalt: Kopf/Version/Staffel/Knoten (zunächst nur Wurzel)/Materialposition, Migration M6; Statusfolge, Freigabe,
„Neue Version“ mit Änderungsgrund, Versionsvergleich (Staffelpreise zweier Versionen nebeneinander); Artikel und
Index aus `material` mit Vorschlag und Prüfung; strukturierte Materialposition mit Masse aus Maß und Dichte;
Kennzeichen „neuer Index verfügbar“ aus dem Ereignis; Vertrag `TwErp.Kalkulation.Contracts` mit
`IKalkulationAuskunft` und Ereignis `kalkulation.kalkulation.freigegeben`; Liste mit Kunde, Anfrage, Status, Datum
(Befund „Aus der Nutzung“); Feldrecht `preisgrenze.sehen` nach Frage 6.

Abnahme: (1) freigegebene Version ist über API und Oberfläche unveränderlich (409 bzw. schreibgeschützt); (2) neue
Version übernimmt alle Eingaben, alte bleibt mit ihrem Schnappschuss lesbar; (3) gesperrter Index ist nicht wählbar,
älterer freigegebener schon; (4) Indexfreigabe am Artikel setzt das Kennzeichen an offenen Versionen; (5) die
Auskunft liefert nur freigegebene Versionen und filtert Kostenfelder; (6) Staffel am Kopf ersetzt die Losgröße,
Altbestand rechnet gleich.

Testideen – FsCheck: Statusautomat (nur erlaubte Übergänge, höchstens eine freigegebene Version je Kalkulation,
freigegeben ⇒ Eingaben unverändert über beliebige Folgen von Kommandos); Staffel ist sortiert, ohne Dubletten und je
Menge gleich der Einzelrechnung; Kopie einer Version rechnet bitgleich. Datenbank: Migration M6, Ereigniszustellung
mit Eingangsbuch (doppelt zugestellt = einmal gewirkt), Löschschutz verwendeter Arbeitsplätze über alle Versionen.
Architektur: Manifest `Nutzt = [ressourcen, material]`, Ereignis im Vertrag.

**Stand 22.12.2026: umgesetzt.** Abweichungen und Festlegungen bei der Umsetzung:

- **Eine Zeile je Version** in der Tabelle `kalkulation` (Nummer + `versionsnummer`) statt getrennter Tabellen für Kopf und Version: Der Kopf
  hätte nur die Nummer getragen, und der Altbestand bleibt so ohne Umzug lesbar. `knoten` kommt mit Paket 4; die Staffel steht als Mengenliste an
  der Version, ihre Preise im Schnappschuss. Ein abweichendes Fertigungslos je Staffelzeile fehlt noch.
- **Material je Stück bleibt** als pauschaler Betrag neben den Positionen; M6 wandelt ihn nicht um. Altbestand wird Version 1 in Arbeit, „ohne Artikel“.
- **Freigeben** verlangt Artikel und Index (nicht nur Zeichnungsnummer und Index) und einen Stand mit Staffel nach Regelwerk 2. Ein Index in Arbeit genügt, weil ein
  Vorartikel noch keinen freigegebenen hat; gesperrt ist er nicht freigebbar.
- **„Neuer Index“** wird beim Lesen gegen den Artikel geprüft statt über das Ereignis gekennzeichnet: so kann der Hinweis nie veralten.
- **Richtpreise** (KA13, `materialrichtpreis`) liegen in der Kalkulation, nicht in MW02: Der Werkstoffstamm führt keine Preise, das Feldrecht auf Kosten gilt hier schon,
  und mit `preise` entfällt eine Tabelle an einer Stelle. Seit Welle 8 führt `preise` (VK16); KA13 zeigt nur noch die Altwerte.
- **Zeit je Zuschnitt** bezieht sich auf den ersten Zuschnitt der Materialliste.
- `kalkulation.preisgrenze.sehen` zeigt Selbstkosten je Preiseinheit in der Staffel; Vorgabe Kalkulator und AV (sehen die Kosten ohnehin), nicht Vertrieb.

### Paket 4 – Baugruppenbaum und Kostenbausteine (Backlog 5, Teil 2; Backlog 3 Pulverbeschichtung)

Inhalt: mehrstufiger Baum mit Baugruppe, Fertigungsteil, Kaufteil; Mengen je Elternteil; Hochrollen der
Herstellkosten; Baumansicht in KA02 mit Tastaturbedienung; Knoten aus vorhandener Kalkulation als Kopie einhängen
(Stand von damals); Erweiterungspunkt `IKostenbaustein`, Baustein Pulverbeschichtung; `KA12` Fremdleistungsarten mit
Übernahme in den Fremdarbeitsgang (KA12 vorgezogen, umgesetzt am 23.12.2026).

Abnahme: (1) Referenz Schweißbaugruppe (zwei Unterteile, ein Kaufteil, Fremdverzinken nach Gewicht der Baugruppe)
stimmt von Hand; (2) Baugruppe mit einem Unterteil der Menge 1 kostet so viel wie das Unterteil als flache
Kalkulation plus eigene Arbeitsgänge; (3) Pulverbaustein rechnet das Beispiel aus 3.8; (4) Tiefe und Knotenzahl
begrenzt, Ring ausgeschlossen.

Testideen – FsCheck: Herstellkosten der Wurzel = Summe der mit ihren Mengen gewichteten Knotenkosten; Verdoppeln der
Menge je Elternteil verdoppelt den variablen Anteil des Teilbaums; flacher Baum = Ergebnis aus Paket 3; Umhängen
gleichwertiger Knoten ändert die Summe nicht; Pulvermenge linear in Fläche und Schichtdicke, umgekehrt proportional
zum Wirkungsgrad.

**Stand 23.12.2026: umgesetzt.** Abweichungen und Festlegungen bei der Umsetzung:

- **Ein Teil ist eine eigene Kalkulation.** Statt der Tabelle `knoten` hält `unterteil` je Baugruppe den übernommenen Stand (Eingaben und Schema) eines Teils mit
  Nummer, Version und Menge. Tiefere Ebenen stecken im übernommenen Stand. Geändert wird ein Teil nur in seiner Kalkulation.
- **Zuschläge:** Teile gehen mit ihren Herstellkosten ein (Zeile „Unterteile (Herstellkosten)“ vor den Herstellkosten der Baugruppe, in jedem Schema). Material- und
  Fremdleistungszuschlag rechnet das Teil, Verwaltung, Vertrieb, Gewinn und Skonto nur die oberste Baugruppe. Kaufteile sind Materialpositionen.
- **Mengen:** Bedarf = Fertigungsmenge der Baugruppe einschließlich Mehrmenge × Menge; darauf kommt die Mehrmenge des Teils. Gerüstet wird je Los einmal je Teil.
- **Stand:** Ein neuer Stand des Teils wird gemeldet und auf Knopfdruck übernommen. Freigeben verlangt freigegebene, unveränderte Teile.
- **Teile mit freigeben:** „Freigeben“ an der Baugruppe nennt vorher alle Teile, die noch in Arbeit sind, und gibt sie mit frei: von unten nach oben, ganz oder gar nicht. Es gelten
  dieselben Regeln und Rechte wie bei der Freigabe jedes einzelnen Teils. Weicht der Stand inzwischen von der Vorschau ab, passiert nichts.
- **Grenzen:** 8 Ebenen, 200 Teile im Baum, Menge 1 bis 10 000; Kreise schließen Auswahl, Rechenkern und Sichern aus.
- **Kostenbausteine** liefern tr, te und Verbrauch eines Arbeitsgangs. Arbeitsgangfolgen (KA14) bleiben, wie sie sind.

### Paket 5a – Grundlage je Technologie und Drehen (umgesetzt 22.12.2026)

Inhalt und Abnahme nach [Detailkalkulation je Technologie](detailkalkulation-technologien.md), Abschnitte 2, 4 und 5:
Technologie an Gruppe und Arbeitsplatz, Baustein `IDetailtechnologie`, Kopf als benannte Werte, Technologiewahl ohne
Arbeitsplatz, getrennte Maschinen- und Personenzeit, Tabelle `richtwert`. Drehen rechnet zeichengleich weiter.

### Paket 5b – Detailkalkulation Fräsen (Backlog 6)

Inhalt: Baustein `fraesen` mit Rohteil L × B × H, Elementtypen und Formeln nach 3.9, Fräs-Richtwerte und
Kunststoffgruppen (KA11, Material-Vertrag), Leistungsprüfung, Skizzen je Element, Bausteinbibliothek (Bohrbild,
Gewindebohrungen, Entgraten), Demoteile. Offene Punkte der Dreh-Nacharbeit (Kurzbausteine, Kalibrierfaktor je
Werkstoffgruppe) werden mitgenommen, weil sie denselben Code berühren.

Abnahme: (1) je Elementtyp ein von Hand gerechneter Referenzwert mit Rechenweg im Test; (2) Demo-Frästeil Aluminium
und Kunststoff ergeben plausible te gegen eine Handrechnung; (3) n max und Antriebsleistung begrenzen mit Meldung;
(4) Richtwerte sind als solche gekennzeichnet und übersteuerbar (B6); (5) bestehende Dreh-Details rechnen
unverändert (Regelwerk des Detailrechners steigt nur bei geänderter Formel).

Testideen – FsCheck (wie `DetailkalkulationEigenschaftsTests`): th monoton steigend in Weg, Tiefe und Volumen,
fallend in vc, fz, ae, ap; Tasche: `th ≥ Volumen / Q`; Schnittzahl = ⌈Tiefe / ap⌉; Anzahl k ⇒ k-fache Hauptzeit;
Drehzahlbegrenzung verlängert nie verkürzt; keine negative oder unendliche Zeit bei gültigen Eingaben.

## 9 Risiken

| Risiko | Gegenmaßnahme |
|---|---|
| Schema-Konfiguration wird zu frei und erzeugt falsche Preise (vergessene Kostenart, doppelte Basis). | Baukasten statt Formeln, harte Prüfungen beim Aktivieren, Proberechnung in KS02, Standardschema als geprüfte Vorlage. |
| Doppelzählung der Energie (Maschinensatz enthält sie schon). | Schalter am Arbeitsplatz, Vorgabe aus; Hinweis in CR02 und in der Kalkulation, wenn Energiebedarf gepflegt, der Schalter aber aus ist. |
| Rundungsumstellung ändert bekannte Preise. | Schnappschuss mit Regelwerk 1 für den Altbestand, Differenzanzeige vor dem Neurechnen, Referenzen bewusst neu festgelegt. |
| Großes Datenmodell auf einmal (Version, Knoten, Staffel) bricht Oberfläche und Tests. | Pakete 3 und 4 getrennt: erst Wurzelknoten, dann Baum; Migrationstest gegen den alten Stand. |
| Schnappschuss wächst (Staffeln × Knoten × Zeilen), Detail-jsonb wird je Version kopiert. | Grenzen (z. B. 10 Staffelzeilen, 200 Knoten), Schnappschuss ohne Detailrechenweg (wird bei Bedarf aus dem Detail gerechnet), Größe im Datenbanktest messen. |
| Feldrechte: neue Kostenfelder im Schnappschuss rutschen durch. | Feldnamen zentral im Manifest, generischer Test über alle GET als Vertrieb; Vertragsfelder mit `[Feldrecht]` (Architekturtest besteht). |
| Vertragserweiterung `ArbeitsplatzInfo` trifft alle Nutzer. | Neue Felder mit Vorgabewerten, `StundensatzEuro` bleibt als Summe erhalten. |
| Artikel fehlt in der Anfragephase, F5 verlangt Artikel und Index. | Entscheidung in Frage 5; in jedem Fall sind Zeichnungsnummer und Index Pflicht. |
| Fräs-Richtwerte wirken genauer, als sie sind. | Kennzeichnung als Richtwert, Kalibrierfaktor je Arbeitsplatz (später aus Ist-Zeiten), Plausibilitätsmeldungen. |
| Fräsen im Modul `kalkulation` statt im Technologie-Baustein. | Bewusste Zwischenstufe (Annahme A4); Elemente bleiben Plug-ins ohne Zugriff auf Persistenz, die Auslagerung ist ein Verschieben. |

## 10 Annahmen (ohne Rückfrage, zur Übernahme ins Backlog)

- **A1 Energie:** getrennt nur mit Schalter am Arbeitsplatz; Stichtag = Anlagedatum der Version.
- **A2 Kunde und Lieferant:** bis `partner` als Text, danach Partnernummer mit Übernahme per Knopf.
- **A3 Staffel:** Staffelmenge = ein Fertigungslos, abweichendes Los je Staffelzeile möglich; höchstens 10 Zeilen.
- **A4 Fräsen:** im Modul `kalkulation`; 3-Achs-Bearbeitung mit Aufspannungen und angestellten Seiten, keine
  Simultanbearbeitung.
- **A5 Nummer:** eine Kalkulationsnummer je Teil und Anfrage, Versionen darunter; Anzeige „Nummer/Version“.
- **A6 Mindestpreis Fremdleistung:** je Los und je Fremdarbeitsgang.
- **A7 Altbestand:** alter Rechenkern bleibt nur zum Erzeugen der Schnappschüsse (M4) im Code.

## 11 Fragen an den Nutzer (entschieden)

**Frage 1 – Wie frei soll das Kalkulationsschema sein?**
(a) Baukasten aus festen Zeilenarten (Kostenart, Zuschlag vom/im Hundert, Festbetrag, Summe, Einmalkosten separat)
mit frei wählbaren Zeilen, Basen und Sätzen. (b) Zusätzlich freie Formeln je Zeile. (c) Nur Sätze und Bezeichnungen
des festen Schemas änderbar.
*Empfehlung: (a).* Deckt die üblichen Zuschlagsschemata ab, bleibt prüfbar (keine vergessene Kostenart, kein Zyklus)
und jede Zeile behält ihren Rechenweg. Formeln sind schwer zu testen und zu erklären; (c) wäre keine Lösung für
Backlog 4. **Entschieden 21.12.2026: Empfehlung (a).**

**Frage 2 – Wie werden Einmalkosten vorgegeben?**
(a) Je Position wählbar; Vorgabe Vorrichtung und Werkzeug „separat ausweisen“, Programmierung und Erstmuster
„umlegen auf die Staffelmenge“; Amortisationsmenge als dritte Möglichkeit. (b) Immer umlegen. (c) Immer separat.
*Empfehlung: (a).* Werkzeuge und Vorrichtungen werden in der Lohnfertigung meist getrennt angeboten (oft
Kundeneigentum), Programmieraufwand verschwindet dagegen besser im Stückpreis; die Vorgabe spart Klicks, die Wahl
bleibt beim Kalkulator. **Entschieden 21.12.2026: Empfehlung (a).**

**Frage 3 – Wie rechnen Baugruppen?**
(a) Ein Baum in einer Kalkulation; Unterteile gehen mit Herstellkosten in die Baugruppe ein, Verwaltungs- und
Vertriebsgemeinkosten, Gewinn und Skonto nur einmal an der Wurzel; vorhandene Kalkulationen lassen sich als Kopie
einhängen. (b) Jedes Unterteil ist eine eigene Kalkulation mit vollem Schema, die Baugruppe verweist darauf.
*Empfehlung: (a).* Kein Zuschlag auf Zuschlag, eine Staffel wirkt auf den ganzen Baum, eine Version hält alles
zusammen fest. (b) führt zu Gewinn auf Gewinn und zu Versionsketten über mehrere Kalkulationen. **Entschieden 21.12.2026: Empfehlung (a).**

**Frage 4 – Wer gibt frei, und was heißt „freigegeben“?**
(a) Freigabe mit eigenem Recht (Vorgabe Kalkulator), ohne zweite Person; freigegeben ist unveränderlich, jede
Änderung ist eine neue Version mit Grund. (b) Wie (a), zusätzlich zweite Person ab einem Auftragswert. (c) Keine
Freigabe, jede Sicherung zählt.
*Empfehlung: (a).* Unveränderliche Stände sind die Voraussetzung für Angebot und Nachkalkulation; ein
Vier-Augen-Zwang bremst kleine Betriebe und lässt sich später als Vorgangstyp mit Schwelle ergänzen. **Entschieden 21.12.2026: Empfehlung (a).**

**Frage 5 – Muss für jede Kalkulation schon ein Artikel im Stamm stehen (Leitplanke F5)?**
(a) Zeichnungsnummer und Index sind ab der ersten Sicherung Pflicht; der Artikel ist freiwillig und wird erst bei der
Übernahme in den Auftrag verlangt (dort mit den Angaben der Kalkulation vorbelegt). (b) Artikel und Index sind
schon zum Freigeben Pflicht. (c) Artikel ist von Anfang an Pflicht.
*Empfehlung: (a).* Viele Anfragen werden nie zum Auftrag; (b) und (c) füllen den Artikelstamm mit Teilen, die es nie
geben wird. Der Index ist trotzdem immer festgehalten. Das ist eine bewusste Auslegung von F5 für die Anfragephase
und braucht deshalb die Zustimmung. **Entschieden 21.12.2026: Empfehlung (a).** **Am selben Tag geändert:**
Zeichnungsteile erhalten schon ab der Anfrage einen Vorartikel mit endgültiger Nummer; vollständig angelegt wird er
erst zum Auftrag ([Konzept Anfragebearbeitung](anfragebearbeitung.md)).

**Frage 6 – Was sieht der Vertrieb von einer Kalkulation?**
(a) Preis je Preiseinheit und Positionswert je Staffel, separat ausgewiesene Einmalkosten, Zeiten und
Fertigungsfolge; zusätzlich mit eigenem Feldrecht `kalkulation.preisgrenze.sehen` die Selbstkosten und Marge je
Staffel als Verhandlungsgrenze – Vorgabe: nicht in der Rolle Vertrieb, einzeln zuteilbar. (b) Nur Preise, keine
Preisgrenze im System. (c) Vertrieb sieht das ganze Schema.
*Empfehlung: (a).* Wer verhandelt, braucht die Untergrenze, aber nicht Sätze und Zuschläge; das eigene Feldrecht
lässt den Betrieb entscheiden, wem er sie zeigt, ohne die Kalkulationsbasis offenzulegen (T12). **Entschieden 21.12.2026: Empfehlung (a).**

## Quellen

Normen und Regelwerke (keine Anbieterseiten, S10): VDI 3258 Blatt 1 (Kostenrechnung mit Maschinenstundensätzen);
REFA-Zeitgliederung (Rüstzeit, Zeit je Einheit, Haupt-, Neben- und Verteilzeit); Leitsätze für die Preisermittlung
auf Grund von Selbstkosten (Gliederung der Zuschlagskalkulation); DIN 1333 (Zahlenangaben, Runden); ISO 513
(Anwendungsgruppen der Schneidstoffe); DIN 6580 (Begriffe der Zerspantechnik, Bewegungen und Geometrie); DIN 8580
(Fertigungsverfahren); DIN EN ISO 1461 und DIN EN ISO 2081 (Zinküberzüge, Bezugsgrößen Gewicht und Fläche). Die
Beispielzahlen dieses Konzepts sind erfunden und von Hand bzw. mit exakter Dezimalrechnung nachgerechnet.
