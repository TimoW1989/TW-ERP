# Welle 3, Paket A2: Anfragemappe

> Stand 23.12.2026, Zweig `welle3/anfrage`. Fachlich: [konzepte/anfragebearbeitung.md](konzepte/anfragebearbeitung.md); Schnittstellen: [ENTWICKLUNG.md](ENTWICKLUNG.md) „Anfragemappe“;
> Tests: [TESTSTRATEGIE.md](TESTSTRATEGIE.md) „Anfragemappe“. Der Eintrag im Backlog folgt beim Zusammenführen.

## Umgesetzt

- **Mappe (KA21, KA22, KA23):** Kopf mit Kunde (Stamm oder Freitext), Kundenreferenz, Eingang, Angebotsfrist, Wunschtermin und Zuständigen. Staffeln, Hauptmenge, Preiseinheit und Schema
  gelten für alle Positionen und sind je Position übersteuerbar. Die Mengen der letzten Anfrage des Kunden sind vorbelegt.
- **Teileliste:** Strg+V, CSV-Datei oder einzeln. Spalten werden erkannt und sind änderbar. Die Vorschau zeigt Fehler je Zeile; übernommen wird ganz oder gar nicht, Wiederholen legt nichts doppelt an.
- **Dateien:** Zuordnung nach der Zeichnungsnummer im Dateinamen, Unklares bestätigt der Mensch. Ablage am Artikelindex, Mails an der Anfrage.
- **Index offen:** kalkulierbar, nicht freigebbar. Der nachgereichte Index ersetzt das Kennzeichen am Artikel, in Anfragen, in Kalkulationen in Arbeit und an den Dokumenten.
- **Laut Zeichnung:** Werkstoff, Oberfläche und Gewicht an Position und Vorartikel. Die Kalkulation belegt das Fertiggewicht vor und meldet Abweichungen ab 5 % sowie einen Einsatz, der leichter
  ist als das Teil. Die geführte Freigabe belegt das Stückgewicht vor.
- **Positionen:** Status mit Grund, Bearbeiter, „nur meine“, „ohne Bearbeiter“, Zuweisen für mehrere, Übernehmen vom Kollegen, Fortschritt.
- **Schon kalkuliert:** Hinweis mit Index, Alter und Preis in Vorschau, Mappe und MM05; neue Version statt neuer Nummer, auch in KA01.
- **Kalkulieren in Folge:** F8 öffnet die nächste offene Position, Strg+Enter kennzeichnet und geht weiter, Alt+↑/↓ blättert, F3 führt zurück.
- **Staffelübersicht** mit Einmalkosten getrennt und CSV ohne Formeln; Kosten kommen darin für niemanden vor.
- **Aufgaben:** Rückfrage, Antwort, nahende Angebotsfrist, alles kalkuliert. Je Anfrage und Anlass eine, je Mandant in SM36 abschaltbar.
- **Abschluss:** angeboten, verloren oder abgelehnt mit Grund; Vorartikel und Kalkulationen bleiben.

## Erledigte Funde aus der Nutzung

- MM05 nennt zur bekannten Zeichnung den vorhandenen Preis, schon beim Tippen.
- „Dieses Teil ist schon kalkuliert“ bietet „Neue Version von …“ an.
- Eine Sperre des Kunden erscheint an der Anfrage; der Kundenvorschlag selbst zeigt sie weiter nicht.
- Fehlt nur das Gewicht der Zeichnung, belegt die Freigabe es vor.

## Annahmen

- Rechte `kalkulation.anfrage.sehen` und `.aendern` (Konzept: anzeigen, pflegen), passend zu den übrigen Schlüsseln. Vertrieb, Kalkulator und Arbeitsvorbereitung haben beide.
- „offen“ ist als Indexwert reserviert.
- Die Kalkulation entsteht beim ersten Sichern der Position, damit keine leeren Kalkulationen herumliegen.
- Der Kunde steht fest, sobald Teile erfasst sind: Er gehört zum Schlüssel der Vorartikel.
- Die Angebotsfrist meldet sich zwei Arbeitstage vorher. Für neue Anfragen gibt es keine Aufgabe an die Kalkulation (Kachel und Filter reichen).
- `IAnfragemappe` und ein Ereignis „Anfrage kalkuliert“ entstehen erst mit dem Modul `angebot`.

## Offen

- Vorartikel und Positionen liegen in zwei Modulen: Bricht der Server genau dazwischen ab, bleiben Vorartikel ohne Position. Erneutes Übernehmen findet sie wieder.
- Dateien lassen sich beim Anlegen einer neuen Anfrage erst danach ablegen.
- Schnellansicht mit Positionsliste, Arbeitsgangfolgen (A3) und Ähnlichteile (A4) sind nicht enthalten; Auswertung der Abschlussgründe später.
