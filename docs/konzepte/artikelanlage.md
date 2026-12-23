# Konzept Artikelanlage: Artikelarten, Nummernkreise, geführte Anlage

> Stand 21.12.2026. Entwurf zur Umsetzung; die Entscheidungen in Abschnitt 1 sind vom Nutzer festgelegt.
> Bezug: `docs/konzepte/kern-datenmodell.md` (Abschnitte 3 und 4), Leitplanken B1, B5, F3, F9–F13, T7, T11.

## 0 Umsetzungsstand N1/N2 (22.12.2026) und Abweichungen

Umgesetzt sind N1 und N2 bis auf die geführte Anlage (N3). Abweichungen vom Text unten, Begründungen im BACKLOG unter „Annahmen“:

- **Nummern (4):** Umnummeriert wird nur der Demomandant 900, beim ersten Start statt durch Zurücksetzen; andere Mandanten behalten ihre
  Nummern. Belegte Nummern im Bereich überspringt die Vergabe einzeln, der Kreis springt nicht hinter die höchste (2.4, 2.5).
- **Neue Felder** aus [Platten](plattenbearbeitung.md) und [Anfragebearbeitung](anfragebearbeitung.md): `oberflaeche`, `endstaerke`, `kunde`,
  `ersetzt_durch`, `status`.
- **Vorlage:** am Vorartikel bis zur Freigabe wechselbar; Bestandsartikel ohne Vorlage tragen sie einmal nach.
- **Chargenregel (2.3):** Die Dicke der Charge darf kleiner sein als die Nenndicke (gehobelt), nicht größer.

**N3 (22.12.2026):** geführte Anlage, Sortenstamm und die geführte Freigabe von Vorartikeln sind umgesetzt. Abweichungen:

- **Vier Schritte statt fünf (3.1):** Artikelart, Werkstoff, Angaben, Zusammenfassung wie im freigegebenen Entwurf; Einheiten und
  Kennzeichen stehen bei den Angaben. Der Schritt Werkstoff entfällt bei Dienstleistung und Standardzuschnitt.
- **Prüfung je Schritt:** Der Server prüft immer den ganzen Artikel (`…/artikel/vorschau`), die Oberfläche ordnet die Meldungen den Schritten zu.
- **Artwechsel:** ohne Rückfrage; eine Meldung nennt, was wegfällt, mit „Rückgängig“.
- **Bezeichnung:** entsteht auf dem Server (`Artikelbezeichnung`); Name des Werkstoffs je Art (Edelstahl, Aluminium: Nummer; Kunststoff:
  Kurzname; sonst Bezeichnung), Farbe und Sorte ohne Doppelung. Ohne eigene Bezeichnung sichert der Server den Vorschlag.
- **Sorten (3.3):** Teil des Werkstoffs (MW01/MW02) mit Einordnung und üblichen Farben statt einer Liste je Mandant. Das Kennzeichen
  im Stamm gilt; steht eine Sorte dort nicht, ist REIN als eigenes Wort Neuware und alles andere Rezyklat. Artikel behalten Sorte und Kennzeichen als eigenen Wert.
- **Dubletten in zwei Stufen** (Welle 6, `docs/welle6-dubletten.md`): Ein sicherer Treffer (gleiche Merkmale und Maße, gleiche
  Hersteller-Teilenummer, gleiche Zeichnung) hält das Anlegen an: vorhandenen verwenden, die Eingaben gehen mit, oder mit Grund einen
  eigenen anlegen. Ein wahrscheinlicher (andere Schreibweise, vertauschte Länge und Breite, Index in der Zeichnungsnummer) warnt nur.
- **Folgeaktionen:** „Weiteren Artikel anlegen“, „Artikel öffnen“, „Als Vorlage kopieren“; „Zeichnung ablegen“ kommt mit `dms`.

## 1 Ziel und feste Entscheidungen

Befund aus der Nutzung: In MM01 lässt sich die Artikelnummer frei eintippen, alle Artikel liegen in einem Kreis
(`100001 …`), und das Formular zeigt alle Felder für alle Arten. Das passt nicht zu einem Betrieb, der Rohstoffe,
zugekaufte und eigene Halbzeuge, Zuschnitte, Zeichnungsteile, Baugruppen und Handelsware nebeneinander führt.

| Nr | Entscheidung |
|---|---|
| E1 | Die Artikelnummer vergibt **immer das System**. Das Nummernfeld ist in der Anlage nicht eingebbar. |
| E2 | Nummer **8-stellig numerisch**, die **erste Ziffer ist die Gruppe** (= Artikelart), Rest fortlaufend ohne weitere Bedeutung. |
| E3 | Gruppen: **1** Rohstoff (Granulat, Pulverlack, Masterbatch inkl. Eigenmischung, Mahlgut) · **2** Halbzeug zugekauft · **3** Eigenhalbzeug (gepresste Platten, extrudierte Teile/Profile) · **4** Standardzuschnitt · **5** Fertigteil (Zeichnungsteile der Lohnfertigung, Spritzgussteile) · **6** Baugruppe · **7** Handelsware · **8** Hilfs- und Betriebsstoffe · **9** Dienstleistung/Nichtlager. |
| E4 | Ein **Zuschnitt je Maß ist kein Artikel**, sondern eine Position (Angebot, Auftrag, Zuschnittauftrag) auf dem Plattenartikel. Nur **wiederkehrende** Zuschnitte werden als Standardzuschnitt (Gruppe 4) angelegt. |
| E5 | Manuelle Nummer **nur beim Import** mit eigenem Recht, das in **keiner Standardrolle** enthalten ist. |
| E6 | **Kunden-Sachnummer** und **Zeichnungsnummer + Index** sind eigene Felder, nie Teil der Artikelnummer. |
| E7 | Kreise sind **je Mandant pflegbar**, mit **Warnung vor Überlauf**. |
| E8 | Die **Demo-Artikel werden umnummeriert**. |
| E9 | **Geführte Anlage:** zuerst Artikelart, dann Werkstoff (daraus Dichte, Gewicht, Chargenpflicht, Rezyklat-Einordnung, später Preise), dann nur die zur Art passenden Felder, Abschluss mit Zusammenfassung. |

Nicht Teil dieses Konzepts: Preise, Bestände, Dispodaten, Stückliste (kommen mit `preise`, `lager`, `technik`).

## 2 Fachmodell

### 2.1 Artikelarten

`Artikelart` (Modul `material`, `Domain/Stammregeln.cs`) wird von fünf auf neun Werte erweitert. Die Art ist nach
dem Anlegen **unveränderlich**, weil die Nummer aus ihrem Kreis stammt (F13).

| Ziffer | `Artikelart` | Inhalt | Beschaffung | Bisheriger Wert |
|---|---|---|---|---|
| 1 | `Rohstoff` | Granulat, Pulverlack, Masterbatch (zugekauft oder Eigenmischung), Mahlgut | Zukauf oder Eigen (Mahlgut, Mischung) | `Rohstoff`; aus `Hilfsstoff`: Pulverlack, Masterbatch |
| 2 | `Halbzeug` | Stangen, Rohre, Profile, Bleche, zugekaufte Kunststoffplatten | Zukauf | `Halbzeug` |
| 3 | `Eigenhalbzeug` | gepresste Platten, extrudierte Teile und Profile | Eigenfertigung | `Eigenhalbzeug` |
| 4 | `Standardzuschnitt` | wiederkehrender Zuschnitt mit festem Maß aus einem Plattenartikel | Eigenfertigung (Sägen) | neu |
| 5 | `Fertigteil` | Zeichnungsteile (Drehen, Fräsen, Blech), Spritzgussteile | Eigenfertigung, auch mit Fremdarbeitsgang | `Teil` |
| 6 | `Baugruppe` | montierte oder geschweißte Einheit aus mehreren Artikeln | Eigenfertigung | neu |
| 7 | `Handelsware` | zugekauft und unverändert verkauft | Zukauf | neu |
| 8 | `Hilfsstoff` | Hilfs- und Betriebsstoffe: Kühlschmierstoff, Schutzgas, Schweißzusatz, Verpackung, Trennmittel | Zukauf | `Hilfsstoff` (ohne Pulverlack, Masterbatch) |
| 9 | `Dienstleistung` | Fremdleistung, Fracht, Werkzeugkostenanteil, Programmierung; nie im Lager | – | neu |

Die Gruppenziffer steht als Eigenschaft an der Art (`Artikelarten.Ziffer(art)`), nicht als Enum-Zahlenwert; gespeichert
wird weiterhin der Name als Text.

**Vorlage (Ausprägung innerhalb der Art).** Die Art allein reicht für die Feldauswahl nicht (Platte und Profil sind
beide Eigenhalbzeug). Die geführte Anlage arbeitet deshalb mit **Vorlagen**: feste Liste in `Domain/Artikelvorlagen.cs`
(Kennung, Art, Bezeichnung, Form, Einheitenvorschlag, Schalter). Die Kennung wird am Artikel gespeichert
(`vorlage`, Text, nach dem Anlegen fest) und dient Listenfilter, Preisgruppen und dem Technologievorschlag der
Kalkulation.

| Art | Vorlagen (Kennung) |
|---|---|
| 1 Rohstoff | `granulat`, `masterbatch`, `eigenmischung`, `pulverlack`, `mahlgut` |
| 2 Halbzeug | `stange` (rund, sechskant, vierkant, flach), `rohr`, `profil`, `blech`, `platte-zukauf` |
| 3 Eigenhalbzeug | `pressplatte`, `extrusionsprofil` |
| 4 Standardzuschnitt | `zuschnitt` |
| 5 Fertigteil | `drehteil`, `fraesteil`, `blechteil`, `spritzgussteil`, `fertigteil-sonstig` |
| 6 Baugruppe | `montagebaugruppe`, `schweissbaugruppe` |
| 7 Handelsware | `handelsware` |
| 8 Hilfsstoff | `betriebsstoff`, `verpackung` |
| 9 Dienstleistung | `fremdleistung`, `nebenleistung` |

### 2.2 Neue und geänderte Felder am Artikel

| Feld (`material.artikel`) | Inhalt | Regel |
|---|---|---|
| `nummer` | vom System, 8 Stellen | nie aus der Eingabe (außer Import mit Recht, 2.5) |
| `art` | neun Werte (2.1) | nach dem Anlegen fest |
| `vorlage` | Kennung der Vorlage | Pflicht bei Neuanlage, fest; Bestand: aus Art und Form abgeleitet |
| `kunden_sachnummer` | Nummer des Teils beim Kunden | Kann, Text bis 40 Zeichen, Suchfeld; siehe Frage 1 |
| `altnummer` | Nummer aus dem Vorsystem bzw. vor der Umnummerierung | nur lesend, Suchfeld; gesetzt durch Import und Migration |
| `ausgangsartikel` | Artikelnummer der Platte, aus der ein Standardzuschnitt gesägt wird | Pflicht bei Art 4; Artikel muss Art 2 oder 3 mit Form Platte/Blech sein; Werkstoff, Farbe, Sorte, Rezyklat und Dicke werden übernommen und sind am Zuschnitt nicht änderbar |
| `stueckgewicht_kg` | Fertiggewicht je Stück | Kann bei Art 5–7; erzeugt die Brücke Stk ↔ kg (Herkunft „Manuell“) |
| `zeichnungsnummer`, Indizes | unverändert (F3, F4) | Zeichnungsteil = Art 5 oder 6 mit Zeichnung; der Schalter `zeichnungsteil` bleibt |

`ArtikelInfo` (Vertrag) erhält `Vorlage`, `KundenSachnummer`, `Ausgangsartikel` als optionale Eigenschaften am Ende;
`Art` liefert die neuen Namen. Nutzer des Vertrags ist heute nur die Kalkulation (Anzeige), ein Bruch entsteht nicht.

### 2.3 Folgen von E4 für Platten, Zuschnitte und Reststücke

- **Plattenartikel** (Art 2 oder 3) = Werkstoff + Sorte + Farbe + Dicke + Format. Jedes Pressformat ist ein eigener
  Artikel, weil es als Stück gelagert und gepresst wird.
- **Zuschnitt nach Kundenmaß** und **Reststück** sind **Chargen des Plattenartikels** mit eigenen Maßen an der Charge
  (Stufen `Zuschnitt`, `Reststueck`, vorhanden). Das Gewicht kommt aus Chargenmaß × Dichte (F9), nicht aus der
  Stückbrücke des Artikels. Die bisherigen formatlosen Trägerartikel „Zuschnitt … 20 mm“ entfallen.
- **Standardzuschnitt** (Art 4) ist ein Artikel mit festem Maß L × B und Verweis auf den Plattenartikel; er hat
  eigenen Bestand, eigene Preise und kann Mindestbestand bekommen. Ob ein Maß „wiederkehrend“ ist, entscheidet der
  Vertrieb; die Zuschnittposition bietet später „als Standardzuschnitt anlegen“ an (Modul `angebot`).
- Neue Regel in `Chargenregeln`: Eine Charge mit eigenen Maßen ist nur auf Artikeln der Form Platte/Blech zulässig,
  und ihre Dicke ist die des Artikels.

### 2.4 Nummernkreise

**Kreise im Manifest von `material`** (neben `material.charge`):

| Kennung | Bezeichnung | Bereich (Vorgabe) | Format |
|---|---|---|---|
| `material.artikel.rohstoff` | Artikel Rohstoff | 10000001 – 19999999 | `{N}` |
| `material.artikel.halbzeug` | Artikel Halbzeug | 20000001 – 29999999 | `{N}` |
| `material.artikel.eigenhalbzeug` | Artikel Eigenhalbzeug | 30000001 – 39999999 | `{N}` |
| `material.artikel.standardzuschnitt` | Artikel Standardzuschnitt | 40000001 – 49999999 | `{N}` |
| `material.artikel.fertigteil` | Artikel Fertigteil | 50000001 – 59999999 | `{N}` |
| `material.artikel.baugruppe` | Artikel Baugruppe | 60000001 – 69999999 | `{N}` |
| `material.artikel.handelsware` | Artikel Handelsware | 70000001 – 79999999 | `{N}` |
| `material.artikel.hilfsstoff` | Artikel Hilfs-/Betriebsstoff | 80000001 – 89999999 | `{N}` |
| `material.artikel.dienstleistung` | Artikel Dienstleistung | 90000001 – 99999999 | `{N}` |

Je Kreis 9 999 999 Nummern. Die Zuordnung Art → Kreis steht an einer Stelle (`Artikelarten.Kreis(art)`).

**Erweiterung des Kern-Dienstes** (heute: Format und Laufnummer, kein Bereich):

- `NummernkreisDefinition` erhält optional `Von` und `Bis` (Vorgabe des Moduls). Ohne Angabe bleibt alles wie heute
  (Chargen, Kalkulationen).
- `kern.nummernkreis` erhält `von`, `bis` (nullable, je Mandant übersteuerbar), `warnschwelle_prozent` (Vorgabe 90).
  Der erste Zug legt die Zeile mit `letzter_wert = max(von − 1, Bestand)` an.
- `NaechsteAsync` vergibt weiter atomar (`UPDATE … WHERE letzter_wert < bis RETURNING`); ist der Bereich erschöpft,
  wirft der Dienst `NummernkreisErschoepft` → 409 mit Klartext „Nummernkreis Artikel Eigenhalbzeug ist voll
  (39999999). Bereich in SNRO erweitern.“ Es wird nie in einen fremden Bereich ausgewichen.
- Neu `StandAsync(kreis)` → Bereich, letzter Wert, freie Nummern, Füllgrad, `Warnung` (Füllgrad ≥ Schwelle).
  `VorschauAsync` bleibt (Anzeige „voraussichtlich 30000004“, ohne Reservierung).
- `INummernkreisBestand` von `material` meldet je Artikelkreis die höchste vorhandene Nummer **im Bereich**.

**Pflege je Mandant – T-Code `SNRO` „Nummernkreise“** im Modul `system` (laut Zielmodell dort angesiedelt):

- Liste aller Kreise aller Module: Modul, Bezeichnung, Format, Von, Bis, letzter Wert, frei, Füllgrad als Balken,
  Herkunft (Vorgabe / Mandant). Kreise mit Warnung stehen oben und tragen eine Marke.
- Ändern: `Bis` erhöhen jederzeit; `Von` nur solange der Kreis unbenutzt ist; `Bis` verkleinern nur bis zum letzten
  Wert; Warnschwelle 50–99 %. Geprüft wird serverseitig: Bereiche von Kreisen, die dieselbe Nummer bilden können
  (gleiches Objekt, hier alle `material.artikel.*`), dürfen sich nicht überschneiden; die erste Ziffer bleibt die
  Vorgabe, ist aber keine technische Schranke (ein Mandant darf z. B. auf 9 Stellen erweitern).
- Der letzte Wert ist nicht editierbar (keine Lücken, keine Doppel). Änderungen stehen im Änderungsprotokoll (T13).
- Rechte: `system.nummernkreis.sehen`, `system.nummernkreis.aendern` (Rollenvorschlag: Administrator).
- **Überlaufwarnung:** in SNRO, als Hinweiszeile in der geführten Anlage („noch 412 Nummern frei“) und – sobald das
  Modul `vorgang` steht – als Vorgang an die Administratoren beim Überschreiten der Schwelle (einmal je Kreis).

### 2.5 Manuelle Nummer nur beim Import

- Recht `material.artikelnummer.vorgeben` (drei Segmente laut T11), im Manifest angemeldet, **in keiner Standardrolle** (auch nicht
  Administrator-Vorschlag); wer importiert, bekommt es gezielt und befristet zugewiesen.
- Die Anlage-API ignoriert ein mitgeschicktes `nummer`-Feld nicht still: ohne Recht → 400 am Feld „Die Artikelnummer
  vergibt das System.“ Die Oberfläche MM01 sendet nie eine Nummer.
- Der Import (Paket 4, später über `integration`) hat je Zeile zwei Wege: **Regelfall** neue Systemnummer, alte Nummer
  nach `altnummer`; **mit Recht** Nummer übernehmen. Übernommene Nummern müssen je Mandant eindeutig sein; liegen sie
  in einem Kreis, zieht `NachziehenAsync` den Kreis nach; liegen sie im Bereich einer anderen Art, gibt es eine
  Warnung im Importprotokoll (kein Abbruch, die Altnummer kann fachfremd sein).

## 3 Geführte Anlage (MM01)

MM01 wird zur geführten Anlage; MM02/MM03 bleiben das Formular, zeigen aber nur die Felder der Art und die Nummer
schreibgeschützt. Klickbarer Entwurf liegt außerhalb des Repos (Hauptsitzung).

### 3.1 Schritte

| Schritt | Inhalt | Ergebnis |
|---|---|---|
| 1 Art | Neun Kacheln mit Gruppenziffer, Kurzbeschreibung, Beispielen; danach Vorlage (Chips). Tastatur: Ziffer 1–9 wählt die Art. | Art, Vorlage; Anzeige „Nummer wird vergeben: 3xxxxxxx“, voraussichtliche nächste Nummer, freie Nummern |
| 2 Werkstoff | Suche im Werkstoffstamm (Nummer, Kurzname, Bezeichnung), gefiltert nach Vorlage (Pressplatte: nur Kunststoffe). Bei Kunststoff zusätzlich Sorte und Farbe. Entfällt bei Art 9; Kann bei 6, 7, 8. | Werkstoff; abgeleitet: Dichte, Zerspanungsgruppe, Chargenpflicht-Vorschlag, Rezyklat-Einordnung |
| 3 Merkmale | Nur die Felder der Vorlage: Form und Maße, Zeichnung und Index, Kunden-Sachnummer, Ausgangsartikel, Gebinde. Gewicht und Brücken rechnen live mit Rechenweg (B5). | Maße, Zeichnungsdaten, Bezeichnungsvorschlag |
| 4 Einheiten und Kennzeichen | Basis-, Lager-, Einkaufs-, Verkaufseinheit (vorbelegt aus Vorlage), Chargenpflicht, Rezyklat-Kennzeichen, Bezeichnung (Vorschlag, änderbar). | vollständiger Artikel |
| 5 Zusammenfassung | Alle Angaben in Gruppen, berechnete Werte mit Herkunft, Hinweise (z. B. „Sorte Schwarz ⇒ Rezyklat“). „Artikel anlegen“ zieht die Nummer und sichert. | Artikel mit Nummer; Folgeaktionen: „weiteren gleicher Art“, „Artikel öffnen“, „Zeichnung ablegen“ (mit `dms`) |

Regeln der Führung:

- Die Nummer wird **erst beim Sichern** gezogen; ein Abbruch verbraucht keine Nummer. Scheitert das Sichern nach dem
  Zug, bleibt die Nummer ungenutzt (lückenarm, wie bei Chargen).
- Zurückgehen verliert nichts; ein Wechsel der Art in Schritt 1 verwirft nur Felder, die es in der neuen Art nicht
  gibt, nach Rückfrage.
- Die Schrittleiste ist anklickbar, sobald ein Schritt gültig ist; Strg+Enter = weiter, Strg+S im letzten Schritt =
  anlegen, Esc = abbrechen mit Rückfrage bei Eingaben (B4).
- Rechts steht durchgehend die **Artikelkarte**: Nummernvorschau, bisherige Angaben, berechnete Werte.
- Prüfung je Schritt am Feld (B8) über denselben Endpunkt wie heute (`…/artikel/pruefen`), der zusätzlich den
  Schritt kennt und nur dessen Felder meldet. Die Feldliste je Vorlage liefert der Server
  (`GET /api/material/artikelvorlagen`), damit Oberfläche und Regeln nicht auseinanderlaufen.
- „Anlegen mit Vorlage“: Aus einem bestehenden Artikel starten übernimmt alles außer Nummer, Zeichnung, Index und
  Kunden-Sachnummer und springt in Schritt 3.

### 3.2 Felder je Art

P = Pflicht, K = Kann, V = vom System vorbelegt oder berechnet (änderbar, wenn nicht anders vermerkt), – = entfällt.

| Feld | 1 Roh | 2 Halbzeug | 3 Eigenhalbzeug | 4 Std.-Zuschnitt | 5 Fertigteil | 6 Baugruppe | 7 Handel | 8 HiBe | 9 Dienstl. |
|---|---|---|---|---|---|---|---|---|---|
| Vorlage | P | P | P | V | P | P | V | P | P |
| Werkstoff | P ¹ | P | P | V fest | P | K | K | K | – |
| Sorte, Farbe | P ² | K | P ² | V fest | K | – | K | – | – |
| Rezyklat-Kennzeichen | V | V | V | V fest | V | – | – | – | – |
| Form | V | P | V | V fest | – | – | – | – | – |
| Maße der Form | – | P | P ³ | L, B: P | – | – | – | – | – |
| Eigene Dichte | K | K | K | – | – | – | – | – | – |
| Ausgangsartikel | – | – | – | P | – | – | – | – | – |
| Toleranz, Kantenausführung | – | – | – | K | – | – | – | – | – |
| Zeichnungsnummer + Index | – | – | K ⁴ | – | P ⁵ | P ⁵ | – | – | – |
| Kunden-Sachnummer | – | – | – | K | K | K | – | – | – |
| Hersteller-/Lieferantenteilenummer | K | K | – | – | – | – | K | K | – |
| Stückgewicht | – | V | V | V | K | K | K | – | – |
| Gebinde (Sack, Karton, Fass → Brücke) | K | – | – | – | – | – | K | K | – |
| Basiseinheit | V kg | V kg | V kg | V Stk | V Stk | V Stk | P | P | P |
| Lager-, Einkaufs-, Verkaufseinheit | V | V | V | V | V | V | P / K | P / K | – ⁶ |
| Chargenpflicht | V ja | V ⁷ | V ja | V wie Platte | V ⁷ | K | K | K | – |
| Lagerführung | ja | ja | ja | ja | ja | ja | ja | ja | nein, fest |
| Bezeichnung | V | V | V | V | P | P | P | P | P |

¹ Pulverlack und Masterbatch ohne Werkstoff zulässig (Trägermaterial als Kann). ² bei Kunststoff; Sorte bestimmt
das Rezyklat-Kennzeichen. ³ Pressplatte: Dicke, Länge, Breite; Extrusionsprofil: Länge und Metergewicht oder
Querschnittsfläche. ⁴ Profilzeichnung des Extrusionsprofils. ⁵ Fertigteil und Baugruppe sind Zeichnungsteile; der
erste Index wird wie heute angelegt (Status „in Arbeit“ oder mit Recht `material.index.freigeben` freigegeben).
Ausnahme Vorlage `fertigteil-sonstig`: Zeichnung Kann. ⁶ Dienstleistung hat nur Basis- und Verkaufseinheit.
⁷ Metall nein, Kunststoff ja (F12).

### 3.3 Was aus dem Werkstoff folgt

| Abgeleitet | Regel | Sichtbar als |
|---|---|---|
| Dichte | Werkstoffdichte, übersteuerbar je Artikel (Rezeptur, Mahlgut) | „0,93 g/cm³ (Werkstoff PE 1000)“ bzw. „(Artikel)“ |
| Gewicht und Brücken | `Halbzeuggeometrie` aus Form, Maßen, Dichte: kg/Stk, kg/m, kg/m², m²/Stk | Rechenweg, z. B. `2000 × 1000 × 20 mm = 40 000 cm³ × 0,93 = 37,2 kg` |
| Chargenpflicht | Vorschlag: Kunststoff ja, Rohstoffe ja, Metall nein; Schalter bleibt frei | „Vorschlag aus Werkstoffart“ |
| Rezyklat-Einordnung | Sorte REIN ⇒ Neuware; jede andere Sorte (Schwarz, Grün, Schwarz-Bunt, Confetti-Bunt) ⇒ Rezyklat; Vorlage `mahlgut` ⇒ Mahlgut. Widerspruch REIN + Rezyklat bleibt Fehler. | Marke „Rezyklat“ an der Artikelkarte, Hinweis auf die Sperrregel (F11) |
| Zerspanungsgruppe | aus dem Werkstoff; die Kalkulation übernimmt sie als Vorschlag in die Detailkalkulation | Infozeile |
| Bezeichnungsvorschlag | Baustein je Vorlage, z. B. `Platte {Kurzname} {Farbe} ({Rezyklat}) {Dicke} mm, {L} × {B}`; `Rundstahl Ø {d} {Kurzname}` | Feld Bezeichnung, änderbar |
| Preisgruppe (später) | Werkstoff + Sorte + Form bilden den Schlüssel für kg-Preise und die Preisart „Bearbeitung“ in `preise` | noch nicht sichtbar |

Die Sortenliste je Werkstoff ist heute Freitext. Für die Führung wird sie zur Auswahlliste mit Kennzeichen
(`material.sorte`: Kennung, Bezeichnung, Rezyklat ja/nein, je Mandant pflegbar, Demodaten: REIN, Schwarz, Grün,
Schwarz-Bunt, Confetti-Bunt); freie Eingabe bleibt mit Hinweis möglich. `Artikelregeln.IstRein` wird durch das
Kennzeichen der Sorte ersetzt.

## 4 Migration und Umnummerierung

Produktiv ist leer; betroffen sind Dev (Mandant 900 mit Demodaten und Testartikeln des Nutzers) und alle Tests.

**Schema (Migration `material`):** Spalten `vorlage`, `kunden_sachnummer`, `altnummer`, `ausgangsartikel`,
`stueckgewicht_kg`; Tabelle `sorte`. **Kern:** Spalten `von`, `bis`, `warnschwelle_prozent`.

**Arten bestehender Artikel (Datenmigration):** `Teil` → `Fertigteil`; `Hilfsstoff` mit Form Granulat oder Pulver →
`Rohstoff` (Masterbatch, Pulverlack); übrige unverändert. `vorlage` wird aus Art und Form gesetzt
(Platte + Eigenhalbzeug → `pressplatte`, Granulat + Mahlgut → `mahlgut` usw.).

**Nummern:** Leitplanke F13 (Nummer unveränderlich) gilt für den Betrieb; die Umstellung ist eine **einmalige
Datenmigration vor produktiver Nutzung** und wird als Annahme im Backlog vermerkt. Ablauf je Mandant: Artikel nach
`erstellt_am` sortiert, je Art fortlaufend ab `von`; alte Nummer nach `altnummer`; Chargen, Indizes und Einheiten
hängen an der Artikel-Id und bleiben unberührt. Kein anderes Modul speichert heute Artikelnummern (geprüft:
Kalkulation, Ressourcen), daher ohne Folgeänderung. Das Änderungsprotokoll erhält einen Eintrag „Umnummerierung“ je
Artikel; ältere Protokollzeilen behalten die alte Nummer und sind über `altnummer` auffindbar.

**Demodaten (`Demostamm`) – neue Nummern:**

| Alt | Neu | Artikel | Art neu |
|---|---|---|---|
| 100007 | 10000001 | Granulat PE 1000 natur | Rohstoff / `granulat` |
| 100008 | 10000002 | Masterbatch schwarz | Rohstoff / `masterbatch` |
| 100009 | 10000003 | Mahlgut PE 500 Confetti-Bunt | Rohstoff / `mahlgut` |
| 100010 | 10000004 | Pulverlack RAL 7016 | Rohstoff / `pulverlack` |
| 100012 | 10000005 | Mahlgut PE 1000 schwarz | Rohstoff / `mahlgut` |
| 100001 | 20000001 | Rundstahl Ø 40 C45 | Halbzeug / `stange` |
| 100002 | 20000002 | Flachstahl 50 × 10 S235JR | Halbzeug / `stange` |
| 100003 | 20000003 | Rohr Ø 60,3 × 5 1.4301 | Halbzeug / `rohr` |
| 100004 | 20000004 | Blech S235JR 3 mm, Tafel 3000 × 1500 | Halbzeug / `blech` |
| 100005 | 30000001 | Platte PE 1000 natur REIN 20 mm, 3050 × 1250 | Eigenhalbzeug / `pressplatte` |
| 100006 | 30000002 | Platte PE 500 schwarz-bunt 20 mm (erhält Format 2000 × 1000) | Eigenhalbzeug / `pressplatte` |
| 100013 | 30000003 | Platte PE 1000 schwarz (Rezyklat) 20 mm, 3050 × 1250 | Eigenhalbzeug / `pressplatte` |
| 100014 | entfällt | Träger „Zuschnitt PE 1000 schwarz 20 mm“ – Chargen wandern auf 30000003 | – |
| 100015 | entfällt | Träger „Zuschnitt PE 1000 REIN 20 mm“ – Chargen wandern auf 30000001 | – |
| 100011 | 50000001 | Lagerbuchse POM-C Ø 40/25 × 30 | Fertigteil / `drehteil` |
| 100016 | 50000002 | Achse C45 Ø 38 × 120 | Fertigteil / `drehteil` |

Neu in den Demodaten, damit jede Gruppe belegt ist: 30000004 Extrusionsprofil, 40000001 Standardzuschnitt
PE 1000 schwarz 20 × 500 × 300 (aus 30000003), 50000003 Spritzgussteil, 60000001 Baugruppe (aus 50000001 und 50000002),
70000001 Handelsware, 80000001 Kühlschmierstoff, 90000001 Fremdleistung Verzinken. Die Zeichnungsnummer `Z-100011`
wird zu einer von der Artikelnummer unabhängigen Nummer (z. B. `Z-2041-07`), damit E6 in der Demo sichtbar ist.

**Dev-Datenbank:** Mandant 900 wird im Modul `material` über `IDemodaten.ZuruecksetzenAsync` neu aufgebaut
(Demo-Chargen hängen an den entfallenden Trägerartikeln); eigene Testartikel des Nutzers in anderen Mandanten
laufen durch die Datenmigration. Tests, E2E und Visual-Referenzen mit `1000xx` werden angepasst (rund 15 Dateien).

## 5 Abhängigkeiten

| Bereich | Wirkung |
|---|---|
| Kern `INummernkreise` | Bereich, Stand, Erschöpfung (2.4); Architekturtest „jede fachliche Nummer aus einem Kreis“ gilt nun auch für Artikel |
| `system` | T-Code SNRO, zwei Rechte, Endpunkte `/api/system/nummernkreise` |
| Artikelindex | unverändert; Pflicht für Art 5 und 6 statt über den Schalter allein; erster Index entsteht in Schritt 3 |
| Charge | Chargen mit eigenen Maßen auf dem Plattenartikel (2.3); Chargenpflicht-Vorschlag aus Art und Werkstoff; `ChargenpflichtStandard` nennt `Rohstoff` statt `Hilfsstoff` |
| Rezyklat-Prüfung | Kennzeichen aus der Sorte statt aus dem Wort „REIN“; Standardzuschnitt erbt das Kennzeichen der Platte; `IRezyklatPruefung` unverändert |
| `preise` (geplant) | Preisgruppe aus Werkstoff + Sorte + Form; Standardzuschnitt mit eigenem Preis, Zuschnitt nach Maß über m²/kg-Preis der Platte; Dienstleistung ohne Material |
| `angebot` / `auftrag` (geplant) | Zuschnittposition = Plattenartikel + L × B + Menge (E4); Kunden-Sachnummer auf Belegen; Artikelanlage bei Auftragsübernahme (Entscheidung Kalkulation Nr. 5) ruft die geführte Anlage mit vorbelegter Zeichnung auf |
| `kalkulation` | Materialposition liest Art, Vorlage, Dichte, Zerspanungsgruppe; Vorlage schlägt die Technologie vor (`drehteil` → Drehen); Baugruppe als Wurzel des Kalkulationsbaums |
| `lager` (geplant) | Art 9 ist nie lagergeführt; Reststück als Charge der Platte |
| Oberfläche | `router.ts` (SNRO), Artikelliste mit Filter Art/Vorlage und Suche über Kunden-Sachnummer, Altnummer, Zeichnungsnummer |

## 6 Pakete

**Paket N1 – Nummernkreise mit Bereich (Kern, `system`).** Definition und Tabelle erweitern, `StandAsync`,
Erschöpfung als 409, SNRO mit Rechten.
Tests: `NummernformatTests`/Kern – Bereichsgrenzen (erste = `von`, letzte = `bis`, danach Fehler, nie Nummer aus
fremdem Bereich); Datenbanktest gleichzeitiges Ziehen (100 parallele Züge, keine Doppel) auch an der Grenze;
Überschneidungsprüfung; Warnschwelle; Mandantentrennung; Host-Tests SNRO (Recht, 400 bei `bis` < letzter Wert);
FsCheck: für beliebige gültige Bereiche liegt jede vergebene Nummer im Bereich und ist streng steigend; E2E SNRO
(Bereich erweitern, Warnmarke), a11y, Visual hell/dunkel.

**Paket N2 – Artikelarten und Vergabe (`material`).** Enum, Vorlagen, neue Felder, Sortenstamm, neun Kreise,
Bestandsmeldung, Vergabe im Anlege-Endpunkt, Recht `material.artikelnummer.vorgeben`, Migration, Demodaten.
Tests: je Art liegt die vergebene Nummer im Kreis der Art (Datenbanktest über alle neun); Anlage mit `nummer` ohne
Recht → 400, mit Recht → übernommen und Kreis nachgezogen; Art nach Anlage nicht änderbar; Regeln je Vorlage
(Tabelle 3.2 als datengetriebener Test: jede Zelle P/–); Standardzuschnitt erbt Werkstoff, Sorte, Rezyklat und lehnt
fremde Ausgangsartikel ab; Migrationstest mit Altbestand (Teil → Fertigteil, Hilfsstoff Granulat → Rohstoff,
`altnummer` gesetzt, Chargen hängen noch am Artikel); Architekturtest: kein Standardrollen-Vorschlag enthält das
Importrecht; `BerechtigungskatalogTests` (Recht wird benutzt).

**Paket N3 – Geführte Anlage (Oberfläche).** MM01 als Führung nach dem Entwurf, Artikelkarte, Vorlagen-Endpunkt,
MM02/MM03 art-abhängig, Artikelliste mit Art-Filter.
Tests: Vitest für Schrittlogik (Feldliste je Vorlage, Verwerfen bei Artwechsel, Bezeichnungsvorschlag,
Rezyklat-Ableitung); E2E je Rolle: Durchlauf „Pressplatte PE 1000 schwarz 2000 × 1000 × 20“ (Gewicht 37,2 kg,
Nummer beginnt mit 3) und „Drehteil mit Zeichnung, Index, Kunden-Sachnummer“ (Nummer beginnt mit 5, Index
angelegt), Abbruch verbraucht keine Nummer, Tastatur (Ziffer, Strg+Enter, Esc), Validierung am Feld, ohne Recht
keine Kachel; a11y; Visual hell/dunkel je Schritt; B13 (1707 × 960 ohne Seitenscrollen).

**Paket N4 – Import (mit `integration`).** Importformat Artikel mit Altnummer, optionaler Nummernübernahme,
Protokoll. Tests: Import ohne Recht vergibt Systemnummern; mit Recht Übernahme, Doppel werden abgelehnt.

Reihenfolge N1 → N2 → N3; N4 erst mit dem Importdienst. N1 und N2 gehören in ein Release, damit MM01 nie ohne
Vergabe ausgeliefert wird.

## 7 Risiken

| Risiko | Gegenmaßnahme |
|---|---|
| Umnummerierung bricht Tests und Visual-Referenzen an vielen Stellen | Nummern in Tests aus `Demostamm`-Konstanten statt Literalen; ein Commit für die Umstellung |
| Chargen mit eigenen Maßen auf Artikeln mit fester Stückbrücke rechnen falsch um | Regel und Test: Chargenmaß geht vor Artikelbrücke; Eigenschaftstest Gewicht Zuschnitte + Rest = Platte |
| Art falsch gewählt, Nummer liegt im falschen Kreis | Art unveränderlich; Korrektur = neuen Artikel anlegen, alten sperren mit Verweis „ersetzt durch“ (Feld `ersetzt_durch`, Kann, in N2) |
| Vorlagenliste wächst unkontrolliert | feste Liste im Code mit Test „jede Vorlage hat Feldliste und Demobeispiel“; mandantenspezifische Vorlagen erst bei Bedarf |
| Kreis läuft im Betrieb voll | Warnschwelle, Hinweis in der Anlage, 409 mit Handlungsanweisung; Bereich in SNRO erweiterbar |
| Zwei Benutzer legen gleichzeitig an | Vergabe atomar im Kern; Vorschau ist ausdrücklich „voraussichtlich“ |
| Führung bremst Vielnutzer | „Anlegen mit Vorlage“, Tastaturweg, letzter Stand der Art/Vorlage je Benutzer gemerkt |

## 8 Annahmen

- A1: Die Umnummerierung vor Produktivstart ist mit F13 vereinbar (einmalig, protokolliert, Altnummer bleibt suchbar).
- A2: Pulverlack und Masterbatch sind Rohstoffe (E3) und damit im Vorschlag chargenpflichtig.
- A3: Reststücke bleiben Chargen der Platte; ein eigener Artikel „Reststück“ entsteht nicht.
- A4: Artikel für Dienstleistungen liegen in `material`, weil Angebot und Auftrag sie als Position brauchen; Sätze und Preise liegen woanders.
- A5: T-Code `SNRO` im Modul `system`; MM01 behält seinen Code.

## 9 Fragen an den Nutzer

1. **Kunden-Sachnummer: ein Feld am Artikel oder je Kunde eine Zeile?** Ein Zeichnungsteil gehört praktisch immer
   einem Kunden, Halbzeug und Handelsware können bei mehreren Kunden unterschiedliche Sachnummern haben.
   *Empfehlung:* jetzt ein Feld am Artikel (Art 4–6), weil es sofort nutzbar ist; die Zuordnung „Kunde ↔ Artikel ↔
   Kundennummer“ für Halbzeug und Handelsware kommt mit dem Modul `partner`, das Feld wird dann dorthin übernommen.
2. **Unterkreise innerhalb einer Gruppe** (z. B. 31xxxxx Platten, 35xxxxx Profile; 51 Drehteile, 55 Spritzguss)?
   *Empfehlung:* nein. Eine sprechende zweite Ziffer hält erfahrungsgemäß nicht (Teile wechseln das Verfahren), die
   Vorlage ist als Filter und Spalte vorhanden, und ein Kreis je Gruppe hat zehnmal so viel Platz.
3. **Kundenbeigestelltes Material** (Rohteile oder Halbzeug des Kunden für die Lohnbearbeitung): eigene Gruppe oder
   normale Artikel der Gruppe 2 bzw. 5 mit Eigentümer am Bestand? *Empfehlung:* keine eigene Gruppe; der Eigentümer
   steht laut Zielmodell am Bestand (`lager`), der Artikel bleibt derselbe. Alle neun Ziffern sind dann vergeben und
   stabil.
4. **Artwechsel in der Praxis:** Ein Teil wird erst zugekauft (Handelsware 7) und später selbst gefertigt
   (Fertigteil 5). *Empfehlung:* neuer Artikel in der neuen Gruppe, alter Artikel gesperrt mit Verweis „ersetzt
   durch“; kein Umhängen der Nummer, damit Belege eindeutig bleiben.
