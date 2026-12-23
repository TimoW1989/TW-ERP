# Konzept Detailkalkulation je Technologie

> Stand 21.12.2026. Ergänzt `docs/konzepte/kalkulation-ausbau.md` (Abschnitt 3.9 und Paket 5) und setzt den
> Erweiterungspunkt „Technologie-Bausteine“ des Zielmodells (`docs/ARCHITEKTUR.md`, Abschnitt 3) für die Kalkulation um.
> **Pakete 5a und 5b sind umgesetzt (22.12.2026);** Abweichungen vom Entwurf stehen in Abschnitt 8 und 9.
>
> **Entscheidung 24.12.2026:** Plattensäge (3.4), Plattenpressen (3.11) und Hobeln (3.12) bekommen **keine** Detailkalkulation, sondern einfache
> Zeitwerte an der Maschine; für Pressen gibt es die Pflegetabelle „Presszeiten“ ([Pressen](pressen.md)). Die Formeln dort und die Pakete 5c (Platten)
> und 5d sind damit nur noch Hintergrund. Die Plattenaufteilung übernimmt der [Verschnittplan](verschnittplan.md).

## 1 Befund

In KA02 öffnet die Detailkalkulation eines Arbeitsgangs **ohne Arbeitsplatz** mit Drehfeldern: Ausgangs-Ø,
Schneidstoff „HM“, Werkstoffgruppe „P2“. Ursache im Code:

- `Detailkopf` hat feste Drehfelder mit Vorgabewerten (`Werkstoffgruppe = "P2"`, `Schneidstoff = "HM"`,
  `AusgangsdurchmesserMm`); `detailFormular.ts` belegt sie ebenso vor.
- Der Arbeitsplatz kennt keine Technologie, nur eine Gruppe (freie Nummer wie „BLE“) und Spindeldaten.
- `IBearbeitungselement.Technologie` ist ein Anzeigetext; nichts filtert den Elementkatalog nach der Maschine.

Fachlich ist das falsch: Fräsen, Sägen, Lasern, Kanten, Schweißen, Montieren, Spritzguss, Beschichten und Pressen
brauchen andere Kopfangaben, andere Elemente, andere Rechenregeln und andere Richtwerttabellen als Drehen. Die
Leitplanken B5 (Rechenweg) und B6 (Richtwerte gekennzeichnet, übersteuerbar, Herkunft sichtbar) gelten für alle.

## 2 Gemeinsame Grundlage

### 2.1 Technologie am Arbeitsplatz

- Fester Katalog `Technologien.Alle` (Kennung, Bezeichnung) im Vertrag von `ressourcen`, nach dem Muster von
  `Zerspanungsgruppe.Alle`: `drehen`, `fraesen`, `bohren`, `saegen`, `lasern`, `kanten`, `schweissen`, `montieren`,
  `spritzguss`, `pulverbeschichten`, `plattenpressen`, dazu `sonstige` (nur Zeitvorgabe, keine Detailkalkulation).
- **Arbeitsplatzgruppe** trägt eine Technologie als Vorgabe; der **Arbeitsplatz** erbt sie und kann sie
  übersteuern oder ergänzen (Liste, erste = Haupttechnologie; z. B. Dreh-Fräs-Zentrum `drehen`, `fraesen`).
  Pflege in CR02 bzw. der Gruppenpflege; `ArbeitsplatzInfo` erhält `Technologien`.
- Ein Host-Test prüft: jede in der Kalkulation registrierte Technologie steht im Katalog (wie heute bei den
  Zerspanungsgruppen).

### 2.2 Auswahl in der Detailkalkulation

| Lage am Arbeitsgang | Verhalten |
|---|---|
| Arbeitsplatz mit einer Technologie | Technologie steht fest, Kopf und Elemente dieser Technologie |
| Arbeitsplatz mit mehreren | Auswahl nur unter diesen, Haupttechnologie vorgeschlagen |
| Arbeitsplatz mit `sonstige` oder ohne registrierten Baustein | keine Detailkalkulation; Hinweis „Für diesen Arbeitsplatz gibt es keine Detailkalkulation – Zeiten direkt eintragen“ |
| **kein Arbeitsplatz** | zuerst **Technologie wählen** (Kacheln), danach leerer Kopf; **nichts ist vorbelegt**, Maschinengrenzen fehlen (Hinweis „ohne Arbeitsplatz: keine Prüfung gegen Maschine“) |
| Arbeitsplatz wird nachträglich gewechselt | passt die Technologie → nur Maschinendaten neu; passt sie nicht → Rückfrage, Detail bleibt bis zur Entscheidung unverändert und gilt als „passt nicht zum Arbeitsplatz“ (Warnung, kein stilles Löschen) |

Vorschläge sind erlaubt, wenn ihre Herkunft sichtbar ist (B6): Werkstoffgruppe aus dem Werkstoff der
Materialposition („aus Werkstoff C45“), Blechdicke aus dem Artikel, Zeitvorgaben aus dem Arbeitsplatz. Ohne Quelle
bleibt das Feld leer und ist Pflicht.

### 2.3 Erweiterungspunkt

Eine Technologie ist ein Baustein, der vier Dinge liefert. Schnittstelle (Skizze, in `kalkulation`):

```csharp
[Erweiterungspunkt]
public interface IDetailtechnologie
{
    string Kennung { get; }                                  // "fraesen" – gleich Technologien.Alle
    string Bezeichnung { get; }
    int Regelwerk { get; }                                   // steigt nur bei geänderter Formel
    Gliederung Gliederung { get; }                           // Name und Felder der Ebene über den Elementen
    IReadOnlyList<Parameterdefinition> Kopffelder { get; }   // mit Gruppe, Einheit, Pflicht, Auswahlwerten
    IReadOnlyList<IBearbeitungselement> Elemente { get; }    // Elementkatalog dieser Technologie
    IReadOnlyList<Richtwerttabelle> Tabellen { get; }        // Definition + mitgelieferte Richtwerte
    Detailergebnis Berechne(Detailauftrag auftrag, Maschinendaten maschine, IRichtwertquelle werte);
}
```

| Teil | Inhalt | Gemeinsam für alle |
|---|---|---|
| **Kopffelder** | technologieeigene Angaben zu Rohteil, Werkstoff, Verfahren | Zeitvorgaben (Verteilzeit, Grundrüsten, Erholzeit) mit Herkunft Eingabe / Arbeitsplatz / Standard |
| **Gliederung** | Ebene zwischen Kopf und Element: Aufspannung (Zerspanung), Tafel/Programm (Lasern), Baugruppenschritt (Schweißen, Montieren), Zyklus (Spritzguss, Pressen), keine (Sägen, Kanten) | Bezeichnung, Reihenfolge |
| **Elementkatalog** | Elementtypen mit `Parameterdefinition` wie heute; Elemente dürfen in mehreren Technologien stehen (Bohren, Gewinde, Planzeitbaustein) | Anzahl, Bemerkung, Skizze, Kürzel für die Schnellsuche |
| **Rechenregeln** | Formeln der Technologie; schreiben Rechenweg und Meldungen in die `Elementrechnung` | Summenbildung, Verteilzeit, Kalibrierfaktor je Arbeitsplatz, Warnung/Fehler am Feld |
| **Richtwerttabellen** | Schnittwerte bzw. Planzeiten mit Schlüsseln (z. B. Werkstoffgruppe × Dicke × Gas) | Herkunft Richtwert / Firma, „Stand von damals“ am Detail, Pflege in KA11 mit Reiter je Technologie |

**Gemeinsames Ergebnis** (`Detailergebnis`, erweitert): Stückzeit `te` und Rüstzeit `tr` wie heute, zusätzlich

- **Maschinenzeit und Personenzeit getrennt** (Bedienanteil; mannloser Presszyklus, Mehrmaschinenbedienung beim
  Spritzguss, zwei Personen beim Kanten schwerer Teile). Die Zuschlagskalkulation hat Maschinen- und Lohnsatz bereits
  getrennt.
- **Bezug der Zeit**: je Stück, je Zyklus mit n Stück (Kavitäten, Platten je Pressung, Teile je Gehänge, Teile je
  Tafel) – der Rechner liefert immer auch den Wert je Stück mit Rechenweg.
- **Mengenergebnisse** als Vorschlag für Materialpositionen: Schweißzusatz, Schutzgas, Pulver, Einsatzgewicht,
  Tafelanteil mit Verschnitt. Übernahme in die Kalkulation nur per Knopf (B7).
- Technologie, Regelwerk, Meldungen, Rechenweg, verwendete Richtwerte.

**Speicherung:** weiter als JSON am Arbeitsgang, neu mit `technologie` und `regelwerk`; Kopfwerte als benannte Werte
(`werte: { "ausgangsdurchmesserMm": 42, … }`, `auswahl: { "schneidstoff": "HM" }`) statt fester Spalten im Record.
Die Feldnamen der Technologie sind stabile Schlüssel; ein Test hält sie je Technologie fest.

**Richtwerte:** Die Tabelle `kalkulation.schnittwert` bleibt für die Zerspanung (Drehen, Fräsen, Bohren). Für alle
anderen kommt `kalkulation.richtwert` (Mandant, Technologie, Tabelle, bis zu vier Schlüsselwerte, Werte als jsonb,
Herkunft, geändert) mit generischer Pflegeansicht in KA11; die Definition (Spalten, Einheiten, Grenzen) liefert die
Technologie. `IRichtwertquelle` kapselt beide und kennt den „Stand von damals“.

**Oberfläche** (`DetailDialog`): Kopfzeile mit Arbeitsplatz und Technologie-Marke; Kopffelder, Gliederung und
Elementauswahl werden aus der Beschreibung der Technologie gezeichnet (`GET /api/kalkulation/detail/technologien`),
kein technologiespezifischer Code in der Oberfläche außer optionalen Skizzen. Die Elementauswahl zeigt nur Elemente
der Technologie und wird als suchbare Liste mit Kürzeln gebaut (statt der nativen Auswahlliste).

**Ort im Code:** Paket 5 legt die Schnittstelle und die Bausteine als Ordner `Domain/Detail/<Technologie>/` im Modul
`kalkulation` an. Sobald der erste Blech-Baustein kommt, ziehen sie in Technologie-Bausteine der Schicht 4T um
(`zerspanung`: Drehen, Fräsen, Bohren, Sägen · `blech`: Lasern, Kanten, Schweißen · `kunststoff`: Spritzguss,
Plattenpressen · `oberflaeche`: Pulverbeschichten · Montieren bleibt in `kalkulation`), die Schnittstelle wandert
dann in `TwErp.Kalkulation.Contracts` (Annahme A4 des Ausbau-Konzepts bleibt gültig).

## 3 Technologien in Kurzform

Zeitvorgaben (Verteilzeit, Grundrüsten) und Planzeitbausteine (Messen, Entgraten, Reinigen, Verpacken) stehen in
jeder Technologie und sind unten nicht wiederholt.

### 3.1 Drehen (Bestand)

| | |
|---|---|
| Kopf | Werkstoffgruppe, Schneidstoff, Rohteil (Stange / Rohr / Sägeabschnitt), Ausgangs-Ø, bei Rohr Innen-Ø, Rohteillänge, Stangenlader ja/nein |
| Gliederung | Aufspannung (Werkstückwechsel, Rüstanteil) |
| Elemente | Plandrehen, Längsdrehen, Ausdrehen, Kegeldrehen, Einstich, Fase, Gewindedrehen, Bohren zentrisch, Abstechen; außermittig mit angetriebenem Werkzeug: Bohren, Senken, Reiben, Gewindebohren/-formen |
| Regeln | `n = vc·1000/(π·d)` begrenzt durch n max, `th = Weg·Schnitte/(f·n)`, Leistungsprüfung über kc |
| Tabellen | Schnittwerte vc, f, ap je Werkstoffgruppe × Bearbeitung × Schneidstoff |

### 3.2 Fräsen

| | |
|---|---|
| Kopf | Werkstoffgruppe, Schneidstoff, Rohteil L × B × H, Spannmittel (Schraubstock, Vorrichtung, Nullpunktsystem), Teile je Aufspannung, genutzte Achsen (3 / 3+2 / 5) |
| Gliederung | Aufspannung/Seite (Werkstückwechsel, Schwenkzeit je Seite) |
| Elemente | Planfräsen, Konturfräsen außen/innen, Rechtecktasche, Kreistasche, Nut, Fase/Kante brechen, Bohren, Senken, Reiben, Gewindebohren/-formen/-fräsen, Bohrbild |
| Regeln | nach Ausbau-Konzept 3.9: `vf = fz·z·n`, Bahn `th = (Weg + An-/Überlauf)·Schnitte/vf`, Taschen über Zeitspanvolumen `Q = ae·ap·vf/1000`, Leistungsprüfung |
| Tabellen | Schnittwerte mit fz, Zähnezahl, ae %; Korrektur nach Fräser-Ø-Klasse; Kunststoffgruppen |

### 3.3 Bohren (Säulen-, Radialbohrmaschine, Bohrwerk)

| | |
|---|---|
| Kopf | Werkstoffgruppe, Schneidstoff, Positionierart (Anriss, Bohrvorrichtung, Koordinatentisch), Teile je Spannung, Werkstückgewicht (Handhabung) |
| Gliederung | Aufspannung |
| Elemente | Zentrieren/Körnen, Bohren, Aufbohren, Senken, Reiben, Gewindebohren/-formen, Entgraten der Bohrung |
| Regeln | wie Bohrelemente der Zerspanung; zusätzlich Positionierzeit je Bohrung nach Positionierart, Werkzeugwechsel von Hand |
| Tabellen | Schnittwerte Bohren; Planzeiten Positionieren |

### 3.4 Sägen

| | |
|---|---|
| Kopf | Sägeart (Band, Kreis, Plattensäge), Werkstoffgruppe, Querschnitt (Rund Ø, Vierkant, Rohr, Profil; bei Platte Dicke), Stangen- bzw. Plattenmaß, Abschnittlänge bzw. Zuschnitt L × B, Schnittfugenbreite, Lagen-/Bündelschnitt (Anzahl) |
| Gliederung | keine |
| Elemente | Trennschnitt, Anschnitt/Besäumen, Gehrungsschnitt, Plattenaufteilung (Längs- und Querschnitte aus Zuschnittmaß und Menge), Stangen-/Plattenwechsel, Handhabung nach Gewichtsklasse, Reststück kennzeichnen und einlagern |
| Regeln | Stange: `th = Querschnittsfläche / spezifische Schnittleistung (cm²/min)`; Platte: `th = Schnittlänge / Vorschub`; Stück je Stange/Platte und Verschnitt aus Maß, Fuge und Anschnitt; Mengenergebnis Einsatzmaterial |
| Tabellen | spezifische Schnittleistung je Werkstoffgruppe × Sägeart; Vorschub Plattensäge je Werkstoff × Dicke |

Dieselbe Regel rechnet später die Zuschnittposition im Angebot (Vertrieb kalkuliert Zuschnitte selbst); sie wird
dafür als Auskunft angeboten, nicht kopiert.

### 3.5 Lasern

| | |
|---|---|
| Kopf | Werkstoffgruppe (Stahl, Edelstahl, Aluminium …), Blechdicke, Schneidgas (Sauerstoff, Stickstoff, Druckluft), Tafelformat, Teilmaß (umschreibendes Rechteck), Teile je Tafel (Eingabe oder Abschätzung aus Teilmaß, Steg und Rand) |
| Gliederung | Tafel/Programm |
| Elemente | Außenkontur (Schnittlänge), Innenkonturen (Anzahl, Länge), Einstiche, Gravieren/Markieren (Länge), Mikrostege, Tafel auflegen/wechseln (anteilig), Teile entnehmen und sortieren, Entgraten |
| Regeln | `th = Σ Schnittlänge / v + Einstiche × Einstechzeit + Positionierwege / Eilgang`; je Teil = Tafelzeit / Teile je Tafel; Mengenergebnis Tafelanteil mit Verschnitt, Gasverbrauch |
| Tabellen | Schneidgeschwindigkeit und Einstechzeit je Werkstoff × Dicke × Gas × Leistungsklasse; Gasverbrauch |

### 3.6 Kanten

| | |
|---|---|
| Kopf | Werkstoffgruppe, Blechdicke, Zuschnittmaß L × B (daraus Gewicht und Handhabungsklasse, zweite Person ab Grenzgewicht/-länge), Anzahl Werkzeugstationen |
| Gliederung | keine |
| Elemente | Biegung (Anzahl, Biegelänge, Winkel), Teil wenden/drehen, Anschlag umstellen, Werkzeug-/Stationswechsel, Zudrücken (Falz), Radius in Schritten (Anzahl Hübe), Winkel prüfen |
| Regeln | Zeit je Biegung aus Handhabungsklasse × Faktor; Rüsten je Station; Presskraftprüfung `F ≈ k · Rm · s² · L / V` gegen die Presskraft des Arbeitsplatzes (Warnung) |
| Tabellen | Zeit je Biegung je Gewichts-/Längenklasse; Rüstzeit je Station; empfohlene Gesenkweite je Dicke |

### 3.7 Schweißen

| | |
|---|---|
| Kopf | Verfahren (Metall: MAG, MIG, WIG, Punkt, Bolzen; Kunststoff: Extrusions-, Heizelement-, Warmgasschweißen), Werkstoffgruppe, Zusatzwerkstoff, Schutzgas, Anzahl Einzelteile, Vorrichtung ja/nein, Gesamtgewicht, geforderte Bewertungsgruppe/Nachweis |
| Gliederung | Baugruppenschritt (Unterbaugruppe heften und schweißen) |
| Elemente | Teile einlegen/ausrichten, Heften (Anzahl Heftstellen), Naht (Art: Kehl-, Stumpf-, Ecknaht; a-Maß bzw. Dicke, Länge, Lagen, Position), Punkte (Anzahl), Bolzen (Anzahl), Vorwärmen, Richten, Verputzen/Schleifen (Länge), Beizen/Bürsten, Sichtprüfung |
| Regeln | Lichtbogenzeit `= Länge × Lagen / Schweißgeschwindigkeit`; Gesamtzeit über Einschaltdauer-Faktor je Verfahren und Position; Mengenergebnis Zusatz `= Nahtquerschnitt × Länge × Dichte / Ausbringung`, Gas `= Lichtbogenzeit × Durchfluss` |
| Tabellen | Schweißgeschwindigkeit je Verfahren × Nahtart × a-Maß/Dicke; Einschaltdauer; Planzeiten Heften, Schleifen |

### 3.8 Montieren

| | |
|---|---|
| Kopf | Anzahl Positionen (Vorschlag aus dem Baugruppenbaum der Kalkulation), Gewichtsklasse, Montageplatz (Handplatz, Vorrichtung, Hebezeug), Personenzahl |
| Gliederung | Montageschritt |
| Elemente | Teil bereitstellen und fügen, Schraubverbindung (Anzahl, mit/ohne Drehmoment), Einpressen (Buchse, Lager), Kleben/Dichten (Länge; Aushärten als Liegezeit, nicht als te), Nieten, Sichern, Kennzeichnen, Funktionsprüfung, Verpacken |
| Regeln | reine Planzeitrechnung: Zeit je Vorgang × Anzahl × Erschwernisfaktor (Zugänglichkeit, Gewicht); keine Maschinengrenzen; Personenzeit = Zeit × Personenzahl |
| Tabellen | Planzeiten je Vorgang und Größenklasse |

### 3.9 Spritzguss

| | |
|---|---|
| Kopf | Werkstoff, Teilgewicht, Kavitäten, Angussgewicht und Anteil Rückführung (zählt als Regenerat), größte Wanddicke, projizierte Fläche, Werkzeug (Betriebsmittel, Eigentum Kunde/eigen), Masterbatch-Anteil, Betriebsart (vollautomatisch, mit Entnahme, mit Einlegeteilen), Bedienanteil % |
| Gliederung | Zyklus |
| Elemente | Zyklusanteile: Schließen/Öffnen, Einspritzen, Nachdruck, Kühlen, Entformen/Entnahme, Einlegeteile; je Stück: Anguss trennen, Entgraten, Prüfen, Verpacken; je Los: Werkzeugwechsel, Material-/Farbwechsel mit Spülmenge, Anfahrausschuss |
| Regeln | Kühlzeit als Richtwert aus Wanddicke² und Werkstoff; `te = Zyklus / Kavitäten`; Zuhaltekraft `= projizierte Fläche × Forminnendruck` gegen den Arbeitsplatz; Mengenergebnis Material je Stück `= (Schussgewicht − rückgeführter Anguss) / Kavitäten`, Masterbatch anteilig; Personenzeit über Bedienanteil |
| Tabellen | Kühlzeitfaktor und Forminnendruck je Werkstoff; Trockenlaufzeit je Maschinengröße; Spülmengen |

### 3.10 Pulverbeschichten (Durchlaufanlage)

| | |
|---|---|
| Kopf | Teilmaß L × B × H bzw. Fläche, Gewicht, Teile je Gehänge und Gehängeabstand, Pulver/Farbton, Schichtdicke, Schichtaufbau (ein-/zweischichtig), Vorbehandlung, Maskierstellen, Anforderung (z. B. Gütegemeinschaft) |
| Gliederung | keine |
| Elemente | Aufhängen, Maskieren (Anzahl Stellen), Vorbehandlung und Trocknen (Durchlauf), Beschichten automatisch, Nachbeschichten von Hand, Einbrennen (Durchlauf), Abnehmen und Demaskieren, Schichtdicke prüfen, Verpacken; je Los: Farbwechsel |
| Regeln | Anlagenzeit je Teil `= Gehängeabstand / (Kettengeschwindigkeit × Teile je Gehänge)`; Personenzeit aus Aufhängen, Maskieren, Abnehmen; Mengenergebnis Pulver `= Fläche × Schichtdicke × Dichte / Auftragswirkungsgrad`; Prüfung Teilmaß gegen Durchlaufquerschnitt und Gehängelast |
| Tabellen | Planzeiten Aufhängen je Gewichtsklasse; Auftragswirkungsgrad; Farbwechselzeit |

Der Kostenbaustein „Pulverbeschichtung“ (Ausbau-Konzept Paket 4, €/m²) bleibt als Schnellweg; die Detailkalkulation
liefert die Zeiten, wenn im eigenen Haus beschichtet wird.

### 3.11 Plattenpressen

| | |
|---|---|
| Kopf | Werkstoff, Sorte/Farbe, Rezeptur (Anteile Neuware, Mahlgut, Masterbatch), Plattenformat L × B, Dicke, Dickenaufmaß und Besäumrand, Pressform (Betriebsmittel), Platten je Pressung (Etagen) |
| Gliederung | Pressung (Zyklus) |
| Elemente | Mischen und Einwiegen, Form füllen und verteilen, Aufheizen, Halten unter Druck, Kühlen unter Druck, Entformen, Besäumen, Dicke kalibrieren (Hobeln), Tempern, Prüfen und Kennzeichnen (Regenerat-Kennzeichnung); je Los: Formreinigung, Farb-/Sortenwechsel |
| Regeln | Heiz-, Halte- und Kühlzeit als Richtwert `min/mm Dicke` je Werkstoff; Belegungszeit der Presse je Platte `= Zyklus / Platten je Pressung`; Presszyklus ist Maschinenzeit ohne Person, Personenzeit nur für Füllen, Entformen, Nacharbeit; Mengenergebnis Einsatzgewicht `= (L + 2·Rand) × (B + 2·Rand) × (Dicke + Aufmaß) × Dichte`, aufgeteilt nach Rezeptur; Besäum- und Hobelabfall als Mahlgut-Rückführung; Prüfung Format und Druck gegen Presse und Form |
| Tabellen | Zeiten je mm Dicke je Werkstoff (Aufheizen, Halten, Kühlen); Aufmaße; Planzeiten Füllen/Entformen je Format |

### 3.12 Hobeln/Kalibrieren

Kalibrieren nach dem Pressen, Zwischenstärken aus der nächstdickeren Platte und Hobeln von Zuschnitten: Kopf, Elemente
und Regeln stehen in [Plattenbearbeitung](plattenbearbeitung.md), Abschnitt 4. Wird mit 5c Sägen gebaut.

## 4 Reihenfolge des Ausbaus

| Paket | Inhalt | Begründung |
|---|---|---|
| **5a Grundlage** | Technologie an Gruppe und Arbeitsplatz, `IDetailtechnologie`, generischer Kopf, Technologiewahl ohne Arbeitsplatz, getrennte Maschinen-/Personenzeit im Ergebnis, `richtwert`-Tabelle, KA11 je Technologie, Migration Drehen | behebt den Befund, ohne Formeln zu ändern |
| **5b Fräsen** (+ Bohren) | nach Ausbau-Konzept 3.9; Bohren fällt mit ab, weil es dieselben Elemente nutzt | Nutzerwunsch: noch Phase 1, gleich wichtig wie Drehen |
| 5c Sägen | Stangen- und Plattensäge, Plattenaufteilung | Voraussetzung für Zuschnitt im Angebot und für jedes Zerspanteil (Rohteil) |
| 5d Plattenpressen | mit Rezeptur und Mahlgut-Rückführung | Eigenhalbzeug ist Kern des Betriebs; liefert Herstellkosten der Platte |
| 5e Lasern, Kanten | Blech (Backlog 12) | zusammen sinnvoll, gemeinsame Kopfangaben Blech |
| 5f Schweißen, Montieren | mit Baugruppenbaum der Kalkulation | braucht Paket 4 (Baum) |
| 5g Spritzguss | mit Werkzeug aus Betriebsmitteln | braucht Betriebsmittel-Anbindung und Rezeptur |
| 5h Pulverbeschichten | Durchlaufanlage | Schnellweg über Kostenbaustein überbrückt bis dahin |

Paket 5 des Ausbau-Konzepts („Detailkalkulation Fräsen“) heißt damit neu **„Grundlage je Technologie + Fräsen“**
(5a + 5b); 5c–5h sind eigene Backlog-Einträge.

## 5 Migration der bestehenden Dreh-Detailkalkulation

1. **Code:** Die Dreh-Elemente und der heutige `Detailrechner` werden zum Baustein `drehen`; Summenbildung,
   Verteilzeit, Kalibrierfaktor und Meldungen wandern in den gemeinsamen Rahmen. Das Regelwerk des Drehens bleibt
   bei 2 – keine Formel ändert sich.
2. **Gespeicherte Details:** JSON ohne `technologie` wird beim Lesen als `drehen` verstanden; die Kopffelder
   `werkstoffgruppe`, `schneidstoff`, `ausgangsdurchmesserMm` werden in `werte`/`auswahl` abgebildet. Geschrieben wird
   nur noch das neue Format; eine Datenmigration wandelt bestehende Zeilen einmalig um (Prod ist leer, betroffen ist
   Dev).
3. **Vorbelegungen entfallen:** `Detailkopf` verliert die Vorgaben „P2“ und „HM“; fehlende Werkstoffgruppe oder
   fehlender Schneidstoff sind Fehler am Feld. Bestehende Details haben beide Werte gespeichert und rechnen weiter.
4. **Arbeitsplätze:** Datenmigration setzt die Technologie der vorhandenen Gruppen und Arbeitsplätze nicht
   automatisch aus dem Namen; Demodaten bekommen sie fest, eigene Arbeitsplätze zeigt CR01 mit Marke „Technologie
   fehlt“. Solange sie fehlt, verhält sich die Detailkalkulation wie „kein Arbeitsplatz“ (Technologie wählen),
   übernimmt aber die Maschinendaten.
5. **API:** `/detail/stamm` und `/detail/elementtypen` bleiben eine Version lang als Sicht auf `drehen` bestehen;
   neu `/detail/technologien` und `technologie` in `/detail/berechnen`.

## 6 Tests

- **Unverändertes Drehen:** Referenzsatz aus allen bestehenden Detailtests und den Demoteilen wird vor dem Umbau als
  Ergebnisdatei festgehalten; nach dem Umbau müssen te, tr, Rechenweg und Meldungen zeichengleich sein.
- **Lesen alter Daten:** gespeichertes JSON im alten Format (aus der Dev-Datenbank und den Datenbanktests) ergibt
  dasselbe Ergebnis; Schreiben und erneutes Lesen ist stabil.
- **Befund:** ohne Arbeitsplatz liefert die Beschreibung keine Vorbelegung und keine Drehfelder vor der
  Technologiewahl (Domain-Test auf leeren Kopf, E2E: Kacheln sichtbar, kein Feld „Ausgangs-Ø“); mit Fräs-Arbeitsplatz
  erscheint kein Drehelement in der Auswahl.
- **Vertrag je Technologie** (ein generischer Test über alle registrierten Bausteine): Kennung im Katalog;
  Feldschlüssel eindeutig und stabil; jedes Element hat Kürzel, Parameter mit Einheit und Grenzen; jede Tabelle hat
  Richtwerte mit Kennzeichnung; leerer Auftrag ergibt Fehler am Feld statt Ausnahme; Ergebnis nie negativ oder
  unendlich.
- **Je Technologie:** je Elementtyp ein von Hand gerechneter Referenzwert mit Rechenweg; FsCheck-Eigenschaften
  (Zeit monoton in Weg, Länge, Dicke, Anzahl; fallend in Geschwindigkeit; n Stück je Zyklus ⇒ Zeit je Stück = Zyklus/n;
  Mengenergebnis ≥ Fertiggewicht; Summe der Rezepturanteile = Einsatzgewicht).
- **Arbeitsplatzwechsel:** Technologie passt nicht → Detail bleibt erhalten, Warnung, keine stille Änderung.
- **Richtwerte:** Kennzeichnung und Übersteuerung je Tabelle (B6), „Stand von damals“ je Technologie; Host-Test
  Katalogabgleich Ressourcen ↔ Kalkulation.
- **Oberfläche:** Vitest für die generische Formularbildung aus der Beschreibung; E2E je Technologie ein Durchlauf;
  a11y und Visual hell/dunkel für Technologiewahl und je gebauter Technologie.

## 7 Fragen an den Nutzer (beantwortet: 1 und 3 nach Empfehlung)

1. **Mehrere Technologien je Arbeitsplatz?** *Empfehlung:* ja, als Liste mit Haupttechnologie (Dreh-Fräs-Zentrum,
   Stanz-Laser-Kombination, Handarbeitsplatz für Montieren und Schweißen). Ein Arbeitsgang rechnet trotzdem genau
   eine Technologie; kombinierte Bearbeitung wird über die gemeinsamen Elemente (Bohren, Gewinde) abgedeckt.
2. **Reihenfolge nach Fräsen:** *Empfehlung:* Sägen und Plattenpressen vor Blech (Lasern, Kanten), weil Zuschnitt
   und eigene Platten täglich gebraucht werden und die Plattenkosten in jede Kunststoff-Kalkulation eingehen;
   Schweißen/Montieren, Spritzguss und Pulverbeschichten danach.
3. **Maschinen- und Personenzeit getrennt führen?** *Empfehlung:* ja, schon in der Grundlage. Ohne die Trennung
   werden mannlose Zeiten (Pressen, Spritzguss, Durchlaufanlage) mit vollem Lohnsatz gerechnet und alle späteren
   Technologien müssten das Ergebnisformat noch einmal ändern. Für Drehen und Fräsen bleibt der Bedienanteil 100 %,
   das Ergebnis ändert sich nicht.

## 8 Stand der Umsetzung 5a

| Punkt | Umsetzung |
|---|---|
| Katalog | `Technologie.Alle` im Vertrag von `ressourcen`, zusätzlich `hobeln`; `sonstige` steht am Arbeitsplatz immer allein |
| Zuordnung | `arbeitsplatzgruppe.technologie` (Vorgabe, OP4A) und `arbeitsplatz.technologien` („drehen,fraesen“, erste = Haupttechnologie, CR02); leer = Vorgabe der Gruppe |
| Bestand | Migration setzt nur Gruppen, die genau wie eine Technologie heißen; Demodaten fest, sonst „Technologie fehlt“ in CR01 |
| Schnittstelle | wie 2.3, dazu `Zeitvorgaben` (welche der gemeinsamen Zeiten gelten), `PruefeKopf` und `TrenntPersonenzeit` |
| Rahmen | `Detailrechner.Rahmen`: Vorgaben mit Herkunft, Gliederung, Werkzeugwechsel, Summen, Kalibrierfaktor, Meldungen, Personenzeit |
| Personenzeit | `Elementzeiten.PersonenanteilTh` je Element; `Bedienanteil` im Ergebnis nur, wenn die Technologie trennt. Drehen trennt nicht: Übernehmen lässt den Bedienanteil des Arbeitsgangs stehen (z. B. 0,5 mit Stangenlader), Preise bleiben gleich |
| Speicherformat | `technologie`, `regelwerk`, `kopf.werte`, `kopf.auswahl`, `richtwertstand`; Altformat wird überall gelesen, Migration `Detailtechnologien` schreibt um (und zurück) |
| Richtwerte | `kalkulation.richtwert`, `GET/PUT /api/kalkulation/richtwerte`, KA11 zeigt die Auswahl „Tabelle“, sobald eine Technologie eigene Tabellen mitbringt |
| Unpassendes Detail | Warnung in KA02 und im Dialog; das Detail bleibt, bis neu gerechnet oder ausdrücklich entfernt wird |

Verschoben: Mengenergebnisse und Zeitbezug je Zyklus (mit der ersten Technologie, die sie braucht: 5c/5d), Arbeitsraumdaten (5b–5d), Technologie ohne
Gliederung (5c Sägen), Vorschlag der Werkstoffgruppe aus dem Werkstoff (Kalkulation Paket 3).

## 9 Stand der Umsetzung 5b (Fräsen, Bohren)

| Punkt | Umsetzung |
|---|---|
| Bausteine | `Fraestechnologie` und `Bohrtechnologie`, gemeinsamer Kopf `Spannkopf` (Rohteil, Fertigteil, Spannmittel, Belegung); Bohren, Senken, Reiben, Gewinde und Planzeit sind dieselben Elemente wie beim Drehen |
| Fertigteil L × B × H | über das Konzept hinaus, optional: Umfang, Tiefe, seitliches Aufmaß und Bohrtiefe kommen daraus, statt sie am Element einzugeben (B14) |
| Teile je Aufspannung | `Zuschnitte je Aufspannung × Teile je Zuschnitt`; Werkstückwechsel, Werkzeugwechsel und Schwenken verteilen sich darauf, Planfräsen des Zuschnitts auf die Teile je Zuschnitt |
| Vorschläge | `IDetailtechnologie.Vorschlag`: Werkstückwechsel aus dem Spannmittel, Bohren zusätzlich Positionieren und Handwechsel; Reihenfolge Eingabe, Arbeitsplatz, Richtwert, Standard, Herkunft sichtbar |
| Formeln | nach Ausbau-Konzept 3.9; Eintauchen auf einer 3°-Rampe mit halbem Vorschub; Schlichten der Wand in Umläufen bis 1,5 × Ø, Boden mit 0,6 × Ø; η = 0,8 |
| Grenzen | n max, größter Vorschub und Antriebsleistung begrenzen die Rechnung (Hinweis am Element), Leistung über einen kleineren Vorschub |
| Tabellen | Schnittwerte Fräsen für N1, N2, KW, KT neu angesetzt, neue Bearbeitung „Fräsen Schlichten“; Richtwerttabellen „Fräserklassen“ (Bezug Ø 12) und „Neben- und Wechselzeiten“ |
| Arbeitsraum | Arbeitsplatz: größter Vorschub, Verfahrwege X/Y/Z, Vakuumplatte L × B; Prüfung ist immer ein Hinweis |

Nicht enthalten: Gewindefräsen, Zentrieren und Aufbohren als eigene Elemente, Bohrbild als Baustein, Simultanbearbeitung mit 5 Achsen,
unterschiedliche Teilezahl je Aufspannung, Werkstückgewicht beim Bohren.
