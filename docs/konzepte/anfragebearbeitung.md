# Konzept Anfragebearbeitung: Sammelerfassung, Schnellkalkulation, Vorartikel

> Stand 21.12.2026. Kurzentwurf für Planung und Zielmodell; die Fragen in Abschnitt 7 sind entschieden.
> **A1 ist umgesetzt (22.12.2026).** Abweichungen: Kreis der Kalkulationen vorerst ohne Bereich (3.5); „bestellter ≠ kalkulierter Index“
> (3.4) mit Kalkulation Paket 3; einzelne Vorartikel lassen sich bis zur Mappe in `MM05` erfassen; Erweiterungspunkt `IArtikelverwendung`.
> Seit N3 öffnet `MM05` den Vorartikel in der geführten Anlage beim ersten fehlenden Schritt; Artikel und Index gibt ein Knopf frei (3.4).
> **R2 ist umgesetzt (22.12.2026):** Abschnitt 9 Nr. 3, 4, 6 und 7 (Nr. 4 ohne „nicht kalkuliert“, das kommt mit Kalkulation Paket 3), Sperrgrund und Löschschutz (3.5).
> **A2 ist umgesetzt (23.12.2026):** Mappe mit Sammelerfassung, Status, Bearbeitern, Rückfragen und Staffelübersicht, Abschnitt 9 Nr. 1, 2, 5, 8 und 9. Abweichungen:
> Rechte heißen `kalkulation.anfrage.sehen`/`.aendern`; die Kalkulation entsteht beim ersten Sichern der Position, nicht schon beim Übernehmen der Liste; das Dateinamenmuster je
> Mandant entfällt, zugeordnet wird nach der Zeichnungsnummer im Namen. Schnellansicht mit Positionsliste, Arbeitsgangfolgen und Ähnlichteile bleiben A3/A4.
> **A3 ist umgesetzt (23.12.2026):** Liste, Kalkulation und Zeichnung nebeneinander, Arbeitsgangfolgen (`KA14`), Ähnlichteile, Sammeländerung mit Vorschau, geschätzt/gerechnet. Abweichung:
> Die Preise je Staffel stehen im Kopf der Position statt rechts; rechts steht die Zeichnung.
> **A5 ist umgesetzt (23.12.2026):** Abschnitt 8 in Mappe und MM05. Abweichungen: Aus STEP kommen nur Name und Einheit, keine Maße und kein Gewicht (dafür bräuchte es einen Geometriekern); „Index offen“
> bestätigt der Mensch. Einzelheiten: [dokumente.md](dokumente.md#zeichnungen-auslesen-paket-a5).
> Bezug: [kalkulation-ausbau.md](kalkulation-ausbau.md) (Paket 3, Frage 5), [artikelanlage.md](artikelanlage.md)
> (Kreis 5, Vorlagen), [detailkalkulation-technologien.md](detailkalkulation-technologien.md),
> [vorgangskommunikation.md](vorgangskommunikation.md), Leitplanken B1, B4–B6, B9, F1–F5, F13, T4, T5, R1–R5.

## 1 Ziel

Eine Kundenanfrage bringt oft 20 bis 60 neue Zeichnungsteile (Drehen, Fräsen, Blech, sonstige Lohnfertigung).
Heute hieße das: je Teil eine Kalkulation einzeln anlegen, Kopf füllen, Seite wechseln. Ziel ist, dass Kalkulator und
AV eine solche Anfrage in einem Zug abarbeiten: Positionen in einem Schritt erfassen, je Position sofort die
Arbeitsgänge pflegen, mit einer Taste zur nächsten. Der Artikel entsteht dabei von selbst als **Vorartikel** und wird
erst zum Auftrag vervollständigt.

## 2 Ablauf

| Schritt | Wer | Was |
|---|---|---|
| 1 Anfrage anlegen | Vertrieb | Kopf: Kunde, Kundenreferenz, Eingang, Angebotsfrist. Vorgaben **für alle Positionen**: Staffelmengen, Hauptmenge, Preiseinheit, Schema, Stand der Materialpreise. |
| 2 Sammelerfassung (Eingabe seit 29.12.2026 nach Abschnitt 11) | Vertrieb | Positionen als Tabelle: Zeichnungsnummer, Index, Bezeichnung, Werkstoff, optional Menge und Verfahren. Eintippen (zur Vorschau erst mit Knopf oder `Strg+Enter`), **Einfügen aus der Zwischenablage** (Tabellenzeilen) oder CSV, beides gleich in die Vorschau. Sie nennt vorher Positionen, neue Vorartikel und vorhandene Artikel. Später: Zeichnungen aus `dms` hineinziehen, Zeichnungsnummer und Index werden aus dem Dateinamen vorgeschlagen (Muster je Mandant, z. B. `<Nummer>_<Index>.pdf`) und immer bestätigt. |
| 3 Prüfung beim Übernehmen | System | Je Zeile Dublettenprüfung (3.3), Vorartikel anlegen oder vorhandenen Artikel finden, Kalkulation mit den Vorgaben der Anfrage anlegen. Eine bekannte Zeichnung zeigt „schon kalkuliert, Index B“ und bietet die alte Kalkulation als Kopie an. |
| 4 Aufteilen | Kalkulator, AV | Jede Position hat einen **Bearbeiter**. Zuweisen einzeln, für markierte Zeilen oder „nehme ich“ beim Öffnen; Filter „meine“ und „ohne Bearbeiter“. |
| 5 Schnellkalkulation | Kalkulator, AV | Eine Seite: Positionsliste links, Position in der Mitte, Preis je Staffel rechts. Kein Seitenwechsel: `Strg+Enter` sichert und springt zur nächsten offenen eigenen Position, `Alt+↑/↓` blättert, `F3` zurück zur Anfrage. |
| 6 Status je Position | Kalkulator, AV | offen → in Arbeit → kalkuliert → freigegeben; daneben **Rückfrage** und **nicht machbar**, beide mit Pflichtgrund (Auswahl + Text). Rückfrage wird mit dem Modul `vorgang` ein Vorgang an den Vertrieb. |
| 7 Übersicht | alle | Liste mit Status, Bearbeiter, Preis der Hauptmenge, Hinweisen; Fortschrittsbalken und Zähler („7 von 40 kalkuliert, 2 Rückfragen“). |
| 8 Angebot | Vertrieb | Alle freigegebenen Positionen gehen als Positionen ins Angebot (Modul `angebot`); „nicht machbar“ erscheint dort als abgelehnte Position mit Grund. |
| 9 Auftrag | Vertrieb, AV | Bestellte Positionen werden Auftragspositionen; ihre Vorartikel werden freigegeben (3.4). |

**Schnell wird es durch vier Dinge:**

- **Arbeitsgangfolgen:** benannte Vorlagen im Modul `kalkulation` (z. B. „Drehteil von der Stange“: Sägen → CNC-Drehen →
  Entgraten → Prüfen, mit Arbeitsplatz und Richtzeiten). `F7` füllt die Arbeitsgänge; je Mandant pflegbar. Der
  Vorschlag kommt aus der Vorlage des Vorartikels (`drehteil`, `fraesteil`, `blechteil` …).
- **Ähnlichteile:** Treffer nach Kunde, Werkstoff, Verfahren und Abmessung; „kopieren“ übernimmt Arbeitsgänge und
  Material einer vorhandenen Kalkulation (auch einer anderen Position derselben Anfrage).
- **Einmal für alle:** Staffeln, Preiseinheit, Schema und Materialpreisstand stehen an der Anfrage und gelten als
  Vorgabe; je Position übersteuerbar, Abweichungen sind markiert. Sammeländerung für markierte Positionen (Staffel,
  Werkstoff, Arbeitsgangfolge, Bearbeiter).
- **Schätzen oder rechnen:** Eine eingetippte Zeit ist eine **Schätzung**, die Detailkalkulation liefert eine
  **gerechnete** Zeit. Die Herkunft steht je Arbeitsgang und verdichtet an der Position (B6); ein Angebot darf auf
  Schätzungen beruhen, vor der Freigabe ist sichtbar, welche Positionen nur geschätzt sind.

**Mehrere Bearbeiter, kein Überschreiben:** Jede Position ist eine eigene Kalkulation mit eigener Zeilenversion; wer
an Position 7 arbeitet, stört Position 8 nicht. Öffnet jemand eine fremde Position, steht dort „in Arbeit bei …“,
ändern geht erst nach „übernehmen“ (bewusster Wechsel des Bearbeiters, protokolliert). Sichern auf einem veralteten
Stand führt wie überall zur Meldung mit „Neu laden“ (B9). Kopf und gemeinsame Vorgaben der Anfrage haben eine eigene
Zeilenversion; eine geänderte Vorgabe wirkt auf fremde Positionen erst beim nächsten Öffnen als Hinweis mit Knopf (B7).

Tastatur (B4): `Strg+S`, `Esc`, `Einfg` (Arbeitsgang), `F6` (Detailkalkulation) bleiben gleich belegt; neu sind
`Strg+Enter` „Sichern und nächste“, `F7` Arbeitsgangfolge, `F8` „Kalkulieren ab nächster offener“.

## 3 Vorartikel

### 3.1 Drei Wege

| Kriterium | (a) echter Artikel im Status „Vorartikel“, endgültige Nummer aus Kreis 5 | (b) eigener vorläufiger Kreis, neue Nummer zum Auftrag | (c) nur Anfrageposition, kein Artikel (Stand Frage 5) |
|---|---|---|---|
| Viele Anfragen werden nie Aufträge | Stamm wächst, bleibt aber über den Status ausgeblendet | wie (a), dazu ein zweiter Kreis | Stamm bleibt leer |
| Nummernverbrauch | Kreis 5 hat rund 10 Mio. Nummern (3.5) | spart Nummern in Kreis 5, die niemand braucht | keiner |
| Wiedererkennen derselben Zeichnung | eine Stelle: Artikel + Indexliste in `material` | wie (a) | nur über Suche in alten Kalkulationen; Kunde ist dort bis `partner` Freitext |
| Indexänderung zwischen Anfrage und Auftrag | neuer Index am selben Artikel, Kalkulation bekommt „neuer Index“ | wie (a) | kein Ort für die Indexhistorie; entsteht erst beim Auftrag |
| F3 (Zeichnung mit Index am Artikel) | erfüllt ab der Anfrage; Zeichnungsdatei hängt sofort richtig | erfüllt, Dokumente müssen beim Nummernwechsel mitziehen | Zeichnung hängt an der Kalkulation und muss beim Auftrag umgehängt werden |
| F5 (Vorgang speichert Artikel + Index) | wörtlich erfüllt | erfüllt, aber der Bezug ändert sich | nur als Auslegung erfüllt |
| F13 (Nummer unveränderlich) | erfüllt | **verletzt**: dasselbe Teil hat zwei Nummern, alte Belege zeigen die alte | – |
| Suche und Listen | Vorgabe-Filter „ohne Vorartikel“ nötig | wie (a) | sauber |
| Übergang zum Auftrag | ergänzen und freigeben | umnummerieren, alle Bezüge nachziehen | Artikel neu anlegen, Daten übernehmen |
| Aufräumen | Archivieren nach Frist | wie (a) | nichts zu tun |

### 3.2 Empfehlung: (a)

Der Vorartikel ist ein normaler Artikel der Art 5 (Fertigteil) bzw. 6 (Baugruppe) mit **endgültiger Nummer** und
einem neuen **Artikelstatus**. (b) bringt gegenüber (a) nur einen Nachteil mehr (zweite Nummer). (c) hält den Stamm
sauber, bezahlt das aber genau dort, wo es in der Lohnfertigung weh tut: Wiederholanfragen werden nicht erkannt,
Zeichnung und Index haben vor dem Auftrag kein Zuhause, und beim Auftrag wird doch alles noch einmal angefasst.
Die berechtigte Sorge hinter (c) – ein Stamm voller Teile, die es nie geben wird – löst (a) über Status,
Vorgabe-Filter und Archiv statt über das Weglassen des Artikels.

**Das ändert die Entscheidung zu Frage 5** aus [kalkulation-ausbau.md](kalkulation-ausbau.md) („Artikel freiwillig,
erst bei der Übernahme in den Auftrag verlangt“). Neu: Jede Kalkulation eines Zeichnungsteils trägt von Anfang an
Artikel + Index; der Artikel ist bis zum Auftrag ein Vorartikel und wird vom System angelegt, nicht vom Benutzer.
Was bleibt: Zeichnungsnummer und Index sind ab der ersten Sicherung Pflicht, und die vollständige Artikelanlage wird
erst zum Auftrag verlangt. Die Auslegung von F5 für die Anfragephase entfällt. Das braucht die Zustimmung des Nutzers
(Frage 1). Ohne installiertes Modul `material` (T4) bleibt der bisherige Weg: Zeichnungsnummer + Index als Text.

### 3.3 Regeln

| Thema | Regel |
|---|---|
| Artikelstatus | `Vorartikel` → `Freigegeben` → (`Archiviert`); Sperren bleibt der vorhandene Schalter. Zurück zu `Vorartikel` geht nur aus dem Archiv. |
| Anlage | nur über das Kommando `IVorartikel.AnlegenOderFinden(Kunde, Zeichnungsnummer, Index, Bezeichnung, Vorlage, Werkstoff?)`: idempotent, liefert bei Treffer den vorhandenen Artikel und legt höchstens den fehlenden Index an. Kein Durchlauf durch die geführte Anlage. |
| Dublettenschlüssel | Kunde + **normalisierte** Zeichnungsnummer (Großschrift, ohne Leerzeichen, Punkte, Bindestriche) = ein Artikel; der Index ist eine Zeile am Artikel. Gleiche Nummer bei anderem Kunden: Hinweis, kein Treffer. |
| Kunde am Artikel | neues Feld, bis `partner` Text, danach Partnernummer als fachlicher Schlüssel (T5). `material` prüft ihn nicht gegen `partner` (Stammdaten sind gerichtet: `partner` nutzt `material`); das tut das aufrufende Modul. |
| Pflichtfelder Vorartikel | Art, Vorlage, Bezeichnung, Zeichnungsnummer, Index (Status „in Arbeit“), Kunde, Basiseinheit Stk. Kann: Werkstoff, Kunden-Sachnummer. Die Vorlage ist am Vorartikel noch änderbar (das Verfahren steht erst nach der Kalkulation fest), ab Freigabe fest. |
| Pflichtfelder zur Freigabe | zusätzlich Werkstoff aus dem Stamm, Stückgewicht, Einheiten, Chargenpflicht/Zeugnis, Regenerat-Einordnung, bestellter Index „freigegeben“ mit Zeichnungsdokument (sobald `dms` da ist). Später: Arbeitsplan und Stückliste in `technik`. |
| Was ein Vorartikel darf | Kalkulation, Angebot, Erfassung einer Auftragsposition. **Nicht:** Lagerbuchung, Bestellung, Fertigungsauftrag, Auftragsbestätigung. |
| Sichtbarkeit | Artikelliste, Suchhilfen und `IArtikelAuskunft.SucheAsync` liefern in der Vorgabe **keine** Vorartikel und keine archivierten; Filter „mit Vorartikeln“ und eigener Zähler. `ArtikelInfo` erhält `Status`. |
| Indexänderung | Wird ein anderer Index bestellt als kalkuliert, bekommt der Artikel den neuen Index; die Kalkulation zeigt „neuer Index“ und wird als neue Version bewertet (Verhalten aus Paket 3). |

### 3.4 Übergang zum Auftrag

1. Der Vertrieb erfasst die Auftragsposition mit Artikel + Index aus dem Angebot. Bei einem Vorartikel steht die
   Position auf „wartet auf Artikelfreigabe“.
2. Es entsteht ein Vorgang „Artikel freigeben“ an die AV (mit `vorgang`; bis dahin die Arbeitsliste „Vorartikel mit
   Auftrag“ in `material`).
3. Die AV öffnet den Vorartikel in der geführten Anlage (vorbelegt aus Vorartikel und freigegebener Kalkulation:
   Werkstoff, Rohmaß, Fertiggewicht) und ergänzt die fehlenden Angaben.
4. Prüfung bei „Freigeben“: Pflichtfelder vollständig, bestellter Index vorhanden und freigegeben, Dublette erneut
   geprüft, Abweichung bestellter ↔ kalkulierter Index angezeigt. Recht `material.artikel.freigeben`. Ergebnis: Status
   `Freigegeben`, Ereignis `ArtikelFreigegeben`; die Auftragsposition wird frei.

Wiederholauftrag: Der Artikel ist schon freigegeben, es passiert nichts weiter.

### 3.5 Abgelehnte Anfragen, Aufräumen, Nummern

- Anfrage ohne Auftrag (abgelehnt, verloren, abgelaufen): Status und Grund stehen an der Anfrage; Kalkulationen und
  Vorartikel bleiben. Kommt dieselbe Zeichnung wieder, greift die Dublettenprüfung – auch für „nicht machbar“ („im März
  abgelehnt: Verzahnen nicht im Haus“).
- **Archivieren:** Vorartikel ohne Auftrag und ohne offene Anfrage werden nach einer Frist (Vorgabe 24 Monate, je
  Mandant einstellbar) in einer Liste vorgeschlagen und gesammelt bestätigt. Archivierte sind überall ausgeblendet,
  werden von der Dublettenprüfung aber gefunden und dabei wieder zum Vorartikel. Gelöscht wird nichts (F13). Ob ein
  Artikel noch gebraucht wird, beantworten die Belegmodule über einen Erweiterungspunkt (R4).
- **Löschen** gibt es nur für einen Irrtum: in den ersten 24 Stunden, nie zum Auftrag freigegeben, nicht erneut angefragt, ohne
  Verwendung. Sonst nennt die Meldung den Grund und verweist auf Sperren (mit Pflichtgrund) oder Archivieren.
- **Nummernverbrauch Artikel:** Kreis `material.artikel.fertigteil` 50000001–59999999, rund 10 Mio. Nummern. Bei 400
  neuen Positionen je Arbeitstag × 250 Tage = 100.000 Vorartikel im Jahr reicht der Kreis rund 100 Jahre;
  Wiederholanfragen verbrauchen nichts. Die Warnschwelle aus SNRO gilt unverändert.
- **Weitere Kreise** (je Mandant erweiterbar): Kalkulation `kalkulation.kalkulation` 10000001–99999999 (eine je
  Position, 100.000 im Jahr → 900 Jahre; heute ohne Bereich, mit Paket N1 nachziehen). Anfrage `kalkulation.anfrage`
  1000001–9999999 (selbst bei 400 Anfragen je Tag 90 Jahre). Die Positionsnummer ist eine laufende Zahl je Anfrage
  (1 bis 9999), kein Nummernkreis; mehr Positionen sind fachlich eine zweite Anfrage.

## 4 Einordnung ins Zielmodell

| Objekt | Besitzer (Schicht) | Begründung |
|---|---|---|
| Vorartikel, Dublettenprüfung, Freigabe, Archiv | `material` (2) | Es ist ein Artikel mit Status; Index und Zeichnung gehören dorthin (F3). |
| **Anfragemappe**: Kopf, gemeinsame Vorgaben, Positionen mit Status, Grund und Bearbeiter; Arbeitsgangfolgen | `kalkulation` (3) | Arbeitsvorrat von Kalkulator und AV; jede Position **ist** eine Kalkulation. Die Schnellkalkulation muss in den Seiten von `kalkulation` liegen (Seiten eines Moduls importieren keine fremden Seiten). |
| Kaufmännische Anfrage und Angebot: Ansprechpartner, Bedingungen, Ausgabe, Nachfassen, gewonnen/verloren | `angebot` (4) | wie im Zielmodell; kommt später und verweist abwärts auf die Mappe. |
| Auftragsposition, Sperre „wartet auf Artikelfreigabe“ | `auftrag` (4) | abonniert `ArtikelFreigegeben`. |

Verweise nur abwärts: `kalkulation` → `material` (`IVorartikel`, `IArtikelAuskunft`), `ressourcen`; `angebot` →
`kalkulation` (`IKalkulationAuskunft`, neu `IAnfragemappe`: Mappe anlegen, Positionen lesen). Solange `angebot` fehlt,
trägt die Mappe Kunde (Text), Kundenreferenz, Eingang und Frist selbst – die Felder sind im Kalkulationskopf ohnehin
vorgesehen. Mit `angebot` bleibt die Mappe bestehen und erhält den `Objektbezug` der Anfrage als Herkunft (Kern-Werttyp,
kein Vertragsverweis nach oben). Nach oben nur Ereignisse: `ArtikelFreigegeben` (`material`), `KalkulationFreigegeben`
und neu `AnfragemappeKalkuliert` (`kalkulation`).

Verworfen: `angebot` vorziehen und die Anfrage dort ansiedeln. Dann läge die Positionsnavigation in einem Modul, das
die Kalkulationsseiten nicht einbinden darf, und `angebot` entstünde vor `partner`, `preise`, `dms` und `vorgang`.

**Rechte und Rollen** (Nutzerentscheidung 21.12.2026: AV und Kalkulation arbeiten eng zusammen)

| Recht | Zweck | Vertrieb | Kalkulator | AV |
|---|---|---|---|---|
| `kalkulation.anfrage.anzeigen` | Mappe und Positionsstatus sehen | ✓ | ✓ | ✓ |
| `kalkulation.anfrage.pflegen` | Kopf, Positionen erfassen, Bearbeiter zuweisen | ✓ | ✓ | ✓ |
| `kalkulation.kalkulation.anlegen` / `.pflegen` | Kalkulation anlegen; Arbeitsgänge, Rüst- und Stückzeiten, Material ändern; Status und Grund setzen | – | ✓ | ✓ |
| Feldrechte Kosten und Sätze, Verkaufspreis | Herstellkosten, Sätze, Preis je Staffel sehen | nur Preis (Preisgrenze einzeln) | ✓ | ✓ |
| Zuschläge und Gewinn ändern, `…kalkulation.loeschen`, `…kalkulation.freigeben` | Schema-Sätze übersteuern, löschen, freigeben | – | ✓ | – (Annahme) |
| `kalkulation.arbeitsgangfolge.pflegen` | Vorlagen pflegen | – | ✓ | ✓ |
| `material.vorartikel.anlegen` | Vorartikel über das Kommando (kein MM01-Recht nötig) | ✓ | ✓ | ✓ |
| `material.artikel.freigeben`, `.archivieren` | Vorartikel vervollständigen, freigeben, archivieren | – | – | ✓ |

Administrator: alles. T-Codes: `KA21` Anfrage anlegen, `KA22` bearbeiten (mit Ansicht „Kalkulieren“), `KA23`
anzeigen; `MM05` Vorartikel freigeben (Arbeitsliste).

## 5 Textvorschläge (21.12.2026 in ARCHITEKTUR.md und BACKLOG.md übernommen)

**ARCHITEKTUR.md, Zielmodell, Tabelle „Module“:**

- `material`, Verantwortung ergänzen: „… Artikel mit Index **und Status (Vorartikel, freigegeben, archiviert),
  Dublettenprüfung je Kunde und Zeichnung** …“; Bietet: „K `IVorartikel`“; Ereignisse: „`ArtikelFreigegeben`“.
- `kalkulation`, Verantwortung: „… Staffel, Technologiedaten, **Anfragemappe (Sammelerfassung, Positionsstatus,
  Bearbeiter, Arbeitsgangfolgen)**“; Eigene Daten: „Anfragemappe, Arbeitsgangfolge“; Bietet: „K `IAnfragemappe`“;
  Ereignisse: „`AnfragemappeKalkuliert`“.
- `angebot`, Verantwortung: „**Kaufmännische** Anfrage, Angebot mit Positionen …; die Kalkulation der Positionen läuft
  in der Anfragemappe von `kalkulation`“.
- „Wo die Kernobjekte wohnen“, neue Zeile: „Anfrage mit Positionen (Kalkulationsvorrat) | `kalkulation` (kaufmännischer
  Beleg und Angebot in `angebot`, Vorartikel in `material`)“.
- Querschnitt „Artikel und Index“ ergänzen: „Zeichnungsteile haben ab der Anfrage einen Artikel (Vorartikel); nur
  freigegebene Artikel dürfen in Lager, Einkauf und Fertigung verwendet werden.“

**BACKLOG.md, „Als Nächstes“, neuer Punkt nach 5:**

> 5a. **Anfragebearbeitung** nach [Konzept](konzepte/anfragebearbeitung.md): Vorartikel (Status am Artikel, Kommando,
> Dublettenprüfung, Freigabe) mit N2/N3; Anfragemappe mit Sammelerfassung, Bearbeiter je Position und
> Schnellkalkulation nach Kalkulation Paket 3; Anbindung an `partner`, `dms`, `vorgang`, `angebot`, `auftrag` jeweils
> mit dem Modul. Ändert Frage 5 der Kalkulation: Artikel ab der Anfrage als Vorartikel. Rolle AV erhält Anlegen und
> Pflegen von Kalkulationen sowie die Feldrechte Kosten und Preis.

Unter „Annahmen“: „Kunde am Vorartikel und an der Anfragemappe ist bis `partner` Freitext; Zuordnung zu Partnernummern
einmalig über eine Zuordnungsliste.“ – „Zuschläge/Gewinn ändern, Löschen und Freigeben bleiben beim Kalkulator.“

## 6 Pakete und Reihenfolge

GUI-Rahmen → Kalkulationsseite → N1/N2 → **A1** → N3 → Detailkalkulation Grundlage → Fräsen → Kalkulation Paket 3 →
**A2 → A3** → Paket 4 → `partner` → `preise` → `dms` → `vorgang` → `angebot` (**A4** jeweils mit dem Modul).

| Paket | Inhalt | Braucht | Testideen |
|---|---|---|---|
| **A1 Vorartikel** (`material`) | Artikelstatus, Feld Kunde (Text), normalisierte Zeichnungsnummer, Kommando `IVorartikel`, Freigabeprüfung, Filter in Liste/Suche/Auskunft, Archivliste, Arbeitsliste `MM05` | N2 (Kreise, Vorlagen); N3 nutzt dieselbe Führung für die Freigabe | FsCheck: Normalisierung idempotent, zwei Schreibweisen derselben Zeichnung ergeben nie zwei Artikel; Datenbank: 100 parallele `AnlegenOderFinden` mit demselben Schlüssel → ein Artikel, eine Nummer; Statusautomat; Suche ohne Filter liefert keinen Vorartikel; Rechte; E2E Freigabe als AV |
| **A2 Anfragemappe** (`kalkulation`) | Kopf mit Kunde als Text, Vorgaben für alle, Sammelerfassung (Tabelle, Zwischenablage, CSV), Positionsliste mit Status, Grund, Bearbeiter, Fortschritt, Dublettenhinweis, Filter „meine“, `KA21`–`KA23`; Rolle AV erweitern | Kalkulation Paket 3 (Kopf, Versionen, Staffeln, Artikel + Index), A1 | Vitest: Einfügeparser (Tab, Semikolon, Anführungszeichen, leere Zeilen, 500 Zeilen); Übernahme idempotent (zweimal einfügen ≠ doppelte Positionen); Vorgabe ändern wirkt nur auf nicht übersteuerte Positionen; Statusübergänge mit Pflichtgrund; AV sieht Kosten, ändert Zeiten, kann nicht freigeben (Host-Test je Recht); E2E „40 Positionen einfügen“; a11y, Visual hell/dunkel, B13 |
| **A3 Schnellkalkulation** (`kalkulation`) | Ansicht „Kalkulieren“ mit Positionsliste, Weiter/Zurück, Arbeitsgangfolgen (Stamm + Übernehmen), Ähnlichteile kopieren, Sammeländerung, Kennzeichen geschätzt/gerechnet, „übernehmen“ fremder Positionen | A2; Detailkalkulation Grundlage (und Fräsen) für „gerechnet“ | Kopie einer Arbeitsgangfolge rechnet gleich der Handeingabe; E2E nur Tastatur: 5 Positionen ohne Maus, keine Eingabe verloren; zwei Sitzungen: fremde Position ist schreibgeschützt bis „übernehmen“, veralteter Stand → 409 mit „Neu laden“; ungesicherte Änderung + Blättern fragt nach |
| **A4 Anbindungen** | `partner`: Kunde Text → Partnernummer; `dms`: Zeichnungen ablegen, Dateiname → Nummer/Index; `vorgang`: Rückfrage und „Artikel freigeben“ als Vorgangstypen; `angebot`: Angebot aus der Mappe; `auftrag`: Sperre bis Freigabe | das jeweilige Modul | Dateinamenmuster datengetrieben; Ereignis `ArtikelFreigegeben` doppelt zugestellt = einmal gewirkt; Belegfluss Anfrage → Angebot → Auftrag |

**Früh ohne `partner`, `dms`, `angebot` baubar:** A1 bis A3 vollständig (Kunde als Text, Zeichnung als Nummer ohne
Datei, Angebot vorerst als Liste der freigegebenen Preise aus der Mappe). Die Kalkulationsseite (G2) sollte schon
jetzt so geschnitten werden, dass links eine schmale Positionsliste Platz hat.

**Risiken**

| Risiko | Gegenmaßnahme |
|---|---|
| Stamm füllt sich mit Vorartikeln, Listen werden unbrauchbar | Vorgabe-Filter überall, Test „Suche ohne Filter liefert keinen Vorartikel“, Archivliste |
| Dubletten trotz Prüfung (Schreibweisen, Freitext-Kunde) | Normalisierung, Hinweis bei gleicher Nummer und anderem Kunden, Zusammenführen = einen sperren mit `ersetzt_durch`; mit `partner` wird der Kunde eindeutig |
| Zwei Benutzer erfassen dieselbe Zeichnung gleichzeitig | eindeutiger Index auf Mandant + Kunde + normalisierte Nummer, Kommando idempotent |
| Zwei Personen bearbeiten dieselbe Position | Bearbeiter je Position, „übernehmen“ statt stiller Änderung, Zeilenversion je Kalkulation (B9) |
| Zwei „Anfragen“ (Mappe und kaufmännischer Beleg) verwirren | in der Oberfläche heißt beides „Anfrage“ mit derselben Nummer; `angebot` legt die Mappe selbst an |
| Schätzungen landen ungeprüft im Angebot | Herkunft sichtbar, Zähler „davon geschätzt“ vor der Freigabe |
| Vorartikel gelangt in Fertigung oder Lager | Prüfung in den Kommandos der Belegmodule gegen `ArtikelInfo.Status`, Test je Modul |

## 7 Fragen an den Nutzer

**Entschieden 21.12.2026: alle vier Fragen nach Empfehlung.**

1. **Vorartikel als echter Artikel mit endgültiger Nummer (Weg a) – und damit Frage 5 ändern?**
   *Empfehlung: ja.* Eine Nummer von der Anfrage bis zur Lieferung, Wiederholanfragen und Indexänderungen werden
   erkannt, die Zeichnung hat sofort ihren Platz; der Stamm bleibt über Status, Filter und Archiv sauber.
2. **Wann entsteht der Vorartikel: beim Übernehmen jeder Position oder erst beim ersten Sichern der Kalkulation?**
   *Empfehlung: beim Übernehmen.* Dann werden auch abgelehnte und nie kalkulierte Teile wiedererkannt, und die
   Zeichnung kann sofort am Artikel abgelegt werden. Der Nummernverbrauch ist unkritisch (3.5).
3. **Wer gibt den Vorartikel zum Auftrag frei?** (a) die AV mit eigenem Recht; der Vertrieb darf den Auftrag erfassen,
   bestätigt wird erst nach der Freigabe. (b) der Vertrieb selbst. *Empfehlung: (a).* Werkstoff, Zeugnis, Gewicht und
   Index sind Fertigungsangaben; der Vertrieb wird nicht aufgehalten, weil die Erfassung möglich bleibt.
4. **Archivieren von Vorartikeln ohne Auftrag:** (a) Vorschlagsliste nach 24 Monaten, bestätigt durch die AV;
   (b) automatisch; (c) nie. *Empfehlung: (a).* Automatik überrascht, „nie“ lässt die Liste der Vorartikel
   unbegrenzt wachsen; die Frist ist je Mandant einstellbar.

## 8 Zeichnungen auslesen und Zuständigkeit (Nutzer 22.12.2026)

**Paket A5, direkt nach der Anfragemappe (A2):** Zeichnungen (einzeln oder viele) auf die Anfrage ziehen, Angaben aus dem Schriftfeld
übernehmen, bestätigen, Vorartikel entsteht mit angehängter Zeichnung.

1. **Auslesen in dieser Reihenfolge:** Text im PDF, dann OCR für Scans; aus STEP Außenmaße, Volumen und Gewicht.
2. **Vorgeschlagen werden** Zeichnungsnummer, Index, Benennung, Werkstoff, Gewicht, Oberfläche. Toleranzen und Passungen
   erscheinen nur als Hinweis und gehen nicht in die Kalkulation ein.
3. **Immer bestätigen:** Zeichnung und Vorschläge nebeneinander, Unsicheres markiert; nichts wird ungeprüft gesichert.
   Die Dublettenprüfung läuft auf dem bestätigten Wert.
4. **Lage des Schriftfelds je Kunde** wird aus den Bestätigungen gemerkt (mit `partner` am Kunden).
5. **Vertraulich:** Das Auslesen läuft auf dem eigenen Server; Zeichnungen gehen nicht an fremde Dienste.
6. Hochgeladene Dateien sind nicht vertrauenswürdig: Typ und Größe prüfen, Auslesen getrennt vom Host mit Zeit- und
   Speichergrenze.

**Zuständigkeit geteilt:** Der Vertrieb legt Zeichnungen ab und bestätigt Kunde, Nummer, Index und Benennung.
Kalkulation und Arbeitsvorbereitung ergänzen Werkstoff, Rohmaß und Arbeitsgänge. Die Arbeitsvorbereitung gibt zum
Auftrag frei. Das ist die Vorgabe der Standardrollen und je Rolle änderbar.

## 9 Ergänzungen aus dem Praxisweg (Nutzer 22.12.2026)

Der Weg von der Anfrage bis zur Kalkulation wurde mit sieben Teilen durchgespielt. Freigegebene Ergänzungen:

1. **Termine:** Wunschtermin des Kunden am Kopf und je Position, dazu die eigene Lieferzeit je Position (Eingabe, später
   aus der Terminierung).
2. **Index offen:** Fehlt der Index auf der Zeichnung, wird die Position mit diesem Kennzeichen erfasst und steht auf
   „Rückfrage“. Kalkulieren ist möglich, Freigeben nicht. Der nachgereichte Index **ersetzt** das Kennzeichen, es entsteht
   keine zweite Indexzeile. Das präzisiert „Index immer Pflicht“ (Kalkulation Frage 5): Pflicht ist die Angabe oder „offen“.
3. **Werkstoff wie auf der Zeichnung:** Der Text der Zeichnung (z. B. „42CrMo4+QT“, „C45 (1.0503)“, „EN AW-6082 T6“) wird
   gespeichert; das System schlägt Werkstoff und Zustand vor und blockiert die Erfassung nie.
4. **Tippfehler:** Der Vertrieb darf selbst erfasste Vorartikel berichtigen, solange sie nicht kalkuliert sind.
5. **Oberfläche und Gewicht laut Zeichnung** haben Felder am Vorartikel (Ziel für A5) und werden in der Kalkulation
   angeboten, das Gewicht wird mit dem berechneten verglichen.
6. **Abweichungen melden:** Bekannte Zeichnung mit anderem Werkstoff oder Verfahren wird angezeigt, nicht still verworfen.
7. **Neuer Index am freigegebenen Artikel** erscheint in MM05 als Aufgabe für die Arbeitsvorbereitung.
8. **Staffelübersicht:** Alle Positionen mit allen Staffelpreisen auf einer Seite, Export als CSV; nicht machbare und offene
   Positionen sind ausgewiesen. Gilt bis `angebot`.
9. **Dateien** an Position und Artikelindex über das vorgezogene `dms`-Minimum.

## 10 Nachkalkulation (gebaut in Welle 7)

Ändert der Vertrieb an einer kalkulierten oder freigegebenen Position Angaben, die den Preis bestimmen, erfährt es der Kalkulator, und die nächste
Fassung rechnet damit. Die freigegebene Fassung bleibt unverändert gültig.

### Weg

| Wer | Was | Klicks |
|---|---|---|
| Vertrieb (KA22) | Angaben an der Position oder Mengen im Kopf ändern, Sichern. Das System fragt „Nachkalkulieren lassen?“ mit Bearbeiter und Frist | 1 (Enter) |
| Kalkulator | Aufgabe „Nachkalkulieren“ öffnet die Position; oben stehen Angaben und Preise bisher und neu nebeneinander | 1 |
| Kalkulator | Nur Mengen neu und nichts zu prüfen: „Übernehmen und freigeben …“, dann „Freigeben“ | 2 |
| Kalkulator | Sonst: „Neue Fassung anlegen“, die genannten Punkte prüfen, „Freigeben“, bestätigen | 3 |
| Vertrieb | Aufgabe „Neue Preise anbieten“; die Position zeigt den neuen Preis und „Neue Fassung … ist frei.“ | – |

„Später“ ändert nichts: Die Position trägt dann den Hinweis „noch nicht nachkalkuliert“, der Befehl steht im Menü der Position.

### Regeln

- **Was zählt:** Mengen, Zeichnungsindex, Werkstoff, Oberfläche, Beistellung. Bezeichnung, Bemerkung, Termine, Gewicht und Kunden-Sachnummer lösen nichts aus, eine
  andere Schreibweise (Leerzeichen, Groß/klein) auch nicht. Eine Menge ist nur neu, wenn es zu ihr noch keinen Preis gibt; eine weggelassene oder zur Hauptmenge
  gewordene Menge braucht keine neue Fassung.
- **Verglichen** wird mit der `Rechengrundlage`, die beim Kalkulieren an der Position festgehalten wird. Positionen aus der Zeit davor haben keine: Bei ihnen werden
  zunächst nur Mengen und Index verglichen; vor der nächsten Änderung wird die Grundlage nachgetragen, danach zählt alles.
- **Vorschlag:** der bisherige Bearbeiter, sonst der Kalkulator der Anfrage; Frist zwei Arbeitstage, höchstens die Angebotsfrist.
- **Stand** steht an der Position (`Nachkalkulationsstand`): Angefragt → Begonnen → Freigegeben. Begonnen ist, sobald eine Fassung mit den neuen Angaben gesichert ist, auch
  über „Neue Version“ in KA02. Wird sie verworfen, ist die Nachkalkulation wieder angefragt.
- **Rücknahme** durch den Vertrieb nur im Stand Angefragt; sie stellt die kalkulierten Angaben wieder her. Ändert er selbst alles zurück, erledigt sich die Nachkalkulation.
- **Neue Fassung:** Alles wird übernommen, dazu die neuen Angaben. Den Werkstoff ersetzt das System nur in einem einzelnen Zuschnitt und nur, wenn der Stamm ihn kennt; sonst steht unter
  „Zu prüfen“, was fehlt. Eine neue Oberfläche ist immer zu prüfen, ebenso Mengen außerhalb der kalkulierten Spanne (Verfahren und Vorrichtung
  können andere sein). War die Position nur kalkuliert und nie freigegeben, wird ihre Version geändert statt eine neue angelegt; ihr alter Preis ist danach nicht mehr zu sehen.
- **Gleichzeitig:** Beide Rollen ändern dieselbe Zeile mit Versionsprüfung. Wer mit altem Stand kommt, bekommt 409 mit Klartext und „Neu laden“. Ändert der Vertrieb während der
  Nachkalkulation weiter, warnt die Freigabe und verlangt einen Grund oder die nochmalige Übernahme.
- **Kosten:** Mappe, Aufgaben und Verträge enthalten nur Preise bzw. gar keine Beträge. Der Vergleich verlangt `kalkulation.kalkulation.aendern`.

### Unbekannter Werkstoff

Kennt der Stamm den Werkstofftext nicht und hat auch der Artikel keinen, verlangt die Freigabe eine Bestätigung („Werkstoff der Anfrage konnte nicht geprüft werden“). Der Dialog
führt zum Artikel; ist der Werkstoff dort zugeordnet, prüft die Freigabe wieder selbst. Die Bestätigung steht im Protokoll. Ohne Materialpositionen gibt es nichts zu vergleichen.

## 11 Einfachere Bedienung: eine Tabelle, ein Einstieg (Entwurf 28.12.2026, in Arbeit)

> **Schritte 1 bis 4 sind gebaut (29.12.2026):** Karte „Teile“ mit Eingabezeile, Mengen je Zeile, Vorschlägen und Klartext in der Spalte Artikel; Ablagefläche oben, Bilanzzeile, kurzer Kopf.
> Entfernen nimmt den unbenutzten Vorartikel mit, die Zeichnungsnummer lässt sich in der Zeile berichtigen, eine Zahl heißt „nur diese Menge“. Ein Teil ohne Zeichnung bekommt eine Ersatzkennung und keine Rückfrage. Entscheidungen und Messungen: Abschnitt 11.11.
>
> **Schritte 5 und 6 sind gebaut (29.12.2026):** Mail (`.eml`, `.msg`), eingefügter Text und Brief als PDF füllen Kopf und Teile, je Wert mit Quelle und Stufe; Anhänge laufen wie abgelegte Dateien.
> Abweichungen: `Ausleseergebnis` trägt nur das Kennzeichen `Anschreiben`, die Tabelle kommt über `IMailauslesung`; statt „Positionstabelle gefunden: übernehmen?“ stehen die Zeilen gleich ungesichert da;
> die Fundstelle ist Datei, Seite und Zeile mit Zitat, kein Rahmen auf dem Blatt. Offen: Schritte 7 und 8.

**Entschieden am 28.12.2026 nach Empfehlung** (Skizze vom Inhaber bestätigt, Einzelfragen im Rahmen seines Auftrags): Sichern mit Strg+S; ungenutzter Vorartikel geht mit der Position; Ersatzkennung für Teile ohne Zeichnung; Zuschnitte vorerst nicht in dieselbe Tabelle.

Anlass: Der Inhaber findet das Hinzufügen von Positionen von Hand nicht eingängig; nicht jeder Kunde schickt eine Tabelle mit Staffelmengen. Die Richtung (eine Ablagefläche,
eine Tabelle zum direkten Eintippen, Mengen je Zeile) hat er an einer Skizze bestätigt. Grundlage ist ein Durchspielen von acht Fällen am 28.12.2026 an der Oberfläche
(1707 × 960, Rolle mit allen Rechten, erfundene Unterlagen). Leitplanken: B4, B13, B14, F13, F16, S12, T15.

### 11.1 Befund aus dem Durchspielen (vor dem Umbau)

Gezählt sind Handgriffe (Klick, Taste, Datei ablegen) und getippte Felder; „Stellen“ sind Punkte, an denen ein Neuling nicht weiterweiß.

| Fall | Heute | Stellen heute | Geplant |
|---|---|---|---|
| a Mail + 1 Zeichnung, „Preis für 10/50/100 Stück“ | 2 Handgriffe, 3 Felder (Kunde, Mengen, Frist). Die Zeichnung wird vollständig gelesen, die Mail nur abgelegt | 0 | 2 Handgriffe, 0–1 Felder: Mengen, Frist und Ansprechpartner kommen aus der Mail und werden angesehen |
| b 3 Zeichnungen, Mengen je Teil im Mailtext | 5 Handgriffe + je Teil 4 (Befehle → „Angaben und Mengen“ → Feld → Sichern) = 17, 4 Felder | 2: Mengenspalte fehlt neben dem Blatt; Mengen je Teil liegen hinter einem Menü | 4 Handgriffe, 0–1 Felder mit Mailtext; ohne Auslesen 7 (Mengen direkt in der Zeile) |
| c Telefon, 2 Teile von Hand | 5 Tasten, 12 Felder | 2: Ohne Zeichnungsnummer geht keine Zeile, man erfindet eine; Menge gibt es erst in der Vorschau | 3 Tasten, 7 Felder (Bezeichnung, Werkstoff, Menge je Teil; Kunde) |
| d Anfrage als PDF-Brief mit Tabelle | Der Brief wird als Zeichnung behandelt: eine Fehlerzeile „kein Schriftfeld erkannt“. Danach alles von Hand: 23 Felder | 1 | 2 Handgriffe, 0 Felder (Stufe 2); bis dahin Tabelle im PDF markieren und einfügen: 3 Handgriffe |
| e 20 Teile aus einer Tabelle | 3 Handgriffe, 1 Feld (Kunde) | 0 | unverändert 3 |
| f Zuschnitte ohne Zeichnung | Hinweis führt aus der Anfrage hinaus ins Angebot; Kunde dort noch einmal | 1 | Verweis nimmt Kunde und Anfrage mit (11.8 Schritt 7) |
| g Teil bekannt, neuer Index | 3 Handgriffe. Die Zeile sagt „neu · Artikel …“, nicht dass nur der Index neu ist | 1 | 3; Spalte Artikel sagt „vorhanden, neuer Index C (bisher B)“ |
| h Berichtigen und Entfernen | Bezeichnung, Werkstoff, Index: 4 Handgriffe im Dialog. Zeichnungsnummer: nur in `MM05` („Berichtigen“), rund 6 mit Modulwechsel. Entfernen: 3, der Vorartikel bleibt und ist einzeln in `MM02` zu löschen (5) | 2 | Zelle ändern und sichern: 2–3. Entfernen: 2, ein ungenutzter Vorartikel geht mit |

Die größten Hürden heute: (1) Drei Eingabewege an drei Orten (Textfeld, vier Einzelfelder, Dateifläche) in einer Seitenkarte, das Ergebnis erscheint woanders als „Vorschau“.
(2) Mengen je Teil sind nicht dort, wo das Teil steht; die Positionsliste zeigt Mengen gar nicht. (3) Ein Teil ohne Zeichnungsnummer lässt sich nicht erfassen.
(4) Mailtext und Anschreiben werden nicht gelesen. (5) Ein falscher Vorartikel bleibt beim Entfernen der Position zurück.

**Was heute schon gelesen wird:** aus der Zeichnung (PDF mit Text, Scan, Dateiname, STEP) Zeichnungsnummer, Index, Benennung, Werkstofftext, Gewicht, Oberfläche, mit Fundstelle auf dem
Blatt und Stufe der Verlässlichkeit; aus Tabellen alle Spalten samt Menge und Staffel je Zeile; das Verfahren aus der Benennung; der Werkstoff wird dem Stamm zugeordnet; bekannte
Zeichnungen und andere Schreibweisen werden erkannt. Je Kunde gelernt: Lage des Schriftfelds und die Mengen seiner letzten Anfrage.
**Was fehlt:** Mengen, Frist, Kundenreferenz, Kunde und Ansprechpartner aus Mail oder Anschreiben; Positionstabelle aus einem PDF; Zuordnung Menge zu Zeichnung; Maße (kein Geometriekern).

### 11.2 Seite nach dem Umbau

```
Anfrage anlegen                                   [Anfrage sichern  Strg+S]  [Zur Liste F3]
┌────────────────────────────────────────────────────────────────────────────────────────┐
│  Mail, PDF, STEP oder Tabelle hier hineinziehen oder einfügen (Strg+V)  [Dateien …]   │
└────────────────────────────────────────────────────────────────────────────────────────┘
Kunde* [ ……………… ]  Referenz [ …… ]  Angebot bis [ …… ]              [weitere Kopfdaten ▾]
Mengen für alle Teile [ 10 / 50 / 100 ] Stk   Preis in der Liste bei [ 10 ]   je [ 1 ] Stk
┌─Teile──────────────────────────────────────────────────────────────────────────────────┐
│Pos Zeichnung  Index Bezeichnung        Werkstoff  Mengen          Artikel              │
│ 1  ZN-1001    B     Flansch            1.4301     10 / 50 / 100   wird neu angelegt  ● │
│ 2  ZN-1002    C     Distanzhülse       42CrMo4    500 / 1000 (eigene) vorhanden 5000…  │
│ 3  ZN-1003    offen Abdeckblech        EN AW-5754 50 (eigene)     neuer Index an 5000… │
│ +  [        ] [   ] [                ] [        ] [             ]                      │
└────────────────────────────────────────────────────────────────────────────────────────┘
 ● noch nicht gesichert · 3 Teile: 1 neu, 1 vorhanden, 1 mit neuem Index · gesichert wird mit Strg+S
 Herkunft (Zeile 2, Mengen): aus der Mail „NK … Distanzhülse: 500 / 1000 Stk“ · unsicher: F4 bestätigt
```

- **Ein Einstieg.** Die Ablagefläche nimmt alles: Zeichnungen und STEP werden gelesen, Tabellen (Datei oder Zwischenablage) werden Zeilen, Mails und Anschreiben werden abgelegt und ab
  Stufe 1 gelesen. Die Seitenkarte „Sammelerfassung“, „Zur Vorschau“ und die eigene Karte „Vorschau“ entfallen. Sind Teile da, schrumpft die Fläche auf eine Zeile (B13).
- **Eintippen in der Tabelle.** Die letzte Zeile ist immer leer. `Tab` nächstes Feld, `Enter` nächstes Teil (neue leere Zeile, Fokus auf Zeichnung), `↑ ↓` gleiche Spalte, `Einfg` springt
  in die leere Zeile (bisher: in die Einzelerfassung), `Strg+Entf` nimmt die Zeile heraus. `Strg+S` sichert; `Strg+Enter`, `F4`, `F7`, `F8`, `Strg+B`, `F3` bleiben, wie sie sind.
- **Vorschläge beim Tippen.** Zeichnung: vorhandene Artikel dieses Kunden (die Prüfung gibt es schon, sie läuft je Zeile im Hintergrund). Werkstoff: Auswahl aus dem Stamm, freier Text
  bleibt erlaubt (9 Nr. 3). Das Verfahren steht klein unter der Bezeichnung und ist dort änderbar; eine eigene Spalte kostet Breite.
- **Die Vorschau wird ein Zustand, kein Ort.** Neue Zeilen stehen in derselben Tabelle mit Marke „noch nicht gesichert“; Fehler und Hinweise stehen an der Zelle wie bisher.
- **Mehr Angaben** (Oberfläche, Gewicht, Kunden-Sachnummer, Termin, Beistellung, Preiseinheit, Schema) öffnet `F2` an der Zeile; das ist der heutige Dialog „Angaben und Mengen“.

### 11.3 Sichern und Vorartikel

**Empfehlung: Gesichert wird mit `Strg+S`, nicht je Zeile; der Vorartikel entsteht mit diesem Sichern.** Das ist der heutige Zeitpunkt (7 Frage 2, „beim Übernehmen“), nur ohne Umweg.
Sichern je `Enter` wäre bequemer, legte aber mit jedem halb überlegten Teil sofort einen Artikel mit endgültiger Nummer an; genau das hat den Inhaber überrascht.

| Zustand der Zeile | Spalte Artikel | In der Datenbank |
|---|---|---|
| getippt oder eingelesen | „wird neu angelegt“ · „vorhanden 5000…“ · „neuer Index an 5000…“ · „vielleicht vorhanden: … verwenden?“ | nichts |
| gesichert | Artikelnummer als Verweis | Position, Vorartikel bzw. neue Indexzeile, Dateien am Artikelindex |
| entfernt (`Strg+Entf`, Menü) | – | Position weg; Vorartikel bzw. Indexzeile weg, **wenn nichts daran hängt** |

- **Rückgängig vor dem Sichern:** Zeile leeren oder herausnehmen, „Einfügen zurücknehmen“ für einen ganzen Schwung; es ist nichts entstanden. Verlassen der Seite fragt nach.
- **Rückgängig nach dem Sichern:** Entfernen nennt vorher, was geschieht („Der Vorartikel 5000… wird mit entfernt“ oder „… bleibt: Er steht in Anfrage 1000012“). „Nichts hängt daran“ heißt:
  durch diese Position entstanden, keine Kalkulation, keine andere Anfrageposition, kein Beleg, nicht freigegeben (Auskunft über `IArtikelverwendung`). Zeichnungsdateien wandern zu den
  Unterlagen der Anfrage, sie gehen nicht verloren. Das erweitert die Regel „Löschen nur bei Irrtum“ (3.5) um diesen einen, geprüften Fall; die Nummer bleibt verbraucht (F13).
- **Zeichnungsnummer berichtigen** geht in der Zeile, solange die Position nicht kalkuliert ist (9 Nr. 4); dahinter steht das vorhandene „Berichtigen“ aus `MM05`.
- **Gesicherte Zeilen** bleiben in den Zellen änderbar, die der Dialog heute erlaubt. Kalkulierte Positionen fragen wie bisher „Nachkalkulieren lassen?“ (10). Schreibgeschützt sind
  abgeschlossene Anfragen. Ein Bearbeiter hält die Kalkulation einer Position, nicht die Angaben des Kunden: Wer Anfragen ändern darf, ändert sie auch dann,
  sonst käme eine Kundenänderung nicht mehr zur Nachkalkulation. Hat der Kalkulator die Position gerade offen, bekommt er beim Sichern die Meldung „inzwischen geändert“;
  jede Position behält ihre Zeilenversion (B9).
- **Halb ausgefüllte Zeile:** Die leere letzte Zeile zählt nie. Fehlt in einer begonnenen Zeile etwas, sichert `Strg+S` nichts und setzt den Fokus auf das erste fehlende Feld
  („Zeile 3: Bezeichnung fehlt. Ausfüllen oder Zeile mit Strg+Entf herausnehmen“). Ganz oder gar nicht bleibt.
- **Teil ohne Zeichnung** (Telefon, Muster): Zeichnung leer und Bezeichnung gefüllt ergibt „ohne Zeichnung“; das System vergibt eine Ersatzkennung aus Anfrage und Position, der Index
  entfällt, und es entsteht keine Rückfrage „Index fehlt auf der Zeichnung“. Kommt die Zeichnung später, ersetzt „Zeichnung nachreichen“ die Kennung (wie „Index nachreichen“).

### 11.4 Staffelmengen

- Oben stehen die **Mengen für alle Teile**. In der Spalte Mengen stehen sie je Zeile grau; getippte Mengen stehen normal mit „(eigene)“. Feld leeren heißt wieder „wie alle“.
- Eine einzelne Zahl in der Zeile heißt „nur diese Menge“. Heute wird sie zur Hauptmenge innerhalb der Staffel der Anfrage (Mengen für alle „1“, Zeile „5“ ergibt „1 / 5“); das
  versteht niemand ohne Erklärung.
- „Hauptmenge“ heißt in der Oberfläche „Preis in der Liste bei“; es ist die Menge, deren Preis in Liste und Kennzahl steht.
- Ändert man die Mengen für alle, folgen alle Zeilen ohne eigene Mengen; kalkulierte fragen nach (10). Die Positionsliste zeigt die Mengen immer, auch neben dem Zeichnungsblatt.

### 11.5 Viele Zeilen, schmale Bildschirme

- **20 und mehr eingefügte Zeilen brauchen keine eigene Vorschau.** Sie landen als ungesicherte Zeilen in der Tabelle. Darüber steht eine Zeile Bilanz: „20 Zeilen eingefügt: 18 neu,
  2 vorhanden, 0 mit Fehler · Spalten 5 von 5 erkannt [ändern] · [Einfügen zurücknehmen]“. Die Spaltenzuordnung klappt nur von selbst auf, wenn keine Zeichnungsspalte erkannt ist oder ohne
  Überschriften mehr als eine Spalte offen bleibt (heutige Regel). `F7` springt zur nächsten Zelle, die einen Blick braucht. Die Grenze von 500 Positionen bleibt.
- **1280 px:** Spalten Pos, Zeichnung, Index, Bezeichnung (mit Verfahren darunter), Werkstoff, Mengen, Artikel, Status; Bearbeiter und Preis rücken unter Status, Befehle bleiben als Menü.
  Das Zeichnungsblatt steht unter 1400 px nicht neben, sondern unter der aktiven Zeile und lässt sich zuklappen. Kein waagerechtes Scrollen der Seite (vorhandener Test je Breite).

### 11.6 Automatisches Auslesen in Stufen

Für alle Stufen gilt F16 „vorschlagen und bestätigen“: Jede gelesene Angabe trägt ihre **Fundstelle** (Rahmen auf dem Blatt, Zitat aus der Mail, „Spalte Menge, Zeile 4“) und eine Stufe
sicher / wahrscheinlich / unsicher wie beim Schriftfeld. Sicheres wird vorbelegt, Wahrscheinliches vorbelegt und markiert, Unsicheres nur angeboten (`F4`). In der Zeile steht nur die Marke,
der Wortlaut in der Statuszeile zum aktiven Feld; sonst wird die Tabelle bei 20 Zeilen unlesbar. Nichts wird still übernommen, und was der Mensch getippt hat, überschreibt kein Auslesen.

| Stufe | Quelle | Liest | Grenzen |
|---|---|---|---|
| 0 vorhanden | Zeichnung, STEP, Tabelle, Dateiname | siehe 11.1 | keine Maße |
| 1 Regeln | Mailtext (eingefügt, `.eml`, `.msg`) | Mengen („10/50/100 Stück“, „je 20 und 100 Stk“, „Losgröße 500“), Frist („bis 15.01.“, „KW 8“), Kundenreferenz (Betreff), Eingang (Datum), Absender → Kunde und Ansprechpartner (über die Mailadresse im Partnerstamm, sonst Signatur als Vorschlag); Anhänge der Mail laufen wie abgelegte Dateien | freie Sätze ohne Zahlmuster; mehrere Fristen → unsicher |
| 1 Regeln | Zuordnung Menge zu Teil | Steht in derselben Textzeile eine Zeichnungsnummer oder Benennung einer Zeile, gehören die Mengen zu ihr; Mengen ohne Bezug gelten für alle Teile | zwei mögliche Zeilen → unsicher, beide anbieten |
| 2 Regeln | PDF-Anschreiben mit Positionstabelle | Blatt ohne Schriftfeld, aber mit Überschriftenzeile (Pos, Zeichnung, Benennung, Menge …): Textzeilen werden nach ihrer Lage zu Spalten und laufen durch das vorhandene Tabelleneinlesen; dazu Anfragenummer, Datum, Frist aus dem Kopf | Scans nur mit guter Texterkennung, verbundene Zellen, Tabellen über mehrere Seiten zuerst nur mit Hinweis |
| 3 Lernen | Bestätigungen je Kunde | Spaltenzuordnung seiner Tabellen und Anschreiben, Lage des Schriftfelds (vorhanden), Mengen der letzten Anfrage (vorhanden), bestätigter Ansprechpartner | wirkt wie beim Schriftfeld erst ab zwei Bestätigungen und macht nie „sicher“ |
| 4 lokale KI, Option | Mailtext, Scans, ungewöhnliche Anschreiben | dieselben Felder über die KI-Schnittstelle (S12), gekennzeichnet „KI“, gleiche Bestätigung | läuft nur auf eigener Hardware (T15); schlägt vor, rechnet nicht |

Hardware für Stufe 4, grob: Ein kleines Sprachmodell für Text läuft ohne Grafikkarte auf einem Rechner mit 16–32 GB Arbeitsspeicher, braucht aber je Mail eher eine Minute als Sekunden. Zügig
wird es mit einer Grafikkarte ab etwa 12–16 GB Speicher; Modelle, die Scans und Zeichnungen als Bild lesen, brauchen eher 16–24 GB. Ohne KI bleibt alles bedienbar. Das verfeinert
[automatisierung.md](automatisierung.md) Nr. 19: Die üblichen Formulierungen für Mengen und Fristen gehen mit Regeln, erst der freie Rest braucht KI.

### 11.7 Benennungen, leere Zustände, Hilfetexte

| Heute | Neu |
|---|---|
| Sammelerfassung, Zeilen aus Tabelle oder CSV einfügen | „Mail, PDF, STEP oder Tabelle hier hineinziehen oder einfügen“ |
| Vorschau, Zur Vorschau, Übernehmen | entfällt; „noch nicht gesichert“, „Sichern“ |
| Für alle Positionen, Staffelmengen | „Mengen für alle Teile“ |
| Eigene Vorgabe: 10 / 20 Stk | „10 / 20 (eigene)“ |
| Hauptmenge | „Preis in der Liste bei“ |
| neu · Artikel 5000… | „wird neu angelegt“, „vorhanden 5000…“, „neuer Index an 5000…“ |
| Befehle → Angaben und Mengen | Zelle ändern; „Weitere Angaben“ `F2` |
| Positionen | „Teile“ in der Karte, „Position“ bleibt für die Nummer |

- Leere Tabelle: „Noch kein Teil. Unterlagen oben hineinziehen oder hier die erste Zeile eintippen: Zeichnung, Index, Bezeichnung, Werkstoff, Mengen.“
- Unter der Tabelle, solange etwas ungesichert ist: „Gesichert wird mit Strg+S. Bis dahin ist nichts angelegt, auch kein Artikel.“
- Anschreiben ohne Schriftfeld: statt der Fehlerzeile „Das ist keine Zeichnung. Als Unterlage zur Anfrage ablegen?“ (ab Stufe 2: „Positionstabelle mit 4 Zeilen gefunden: übernehmen?“).

### 11.8 Schwächen der Skizze

1. **Zeile anklicken** öffnet heute die Kalkulation. Mit Eingabezellen geht das nicht mehr; geöffnet wird über die Positionsnummer, `F8` und das Menü. Das ist eine Umgewöhnung.
2. **Gesicherte und ungesicherte Zeilen in einer Tabelle** verwechselt man, wenn die Marke zu leise ist; deshalb Marke je Zeile, Zähler unter der Tabelle und „nicht gesichert“ im Kopf.
3. **Sieben Spalten reichen nicht:** Status, Bearbeiter, Preis und Verfahren gibt es schon; sie müssen bei 1280 px unter andere Zellen (11.5).
4. **Herkunft an jeder Angabe** ist bei vielen Zeilen zu viel Text; daher Marke in der Zelle und Wortlaut in der Statuszeile.
5. **Direktes Ändern gesicherter Zeilen** berührt Nachkalkulation, fremde Bearbeiter und Zeilenversionen; die Regeln bleiben, die Oberfläche muss sie je Zelle zeigen.
6. **Zuschnitte** haben keinen Vorartikel und werden aus der Preisliste gerechnet; sie passen nicht ohne Weiteres in dieselbe Tabelle (Frage 4).

### 11.9 Bauschritte

Aufwand: klein = bis 1 Tag, mittel = 2–3 Tage, groß = eine Woche, jeweils mit Tests. Der erste Schritt bringt am meisten und ändert keinen Vertrag.

| Nr | Schritt | Aufwand | Dateien, Verträge | Prüffälle |
|---|---|---|---|---|
| 1 | Eingabezeile am Ende der Tabelle mit Mengen; Spalte Mengen in der Positionsliste; Seitenkarte entfällt; `Einfg` springt in die Zeile | klein | `web/src/pages/AnfragePage.tsx`, `components/anfrage/Positionstabelle.tsx`, `Listenvorschau.tsx`, `lib/anfragen.ts`, `styles/app.css`; Server unverändert (`/pruefen`, `/positionen`) | E2E nur Tastatur: zwei Teile mit eigenen Mengen ohne Maus; Tippen „1 2 3 4“ legt nichts an; halbe Zeile sichert nicht; 1280 px ohne Überlauf; axe, Visual hell und dunkel |
| 2 | Ablagefläche oben, Vorschau geht in der Tabelle auf (Bilanzzeile, Spalten nur bei Bedarf, „Einfügen zurücknehmen“), Spalte Artikel mit Klartext, Benennungen und leere Zustände, Mengenspalte auch neben dem Blatt | mittel | wie 1, dazu `components/dokumente/Dateiannahme.tsx`, `lib/zeichnungen.ts`; `e2e/anfragen.spec.ts`, `zeichnungen.spec.ts`, `praxisweg.spec.ts` | 40 und 500 Zeilen einfügen; zweimal einfügen ändert nichts; Zeichnung kommt während des Sicherns dazu; neuer Index zeigt „bisher B“ |
| 3 | Entfernen nimmt den ungenutzten Vorartikel mit; Zeichnungsnummer in der Zeile berichtigen; einzelne Zahl = nur diese Menge | mittel | neu `IVorartikel.VerwerfenAsync(artikel, index)` in `TwErp.Material.Contracts` und `Material`; `Persistenz/Anfragen/AnfrageEndpunkte.cs` (Aktion Entfernen), `Domain/Anfragen/Positionszeile.cs` (Mengen) | Datenbank: Vorartikel mit zweiter Position, Kalkulation oder Freigabe bleibt; nur die Indexzeile geht, wenn der Artikel älter ist; Dateien liegen danach an der Anfrage; FsCheck Mengenregel |
| 4 | Teil ohne Zeichnung mit Ersatzkennung und „Zeichnung nachreichen“ | klein bis mittel | `Material/Domain/Vorartikel.cs`, `IVorartikel` (Auftrag mit Kennzeichen), `Positionsregeln.cs`, `Positionsdialoge.tsx` | keine Rückfrage „Index fehlt“; Nachreichen ersetzt die Kennung, kein zweiter Artikel; Dublettenprüfung greift danach |
| 5 | Stufe 1: Mailtext lesen, `.eml`/`.msg` mit Anhängen, Zuordnung Menge zu Teil, Fundstellen | mittel | neu `Kalkulation/Domain/Anfragen/Anfragetext.cs` (persistenzfrei); neu `IMailauslesung` in `TwErp.Dms.Contracts` (Kopf, Text, Anhänge), Lesen im eingesperrten Leseprozess; Endpunkt `POST /api/kalkulation/anfragen/text` | Tabelle von Formulierungen mit Sollwert (deutsch, englisch); Eigenschaftstest: wirft nie, erfindet keine Zahl; Mail mit zwei Fristen → unsicher; fremde Mail als nicht vertrauenswürdige Datei |
| 6 | Stufe 2: Positionstabelle aus PDF-Anschreiben; Unterscheidung Zeichnung / Anschreiben | mittel bis groß | `src/Auslesen/TwErp.Auslesen/PdfLeser.cs` und `Rohformat.cs` (Textzeilen mit Lage), neu `Dms/Domain/Auslesen/Tabellenleser.cs`, `Ausleseergebnis` um `Tabelle` erweitern, `Tabelleneinlesen.cs` wiederverwenden | erfundene Anschreiben in mehreren Formen; Messung mit eigenen Unterlagen außerhalb des Repos; mehrseitig → Hinweis |
| 7 | Stufe 3: Spaltenzuordnung und Ansprechpartner je Kunde merken; Zuschnitt-Verweis nimmt Kunde und Anfrage mit | klein | neue Tabelle im Schema `kalkulation` mit Migration; `AngebotAnlegenPage.tsx` | wirkt ab zwei Bestätigungen; „Vergessen“ je Kunde |
| 8 | Stufe 4: lokale KI über die KI-Schnittstelle | groß, zurückgestellt | Vertrag im Kern nach [automatisierung.md](automatisierung.md) | ohne KI bleibt alles bedienbar; Vorschlag immer gekennzeichnet |

### 11.10 Fragen an den Nutzer

1. **Sichern mit `Strg+S` statt je Zeile; der Vorartikel entsteht erst dann?** *Empfehlung: ja.* Man sieht vorher „wird neu angelegt“, und bis zum Sichern ist nichts entstanden.
2. **Darf ein ungenutzter Vorartikel mit der Position verschwinden, auch nach mehr als 24 Stunden?** *Empfehlung: ja, wenn er durch diese Position entstand und nichts daran hängt.* Sonst
   sammeln sich Karteileichen; die Nummer bleibt verbraucht.
3. **Teile ohne Zeichnung mit Ersatzkennung zulassen?** *Empfehlung: ja.* Telefonische Anfragen und Musterteile sind Alltag; eine erfundene Nummer führt später zu Dubletten.
4. **Zuschnitte in dieselbe Tabelle der Anfrage?** *Empfehlung: vorerst nein, nur den Weg ins Angebot verkürzen (Schritt 7).* Zuschnitte haben keinen Vorartikel und keinen Kalkulator;
   gemischte Anfragen würden sonst zwei Rechenwege in einer Liste zeigen.

### 11.11 Gebaut: Entscheidungen und Messungen

- **Fremde Positionen:** Der Vertrieb darf Angaben auch dann ändern, wenn ein Kalkulator die Position bearbeitet. So war es, und ohne das gäbe es keine Nachkalkulation. Die Kalkulation selbst
  bleibt dem Bearbeiter vorbehalten.
- **Reihenfolge beim Sichern:** Kopf, geänderte Zellen, neue Teile. Scheitert ein Schritt, ist das Vorherige gesichert, und alles Übrige steht noch als „nicht gesichert“ da. Nur eine neue Anfrage
  geht in einem Zug.
- **Vorschläge nur in getippten Zeilen.** Eingefügte und ausgelesene Zeilen bekommen einfache Felder; bei 500 Zeilen wäre alles andere träge.
- **Enter führt immer zur Zeichnung des nächsten Teils**, auch aus einer gesicherten Zeile.
- **Kopf:** Kunde, Kundenreferenz und „Angebot bis“ stehen immer da, der Rest unter „Weitere Kopfdaten“. Zugeklappt nennt die Zeile, was darin ausgefüllt ist.
- **Anschreiben:** Ein PDF, auf dem nichts gelesen wurde und dessen Name keine Zeichnungsnummer nennt, ist vorbelegt als Unterlage der Anfrage. Es kann auch eine schlecht gescannte Zeichnung sein,
  deshalb steht die Frage sichtbar da, und „Neue Position“ macht doch ein Teil daraus.
- **Entfernen, Dokumente:** Eine Zeichnung am Vorartikel hält ihn nicht fest, sie zieht zu den Unterlagen der Anfrage um. Sonst bliebe fast jeder Vorartikel stehen, denn an fast jedem hängt eine.
- **Entfernen, Altbestand:** Positionen von vor der Migration `Stammanteil` wissen nicht, was sie angelegt haben. Ihr Artikel bleibt.
- **Vorhandene Positionen mit eigener Hauptmenge** rechnen weiter wie bisher (Menge zusätzlich zur Staffel). Die neue Regel gilt, sobald jemand Mengen einträgt.
- **Ohne Zeichnung ist ein Index, keine neue Spalte:** Artikel, Position und Kalkulation tragen den Index „ohne“. So brauchte es keine Migration, und jede Stelle, die Artikel und Index
  vergleicht, stimmt weiter. Freigeben geht: Sonst ließe sich ein Teil vom Telefon nie anbieten.
- **Zeichnung kommt, während kalkuliert wird:** Die Kalkulation in Arbeit bekommt Nummer und Index, und der Bearbeiter sieht „Antwort: Zeichnung …“. Eine freigegebene Fassung bleibt, die Position
  zeigt dann die Abweichung und lässt sich nachkalkulieren.
- **Ist der Artikel schon freigegeben,** trägt die Arbeitsvorbereitung die Zeichnung in MM02 ein.
- **Ersatzkennung in MM05 ersetzt** („Berichtigen“): Der Index wird „offen“, und die Anfrage bekommt die Rückfrage danach.
- **Blättern zur Fundstelle nur nach der Tastatur** (`zuletztTastatur` in `lib/fokus.ts`): Mit der Maus rückte die Seite unter dem Zeiger weg, und der Klick ging daneben.
- **Nach dem Anlegen mit Anschreiben** fragte die Seite „Ungesicherte Änderungen“, obwohl alles gesichert war: Das nachlaufende `hashchange` zur schon gezeigten Adresse zählt nicht mehr als Verlassen.

**Mail und Brief (Schritte 5 und 6):**

- **Ein Weg für alles:** Mail, eingefügter Text und Brief werden Zeilen und Tabellen; dieselben Regeln machen daraus Vorschläge. Der Brief als PDF unterscheidet sich nur darin, wie die Zeilen entstehen.
- **Die Nachricht wird Unterlage,** sobald die Anfrage gesichert ist. Angehängte Mails werden nicht geöffnet, eingebettete Bilder (Logo in der Signatur) nicht übernommen.
- **Unbekannte Firma nur zur Wahl:** Steht der Absender nicht im Kundenstamm, wird sein Name angeboten und mit F4 übernommen, nie vorbelegt. Deshalb ein Handgriff mehr als bei bekannten Kunden.
- **Zweideutiges bleibt leer:** 02/03/2099, zwei Mengen ohne Teil, zwei Indizes für dieselbe Zeichnung stehen als Angebote neben dem Feld.
- **Weitergeleitete Mail:** Wer nur „siehe unten“ schreibt, meint die ältere Nachricht. Sie wird gelesen, aber nichts daraus gilt als sicher.
- **Ansprechpartner** ist ein neues Feld der Anfrage, sichtbar nur mit dem Recht auf Personen beim Partner. Ins Angebot geht es noch nicht.
- **Outlook (.msg)** ohne neues Paket: Das Containerformat ist überschaubar, gelesen werden nur Kopf, Text, HTML und Anhänge. Steht der Text nur als RTF darin, bleibt die Mail Unterlage.
- **Höchstens 5 Seiten je Brief,** wie bei Zeichnungen. Fehlende Seiten nennt ein Hinweis; ein größerer Wert kostet bei Scans Minuten.

#### Trefferquoten

Gezählt je Wert: richtig vorbelegt, falsch vorbelegt, leer, nur angeboten. Eine **erste Messung** lief, bevor die Regeln diese Dateien kannten; nur sie sagt etwas über den Alltag. Danach wurde an den
Fehlern gebessert, deshalb steht heute überall 0 falsch. Alle Mails sind selbst geschrieben, keine stammt von einem Kunden: Echte werden schlechter abschneiden.

| Bestand | erste Messung (richtig / falsch / leer / angeboten) | heute |
| --- | --- | --- |
| 27 Mails, davon 1 Outlook-Datei | 221 / 12 / 22 / 16 (26 Mails) | 259 / 0 / 3 / 19 |
| 13 Briefe als PDF, davon 2 Scans | 578 / 36 / 9 / 18 | 618 / 0 / 2 / 19 |
| dritte Probe, 8 Mails | 67 / 5 / 14 / 3 | 79 / 0 / 2 / 4 |
| vierte Probe, 8 Mails und 5 Briefe (1 Scan) | 313 / 4 / 38 / 10 | 333 / 0 / 20 / 11 |

Die vierte Probe je Feld, erste Messung:

| Feld | richtig | falsch | leer | angeboten |
| --- | --- | --- | --- | --- |
| Kundenreferenz | 5 | 0 | 2 | 1 |
| Angebot bis | 7 | 0 | 3 | 1 |
| Wunschtermin | 2 | 0 | 1 | 0 |
| Ansprechpartner | 12 | 0 | 1 | 0 |
| Firma (nur angeboten) | 0 | 0 | 1 | 8 |
| Zeichnungsnummer | 62 | 0 | 3 | 0 |
| Index | 53 | 0 | 8 | 0 |
| Bezeichnung | 59 | 2 | 4 | 0 |
| Werkstoff | 58 | 0 | 6 | 0 |
| Menge am Teil | 54 | 1 | 6 | 0 |
| Mengen für alle | 1 | 1 | 0 | 0 |
| Termin am Teil | 0 | 0 | 3 | 0 |

38 der Teile stehen in einer einzigen langen Tabelle; freier Text schneidet schlechter ab als diese Summe. Was leer blieb, waren vor allem Teile, die im Fließtext ohne Zeichnungsnummer beschrieben sind, und ein
Brief, der nicht als Anschreiben erkannt wurde.

**Gegenprobe der Abnahme (29.12.2026),** neu geschriebene Texte, die der Bau nicht kannte, überwiegend Fließtext: 12 Texte mit 81 richtigen, 1 falschen, 25 leeren und 2 nur angebotenen Werten. Dazu kamen
10 Werte, die gar nicht gefragt waren, einige davon als sicher (eine Lieferscheinnummer als Menge, die erste von zwei Fristen). Danach gelten solche Stellen nicht mehr als sicher. Acht weitere,
danach neue Texte: 42 richtig, 0 falsch, 29 leer, 6 zusätzliche, alle mit „bitte prüfen“. In freiem Text bleibt also gut ein Drittel leer.

#### Nachgezählt

Handgriffe (Klick, Ziehen, Befehlstaste) und Felder je Fall aus Abschnitt 11.1, am 29.12.2026 im Browser gespielt; Tab zählt nicht.

| Fall | vorher | Ziel | jetzt |
| --- | --- | --- | --- |
| a Mail mit Zeichnung | 2 / 3 | 2 / 0–1 | 2 / 0 (Mail ablegen, Strg+S); 3 / 0, wenn der Kunde nicht im Stamm steht (F4) |
| b drei Zeichnungen, je eigene Mengen | 17 / 4 | 7 ohne Auslesen | 5 / 4 |
| c zwei Teile vom Telefon | 5 / 12 | 3 / 7 | 3 / 7 |
| d Brief als PDF mit Tabelle | | | 2 / 0; 3 / 0 bei unbekanntem Kunden |
| e Tabelle mit 20 Zeilen | 3 / 1 | 3 | 2 / 1 |
| g neuer Index | 3 | 3, mit Klartext | 2 / 1 |
| h berichtigen | 4–6 | 2–3 | 2 / 1 |
| h entfernen samt Vorartikel | 3 + 5 | 2 | 2 / 0 |

a und d sind mit Dateien gezählt, in denen alles eindeutig steht; jede Stelle „bitte prüfen“ kostet einen Blick (F7). Nicht gespielt: f (Verweis auf ein früheres Angebot, Schritt 7).
