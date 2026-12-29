# Konzept Verkaufspreise (`preise`)

Stand 23.12.2026. Fragen in Abschnitt 13 entschieden, Pakete 1 und 2 gebaut (Stand und Annahmen im [Backlog](../BACKLOG.md#annahmen)). Grundlage: Zielmodell in [ARCHITEKTUR](../ARCHITEKTUR.md) (Zeile `preise`, Schicht 2), Leitplanken B5, B6, B7,
B14, F7, F8, F9, F15, F16, T2, T12, Q5, Backlog 2e.12, Konzepte [Partner](partner.md), [Kalkulation Ausbau](kalkulation-ausbau.md) (6.2, 6.3),
[Platten](plattenbearbeitung.md), [Artikelanlage](artikelanlage.md), [Automatisierung](automatisierung.md) (Zeilen 4, 16), [Angebot](angebot.md).

## 1 Ziel und Ist-Stand

Ein Ort für jeden Verkaufspreis, der nicht aus einer Kalkulation kommt, und eine Auskunft, die zu Kunde, Artikel oder Zuschnitt, Menge und Stichtag **einen** Preis
mit Herkunft liefert. Heute gibt es das nicht:

| Stelle heute | Stand im Code | Folge |
|---|---|---|
| Verkaufspreis für Platten, Zuschnitte, Standardartikel | fehlt; `material` führt keine Preise | Vertrieb rechnet Zuschnitte von Hand |
| Kundenpreisblatt | fehlt; `partner` verweist auf `preise` | Vereinbarung liegt als Datei, niemand erzwingt sie |
| Mindermenge, Mindestauftragswert, Zuschläge im Verkauf | fehlt; Mindestpreis gibt es nur bei Fremdleistungen (KA12, Einkaufsseite) | – |
| Richtpreis Material (KA13) | ein Wert je Werkstoff in €/kg mit Stand, ohne Gültigkeit und Historie; im Code als Übergang „bis zum Modul Preise“ vermerkt | kein Preis je Sorte, Form, Dicke oder Kunde |
| Preis eines Zeichnungsteils | Staffelpreise der freigegebenen Kalkulationsversion (`IKalkulationAuskunft`) | bleibt so; nach dem Auftrag merkt sich niemand, was vereinbart wurde |
| Rundung auf Cent | `Rechenkern.Cent` in `kalkulation` (kaufmännisch, von null weg) | jedes weitere Modul müsste sie nachbauen |

**Handgriffe, die entfallen (B14):** Gewicht und Preis eines Zuschnitts ausrechnen; im Ordner nach dem Preisblatt des Kunden suchen; prüfen, ob es noch gilt;
Mindermengenzuschlag von Hand dazuschreiben; Preisliste Zeile für Zeile um einen Prozentsatz anheben; beim Wiederholteil den letzten vereinbarten Preis suchen.

## 2 Abgrenzung

- **Kalkulation rechnet, `preise` merkt und findet.** Der Preis eines Zeichnungsteils entsteht in `kalkulation` (Schema, Staffel, Freigabe). `preise` rechnet ihn
  nicht nach und kennt weder Herstellkosten noch Preisgrenze. `preise` darf `kalkulation` nicht kennen (Schicht 2 unter 3); die Richtung ist umgekehrt.
- **Vereinbarter Preis:** Wird ein Angebot angenommen, schreibt `angebot` den Preis je Kunde, Artikel und Index als Vereinbarung nach `preise` (Vorschlag, bestätigen).
  Die Herkunft (Angebot, Kalkulation mit Version) steht als Text und fachlicher Schlüssel in der Zeile, nicht als Verweis.
- **Einsatzmaterial:** Die Preisart für Material in der Bearbeitung (eigene Platte als Rohteil, zugekaufter Werkstoff nach Richtpreis) zieht von KA13 hierher (Paket 4).
  Sie ist getrennt vom Verkaufspreis desselben Halbzeugs und kann je Kunde abweichen.
- **Nicht hier:** Einkaufskonditionen und Lieferantenpreise (`einkauf`), Fremdleistungspreise (KA12 bleibt in `kalkulation`, später `einkauf`), Stundensätze
  (`ressourcen`), Zuschlagssätze des Schemas (`kalkulation`), Zahlungs- und Lieferbedingungen samt Skonto und der Betrag des Mindestauftragswerts (`partner`; `preise` rechnet nur damit, Abschnitt 7), Steuer (Beleg; fachkundig zu prüfen).
- **Kundengruppen und Rabattgruppen** sind nicht vorgesehen: Es gibt Standard und Kunde. Eine Gruppe käme erst, wenn mehrere Kunden dauerhaft dasselbe Blatt haben.
- **Währung:** eine Liste hat eine Währung; umgerechnet wird nicht. Fremdwährung ist erst mit einem Kursmodell möglich.

## 3 Datenmodell

Schema `preise`, alle Entitäten mandanteneigen und protokolliert (T9, T13). Bezüge über Partnernummer, Artikelnummer, Werkstoffkennung (T5).

| Objekt | Inhalt |
|---|---|
| **Preisliste** (eine Zeile je Version) | Nummer (Kreis `preise.liste`), Version, Bezeichnung, **Preisart** (Verkauf, Einsatzmaterial), **Geltung** (Standard oder Kunde mit Partnernummer), Währung, gültig ab, gültig bis (leer = offen), Status, Verweis auf das Original im `dms`, Bemerkung, freigegeben von/am |
| **Preiszeile** | Schlüssel **Artikel** (Artikelnummer, optional Index) oder **Preisgruppe** (Werkstoff, Sorte, Form, optional Farbe und Oberfläche, Dicke von–bis in mm); Basis (je kg, m², m, Stück); Preis als `Preis` des Kerns (Betrag, Preismenge, Einheit); Mindestpreis je Position (optional); Bemerkung |
| **Staffelstufe** | ab Menge (in der Einheit der Basis, erste Stufe ab 0, höchstens 10), Preis. Der Preis der erreichten Stufe gilt für die ganze Menge – dieselbe Regel wie `Fremdstaffel` in KA12 |
| **Vereinbarung** | Kunde, Artikel, Index, Staffelstufen mit Preiseinheit, gültig ab/bis, Herkunft (Belegart, Nummer, Version), optional Materialgewicht je Stück und Basispreis für eine Gleitklausel (Abschnitt 7) |
| **Regel** | Art aus festem Katalog (Abschnitt 7), Geltung (Standard, Kunde, Preisgruppe), Wert, gültig ab/bis, „im Beleg ausweisen“ |
| **Einstellung** | eine Zeile je Mandant: Rundungsstufe, Vorwarnzeit vor Ablauf, Verhalten bei abgelaufenem Kundenblatt |

**Status der Liste:** Entwurf → Freigegeben → Abgelöst; Zurückgezogen (mit Grund). Eine freigegebene Version ist unveränderlich (409); geändert wird über eine neue
Version, die als Kopie beginnt. „Gültig“ ist kein Status, sondern Freigegeben **und** Stichtag im Zeitraum. Je Geltung und Preisart dürfen sich die Zeiträume zweier
freigegebener Listen überschneiden; dann gewinnt die mit dem späteren Gültig-ab (so ersetzt eine Sonderliste vorübergehend das Jahresblatt, ohne es zu beenden).

**Preisgruppe:** Werkstoff + Sorte + Form sind der in der Artikelanlage vorgesehene Schlüssel; die Dicke ist ein Bereich, weil dicke Platten je kg teurer sind.
`ArtikelInfo` liefert die Sorte heute nicht – der Vertrag von `material` wird in Paket 1 um Sorte, Form und Nenndicke ergänzt.

**Modulgrenzen und Verträge**

| Richtung | Vertrag | Inhalt |
|---|---|---|
| `preise` bietet | A `IPreisAuskunft` | `PreisAsync(Preisanfrage)` → `Preisergebnis`; `BelegregelnAsync(Kunde, Stichtag, Positionswerte)` → Zuschlagszeilen und Hinweise; `ListenZuKundeAsync` |
| `preise` bietet | K `IPreisvereinbarung` | Vereinbarung vorschlagen und anlegen (Aufrufer `angebot`, später `auftrag`) |
| `preise` bietet | Ereignis `preise.liste.gueltig` | Liste freigegeben oder Gültigkeit beginnt; `angebot` schlägt daraufhin vor, offene Entwürfe neu zu bewerten |
| `preise` nutzt | `material`: `IArtikelAuskunft`, `IHalbzeugrechner`, `IWerkstoffAuskunft` | Artikel, Preisgruppe, Dichte, Gewicht aus Maß (F9; keine eigene Formel) |
| `preise` nutzt | `partner`: `IKundenAuskunft` | Kunde prüfen, Währung, `ersetzt_durch` auflösen; Blätter unter der ersetzten Nummer gelten für den Nachfolger weiter |
| `preise` nutzt optional | `dms`, `vorgang` | Original des Preisblatts; Aufgabe vor Ablauf |
| `preise` implementiert | `IPartnerbezug`, `IArtikelverwendung`, `IDokumentobjekt`, `IObjektbezugAufloeser`, `IPartnerblattAbschnitt`, `IAufgabenquelle` | Löschschutz, Dokumente, Kundenblatt „Preise“, Aufgaben |
| Kern (neu, Paket 1) | `Geldrundung` neben `Preis` | Cent kaufmännisch und Rundungsstufe; `kalkulation` stellt in einem späteren Paket darauf um |

`Preisanfrage`: Preisart, Kunde (optional), Stichtag, Menge mit Einheit, dazu **entweder** Artikel (+ Index) **oder** Zuschnitt (Plattenartikel oder Preisgruppe, Länge,
Breite, Ausgangsdicke, Endstärke). `Preisergebnis`: Preis je Preiseinheit ungerundet und gerundet, Positionswert, Gewicht, **Herkunft** (Stufe, Liste mit Version,
Zeile, Staffelstufe, gültig bis), **Rechenweg** als Schritte, Hinweise, oder „kein Preis“ mit Grund. Null ist nie ein Ergebnis.

## 4 Preisfindung

Eine reine Funktion in `Domain/` (T6): gleiche Eingabe, gleiches Ergebnis; sie liest keine Uhr, der Stichtag kommt vom Aufrufer.

| Rang | Quelle | Bedingung |
|---|---|---|
| 1 | Vereinbarung Kunde + Artikel + Index | gültig am Stichtag; Index muss passen (F5) |
| 2 | Kundenliste, Zeile Artikel | Liste des Kunden, gültig |
| 3 | Kundenliste, Zeile Preisgruppe | engster Dickenbereich; Zeile mit Farbe vor Zeile ohne |
| 4 | Standardliste, Zeile Artikel | gültig |
| 5 | Standardliste, Zeile Preisgruppe | wie 3 |
| – | kein Treffer | „kein Preis“ mit Grund; der Beleg verlangt dann einen Preis von Hand mit Begründung |

Regeln:

1. **Der höhere Rang gewinnt immer, auch wenn er teurer ist.** Ein Kundenblatt ist eine Vereinbarung, kein Bestpreis. Die Auskunft nennt aber den Standardpreis
   daneben, wenn er günstiger wäre (Hinweis für den Vertrieb).
2. **Abgelaufenes Kundenblatt** (Vorschlag, Frage 2): Es gilt der Standardpreis, mit Warnung „Kundenblatt 4711/2 seit 30.06.2027 abgelaufen“ und einer Aufgabe an
   den Betreuer. Still wird nie zurückgefallen.
3. **Staffel:** maßgeblich ist die Menge der Position in der Einheit der Basis (bei kg-Preisen das Gewicht der ganzen Position). „Ab“ heißt größer oder gleich.
   **Index in Arbeit:** Ist der vereinbarte Index noch nicht freigegeben, sagt die Auskunft das und wer es löst (Arbeitsvorbereitung). Danach holt „Preise neu holen“ im Angebot Index und Preis.
   **Abgelöst:** Gilt heute eine neuere Vereinbarung für denselben Kunden, Artikel und Index, heißt die ältere in `VK19` „abgelöst durch …“. Gilt die neuere erst ab einer größeren Menge, gelten beide.
4. **Zuschnitt:** Gewicht aus `IHalbzeugrechner` mit der **Ausgangsdicke**; die Endstärke ändert den Preis nicht (bestätigt, Konzept Platten). Eine Hobelpauschale
   ist eine eigene Regel und ab Werk aus.
5. **Preissprung:** Kostet eine größere Menge insgesamt weniger, nennt die Auskunft die kleinste solche Menge mit Gesamtpreis und Ersparnis. Der Hinweis ist nur für den Vertrieb, steht nie auf
   einem Dokument und entfällt, wenn Auffüllen oder Zuschläge den Vorteil im Beleg aufheben (Entscheidung 23.12.2026).
6. **Herkunft bleibt am Beleg (B7):** Der Beleg speichert Preis, Herkunft und Rechenweg als Stand von damals. Ändert sich die Liste, zeigt der Beleg die Abweichung
   und übernimmt nur per Knopf.
7. **Stichtag:** Im Angebot das Angebotsdatum; für den Auftrag siehe Frage 3.

## 5 Abläufe mit Eingabeaufwand

| Aufgabe | Rolle | Weg | Aufwand (Ziel) |
|---|---|---|---|
| Standardpreis für eine Dicke ändern | Preispflege | `VK12`, „Neue Version“, Zeile ändern, Gültig-ab, freigeben | 2 Felder, 3 Klicks |
| Jahrespreise um 4 % anheben | Preispflege | `VK15`: Listen wählen, Prozent, Gültig-ab, Vorschau alt/neu, ausführen (neue Versionen als Entwurf) | 2 Felder, 2 Klicks für alle Zeilen |
| Kundenpreisblatt aus einer Datei | Vertrieb | `VK11` mit Kunde, CSV einlesen mit Vorschau und gemerkter Spaltenzuordnung, Original ablegen, freigeben | Kunde + Zeitraum, keine Zeile getippt |
| Kundenblatt aus dem Standard ableiten | Vertrieb | `VK11` „aus Liste“, Nachlass in % auf gewählte Zeilen; gespeichert werden feste Preise | 3 Felder |
| Preis prüfen („was kostet das für Kunde X?“) | Vertrieb | `VK33`: Kunde, Artikel oder Maße, Menge → Preis, Herkunft, Rechenweg | 3–5 Felder, kein Klick |
| Zuschnitt im Angebot | Vertrieb | Preis kommt beim Verlassen des Mengenfelds (siehe [Angebot](angebot.md)) | 0 Preisfelder |
| Ablaufendes Blatt erneuern | Vertrieb | Aufgabe öffnet die Liste, „Neue Version“ mit neuem Zeitraum | 1 Feld, 2 Klicks |

## 6 Preisblätter für Platten und Zuschnitte

Ein Preisblatt ist eine Preisliste mit Zeilen nach Preisgruppe, dargestellt als **Matrix**: Zeilen Sorte (und Farbe), Spalten Dickenbereiche, Zelle Preis je kg oder
m². Staffelstufen klappen je Zelle auf. Die Seite pflegt die Matrix mit der Tastatur wie eine Tabelle (Pfeile, F2, Einfügen aus der Zwischenablage).

- **Ganze Platte:** Artikel der Platte, Preis über die Preisgruppe je kg × Gewicht aus Maß und Dichte, oder eigene Artikelzeile je Stück.
- **Zuschnitt nach Maß:** kein Artikel, sondern Position mit Maßen auf dem Plattenartikel (Entscheidung Artikelanlage). Preis = Gewicht × kg-Preis der Dicke.
- **Gewähltes bindet (24.12.2026):** Sorte, Farbe, Oberfläche und „Neuware oder Regenerat“ sind Vorgaben, keine Wünsche. Neuware ist nur die Sorte, die im Werkstoffstamm als Neuware
  steht. Widersprechen sich Sorte und Vorgabe, gibt es keinen Preis, sondern den Grund und die passende Platte zum Übernehmen; Ausgeben ist gesperrt, auch mit einem Preis von Hand.
- **Standardzuschnitt:** eigener Artikel, Artikelzeile mit Stückpreis; ohne Artikelzeile gilt die Preisgruppe.
- **Pressblank oder andere Oberfläche:** Oberfläche als Teil des Schlüssels; fehlt die Zeile, gilt die Zeile ohne Oberfläche.
- **Druckansicht für den Kunden** (Paket 3): das Blatt als PDF über den Belegdienst, abgelegt im `dms` am Preisblatt; das unterschriebene Original hängt daneben.

## 7 Regeln: Rundung, Mindermenge, Zuschläge

Fester Katalog im Code (jede Art hat ihre Rechenfunktion und ihren Test), Werte als Daten je Mandant; keine frei erfundenen Formeln.

| Art | Wert | Wirkung | ab Werk |
|---|---|---|---|
| **Rundung** | Stufe 0,01 / 0,05 / 0,10 / 1,00 | wirkt auf den Preis je Preiseinheit, nie auf Zwischenwerte (F8); Positionswert = gerundeter Preis × Menge ÷ Preiseinheit, auf Cent | 0,01 |
| **Mindestpreis je Position** | Betrag an der Preiszeile | Positionswert wird angehoben, Herkunft nennt es | aus |
| **Mindestauftragswert** | Betrag netto **aus `partner`** (Kunde oder Standard des Mandanten, 0 = keiner), Art „auffüllen“ oder „Pauschale“ | eigene Belegzeile „Mindermengenzuschlag“; berechnet über die Warenpositionen des Belegs | Standard 250 €, auffüllen |
| **Materialteuerungszuschlag** | € je kg oder % auf den Materialpreis, je Preisgruppe, mit Zeitraum | eigene Zeile oder im Preis, je Regel | aus |
| **Energiezuschlag** | % auf den Warenwert oder € je kg, mit Zeitraum | eigene Belegzeile | aus |
| **Hobelpauschale, Zuschnittpauschale** | Betrag je Stück oder je Position | eigene Zeile | aus (Vorgabe „im Preis enthalten“) |

- **Reihenfolge, fest:** Preis finden → Staffel → Rundung des Preises → Positionswert → Mindestpreis der Position → Zuschläge je Position → Summe Warenwert →
  Zuschläge auf den Beleg → Mindestauftragswert. Der Mindestauftragswert zählt Zuschläge nicht mit (sonst hinge er von seiner eigenen Folge ab).
- **Mindestauftragswert, eine Quelle:** Der Betrag steht am Kunden in `partner`: eigener Wert oder der Standard des Mandanten (`OBB8`). `IKundenAuskunft` liefert den
  wirksamen Wert samt Herkunft; `preise` legt nur die Rechenregel fest. Eine Preisliste trägt keine Mindermengenregel.
- **Kunde:** Zuschläge können je Kunde ausgenommen sein (Regel mit Geltung Kunde und Wert 0).
- **Gleitklausel für Zeichnungsteile:** Die Vereinbarung trägt optional Materialgewicht je Stück und Basispreis; der Zuschlag ist (aktueller Preis der Preisgruppe −
  Basispreis) × Gewicht. Das Gewicht liefert `angebot` aus der Kalkulation; `preise` fragt nicht nach oben. Ob und wie eine solche Klausel mit dem Kunden wirksam
  vereinbart ist, ist **fachkundig zu prüfen**; das System rechnet nur, was als Regel hinterlegt wurde.
- **Zuschläge im Beleg und Steuer:** Ob ein Zuschlag getrennt auszuweisen ist und wie er steuerlich zu behandeln ist, ist **fachkundig zu prüfen**.

## 8 Oberfläche

Im bestehenden Stil: Liste mit Suchfeld (`Liste`), Karten, `Field`, `StatusBadge`, `Aenderungen`, `Dokumentekarte`, `Partnerwahl`; nur Design-Tokens (B11).

| T-Code | Seite |
|---|---|
| `VK11` / `VK12` / `VK13` | Preisliste anlegen / ändern / anzeigen: Kopf, Zeilen als Tabelle oder Matrix, Staffel aufklappbar, Versionen mit Vergleich alt/neu |
| `VK15` | Sammeländerung mit Vorschau |
| `VK19` | Vereinbarte Preise: Liste je Kunde und Artikel, Sprung zum Herkunftsbeleg |
| `VK33` | Preisauskunft: Eingabe links, rechts Preis groß, darunter Herkunft als Marke („Kundenblatt 4711/2, Zeile 12, Stufe ab 100 kg, gültig bis 30.06.2027“) und einklappbarer Rechenweg |
| `OVK1` | Regeln und Einstellungen |

Die Herkunft ist überall dieselbe Marke mit denselben Farben wie die Richtwert-Herkunft der Kalkulation (B6): Vereinbarung, Kundenblatt, Standard, von Hand. Der
Rechenweg ist einklappbar und kein Pflichtteil jeder Zeile (B5). Tastatur: Strg+S, Esc, Einfg für eine neue Zeile (B4). Neue Bausteine: `Preisherkunft` (Marke) und
`Staffeltabelle` (allgemein; der `Preisdialog` aus KA12 wird später darauf umgestellt, nicht jetzt).

## 9 Rechte

| Berechtigung | Inhalt | A | K | AV | V | VL | W | L |
|---|---|---|---|---|---|---|---|---|
| `preise.liste.sehen` | Verkaufslisten, Preisauskunft, Vereinbarungen | x | x | x | x | x | – | – |
| `preise.liste.aendern` | Entwürfe anlegen und ändern, Einlesen | x | – | – | x | x | – | – |
| `preise.liste.freigeben` | freigeben, zurückziehen, Sammeländerung ausführen | x | – | – | – | x | – | – |
| `preise.vereinbarung.aendern` | Vereinbarung anlegen und beenden | x | – | – | x | x | – | – |
| `preise.regel.aendern` | Regeln und Einstellungen | x | – | – | – | – | – | – |
| `preise.einsatz.sehen` (Feldbündel) | Preise der Preisart Einsatzmaterial | x | x | x | – | – | – | – |
| `preise.einsatz.aendern` | Einsatzmaterialpreise pflegen | x | x | – | – | – | – | – |

VL = Vertriebsleitung (seit Welle 16): alles, was der Vertrieb darf, dazu Freigeben. Kosten, Einsatzpreise und Regeln gehören nicht dazu. Auf Wunsch gilt beim Freigeben „nicht der
Ersteller“ (Schalter). Werker und „Nur lesen“ sehen keine Preise. Der Feldfilter arbeitet je Modulpfad; das Feldbündel greift über `[Feldrecht]` auch im Vertrag.

## 10 Automatik nach Regeln (F16)

V = vorbelegen, P = vorschlagen und bestätigen, S = selbsttätig. Jede je Mandant abschaltbar (`SM36`). Keine KI; Preise rechnet nur der Rechenkern (S12).

| Automatik | Stufe | Regel |
|---|---|---|
| Preis in die Belegposition | V | Preisfindung mit Herkunft; von Hand überschreibbar mit Grund |
| Mindermengen- und Zuschlagszeilen im Beleg | V | aus den Regeln, als „vom System“ gekennzeichnet; Entfernen braucht einen Grund |
| Aufgabe „Preisblatt läuft ab“ | S | Vorwarnzeit vor Gültig-bis (Vorgabe 30 Tage), an den Betreuer; erledigt sich mit der neuen Version |
| Hinweis „Standardpreis seit n Monaten unverändert“ | P | Liste in `VK15`, Schwelle einstellbar |
| Vereinbarung aus angenommenem Angebot | P | Vorschlag je Position, bestätigt der Vertrieb |
| Offene Angebotsentwürfe nach Preisänderung neu bewerten | P | Ereignis `preise.liste.gueltig`, Liste in `angebot` |
| Ablösen der alten Version beim Gültigwerden | S | reine Statusfolge, protokolliert, durch Zurückziehen der neuen Version umkehrbar |

Nicht selbsttätig: eine Liste freigeben, Preise anheben, einen Preis unter einer Vereinbarung ansetzen.

## 11 Richtigkeit: Rechenbeispiele (Q5)

Alle Werte erfunden. Werkstoff „Kunststoff A natur“, Dichte 0,93 g/cm³. Standardblatt: Dicke 20–30 mm 6,80 €/kg, ab 100 kg 6,20 €/kg. Kundenblatt: 6,50 €/kg,
gültig 01.01.–30.06.2027. Rundung auf Cent kaufmännisch.

| Nr | Fall | Rechnung | Ergebnis |
|---|---|---|---|
| 1 | Gewicht Zuschnitt 1000 × 500 × 25 mm | 100 cm × 50 cm × 2,5 cm = 12.500 cm³ × 0,93 g/cm³ | 11,625 kg |
| 2 | 4 Stück, Standard | 46,5 kg < 100 kg → 6,80; 11,625 × 6,80 = 79,05; × 4 | 79,05 €/Stk, 316,20 € |
| 3 | 10 Stück, Standard | 116,25 kg ≥ 100 kg → 6,20; 11,625 × 6,20 = 72,075 → 72,08; × 10 | 72,08 €/Stk, 720,80 € (ungerundet wären es 720,75 €) |
| 4 | Staffelgrenze genau | 100,000 kg → Stufe „ab 100“; 99,999 kg → Stufe „ab 0“ | 6,20 bzw. 6,80 €/kg |
| 5 | Preissprung | 99 kg × 6,80 = 673,20 €; 100 kg × 6,20 = 620,00 € | interner Hinweis: 100 kg, 53,20 € weniger |
| 6 | 4 Stück, Kundenblatt, Stichtag 15.03.2027 | 11,625 × 6,50 = 75,5625 → 75,56; × 4 | 302,24 €, Herkunft Kundenblatt |
| 7 | wie 6, Stichtag 01.07.2027 | Kundenblatt abgelaufen → Standard | 316,20 € mit Warnung und Aufgabe |
| 8 | Endstärke 23 mm aus 25 mm | Gewicht mit Ausgangsdicke 25 mm | wie Nr. 2 |
| 9 | Rundungsstufe 0,05 auf Nr. 6 | 75,5625 → 75,55; × 4 | 302,20 € |
| 10 | Mindestauftragswert 150 €, ein Zuschnitt aus Nr. 2 | auffüllen: 150,00 − 79,05 | Zeile 70,95 €, Summe 150,00 € |
| 11 | wie 10, Art Pauschale 25 € | 79,05 + 25,00 | Summe 104,05 € |
| 12 | Energiezuschlag 2,5 % auf Nr. 2 | 316,20 × 0,025 = 7,905 → 7,91 | Zeile 7,91 € |
| 13 | Materialteuerung 0,35 €/kg auf Nr. 2 | 46,5 × 0,35 = 16,275 → 16,28 | Zeile 16,28 € |
| 14 | Mindestauftragswert und Zuschlag | Warenwert 79,05; Auffüllen 70,95; Energie 2,5 % auf 79,05 = 1,98 | Zuschlag zählt nicht zum Mindestwert: Summe 151,98 € |

## 12 Tests, Pakete, Risiken

**Tests:** je Zeile aus Abschnitt 11 ein Referenztest mit Rechenweg im Kommentar. Eigenschaftstests (FsCheck): höherer Rang gewinnt bei jeder Kombination; Ergebnis
hängt nicht von der Reihenfolge der Zeilen ab; innerhalb einer Staffelstufe steigt der Positionswert mit der Menge; „ab“ ist größer oder gleich; gerundeter Preis
weicht höchstens um die halbe Rundungsstufe ab; Positionswert = gerundeter Preis × Menge ÷ Preiseinheit; kein Treffer ergibt nie 0; Stichtag außerhalb aller Zeiträume
ergibt keinen Preis; Gewicht stimmt mit `IHalbzeugrechner` überein. Mutationstests auf Preisfindung und Regeln mit derselben Schwelle wie die Kalkulation.
Datenbanktests (eigenes Schemapräfix): freigegebene Version unveränderlich (409), Mandantentrennung, Löschschutz für verwendete Partner und Artikel, Migration.
Generischer Feldfiltertest für `preise.einsatz.sehen`. E2E je Seite mit Tastatur, Konflikt (B9), a11y und Visual in Hell und Dunkel; Lastprobe: Preisauskunft mit
200 Listen und 50.000 Zeilen unter 50 ms (Median). Testrunde als Vertrieb mit gezähltem Eingabeaufwand nach Paket 1 und 2.

**Pakete** (je eine Welle; Regel: nie zwei Pakete desselben Moduls in einer Welle)

| Paket | Inhalt | Berührt | Parallel zu |
|---|---|---|---|
| **1 Kern** | Liste, Zeile nach Artikel und Preisgruppe, Staffel, Version, Freigabe, Preisfindung Rang 2–5, `IPreisAuskunft.PreisAsync`, `VK11`–`VK13`, `VK33`, Rechte, Demodaten; Kern: `Geldrundung`; `material`-Vertrag: Sorte, Form, Nenndicke | `preise` neu, Kern, Vertrag `material` | Belegdienst, Vertragsausbau `kalkulation` (siehe [Angebot](angebot.md)) |
| **2 Zuschnitt und Regeln** | Zuschnittpreis über `IHalbzeugrechner`, Matrixansicht, Rundungsstufe, Mindestpreis, Mindestauftragswert, Zuschläge, `BelegregelnAsync`, `OVK1` | `preise` | `angebot` Paket 1 |
| **3 Vereinbarung und Pflege** | `IPreisvereinbarung`, `VK19`, Rang 1, Sammeländerung `VK15`, Einlesen aus CSV, Original im `dms`, Ablaufaufgabe, Ereignis, Abschnitt im Kundenblatt, Druckansicht | `preise` | `angebot` Paket 2 |
| **4 Einsatzmaterial** | Preisart Einsatzmaterial, Übernahme der Richtpreise aus KA13 (Lauf mit Vorschau und Rücknahme, Altwert bleibt bis zur Bestätigung), `kalkulation` fragt `IPreisAuskunft` und fällt ohne `preise` auf Eingabe von Hand zurück (T4), `kalkulation` nutzt `Geldrundung` | `preise`, `kalkulation` | `angebot` Paket 4 |

Paket 4 ist gebaut (v2026.12.25), abweichend vom Entwurf mit eigener Tabelle und eigenem Vertrag `IEinsatzpreisAuskunft`: Einkaufspreise können so über keine Liste, Auskunft oder Suche des
Verkaufs herauskommen. Kundenbezogene Einsatzpreise fehlen noch.

**Risiken**

| Risiko | Gegenmaßnahme |
|---|---|
| Falsches Blatt gewinnt (Überschneidung, falscher Kunde nach Zusammenführen) | eine Vorrangfunktion, Eigenschaftstests, Herkunft an jedem Preis, `ersetzt_durch` über die Partnerauskunft |
| Stiller Rückfall auf Standard nach Ablauf | Warnung am Preis, Aufgabe vor Ablauf, Frage 2 |
| Rundungsdifferenz zwischen Stückpreis und Summe verwirrt | feste Regel „Positionswert aus dem gerundeten Preis“, im Rechenweg gezeigt; dieselbe Regel wie in der Kalkulation |
| Zwei Wahrheiten für Richtpreise während des Umzugs | Paket 4 stellt in einem Schritt um; KA13 zeigt danach auf `preise`, Altwerte bleiben lesbar |
| Preislisten werden nicht gepflegt | Ablaufaufgaben, Sammeländerung, Hinweis auf alte Stände; „kein Preis“ statt eines veralteten ohne Kennzeichnung |
| Zuschläge und Klauseln ohne wirksame Vereinbarung | ab Werk aus; Text und Ausweis fachkundig prüfen, bevor echte Belege hinausgehen |
| Preisblatt mit Farbe, Oberfläche und Dicke wird zur unpflegbaren Matrix | Farbe und Oberfläche sind optional; ohne Zeile gilt die allgemeinere |

## 12a Freigabe vereinbarter Preise (entschieden 24.12.2026, gebaut mit Welle 16)

**Entscheidung des Inhabers:** Liegt ein vereinbarter Preis (`VK19`) mehr als 5 % unter dem Standardpreis, braucht er die Freigabe einer zweiten Person. Genau 5 % ist frei.

- **Prüfung je Staffelstufe:** Verglichen wird mit dem Standardpreis derselben Menge am ersten Geltungstag. Eine Stufe über der Grenze genügt. Beispiel: Standard 6,80 €/kg, Grenze 6,46 €; 6,46 ist frei, 6,45 braucht die Freigabe.
  Gemessen wird immer am Standard, nie am vorigen Kundenpreis; mehrere kleine Senkungen zählen dadurch zusammen.
- **Beginn in der Vergangenheit:** Dann zählt auch der Standard von heute, und zwar der höhere der beiden. Gibt es am ersten Tag keinen, zählt der von heute.
- **Nicht vergleichbar** (andere Währung, Einheit nicht umrechenbar): im Zweifel die zweite Person.
- **Kein Standardpreis:** keine Prüfung, aber ein Hinweis. Die Grenze steht in `OVK1`, Vorgabe 5 %.
- **Stand „wartet auf Freigabe“:** Die Preisfindung übergeht die Vereinbarung und nennt sie als Hinweis; bis zur Freigabe gilt der bisherige Preis. Bestehende Vereinbarungen zählen als freigegeben.
- **Ablauf:** Aufgabe an alle mit `preise.liste.freigeben`, in `VK19` „Freigeben“ oder „Zurückgeben …“ mit Grund. Niemand entscheidet über eine Vereinbarung, die er angelegt oder geändert hat, auch kein Administrator und unabhängig vom
  Schalter „nicht der Ersteller“. Freigegeben wird genau der gesehene Stand.
- **Ändern:** Wartende und zurückgegebene lassen sich ändern und werden neu geprüft. Was gilt, bleibt fest: Ein anderer Preis ist eine neue Vereinbarung mit eigener Prüfung, die alte gilt bis dahin weiter.
- **Aus einem angenommenen Angebot:** Hat eine zweite Person das Angebot freigegeben und ist der Preis derselbe, braucht die Vereinbarung keine weitere Freigabe.
- **Im Auftrag** ist eine freigegebene Vereinbarung ein gefundener Preis; niemand entscheidet noch einmal ([Auftrag, 17 Punkt 30](auftrag.md)).
- **Preislisten:** Wer eine Version angelegt oder zuletzt geändert hat, gibt sie nicht frei, wenn eine Zeile weiter als die Grenze unter dem Standard liegt. Ein Kundenblatt misst sich am geltenden Standard, eine Standardliste am höchsten Standard
  der letzten zwölf Monate. Das gilt auch für Sammeländerungen (`VK15`) und eingelesene Dateien.

**Bekannte Grenzen der Freigabe:**

- Bestand gilt nach Vorgabe des Inhabers als freigegeben, auch wenn er weit unter dem Standard liegt.
- Wer Regeln ändern darf (Administrator), kann die Grenze in OVK1 heben; das steht im Änderungsprotokoll.
- Wer freigeben darf, kann eine Standardliste allein zurückziehen; danach gibt es für ihre Artikel keinen Vergleich mehr.
- Preislisten kennen nur Ersteller und letzten Bearbeiter. Wer dazwischen geändert hat, darf freigeben; der letzte Bearbeiter hat den Stand dann aber gesehen.
- Ohne Standardpreis gibt es weder an der Vereinbarung noch am Kundenblatt einen Vergleich; im Auftrag bleibt es bei der Regel für Preise ohne Vergleich.
- Ein Betrieb mit nur einer Person, die freigeben darf, kann eigene Preise unter der Grenze nicht freigeben. Er stellt die Grenze in OVK1 auf 100 %.

## 13 Fragen an den Nutzer

Alle fünf **entschieden am 23.12.2026** wie empfohlen; die Begründungen bleiben als Beleg stehen.

1. **Kilopreis oder Quadratmeterpreis als Regel für Platten und Zuschnitte?** **Entschieden am 23.12.2026: Kilopreis je Sorte und Dickenbereich.** *Empfehlung: Kilopreis je Sorte und Dickenbereich*, weil das Gewicht ohnehin aus Maß und
   Dichte kommt und ein Preis je kg über alle Maße trägt; m² bleibt je Zeile wählbar. Anders entschieden: Die Matrix braucht je Dicke eine eigene Zeile statt eines
   Bereichs, und die Pflege wächst mit jeder Stärke.
2. **Was gilt, wenn das Kundenpreisblatt abgelaufen ist?** (a) Standardpreis mit Warnung und Aufgabe, (b) altes Blatt gilt weiter mit Warnung, (c) kein Preis,
   bis jemand entscheidet. **Entschieden am 23.12.2026: (a).** *Empfehlung: (a).* Der Vertrieb bleibt auskunftsfähig, und niemand verschenkt versehentlich alte Sonderpreise. Bei (b) laufen alte
   Vereinbarungen unbemerkt weiter; bei (c) steht der Vertrieb am Telefon ohne Preis.
3. **Welcher Tag bestimmt den Preis im Auftrag: Bestelleingang oder Liefertermin?** **Entschieden am 23.12.2026: Bestelleingang.** *Empfehlung: Bestelleingang*; ein gültiges Angebot hat Vorrang vor beidem. Das
   ist einfach zu erklären und zu prüfen. Bei Liefertermin müssen lange laufende Aufträge und Abrufe bei jeder Preisänderung neu bewertet werden, und die Bestätigung
   kann vom späteren Rechnungspreis abweichen.
4. **Mindermenge: auf den Mindestauftragswert auffüllen oder feste Pauschale darunter – und mit welchem Wert?** **Entschieden am 23.12.2026: auffüllen; der Betrag
   steht am Kunden, Standard 250 €, der Vertrieb darf ihn ändern (Abschnitt 7).** *Empfehlung: auffüllen* (Beispiel 10), weil dann jeder
   Auftrag mindestens den festgelegten Wert bringt; die Pauschale bleibt als Art wählbar. Mit Pauschale kann ein Kleinstauftrag trotz Zuschlag unter dem Aufwand
   bleiben (Beispiel 11).
5. **Wer gibt Preislisten frei?** **Entschieden am 23.12.2026: der Administrator, der Vertrieb bereitet vor.** *Empfehlung: zunächst nur der Administrator, der Vertrieb bereitet vor*; später eine Rolle Vertriebsleitung. Darf der Vertrieb
   selbst freigeben, entfällt die zweite Prüfung genau dort, wo ein Tippfehler alle Belege trifft.
