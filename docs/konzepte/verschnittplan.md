# Konzept Verschnittplan

Stand 24.12.2026. Ergänzt [Plattenbearbeitung](plattenbearbeitung.md), [Preise](preise.md), [Angebot](angebot.md), [Auftrag](auftrag.md),
[Detailkalkulation je Technologie](detailkalkulation-technologien.md) (Sägen, Hobeln), [Artikelanlage](artikelanlage.md) und das
[Kern-Datenmodell](kern-datenmodell.md) (Chargen, Reststück). Alles zu Pressen, Pressformen und Pressformaten steht in
[Pressen und Pressformate](pressen.md) und wird hier nur gelesen.

Auftrag des Inhabers: Bei Zuschnitten sollen keine zu großen Reste entstehen. Das soll schon in der Berechnung berücksichtigt werden, und das
ERP soll einen Verschnittplan auf die Lagerplatten erstellen. Gleichwertiger zweiter Weg: Zuschnitte direkt aus einer Pressplatte. Der Plan
muss an der Säge wirklich ausführbar sein.

**Was feststeht** (Angaben des Inhabers): Standardplatten 2050 × 1020 und 3050 × 1250 in festen Dicken; pressblank Dicke −0/+4 mm; Zuschnitt
Dicke ±0,2 mm, Länge und Breite nach DIN ISO 2768-m, je Position abweichend möglich und dann gegebenenfalls aus dickerer Platte; Reststücke
sind Chargen des Plattenartikels mit eigenen Maßen; Zuschnittpreis über Kilopreis je Sorte und Dickenbereich; nicht jede Presse kann jede
Dicke; **Schnittfuge vorläufig 5 mm bis einschließlich 100 mm Dicke, darüber 7 mm**, als pflegbare Staffel. Der Begriff heißt **Regenerat**
(Anzeige und Belege; interne Schlüssel und ältere Konzepte heißen noch anders).

**Entscheidungen des Inhabers vom 24.12.2026** (gehen älteren Stellen in diesem Dokument vor):

- **Zwei Nutzungen:** (1) Der Vertrieb verkauft Zuschnitte. (2) AV und Kalkulation suchen sinnvolle **Rohmaße für Fertigteile aus
  Kunststoff**: Fertigmaß, Aufmaß je Seite, Teile je Zuschnitt; übernommen wird per Knopf (V2). **Metall** (Blechformate, Stangen nach
  Länge, Schachteln beim Laser) ist ein eigener zweiter Schritt und hier nicht enthalten.
- **Schnittfuge:** bis einschließlich 100 mm Dicke 5 mm, darüber 7 mm, beide pflegbar; Schalter „immer mit fester Fuge rechnen“; je Plan
  überschreibbar. Der Plan meldet, wenn die andere Fuge die Stückzahl ändert, und warnt, wenn es nur ganz genau passt. Eine
  **Preisrechnung** nimmt immer 7 mm.
- **Hobeln:** höchstens 1,0 mm je Durchgang (Schätzung, an der Maschine pflegbar), immer beide Seiten; Mindestzugabe **insgesamt 2 mm**
  (pflegbar). Fertig 20 mm braucht also mindestens 22 mm Rohdicke.
- **Mindestrest** 150 × 500 mm. **Der Kilopreis enthält den Verschnitt schon:** Der Plan ändert keinen Preis, und kein Preis hängt an
  einer erhofften Sammelplatte.
- Sägen, Hobeln und Plattenpressen bekommen **keine Detailkalkulation**, nur einfache Zeitwerte an der Maschine.
- **Pressplatten werden besäumt**, weil der Pressrand unsauber ist (Abschnitt 2.1).
- **Der Spanner braucht bei jedem Schnitt Platz:** kleine Säge etwa 120 mm, große 150 mm. Das gehaltene Stück darf ein gutes Teil sein
  (Abschnitt 2.3).
- **Freier Platz auf der Pressplatte wird mit Lagerplatten gefüllt**, z. B. 2050 × 1020 oder 3050 × 1250, die fürs Lager mitgefertigt
  werden (Abschnitte 2.7 und 8).

**Was nicht feststeht**, ist eine **pflegbare Vorgabe**, nie ein fester Wert im Programm: Besäumrand, Aufmaß, Grenzen von Säge und Hobel,
Pressformate. Fehlt eine Vorgabe, nennt das System das fehlende Feld und fragt im Rechner danach.

## 1 Nutzen und Ablauf je Rolle

Handgriffe, die entfallen (B14): Aufteilung auf dem Block skizzieren; überschlagen, wie viele Stück auf eine Platte gehen; im Lager nach
einem passenden Rest suchen; dem Kunden eine günstigere Menge von Hand ausrechnen; Maße des Rests aufschreiben und abtippen.

| Rolle | Wo | Was das System tut | Eingabe (Ziel) |
|---|---|---|---|
| **Vertrieb** | Zuschnittposition im Angebot (`VA21`), später im Auftrag | Rechnet beim Verlassen der Menge den Plan mit. An der Zeile steht ein **Hinweis nur für den Vertrieb**: Stück je Platte, freie Plätze, was übrig bleibt, günstigere Menge. Ein Klick öffnet Skizze und Vergleich der Wege (Lagerplatte je Format, Pressplatte) | 0 Felder, 0 Klicks; Vergleich 1 Klick |
| **Kalkulator** | Materialposition der Kalkulation, Detailkalkulation Sägen | „Verschnitt aus Plan“ statt Prozent von Hand; Schnittzahl und Schnittlänge für die Sägezeit kommen aus demselben Plan | 1 Klick „aus Plan übernehmen“ |
| **AV** | Rechner `KA31`; später Arbeitsvorrat „Zuschnitte“ | Fasst offene Zuschnitte gleicher Sorte, Farbe und Dicke zu einem Plan zusammen, auch über mehrere Aufträge und Kunden; schlägt Reste zuerst vor, wählt Weg und Reihenfolge Hobeln/Sägen, gibt den Plan frei | Positionen wählen, 1 Klick „Planen“, 1 Klick „Freigeben“ |
| **Säge** | Ausdruck oder Terminal | Je Platte Skizze mit nummerierten Teilen, Schnittfolge in der Reihenfolge des Sägens mit Anschlagmaßen, Stückliste, Reste mit Maß und Ziel (Lager oder Mahlgut). Keine Preise | Je Platte 1 Tipp „wie geplant“; nur Abweichungen eingeben |
| **Lager** | Rückmeldung der Säge | Legt jeden verwertbaren Rest als Charge der Stufe „Reststück“ mit Maßen an, druckt den Aufkleber, bucht Abfall als Mahlgut (Masse berechnet, F9) | Lagerplatz bestätigen |

Stufen der Automatik (F16): Im Angebot wird **vorbelegt** (Hinweis ohne Wirkung auf den Beleg). Der Plan für die Fertigung wird
**vorgeschlagen und bestätigt** (AV gibt frei). Selbsttätig bucht nichts; der Rest entsteht erst mit der Rückmeldung der Säge.

## 2 Rechenverfahren

### 2.1 Modell

| Punkt | Regel | Empfehlung und Grund |
|---|---|---|
| Schnitte | Nur **durchgehende Schnitte** von Kante zu Kante. Jeder Plan ist ein Schnittbaum: ein Schnitt teilt ein Rechteck in zwei | Entspricht der Plattensäge; die Schnittfolge ergibt sich daraus |
| Schnittfuge | Abschnitt 2.2. Rechenregel: Auf der Strecke `S` liegen `n = abrunden((S + f) / (t + f))` Teile der Kantenlänge `t` bei Fuge `f`. Zwischen Teil und Restmaterial liegt immer eine Fuge, an der Plattenkante keine. Ein Streifen schmaler als die Fuge verschwindet im Schnitt | Die Fuge ist kein fester Wert (Inhaber) |
| Besäumen | Rand je Seite: Lagerplatte und Reststück laut Vorgabe (0), Pressplatte laut Pressform (`CF01`/`CF02`), sonst laut `OMB2` (Auslieferung 15 mm, Annahme). Im Plan änderbar, 0 schaltet ab. **Der Rand ist der gesamte Abtrag je Seite einschließlich Fuge:** 15 mm bei Fuge 5 heißt Anschlag 10, 5 mm werden Späne. Geplant wird auf dem besäumten Maß; die Besäumschnitte sind die ersten im Plan. Ist die Platte länger als der längste Schnitt der Säge, werden zuerst die kurzen Seiten besäumt, dann wird quer auf sägbare Längen geteilt und jedes Stück für sich besäumt. Benachbarte Stücke bleiben dabei zusammen, solange sie gemeinsam unter den längsten Schnitt passen: weniger Besäumschnitte | Pressrand ist nie Ware; bei besäumten Lagerplatten kostet ein Pflichtrand nur Ausbeute |
| Drehen | Erlaubt (Vorgabe), je Position abschaltbar | Gemischte Ausrichtung bringt deutlich mehr Stück (Abschnitt 6); dass keine Richtung zu beachten ist, ist eine Annahme |
| Maße | Geplant wird das Nennmaß. Toleranz Länge/Breite nach DIN ISO 2768-m (über 120 bis 400 mm ±0,5; über 400 bis 1000 ±0,8; über 1000 bis 2000 ±1,2; über 2000 bis 4000 ±2 mm) oder die der Position. Kante „gehobelt“ oder „gefast“ und engere Toleranzen bekommen eine **Kantenzugabe** je Seite (Vorgabe); geplant wird dann das Sägemaß | Die Toleranz ändert nicht die Aufteilung, nur das Sägemaß |
| Menge | Über mehrere Platten; gleiche Aufteilungen werden zu „3 × Plan A“ zusammengefasst | Gleiche Pläne schneidet die Säge mit einer Einstellung, bei Paketschnitt gestapelt |
| Mischung | Alle Teile gleicher Sorte, Farbe, Regenerat-Einordnung, Oberfläche und Ausgangsdicke in einem Plan (Abschnitt 2.5 für mehrere Aufträge) | Kleine Teile füllen die Lücken der großen |
| Dicke | Nötige Ausgangsdicke `≥ Endstärke + Mindestzugabe insgesamt` (Vorgabe 2 mm), sobald gehobelt werden muss (Zwischenstärke, Toleranz enger als die der Platte). Passt die Lagerplatte in Nenndicke zur Toleranz, wird nicht gehobelt. Vorgeschlagen wird die dünnste passende Dicke, zuerst mit Bestand | Preisbasis bleibt die Ausgangsdicke (bestätigt, Konzept Platten) |
| Formate | Kandidaten: Reststücke, jedes Lagerformat des Plattenartikels, jede zulässige Pressplatte. Eine Pressplatte ist nur zulässig, wenn Presse und Form die **Rohdicke** `= Nenndicke + Aufmaß` können ([Pressen](pressen.md), Abschnitt 5). Ausgeschlossene Formate stehen im Vergleich mit Grund | Dicke Platten gehen nur auf bestimmte Pressen (Inhaber) |
| Reste zuerst | **Gebaut in KA31:** Ein eigenes Reststück (Format mit begrenzter Anzahl, keine Pressplatte), das den Bedarf allein deckt, wird vor jeder neuen Platte empfohlen; die neue Platte bleibt im Vergleich. **Später mit `lager`**, Reihenfolge der Ausgangsstücke: passende Reststücke (kleinstes zuerst), dann angebrochene, dann ganze Platten. Ein Rest wird nur genommen, wenn er danach nicht in mehrere nicht verwertbare Stücke zerfällt | Der Bestand an Resten sinkt, statt zu wachsen |
| Regenerat | Nur Platten und Reste, deren Charge für jeden Kunden auf der Platte zulässig ist (F11) | Die Sperre gilt auch beim Zuschnitt |

### 2.2 Schnittfuge

- **Staffel nach Dicke** in den Zuschnittvorgaben (`OMB2`): bis 100 mm 5 mm, darüber 7 mm. Sie gilt für den ganzen Betrieb und auch, solange
  keine Säge angelegt ist; die Grenzen der Anlage stehen an der Säge.
- Maßgeblich ist die **Dicke beim Sägen**: bei „Sägen → Hobeln“ die Ausgangs- bzw. Rohdicke, bei „Hobeln → Sägen“ die Endstärke.
- Einstellung **„Verschnittplan immer mit fester Fuge rechnen“** mit Wert (z. B. 7 mm). Ist sie an, gilt sie statt der Staffel.
- Die verwendete Fuge steht in jedem Plan, im Vergleich und auf dem Ausdruck. Sie ist **je Plan übersteuerbar** (Herkunft sichtbar:
  Staffel, feste Fuge, von Hand).
- Der Plan rechnet still auch mit der jeweils anderen Fuge der Staffel und **meldet, wenn sich Stück je Platte oder Plattenzahl
  ändern**: „Mit 7 mm statt 5 mm: 36 statt 50 Stück je Platte“ (Beispiel 11). Bei 505 × 305 ändert sich nichts (Beispiel 1).
- **Angebot und Säge laufen nicht auseinander (Empfehlung):** Es gibt eine Regel und eine Quelle. Angebot, Kalkulation und Sägeplan
  rechnen mit derselben wirksamen Fuge; das Angebot speichert die verwendete Fuge als Stand von damals (B7). Weicht der Sägeplan später
  ab (anderes Blatt, andere Reihenfolge Hobeln/Sägen), zeigt die AV den Unterschied in Stück und Platten; der angebotene Preis bleibt,
  die Abweichung steht in der Nachkalkulation. Solange offen ist, mit welchem Blatt gesägt wird, ist die **größere Fuge als feste Fuge**
  die sichere Wahl: Der Plan bleibt mit jedem Blatt ausführbar, ein schmaleres Blatt lässt nur mehr Rest.

### 2.3 Ausführbar an der Säge

Die Grenzen der Anlage sind pflegbare Angaben am Arbeitsplatz Säge. Welche Säge es wird, ist offen; jede Angabe darf fehlen
und wird dann nicht geprüft, das steht als Hinweis am Plan („Grenzen der Säge nicht gepflegt“). Ausnahme ist der Klemmrand: Er gilt immer.

| Angabe an der Säge | Wirkung im Plan |
|---|---|
| größte Schnittlänge, Auflage L × B | Platte muss aufliegen; ist sie länger als die größte Schnittlänge, sind die ersten Schnitte Querschnitte |
| größte Schnitthöhe | begrenzt Dicke und Pakethöhe |
| kleinster Streifen, kleinstes Teil | schmalere Streifen und Teile werden nicht geplant; ein zu schmaler Reststreifen wird einem Nachbarschnitt zugeschlagen |
| Anschlagbereich (kleinstes und größtes Anschlagmaß) | Schnittmaße außerhalb sind unzulässig |
| Klemmrand | Das Stück im Spanner ist bei jedem Schnitt mindestens so breit; es darf ein gutes Teil sein (unten) |
| Schnittstufen (Längsschnitt, Querschnitt, Nachschnitt) = Zahl der Drehungen | begrenzt die Tiefe des Schnittbaums; Vorgabe ist eine Zahl, z. B. 2 oder 3 |
| Paketschnitt: größte Pakethöhe | gleiche Pläne werden zu Paketen aus `abrunden(Pakethöhe ÷ Dicke)` Platten gestapelt; zählt als ein Schnitt |
| Handhabungsgewicht | Platten, Streifen und Teile darüber bekommen den Hinweis „Hebehilfe“; über der Grenze der Anlage ist das Format unzulässig |
| Fugenstaffel | Abschnitt 2.2 |

**Klemmrand (Platz für den Spanner).** Bei jedem Schnitt hält der Spanner das Ende des Stücks, das vom Blatt am weitesten weg ist. Was dort nach
dem Schnitt übrig bleibt, muss mindestens so breit sein wie der Klemmrand.

- Das gehaltene Stück darf ein **Zuschnitt, eine Lagerplatte oder ein Rest** sein (bestätigt). Müsste der Klemmrand leer bleiben, gingen aus 12.250 mm
  nie 4 × 3050 (12.215 mm, 35 frei); das ist gängige Praxis.
- Er gilt für **jeden Plan und jeden Schnitt**: Besäumen, jede Schnittstufe, nach jedem Drehen, auch bei Lagerplatten und Reststücken. Das zweite Ende
  wird nach dem Wenden besäumt.
- Ein schmaler Rest am Ende wird **zuerst** abgetrennt; dann hält der Spanner die guten Teile.
- **Wert:** von der Säge (`CR02`), sonst die Vorgabe aus `OMB2` (Auslieferung 150 mm) mit Hinweis. Im Plan lässt er sich bewusst ändern; Vorgabe und
  Abweichung stehen dann auf Plan und Druck. Ein stilles Abschalten gibt es nicht.
- **Folge:** Nur Teile, die in Schnittrichtung schmaler sind als der Klemmrand, können weniger werden. Beispiel: Streifen 1000 mm, Teile 100 mm, Fuge 5:
  ohne Spanner 9 Stück (60 mm frei), mit 120 mm nur 8, im Spanner bleiben 160 mm. KA31 nennt bei nur einem Maß beide Zahlen.
- 505 × 305 und 200 × 200 bleiben mit 120 und 150 mm gleich (12, 22 und 50 Stück): Jedes Teil ist breiter als der Klemmrand.
- Die Zeichnung deutet den Platz für den Spanner an. An welcher Seite er hält, steht je Schnitt in der Schnittfolge und nur dort: Verschiedene Stücke
  derselben Stufe können verschieden liegen. „Drehen“ und „wenden“ beziehen sich auf die letzte Lage dieses Stücks, nicht auf die Zeile darüber.

Die Regel steht im Code an einer Stelle (`Suchrahmen`, `Material/Domain/Verschnitt/Schnittbaum.cs`).

**Grundregel:** Kein Schnitt des fertigen Plans (Teilen, Besäumen, Zuschnitt) ist länger als der längste Schnitt der Säge, keiner misst über den
Anschlag hinaus, und jeder hält das Klemmmaß ein. Geprüft wird das an einer Stelle (`Saegeprobe`) an der **fertigen Schnittfolge**, nicht an den
Eingaben: Sie wird an einer gedachten Platte nachgesägt, mit dem Rand, den die Stücke in diesem Augenblick noch haben.

**Ein nicht sägbarer Plan erscheint nie als gültig.** Der Rechenkern erzeugt nur Schnittbäume innerhalb der Grenzen; besteht die fertige Folge die
Probe trotzdem nicht, bleibt der Platz für Lagerplatten frei, und hilft das nicht, steht statt des Plans der Grund da. Gibt es keinen,
steht im Vergleich der Grund („Platte 6140 mm länger als die Auflage 4200 mm“). Übersteuert jemand eine Grenze von Hand, wird der Plan
neu geprüft. „Hobeln → Sägen“ ist nur wählbar, wenn die Platte durch den Hobel passt (Arbeitsbreite, Dickenbereich).

### 2.4 Bewertung

Ein Rest ist **verwertbar**, wenn er das Mindestmaß erreicht (Vorgabe: kürzere Kante ≥ a und längere Kante ≥ b, je Mandant, später je
Dickenbereich). Verwertbarer Rest geht mit seinen Maßen ins Lager, alles andere ist **Abfall** und geht als Mahlgut in das Regenerat.
Ein Rest in einem Lagerformat wird als **Lagerplatte** ausgewiesen, nicht als Reststück.

Kennzahlen je Plan: Ausbeute (Teilefläche ÷ Einsatzfläche), verwertbarer Rest, Abfall (Fläche und kg), Schnitte und Schnittlänge,
Anschlagwechsel, Schnittstufen, angefangene Platten, größter Rest als ein Rechteck.

Empfohlen wird nach **fester Rangfolge** statt gewichteter Summe, weil sie sich in einem Satz erklären lässt und immer dasselbe ergibt:

1. Bedarf vollständig gedeckt und an der Säge ausführbar,
2. kleinster Abfallanteil (auf ganze Prozent der Einsatzfläche gerundet, damit Kleinstunterschiede nicht entscheiden),
3. wenigste angefangene Platten,
4. wenigste Schnittstufen (einmal weniger drehen), dann wenigste Schnitte,
5. größter zusammenhängender Rest,
6. feste Reihenfolge der Kandidaten (Rest vor Lagerplatte vor Pressplatte, kleineres Format zuerst, „gerade“ vor „gedreht“).

Die Ausbeute allein entscheidet nicht: In Beispiel 1 haben zwei Aufteilungen dieselbe Stückzahl, eine lässt einen brauchbaren Rest, die
andere nur Abfall. Der Benutzer kann jede gezeigte Variante mit einem Klick wählen; die Wahl wird gespeichert.

### 2.5 Mehrere Aufträge und Kunden auf einer Platte

Gerade bei Kleinmengen später wichtig. Das Datenmodell trägt es von Anfang an: **Jedes Teil im Plan kennt seine Herkunft** (Belegart,
Nummer, Position, Kunde, Termin); der Rechner `KA31` setzt sie auf „ohne Beleg“.

| Frage | Regel (Empfehlung) |
|---|---|
| Was darf zusammen? | Gleiche Sorte, Farbe, Regenerat-Einordnung, Oberfläche, Ausgangsdicke. Die Platte muss die **strengste** Anforderung aller Teile erfüllen: Chargenpflicht und Zeugnis (alle Teile erben Charge und Zeugnis der Platte), „kein Regenerat“ eines Kunden gilt für die ganze Platte |
| Termine | Gesammelt wird nur innerhalb eines Zeitfensters (Vorgabe in Tagen); der früheste Termin bestimmt den Sägetermin. Kein Auftrag wartet auf eine Sammelplatte über sein Fenster hinaus |
| Kosten | Material je Auftrag = Masse seiner Teile; der Abfall der Platte wird nach Teilefläche verteilt; verwertbarer Rest geht ins Lager und belastet keinen Auftrag |
| Storno eines Teils | Vor Freigabe: neu planen. Nach Freigabe, vor dem Sägen: neue Planversion, die alte bleibt lesbar. Schon gesägt: das Teil wird Lagerware (Reststück mit Maß) |
| Vertraulichkeit | Belege eines Kunden zeigen nie den Plan. Der Sägeausdruck nennt Auftrag und Position; der Kundenname steht nur auf dem Aufkleber des eigenen Teils |
| Preis im Angebot | **Hängt nie von einer erhofften Sammelplatte ab.** Beim Angebot ist unbekannt, ob zum Sägetermin passende Teile anderer Aufträge da sind; das Angebot bindet. Der Vorteil der Sammelplatte zeigt sich in der Nachkalkulation, nicht im Angebotspreis |

### 2.6 Verfahren, Laufzeit, Ehrlichkeit

- **Ein Maß auf einem Rechteck:** vollständige Suche über alle Schnittbäume an den sinnvollen Schnittstellen (Summen aus Teillänge,
  Teilbreite und Fuge). Das ist klein (wenige hundert Zustände) und liefert die **nachweislich größte Stückzahl** bei durchgehenden
  Schnitten, einschließlich gemischter Ausrichtung und innerhalb der Schnittstufen.
- **Mehrere Maße oder begrenzte Mengen:** Blockverfahren. Teile absteigend nach Fläche; in ein Rechteck wird je Maß und Ausrichtung
  ein Block aus Reihen und Spalten gesetzt, die beiden Reststreifen werden in beiden Schnittrichtungen weiter aufgeteilt. Gesucht wird
  mit begrenzter Breite und Tiefe.
- **Letzte Platte:** so belegt, dass der Rest ein möglichst großes einzelnes Rechteck bleibt.
- **Reproduzierbar:** kein Zufall; Eingaben werden vor dem Rechnen sortiert (die Reihenfolge der Positionen ändert das Ergebnis nicht);
  begrenzt wird die **Zahl der Rechenschritte**, nicht die Uhrzeit, damit jeder Rechner dasselbe liefert. Gerechnet wird in ganzen
  Zehntelmillimetern ohne Gleitkomma (F8).
- **Qualität ausgewiesen:** Zu jedem Ergebnis steht eine **untere Schranke** für die Plattenzahl: bei einem Maß `aufrunden(Menge ÷
  größte Stückzahl je Platte)`, sonst `aufrunden(Σ (l + f)(b + f) ÷ (L + f)(B + f))`. Anzeige: „3 Platten, weniger geht nicht“ oder
  „3 Platten, rechnerisch mindestens 2; eine bessere Aufteilung ist nicht ausgeschlossen“. Ebenso für die Stückzahl je Platte: gefunden
  gegen Flächenschranke. Wurde die Schrittgrenze erreicht, steht das dabei. Wie weit gesucht wird, legt bei einem Maß die Rechnung ohne
  Klemmrand fest; mit Klemmrand wird genauso weit gesucht. Mehr Klemmrand ergibt deshalb nie mehr Teile je Platte.
- **Eigene Umsetzung statt Bibliothek (Empfehlung):** Der Rechenkern ist reine Fachlogik ohne Abhängigkeit (wenige hundert Zeilen),
  vollständig mit Handwerten und Eigenschaftstests prüfbar (Q5) und erklärt sein Ergebnis selbst. Fertige Bausteine wären entweder
  allgemeine Optimierer (groß, eigene Lizenzbedingungen, Ergebnis je Version und Laufzeit verschieden; Sägegrenzen, Schnittfolge und
  Restbewertung müssten trotzdem selbst gebaut werden) oder freie Packverfahren ohne durchgehende Schnitte. Ein Dienst im Netz scheidet
  aus (T15). Reicht die Güte bei stark gemischten Plänen später nicht, passt hinter denselben Vertrag ein stärkeres Verfahren.

### 2.7 Pressplatte mit Lagerplatten auffüllen

Reichen die Zuschnitte nicht, um die Pressplatte zu füllen, werden Lagerplatten mitgeschnitten.

- **Nur bei Pressplatten**, dort vorbelegt an; bei Lagerplatten und Reststücken als Ausgang nicht angeboten.
- **Zuschnitte gehen vor:** Zuerst wird die kleinste gefundene Zahl Pressplatten für die Zuschnitte geplant. Dann wird je Platte der freie Platz gefüllt;
  dabei dürfen die Zuschnitte auf der Platte umziehen, aber keiner fällt weg und **keine Pressplatte kommt dazu**.
- **Ziel** ist die größte Fläche an Lagerplatten, dann der größere verwertbare Rest. Das Ergebnis ist gut, aber nicht bewiesen bestmöglich.
- **Welche Formate:** Artikel mit gleichem Werkstoff, gleicher Sorte, Farbe, Einordnung (Neuware/Regenerat) und fertiger Dicke. Wird gehobelt, zählen
  gehobelte Platten in Endstärke, sonst pressblanke. Ist Sorte, Farbe oder Einordnung nicht eindeutig, wird nicht geraten, sondern gefragt.
- Je Format abwählbar und in der Höchstzahl begrenzbar; höchstens 20 Formate.
- Die Empfehlung unter den Wegen zählt Lagerplatten **nicht** mit: Sonst gewönne immer die größte Pressplatte.
- Lagerplatten sind **kein Verschnitt**. Zeichnung (Punktmuster, kräftiger Rand, „Lager …“), Liste „Fürs Lager mitgefertigt“ und Flächentabelle trennen
  Zuschnitte, Lagerplatten, Rest, Abfall und Besäumrand.

**Besäumrand und Pressformat** (Fuge 5, gerade Reihen; die Beispielformen sind 12250, 6140 und 4140 × 2080):

| Pressformat | Rand je Seite | 2050 × 1020 | 3050 × 1250 | Rechnung |
|---|---|---|---|---|
| 12250 × 2080 | 15 | 10 | 4 | 4 × 3050 + 3 × 5 = 12.215 ≤ 12.220 |
| 6140 × 2080 | 15 | 4 | 2 | 2 × 3050 + 5 = 6.105 ≤ 6.110; 2 × 1020 + 5 = 2.045 ≤ 2.050 |
| 4140 × 2080 | 15 | 4 | 1 | 2 × 2050 + 5 = 4.105 ≤ 4.110 |
| 6100 × 2080 | 15 | 4 | 1 | 6.105 > 6.070 |
| 4100 × 2080 | 15 | 2 | 1 | 4.105 > 4.070 |

In allen drei Formen sind 35 mm frei: Höchstens **17,5 mm** Rand je Seite gehen, bei 18 mm fällt eine Platte je Reihe weg. KA31 sagt, wenn ein bis zu 5 mm
schmalerer Rand mehr Lagerplatten ergäbe. Mit Drehen gehen bei 15 mm noch mehr, weil 2050 genau in 2080 − 30 passt (12250: 11, 6140: 5); der Plan warnt
dann „Passt nur ganz genau“.

## 3 Preis und Kalkulation ohne doppelten Verschnitt

Zuschnittpreis = Gewicht des Zuschnitts in Ausgangsdicke × Kilopreis. Es gilt:

1. **Der Kilopreis enthält den Verschnitt** (entschieden). Ein Schalter an der Preisliste entfällt.
2. Der Plan ändert den Kundenpreis nicht. Er liefert den Hinweis an den Vertrieb und intern die Gegenüberstellung „berechnetes Gewicht
   gegen Materialeinsatz laut Plan“.
3. Wo eine Preisrechnung eine Fuge braucht, nimmt sie 7 mm: Das Ergebnis stimmt dann mit jedem Blatt.
4. **Wer den Rest trägt:** Verwertbarer Rest und Lagerplatten aus dem Rest gehen zum Materialwert ins Lager (Haus). Abfall geht als
   Mahlgut in das Regenerat und wird im Preis nicht gutgeschrieben (bestehende Annahme). Ausnahme auf Entscheidung des Vertriebs:
   **„ganze Platte berechnen“** an der Position, wenn der Rest nicht verkäuflich ist (Sonderfarbe, Pressung nur für diesen Auftrag);
   dann ist das Gewicht der Platte Preisbasis, mit Grund und sichtbar im Rechenweg.
5. **Kalkulation von Fertigteilen:** Die Materialposition kennt „Verschnitt %“ von Hand. „Aus Plan“ ersetzt diesen Wert (Herkunft
   sichtbar: von Hand oder Plan), addiert sich nie dazu. Einsatz je Los = Zuschnitte + Abfallanteil; der verwertbare Rest zählt nicht
   zum Einsatz.
   **Mit Lagerplatten (gebaut):** Der Abfall einer Pressplatte wird nach Fläche zwischen Zuschnitten und Lagerplatten geteilt:
   `Verschnitt % = Abfall ÷ (Zuschnitte + Lagerplatten)`. So trägt jede ihren Teil, und das Auffüllen macht das Teil nie teurer. Beispiel: 6140 × 2080,
   15 mm Rand, ein Teil 3050 × 1250 und eine Lagerplatte 3050 × 1250: Einsatz 12.771.200 mm²; Rand 245.700 + Fugen 51.000 = Abfall 296.700; davon die Hälfte
   148.350 ÷ 3.812.500 = **3,89 %** (ungeteilt 7,78 %). „Ins Angebot“ übernimmt nur die Zuschnitte. Bereits übernommene Werte bleiben stehen.
6. **Hinweis im Angebot**, nur am Bildschirm, nur mit dem Recht, den Verkaufspreis zu sehen, **nie auf dem Kundenbeleg**:
   - „Platte 2050 × 1020 fasst 12 Stück. Bei 10 Stück sind 2 Plätze frei.“
   - „Ab 13 Stück wird eine zweite Platte angefangen; Rest dann 1.740 × 1.020 mm.“
   - „20 Stück gehen auf eine Platte 3050 × 1250 (fasst 22).“
   - „Aus Pressplatte 6140 × 2080: 76 Stück je Platte“ mit der Schwelle aus [Pressen](pressen.md), Abschnitt 7.
   Die Menge ändert nur der Benutzer. Der Hinweis steht neben dem vorhandenen Mengenhinweis aus `preise` und nutzt dieselbe Marke.

## 4 Daten, Module, Verträge, Rechte, Ansichten

### 4.1 Eine Quelle je Angabe

| Angabe | Führt | Pflege | Stand |
|---|---|---|---|
| Lagerformat L × B, Nenndicke, Oberfläche, Sorte, Farbe, Regenerat-Einordnung | `material`, Plattenartikel | `MM01`/`MM02` | vorhanden |
| Fugenstaffel, feste Fuge, Mindestrest, Hobelzugabe insgesamt, Aufmaß je Seite und Abstand bei Fertigteilen, Besäumrand Lagerplatte und Pressplatte, Klemmrand, Drehen als Vorgabe; später Zeitfenster für Sammelplatten | `material`, **Zuschnittvorgaben** je Mandant | `OMB2` | V1 |
| Grenzen aus Abschnitt 2.3 | `ressourcen`, Arbeitsplatz Säge | `CR02` | V1: Schnittlänge, Schnitthöhe, Anschlagmaß, kleinstes Teil, Schnittstufen, Plattengewicht, Klemmrand |
| Größter Span je Durchgang; später Arbeitsbreite, Mindestlänge, Dickenbereich | `ressourcen`, Arbeitsplatz Hobel | `CR02` | V1: Span je Durchgang |
| Pressformat, Besäumrand, zulässige Rohdicke | `ressourcen`, Pressform und Presse | [Pressen](pressen.md) | vorhanden |
| Reststück mit Maßen; Bestand und Reservierung | `material` (Charge); `lager` | Rückmeldung | Charge vorhanden, `lager` geplant |
| Ergebnis des Plans an der Position (Weg, Format, Fuge, Stück je Platte, Kennzahlen) als Stand von damals (B7) | `angebot` bzw. `auftrag`, Zuschnittangaben | – | Lücke |
| Freigegebener Schnittplan: Platten, Teile mit Herkunft, Schnittfolge, Rückmeldung | `fertigung` (Sägeauftrag) | AV | geplantes Modul |

### 4.2 Module und Verträge

| Modul | Aufgabe | Vertrag |
|---|---|---|
| `material` (Schicht 2) | **Rechenkern** als reine Fachlogik: Teile mit Herkunft, Ausgangsstücke, Fuge, Ränder, Mindestrest und Sägegrenzen hinein; Platten mit Schnittbaum, Schnittfolge, Reste, Kennzahlen und Schranke heraus. Kennt weder Säge noch Presse als Stammsatz. Dazu Zuschnittvorgaben und Lagerformate | neu `IVerschnittrechner`, `IZuschnittvorgaben`; `IArtikelAuskunft` liefert die Lagerformate zu Sorte, Farbe, Dicke |
| `ressourcen` (Schicht 2) | Sägedaten, Hobeldaten, Pressformate | `IArbeitsplatzAuskunft` und `IBetriebsmittelAuskunft` ergänzt |
| `kalkulation` (Schicht 3) | **Zuschnittplanung**: sammelt Vorgaben, Formate und Maschinengrenzen, ruft den Rechenkern je Weg, vergleicht, liefert die Mengenhinweise. Dieselbe Regel wie „Plattenaufteilung“ der Detailkalkulation Sägen (dort als Auskunft vorgesehen, nicht kopiert) | neu `IZuschnittplanung` |
| `preise` | nichts: der Kilopreis enthält den Verschnitt | – |
| `angebot`, `auftrag` | Hinweis an der Zeile, Vergleich, Ergebnis als Stand von damals; geben vorhandene Reste mit, sobald `lager` da ist | nutzen `IZuschnittplanung` optional (T4); ohne sie bleibt alles wie heute |
| `lager` | Reste und Platten mit Maßen, Reservierung für den Plan | `IBestandAuskunft`, `ILagerbuchung` |
| `fertigung`, Baustein `halbzeug`, `terminal` | Sägeauftrag mit Plan, Rückmeldemaske, Rest anlegen, Mahlgut buchen | `IRueckmeldemaske`, `IChargen` |
| `druck` | Schnittplan als internes Blatt, später Aufkleber (Abschnitt 4.5) | `IBelegdruck` |

Die Planung liegt in `kalkulation`, weil sie `material` und `ressourcen` zusammenführt und diese beiden Module der Schicht 2 einander
nicht kennen; `angebot` und `auftrag` dürfen `kalkulation` nutzen. `VK33` (Preisauskunft, `preise`) zeigt den Plan nicht selbst, sondern
springt in den Rechner.

### 4.3 Rechte und T-Codes (Vorschlag)

| T-Code | Seite | Recht |
|---|---|---|
| `KA31` | Verschnittplan rechnen: Sorte oder Artikel, Dicke, Zeilen mit L × B × Menge; Ergebnis mit Vergleich, Skizze, Druck. Speichert nichts | `kalkulation.verschnitt.rechnen` (Administrator, Kalkulator, AV, Vertrieb) |
| `OMB2` | Zuschnittvorgaben | `material.zuschnittvorgabe.aendern` (Administrator, AV) |
| `CR02` | Säge- und Hobeldaten am Arbeitsplatz | vorhandenes Recht der Arbeitsplatzpflege |
| später | Arbeitsvorrat Zuschnitte, Plan freigeben, Rückmeldung Säge | Rechte von `fertigung` |

Der Plan enthält keine Preise und keine Sätze; er darf deshalb an die Säge. Der Hinweis im Angebot enthält Mengen, keine Kosten.

### 4.4 Ansicht, Druck, Rückmeldung

Vergleich der Wege, eine Zeile je Weg, der empfohlene markiert, die Fuge im Kopf:

| Weg | Platten | Stück je Platte | Ausbeute | Rest verwertbar | Abfall | Schnitte | Bemerkung |
|---|---|---|---|---|---|---|---|
| Rest 1.120 × 1.020 | 1 | 6 | … | … | … | … | deckt 6 von 30 |
| Lagerplatte 2050 × 1020 | 3 | 12 | … | … | … | … | weniger geht nicht |
| Lagerplatte 3050 × 1250 | 2 | 22 | … | … | … | … | |
| Pressplatte 6140 × 2080 | 1 | 76 | … | … | … | … | Pressen auf Auftrag; Rest als Lagerplatten |
| Pressplatte 12 × 2 m | – | – | – | – | – | – | ausgeschlossen: Rohdicke über dem Bereich der Presse |

Skizze: maßstäbliche Zeichnung je Platte (SVG, Design-Tokens, hell und dunkel), Teile mit Positionsnummer und Maß, Reste schraffiert mit
Maß und „Lager“ oder „Mahlgut“, Schnitte nummeriert. Dazu eine Texttabelle mit denselben Angaben (B10). Beispiel 1, gedreht, als Schema:

```
0      305    615    925   1235   1545   1855    2050
+------+------+------+------+------+------+-----------+
|  1   |  1   |  1   |  1   |  1   |  1   | Rest      |  505
+------+------+------+------+------+------+ 190×1020  |
|  1   |  1   |  1   |  1   |  1   |  1   | Lager     |  505
+------+------+------+------+------+------+-----------+
Schnitt 1–6: quer, Anschlag 305 (sechsmal); der Rest 190 × 1020 bleibt übrig
Schnitt 7–18: je Streifen längs, Anschlag 505 (zweimal je Streifen)
```

**Druck für die Säge** (A4 quer, je Plan ein Blatt, gleiche Pläne mit Anzahl und Paketbildung): Kopf mit Plannummer, Material in
Klartext, Dicke, Fuge, Platte oder Rest mit Charge und Lagerplatz; Skizze; **Schnittfolge in der Reihenfolge des Sägens**; Stückliste je
Auftrag und Position; Reste mit Maß und Ziel; Code für die Rückmeldung.

**Schnittfolge** aus dem Schnittbaum: zuerst Besäumen, dann je Schnittstufe alle Schnitte einer Richtung (eine Drehung je Stufe), darin
der Schnitt zuerst, der den großen Rest abtrennt (er verlässt die Säge früh und unbeschädigt). Schnitte mit gleichem Anschlagmaß stehen
hintereinander; gezählt werden die Anschlagwechsel.

- **Eine Regel für das Anschlagmaß:** Es misst immer das Stück, das abfällt; die Fuge fällt zusätzlich weg. Das gilt auch beim Besäumen (10 + 5 = 15).
  Daneben steht, was im Spanner bleibt. Der Satz mit den Zahlen des Plans steht über jeder Schnittfolge.
- Jede Zeile nennt das aufgelegte Stück mit Länge × Breite in der Lage der Zeichnung. Zwischenstücke heißen „Streifen 1, 2 …“ und stehen als S1, S2 … in
  der Zeichnung.
- Teile, in die ihre Nummer auch gedreht nicht lesbar passt, stehen mit Streifen und Anzahl unter der Zeichnung.
- Ein Rest, der nicht besäumt wird, steht mit echtem Maß, „nicht besäumt“ und dem nutzbaren Maß da.
- **Alle Warnungen und Hinweise des Plans stehen auch auf dem Blatt** („Bitte beachten“): Wer sägt, hat nur das Blatt.

**Rückmelden:** je Platte „wie geplant“ (ein Tipp) oder Abweichung: gute Stück, Ausschuss mit Grund, tatsächliches Restmaß. Das System
legt je verwertbarem Rest eine Charge „Reststück“ mit Maßen als Kind der Plattencharge an, bucht den Abfall als Mahlgut mit berechneter
Masse und meldet die Zuschnitte an ihre Auftragspositionen. Eigenschaft: Masse der Zuschnitte + Reste + Abfall = Masse der Platte.

### 4.5 Aufkleber (späteres Paket)

Kommt spätestens mit Fertigung und Logistik; hier nur eingeplant, damit der Plan die Daten dafür schon trägt.

- **Inhalt:** Auftrag und Position, Kunde, Artikel bzw. Zuschnitt in Klartext, Maß L × B × Dicke, Werkstoff, Sorte, Farbe, Neuware oder
  Regenerat, Charge, „Teil x von y“, Code zum Scannen. Reststück: Charge, Maße, Material, Lagerplatz. Lagerplatte: Artikel, Charge.
- **Druck in Schnittreihenfolge**, damit an der Säge der nächste Aufkleber zum nächsten Teil passt; je Platte ein Bogen oder ein
  Streifen vom Rollendrucker.
- **Module:** `druck` führt Vorlage und Ausgabe (Aufkleber ist eine Belegart ohne Kundenbezug); `fertigung` löst für Zuschnitte aus
  (Freigabe des Plans oder Rückmeldung); `lager` für Platten und Reste (Zugang, Umlagerung); `versand` für Packstücke. Der Code löst
  über den Objektbezug des Kerns auf das Objekt auf.
- **Verhältnis zur Laufkarte:** Die Laufkarte gehört zum Fertigungsauftrag und begleitet das Los; der Aufkleber kennzeichnet das
  einzelne Teil oder die einzelne Charge. Das im Kern-Datenmodell genannte Etikett am Reststück ist derselbe Aufkleber.

## 5 Pakete

| Paket | Inhalt | Braucht | Aufwand grob |
|---|---|---|---|
| **V1 Rechenkern und Rechner** | `IVerschnittrechner` mit allen Sollwerten aus Abschnitt 6 und Herkunft je Teil, Zuschnittvorgaben `OMB2`, Grenzen an der Säge, Rechner `KA31` für beide Nutzungen mit Vergleich der Lagerformate, Skizze, Schnittfolge und Druck. Pressplatten und Reste als Format von Hand | nichts Neues | 6 bis 7 Tage |
| **V2 Angebot und Kalkulation** | Hinweis an der Zuschnittzeile, Vergleich aus `VA21`, Ergebnis als Stand von damals, „ganze Platte berechnen“, „Verschnitt aus Plan“ und Rohmaß an der Materialposition (Übernahmeknöpfe) | V1 | 4 Tage |
| **V3 Auftrag und AV** | Sammelplan über Positionen, Aufträge und Kunden (Abschnitt 2.5), Wahl Hobeln/Sägen, freigegebener Plan mit Nummer, Version und Ausdruck | `auftrag` | 5 Tage |
| **V4 Lager und Säge** | Reste und Platten aus dem Bestand, Reservierung, Rückmeldung am Terminal, Rest als Charge, Mahlgut, Restpostenliste, Kostenaufteilung in der Nachkalkulation | `lager`, `fertigung` | 6 Tage |
| **V5 Aufkleber** | Abschnitt 4.5 | `fertigung`, `lager`; `versand` für Packstücke | 3 Tage |

V1 und V2 gehen sofort: Lagerformate kommen aus dem Artikelstamm, Reste lassen sich im Rechner von Hand als Ausgangsstück angeben.

## 6 Prüfbarkeit: von Hand gerechnete Sollwerte (Q5)

Teil **505 × 305 mm** (Fläche 154.025 mm²), wenn nichts anderes steht. Mindestrest als Beispielwert: kürzere Kante ≥ 150 mm und längere
≥ 500 mm. Rechenhilfe: Teil und Platte je um die Fuge vergrößern, bei 5 mm also 510 × 310 auf 2055 × 1025. Die größten Stückzahlen sind
zusätzlich durch eine unabhängige vollständige Suche über alle durchgehenden Schnitte bestätigt.

| Nr | Fall | Rechenweg | Soll |
|---|---|---|---|
| 1 | 2050 × 1020, Fuge 5, ohne Besäumen | gerade: 2055÷510 → 4, 1025÷310 → 3; gedreht: 2055÷310 → 6, 1025÷510 → 2; gemischt: 510a + 310b ≤ 2055 mit 3a + 2b Stück → höchstens 12; Flächenschranke 2.106.375 ÷ 158.100 → 13. Mit Fuge 7: 2057÷512 → 4, 1027÷312 → 3 | **12 Stück** in jeder Ausrichtung, auch mit 7 mm; Ausbeute 1.848.300 ÷ 2.091.000 = **88,39 %** (Überschlag des Inhabers bestätigt) |
| 1b | Bewertung zu 1 | gerade: Reste 10 × 1020 und 90 × 2040, beide unter Mindestrest → Abfall 242.700 mm² = 11,61 %. Gedreht: 6 × 305 + 6 × 5 = 1860 → Rest **190 × 1020** verwertbar (193.800 mm² = 9,27 %); Abfall nur Fugen: 6 × 5 × 1020 + 6 × 2 × 5 × 305 = 48.900 mm² = 2,34 %; 18 Schnitte, 2 Schnittstufen | **gedreht** wird empfohlen (Rang 2) |
| 2 | 3050 × 1250, Fuge 5, ohne Besäumen | gerade: 3055÷510 → 5, 1255÷310 → 4 = 20; gedreht: 9 × 2 = 18; **gemischt**: 5 Spalten gerade (2550) + 1 Spalte gedreht (310) = 2860 ≤ 3055 → 20 + 2; Flächenschranke 24 | **22 Stück**, 3.388.550 ÷ 3.812.500 = **88,88 %**, 2 Schnittstufen (nur gerade: 20 Stück, 80,80 %, wie überschlagen). Rest 190 × 1250 verwertbar, Abfall 186.450 mm² = 4,89 % |
| 3 | Pressplatte 6100 × 2080, Fuge 5, ohne Besäumen | gerade: 6105÷510 → 11, 2085÷310 → 6 = 66; gedreht: 19 × 4 = 76; **gemischt**: 18 Spalten gedreht (5580) + 1 Spalte gerade (510) = 6090 ≤ 6105 → 72 + 6; Flächenschranke 80 | **78 Stück**, 12.013.950 ÷ 12.688.000 = **94,69 %** (nur gedreht: 76 Stück, 92,26 %, wie überschlagen) |
| 4 | wie 3, Besäumen 20 mm je Seite → 6060 × 2040 | gedreht: 6065÷310 → 19, 2045÷510 → 4 (4 × 505 + 3 × 5 = 2035 ≤ 2040); gemischt: 5580 + 510 = 6090 > 6065, also 17 + 1 Spalten = 74 | **76 Stück** (bestätigt); 92,26 % der Rohplatte |
| 5 | 30 Stück, Wege im Vergleich | A: 3 × 2050 × 1020 (12 + 12 + 6; dritte Platte 3 Spalten gedreht = 930 mm, Rest 1120 × 1020): Einsatz 6.273.000, verwertbar 2 × 193.800 + 1.142.400 = 1.530.000, Abfall 122.250 = 1,95 %. B: 2 × 3050 × 1250 (22 + 8; zweite Platte 2 Spalten gerade = 1020 mm, Rest 2030 × 1250): Einsatz 7.625.000, verwertbar 237.500 + 2.537.500, Abfall 186.450 + 42.800 = 229.250 = 3,01 % | Schranke A 3 Platten, B 2 Platten, beide erreicht; empfohlen **A** (Abfall 2 % gegen 3 %), je eine angefangene Platte |
| 6 | Rest zuerst: 5 Stück, Rest 1120 × 1020 im Bestand | 1125÷310 → 3 Spalten × 2 = 6 ≥ 5 | **keine neue Platte**; neue Reste 190 × 1020 und 305 × 510. Das System legt reihenweise: 190 × 505 und 500 × 505, gleich viel in ganzen Prozent, aber der größere Einzelrest (Rang 5) |
| 7 | Mischung auf 2050 × 1020: 2 × 1000 × 600 und 6 × 400 × 300 | 2 × 1000 + 2 × 5 = 2010 ≤ 2050; Streifen daneben 1020 − 600 − 5 = 415 hoch: 400 × 300 gedreht, 2055÷305 → 6 | **eine Platte** (Schranke 1); Ausbeute 1.920.000 ÷ 2.091.000 = **91,82 %**; Reste 220 × 415 und 40 × 600 sind Abfall |
| 8 | Dicke Platte 120 mm → **Fuge 7**; Pressplatte 4100 × 2080, Besäumen 20 → 4060 × 2040; Format 6100 × 2080 mit größter Rohdicke 100 mm (Beispielwert) | 6100 × 2080 **scheidet aus** (Rohdicke über 100 mm). Gedreht: 4 × 505 + 3 × 7 = 2041 > 2040, also nur 3 Reihen. Plan: 2 Reihen gedreht je 13 (13 × 305 + 12 × 7 = 4049) = 26, Höhe 1024; darunter 3 Reihen gerade je 7 (3577 lang, 929 hoch) = 21; im Feld daneben 476 × 929 ein Stück gedreht; Flächenschranke 52 | **48 Stück** (4 Schnittstufen), 7.393.200 ÷ 8.528.000 = **86,69 %** der Rohplatte; mit höchstens 2 Schnittstufen **47**. Mit 5 mm Fuge wären es 52 |
| 9 | Hinweis im Angebot: 10 Stück auf 2050 × 1020 | 12 − 10 | „fasst 12, 2 Plätze frei“ |
| 10 | Masse zu 1, PE 1000, Dichte 0,93 g/cm³, 20 mm | Zuschnitt 50,5 × 30,5 × 2 cm = 3.080,5 cm³ → 2,864865 kg; Platte 205 × 102 × 2 = 41.820 cm³ → 38,8926 kg | 12 Stück = 34,37838 kg = 88,39 % der Platte |
| 11 | Teil 200 × 200 auf 2050 × 1020, ohne Besäumen, Fuge 5 gegen 7 | Fuge 5: 2055÷205 → 10, 1025÷205 → 5 (5 × 200 + 4 × 5 = 1020, geht genau auf). Fuge 7: 2057÷207 → 9, 1027÷207 → 4 | **50 Stück** (95,65 %) gegen **36 Stück** (68,87 %); Meldung „andere Fuge ändert die Stückzahl“. 100 Stück: 2 gegen 3 Platten |

**Eigenschaftstests:** Kein Teil überlappt oder ragt über den Rand; zwischen zwei Teilen liegt mindestens die Fuge; Fläche der Teile +
Reste + Abfall = Einsatzfläche; jeder Plan lässt sich als Folge durchgehender Schnitte innerhalb der Sägegrenzen ausführen; gleiche
Eingabe in anderer Reihenfolge ergibt denselben Plan; größere Fuge, größerer Rand oder weniger Schnittstufen ergeben nie mehr Stück;
„Drehen erlaubt“ ergibt nie weniger Stück; gefundene Stückzahl ≤ Flächenschranke; Plattenzahl ≥ untere Schranke; jedes Teil behält
seine Herkunft; ohne Fuge gibt es kein Ergebnis, sondern die Meldung am Feld.

## 7 Entschieden und offen

**Entschieden:** siehe Anfang des Dokuments. Dazu weiterhin: Pressplatte als gleichwertiger Weg; der Plan muss an der Säge ausführbar
sein; Teile mehrerer Kunden auf einer Platte und Aufkleber werden eingeplant.

**Offen, bis die Maschinen feststehen:**

1. Grenzen der Säge. Ohne gepflegte Säge plant das System mit höchstens drei Schnittstufen und sagt, dass die Grenzen fehlen.
2. Besäumen: Lagerplatten und Reststücke 0 mm; Pressplatten 15 mm je Seite (Annahme), je Pressform und je Plan änderbar.
3. Aufmaß je Seite für Fertigteile: keine Vorgabe ausgeliefert, der Rechner fragt danach.
4. Drehen ist erlaubt und je Zeile abschaltbar; dass keine Richtung zu beachten ist, bleibt eine Annahme.

## 8 Später: Lagerplatten aus der Pressplatte einlagern (nur Konzept)

Heute speichert KA31 nichts; die Liste „Fürs Lager mitgefertigt“ wird von Hand weitergegeben. Mit `auftrag`, `lager` und `fertigung` wird daraus:

1. **Plan freigeben (AV).** Der Plan bekommt Nummer und Version. Je Kundenposition entsteht ein Fertigungsauftrag mit Bezug auf den Auftrag, je Lagerartikel ein
   **Einlagerungsauftrag** (Fertigungsauftrag ohne Kunde, Ziel Lager). Alle hängen am selben Pressauftrag und an derselben Pressplatte.
2. **In Fertigung = erwarteter Zugang.** Der Einlagerungsauftrag meldet Artikel, Menge und Termin an `lager`. Bestand, Angebot und Disposition zeigen „Bestand 4, in Fertigung 6,
   erwartet 14.01.“. Er zählt **nie als verfügbarer Bestand** und lässt sich nicht als vorhanden reservieren; eine Zusage darauf nennt den Termin und bleibt vorläufig.
3. **Einbuchen.** Die Rückmeldung der Säge bucht je gutes Stück den Zugang mit Kind-Charge der Pressung (Maße, Zeugnis, Einordnung) und Lagerplatz. Um dieselbe Menge
   sinkt der erwartete Zugang.

| Fall | Regel |
|---|---|
| Teilmenge | Eingebucht wird, was gemeldet ist; der Rest bleibt erwartet, bis der Auftrag fertig gemeldet oder die Restmenge gestrichen wird |
| Ausschuss | mindert den erwarteten Zugang, wird Mahlgut und löst **keine** Nachfertigung aus; eine zusätzliche Pressplatte nur fürs Lager gibt es nicht |
| Ausschuss am Kundenteil | Die AV darf eine noch nicht gesägte Lagerplatte dafür opfern; die Planversion wechselt, der erwartete Zugang sinkt |
| Storno des Kundenauftrags | vor dem Pressen: neu planen, Einlagerungsaufträge des Plans fallen mit weg. Nach dem Pressen: Der frei gewordene Platz wird neu gefüllt |
| Storno einer Einlagerung | nur vor dem Sägen; der erwartete Zugang verschwindet, die Fläche wird Rest |
| Termin verschiebt sich | Der erwartete Zugang zieht mit; vorläufige Zusagen darauf werden gemeldet |

**Wunschbestand.** Je Lagerartikel führt `lager` Mindest- und Wunschbestand. Aufgefüllt wird zuerst, was am weitesten unter dem Wunschbestand liegt: `Bedarf = Wunschbestand −
Bestand − erwarteter Zugang`. Er wird zur Höchstzahl je Format in KA31 (`lagergrenzen`); ohne Wunschbestand gilt keine Grenze. Von Hand bleibt alles änderbar.

**Kosten.** Lagerplatten gehen mit Material nach Fläche (Abschnitt 3 Nr. 5) und ihrem Anteil an Press- und Sägezeit ins Lager; der Kundenauftrag trägt sie nicht.

**Verträge, die das braucht** (geprüft gegen [Architektur](../ARCHITEKTUR.md), Modulkatalog; bitte beim Bau von `lager` und `fertigung` vorsehen):

| Modul | Vertrag | Ergänzung |
|---|---|---|
| `lager` | `ILagerbuchung` | erwarteten Zugang anlegen, ändern, streichen (Quelle als Objektbezug, Artikel, Menge, Termin); Zugang mit Charge gegen ihn buchen |
| `lager` | `IBestandAuskunft` | erwartete Zugänge getrennt vom Bestand, dazu Wunschbestand je Artikel |
| `fertigung` | `IFertigungsauftragAuskunft` | Auftrag ohne Kundenbezug mit Ziel Lager; mehrere Aufträge an einem Plan |
| `fertigung` | `IRueckmeldung`, `ILosergaenzung` | eine Rückmeldung je Platte verteilt gute Stück und Ausschuss auf Kunden- und Einlagerungsaufträge |
| `material` | `IChargen` | Teilung der Pressung in Lagerplatte, Zuschnitt und Rest (im Modell vorgesehen) |
| `plantafel` | `ITerminAuskunft` | Termin des erwarteten Zugangs; `fertigung` gibt ihn an `lager` weiter |
| `kalkulation` | `IZuschnittplanung` | liest Bestand und Wunschbestand für die Höchstzahlen, optional (T4) |

`einkauf` hat denselben Bedarf (bestellte Ware ist auch ein erwarteter Zugang). Der Vertrag soll deshalb Quelle und Termin kennen, nicht nur Fertigungsaufträge.
Neues Ereignis: `ErwarteterZugangGeaendert` (`lager`), damit Angebot und Disposition nachziehen.
