# Welle 11: Kalkulation, Rechte, Verwaltung

Notizen zu den Funden der Testrunde vom 24.12.2026. Beim Abschluss der Welle gehen offene Punkte ins Backlog.

## Rechte: Kosten ohne Rückschluss

- Rechnen mit freien Eingaben (`/berechnen`, `/staffel`, `/schemata/probe`) braucht `kalkulation.details.sehen`. In der Oberfläche nutzen es nur
  Seiten, auf denen jemand kalkuliert; Vertrieb und „Nur lesen“ sehen den gesicherten Stand und fragen andere Mengen über `/{id}/staffel`.
- Ungerundete Preise zählen zu den Kostenfeldern, auch der Wert in `IKalkulationAuskunft` (`VerkaufspreisUngerundet`).
- Folge für eigene Rollen: Wer bisher nur „Kalkulationen anzeigen“ hatte und trotzdem frei gerechnet hat, braucht jetzt „Sätze, Zuschläge,
  Gewinn und Kosten sehen“. Mitgelieferte Rollen betrifft das nicht.
- Regel, Grenzen und was bleibt: [Benutzerverwaltung 3.2](konzepte/benutzerverwaltung.md).

## Detailkalkulation gegen Rohteil und Material

- Jedes Element prüft seine Maße gegen das Rohteil (`Rohteilgrenzen`, `IBearbeitungselement.PruefeMasse`). Was größer ist als das Rohteil, ist
  ein Fehler am Feld und sperrt „Übernehmen“. Überlauf beim Bohren und Fräsen und Bearbeitung über die Kante hinaus sind höchstens ein Hinweis.
- Bei mehreren Aufspannungen oder 3+2 Achsen steht die Lage des Elements nicht fest; dann zählt das größte Maß des Rohteils.
- Drehen hat das neue, freiwillige Kopffeld „Rohteil L“ (Länge, benannt wie beim Fräsen). Ohne sie gibt es für die Drehlänge nur einen Hinweis ab 15 × Ausgangs-Ø.
- Gesicherte Kalkulationen bleiben ladbar, ihr Schnappschuss ändert sich nicht. Beim nächsten Rechnen kann die Meldung erscheinen.
- Passt die Materialposition nicht zum Rohteil (Ø zu klein, Abschnitt zu kurz), warnt KA01, und die Freigabe verlangt einen Grund
  (`Materialpassung`). Bei Baugruppen genügt ein passender Zuschnitt.

## Kalkulation, kleinere Punkte

- Versionsvergleich: Die Zeile nennt separate und im Preis enthaltene Einmalkosten (`separat`, `imPreis`). Wechselt eine Position zwischen
  „umlegen“ und „separat“, steht das als Grund da, und die Änderung vergleicht die Preise einschließlich der separaten Beträge.
- `/aehnlich` kennt die geöffnete Kalkulation (`kalkulation`) und lässt sie aus.
- KA11: „Fehlende Richtwerte ergänzen“ füllt alle Tabellen, die Seite zeigt eine. Darum stand dort 388 gegen 364; die Meldung trennt das jetzt.
- Größte Menge überall 10.000.000 Stück, mit Klartext am Feld.

## Verwaltung und Oberfläche

- Sitzungen: siehe [Benutzerverwaltung](konzepte/benutzerverwaltung.md). `Sitzungsaenderungen` liegt im Speicher des Hosts; das genügt bei einem
  Host je Installation. Nach einem Neustart wird jede Sitzung einmal geprüft.
- SU01 warnt bei Mandanten ohne Rolle; die Ersteinrichtung zählt als Anmeldung.
- Ohne Änderungsrecht heißen CR02, MW02 und MM02 im Seitenkopf „anzeigen“, ebenso die Kacheln. CR02 und MW02 behalten ihren Code.
- Unbekannte Adressen zeigen „Seite nicht gefunden“ statt der Startseite. Ein Arbeitsplatz ohne Stammdatenrecht zeigt Namen statt Kennungen.
