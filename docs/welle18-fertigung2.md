# Welle 18: Material und Rückverfolgung (Modul `fertigung`, Paket 2)

Grundlage: `docs/konzepte/fertigung.md` (Abschnitt 14, Paket 2; dazu 4.1 bis 4.4, 6.5, 7, 9, 11 und 13), Vorkehrungen aus `docs/konzepte/qualitaet.md` 7.1. Stand davor: [Welle 17](welle17-fertigung.md).

## Umfang

| Teil | Was er tut |
|---|---|
| Material scannen (`CO11`) | Nach der Karte den Aufkleber am Material scannen: Die Charge ist zugeordnet, ohne Klick. Mehrere Chargen je Position gehen, z. B. die nächste Stange |
| Prüfungen beim Scan | richtiges Material und richtiger Index, Abmessung groß genug, Charge und ihre Herkunft nicht gesperrt, Regenerat erlaubt, gefordertes Zeugnis 3.1 oder 3.2 da, Karte gültig, kein Halt |
| Rest zurück (`CO11`) | Maß eintragen; das Reststück wird eine eigene Charge mit eigenem Aufkleber. Ohne gedruckten Aufkleber lässt sich der Arbeitsgang nicht fertig melden |
| Fertigungslos | entsteht mit der ersten Rückmeldung eines chargenpflichtigen Artikels, seine Eltern sind die eingesetzten Chargen, die Menge folgt den guten Teilen |
| Neuer Zeichnungsindex (`CO02`) | „Auf C umstellen“ oder „Bei B bleiben“. Nach dem Umstellen steht der Auftrag, bis die neue Karte gedruckt ist. Gesperrter Index: Halt |
| Gesperrte Charge | hält jeden laufenden Auftrag an, in dem sie oder ein Teil von ihr steckt; Freigabe oder Tausch löst den Halt |
| Drucke | Aufkleber 100 × 50 mm (Material und Reststück), Sperrkarte 100 × 150 mm (Auftrag und Charge), Charge auf der Auftragskarte |
| Rückverfolgung (`MB56`) | Karte „In der Fertigung“: in welchen Aufträgen eine Charge steckt, mit Los, Menge und (mit Recht) Kunde; rückwärts über die Eltern des Loses |
| Aufgaben | „Gesperrten Auftrag klären“, „Neuen Zeichnungsindex entscheiden“, „Rückverfolgung klären“ und „Material bekleben, bevor die Frist endet“, alle an die Arbeitsvorbereitung, alle abschaltbar |
| Befehlsfeld | Der Aufkleber, dort gescannt, öffnet die Charge |

## Klicks am Gerät (gemessen in `e2e/fertigung.spec.ts`)

| Ablauf | Scans | Klicks | Zahlen |
|---|---|---|---|
| Material zuordnen | 1 | 0 | 0 |
| Beginnen mit Material (Karte, Material, „Start“) | 2 | 1 | 0 |
| Fertig melden mit 4 Ausschuss und Rest zurück | 1 | 5 | 2 |

## Tabellen und Verträge

- `fertigung.materialeinsatz`: Einsatz, Rest und Storno, nur anfügend, eindeutiger Schlüssel vom Gerät. Einzige nachgetragene Spalte: Zeitpunkt des Aufkleberdrucks. Neue Spalten am Auftrag: Fertigungslos, neuer Index, Abgleich offen und sein Hindernis; an der Rückmeldung: Materialgrund.
- `material.charge.fuehrung`: Beleg, der die Charge führt. Menge, Maße und Eltern ändert dann nur er; sperren, Zeugnis und Bemerkung gehen weiter in `MSC2`.
- Neu in `material`: `IChargen` (Lage, Nummer, Rest prüfen, Stand abgleichen), Erweiterungspunkt `IChargenverwendung` (schützt eingesetzte Chargen vor Löschen und Ändern), Ereignisse `material.artikelindex.gesperrt`, `.nachgereicht`, `material.charge.gesperrt`, `.freigegeben`.
- Neu in `fertigung`: Ereignis `fertigung.material.zugeordnet` (für das spätere Lager), `Fertigungslos` in den Meldeereignissen gefüllt, `IIndexverwendung` nennt laufende Aufträge.
- Neu in `druck`: `IAufkleberdruck` für Aufkleber und Sperrkarte.
- Kern: `[NichtProtokolliert]` gilt auch für abhängige Zeilen.

## Entscheidungen

| Punkt | Entscheidung |
|---|---|
| Wer führt | `fertigung` führt die Zuordnung, `material` bekommt immer den ganzen Stand des Auftrags. Deshalb stimmen Los und Verfolgung auch nach Storno, Rest und Chargenwechsel. Scheitert der Abgleich, holt ihn ein Lauf im Hintergrund alle zwei Minuten nach. Was ihn hindert (z. B. eine schon vergebene Chargennummer), steht am Auftrag und als Aufgabe da, bis es behoben ist, auch nach dem Abschluss |
| Kein Lager | Es heißt „zugeordnet“, nicht „entnommen“. „Frei“ ist Gewicht der Charge minus Zugeordnetes, kein Bestand. Mehr als frei geht nur mit Grund |
| Menge beim Scan | der offene Bedarf, höchstens was frei ist, nur ganze Zuschnitte. Dieselbe Charge noch einmal gescannt bucht nie von selbst, auch nicht nach einer Teilmenge oder für eine zweite Position: Fehlt noch etwas, fragt das Gerät, wie viel dazukommt. Ist der Bedarf gedeckt, fragt es bei einer anderen Charge nach der Menge |
| Wann Material nötig ist | nur bei chargenpflichtigem Material, vor der ersten Stückmeldung; „Start“ und „Rüsten fertig“ gehen vorher. Aufträge, an denen vor dem Update schon Stück gemeldet waren, laufen ohne weiter. Sind nach den Meldungen alle Zuordnungen zurückgenommen, geht der Auftrag erst mit neuer Charge zu |
| Einführung ohne Aufkleber | `OCO1` „Melden ohne Charge, erlaubt bis“: höchstens 180 Tage voraus, im Änderungsprotokoll, leer ab Werk. Wer beim Update schon Fertigungsaufträge hat, bekommt 90 Tage; sonst ließe sich an laufenden Aufträgen nichts mehr melden. Die Frist steht in `OCO1` und `CO05`, 30 Tage vorher kommt eine Aufgabe. Bis dahin weist das Gerät nur hin. Ein so begonnener Auftrag läuft auch nach der Frist zu Ende; an ihm steht dauerhaft, dass die Herkunft nicht nachgewiesen ist |
| Zu wenig zugeordnet | Bringt eine Meldung mehr Stück, als Material zugeordnet ist (Material für 10 von 30), fragt das Gerät nach dem Grund; er steht an der Meldung, und am Auftrag steht, wofür Material fehlt. Der nächste Arbeitsgang fragt nicht noch einmal. Nach zurückgelegten Resten gelten 20 % Spielraum, denn wer sparsam sägt, legt mehr zurück als gerechnet |
| Teile ohne Chargenpflicht | bekommen kein Fertigungslos. Welche Charge in ihnen steckt, zeigt `MB56` trotzdem unter „In der Fertigung“ |
| Zeitpunkt des Loses | erste Rückmeldung, auch „Start“; die Menge ist die Gutmenge des letzten Arbeitsgangs. Lücken in den Chargennummern sind möglich und unschädlich |
| Rest | je Stück eine Charge und ein Aufkleber. Er mindert den Einsatz nur so weit, wie Stück und Ausschuss es zulassen |
| Aufkleber gedruckt | gilt mit dem Öffnen des PDF; nachdrucken geht immer |
| Zurücknehmen | am Gerät, solange nichts gemeldet ist; danach mit dem Recht „Rückmeldung korrigieren“, Grund und der Angabe, wie viele Teile schon daraus sind. Deren Material bleibt zugeordnet, nur der Rest wird frei: `MB56` zeigt nach einem Wechsel beide Chargen. Meldet inzwischen ein anderes Gerät weiter, gilt die Angabe nicht und das Gerät fragt neu. Ist die alte Charge gesperrt und stecken Teile daraus im Auftrag, bleibt er angehalten; er wird abgebrochen und der Rest neu angelegt. Einsatz erst nach seinem Rest, Rest nicht, wenn er schon weiterverwendet ist |
| Geänderte Menge | Bedarf und Los richten sich bei jeder Buchung nach der jetzigen Menge des Fertigungsauftrags, nie nach der Kundenmenge oder einem gemerkten Wert. Bricht das Programm einen Auftrag ab, weil die Menge gedeckt oder geliefert ist, bleibt sein Material zugeordnet, bis es jemand zurücknimmt; ein später neu entstehender Auftrag beginnt ohne Material |
| Nach Abbruch, nach Abschluss | Nach einem Abbruch sind Rest und Zurücknehmen noch möglich, nach dem Abschluss nicht |
| Karte und Charge | Die Karte bleibt bei der ersten Zuordnung gültig. Steht eine Charge darauf und ändert sie sich, gilt sie nicht mehr |
| Neuer Index | Bis zur Entscheidung läuft die Fertigung weiter. Fertig gemeldeten Aufträgen wird er nicht vorgelegt. Ist der alte gesperrt, gibt es kein „Bleiben“. Während ein Arbeitsgang läuft, lässt sich nicht umstellen. Sind schon Stück gemeldet, fragt das Programm, wie viele nach dem alten Index gefertigt sind. Bei 0 trägt das ganze Los den neuen, und die Bestätigung steht im Protokoll. Sonst bleibt der Auftrag beim alten Index und endet mit diesen Teilen, der Rest wird ein neuer Auftrag: Ein Fertigungslos trägt genau einen Index. Dasselbe gilt, wenn der Kunde Teil oder Index ändert |
| Halt aus einer Sperre | feste Sperre, nicht abschaltbar und nicht von Hand aufzuheben. Im Halt werden auch über Klärung und Korrektur keine Stück gut |
| Regenerat | geprüft wird die Vorgabe am Auftrag, beim Scan und bei jedem Abgleich. Kommt Regenerat erst später in ein Los, das schon weiterverwendet ist, stehen die Folgeaufträge, die nur Neuware nehmen; ebenso nach dem Umstellen auf ein anderes Teil. Die Meldung am Gerät nennt keinen Kunden |
| Wer hat gescannt | steht an der Buchung unter dem Recht „Melder sehen“, nicht im Änderungsprotokoll |
| Sperrkarte | schwarz gedruckt; das Rot kommt vom Etikettenmaterial. Kein Personenkürzel |
| Verlorene Antwort | „Noch einmal senden“ wie bei der Rückmeldung; derselbe Scan bucht einmal |

## Abweichungen und Lücken gegenüber dem Konzept

1. **„Zeichnung“ in `CO11`** steht jetzt im Kopf neben dem Index, weil mit „Rest zurück“ sonst sieben Tasten auf einmal da wären (Leitplanke B13: sechs).
2. **Fußzeile auf dem Zeichnungsausdruck** (4.3 Nr. 5) fehlt: Das Programm druckt keine Zeichnungen selbst. Empfehlung: mit dem Dokumentmodul.
3. **„Chargenrein“** als Forderung kommt mit Paket 3. Bis dahin sind mehrere Chargen je Auftrag erlaubt und sichtbar.
4. **Eigentümer einer Charge** (Beistellung) und **Lebensmittelkontakt** kennt `material` nicht (Abschnitt 15 Nr. 9). Ob eine beigestellte Charge dem richtigen Kunden gehört, wird deshalb nicht geprüft; die Karte zeigt die Beistellung.
5. **Material ohne Artikel** wird nach Werkstoff und Abmessung geprüft, nicht nach Artikel.
6. **Folgecharge von Hand** (`MSC1`) prüft beim Überbuchen das Zugeordnete aus Aufträgen ohne Fertigungslos nicht mit. Empfehlung: mit dem Lager.
7. **Lagerplatz des Rests** fehlt, das kommt mit dem Lager.
8. **Ein Auftrag, ein Index und keine gesperrte Charge:** Sind Teile nach dem alten Index oder aus einer gesperrten Charge im Auftrag, teilt ihn das Programm nicht selbst. Es sagt, was zu tun ist (Menge senken oder abbrechen, Rest in `CO01` anlegen). Empfehlung: „Auftrag teilen“ mit einem Klick, siehe Backlog.

## Für die Release-Notizen

- **Was ist nach dem Update zu tun?** (Arbeitsvorbereitung)
  - Material mit Chargenpflicht braucht künftig vor der ersten Stückmeldung eine Charge. Legen Sie vorhandenes Material in `MSC1` an, drucken Sie dort den Aufkleber und kleben Sie ihn an.
  - Haben Sie schon Fertigungsaufträge, bleiben dafür 90 Tage ab dem Update. So lange läuft alles weiter wie bisher. Bis wann, steht in `CO05` und `OCO1`; 30 Tage vorher erinnert eine Aufgabe.
  - Schon alles beklebt oder mehr Zeit nötig? In `OCO1` lässt sich die Frist leeren oder verlängern. Woraus ohne Charge gemeldete Teile sind, ist später nicht nachweisbar.
  - Für die Aufkleber wird eine Etikettenrolle 100 × 50 mm gebraucht, für Sperrkarten am besten rote Etiketten 100 × 150 mm.
- **Material scannen (`CO11`):** Nach der Karte den Aufkleber am Material scannen, fertig. Falsches, gesperrtes oder zu kleines Material weist das Gerät mit Grund ab.
- **Rest zurück:** Maß eintragen, Aufkleber drucken. Der Rest behält Schmelze und Zeugnis.
- **Charge wechseln mitten im Auftrag:** Das Gerät fragt, wie viele Teile schon aus der alten sind. So stimmt die Herkunft für alle Teile.
- **Rückverfolgung (`MB56`):** Zu jeder Charge steht da, in welchen Aufträgen sie steckt, und zu jedem Fertigungslos, woraus es besteht.
- **Neue Zeichnung mitten im Auftrag:** Das Programm fragt, ob umgestellt wird. Danach gilt nur noch die neue Karte.
- **Gesperrt heißt gesperrt:** Eine gesperrte Charge hält jeden Auftrag an, in dem sie steckt. Dazu gibt es die Sperrkarte.
