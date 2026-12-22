# Welle 1, Paket 9a: vorgang-Kern und Grundlage der Automatik

Stand 22.12.2026, Zweig `welle1/vorgang`. Wird beim Zusammenführen in [BACKLOG.md](BACKLOG.md) (2e Punkt 9a) übernommen und danach gelöscht.

## Gebaut

- **Modul `vorgang`** (Plattform, Schema `vorgang`): Aufgabe mit Objektbezug, Typ aus dem Manifest, Rolle oder Person, Frist, Status, Verlauf.
  Annehmen, weitergeben, zurückstellen, kommentieren, erledigen, wieder öffnen. Je Typ, Objekt und Anlass höchstens eine Aufgabe.
- **SBWP „Meine Aufgaben“**, Zähler in der Kopfleiste, die drei dringendsten auf der Startseite mit direktem Weg zum Objekt.
- **Fristenwächter** im Systemkontext je Mandant: Abgleich alle 10 Minuten und sofort nach dem Sichern, Eskalation jede Minute, eine Sperre je Mandant.
- **SM36 „Automatiken“**: Katalog mit Stufe und Schalter je Mandant; darunter zuständige Rolle, Frist, Arbeitszeit und Eskalationskette.
- **Herkunft** „System: <Automatik>“ im Änderungsprotokoll, **Vorschlagsspeicher** (`IVorschlaege`) mit Zählung in SM36.
- **Automatiken** `material.freigabe.melden` und `ressourcen.pruefung.erinnern`.

## Annahmen

1. Aufgabe „Artikel freigeben“ nur, wenn einem Vorartikel **alles außer der Freigabe** vorliegt oder ein freigegebener Artikel einen Index in Arbeit hat.
   Vorartikel mit fehlendem Werkstoff oder Gewicht und Archivvorschläge melden nichts, sonst erzeugte jede Anfrage eine Aufgabe. Mit `auftrag` enger fassen:
   erst, wenn ein Auftrag auf die Freigabe wartet.
2. Arbeitszeit des Betriebs 7 bis 15 Uhr ohne Pausen, je Mandant in SM36 änderbar. Der Betriebskalender kennt nur Tage; Fristen nach Schichtmodell kommen mit dem
   Werker-Terminal.
3. Die Rollen Meister, AV-Leitung, Vertriebsleitung und Geschäftsführung gibt es noch nicht. Bis dahin endet jede Kette beim Administrator; eigene Rollen lassen sich
   in SM36 eintragen. Eine Eskalation fügt die nächste Rolle hinzu, die bisherige behält die Aufgabe.
4. Selbst erledigende Aufgaben lassen sich von Hand nur mit Begründung abschließen und kommen für denselben Anlass nicht wieder.
5. Neue Fristen gelten für neue Aufgaben. Eine neue zuständige Rolle nimmt die offenen Aufgaben mit.
6. Die Herkunft steht im vorhandenen Benutzernamen `system (Automatik <Kennung>)` und kommt als eigene Felder aus der Schnittstelle. Eine eigene Spalte bräuchte je Schema
   eine Migration, auch in Modulen, an denen in dieser Welle andere arbeiten. Nachrüsten geht ohne Datenverlust, weil sich die Kennung zurücklesen lässt.
7. Anbindung der zwei Automatiken über Vertrag statt Ereignis: ein Modul darf sein eigenes Ereignis nicht abonnieren und `vorgang` kein höheres Modul kennen.

## Funde

- Aus dem AV-Tag: Der Zähler hinkte nach dem Sichern auf derselben Seite bis zu einer Minute nach; jetzt fragt er zwei Sekunden nach jedem Sichern.
- Eine Prüffrist hat keinen eigenen Prüfnachweis (Ergebnis, Prüfer): die Aufgabe erledigt sich allein mit dem neuen Datum. Kommt mit `instandhaltung`/`qualitaet`.
- Migrationen zählt `DatenbankTests` von Hand; jedes neue Modul und jede Migration der Welle ändert dort Zahlen.

## Offen

- Aufgabe von Hand anlegen, Rückfragen mit Entscheidung und Antwort an den Absender, Abschnitt „Vorgänge“ am Objekt, Ereignisse des Moduls: Ausbau `vorgang`.
- Vertretung und Abwesenheit: heute über „Meine Rollen, alle“ und Übernehmen.
- Abgeschlossene Aufgaben werden nicht gelöscht (Aufbewahrung festlegen).
- Der Vorschlagsspeicher hat noch keinen Nutzer; erster ist Kalkulation Paket 3 oder A5.

## Beim Zusammenführen

- Bildvorlagen mit Kopfleiste neu erzeugen (neues Symbol auf jeder Seite, Kachel „Automatiken“ für den Administrator).
- `DatenbankTests.Migrationen_sind_in_allen_Schemas_angewendet`, `Program.cs` (Modulliste), `TwErp.slnx`, `EndpunktschutzTests` (Rollentabelle) und
  `ListenendpunktTests` ändern auch andere Pakete.
- Neue Migrationen: `kern/20261222202113_Automatik`, `vorgang/20261222202117_Initial`.
