# Konzept Fertigungsauftrag (`fertigung`)

Stand 01.01.2027. **Die Pakete 1 und 2 sind gebaut** ([Welle 17](../welle17-fertigung.md) und [Welle 18](../welle18-fertigung2.md), dort auch die Entscheidungen beim Bau), die Pakete 3 bis 5 sind Konzept. Grundlage: Zielmodell in [ARCHITEKTUR](../ARCHITEKTUR.md) (Zeile `fertigung`, Schicht 4; `terminal`; Abschnitt „Maschinen“), Leitplanken B1, B12–B14, F1, F5, F6, F10–F13, F15, F16, T1–T13, S8, Q5, Konzepte [Auftrag](auftrag.md) (Abschnitte 6, 8, 9), [Kern-Datenmodell](kern-datenmodell.md) (4, 5), [Automatisierung](automatisierung.md) (Zeilen 10, 12, 21, 25), [Vorgangskommunikation](vorgangskommunikation.md), [Plattenbearbeitung](plattenbearbeitung.md), [Pressen](pressen.md), [Verschnittplan](verschnittplan.md) (4.4, 4.5, 8), [Artikelanlage](artikelanlage.md), [Dokumente](dokumente.md), [Benutzerverwaltung](benutzerverwaltung.md) (2.6). Geprüft gegen den Code: `ArbeitsgangEintrag`, `MaterialpositionEintrag`, `Rechenkern.Fertigungsmenge` und `IKalkulationAuskunft` in `kalkulation`; `ChargeEintrag`, `ChargenbezugEintrag`, `ZeugnisEintrag`, `IChargenAuskunft`, `IIndexverwendung` in `material`; `ArbeitsplatzEintrag`, `IArbeitsplatzAuskunft` in `ressourcen`; `AuftragFreigegeben` in `auftrag`; `IBelegdruck` in `druck`; `Systemrollen` im Kern.

Die Recherche zu Normen und Recht ist eine technische Einordnung, **keine Rechtsberatung**. Normtexte (ISO 9001, EN 1090-2) sind kostenpflichtig und wurden nur über Sekundärquellen gelesen; jede Aussage trägt ihre Sicherheit (gesichert / wahrscheinlich / unsicher). Vor einer Zertifizierung oder dem ersten Auftrag mit Normbezug mit der Zertifizierungsstelle abstimmen.

## 1 Ziel, Ist-Stand und Antwort auf die Leitfrage

**Leitfrage des Inhabers:** Was muss auf dem Fertigungsauftrag wirklich gedruckt stehen, oder reichen Materialkarten, und alles andere läuft über Geräte?

**Antwort: Die Materialkarte reicht. Einen gedruckten Fertigungsauftrag und eine gedruckte Laufkarte mit Arbeitsgängen gibt es nicht.** Gedruckt wird nur, was Material und Teile **kennzeichnet**; alles, was sich ändern kann oder gelesen werden muss (Arbeitsgänge, Zeiten, Zeichnung, Termin, Prüfmerkmale, Unterschriften), steht nur am Gerät. Reines Papierlos trägt an fünf Stellen nicht (Abschnitt 2):

1. **Kennzeichnung am Material und am Los** bleibt physisch: die Materialkarte selbst und der Aufkleber auf Reststück und Zuschnitt.
2. **Gesperrte Ware und Kundeneigentum** müssen am Ort erkennbar sein, ohne dass jemand scannt: rote Sperrkarte, Sperrplatz, Klartext „Eigentum Kunde“.
3. **Pulverofen:** Keine Karte übersteht das Einbrennen. Das Gehänge trägt eine feste, nummerierte Metallmarke; die Karte wartet draußen.
4. **Fremdvergabe und Versand:** Was das Haus verlässt, braucht ein Begleitpapier mit den technischen Vorgaben, weil der Empfänger nicht ins System sieht.
5. **Gefahrstoffgebinde** (Pulverlack, Reiniger, Kühlschmierstoff, auch umgefüllt) tragen ein Etikett mit Bezeichnung und Gefahrensymbol; ein Code allein genügt nicht. Das ist kein Thema dieses Moduls, aber ein Grund für den Etikettendrucker.

| Heute im Code | Folge |
|---|---|
| Kalkulation hat den vollständigen Arbeitsplan (Arbeitsgang mit Arbeitsplatz, Rüst- und Stückzeit in Minuten, Zeitbezug je Teil / Zuschnitt / Aufspannung, Fremdgang, Bedienanteil; Materialposition; Einstellteile, Ausschuss in %; Unterteile) und eingefrorene Versionen. **Kein Vertrag gibt ihn heraus** | neue Auskunft in `kalkulation` (Abschnitt 9) |
| `auftrag` veröffentlicht `auftrag.auftrag.freigegeben` (erste AB) mit Position, Artikel, Index, Menge, Einteilungen, Kalkulation; ohne Positionsart, Zuschnittmaß, Zeugnis, Erstmuster. `IAuftragAuskunft` ist nur Konzept | Ereignis ist der Auslöser, die Daten liest `fertigung` über die Auskunft; sie entsteht mit diesem Modul (Paket 6 von `auftrag`) |
| `material` hat Chargen mit Stufe „Fertigungslos“, Herkunft (Einsatz, Teilung), Zeugnisse, Feld `Herkunftsbeleg`; **kein schreibender Vertrag** | Kommando `IChargen` bauen |
| Kein `lager`, `technik`, `einkauf`, `plantafel`, `qualitaet`, `versand`, `terminal`, `maschinendaten` | alle optional (T4); Abschnitt 9 nennt, was ohne sie geht |
| `druck` erzeugt Kundenbelege als PDF; kein internes Blatt, kein Etikett, kein Code | Erweiterung von `druck` |
| Rollen: Werker sieht Artikel, Chargen, Zeichnung, Arbeitsplätze; keine Rolle Meister | Rolle Meister entsteht hier |

**Handgriffe, die entfallen (B14):** Fertigungsauftrag schreiben und Arbeitsplan abtippen; Zeichnung suchen, drucken und nach einer Indexänderung in der Halle einsammeln; Zeiten auf die Laufkarte schreiben und im Büro abtippen; Stückzahl und Ausschuss auf Zetteln melden; Charge von Hand auf den Auftrag übertragen; durch die Halle gehen, um den Stand zu erfragen; Laufkarte abzeichnen.

## 2 Was physisch am Teil oder Material stehen muss

| Thema | Befund | Sicherheit | Folge für das Konzept |
|---|---|---|---|
| ISO 9001:2015, 8.5.2 Kennzeichnung und Rückverfolgbarkeit | Ergebnisse „mit geeigneten Mitteln“ kennzeichnen, Prüfstatus erkennbar halten; eindeutige Kennzeichnung mit Aufzeichnung nur, wenn Rückverfolgbarkeit gefordert ist. Papier wird nicht verlangt | wahrscheinlich (Sekundärquellen, Wortlaut nicht eingesehen) | Code an Karte oder Behälter plus Status im System genügt; der Status muss dort erkennbar sein, wo das Teil liegt |
| ISO 9001, 8.7 und 8.5.3 (fehlerhafte Ware, Eigentum des Kunden) | Kennzeichnen, trennen, schützen | unsicher (keine Quelle gefunden, Normlogik) | Sperrkarte und Sperrplatz; Klartext „Eigentum Kunde“ auf der Karte |
| EN 1090-2 (Stahltragwerke), Rückverfolgbarkeit | EXC1 keine; EXC2 eingeschränkt (nötig bei verschiedenen Stahlsorten in einem Bauteil); EXC3/4 bis zur Prüfbescheinigung, losweise genügt, wenn nicht stückweise vereinbart. **Kein Teil ohne Kennzeichnung; nach dem Trennen trägt jedes Teil und jeder Rest wieder eine.** Zulässig u. a. Farbe, Etikett, angehängte Marke, Markieren; Hartstempel bei Stahl über S355, nichtrostendem Stahl und in ermüdungsrelevanten Bereichen unzulässig | gesichert für die Ausgabe, die ein Verbandskommentar von 2015 beschreibt; gegen die aktuelle Ausgabe prüfen | Aufkleber oder Beschriftung beim Trennen ist ein Pflichtschritt der Rückmeldung, wenn der Artikel chargenpflichtig ist (F12) |
| EN 10204 (Zeugnis 2.2, 3.1) | Das Zeugnis gilt nur, solange die Zuordnung Material ↔ Schmelze erhalten bleibt | wahrscheinlich | Charge auf Karte und Aufkleber; Zeugnis selbst nur digital |
| Zuordnung Schweißer und Schweißanweisung zur Naht | Stempel am Teil als Pflicht nicht belegt; digitale Zuordnung vermutlich ausreichend | unsicher | Person und Schweißanweisung als Pflichtfeld der Rückmeldung, schaltbar je Arbeitsgang; Nachweise selbst gehören zu `qualitaet` |
| Druckgeräte (Umstempeln durch berechtigte Personen) | Übertragen der Originalstempelung nur mit Vereinbarung und benannten Personen | wahrscheinlich | nicht vorgesehen; nur relevant, wenn solche Aufträge kommen (Frage 6) |
| Kunststoff mit Lebensmittelkontakt: VO (EG) 1935/2004 Art. 17 | Rückverfolgbarkeit auf allen Stufen; identifizierbar über Kennzeichnung **oder** Unterlagen | gesichert (Wortlaut) | aufgedruckte Charge am Halbzeug nicht zwingend, aber ein Rest ohne Aufkleber verliert die Zuordnung → Aufkleber Pflicht |
| VO (EG) 2023/2006 Art. 7 (gute Herstellungspraxis) | Dokumentation „auf Papier oder in elektronischer Form“ | gesichert (Wortlaut) | Rückmeldungen und Prüfergebnisse dürfen rein digital sein |
| VO (EU) 10/2011 Art. 15, 16 | schriftliche Konformitätserklärung auf jeder Stufe außer dem Einzelhandel | gesichert; ob eine PDF ohne Unterschrift genügt: unsicher | Sache von `versand`/`qualitaet`; `fertigung` liefert die Chargenkette |
| Gefahrstoffe (TRGS 201) | Gebinde, auch umgefüllte, mit Bezeichnung und Gefahrenpiktogramm, dauerhaft | gesichert (Stand 2017/2018) | außerhalb dieses Moduls; Etikettendrucker mitnutzen |
| Fremdbearbeitung | kein gesetzlicher Pflichtinhalt; Lohnbearbeiter verlangen je Sendung Bezeichnung, Stückzahl, Gewicht, Werkstoff, gewünschte Behandlung mit Parametern | gesichert (Beispiel-AGB einer Lohnhärterei); für Beschichtung abgeleitet | Fremdbegleitschein auf Papier |
| Pulverofen (160–200 °C) | übliche Etiketten überstehen ihn nicht; Hochtemperatur-Etiketten gibt es, ob sie unter Pulver lesbar bleiben, ist nicht belegt; bewährt ist die Kennzeichnung am Warenträger | gesichert für „am Träger“, unsicher für Etiketten | Metallmarke am Gehänge |
| Etiketten bei Öl und Kühlschmierstoff | Polyester mit Harzfarbband gilt als öl- und wischfest | wahrscheinlich (Datenblätter); mit dem eigenen Kühlschmierstoff testen | Material für Aufkleber am Teil; Karte in der Tasche darf Papier sein |
| Code | 2D-Codes bleiben bei teilweiser Beschädigung lesbar (Fehlerkorrektur bis etwa 30 %) | wahrscheinlich (Herstellerangaben) | 2D-Code mit hoher Korrekturstufe, kurzer Inhalt, Klartextnummer darunter |
| Zeiten je Person | bei bestehendem Betriebsrat mitbestimmungspflichtig (§ 87 Abs. 1 Nr. 6 BetrVG); ohne Betriebsrat gilt die Erforderlichkeit nach Datenschutzrecht, die Rechtsgrundlage ist umstritten | wahrscheinlich / unsicher | Voreinstellung datensparsam (Abschnitt 5.4); vor personenbezogener Auswertung fachkundig prüfen |

Quellenarten: Verordnungstexte (Wortlaut), TRGS 201, Kommentar eines Stahlbauverbands zur EN 1090-2, Merkblatt einer Lebensmittelüberwachung, Beispiel-AGB, Fachpresse, Datenblätter. Die Fundstellen liegen im internen Projektordner (S5, S10: keine Firmennamen hier).

## 3 Entscheidungstabelle: Was steht wo?

**Regel 1 (Druck):** Gedruckt wird nur, was das Material **identifiziert** und sich nach der Freigabe nicht ändert, ohne dass die Karte neu gedruckt wird. **Regel 2 (Klartext):** Der Klartext muss ohne Gerät vier Fehler verhindern: falsches Material, falsches Los, falscher Zeichnungsstand, falsche Behandlung (gesperrt, Kundeneigentum, lebensmittelgeeignet, kein Regenerat). Er muss **nicht** reichen, um ohne Gerät weiterzufertigen.

| Angabe der klassischen Laufkarte | Materialkarte | Gerät | Begründung |
|---|---|---|---|
| Nummer des Fertigungsauftrags, Kartennummer | groß, Klartext und Code | ja | Schlüssel; Klartext zum Eintippen, wenn der Scanner ausfällt |
| Artikel, Kurzbezeichnung | ja | ja | verhindert Verwechslung zweier Behälter |
| **Zeichnungsindex** | groß | ja | Abgleich Karte ↔ Bildschirm; siehe 4.3 |
| Werkstoff, Abmessung des Rohmaterials | ja | ja | Sichtprüfung „passt das Material zur Karte?“ |
| Charge | ja, wenn chargenpflichtig | ja | Rückverfolgung; sonst leer (F12) |
| Losmenge (Soll), „Karte x von y“ | ja | ja | Vollständigkeit der Behälter |
| Istmenge, Ausschuss | nein | ja | ändert sich laufend |
| Kennzeichen: Beistellung, Lebensmittelkontakt, Neuware / Regenerat, Zeugnispflicht, Erstmuster | ja, als Wort | ja | genau die Fehler aus Regel 2 |
| Kunde | **nein**; Ausnahme Beistellung („Eigentum Kunde: Kurzname“) | ja, ab Meister | Karte geht bei Fremdvergabe außer Haus, Besucher in der Halle; für die Fertigung nicht nötig (Frage 5) |
| Kundenauftrag, Position, Bestellnummer | nein | ja | nur für Versand und Rückfragen |
| Termin, Priorität | nein | ja | ändert sich; ein veralteter Termin ist schlechter als keiner |
| Arbeitsgänge, Reihenfolge, Arbeitsplatz | nein | ja | ändern sich (Ausweichmaschine, Nacharbeit, Fremdvergabe) |
| Vorgabezeiten | nein | ja (Feldrecht, Frage 2) | – |
| Zeichnung, Arbeitsanweisung, Programm-Nr., Spannskizze | nein; Ausdruck nur auf Knopf mit Gültigkeitsvermerk (4.3) | ja | immer der Stand des Auftrags |
| Werkzeug, Vorrichtung, Form, Prüfmittel | nein | ja | Betriebsmittel aus `ressourcen` |
| Prüfmerkmale, Messwerte, Erstteilfreigabe | nein | ja | Abschnitt 8 |
| Verpackung, Versandhinweis | nein | ja, am letzten Arbeitsgang | Etikett für die Fertigware kommt von `versand` |
| Unterschriften, Datum je Arbeitsgang | nein | Rückmeldung mit Benutzer und Zeit | Änderungsprotokoll (T13) ersetzt die Unterschrift |
| Sperre | **eigene rote Sperrkarte**, zusätzlich | ja | muss ohne Scan sichtbar sein |
| Preise, Kosten, Sätze | nie | nie für Werker | Abschnitt 11 |
| Bemerkungen von Hand | nein | Notiz oder Vorgang am Arbeitsgang | F14, [Vorgangskommunikation](vorgangskommunikation.md) |

## 4 Die Materialkarte

### 4.1 Muster

Zwei Formate aus **einem** Drucker (Etikettenbreite 100 mm): **Karte 100 × 150 mm** für Los und Behälter, in einer wiederverwendbaren Klarsichttasche am Behälter oder mit Draht am Bund; **Aufkleber 100 × 50 mm** für Reststück, Zuschnitt, Charge. Code: 2D, Kantenlänge mindestens 25 mm, hohe Korrekturstufe. Inhalt des Codes nur Art und Schlüssel (`FA4000123-02`, `CH26-000417`), keine Adresse, kein Mandant, keine Fachdaten: Der Code bleibt nach einem Serverumzug gültig und verrät außer Haus nichts.

```
┌──────────────────────────────────────────────┐
│ FA 4000123              Karte 2 / 3          │
│ ████████   Artikel 10004711    INDEX  C      │
│ ██ 2D ██   Lagerbock links                   │
│ ████████   S235JR  Fl 80×10                  │
│ FA4000123-02                                 │
│ Charge 26-000417          Losmenge 100 St    │
│ ZEUGNIS 3.1     EIGENTUM KUNDE: MUSTER       │
│ gedruckt 28.12.2026 · Kartenstand 1          │
└──────────────────────────────────────────────┘
```

Nummernkreis im Manifest: Vorschlag 4000001–4999999 (Angebote 2…, Aufträge 3…); gegen die Pflege der Nummernkreise prüfen.

### 4.2 Unterschiede je Fall

| Fall | Träger | Besonderheit |
|---|---|---|
| Rohmaterial ab Wareneingang | Aufkleber (Charge, Artikel, Abmessung, Schmelze oder Lieferantencharge, Neuware / Regenerat) | Besitzer ist `material`/`lager`; `fertigung` scannt ihn beim Materialeinsatz |
| Los in Behältern | Karte je Behälter „x von y“ | ein Behälter = ein Fertigungsauftrag; Mischen verboten (4.4) |
| Platten, Zuschnitt | Aufkleber je Platte oder Stapel nach [Verschnittplan](verschnittplan.md) 4.5; Karte je Los | der Aufkleber begleitet das Teil, die Karte das Los |
| Reststück | Aufkleber sofort beim Trennen, gedruckt aus der Rückmeldung („Rest zurück“), mit Maß, tatsächlicher Dicke, Charge | ohne Aufkleber kein Abschluss des Vorgangs bei chargenpflichtigem Artikel (Abschnitt 2) |
| Beistellung | Karte mit „EIGENTUM KUNDE: Kurzname“ | einziger Fall mit Kundenname; eigener Lagerbereich ist Sache von `lager` |
| Baugruppe | je eigengefertigtem Unterteil eine Karte; die Karte der Baugruppe entsteht beim Zusammenbau | Scan der Unterteilkarten = Einsatz (Rückverfolgung) |
| Teile im Ofen | **Metallmarke am Gehänge** mit eingeprägter Nummer und Code; die Karte bleibt in einer Tasche am Kartenbrett vor dem Ofen | Aufhängen: Karte scannen, Gehänge scannen. Abnehmen: Gehänge scannen, Bildschirm zeigt die Aufträge, Karte zurück an die Teile |
| Fremdvergabe | Karte bleibt am Behälter, dazu **Fremdbegleitschein A4**: eigene Nummer mit Code, Artikel, Index, Menge, Gewicht, Werkstoff, verlangte Behandlung mit Parametern, Rücktermin, Zeichnung als Anlage; ohne Kunde, ohne Preise | mit `einkauf` wird der Schein Anlage der Bestellung |
| Gesperrte Ware | rote Sperrkarte zusätzlich, Sperrplatz | Scan jeder Karte des Loses zeigt „Gesperrt“, Rückmeldung nicht möglich |

**Einweg oder wiederverwendbar?** Die Karte ist Einweg (bedruckt), die Tasche wiederverwendbar. Wiederverwendbare neutrale Karten (nur Nummer, im System zugeordnet) scheiden für Lose aus, weil sie keinen Klartext tragen und Regel 2 verletzen. Für Ofengehänge, Pressformen und feste Behälterkreisläufe sind feste Marken richtig, weil dort der Träger und nicht das Los gekennzeichnet wird (Frage 4).

### 4.3 Zeichnungsindex: nie nach altem Stand fertigen

1. **Es gibt keine Zeichnung in der Halle, die nicht vom Gerät kommt.** Das Gerät zeigt immer die Zeichnung des Index, der am Fertigungsauftrag steht (F5), nie „die aktuelle“.
2. **Jeder Scan vergleicht die Karte mit dem Auftrag.** Die Karte trägt einen Kartenstand. Ändern sich Artikel, Index, Losmenge, Charge oder ein Kennzeichen, zählt der Auftrag den Stand hoch; die alte Karte zeigt beim Scan rot „Karte ungültig – neu drucken“ und erlaubt keine Rückmeldung. Der Index steht groß auf der Karte und groß im Kopf des Bildschirms.
3. **Indexänderung am laufenden Auftrag** geht nur über die Liste des Änderungsdienstes (F6, `IIndexverwendung`): je Auftrag beibehalten oder umstellen. Umstellen setzt den Auftrag auf Halt, bis die neue Karte gedruckt ist.
4. **Gesperrter Index oder gesperrte Charge** (Ereignisse von `material`) setzt alle offenen Aufträge auf Halt mit Grund; Aufgabe an die AV.
5. **Ausdruck einer Zeichnung** (große Schweißbaugruppe) nur über einen Knopf, mit Fußzeile „Auftrag, Index, gedruckt am, nur für diesen Auftrag“ und Code. Der Scan des Ausdrucks zeigt, ob er noch gilt.

### 4.4 Verloren, vertauscht, geteilt, gemischt

| Fall | Regel |
|---|---|
| Karte verloren | Nachdruck aus `CO03` oder am Gerät mit neuer Kartennummer; die alte ist ungültig und meldet beim Scan „ersetzt“ |
| Karte vertauscht | Klartext (Artikel, Bezeichnung, Werkstoff, Abmessung) erlaubt die Sichtprüfung. Beim Start zeigt das Gerät Bezeichnung, Abmessung und Vorschaubild. Hat der Auftrag an diesem Arbeitsplatz keinen offenen Vorgang, warnt das Gerät. Bei chargenpflichtigem Material muss der gescannte Materialaufkleber zu Artikel und Abmessung der Materialposition passen, sonst Sperre |
| Los fließt in Teilmengen | kein Teilen nötig: Rückmeldungen sind mengenbezogen, der nächste Vorgang darf mit der gemeldeten Gutmenge beginnen (überlappend) |
| Los wird geteilt (Eilmenge, anderer Weg, Nacharbeit) | Abspalten erzeugt einen neuen Fertigungsauftrag mit Verweis auf den Ursprung und dieselbe Auftragsposition; beide bekommen neue Karten, die alten werden ungültig |
| Zwei Materialchargen in einem Auftrag | erlaubt; das Fertigungslos hat beide als Eltern. Verlangt Artikel oder Auftrag „chargenrein“, erzwingt die zweite Charge das Abspalten |
| Mischlos (zwei Aufträge in einem Behälter) | verboten. Einzige Ausnahme sind Sammelgänge (6.5): Tafel, Pressplatte, Gehänge tragen mehrere Aufträge und haben dafür eine Trägermarke |
| Aufträge zusammenfassen | nur vor dem ersten Start, bei gleichem Artikel, Index und Arbeitsplan; Mengen und Einteilungen bleiben als Zeilen erhalten |

## 5 Geräte und Betrieb

### 5.1 Welcher Arbeitsplatz braucht was

| Arbeitsplatz | Gerät | Grund |
|---|---|---|
| AV, Wareneingang | Büro-PC, Etikettendrucker (Thermotransfer), Handscanner | Karte und Aufkleber entstehen hier |
| Drehen, Fräsen, Kunststoff-CNC | fester Touch-PC je Maschinengruppe außerhalb des Spritzbereichs, Handscanner | große Zeichnung; Öl und Späne; ein Tablet liegt im Weg oder im Kühlschmierstoff |
| Laser, Säge, Hobel, Presse | fester Touch-PC; an Säge und Laser später ein zweiter Etikettendrucker | Sammelgang, Aufkleber für Zuschnitt und Rest entstehen am Ort des Trennens |
| Kanten | fester Touch-PC oder Tablet in Halterung | Zeichnung und Biegefolge |
| Schweißen | großer Bildschirm und Scanner **außerhalb** der Kabine, Bedienung mit Scanner und wenigen großen Tasten | Schweißhandschuhe, Spritzer, Funken; Touch scheidet aus |
| Spritzguss | ein fester PC für die Maschinengruppe | lange Läufe, wenige Meldungen; Stückzähler später über `maschinendaten` |
| Pulverbeschichtung | fester PC oder Tablet am Aufhängeplatz und am Abnahmeplatz, nicht in der Kabine | **Hinweis:** In und um Pulverkabinen können Zonen mit explosionsfähiger Staubatmosphäre ausgewiesen sein; dort sind nur dafür zugelassene Geräte erlaubt. Zonen aus dem Explosionsschutzdokument des Betriebs nehmen (hier nicht geprüft) |
| Meister | Tablet oder Handy | Übersicht, Halt, Korrektur im Gehen |

**Bedienung mit Handschuhen (B13):** Ziele mindestens 15 mm, höchstens sechs Schaltflächen je Schritt, keine Tastatur im Regelfall (Menge ist vorbelegt, Ziffernblock nur bei Abweichung), Scannen statt Tippen, Hell und Dunkel mit hohem Kontrast (B10). Ob Touch mit den verwendeten Handschuhen funktioniert, ist am Gerät zu erproben (nicht belegt); deshalb muss jeder Hauptweg auch nur mit Scanner und Eingabetaste gehen. Ein Handscanner arbeitet als Tastatur: Der Code landet im Befehlsfeld und öffnet die Rückmeldung. Scannen mit der Handykamera im Browser setzt eine verschlüsselte Verbindung zum Server voraus (technisch zu prüfen, Abschnitt 14).

### 5.2 Startausstattung (Größenordnung netto, überwiegend geschätzt, **unsicher**)

| Stück | Bauart | je Stück | Zweck |
|---|---|---|---|
| 1 | Thermotransfer-Etikettendrucker als Tischgerät, 100 mm breit, mit Harzfarbband, Polyester- und Papieretiketten | 400–700 € | Karten und Aufkleber |
| 2 | einfacher 2D-Handscanner mit Funk | 100–200 € (industrietauglich 450–650 €) | Büro, Wareneingang, Halle |
| 1–2 | robustes Tablet, einfache Bauart | 300–850 € | Meister, Probebetrieb an einer Maschinengruppe |
| – | Büro-PC und Handys | vorhanden | Stufe 1 |

Zusammen etwa **1.000 bis 2.800 €**. Zweiter Schritt, je Maschinengruppe: Kleinrechner mit Touchmonitor 500–900 € oder geschlossener Panel-PC 1.000–2.500 €, dazu Scanner. Feste Marken für Gehänge lassen sich im eigenen Laser fertigen.

### 5.3 Netz- oder Serverausfall

TW-ERP läuft im eigenen Haus (T15); fällt der Server aus, zeigt kein Gerät etwas. **Notdruck als Regel: nein.** Stattdessen:

- Die Karte sagt, was im Behälter liegt und in welchem Stand; laufende Vorgänge werden zu Ende gefahren. Mehr leistet der Klartext nicht (Regel 2).
- Das Gerät behält die zuletzt geöffnete Zeichnung auf dem Bildschirm; ein Vorhalten ohne Verbindung ist ein späterer Ausbau des Terminals.
- **Nachmeldung:** Rückmeldungen lassen sich mit der tatsächlichen Uhrzeit nachtragen (Recht des Meisters, als „nachgetragen“ gekennzeichnet).
- **Laufblatt auf Knopf** (A4: Kopf, Arbeitsgänge, Material, Zeichnung als Anlage, mit Gültigkeitsvermerk wie 4.3) für angekündigte Wartung und als Grundlage des Fremdbegleitscheins. Die Arbeitsliste der AV (`CO05`) ist druckbar.
- Empfehlung an den Betrieb: unterbrechungsfreie Stromversorgung für Server und Netz; das ist billiger als ein Notverfahren auf Papier.

### 5.4 Anmeldung und Datenschutz (nur Hinweis)

- Stufe 1: gewöhnliche Anmeldung am Büro-PC oder Handy. Mit `terminal`: registriertes Gerät, Ausweis und PIN, kurze Sitzung ([Benutzerverwaltung](benutzerverwaltung.md) 2.6); das Gerät ist an einen Arbeitsplatz oder eine Gruppe gebunden, daraus kommt die Vorbelegung.
- **Voreinstellung datensparsam:** Zeiten werden je **Auftrag, Arbeitsgang und Arbeitsplatz** geführt. Die Belegungszeit kommt aus Start und Ende; die Personenzeit wird daraus mit dem Bedienanteil der Kalkulation gerechnet, nicht je Person gemessen. Wer gemeldet hat, steht im Änderungsprotokoll (T13) und ist nur mit eigenem Recht sichtbar; es gibt keine Auswertung je Person.
- **Schaltbar je Mandant:** „Person an der Rückmeldung“ als Fachfeld, etwa für Schweißer. Vor dem Einschalten Zweck festlegen und fachkundig prüfen lassen; mit Betriebsrat ist das mitbestimmungspflichtig (Abschnitt 2).

## 6 Fachmodell

### 6.1 Arten und Entstehung

| Art | Entsteht | Ziel | Besonderheit |
|---|---|---|---|
| Kundenauftrag | aus `auftrag.auftrag.freigegeben`: je Position der Art Fertigteil oder Zuschnitt und je Einteilung ein Fertigungsauftrag; Schlüssel Auftrag / Position / Einteilung | Versand | Endtermin = bestätigter Termin ([Auftrag](auftrag.md) 6) |
| Lager (Einlagerungsauftrag) | von Hand (`CO01`) oder aus Sammelplan und Pressauftrag ([Verschnittplan](verschnittplan.md) 8) | Lager | kein Kunde; Ausschuss löst keine Nachfertigung aus |
| Muster | von Hand oder aus einer Position mit Kennzeichen Erstmuster | Kunde oder Prüfung | Erstteilprüfung Pflicht; ein Serienauftrag desselben Artikels und Index wartet mit Hinweis auf die Musterfreigabe |
| Nacharbeit, Nachfertigung | aus einer Rückmeldung oder Fehlmenge | wie Ursprung | Verweis auf den Ursprung; Zeiten zählen in der Nachkalkulation zum Ursprung |

**Automatik (F16):** Das **Anlegen** läuft selbsttätig mit Protokoll (intern, umkehrbar: ein angelegter Auftrag ohne Rückmeldung lässt sich löschen). Die **Freigabe** bestätigt die AV mit einem Klick, weil sie Material bindet und Karten druckt. Je Mandant schaltbar: Wiederholteile, deren Arbeitsplan seit dem letzten abgeschlossenen Auftrag unverändert ist, selbsttätig freigeben (Frage 3). Das präzisiert [Automatisierung](automatisierung.md) Zeile 12 („vorschlagen, AV bestätigt“).

Positionen ohne Kalkulation (Zuschnitt nach Kundenmaß) bekommen eine Arbeitsgangfolge aus der Vorgabe je Positionsart oder freie Arbeitsgänge. Handelsware erzeugt keinen Fertigungsauftrag.

**Baugruppen:** Jedes eigengefertigte Unterteil der Kalkulation wird ein eigener Fertigungsauftrag mit Verweis auf den übergeordneten; der Zusammenbau warnt, solange Unteraufträge offen sind (keine Sperre).

### 6.2 Auftragsarbeitsplan

- **Kopie, nicht Verweis:** Beim Anlegen werden Arbeitsgänge, Materialpositionen, Einstellteile und Ausschuss aus der eingefrorenen Kalkulationsversion kopiert (Nummer und Version bleiben als Herkunft). Sätze und Kosten werden **nicht** kopiert; `fertigung` kennt keine Euro.
- **Änderungsgeschichte:** Jede Änderung der AV am Auftragsarbeitsplan (Arbeitsgang einfügen, Arbeitsplatz tauschen, Zeit ändern, Fremdvergabe statt Eigenfertigung) steht mit Grund im Änderungsprotokoll; der Auftrag zeigt „weicht von Kalkulation 12/2 ab“ je Zeile (B7). Nach dem ersten Start eines Arbeitsgangs sind seine Soll-Zeiten fest; der Arbeitsplatz bleibt tauschbar.
- **Rückfluss:** Eine Abweichung, die beim nächsten Mal wieder gilt, wird per Knopf als Vorschlag an die Kalkulation gegeben (später an `technik`); nie still.
- **Sollmenge** je Arbeitsgang nach der Formel des Rechenkerns: Fertigungsmenge = Los + Einstellteile + aufgerundet(Los × Ausschuss %). Sollzeit = Rüstzeit + Stückzeit × Bezugsmenge (je Teil, je Zuschnitt, je Aufspannung, jeweils aufgerundet). `fertigung` rechnet nicht selbst nach, sondern bekommt die Formel über die Auskunft der Kalkulation oder einen gemeinsamen Rechenbaustein (eine Rechenlogik, Q5).

### 6.3 Status

Auftrag: **Angelegt → Freigegeben → In Arbeit → Fertig → Abgeschlossen**; daneben Abgebrochen. „Halt“ ist ein Kennzeichen mit Grund (aus dem Kundenauftrag, Index- oder Chargensperre, vom Meister), keine Stufe. Fertig = letzter Arbeitsgang gemeldet; Abgeschlossen = keine Rückmeldung mehr möglich, Nachkalkulation steht.
Arbeitsgang: Offen → Gestartet → Unterbrochen → Fertig; Fremdgang: Offen → Außer Haus → Zurück. Der Status des Auftrags wird aus den Arbeitsgängen abgeleitet, nie getrennt gesetzt.

Änderung oder Storno des Kundenauftrags: `fertigung` antwortet über `IAuftragsbindung` mit Klartext („40 von 100 gefertigt“, „Material entnommen“). Nach der Änderung zeigt der Fertigungsauftrag alt und neu; die AV entscheidet je Zeile (Menge erhöhen, abspalten, abbrechen).

### 6.4 Mengen: Ausschuss, Nacharbeit, Übermenge

- Jede Rückmeldung nennt Gut, Ausschuss (mit Grund aus Katalog) und Nacharbeit. Eingang eines Arbeitsgangs = Gutmenge des Vorgängers; mehr zu melden geht nur mit Grund.
- **Nacharbeit** bleibt im Auftrag: ein eingefügter Arbeitsgang über die betroffene Menge oder, bei anderem Weg, ein abgespaltener Auftrag der Art Nacharbeit.
- **Fehlmenge:** Liegt die Gutmenge unter Auftragsmenge × (1 − Unterlieferung) aus dem Kundenauftrag, schlägt das System einen Nachfertigungsauftrag vor; die AV bestätigt.
- **Übermenge:** Gut über der Auftragsmenge wird gemeldet, wie sie ist. Ob sie mitgeliefert (bis zur Überlieferung des Kunden), eingelagert oder verschrottet wird, entscheidet die AV an der Fertigmeldung; ohne `lager` bleibt es ein Vermerk.

### 6.5 Material, Chargen, Sammelgänge, Fremdgang

- **Materialeinsatz:** Scan des Materialaufklebers am ersten Arbeitsgang bucht die Charge als Einsatz. Geprüft wird: Artikel und Abmessung gegen die Materialposition, Sperre der Charge, Regeneratregel gegen Kunde und Artikel (F10, F11), Zeugnisart gegen die Forderung der Position. Bei nicht chargenpflichtigem Material genügt die Menge, vorbelegt mit dem Soll (F12).
- **Fertigungslos:** Bei chargenpflichtigem Artikel erzeugt die erste Rückmeldung über `IChargen` eine Charge der Stufe Fertigungslos mit den Einsatzchargen als Eltern und der Auftragsnummer als Herkunftsbeleg; Zeugnisse der Vorfahren gelten weiter ([Kern-Datenmodell](kern-datenmodell.md) 4.4).
- **Rest zurück:** Menge oder Maß, tatsächliche Dicke; erzeugt eine Charge Reststück (Teilung) und druckt den Aufkleber.
- **Sammelgang** (neuer Oberbegriff): ein Vorgang an einem Arbeitsplatz, der Arbeitsgänge mehrerer Aufträge gemeinsam bearbeitet: Nest auf der Tafel, Sägeplan, Pressplatte, Ofencharge, Spritzguss-Familienwerkzeug. Er hat eine Nummer, einen Träger, eine Zeile je beteiligtem Arbeitsgang mit Menge und Umlagemaß. **Eine** Rückmeldung am Sammelgang meldet alle Zeilen; die Ist-Zeit wird nach dem Umlagemaß verteilt (Fläche, Soll-Zeit, Stück, Gewicht; je Art voreingestellt). Sammeln darf nur, was dieselbe Behandlung verträgt (bei Platten: Sorte, Farbe, Regenerat-Einordnung, Dicke; Verschnittplan 2.5). Technologiedaten (Schachtelergebnis, Pressprogramm, Einbrennkurve) liefern die Technologie-Bausteine über `ILosergaenzung`; ohne Baustein wird der Sammelgang von Hand gebildet. Der Pressauftrag aus [Pressen](pressen.md) 3 ist ein Sammelgang der Art Pressung.
- **Fremdgang:** „Außer Haus melden“ druckt den Fremdbegleitschein und setzt den Rücktermin (aus der Kalkulation: Lieferzeit des Fremdbearbeiters). „Zurück“ mit Menge, Ausschuss und Zeugnis. Mit `einkauf` entsteht stattdessen der Bedarf; bis dahin ist die Bestellung außerhalb des Systems (ehrlich, wie die Liefermeldung in `auftrag`).

### 6.6 Nachkalkulation Soll / Ist

`fertigung` liefert Zeiten und Mengen, **keine Kosten**: je Arbeitsgang Soll (Plan), Soll bei gemeldeter Menge, Ist, Abweichung; je Materialposition Soll und Ist; Ausschuss je Grund. Die Bewertung in Euro bleibt in `kalkulation`, das über einen Erweiterungspunkt die Ist-Werte abholt ([Auftrag](auftrag.md) 9) und unter seinen Feldrechten zeigt. Meister und AV sehen in `fertigung` die Zeitabweichung, der Werker seine Vorgabezeit (Frage 2).

## 7 Rückmeldung: höchstens zwei Berührungen

Ziel aus [Automatisierung](automatisierung.md) 6. Ein Scan zählt nicht als Klick.

| Schritt | Handlung | Klicks |
|---|---|---|
| Beginn | Karte scannen → Bildschirm zeigt den nächsten offenen Arbeitsgang dieses Arbeitsplatzes mit Zeichnung, Sollmenge, Hinweisen → **Start** | 1 |
| Ende | Karte scannen → Gutmenge ist mit der offenen Menge vorbelegt → **Fertig** | 1 |
| Abweichung | Ausschuss: Zahl und Grund (+2); Teilmenge: Zahl (+1); Unterbrechen: 1 Klick mit Grund | – |
| Material (nur erster Arbeitsgang, nur chargenpflichtig) | Materialaufkleber scannen | 0 |

- **Zwei Betriebsarten je Arbeitsplatzgruppe:** „Start und Ende“ (Zeit wird gemessen) oder „nur Fertig“ (ein Klick; Ist-Zeit bleibt leer oder wird als Zahl nachgetragen). Empfehlung: Start und Ende überall, wo ein Gerät in Reichweite steht (Frage 1).
- **Zeit:** Ist = Ende − Start, abzüglich der Pausen des Schichtmodells und der Unterbrechungen. Am Schichtende wird ein bemannter Vorgang selbsttätig unterbrochen; ein Arbeitsgang mit dem Kennzeichen „läuft mannlos weiter“ (Presse, Spritzguss, Ofen) läuft durch. Beides korrigiert der Meister mit Grund.
- **Mehrmaschinenbedienung:** Ein Werker darf mehrere Vorgänge zugleich gestartet haben; gemessen wird die Belegung je Arbeitsplatz.
- **Idempotent:** Jede Meldung trägt einen Schlüssel des Geräts; doppeltes Antippen oder erneutes Senden bucht nicht zweimal. Die Meldung hat dieselbe Form wie ein Maschinenereignis (Arbeitsplatz, Zeit, Art, Wert, Quelle „Mensch“).
- **Störung, Zeichnungsrückfrage, Materialfehler:** ein Knopf am laufenden Vorgang, legt Aufgabe oder Vorgang am Arbeitsgang an (F14); kein Zettel an der Karte.

## 8 Prüfung

| Prüfung | In `fertigung` | In `qualitaet` (später) |
|---|---|---|
| **Erstteilfreigabe** | Kennzeichen am Arbeitsgang „Erstteil freigeben“ (aus Arbeitsplan oder Musterauftrag). Nach dem Start meldet der Werker „Erstteil zur Prüfung“; bis zur Freigabe durch eine zweite Person mit Recht lässt sich keine Gutmenge über 1 melden. Ergebnis: i. O. / n. i. O. mit Vermerk | Prüfplan mit Merkmalen und Messwerten, Erstmusterprüfbericht |
| **Werkerselbstprüfung** | Haken „geprüft nach Zeichnung“ als Teil der Fertigmeldung, schaltbar je Arbeitsgang; kein Messwert | Merkmale, Messwerte, Grenzwertprüfung, Prüfmittel |
| **Stichprobe** | nur die Naht: Erweiterungspunkte `IRueckmeldemaske` (zusätzliche Felder) und `IRueckmeldesperre` (darf gestartet oder fertig gemeldet werden?) | Stichprobenplan, Prüfauftrag, Sperre, Auswertung |
| **Sperre** | Halt am Auftrag, Sperrkarte drucken, Ausschuss mit Grund, Ereignis `AusschussGemeldet` | Sperrentscheid, Sonderfreigabe, Reklamation |
| **Schweißnachweise** | Pflichtfeld Person und Schweißanweisung an der Rückmeldung, wenn geschaltet | Gültigkeit der Prüfungen, Nachweise |

Grundsatz: `fertigung` hält an und fragt Ja oder Nein; alles mit Merkmal, Messwert oder Plan gehört zu `qualitaet`. `qualitaet` steht in der Kette hinter `fertigung` und wird deshalb nie referenziert, nur über Erweiterungspunkte und Ereignisse angebunden.

## 9 Nahtstellen: Verträge und Ereignisse

**`fertigung` bietet** (Zielmodell, hier präzisiert): A `IFertigungsauftragAuskunft` (Aufträge mit Arbeitsgängen, Mengen, Status, Halt, Endtermin, Zeiten; ohne Kosten, Vorgabezeiten unter Feldrecht); K `IRueckmeldung` (Start, Ende, Menge, Material; idempotent; Aufrufer `terminal`, später `maschinendaten` über Ereignisse); K `IFertigungsreihenfolge` (neu: geplanter Start und Rang je Arbeitsgang, Aufrufer `plantafel`, wie `ILiefertermin` in `auftrag`); E `IRueckmeldemaske`, `ILosergaenzung`, `IRueckmeldesperre` (neu). Ereignisse: `fertigung.fertigungsauftrag.freigegeben`, `.geaendert` (neu), `.abgebrochen` (neu), `.fertig`, `fertigung.arbeitsgang.gemeldet`, `fertigung.ausschuss.gemeldet`. Implementiert: `IAuftragsbindung` (`auftrag`), `IIndexverwendung` (`material`), Erweiterungspunkt der Nachkalkulation (`kalkulation`), `IObjektbezugAufloeser` und `INummernsuche` (Kern; löst den Code der Karte auf), `IAufgabenquelle` (`vorgang`).

| Nachbar | `fertigung` braucht | Stand | Ohne ihn |
|---|---|---|---|
| `kalkulation` | **neue Auskunft** „Arbeitsplan einer Version“: Arbeitsgänge, Materialpositionen, Mengenregeln, Unterteile, ohne Sätze und Kosten; Erweiterungspunkt für Ist-Werte | zu bauen | freie Arbeitsgänge von Hand |
| `auftrag` | `IAuftragAuskunft`, Ereignisse freigegeben / geändert / storniert, `IAuftragsbindung` | Ereignis freigegeben gebaut, Rest Paket 3 und 6 | Lager- und Musteraufträge von Hand |
| `material` | `IArtikelAuskunft`, `IChargenAuskunft`, `IRezyklatPruefung` (gebaut); **K `IChargen`**, Ereignisse Index und Charge gesperrt (zu bauen) | teilweise | Pflicht |
| `ressourcen` | Arbeitsplatz, Gruppe, Sperre (gebaut); Schichtzeiten für den Pausenabzug (Vertrag erweitern); Betriebsmittel | teilweise | Pflicht |
| `dms`, `druck` | Zeichnung am Artikelindex (gebaut); **internes Blatt, Etikett, 2D-Code** (zu bauen; Bibliothek mit Lizenzprüfung) | teilweise | Karte am Bildschirm, kein Druck |
| `vorgang` | Aufgaben (gebaut) | gebaut | keine Störmeldung |
| `lager` | Entnahme, Zugang Fertigware, Reststück, Reservierung | fehlt | Chargenbezug ohne Bestand; „an Lager“ ist ein Vermerk |
| `einkauf` | Bedarf für Fremdgang und Material | fehlt | Fremdbegleitschein und Handmeldung |
| `technik` | Stammarbeitsplan statt Kalkulation als Quelle | fehlt | Kalkulation ist die Quelle |
| `plantafel` | ruft `IFertigungsreihenfolge` | fehlt | Arbeitsvorrat nach Endtermin und Rang des Meisters |
| `qualitaet` | implementiert die Erweiterungspunkte | fehlt | Erstteil und Selbstprüfung als Ja / Nein |
| `versand` | abonniert `.fertig` | fehlt | Liefermeldung von Hand in `auftrag` |
| `terminal` | Gerät, Anmeldung, Kiosk; ruft die Werkerseiten | fehlt | Büro-PC und Handy mit gewöhnlicher Anmeldung |
| `maschinendaten` | Stückzahl und Zustand als Meldung | fehlt | Meldung von Hand |

## 10 Abgleich mit der Architektur

| Festlegung | Wie das Konzept sie einhält |
|---|---|
| Modulschnitt, Schicht 4 (R1) | ein Modul `fertigung` mit Fertigungsauftrag, Arbeitsgang, Materialeinsatz, Rückmeldung, Sammelgang, Karte; keine Planung (→ `plantafel`), kein Bestand (→ `lager`), kein Prüfplan (→ `qualitaet`), kein Gerät (→ `terminal`) |
| Datenhoheit (F15) | `fertigung` führt Auftrag, Auftragsarbeitsplan und Rückmeldung. Charge und Zeugnis führt `material`, Arbeitsplatz `ressourcen`, Zeichnung `dms`, Kundentermin `auftrag`, Kosten `kalkulation`; übernommen wird als Stand von damals mit Schlüssel (R5, T5) |
| Erlaubte Abhängigkeiten (R1–R3) | referenziert nur Kern, Plattform, Stammdaten, `kalkulation` und in der Kette davor stehende Module (`lager`, `einkauf`, `auftrag`). `plantafel`, `qualitaet`, `versand`, `terminal` werden nie referenziert, nur über Ereignis, Kommando von oben oder Erweiterungspunkt erreicht. Kein Zyklus |
| Verträge (T3, R7, R8) | Auskunft nebenwirkungsfrei mit fachlichen Schlüsseln; Kommandos idempotent; fremde Daten nur über deren Kommando (`IChargen`, später `ILagerbuchung`, `IBedarfMelden`) |
| Ereignisse | versionierte Records im Ausgangsbuch der Fachtransaktion, Behandler idempotent; Namen nach gebautem Muster `fertigung.<objekt>.<ereignis>` |
| Schema je Modul (T7) | Schema `fertigung`, eigene Migrationen; `Domain/` persistenzfrei (T6); Entitäten `[Protokolliert]` (T13) |
| Rechte (T10–T12, B12) | Rechte im Manifest (Abschnitt 11), Werker-Rechte mit `AmTerminal`; Feldrecht für Vorgabezeiten; Kosten gibt es im Schema nicht |
| Betrieb ohne Nachbarn (T4) | Pflicht nur Kern, `material`, `ressourcen`; alles andere optional aufgelöst (Tabelle in 9) |
| Mandanten (T9) | alle Tabellen `IMandantEigen`; der Code der Karte trägt keinen Mandanten, aufgelöst wird im Mandanten der Sitzung; Hintergrundanlage im Systemkontext mit dem Mandanten des Ereignisses |
| Maschinenanbindung | Stufe 1 „Code und manuelle Meldung“; die Rückmeldung hat die Form des Maschinenereignisses mit Quelle „Mensch“, sodass `maschinendaten` später dieselbe Strecke speist |
| Nummern (F13), Mengen (F7, F8) | Nummernkreis im Manifest; Mengen über die Kern-Typen, `decimal`, ungerundet |
| Automatik (F16), Papierlos (F1), Index (F3–F6) | Abschnitte 6.1, 3, 4.3 |

**Abweichungen und Änderungsvorschläge** (nichts davon wird still umgesetzt; ARCHITEKTUR, LEITPLANKEN und BACKLOG bleiben unverändert, bis der Inhaber entschieden hat):

| Nr | Vorschlag | Grund | Folge |
|---|---|---|---|
| A1 | **Baureihenfolge:** `fertigung` vor `technik`, `lager`, `einkauf`. In der Spalte „Nutzt“ werden `technik`, `lager`, `maschinendaten` zu optional | Entscheidung des Inhabers, den Fertigungsauftrag vorzuziehen | Quelle des Arbeitsplans ist zunächst die Kalkulation; neue Auskunft in `kalkulation`. Kommt `technik`, wechselt nur die Quelle beim Anlegen. Kein Regelbruch (Schicht 3 unter 4) |
| A2 | **Begriff:** „Laufkarte mit Code“ (Zeilen `fertigung`, `terminal`, Maschinen Stufe 1) wird „Materialkarte mit Code“; „Laufkarte“ heißt nur noch die Ansicht am Gerät | Leitfrage; eine gedruckte Laufkarte gibt es nicht | Text in ARCHITEKTUR, Verschnittplan 4.5, Vorgangskommunikation 1 angleichen |
| A3 | **Neue Verträge und Ereignisse:** `IFertigungsreihenfolge` (K), `IRueckmeldesperre` (E), Ereignisse `.geaendert`, `.abgebrochen`; in `kalkulation` die Arbeitsplan-Auskunft | Planung und Prüfung stehen in der Kette hinter `fertigung` und brauchen einen Weg nach R3 | Zeilen `fertigung` und `kalkulation` im Modulkatalog ergänzen |
| A4 | **`terminal` ist Rahmen, nicht Fachseite:** Gerät, Anmeldung, Kiosk, Bindung an den Arbeitsplatz. Die Werkerseiten (`CO11`) gehören `fertigung` und werden als T-Code aufgerufen | R9 (Sichten halten nur Einstellungen und Lesemodelle) und die Regel „Seiten importieren keine Seiten anderer Module“; nur so funktioniert Stufe 1 ohne `terminal` | Zeile `terminal`: „Laufkarte, Zeichnung, Störmeldung“ streichen bzw. als „ruft auf“ fassen |
| A5 | **Manuelle Meldung** wird in `fertigung` gespeichert und nicht zuerst als Maschinenereignis in `maschinendaten` erzeugt | `maschinendaten` ist Komfortstufe; die Form ist dieselbe | Satz im Abschnitt „Maschinen“ präzisieren |
| A6 | **`druck`** bekommt interne Blätter, Etikettenformate und Code; Verantwortung im Modulkatalog ergänzen | heute nur Kundenbelege | neue Bibliothek, Lizenz prüfen |
| A7 | **F1 klarstellen:** „Kennzeichnung von Material und Ware (Karte, Aufkleber, Sperrkarte, Begleitschein außer Haus) ist kein Medienbruch, solange sie keine Angabe trägt, die nicht im System steht“ | sonst widerspricht die Materialkarte dem Wortlaut „keine Zettel“ | erledigt: vom Inhaber freigegeben am 28.12.2026 |
| A8 | **Rolle Meister** als Systemrolle | BACKLOG: „Rolle mit `fertigung`“ | Rollenvorschläge in den Manifesten |

## 11 Rechte: Wer sieht was

| Recht | Inhalt | Werker | Meister | AV | Kalkulator |
|---|---|---|---|---|---|
| `fertigung.auftrag.sehen` (AmTerminal) | Auftrag, Arbeitsgänge, Material, Zeichnung | x | x | x | x |
| `fertigung.auftrag.anlegen` / `.aendern` / `.freigeben` | `CO01`, `CO02`, Arbeitsplan ändern, teilen, zusammenfassen | | freigeben | x | |
| `fertigung.rueckmeldung.melden` (AmTerminal) | Start, Ende, Menge, Material, Störung | x | x | x | |
| `fertigung.rueckmeldung.korrigieren` | nachtragen, stornieren, Zeit korrigieren | | x | x | |
| `fertigung.erstteil.freigeben` (AmTerminal) | Erstteilfreigabe, nie durch den Meldenden selbst | | x | x | |
| `fertigung.halt.setzen` | Halt, Sperrkarte | | x | x | |
| `fertigung.vorgabezeit.sehen` (Feldrecht, AmTerminal) | Soll-Zeiten und Zeitabweichung | Frage 2 | x | x | x |
| `fertigung.kunde.sehen` (Feldrecht) | Kunde, Kundenauftrag, Bestellnummer | | x | x | x |
| `fertigung.melder.sehen` (Feldrecht) | wer gemeldet hat | | x | x | |
| `fertigung.einstellung.aendern` | `OCO1` | | | x | |

**Werker sehen nie Preise oder Kosten**, und zwar durch den Aufbau: Das Schema `fertigung` enthält keine Sätze, Kosten oder Preise; die Auskunft der Kalkulation für den Arbeitsplan liefert keine; die Nachkalkulation in Euro liegt in `kalkulation` unter dessen Feldrechten. Ein Test liest jede Antwort von `fertigung` mit Werkerrecht gegen eine Liste verbotener Felder.

## 12 Bedienung

| T-Code | Seite | Rolle |
|---|---|---|
| `CO01` / `CO02` / `CO03` | Fertigungsauftrag anlegen / ändern / anzeigen | AV |
| `CO05` | Fertigungsaufträge: Arbeitsliste mit Filter Status, Termin, Gruppe, „wartet auf“ (Freigabe, Material, Fremd, Erstteil, Halt); Sammelfreigabe | AV |
| `CO07` | Sammelgang bilden und anzeigen (Nest, Sägeplan, Pressplatte, Ofencharge) | AV, Meister |
| `CO11` | Rückmelden: Ziel jedes Scans; Arbeitsvorrat des Arbeitsplatzes | Werker |
| `CO13` | Rückmeldungen korrigieren und nachtragen | Meister |
| `CO15` | Meisterübersicht: je Gruppe laufend, wartend, gestört, überfällig; Rang setzen | Meister |
| `OCO1` | Einstellungen: Betriebsart je Gruppe, Ausschussgründe, Umlagemaße, Automatik, Kartenformat | AV |

Codes nach B1; keiner ist heute vergeben (geprüft gegen die Liste der Transaktionscodes).

**AV: vom bestätigten Kundenauftrag zur Karte (Ziel: 2 Klicks je Auftrag, 0 Felder).** `CO05` zeigt die selbsttätig angelegten Aufträge mit Prüfzeile (Arbeitsplan vollständig, Arbeitsplätze nicht gesperrt, Index freigegeben, Material benannt). „Freigeben“ (1) druckt die Karten; bei mehreren Aufträgen „alle markierten freigeben“ (2 Klicks für alle).

```
CO05  Fertigungsaufträge                    [Angelegt 6] [Freigegeben 14] [In Arbeit 9] [Halt 1]
 FA       Artikel/Index   Bezeichnung      Menge  Endtermin   wartet auf     Prüfung
 4000123  10004711 / C    Lagerbock links  100    14.01.2027  Freigabe       ✔ ✔ ✔ ✔
 4000124  10004712 / A    Deckel           250    16.01.2027  Freigabe       ✔ ! Arbeitsplatz gesperrt
 [Markierte freigeben und Karten drucken]
```

**Werker: ein Vorgang (2 Scans, 2 Klicks; mit Ausschuss +2).**

```
CO11  Drehen 2                                             Abmelden
┌──────────────────────────────────────────────────────────────────┐
│ FA 4000123   Lagerbock links        INDEX C      100 St          │
│ 0020 Drehen · Soll 105 St · Material S235JR Fl 80×10             │
│ ┌───────────────────────────────┐   Gut   [ 105 ]  (vorbelegt)   │
│ │        Zeichnung              │   Ausschuss [ 0 ]              │
│ │        (antippen = groß)      │                                │
│ └───────────────────────────────┘   [ FERTIG ]   [ Unterbrechen ]│
│ [ Störung melden ]  [ Rückfrage ]                [ Rest zurück ] │
└──────────────────────────────────────────────────────────────────┘
```

Ohne Scan zeigt `CO11` den Arbeitsvorrat des Arbeitsplatzes (Rang, Endtermin, „Material da?“); Antippen einer Zeile ersetzt den Scan (+1 Klick).

**Meister: eingreifen (Ziel: je Fall höchstens 3 Klicks).** `CO15` zeigt je Gruppe Kacheln; eine Zeile antippen öffnet den Auftrag mit den Knöpfen Halt, Rang, Arbeitsplatz tauschen, Abspalten, Karte nachdrucken. Erstteilfreigabe erscheint als Aufgabe und am Gerät des Arbeitsplatzes: Scan, „i. O.“ (1 Klick).

| Messfall für die Testrunde (B14) | Ziel |
|---|---|
| 1 Sechs Positionen eines bestätigten Kundenauftrags freigeben, Karten drucken | 2 Klicks, 0 Felder |
| 2 Arbeitsgang ohne Abweichung melden | 2 Scans, 2 Klicks |
| 3 Arbeitsgang mit 4 Stück Ausschuss und Rest zurück | 2 Scans, 5 Klicks, 2 Zahlen |
| 4 Ofencharge mit drei Aufträgen aufhängen und abnehmen | 5 Scans, 2 Klicks |
| 5 Eilmenge von 40 Stück abspalten, Karten neu | 3 Klicks, 1 Zahl |
| 6 Fremdgang außer Haus melden, Begleitschein drucken | 1 Scan, 2 Klicks |

## 13 Rechenbeispiele (Q5)

Von Hand gerechnet und gegengerechnet; sie werden Referenzwerte der Tests. Ausgangslage: Los 100, Einstellteile 2, Ausschuss 3 %.

| Nr | Fall | Rechnung | Ergebnis |
|---|---|---|---|
| 1 | Fertigungsmenge | 100 + 2 + aufgerundet(100 × 3 / 100) = 100 + 2 + 3 | **105 St** |
| 2 | Sollzeit Drehen, Rüsten 45 min, 2,4 min je Teil | 45 + 105 × 2,4 = 45 + 252 | **297 min** (4,95 h) |
| 3 | Sollzeit Fräsen, Rüsten 30 min, 6 min je Aufspannung, 4 Teile je Aufspannung | Aufspannungen = aufgerundet(105 / 4) = 27; 30 + 27 × 6 = 30 + 162 | **192 min** |
| 4 | Ist-Zeit Drehen: Start 07:10, Ende 12:40, Pause 09:00–09:15 | 330 − 15 | **315 min**; Abweichung 315 − 297 = +18 min = **+6,06 %** |
| 5 | Ausschussquote Drehen: gut 101, Ausschuss 4 | 4 / 105 | **3,81 %**; Eingang Fräsen 101 |
| 6 | Soll bei gemeldeter Menge, Fräsen meldet 98 gut + 3 Ausschuss = 101 | aufgerundet(101 / 4) = 26; 30 + 26 × 6 = 186; Ist 205 | Abweichung +19 min = **+10,2 %** (gegen Plan 192: +13 min) |
| 7 | Fehlmenge bei Unterlieferung 0 %: gut 98 von 100 | Fehlmenge 2; Nachfertigung 2 + 2 + aufgerundet(2 × 0,03) = 2 + 2 + 1 | Vorschlag **5 St** Fertigungsmenge. Bei Unterlieferung 5 %: Grenze 95, 98 genügt, kein Vorschlag |
| 8 | Teillos: nach dem Drehen (101 gut) werden 40 abgespalten, Rest 61 | Fräsen Rest: aufgerundet(61 / 4) = 16 → 30 + 96 = 126; Eilmenge: 10 → 30 + 60 = 90; zusammen 216; ungeteilt 186 | Mehraufwand **30 min** (ein zweites Rüsten; 16 + 10 = 26 Aufspannungen wie ungeteilt) |
| 9 | Materialbedarf Zuschnitt 500 × 300 × 20 mm, Dichte 0,95 g/cm³, 4 Teile je Zuschnitt | Zuschnitte = aufgerundet(105 / 4) = 27; je Zuschnitt 50 × 30 × 2 cm³ × 0,95 = 2,85 kg; 27 × 2,85 | **27 Zuschnitte, 76,95 kg** (ohne Verschnitt; Verschnitt nach der Regel der Kalkulation). Ist 28 Zuschnitte → +2,85 kg = **+3,70 %** |
| 10 | Sammelgang Ofen, Ist 90 min, Umlage nach Fläche: A 12 m², B 6 m², C 2 m² | Summe 20; 90 × 12/20, 90 × 6/20, 90 × 2/20 | **A 54, B 27, C 9 min** (Summe 90) |
| 11 | Sammelgang Nest, Ist 47 min, Umlage nach Soll-Schneidzeit: A 12,5; B 20; C 7,5 min | Summe 40; 47 × 12,5/40; 47 × 20/40; 47 × 7,5/40 | **A 14,6875; B 23,5; C 8,8125 min** (Summe 47; ungerundet gespeichert, F8) |
| 12 | Personenzeit datensparsam: Belegung 315 min, Bedienanteil 0,5 | 315 × 0,5 | **157,5 min** |
| 13 | Auftrag gesamt (Zeilen 2, 3, 4, 6) | Soll 297 + 192 = 489; Ist 315 + 205 = 520 | **+31 min = +6,34 %** |

Eigenschaftstests: Summe der Umlage = Ist-Zeit des Sammelgangs; Gut + Ausschuss + Nacharbeit ≤ Eingang; Summe der Teillose = Menge vor dem Teilen; Sollzeit steigt nie bei sinkender Menge; doppelt gesendete Rückmeldung ändert nichts.

## 14 Pakete, Abhängigkeiten, Risiken

**Einordnung (Stand 29.12.2026, maßgeblich: [BACKLOG](../BACKLOG.md), „Jetzt, Danach, Später“):** Paket 1 folgt auf `auftrag` Paket 4 und das Anfragemodul und bringt die Vorkehrungen aus [Qualität](qualitaet.md) 7.1 (Mengentopf „in Klärung“, Ausschuss als Zeilen je Grund, leere Erweiterungspunkte `IRueckmeldemaske` und `IRueckmeldesperre`, Prüfpflichten als Liste, stabile Schlüssel) und [Werkzeuge](werkzeuge.md) 6.3 (Programmname und Werkzeugliste am Arbeitsgang, Rüsten und Fertigen getrennt gemeldet) von Anfang an mit. Dann `pruefmittel` Stufe 1 → `werkzeuge` Stufe 1 → Paket 2; die Pakete 3 bis 5 nach `einkauf`. Paket 5 füllt die Erweiterungspunkte, es schafft sie nicht erst.

| Paket | Inhalt | Berührt | Voraussetzung |
|---|---|---|---|
| **1 Kern** (allein nützlich am Büro-PC und Handy, ohne Terminal, ohne Scanner) | Fertigungsauftrag aus Kundenauftrag (selbsttätig angelegt), für Lager und als Muster; Auftragsarbeitsplan als Kopie mit Änderungsgeschichte; Status; Freigabe; **Materialkarte als PDF im Format 100 × 150 mit Code und Klartext**; Rückmeldung „nur Fertig“ und „Start und Ende“ mit Gut und Ausschuss über `CO11` (Nummer tippen oder Handykamera); `CO01`–`CO03`, `CO05`, `CO11`, `OCO1`; Rolle Meister; Soll / Ist in Zeit; `IAuftragsbindung` als Text | `fertigung` neu; `kalkulation` (Arbeitsplan-Auskunft); `auftrag` (`IAuftragAuskunft`); `druck` (internes Blatt, Code) | `auftrag` Paket 3 (Ereignisse geändert, storniert) |
| **2 Material und Rückverfolgung** | Materialeinsatz mit Chargenscan und Prüfungen, Fertigungslos, Rest zurück mit Aufkleber, Kartenstand und ungültige Karte, Indexsperre und Halt, Sperrkarte, `IIndexverwendung` | `fertigung`; `material` (`IChargen`, Ereignisse Sperre); `druck` (Aufkleber) | Paket 1 |
| **3 Menge und Weg** | Abspalten, Zusammenfassen, Nacharbeit, Nachfertigungsvorschlag, Übermenge, Fremdgang mit Begleitschein, Baugruppen mit Unteraufträgen, `CO13`, `CO15`, Nachmeldung | `fertigung` | Paket 1 |
| **4 Sammelgang** | Sammelgang mit Träger und Umlage, `CO07`, Ofencharge mit Gehängemarke, Pressauftrag, Sägeplan | `fertigung`; Technologie-Bausteine über `ILosergaenzung` | Paket 2 |
| **5 Prüfung und Nachkalkulation** | Erstteilfreigabe, Selbstprüfung, Erweiterungspunkte für `qualitaet`; Ist-Werte an `kalkulation` | `fertigung`, `kalkulation` | Paket 1 |
| **6 Anschluss** | `terminal` (PIN, Kiosk, Gerätebindung), `lager`, `einkauf`, `plantafel`, `versand`, `maschinendaten` | jeweils mit dem Nachbarn | – |

| Risiko | Gegenmaßnahme |
|---|---|
| Rückmeldung wird vergessen oder am Schichtende gesammelt; Zeiten sind wertlos | zwei Klicks, Gerät in Reichweite, Meisterübersicht zeigt „läuft seit 14 h“, Betriebsart „nur Fertig“ dort, wo Zeitmessung nicht trägt; Kennzahl „Anteil nachgetragener Meldungen“ |
| Alte Karte bleibt in der Halle | Kartenstand, Scan sperrt; Karten sind kurzlebig und werden mit dem Abschluss entsorgt |
| Karte oder Aufkleber wird unlesbar (Öl, Hitze) | Tasche, Polyester mit Harzband, Klartextnummer, Nachdruck am Ort; Material vor dem Kauf im eigenen Kühlschmierstoff testen |
| Handykamera scannt nicht (Verbindung unverschlüsselt, Browser ohne Unterstützung) | Handscanner als Tastatur ist der Hauptweg; Kamera nur Zusatz; mit dem Betriebskonzept klären |
| Arbeitsplan der Kalkulation ist für die Fertigung zu grob | Änderung am Auftrag mit Rückfluss als Vorschlag; mit `technik` entsteht der Stammarbeitsplan |
| Zwei Rechenwege für Sollzeiten (Kalkulation und Fertigung) laufen auseinander | ein gemeinsamer Rechenbaustein; Test vergleicht beide mit den Beispielen aus Abschnitt 13 |
| Ohne `lager` wirkt der Materialeinsatz wie eine Bestandsbuchung | Oberfläche sagt „Charge zugeordnet“, nicht „entnommen“; kein Bestand vorgetäuscht |
| Zeiten je Person entstehen durch die Hintertür (Protokoll) | Feldrecht, keine Auswertung, Hinweis in `OCO1`; vor Änderung fachkundig prüfen |
| Normforderung wird falsch eingeschätzt | Schalter je Artikel statt fester Annahme; Abschnitt 2 vor dem ersten Normauftrag mit der Zertifizierungsstelle abgleichen |

## 15 Widersprüche und Lücken gegenüber den gelesenen Unterlagen

1. **„Laufkarte“:** ARCHITEKTUR (Zeilen `fertigung`, `terminal`, Maschinen Stufe 1) und Verschnittplan 4.5 sprechen von einer Laufkarte, die das Los begleitet. Hier ist das die Materialkarte; die Laufkarte gibt es nur am Bildschirm (Vorschlag A2).
2. **Automatisierung Zeile 12** („vorschlagen, AV bestätigt“) gegen den Wunsch nach selbsttätiger Anlage: hier getrennt in Anlegen (selbsttätig) und Freigeben (Mensch).
3. **Auftrag Abschnitt 9** nennt das Ereignis „freigegeben“; ein Ereignis „bestätigt“ gibt es nicht. Seine Nutzlast enthält weder Positionsart noch Zuschnittmaß, Zeugnis, Erstmuster; `fertigung` liest sie über die Auskunft nach.
4. **BACKLOG** setzt `technik`, `lager`, `einkauf` vor `fertigung` (Vorschlag A1).
5. **Kalkulation** ist laut Zielmodell auch Nachkalkulation, kennt als Schicht 3 aber `fertigung` nicht: gelöst über den Erweiterungspunkt, den [Auftrag](auftrag.md) 9 schon nennt; er ist noch nicht entworfen.
6. **Pressen 3** führt den Pressauftrag als eigenes Objekt, Verschnittplan kennt keinen Oberbegriff: hier „Sammelgang“ für Nest, Sägeplan, Pressung, Ofencharge.
7. **Benutzerverwaltung 2.6** bindet Werker an das Terminal; Stufe 1 braucht Werkerrechte auch bei gewöhnlicher Anmeldung. Die Rechte sind dieselben, die Sitzungsart eine andere.
8. **Leitplanke F1** („keine Zettel“) gegen Karte, Sperrkarte und Begleitschein: mit A7 geklärt. **F10/F11** und der Code sagen noch `Rezyklat`, die Konzepte „Regenerat“; dieses Konzept bleibt bei „Regenerat“.
9. **`material`** kennt weder ein Kennzeichen „Lebensmittelkontakt“ noch den Eigentümer einer Charge; beides braucht die Karte. Bis dahin: Lebensmittelkontakt über die geforderte Zeugnisart, Beistellung über das Kennzeichen der Auftragsposition.
10. **`ressourcen`** gibt Schichtzeiten in keinem Vertrag heraus; der Pausenabzug braucht sie.

## 16 Fragen an den Inhaber

**Entschieden am 28.12.2026: alle sechs nach Empfehlung.**

1. **Sollen Zeiten gemessen werden (Start und Ende je Arbeitsgang), und mit Bezug zur Person?** *Empfehlung: Start und Ende je Arbeitsgang, ausgewertet nur je Auftrag und Maschine; Person nur im Protokoll und als Pflichtfeld beim Schweißen, wenn ein Auftrag es verlangt.* Ohne gemessene Zeit gibt es keine Nachkalkulation, und die war der Grund für das Modul; die Messung je Maschine genügt dafür. Nur „Fertig“ zu melden spart einen Klick, liefert aber keine Zeiten. Zeiten je Person bringen kaum mehr Erkenntnis, kosten Vertrauen und sind rechtlich zu prüfen.
2. **Sieht der Werker die Vorgabezeit seines Arbeitsgangs?** *Entschieden am 29.12.2026: ja.* *Empfehlung: ja, als Zeit, nie als Geld.* Wer die Vorgabe kennt, meldet früh, wenn sie nicht passt, und die Kalkulation lernt daraus. Verdeckte Zeiten führen dazu, dass Abweichungen erst in der Nachkalkulation auffallen; offene Zeiten können als Druck empfunden werden, deshalb ohne Vergleich zwischen Personen.
3. **Darf das System Fertigungsaufträge selbst freigeben?** *Empfehlung: anlegen ja, freigeben zunächst nur die AV mit einem Klick; nach drei Monaten für Wiederholteile mit unverändertem Arbeitsplan selbsttätig schalten.* Die Freigabe druckt Karten und bindet Material; ein Fehler dort landet in der Halle. Für Wiederholteile ist die Prüfung der AV Routine und kann entfallen, sobald die Daten erprobt sind.
4. **Gedruckte Einwegkarte oder wiederverwendbare neutrale Karten?** *Empfehlung: gedruckte Karte in wiederverwendbarer Tasche; feste Marken nur an Gehängen, Formen und festen Behältern.* Nur die gedruckte Karte trägt Klartext und schützt bei Geräteausfall vor Verwechslung. Neutrale Karten sparen Etiketten, machen aber jedes Los ohne Scanner unkenntlich.
5. **Steht der Kunde auf der Karte?** *Empfehlung: nein, außer bei Beistellung als „Eigentum Kunde“.* Die Karte geht bei Fremdvergabe außer Haus und liegt offen in der Halle; für die Arbeit wird der Name nicht gebraucht. Mit Kundenname erkennt der Meister Aufträge schneller, dafür genügt ihm der Bildschirm.
6. **Welche Nachweispflichten sollen von Anfang an abgedeckt sein: Stahlbau nach EN 1090 (welche Ausführungsklasse), Lebensmittelkontakt, Druckgeräte?** *Empfehlung: losweise Rückverfolgung über Charge und Aufkleber für alle chargenpflichtigen Artikel bauen (deckt EXC2, vermutlich EXC3 losweise, und Lebensmittelkontakt); stückweise Kennzeichnung, Schweißerzuordnung je Naht und Umstempeln erst, wenn ein Auftrag es verlangt.* Losweise ist mit Karte und Aufkleber ohne Mehraufwand zu haben. Stückweise Kennzeichnung kostet an jedem Teil Zeit und braucht ein Markierverfahren; sie auf Verdacht zu bauen, verletzt F12.
