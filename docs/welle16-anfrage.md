# Welle 16: einfachere Bedienung der Anfrage

Notizen zum Umbau nach [Konzept Anfragebearbeitung, Abschnitt 11](konzepte/anfragebearbeitung.md), Schritte 1 bis 6. Schritte 7 und 8 (Lernen je Kunde, KI) sind nicht gebaut.

## Entscheidungen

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

## Mail und Brief lesen (Schritte 5 und 6)

- **Ein Weg für alles:** Mail, eingefügter Text und Brief werden Zeilen und Tabellen; dieselben Regeln machen daraus Vorschläge. Der Brief als PDF unterscheidet sich nur darin, wie die Zeilen entstehen.
- **Die Nachricht wird Unterlage,** sobald die Anfrage gesichert ist. Angehängte Mails werden nicht geöffnet, eingebettete Bilder (Logo in der Signatur) nicht übernommen.
- **Unbekannte Firma nur zur Wahl:** Steht der Absender nicht im Kundenstamm, wird sein Name angeboten und mit F4 übernommen, nie vorbelegt. Deshalb ein Handgriff mehr als bei bekannten Kunden.
- **Zweideutiges bleibt leer:** 02/03/2099, zwei Mengen ohne Teil, zwei Indizes für dieselbe Zeichnung stehen als Angebote neben dem Feld.
- **Weitergeleitete Mail:** Wer nur „siehe unten“ schreibt, meint die ältere Nachricht. Sie wird gelesen, aber nichts daraus gilt als sicher.
- **Ansprechpartner** ist ein neues Feld der Anfrage, sichtbar nur mit dem Recht auf Personen beim Partner. Ins Angebot geht es noch nicht.
- **Outlook (.msg)** ohne neues Paket: Das Containerformat ist überschaubar, gelesen werden nur Kopf, Text, HTML und Anhänge. Steht der Text nur als RTF darin, bleibt die Mail Unterlage.
- **Höchstens 5 Seiten je Brief,** wie bei Zeichnungen. Fehlende Seiten nennt ein Hinweis; ein größerer Wert kostet bei Scans Minuten.

### Trefferquoten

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

## Nachgezählt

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
