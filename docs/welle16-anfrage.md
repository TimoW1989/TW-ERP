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
- **Offen:** Wird die Ersatzkennung nicht an der Position, sondern in MM05 mit „Berichtigen“ ersetzt, bleibt der Index „ohne“ stehen.
