# Konzept Kern-Datenmodell

Stand 21.12.2026. Umsetzungsvorlage für Backlog-Punkt 2b in zwei Paketen (A, B). Grundlage: fachliche
Anforderungen aus dem internen Wunschregister. Ziel ist das **Datenmodell**, nicht die
Fachfunktion: Lager, Einkauf, Pressauftrag, Planung mit Betriebsmitteln folgen später und dürfen dann keine
bestehende Tabelle mehr umbauen müssen. Wo „prüfen“ steht, zuerst mit einem kleinen Test absichern.

> **Nachtrag 21.12.2026 (Backlog 2d):** Das Modul Fertigungsplanung heißt jetzt `ressourcen` (Schema, Rechte,
> Vertrag `TwErp.Ressourcen.Contracts`); Paket B2 (Betriebsmittel, Energie) kommt dorthin. Die Plantafel wird ein
> eigenes Modul `plantafel` (Zielmodell), die Kapazitätswirkung der Betriebsmittel entsteht also dort über
> `IBetriebsmittelAuskunft`, nicht im selben Modul. Namen unten sind entsprechend nachgezogen.
>
> **Stand B2 (21.12.2026):** umgesetzt mit Abweichungen, siehe Backlog 2b und „Annahmen“: Energiepreise in eigener
> Transaktion OP4E statt in OP4A, Preis als Kernel-`Preis` (`energiepreis_euro` je Preismenge kWh/Wh), Dimension
> `Leistung` im Kern; Energiebedarf als jsonb am Arbeitsplatz; ein Arbeitsplatz je Betriebsmittel statt „passt auf“,
> noch ohne Zählerjournal; die Energie fließt noch nicht in den Stundensatz der Kalkulation.

## 1 Entscheidungen

| Thema | Entscheidung | Begründung |
|---|---|---|
| Mengen und Einheiten | Werttypen und Umrechnung im **Kern** (`TwErp.Kernel/Mengen`, persistenzfrei). Feste Einheiten sind ein Katalog im Code, keine Tabelle. | Jedes Modul rechnet mit Mengen; ein Vertrag je Modul wäre Umweg. Feste Einheiten ändern sich nie und brauchen keinen Mandantenbezug. |
| Werkstoff, Artikel, Charge | Neues Fachmodul **`material`** (Schema `material`) mit `TwErp.Material.Contracts`. | „Kern“ bleibt technisch (Mandant, Sicherheit, Mengen). Stammdaten mit Pflegeoberfläche sind ein Modul; Kalkulation, Fertigungsplanung, später Lager/Vertrieb lesen über Verträge. |
| Betriebsmittel | In **Ressourcen** (Schema `ressourcen`), Vertrag `IBetriebsmittelAuskunft`. | Betriebsmittel ist Ressource neben dem Arbeitsplatz: „passt auf“ braucht einen echten Fremdschlüssel auf den Arbeitsplatz, die Kapazitätswirkung entsteht in der Plantafel desselben Moduls. Ein eigenes Modul hätte nur Verträge in beide Richtungen. |
| Energie | Energiepreis je Träger mit Gültigkeit und Energiebedarf am Arbeitsplatz in **Ressourcen**; Stundensatz = Maschine + Energie + Lohn. | Der Stundensatz entsteht dort; der Preis wird einmal zentral gepflegt und wirkt auf alle Plätze. |
| Regenerat-Sperre | Regel als reine Funktion im Modul Material (`IRezyklatPruefung`); die **Vorgabe** (wer gesperrt ist) liefert der Aufrufer als Parameter. | Kunden gibt es erst mit BL 10. Die Regel ist fertig und getestet, bevor der erste Beleg sie braucht. |
| Regenerat-Herkunft | Nur **eigene Reste** (Säge-/Zuschnittreste, Anfahrware, Ausschuss). Keine Rücknahme von Kundenresten (Nutzer 21.12.), kein Kunden-Wareneingang, kein Herkunfts-Enum. Herkunft = Eltern-Chargen. | Einfaches Modell; die Idee „Rücknahme von Kundenresten“ entfällt. |
| Zahlen | Durchgehend `decimal`, intern ungerundet, Rundung nur bei Anzeige und Beleg. | Deckt sich mit BL 3 (Rechenkern). |
| Fremdbezüge | Zwischen Modulen nur fachliche Schlüssel (Artikelnummer, Chargennummer, Arbeitsplatznummer), keine Fremdschlüssel über Schemas. | Bestehende Regel aus `ENTWICKLUNG.md`. |

## 2 Mengeneinheiten (Kern)

### 2.1 Katalog fester Einheiten

Jede Dimension hat eine **kleinste Einheit**; der Faktor jeder Einheit dorthin ist eine **ganze Zahl**. Dadurch
gibt es keine periodischen Faktoren (1 min = 1/60 h entfällt) und Umrechnungen innerhalb einer Dimension sind exakt.

| Dimension | Kleinste Einheit | Einheiten (Faktor) | Nachkommastellen Anzeige |
|---|---|---|---|
| Anzahl | Stk | Stk (1) | 0 |
| Masse | g | g (1), kg (1 000), t (1 000 000) | g 1, kg 3, t 3 |
| Länge | mm | mm (1), cm (10), m (1 000) | mm 2, cm 1, m 3 |
| Fläche | mm² | mm² (1), cm² (100), m² (1 000 000) | m² 4 |
| Volumen | mm³ | mm³ (1), cm³ (1 000), l (1 000 000), m³ (10⁹) | l 3, m³ 6 |
| Zeit | s | s (1), min (60), h (3 600) | s 1, min 2, h 2 |
| Energie | Wh | Wh (1), kWh (1 000) | kWh 3 |

Kennungen sind stabil und ASCII (`STK`, `KG`, `G`, `T`, `M`, `MM`, `CM`, `M2`, `MM2`, `CM2`, `M3`, `MM3`, `CM3`,
`L`, `H`, `MIN`, `S`, `KWH`, `WH`); Anzeige mit Sonderzeichen (`m²`). Gespeichert wird immer die Kennung
(`varchar(8)`), nie ein Fremdschlüssel.

**Mandanteneigene Zähleinheiten** (Dimension Anzahl: Platte, Tafel, Stange, Karton, Gitterbox, KLT, Sack) liegen in
`kern.mengeneinheit` (Mandant, Kennung, Bezeichnung, gesperrt). Sie haben **keinen** festen Faktor; ihr Inhalt
kommt aus der Artikelumrechnung (1 Karton = 250 Stk, 1 Platte = 3,8125 m²). Kennung darf keine Katalogkennung
überdecken. Transaktion `CUNI` (Liste der festen Einheiten nur lesend, eigene Zähleinheiten pflegbar).

### 2.2 Typen (`TwErp.Kernel/Mengen`)

```csharp
public enum Dimension { Anzahl, Masse, Laenge, Flaeche, Volumen, Zeit, Energie }
public sealed record Einheit(string Kennung, string Anzeige, Dimension Dimension, long Faktor, int Nachkommastellen);
public readonly record struct Menge(decimal Wert, string Einheit);
public readonly record struct Preis(decimal Betrag, decimal Preismenge, string Einheit); // 12,50 € je 100 STK
public static class Einheiten { Finde(kennung), Alle, Umrechnen(Menge, zielKennung) }       // nur gleiche Dimension
public sealed record Artikelumrechnung(string Basiseinheit, IReadOnlyList<Bruecke> Bruecken);
public sealed record Bruecke(string Einheit, decimal Zaehler, decimal Nenner);            // Zaehler Einheit = Nenner Basiseinheit
public static class Umrechner { Ergebnis<Menge> Umrechnen(Menge, zielKennung, Artikelumrechnung?) }
```

- **Fest:** `wert × faktorVon ÷ faktorNach` – erst multiplizieren, dann teilen.
- **Artikelbezogen:** Brücken bilden einen **Stern um die Basiseinheit** des Artikels: höchstens eine Brücke je
  fremder Dimension bzw. je Zähleinheit, immer zur Basiseinheit. Weg: Quelle → (fest) → Brückeneinheit → Basis →
  Brückeneinheit → (fest) → Ziel. Der Stern schließt widersprüchliche Ringe (Stk↔kg, kg↔m², Stk↔m²) baulich aus.
- Brücken als **Bruch** (Zähler/Nenner), damit „3 Stk = 1 kg“ exakt bleibt.
- Fehlt eine Brücke, liefert der Umrechner einen Fehler mit Klartext („Für Artikel … fehlt die Umrechnung kg ↔ m²“),
  nie 0 und keine Ausnahme. Negative und Null-Faktoren sind bei der Pflege abgewiesen.
- `Preis.Je(Menge, Artikelumrechnung?)` rechnet den Betrag für eine Menge in beliebiger Einheit:
  `Betrag × Menge(in Preiseinheit) ÷ Preismenge`. Preismenge ist frei (> 0), üblich 1, 100, 1 000 – das ist die
  **Preiseinheit aus BL 3**; BL 3 nutzt diesen Typ, 2b ändert den Rechenkern nicht.

### 2.3 Genauigkeit

| Größe | Spalte | Regel |
|---|---|---|
| Menge | `numeric(18,6)` | ungerundet speichern; Anzeige nach Nachkommastellen der Einheit, kaufmännisch |
| Brücke Zähler, Nenner | `numeric(18,9)` | aus Geometrie berechnete Werte mit 9 Stellen |
| Dichte | `numeric(8,4)` in g/cm³ | 0,9300 (PE), 7,8500 (Stahl) |
| Maße L, B, d, Ø | `numeric(12,3)` in mm | |
| Preis Betrag | `numeric(18,6)` | Beträge erst im Beleg-/Ergebniswert auf 2 Stellen |
| Prozent | `numeric(7,4)` | Regeneratanteil, Lastfaktor |

Hin- und Rückrechnung muss bis auf 10⁻⁹ relativ übereinstimmen (Property-Test). Zähleinheiten (Dimension Anzahl)
runden bei Belegen auf ganze Stück; die Richtung (auf/ab) entscheidet der Beleg, nicht der Umrechner.

### 2.4 Rollen der Einheit am Artikel

| Rolle | Bedeutung | Beispiel Platte PE 1000, 3 050 × 1 250 × 20 | Beispiel Rundstahl Ø 40 |
|---|---|---|---|
| Basiseinheit | Bestand und Bewertung; unveränderlich, sobald Chargen existieren | kg | kg |
| Lagereinheit | Anzeige/Entnahme im Lager (Vorschlag) | Platte (= Stk) | m |
| Einkaufseinheit | Vorschlag Bestellung | – (Eigenfertigung) | kg |
| Verkaufseinheit | Vorschlag Angebot; Preis in jeder Einheit zulässig | Stk, m² oder kg | – |

Lager-, Einkaufs- und Verkaufseinheit sind **Vorschlagswerte** (drei Spalten am Artikel), keine eigene Logik. Jede
muss über die Artikelumrechnung zur Basiseinheit erreichbar sein (Prüfung beim Sichern).

## 3 Modul Material: Werkstoff, Halbzeug, Artikel

Projekt `src/Modules/Material/TwErp.Material` + `TwErp.Material.Contracts`, Kennung und Schema `material`,
`DependsOn: []`. Alle Tabellen mit `mandant_nummer`, `version` (Optimistic Concurrency), `[Protokolliert]`.

### 3.1 Werkstoff (`material.werkstoff`)

| Feld | Inhalt |
|---|---|
| `nummer` | fachlicher Schlüssel je Mandant, z. B. `1.0038`, `PE1000`, `PP-H` |
| `bezeichnung`, `kurzname` | „S235JR“, „PE-UHMW (PE 1000)“ |
| `art` | Enum: Stahl, Edelstahl, Aluminium, Buntmetall, Guss, Kunststoff, Sonstiges |
| `dichte_g_cm3` | Pflicht, > 0 |
| `zerspanungsgruppe` | Kennung der Schnittwerttabelle (P1–P4, M, K, N1–N3, S, H, KW, KT), optional |
| `norm`, `werkstoffnummer` | Freitext (EN 10025-2, 1.0038) |
| `gesperrt` | für neue Artikel nicht wählbar |

**Bezug zur Kalkulation:** Die Kalkulation behält ihren Katalog `Schnittwerte.Werkstoffgruppen` (kc, Faktoren) im
Code. Material führt dieselben Kennungen als Konstantenliste `Zerspanungsgruppen` in `TwErp.Material.Contracts`
(nur Kennung + Bezeichnung). Ein Test im Host-Testprojekt (kennt beide) prüft **Gleichheit der Kennungsmengen**.
Die Kalkulation schlägt später (BL 8) die Gruppe aus dem Werkstoff vor; in 2b ändert sich dort nichts.

### 3.2 Halbzeugform und Geometrie

Formen als Enum mit festen Maßfeldern (Code, keine Tabelle). Aus Form, Maßen und Dichte folgt das **Längen-,
Flächen- oder Stückgewicht** und damit die Brücke der Artikelumrechnung.

| Form | Maße (mm) | Querschnitt A (mm²) / Ableitung | Übliche Basis | Abgeleitete Brücken |
|---|---|---|---|---|
| StangeRund | Ø | π/4 · Ø² | kg | m (kg/m = A · ρ ÷ 1 000) |
| StangeSechskant | SW | √3/2 · SW² | kg | m |
| StangeVierkant / Flach | B, H | B · H | kg | m |
| Rohr | Ø außen, Wand | π · (Ø − s) · s | kg | m |
| RohrRechteck | B, H, Wand | 2 · s · (B + H − 2s) (ohne Eckradien) | kg | m |
| Profil | – | kg/m aus Normtabelle von Hand | kg | m (manuell) |
| Blech | Dicke; optional Tafel L × B | kg/m² = d · ρ | kg | m²; mit Tafelformat zusätzlich Tafel/Stk |
| Platte | Dicke; optional Format L × B | kg/m² = d · ρ | kg | m²; mit Format zusätzlich Platte/Stk |
| Granulat / Pulver | – | – | kg | optional Sack, l (Schüttdichte manuell) |
| Teil | – | Stückgewicht von Hand | Stk | kg |

Formeln mit ρ in g/cm³, Maßen in mm: `kg/m² = d × ρ` (20 mm × 0,93 = 18,6 kg/m²), `kg/m = A × ρ ÷ 1 000`,
`kg/Stk = L × B × d × ρ ÷ 10⁶`. Reine Funktionen in `Domain/Halbzeuggeometrie.cs`; Länge der Stange (Lagerlänge
6 000 mm) optional als Brücke „Stange“.

### 3.3 Artikel-Minimum (`material.artikel`, `material.artikel_einheit`)

Der Kern braucht den Artikel nur als **Träger von Einheit, Werkstoff, Form und Regenerat-Merkmal** – keine Preise,
Bestände, Lieferanten, Dispodaten, Stücklisten.

| Feld | Inhalt |
|---|---|
| `nummer`, `bezeichnung` | fachlicher Schlüssel je Mandant, nach dem Anlegen nicht änderbar |
| `art` | Rohstoff, Halbzeug, Eigenhalbzeug (selbst gepresst), Teil, Hilfsstoff (Pulverlack, Masterbatch) |
| `werkstoff_id` | optional (Hilfsstoffe ohne) |
| `form` + Maße | Enum aus 3.2; `mass_1…3`, `laenge`, `breite` (nullable, Bedeutung je Form) |
| `dichte_g_cm3` | optional, übersteuert die Werkstoffdichte (Rezeptur mit Additiv, Mahlgut) |
| `farbe`, `sorte` | Freitext; Sorte trägt die Kennzeichnung („REIN“, „RC Schwarz“, „RC Bunt“) |
| `rezyklat` | Enum: `Neuware` (0 %), `Rezyklat` (Anteil laut Charge), `Mahlgut` (immer 100 %) |
| `chargenpflichtig` | Standard: Kunststoff und Hilfsstoffe ja, Metall nein (ja, wenn 3.1 gefordert) |
| `basiseinheit`, `lagereinheit`, `einkaufseinheit`, `verkaufseinheit` | Kennungen |
| `gesperrt` | |

`artikel_einheit`: Artikel, Einheit, Zähler, Nenner, `herkunft` (`Berechnet` aus Geometrie | `Manuell`). Berechnete
Zeilen schreibt der Server beim Sichern neu (Dichte oder Maß geändert); manuelle bleiben. Sonderfall **Zuschnitt
und Reststück**: Artikel ohne festes Format (nur Dicke); das Stückgewicht kommt dann aus den Maßen an der Charge
(Abschnitt 4), nicht aus dem Artikel.

### 3.4 Regenerat-Merkmal und Sperrregel

- **Anteil in %** (0 = Neuware) steht an der **Charge**, nicht am Artikel. Der Artikel sagt nur, was erwartet wird;
  ein Artikel `Neuware` nimmt keine Charge mit Anteil > 0 an (Prüfung beim Anlegen der Charge, 400).
- **Herkunft** ist immer der eigene Betrieb: Die Eltern-Chargen (Platten, Lose, Anfahrware) zeigen, woraus das
  Mahlgut stammt. Es gibt kein Herkunftsfeld und keinen Kunden-Wareneingang.
- **Regel** (rein, `Rezyklatregel` in `Domain/Chargen.cs`):

```csharp
public enum Rezyklatvorgabe { Keine, KeinRezyklat }
public sealed record Rezyklatbefund(bool Zulaessig, decimal AnteilProzent, string? Grund, IReadOnlyList<string> Ursachen);
Rezyklatbefund Pruefe(Rezyklatvorgabe vorgabe, decimal anteilProzentDerCharge, IReadOnlyList<string> elternMitRezyklat);
```

  `KeinRezyklat` ⇒ zulässig nur bei Anteil = 0 (exakt, keine Bagatellgrenze – siehe offene Frage 1). `Ursachen`
  nennt die Chargennummern der Vorfahren mit Anteil > 0. Ausnahme mit Begründung ist Sache des späteren Belegs
  (Berechtigung `material.rezyklat.freigeben` wird jetzt schon angemeldet, aber noch von keinem Endpunkt benutzt).
- Die Sperre **je Kunde/Artikel/Lieferadresse** speichert das spätere Kundenmodul (BL 10) und ruft
  `IRezyklatPruefung` bei Reservierung, Zuschnitt, Kommissionierung und Lieferschein auf.

## 4 Chargen (Modul Material)

### 4.1 Modell

Eine Charge ist ein **Knoten**, jede Verwendung eine **Kante**. Alle Stufen nutzen dieselben zwei Tabellen; die
Stufe ist nur ein Merkmal. Der Kreislauf (Platte → Mahlgut → neue Pressung) ist kein Ring, weil jede Pressung und
jede Mahlgutcharge ein neuer Knoten ist.

```
Granulat-Charge ─┐
Masterbatch ─────┼─► Mischung ─► Pressung ─► Platte ─┬─► Zuschnitt ─► Fertigungslos (Bauteil)
Mahlgut-Charge ──┘                    ▲               └─► Reststück ─► Mahlgut-Charge ─┐
                                      └────────────────────────────────────────────────┘
Metall: Zukauf-Charge (Schmelze, 3.1) ─► Abschnitt/Reststück ─► Fertigungslos
```

`material.charge`

| Feld | Inhalt |
|---|---|
| `nummer` | eindeutig je Mandant; Vorschlag `JJ-NNNNNN` fortlaufend, frei überschreibbar |
| `artikel_id` | Fremdschlüssel im eigenen Schema |
| `stufe` | Zukauf, Mischung, Mahlgut, Pressung, Platte, Zuschnitt, Reststueck, Fertigungslos |
| `menge`, `einheit` | Ursprungsmenge bei Entstehung (keine Bestandsführung) |
| `masse_kg` | Masse bei Entstehung; Grundlage der Anteilsrechnung, Pflicht |
| `laenge_mm`, `breite_mm`, `dicke_mm` | optional; Platte, Zuschnitt, Reststück, Stangenabschnitt |
| `rezyklat_anteil_prozent` | gerechnet (4.2) oder bei Zukauf eingegeben |
| `entstanden_am`, `haltbar_bis` | Haltbarkeit für Pulverlack |
| `lieferant`, `lieferanten_charge`, `schmelze` | Freitext, nur Stufe Zukauf; Schmelze = Schmelzennummer des Zeugnisses |
| `status` | Frei, Gesperrt, Pruefung (Sperre vererbt sich **nicht** automatisch; Auskunft zeigt gesperrte Vorfahren) |
| `herkunftsbeleg` | Freitext „Art Nummer“ (später Fertigungsauftrag, Wareneingang) |

`material.chargenbezug` (Kante Eltern → Kind)

| Feld | Inhalt |
|---|---|
| `eltern_id`, `kind_id` | beide im selben Mandanten; eindeutig je Paar und `art` |
| `art` | `Einsatz` (Komponente geht ein), `Teilung` (Kind ist Teilmenge derselben Ware) |
| `menge`, `einheit` | verwendete Teilmenge der Eltern-Charge |
| `masse_kg` | dieselbe Teilmenge in kg (Anteilsrechnung) |
| `ueberbuchungsgrund` | Begründung, wenn die Eltern-Charge mit diesem Bezug überbucht ist (Regel 4), sonst leer |

### 4.2 Regeln

1. **Kein Ring:** Beim Anlegen eines Bezugs darf `eltern` kein Nachfahre von `kind` sein (Prüfung per rekursiver
   Abfrage, 400). Eltern ≠ Kind.
2. **Regeneratanteil** eines Kindes = Σ(masse_i × anteil_i) ÷ Σ masse_i über alle Eltern-Bezüge. Ausnahmen:
   Stufe **Mahlgut** ist immer 100 % (auch wenn die Eltern Neuware waren); **Teilung** erbt den Anteil unverändert;
   Stufe Zukauf ohne Eltern trägt den eingegebenen Wert (Standard 0).
3. Der Anteil wird beim Sichern **berechnet und gespeichert**; Eltern mit Kindern sind in Menge, Masse und Anteil
   nicht mehr änderbar (409), damit gespeicherte Werte nie veralten.
4. **Teilmengen (geändert mit R1, 22.12.2026):** Die Summe der Bezüge einer Eltern-Charge bleibt höchstens deren
   `masse_kg`; mehr nur mit Begründung (Messdifferenz), sonst 400 am Feld `eltern[i].ueberbuchungsgrund`. Die
   Eltern-Zeilen sind beim Sichern gesperrt (`FOR UPDATE`), gleichzeitige Verwendungen überbuchen nicht. Schon
   überbuchte Bezüge ohne Grund bleiben änderbar, solange sie nicht wachsen. Ist eine Folgecharge schwerer als ihr
   Einsatz, gibt es einen Hinweis. Liste und Charge zeigen „nicht verwendet“ (Entstehung − Verwendung); das ist kein
   Lagerbestand, den führt erst das Modul `lager`. Bis R1 galt: keine Prüfung, nur Hinweis.
5. Chargenpflicht folgt dem Artikel; Chargen für nicht chargenpflichtige Artikel sind erlaubt.

### 4.3 Genealogie

`WITH RECURSIVE` über `chargenbezug`, Tiefe begrenzt auf 50 Stufen, Ergebnis als flache Liste mit `stufe_nr`,
`pfad`, Bezugsmenge. Rückwärts („woraus besteht diese Charge?“, Zeugnisse der Vorfahren, Regenerat-Ursachen) und
vorwärts („wohin ging diese Charge?“, Reklamation/Rückruf). Die Kette wird bei Bedarf aufgelöst, nicht kopiert.
Die gleiche Logik liegt als reine Funktion über einer Kantenliste in `Domain/Genealogie.cs` (für Tests ohne
Datenbank); ein Datenbanktest vergleicht beide Ergebnisse.

### 4.4 Zeugnisse

`material.zeugnis`: `art` (W21, W22, A31, A32 nach EN 10204; Konformitaet für Lebensmittelkontakt), `nummer`,
`aussteller`, `datum`, `dokument` (Dateiname/Ablageschlüssel als Text, Upload später). `material.zeugnis_charge`
(n:m). Ein Zeugnis gilt für die zugeordnete Charge; die Auskunft „Zeugnisse einer Charge“ sammelt zusätzlich die
der Vorfahren (z. B. 3.1 der Zukauf-Charge für das Fertigungslos). Eigene Werkszeugnisse 2.1/3.1 für gepresste
Platten sind später ein erzeugtes Dokument; das Feld `art` trägt sie schon.

### 4.5 Jetzt gebaut und nur vorbereitet

| Jetzt (Paket B) | Nur vorbereitet (Felder da, keine Funktion) |
|---|---|
| Charge und Bezug anlegen/ändern/anzeigen, Regeln 4.2 | Bestand, Reservierung, Lagerplatz, Buchungen |
| Genealogie vorwärts/rückwärts, Verwendungsnachweis | automatische Chargen aus Wareneingang, Pressauftrag, Rückmeldung |
| Regeneratanteil rechnen, `IRezyklatPruefung` | Kundensperre und Prüfung im Beleg, Ausnahme mit Freigabe |
| Zeugnis mit Zuordnung | Dokument-Upload, Zeugnis am Lieferschein, eigene 3.1 |
| Schmelze und Lieferantencharge als Felder | EN 1090: Nahtzuordnung, WPS, Schweißer (Phase 3–4) |
| Maße am Reststück | Restpostenliste, Reststück-Vorschlag bei Entnahme, Etikett |

## 5 Betriebsmittel (Modul Ressourcen)

`ressourcen.betriebsmittel`

| Feld | Inhalt |
|---|---|
| `nummer`, `bezeichnung` | fachlicher Schlüssel je Mandant |
| `art` | Spritzgiesswerkzeug, Pressform, Gehaenge, Vorrichtung, Biegewerkzeug, Peripherie (Trockner, Temperiergerät, Dosiergerät, Silo), Pruefmittel |
| `eigentum` | Eigen, Kunde; bei Kunde `eigentuemer` (Text, später Kundennummer) und `kundenkennzeichnung` |
| `anzahl` | gleichartige Stücke im Bestand (Gehänge 40 Stk; Werkzeug 1) |
| `status` | Verfuegbar, ImEinsatz, Wartung, Extern, Gesperrt, Bemusterung |
| `lagerort` | Freitext |
| `zaehler_art` | Keiner, Schuss, Pressung, Einsatz, Zyklus |
| `zaehlerstand`, `zaehler_bei_letzter_wartung` | `bigint` |
| `wartung_intervall_zaehler` | z. B. 50 000 Schuss; leer = kein Zählerintervall |
| `wartung_intervall_tage`, `letzte_wartung_am` | Kalenderintervall; Prüfmittel: Kalibrierfrist |
| `merkmale` | jsonb, je Art frei (Kavitäten gesamt/aktiv, Teil-/Angussgewicht, Nutzmaß L × B, max. Dicke, Tragkraft, Schließkraftbedarf); typisierte Auswertung erst mit dem Fachbaustein |
| `anschaffungswert_euro` | Feldberechtigung `ressourcen.saetze.sehen`; Umlage erst in BL 3 |

`ressourcen.betriebsmittel_arbeitsplatz` („passt auf“): Betriebsmittel, Arbeitsplatz (FK), optional
`referenz_zykluszeit_s`, `bemerkung`. Leere Liste = keine Einschränkung.

`ressourcen.betriebsmittel_zaehlerbuchung` (Journal): Zeitpunkt, `delta`, `stand_danach`, Art
(Einsatz, Korrektur, Wartung), `beleg` (Text), Benutzer. Der Zählerstand ändert sich **nur** über Buchungen in
derselben Transaktion; Wartung setzt `zaehler_bei_letzter_wartung` und `letzte_wartung_am`.

Abgeleitet (reine Funktion `Wartungsstand`): `Faellig`, wenn `zaehlerstand − zaehler_bei_letzter_wartung ≥
Intervall` oder Kalenderfrist überschritten; `BaldFaellig` ab 90 %. Überfällige Prüfmittel gelten als gesperrt
(Auskunft `Einsetzbar = false`), der Status bleibt unverändert.

**Kapazitätswirkung (später, Plantafel BL 13):** Ein Vorgang braucht Arbeitsplatz **und** Betriebsmittel; belegbar
sind höchstens `anzahl` gleichzeitig; Wartungsfälligkeit erzeugt ein Sperrfenster. In 2b entstehen dafür keine
Tabellen – Vorgänge gibt es noch nicht. Die Kalkulation verweist später über die Betriebsmittelnummer.

Vertrag (`TwErp.Ressourcen.Contracts`):

```csharp
public sealed record BetriebsmittelInfo(string Nummer, string Bezeichnung, string Art, string Eigentum, int Anzahl,
    string Status, bool Einsetzbar, string Wartung, long? Zaehlerstand, IReadOnlyList<string> Arbeitsplaetze,
    IReadOnlyDictionary<string, decimal> Merkmale);
public interface IBetriebsmittelAuskunft {
    Task<IReadOnlyList<BetriebsmittelInfo>> AlleAsync(string? art = null, CancellationToken ct = default);
    Task<IReadOnlyDictionary<string, BetriebsmittelInfo>> LesenAsync(IEnumerable<string> nummern, CancellationToken ct = default);
    Task<IReadOnlyList<BetriebsmittelInfo>> FuerArbeitsplatzAsync(string arbeitsplatznummer, CancellationToken ct = default);
}
```

Oberfläche: `CF01/CF02/CF03` (Betriebsmittel anlegen/ändern/anzeigen, Abschnitte Stamm, passt auf, Zähler,
Änderungen), Zählerbuchung als Knopf in CF02. Berechtigungen `ressourcen.betriebsmittel.sehen|anlegen|
aendern|loeschen`, `ressourcen.betriebsmittel.buchen`.

## 6 Kostenart Energie (Modul Ressourcen)

- `ressourcen.energiepreis`: `traeger` (Strom, Gas, Druckluft), `gueltig_ab`, `preis_euro_je_kwh`
  (`numeric(10,6)`). Gültig ist der jüngste Eintrag mit `gueltig_ab ≤ Stichtag`. Pflege in OP4A (neuer Abschnitt
  „Energiepreise“), Feldrecht `saetze.sehen`.
- Arbeitsplatz erhält: `energietraeger` (nullable), `anschlussleistung_kw`, `lastfaktor_prozent`
  (mittlere Auslastung der Anschlussleistung, Standard 100) und `energie_kwh_je_zyklus` (optional; Pressung,
  Ofenfüllung). **Nicht** das bestehende `antriebsleistung_kw` verwenden – das ist die Spindelleistung der
  Detailkalkulation.
- Rechnung (reine Funktion `Energiesatz`):
  `Energiesatz €/h = Anschlussleistung kW × Lastfaktor × Preis €/kWh`;
  `Energie je Zyklus € = kWh je Zyklus × Preis`;
  `Stundensatz gesamt = Maschinenstundensatz (ohne Energie) + Energiesatz + Lohnstundensatz`.
- **Bestandsdaten:** `energietraeger = null` ⇒ Energiesatz 0, Energie steckt wie bisher im Maschinenstundensatz.
  Die Migration ändert keinen Satz und keine gesicherte Kalkulation. Wer Energie getrennt führen will, trägt
  Träger und Leistung ein und senkt den Maschinensatz von Hand (Hinweis in CR02).
- Vertrag: `ArbeitsplatzInfo` bekommt `EnergiesatzEuro` (Standard 0) und `EnergieEuroJeZyklus` (nullable);
  `StundensatzEuro` enthält den Energiesatz bereits. Die Kalkulation zieht damit ohne Codeänderung den neuen Satz
  für **neue** Arbeitsgänge; bestehende behalten ihren gespeicherten Satz (heutige Regel). Die Aufteilung
  Maschine/Energie/Lohn im Ergebnis und Energie je Pressung als Kostenzeile folgen mit BL 3 und dem Baustein
  „Platte pressen“.
- CR02 zeigt die Zerlegung des Satzes und „Preisstand vom …“.

## 7 Modulzuschnitt, Verträge, Architekturtests

| Baustein | Projekt / Schema | Abhängigkeiten |
|---|---|---|
| Mengen, Einheitenkatalog, Umrechner, Preis | `TwErp.Kernel/Mengen` | keine |
| Eigene Zähleinheiten | `TwErp.Kernel.Data`, `kern.mengeneinheit` (KernDbContext), API `/api/system/mengeneinheiten` | Kern |
| Werkstoff, Artikel, Charge, Zeugnis | `TwErp.Material`, Schema `material`, API `/api/material` | Kern |
| Verträge Material | `TwErp.Material.Contracts` | höchstens `TwErp.Kernel` |
| Betriebsmittel, Energie | `TwErp.Ressourcen`, Schema `ressourcen` | Kern |

Verträge `TwErp.Material.Contracts`:

```csharp
public sealed record WerkstoffInfo(string Nummer, string Bezeichnung, string Art, decimal DichteGcm3, string? Zerspanungsgruppe, bool Gesperrt);
public sealed record ArtikelInfo(string Nummer, string Bezeichnung, string Art, string? Werkstoff, string Form,
    decimal DichteGcm3, string Rezyklat, bool Chargenpflichtig, Artikelumrechnung Umrechnung,
    string Lagereinheit, string? Einkaufseinheit, string? Verkaufseinheit, bool Gesperrt);
public sealed record ChargeInfo(string Nummer, string Artikel, string Stufe, Menge Menge, decimal MasseKg,
    decimal RezyklatAnteilProzent, string Status, string? Schmelze);
public sealed record Chargenknoten(ChargeInfo Charge, int Ebene, string? UeberCharge, Menge? Bezugsmenge);
public interface IWerkstoffAuskunft { AlleAsync(); LesenAsync(nummern); }
public interface IArtikelAuskunft   { LesenAsync(nummern); SucheAsync(text, max); }
public interface IChargenAuskunft   { LesenAsync(nummern); VorfahrenAsync(nummer); NachfahrenAsync(nummer); ZeugnisseAsync(nummer); }
public interface IRezyklatPruefung  { Task<Rezyklatbefund> PruefeAsync(string chargennummer, Rezyklatvorgabe vorgabe, CancellationToken ct); }
public static class Zerspanungsgruppen { public static IReadOnlyList<(string Kennung, string Bezeichnung)> Alle; }
```

**Abhängigkeitsregeln:** Material kennt kein anderes Fachmodul. Kalkulation und Fertigungsplanung dürfen
`TwErp.Material.Contracts` referenzieren, lösen die Dienste aber optional auf (`GetService`). Fertigungsplanung
referenziert Material in 2b nicht.

**Auswirkung auf die Kalkulation:** Heute ist Material ein Betrag (`MaterialeinzelkostenJeStueck`) plus Freitext
(`MaterialHinweis`). Das bleibt in 2b **unverändert**; keine Migration im Schema `kalkulation`. Die strukturierte
Materialposition (Artikel, Rohteil, Menge mit Einheit, Preis je Preiseinheit, Verschnitt) baut BL 8 auf
`IArtikelAuskunft` und `Umrechner`; der Freitext bleibt dann als Altbestand lesbar.

**Migrationen:** `kern` +1 (`mengeneinheit`), `material` neu (Erstmigration, Reihenfolge kern → benutzer →
material → übrige), `ressourcen` +1 je Paket-B-Teil (Betriebsmittel; Energie mit Standardwerten null).
Migrationsbefehl und Bundle in `ENTWICKLUNG.md` um den Kontext `MaterialDbContext` ergänzen.

**Architekturtests** (`tests/TwErp.ArchitectureTests`):

- `Fachmodulnamen` + Material, `Vertragsnamen` + `TwErp.Material.Contracts`, `DbContexte` + Material
  (damit greifen Schema-, Migrations-, Persistenzfreiheits- und Endpunktschutz-Tests automatisch).
- Neu: `Material_kennt_kein_anderes_Fachmodul`; `Mengen_im_Kern_sind_persistenzfrei_und_ohne_double`
  (kein `double`/`float` in `TwErp.Kernel.Mengen`); `Einheitenkatalog_hat_eindeutige_Kennungen_und_ganze_Faktoren`.
- Host-Tests: `Zerspanungsgruppen_stimmen_mit_Schnittwerttabelle_ueberein`.

**Berechtigungen** (Manifest Material): `material.werkstoff.*`, `material.artikel.*`, `material.charge.*`
(je `sehen|anlegen|aendern|loeschen`), `material.zeugnis.sehen|aendern`, `material.rezyklat.freigeben`; Kern:
`system.mengeneinheit.sehen|aendern`. Rollen: Administrator alles; Kalkulator und Arbeitsvorbereitung Stammdaten
pflegen, Chargen sehen/anlegen; Vertrieb, Werker, Nur lesen `sehen`.

**Oberfläche** nach bestehendem Muster (Liste + Formular, Abschnitt „Änderungen“), Launchpad-Gruppe „Material“:
`CUNI` Einheiten, `MW01/MW02` Werkstoff, `MM01/MM02/MM03` Artikel (mit Umrechnungstabelle und Proberechner),
`MSC1/MSC2/MSC3` Charge, `MB56` Chargenverwendungsnachweis (Baum vorwärts/rückwärts, Regenerat-Kennzeichen).

**Demodaten Mandant 900:** Werkstoffe S235JR, C45, 1.4301, AlMgSi1, PE 1000, PE 500, PP-H; Artikel Rundstahl
Ø 40 C45, Blech S235 3 mm (Tafel 3 000 × 1 500), Platte PE 1000 natur REIN 20 mm (3 050 × 1 250), Platte PE 500
RC Schwarz 20 mm, Granulat PE 1000 natur, Masterbatch schwarz, Mahlgut PE 500 bunt, Pulverlack RAL 7016;
Chargenkette Granulat + Mahlgut → Pressung → 2 Platten → Zuschnitt + Reststück → Mahlgut → zweite Pressung;
Zukauf-Charge C45 mit Schmelze und Zeugnis 3.1; Betriebsmittel Pressform, Spritzgießwerkzeug (Kunde, Schusszähler
kurz vor Wartung), Gehänge 40 Stk, Messschieber (Kalibrierfrist); Energiepreis Strom und Gas.

## 8 Umsetzung in Paketen

### Paket A – Mengen, Werkstoff, Artikel

1. `TwErp.Kernel/Mengen` (Katalog, `Menge`, `Preis`, `Umrechner`) + `kern.mengeneinheit` + API + `CUNI`.
2. Modul Material: Gerüst, Manifest, DbContext, Werkstoff, Halbzeuggeometrie, Artikel mit Umrechnung, Verträge
   `IWerkstoffAuskunft`, `IArtikelAuskunft`, Demodaten, `MW01/02`, `MM01–03`.
3. Architekturtests und `ENTWICKLUNG.md`.

Abnahme:

- Platte PE 1000, 3 050 × 1 250 × 20, ρ 0,93: 1 Platte = 3,8125 m² = 70,9125 kg; 1 m² = 18,6 kg.
- Rundstahl Ø 40, ρ 7,85: 9,8646 kg/m (auf 4 Stellen); 6 m-Stange = 59,188 kg.
- Preis 12,50 € je 100 Stk, Menge 250 Stk ⇒ 31,25 €; Preis 3,20 €/kg, Menge 2 Platten ⇒ 453,84 €.
- Fehlende Brücke liefert Klartextfehler; Basiseinheit nach erster Charge nicht änderbar (Paket B schärft das).
- Dichte am Werkstoff ändern ⇒ berechnete Brücken der Artikel ohne eigene Dichte stimmen nach dem Sichern.

Tests:

- **Property (FsCheck):** Hin- und Rückrechnung a → b → a gleich bis 10⁻⁹ relativ, für alle Paare einer Dimension
  und über Brücken; Umrechnung ist linear (`f(x + y) = f(x) + f(y)`, `f(k·x) = k·f(x)`); Transitivität
  (a → b → c = a → c); Monotonie; `Preis.Je` unabhängig von der Einheit der Menge (2 Platten = 141,825 kg gleicher
  Betrag); Geometrie: Masse wächst monoton mit jedem Maß und linear mit Dichte und Länge; Rohr mit Wand = Ø/2
  gleich Rundstange.
- Beispiele oben als Referenztests; Validierung (Faktor ≤ 0, doppelte Brücke, unbekannte Kennung, Kennung
  überdeckt Katalog).
- Datenbank- und API-Tests nach Muster Ressourcen (Mandantentrennung, 409 bei veralteter Version,
  Löschen in Verwendung, Berechtigung an jedem Endpunkt), E2E je Transaktion, Mutationsziel `Kernel/Mengen` ≥ 90 %.

### Paket B – Chargen, Betriebsmittel, Energie (zwei Commits möglich: B1 Chargen, B2 Betriebsmittel + Energie)

1. Charge, Bezug, Zeugnis, Regeln, Genealogie, `IChargenAuskunft`, `IRezyklatPruefung`, `MSC1–3`, `MB56`.
2. Betriebsmittel mit „passt auf“, Zählerjournal, Wartungsstand, `IBetriebsmittelAuskunft`, `CF01–03`.
3. Energiepreis, Felder am Arbeitsplatz, `Energiesatz`, Erweiterung `ArbeitsplatzInfo`, OP4A/CR02.

Abnahme:

- Demokette: Rückwärts vom Zuschnitt erscheinen Platte, Pressung, Granulat, Mahlgut; vorwärts vom Granulat alle
  Nachfahren einschließlich zweiter Pressung über das Mahlgut.
- Pressung aus 80 kg Neuware + 20 kg Mahlgut ⇒ 20 %; Zuschnitt daraus 20 %; Mahlgut aus reiner Neuware-Platte
  ⇒ 100 %; `KeinRezyklat` weist Zuschnitt ab und nennt die Mahlgutcharge als Ursache; Neuware-Kette zulässig.
- Bezug, der einen Ring schließen würde ⇒ 400; Eltern mit Kindern ändern ⇒ 409.
- Fertigungslos aus C45-Charge zeigt das 3.1-Zeugnis der Zukauf-Charge.
- Werkzeug mit Intervall 50 000: Buchung auf 50 000 ⇒ `Faellig`; Wartung buchen ⇒ nicht fällig; Stand nur über
  Journal änderbar; überfälliges Prüfmittel `Einsetzbar = false`.
- Arbeitsplatz 40 kW, Lastfaktor 60 %, Strom 0,28 €/kWh ⇒ Energiesatz 6,72 €/h; neuer Preis ab Stichtag ändert den
  Satz neuer Arbeitsgänge, gesicherte Kalkulationen bleiben; Platz ohne Träger ⇒ Satz wie vor der Migration.

Stand B1 (21.12.2026, umgesetzt) – Abweichungen: Status nur frei/gesperrt (gesperrt mit Grund, vererbt sich nicht);
neue Chargen nur für chargenpflichtige Artikel; der Abnehmer ist ein record-Parameter (`Abnehmer`,
`Rezyklatvorgabe`), das Kundenmodul füllt ihn später; „kein Regenerat“ sperrt zusätzlich Artikel mit Kennzeichen
Regenerat/Mahlgut in der Kette, auch bei 0 %; Recht `material.rezyklat.pruefen` statt `.freigeben` (die Ausnahme kommt mit
dem ersten Beleg); Sorte „REIN“ muss Neuware sein; MB56 ohne eigene Kachel (Launchpad 1707 × 960).

Tests:

- **Genealogie (Property, zufällige azyklische Graphen):** Vorfahren und Nachfahren sind zueinander invers
  (b ∈ Nachfahren(a) ⇔ a ∈ Vorfahren(b)); keine Charge ist ihr eigener Vorfahre; Ergebnis unabhängig von der
  Einfügereihenfolge; SQL-Abfrage = reine Funktion (Datenbanktest); Tiefe 50 wird sauber gemeldet.
- **Regenerat (Property):** Anteil immer in [0, 100]; nur Neuware-Vorfahren ⇒ exakt 0; Anteil Kind liegt zwischen
  Minimum und Maximum der Eltern (außer Mahlgut = 100); Teilung erhält den Anteil; `KeinRezyklat` zulässig ⇔
  kein Vorfahre der Stufe Mahlgut und kein Zukauf mit Anteil > 0.
- Zähler: Stand = Summe der Journal-Deltas (Property); Wartungsstand an den Grenzen (89 %, 90 %, 100 %).
- Energie: Preisfindung am Stichtag (vor erstem Eintrag ⇒ Fehlerhinweis, Satz 0), Zerlegung = Summe.
- Mandantentrennung aller neuen Tabellen, Visual-/E2E-Tests je Transaktion, Mutationsziel Domain ≥ 90 %.

### Ausdrücklich nicht in 2b

Lagerbuchungen und Bestand (je Charge nur „nicht verwendet“ aus den Bezügen, seit R1), Lagerplätze, Inventur; Einkauf, Lieferanten,
Lieferantenpreise, Wareneingang; MRP/Disposition, Mindestbestände; Rezepturen und Farbmischung (eigener Punkt,
baut auf Artikel + Bezug `Einsatz` auf); Stücklisten; Kundensperre am Kunden und Prüfung im Beleg; Etiketten und
Scan; Dokument-Upload; Plantafelwirkung der Betriebsmittel, Werkzeugversionen, Einstellblätter, Werkzeugprojekt;
Bewertung zu Herstellkosten, Kuppelprodukte; Änderungen am Rechenkern (BL 3) und an der Materialposition (BL 8);
Maschinenanbindung; Rücknahme von Kundenresten (entfällt).

## 9 Festlegungen (21.12.2026)

1. **Direkt rückgeführter Anguss** zählt als recycelte Ware: jede Mahlgut-/Anguss-Zugabe, Grenze exakt 0 %.
2. **Gewicht** von Platten und Zuschnitten wird **rechnerisch** geführt (Maß × Dichte); `masse_kg` an der
   Charge darf ein Wiegeergebnis aufnehmen, ist aber nicht der Regelfall.
3. **Chargenpflicht bei Metall nur, wenn gefordert** (z. B. Zeugnis 3.1) – Schalter je Artikel; keine
   grundsätzliche Schmelzführung.
