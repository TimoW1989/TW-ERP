# Entwurf Pressen und Pressformate

Stand 23.12.2026. Quer durch die Architektur: wo Pressen, Pressformen und Pressformate gebraucht werden und wo sie gepflegt sind.
Ergänzt [Plattenbearbeitung](plattenbearbeitung.md) (Abschnitt 6), [Detailkalkulation je Technologie](detailkalkulation-technologien.md)
(Plattenpressen), [Kern-Datenmodell](kern-datenmodell.md) (Betriebsmittel, Chargen), [Artikelanlage](artikelanlage.md) und den
[Verschnittplan](verschnittplan.md). **Angaben zu Pressformaten stehen nur hier.**

Anliegen des Inhabers: Pressen müssen als Maschinen angelegt sein, damit darauf wirklich Aufträge gefertigt werden. Die Pressformate
müssen im ERP stehen, damit daraus Zuschnitte berechnet werden können. Nicht jede Presse kann jede Dicke: Ganz dicke Platten werden nur
auf Pressen mit 4 × 2 m gepresst, nie auf einer mit 12 × 2 m.

**Entschieden (Inhaber, 24.12.2026), geht älteren Stellen vor:** Das Plattenpressen bekommt **keine Detailkalkulation**. Statt einer
Rechenformel gibt es die Pflegetabelle **„Presszeiten“**: Heizen, Halten und Kühlen in Minuten je Material und Dicke, wahlweise je Presse,
dazu Vorbereitungs- und Entnahmezeit. Die Zyklusformel in Abschnitt 4 und das Paket P2 in seiner alten Form entfallen; Gewicht, Besäumen
und Maße bleiben.

**Gebaut (24.12.2026):** P1 ohne Rahmenhöhe, Formen je Etage, Presskraft und Temperatur, dazu die Presszeiten aus P2 ohne Zeitvorschlag im Arbeitsgang (v2026.12.25); Annahmen und Offenes im [Backlog](../BACKLOG.md).
Dazu der Besäumrand je Seite an der Pressform (leer = Vorgabe aus `OMB2`, Auslieferung 15 mm als Annahme) und das Auffüllen mit Lagerplatten in KA31
([Verschnittplan](verschnittplan.md), Abschnitt 2.7). Die Beispielformen messen 12250, 6140 und 4140 × 2080 mm vor dem Besäumen.

Welche Pressen und Formen der Betrieb haben wird, ist offen. Alle Formate, Dicken, Zeiten und Zugaben sind **pflegbare Angaben**;
Zahlen in diesem Dokument sind Beispielwerte oder ausdrücklich als Annahme gekennzeichnet.

## 1 Überblick

```mermaid
flowchart LR
  PF["Pressform (Betriebsmittel)<br/>Innenmaß, Besäumrand, Rahmenhöhe"] -- passt auf --> PR["Presse (Arbeitsplatz)<br/>Etagen, Formen je Etage, Rohdicke von–bis"]
  PP["Pressprogramm<br/>Werkstoff × Dicke: Heizen, Halten, Kühlen"] --> PA
  RZ["Rezeptur<br/>Neuware, Mahlgut, Farbe"] --> PA
  PR --> PA["Pressauftrag<br/>Zielartikel, Platten, Pressgänge"]
  PA --> CH["Charge Pressung<br/>Rohplatte mit Maß"]
  CH --> HO["Besäumen, Hobeln"] --> SA["Sägen nach Verschnittplan"]
  SA --> LP["Lagerplatte (Artikel)"]
  SA --> ZU["Zuschnitt"]
  SA --> RS["Reststück"]
  SA --> MG["Mahlgut → Regenerat"]
  PF -. nutzbares Format .-> VP["Verschnittplan, Kalkulation, Angebot"]
  PR -. Dickenbereich, Sperre, Belegung .-> VP
```

## 2 Begriffe und eine Quelle je Angabe

| Begriff | Bedeutung | Führt | Andere lesen über |
|---|---|---|---|
| **Presse** | Maschine, auf der gefertigt, geplant und zurückgemeldet wird | `ressourcen`, Arbeitsplatz mit Technologie „Plattenpressen“: Etagen, Formen je Etage, größte Presskraft, größte Temperatur, **Rohdicke von–bis**, Heizplattenmaß | `IArbeitsplatzAuskunft` |
| **Pressform / Rahmen** | Werkzeug, das das Format bestimmt | `ressourcen`, Betriebsmittel der Art Pressform: **Innenmaß L × B**, größte Rahmenhöhe, **Besäumrand je Seite**, Anzahl gleicher Formen, Zähler „Pressung“, Zuordnung „passt auf“ Presse | `IBetriebsmittelAuskunft` |
| **Pressformat** | Zwei Maße, nie vermischt: **Innenmaß** der Form (bestimmt Einsatzgewicht) und **nutzbares Maß** `= Innenmaß − 2 × Besäumrand` (bestimmt, was sich daraus sägen lässt). Das nutzbare Maß wird berechnet, nicht gespeichert | Pressform | Auskunft „Pressformate“ (unten) |
| **Schwindung** | Maßänderung beim Abkühlen | im Besäumrand enthalten (Empfehlung, Frage 3); optional später als Prozent am Werkstoff (`material`) | – |
| **Pressprogramm** | Druck- und Temperaturverlauf je Werkstoff und Dickenbereich, mit Zeiten für Heizen, Halten, Kühlen | bis `technik` da ist: Pflegetabelle „Presszeiten“ (Paket P2); danach `technik` | `IFertigungsunterlagen` |
| **Aufmaß** | Rohdicke − Nenndicke (pressblank −0/+4 mm) | Richtwert je Werkstoff und Dicke, bestehende Regel | Verschnittplan, Kalkulation |
| **Pressplatte** | Platte, wie sie aus der Presse kommt (roh, unbesäumt, pressblank). Ware in Arbeit, **kein eigener Artikel** | Charge der Stufe „Pressung“ mit Rohmaß am Zielartikel | `IChargenAuskunft` |
| **Pressung** | ein Pressgang; alle Platten daraus sind eine Charge (bei Chargenpflicht) bzw. ein Los | `material` (Charge), später `fertigung` (Pressauftrag) | `IChargenAuskunft` |
| **Lagerformat** | Format, in dem eine Platte gelagert und verkauft wird | `material`, Plattenartikel | `IArtikelAuskunft` |
| **Zuschnitt, Reststück** | Chargen des Plattenartikels mit eigenen Maßen | `material` | wie bisher |

**Empfehlung zur Pflege:** Das Format wird **an der Pressform** gepflegt und nirgends sonst. Die Presse trägt, was die Maschine kann
(Etagen, Dickenbereich). `ressourcen` bietet eine Auskunft „Pressformate“: je Pressform Innenmaß, Besäumrand, nutzbares Maß, passende
Pressen mit wirksamem Dickenbereich, Status und Sperre. Kalkulation, Verschnittplan, Angebot, Auftrag, Fertigung und Plantafel lesen
nur diese Auskunft; Belege speichern das verwendete Format als Stand von damals (B7).

**Auflösung des Widerspruchs** zwischen „Jedes Pressformat ist ein eigener Artikel“ (Artikelanlage) und „Pressformat ist nicht
Verkaufsformat“ (Plattenbearbeitung): Artikel gibt es je **Lagerformat**. Die Pressplatte ist Ware in Arbeit und nur Charge. Wird eine
Platte im Pressformat gelagert oder als Großformat verkauft, ist dieses Maß ein Lagerformat und bekommt dann einen Plattenartikel; das
System prüft beim Pressauftrag, dass es in eine Form passt, kopiert das Format aber nicht. Der Satz in der Artikelanlage sollte lauten:
„Jedes Lagerformat ist ein eigener Artikel“ (Abschnitt 9).

**Zielartikel der Pressung:** Jeder Pressauftrag nennt einen Plattenartikel (Sorte, Farbe, Nenndicke, Oberfläche). Die Charge
„Pressung“ hängt an ihm und trägt das Rohmaß (bestehende Regel: Chargenmaß geht vor Artikelformat). Lagerplatten anderer Formate,
Zuschnitte und Reste entstehen als Kind-Chargen durch Teilung.

**Marktübliche Größenordnungen** als Auswahlhilfe und für Demodaten, keine Vorgabe (ungefähre Maße in mm): Pressformate 4140 × 2080,
5100 × 2080, 6140 × 2080, 6100 × 2540, 8200 × 2080, 9250 × 2540, 12250 × 2080; daraus übliche Großformate 4080 × 2080, 3050 × 2080,
2540 × 1520, 2080 × 2030, 2080 × 1520 und Standardformate wie 3050 × 1250, 3050 × 1020, 2540 × 1210, 2540 × 1010, 2050 × 1020,
2030 × 1250.

## 3 Wo es in der Architektur wichtig ist

Status: **da** = vorhanden, **Lücke** = Modul gebaut, Angabe fehlt, **geplant** = Modul gibt es noch nicht. Paket siehe Abschnitt 8.

| Modul | Was dort zu Pressen und Pressformat gebraucht wird | Status | Vertrag | Paket |
|---|---|---|---|---|
| `ressourcen` | Presse als Arbeitsplatz mit Pressdaten; Pressform mit Format, Rand, Rahmenhöhe, Zähler; „passt auf“; Auskunft Pressformate; Säge und Hobel mit Grenzen; Energiebedarf der Presse | Technologie „plattenpressen“ da; Betriebsmittel kennt nur die Art „Form“ ohne Maße; keine Pressdaten; keine Demopresse → **Lücke** | `IArbeitsplatzAuskunft`, `IBetriebsmittelAuskunft` ergänzt | P1 |
| `material` | Plattenartikel je Lagerformat; Vorlage Pressplatte; Charge „Pressung“ mit Rohmaß, Teilung in Lagerplatte, Zuschnitt, Rest; Mahlgut; Aufmaß und optional Schwindung am Werkstoff; Rechenkern Verschnitt | Artikel und Chargenstufen da; Rohmaß an der Pressung und Schwindung → Lücke | `IChargen`, `IVerschnittrechner` | P1, P3 |
| `technik` | Rezeptur (Neuware, Mahlgut, Farbe), Pressprogramm je Artikel und Presse, Arbeitsplan Pressen → Abkühlen → Besäumen → Hobeln → Sägen | geplant | `IFertigungsunterlagen` | P4 |
| `preise` | Preis der Großplatte im Pressformat (eigene Preiszeile wie jede Platte); kein Zugriff auf Pressen nötig | da; nicht direkt betroffen | – | – |
| `kalkulation` | keine Detailkalkulation (Entscheidung 24.12.2026): einfache Zeitwerte aus „Presszeiten“ und vom Arbeitsplatz; Zuschnittplanung liest Pressformate für den Vergleich | Zeit von Hand | `IZuschnittplanung`, `IKalkulationAuskunft` | P1 (lesen), P2 (Presszeiten) |
| Anfragemappe, `angebot` | Vergleich Lagerplatte gegen Pressplatte an der Zuschnittzeile; Lieferzeit bei Pressen auf Auftrag; ausgeschlossene Formate mit Grund | Zuschnittzeile da, Vergleich → Lücke | `IZuschnittplanung` | mit Verschnittplan V2 |
| `auftrag` | Weg je Position (Lager oder Pressen) als Stand von damals; Übergabe an die AV; Termin mit Presszeit und Abkühlzeit; Prüfung Dickenbereich bei Übernahme | geplant | `IAuftragAuskunft` | P4 |
| `lager` | Lagerplatten und Reste aus der Pressung als Zugang; Rohplatten sind Ware in Arbeit und kein Bestand; Lagerplatz für Großformate (Maß, Gewicht); Rohstoffbestand je Rezeptur | geplant | `ILagerbuchung`, `IBestandAuskunft` | P4 |
| `einkauf` | Bedarf an Granulat, Farbe und Zusätzen aus Einsatzgewicht × Rezeptur der geplanten Pressungen | geplant | `IBedarfMelden` | P5 |
| `fertigung`, Baustein `halbzeug` | Pressauftrag mit Presse, Form, Programm, Platten und Pressgängen; Rückmeldung je Pressgang; Charge „Pressung“ anlegen; Folgegänge; Mahlgut buchen; Prüfungen aus Abschnitt 5 bei Freigabe | geplant | `IRueckmeldung`, `IRueckmeldemaske`, `ILosergaenzung` | P4 |
| `maschinendaten` | Ist-Verlauf von Druck und Temperatur je Pressgang, Zykluszeit, Zähler der Form | geplant | `IMaschinenzustand` | P6 |
| `plantafel` | Belegung der Presse je Pressgang; Form als begrenzte Ressource; Reihenfolge nach Farbe und Sorte (hell vor dunkel, Neuware vor Regenerat), Umrüsten bei Formwechsel; nur zulässige Presse je Dicke | geplant; bis dahin Kapazitätsübersicht `CM01` | `IPlanungsregel` | P5 |
| `instandhaltung` | Wartung nach Pressungen (Zähler der Form) und nach Kalender; Sperrfenster der Presse | geplant; Wartungsintervall am Betriebsmittel da | `ISperrfenster` | P6 |
| `qualitaet` | Prüfung je Pressung: Dicke roh und nach dem Hobeln, Ebenheit, Oberfläche, Farbe; Sperre der Charge; Zeugnis | geplant; Chargensperre in `material` da | `IPruefstatus` | P6 |
| `versand` | Großformate: Länge, Gewicht, Packmittel, Hinweis auf Übergröße aus Maß und berechneter Masse | geplant | `ILieferAuskunft` | P6 |
| `terminal` | Maske am Pressenplatz: Pressgang starten und beenden, Einwaage bestätigen, Störung melden; große Ziele (B13) | geplant | – | P4 |
| `druck` | Pressauftrag als internes Blatt; Aufkleber für Rohplatte und Lagerplatte ([Verschnittplan](verschnittplan.md), Abschnitt 4.5) | Belegdruck da, Blatt → Lücke | `IBelegdruck` | P4 |
| Rechte | Pflege von Presse und Form über die vorhandenen Rechte von `ressourcen`; Anschaffungswert und Sätze bleiben Feldrecht; Pressauftrag mit Rechten von `fertigung` | da / geplant | Manifest | P1, P4 |
| Auswertung, Energie | Energie je Pressgang aus dem Energiebedarf der Presse; Auslastung, Ausbeute je Pressung (Lagerware ÷ Einsatz), Mahlgutanteil | Energieauskunft da; `monitor` geplant | `IEnergieAuskunft` | P2, P6 |
| `partner` | Vorgabe „kein Regenerat“ des Kunden wirkt auf Rezeptur und Platte | da; nicht direkt betroffen | `IKundenRezyklatpruefung` | – |
| `dms` | Datenblatt der Presse, Prüfprotokoll der Form, Pressprotokoll je Charge als Dokument am Objekt | da; nicht direkt betroffen | `IDokumente` | – |
| `vorgang` | Rückfrage „Pressen auf Auftrag möglich?“ zwischen Vertrieb und AV am Objekt | da; nicht direkt betroffen | `IVorgaenge` | – |
| `system`, `integration`, `personal`, `faktura`, `monitor`, `crm`, `portal` | nichts Eigenes; `personal` später Qualifikation „Presse bedienen“, `monitor` zeigt Kennzahlen | nicht betroffen | – | – |

## 4 Rechenregeln

Längen in mm, Massen in kg, Dichte ρ in g/cm³, Zeiten in min. `Li`, `Bi` Innenmaß der Form, `r` Besäumrand je Seite, `dn` Nenndicke,
`a` Aufmaß, `dr = dn + a` Rohdicke.

| Größe | Regel |
|---|---|
| Nutzbares Maß | `Ln = Li − 2r`, `Bn = Bi − 2r` |
| Einsatzgewicht je Platte | `mE = Li × Bi × dr × ρ ÷ 1.000.000`; nach Rezeptur aufgeteilt (Anteile in %, Summe 100) |
| Besäumabfall | `(Li × Bi − Ln × Bn) × dr × ρ ÷ 1.000.000` → Mahlgut |
| Hobelspäne | `Ln × Bn × (dr − dn) × ρ ÷ 1.000.000` → Mahlgut (bestätigt) |
| Fertige Platte | `Ln × Bn × dn × ρ ÷ 1.000.000`; Probe: Einsatz = fertige Platte + Besäumabfall + Späne |
| Platten je Pressgang | `Etagen × Formen je Etage`, höchstens die Zahl vorhandener Formen |
| Pressgänge | `aufrunden(Platten ÷ Platten je Pressgang)`; freie Plätze im letzten Gang werden ausgewiesen |
| Zyklus | `Heizen + Halten + Kühlen + Entnahme`; die nächste Form wird nebenher vorbereitet, die Vorbereitung zählt nur, wenn sie länger dauert (gebaut in P1), alle Zeiten in min aus der Tabelle „Presszeiten“ (Material, Dicke von–bis, wahlweise Presse); keine Formel über die Dicke. Leer ausgeliefert |
| Belegung der Presse je Platte | `tZ ÷ Platten je Pressgang`; der Zyklus ist Maschinenzeit ohne Person, Personenzeit nur Füllen und Entformen |
| Abkühlzeit vor dem Hobeln | Wartezeit je Werkstoff und Dicke (Vorgabe), belegt keine Maschine, verlängert den Termin |
| Flächenpressung | `p = Presskraft ÷ (Li × Bi × Formen je Etage)`; verlangt das Pressprogramm mehr, ist die Kombination unzulässig |
| Rohdicke zulässig | `dr` innerhalb „Rohdicke von–bis“ der Presse und `dr ≤` Rahmenhöhe der Form |

**Belegung eines Pressgangs (Empfehlung, Frage 2):** Ein Pressgang fährt **ein Pressprogramm**. Zusammen gepresst wird deshalb nur
gleicher Werkstoff mit gleicher Rohdicke; Sorte und Farbe dürfen je Form verschieden sein, weil jede Form für sich gefüllt wird. Jede
Form ergibt ihre eigene Charge bzw. ihr eigenes Los.

## 5 Regeln, die Fehler verhindern

| Fall | Regel | Geprüft in |
|---|---|---|
| Presse ohne Form | Ein Arbeitsplatz mit Technologie „Plattenpressen“ ohne zugeordnete, verfügbare Form ist nicht planbar; Hinweis in der Pflege, Fehler beim Pressauftrag | `ressourcen`, Kalkulation, Fertigung |
| Form ohne Maß | Pressform ohne Innenmaß oder Rand erscheint in keiner Auskunft „Pressformate“ | `ressourcen` |
| **Dicke passt nicht zur Presse** | Angeboten werden nur Kombinationen aus Presse und Form, die die nötige Rohdicke können (`dr = Nenndicke + Aufmaß`; die Nenndicke enthält bei Zwischenstärken schon die Hobelzugabe). Ausgeschlossene Formate werden mit Grund genannt: „12 × 2 m: Rohdicke 124 mm über dem Bereich der Presse (bis 100 mm)“ | Verschnittplan, Kalkulation, Auftrag, Plantafel, Fertigung |
| Zuschnitt größer als das Format | Teil größer als das nutzbare Maß (auch gedreht) → dieses Format scheidet aus; passt keines, Meldung an der Position | Verschnittplan, Angebot |
| Platte passt nicht auf Säge oder Hobel | Nutzbares Maß, Dicke und Masse gegen Auflage, Schnittlänge, Schnitthöhe, Arbeitsbreite und Handhabungsgewicht; Reihenfolge „Hobeln → Sägen“ nur, wenn die ganze Platte durch den Hobel passt | Verschnittplan, Fertigung |
| Gesperrte Presse oder Form | Gesperrt, in Wartung oder außer Haus: nicht wählbar für neue Aufträge; betroffene offene Aufträge werden gelistet | Kalkulation (Warnung), Auftrag, Plantafel, Fertigung (Fehler) |
| Farb- und Sortenwechsel | Reihenfolgeregel hell vor dunkel, Neuware vor Regenerat; Wechsel dagegen verlangt Reinigung als Rüstgang; „kein Regenerat“ verbietet Mahlgut in der Rezeptur | Plantafel, Fertigung |
| Großes Format für kleine Menge | Hinweis, wenn weniger als der eingestellte Anteil der Pressplatte gebraucht wird und der Rest kein Lagerformat ergibt | Verschnittplan |
| Rahmenhöhe, Flächenpressung, Temperatur | Grenzen aus Abschnitt 4; fehlt eine Angabe, wird sie nicht geprüft und der Hinweis „nicht gepflegt“ gezeigt | Kalkulation, Fertigung |
| Formzähler | Wartung fällig → Warnung, nach Überschreiten nur mit Begründung | Fertigung, Instandhaltung |

## 6 Durchgehendes Beispiel

Alle Werte sind **Annahmen zum Nachrechnen**: PE 1000 natur, Neuware, ρ = 0,93 g/cm³; Presse mit 1 Etage und 1 Form; Form Innenmaß
6100 × 2080, Besäumrand 20 mm je Seite; Aufmaß 2 mm; Fuge 5 mm; Hobel breit genug für die ganze Platte.

1. **Anfrage:** 48 Zuschnitte 505 × 305 × 20 mm. Aus Lagerplatten 2050 × 1020 wären es 4 Platten (12 je Platte). Der Vergleich zeigt
   daneben die Pressplatte: nutzbar 6060 × 2040, 76 Stück je Platte; gebraucht werden 48.
2. **Pressen:** Rohdicke 22 mm (innerhalb −0/+4). Einsatz `610 × 208 × 2,2 cm = 279.136 cm³ × 0,93 =` **259,596 kg** Granulat.
   Ein Pressgang, eine Charge „Pressung“ mit Rohmaß 6100 × 2080 × 22. Zyklus aus „Presszeiten“; mit frei gewählten
   Tabellenwerten (keine Richtwerte): 15 + 22 + 11 + 33 + 15 = 96 min.
3. **Abkühlen:** Wartezeit laut Vorgabe, keine Buchung.
4. **Besäumen** auf 6060 × 2040: Abfall `(126.880 − 123.624) cm² × 2,2 × 0,93 =` **6,662 kg** → Mahlgut.
5. **Hobeln** der ganzen Platte beidseitig auf 20 mm: Späne `123.624 × 0,2 × 0,93 =` **22,994 kg** → Mahlgut. Fertige Platte
   `123.624 × 2 × 0,93 =` **229,941 kg**. Probe: 229,941 + 6,662 + 22,994 = 259,597 (Rundung).
6. **Sägen** nach Verschnittplan: 12 Streifen quer je 305 mm (12 × 310 = 3720), je Streifen 4 Stück 505 (4 × 505 + 3 × 5 = 2035) =
   **48 Zuschnitte**. Vom Rest 2340 × 2040 eine **Lagerplatte 2050 × 1020**; daneben bleibt 2040 − 1020 − 5 = 1015, also ein Reststück
   2050 × 1015 (5 mm zu schmal für eine zweite Lagerplatte), dazu ein Reststück 285 × 2040.
7. **Massen:** Zuschnitte 48 × 2,864865 = **137,514 kg**; Lagerplatte 38,893 kg; Reststück 2050 × 1015: 38,702 kg; Reststück
   285 × 2040: 10,814 kg; Sägeverlust aus den Fugen `216.050 mm² × 20 mm × 0,93 =` 4,019 kg → Mahlgut. Probe: 137,514 + 38,893 +
   38,702 + 10,814 + 4,019 = 229,942 (Rundung). Fläche: 7.393.200 + 2.091.000 + 2.080.750 + 581.400 + 216.050 = 12.362.400 mm² =
   6060 × 2040.
8. **Rückmeldung:** Pressgang gemeldet (Zähler der Form + 1), Charge „Pressung“; nach dem Sägen Kind-Chargen: 48 Zuschnitte an die
   Auftragsposition, 1 Lagerplatte als Zugang zum Artikel 2050 × 1020, 2 Reststücke mit Maß, Mahlgut 6,662 + 22,994 + 4,019 =
   **33,675 kg**. Von 259,596 kg Einsatz sind 53,0 % Zuschnitt, 34,1 % Lagerware und Reste, 13,0 % Mahlgut.

Lehre aus Schritt 6: Mit 20 mm Rand ergibt die Breite 2040 keine zwei Lagerplatten 1020 nebeneinander (2 × 1020 + 5 = 2045). Ob Rand
und Lagerformat zusammenpassen, rechnet das System aus den gepflegten Werten und zeigt es bei der Pflege der Form
(„ergibt 2 × 2050 × 1020 und Rest …“).

## 7 Pressplatte oder Lagerplatte

Beide Wege stehen im Verschnittplan nebeneinander. Vorgeschlagen wird nach Regeln, entschieden von Vertrieb oder AV:

| Gesichtspunkt | Regel (Empfehlung) |
|---|---|
| Menge | Pressplatte vorschlagen, wenn der Bedarf mindestens den eingestellten Anteil der nutzbaren Pressplatte füllt (Vorgabe in %) oder der Bestand an Lagerplatten nicht reicht |
| Rest | Der Rest der Pressplatte wird zuerst in **Lagerformate** geteilt (gebaut in KA31; Zugang als Lagerplatte später), danach in Reststücke; nur was unter dem Mindestmaß liegt, wird Mahlgut |
| Lager gegen Auftrag | Lagerplatte: sofort verfügbar. Pressen auf Auftrag: Lieferzeit = Wartezeit der Presse + Zyklus + Abkühlen + Hobeln + Sägen; bis zur Plantafel eine Vorgabe in Arbeitstagen je Presse, im Vergleich sichtbar |
| Dicke | Pressen auf Auftrag kann die Rohdicke auf die Endstärke abstimmen, braucht aber einen Plattenartikel in dieser Nenndicke; Zwischenstärken bleiben sonst Hobeln aus der nächstdickeren Platte |
| Hobeln | Ganze Platte vor dem Sägen hobeln, wenn sie durch den Hobel passt und überwiegend gebraucht wird (ein Durchlauf statt vieler); sonst sägen und Zuschnitte hobeln, damit Rest und Lagerplatten ihre Ausgangsdicke behalten (Regel aus dem Konzept Platten) |
| Säge | Große Platte: mehr Stück je Platte und weniger Plattenwechsel, aber nur zulässig innerhalb der Grenzen der Säge; sonst erst teilen (Querschnitt) oder Format ausschließen |
| Preis | Der Weg ändert den Angebotspreis nicht von selbst (Kilopreis nach Ausgangsdicke); der Unterschied im Materialeinsatz steht intern im Vergleich |

**Lagerplatten aus der Pressung (später, nur Konzept).** Der Pressauftrag trägt neben den Kundenpositionen die **Einlagerungsaufträge** aus dem freigegebenen Plan. Mit der
Freigabe sind diese Platten „in Fertigung“ und damit erwarteter Zugang mit Termin: Wartezeit der Presse + Zyklus + Abkühlen + Hobeln + Sägen. Eingebucht wird erst nach dem
Sägen, je gutes Stück mit Kind-Charge der Pressung. Fällt die Pressung aus oder wird die Charge gesperrt, verschwindet der erwartete Zugang bzw. die Platten gehen gesperrt ins
Lager. Eine Pressung nur fürs Lager entsteht nie aus dem Auffüllen, sondern aus einem eigenen Pressauftrag gegen den Wunschbestand. Ablauf, Sonderfälle und Verträge:
[Verschnittplan](verschnittplan.md), Abschnitt 8.

## 8 Pakete

| Paket | Inhalt | Braucht | Aufwand grob |
|---|---|---|---|
| **P1 Pressen und Formate pflegbar** | `ressourcen`: Pressdaten am Arbeitsplatz (Etagen, Formen je Etage, Rohdicke von–bis, Presskraft, Temperatur), Betriebsmittelart Pressform mit Innenmaß, Rand, Rahmenhöhe, Anzeige des nutzbaren Maßes und der daraus möglichen Lagerformate; Auskunft „Pressformate“; Prüfungen 1 bis 3 aus Abschnitt 5; Säge und Hobel mit Grenzen (gemeinsam mit Verschnittplan V1). Demodaten neutral: „Plattenpresse 1“ (4 × 2 m, große Rohdicke) und „Plattenpresse 2“ (6 × 2 m), je eine Form, eine Plattensäge, ein Hobel. Migration: neue Spalten leer; vorhandene Betriebsmittel der Art „Form“ bleiben, Umstellung auf „Pressform“ von Hand | nichts Neues | 3 Tage |
| **P2 Presszeiten** | Pflegetabelle Heizen, Halten, Kühlen je Material und Dicke, wahlweise je Presse, mit Vorbereitungs- und Entnahmezeit; Zeitvorschlag im Arbeitsgang. Keine Detailkalkulation | P1 | 1 Tag |
| **P3 Chargen der Pressung** | Rohmaß an der Charge „Pressung“, Teilung in Lagerplatte, Zuschnitt, Rest mit Massenprobe; Vorlage Großformat | P1 | 2 Tage |
| **P4 Pressauftrag** | Fertigungsauftrag Pressen mit Folgegängen, Rückmeldung am Terminal, Zugang Lagerplatte, Rezeptur und Pressprogramm aus `technik`, internes Blatt | `auftrag`, `lager`, `fertigung`, `technik` | 8 Tage |
| **P5 Planung** | Pressenbelegung, Reihenfolge nach Farbe und Sorte, Rohstoffbedarf an den Einkauf | `plantafel`, `einkauf` | 5 Tage |
| **P6 Betrieb** | Pressprotokoll aus Maschinendaten, Wartung nach Zähler, Prüfung je Pressung, Übergrößen im Versand, Kennzahlen | jeweiliges Modul | je 2 bis 3 Tage |

P1 ist das kleinste sinnvolle Paket: Danach sind Pressen und Formate pflegbar, und der Verschnittplan kann Pressplatten vergleichen.

## 9 Vorschläge für andere Dokumente (nicht vorgenommen)

1. `ARCHITEKTUR.md`, „Wo die Kernobjekte wohnen“: Zeile „Presse, Pressform, Pressformat → `ressourcen`; Lagerformat → `material`;
   Pressprogramm und Rezeptur → `technik`“.
2. `ARCHITEKTUR.md`, Modultabelle: bei `ressourcen` die Auskunft „Pressformate“ und Maschinengrenzen (Säge, Hobel, Presse) nennen; bei
   `kalkulation` den Vertrag `IZuschnittplanung`.
3. `artikelanlage.md` 2.3: „Jedes Pressformat ist ein eigener Artikel“ ersetzen durch „Jedes Lagerformat ist ein eigener Artikel; die
   Pressplatte ist Ware in Arbeit und Charge“.
4. `kern-datenmodell.md` 5: Art „Pressform“ mit festen Feldern statt freier Merkmale; Code und Konzept nennen die Art heute
   verschieden („Form“ gegen „Pressform“).
5. `plattenbearbeitung.md` 6: Verweis auf dieses Dokument; „größte Rahmenhöhe“ um „Rohdicke von–bis der Presse“ ergänzen.
6. `LEITPLANKEN.md`: keine Änderung nötig; F15 (eine Quelle) und B6 (Richtwerte) decken den Entwurf.

## 10 Fragen an den Inhaber

1. **Werden Platten im Pressformat gelagert oder verkauft, oder immer in Lagerformate geteilt?** *Empfehlung:* Artikel nur je
   Lagerformat; ein Großformat wird Artikel, sobald es verkauft oder gelagert wird. Die Rohplatte bleibt Ware in Arbeit.
2. **Darf ein Pressgang verschiedene Sorten, Farben oder Dicken enthalten?** *Empfehlung:* gleicher Werkstoff und gleiche Rohdicke
   (ein Pressprogramm), Sorte und Farbe je Form frei. Das ist einfach zu prüfen und vermeidet falsche Presszeiten.
3. **Wie groß ist der Besäumrand, und ist die Schwindung darin enthalten?** *Empfehlung:* ein Rand je Seite an der Pressform, der die
   Schwindung einschließt, gemessen an der ersten Pressung; eine eigene Schwindung in Prozent erst, wenn sie je Werkstoff deutlich
   verschieden ist. Der Rand sollte so gewählt sein, dass die Lagerformate aufgehen (Abschnitt 6).
4. **Ab welcher Rohdicke gilt eine Platte als „ganz dick“, und welche Presse kann welchen Bereich?** *Empfehlung:* kein fester
   Begriff im Programm, sondern „Rohdicke von–bis“ je Presse; für den Demobetrieb wird ein Bereich angenommen, die echten Werte
   kommen mit den Maschinen.
5. **Woher kommen die Presszeiten?** Entschieden: Tabelle „Presszeiten“, siehe Anfang des Dokuments.
