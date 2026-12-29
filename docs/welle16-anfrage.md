# Welle 16: einfachere Bedienung der Anfrage

Notizen zum Umbau nach [Konzept Anfragebearbeitung, Abschnitt 11](konzepte/anfragebearbeitung.md), Schritte 1 bis 4. Schritte 5 bis 8 (Mailtext, Tabelle aus PDF, Lernen, KI) sind nicht gebaut.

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

## Nachgezählt

Handgriffe (Klick, Ziehen, Befehlstaste) und Felder je Fall aus Abschnitt 11.1, am 29.12.2026 im Browser gespielt; Tab zählt nicht.

| Fall | vorher | Ziel | jetzt |
| --- | --- | --- | --- |
| a Mail mit Zeichnung | 2 / 3 | 2 / 0–1 | 2 / 2, die Mengen liest erst Schritt 5 aus der Mail |
| b drei Zeichnungen, je eigene Mengen | 17 / 4 | 7 ohne Auslesen | 5 / 4 |
| c zwei Teile vom Telefon | 5 / 12 | 3 / 7 | 3 / 7 |
| e Tabelle mit 20 Zeilen | 3 / 1 | 3 | 2 / 1 |
| g neuer Index | 3 | 3, mit Klartext | 2 / 1 |
| h berichtigen | 4–6 | 2–3 | 2 / 1 |
| h entfernen samt Vorartikel | 3 + 5 | 2 | 2 / 0 |

Nicht gespielt: d (Tabelle im PDF markieren und einfügen, läuft über denselben Weg wie e) und f (Verweis auf ein früheres Angebot, Schritt 7).
