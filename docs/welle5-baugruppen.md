# Welle 5: Baugruppen und Bausteine

Zweig `welle5/baugruppen`, Ausgang v2026.12.20, Stand 23.12.2026. Backlog 2e Punkt 12, Konzept [Kalkulation-Ausbau](konzepte/kalkulation-ausbau.md) Paket 4.
Die Hauptsitzung übernimmt Offenes von hier nach `BACKLOG.md`.

## Was es jetzt gibt

- **Teile der Baugruppe** in KA01/KA02 und in der Schnellkalkulation: „Teil hinzufügen“, Nummer oder ein Wort eingeben, Menge je Baugruppe. Die Zeile zeigt Status,
  Bedarf, Herstellkosten und bei mehrstufigen Teilen den Baum darunter. „Kaufteil hinzufügen“ legt eine Materialposition mit Menge je Teil an.
- **Neuer Stand eines Teils** wird gemeldet und auf Knopfdruck übernommen, einzeln oder alle. Am Teil steht unter „Verwendet in Baugruppen“, wo es steckt.
- **Kostenbaustein Pulverbeschichtung** in den Nebenwerten eines eigenen Arbeitsgangs: rechnet tr, te und Verbrauch, mit Vorlagen.
- **Demodaten:** „Halter geschweißt, verzinkt“ mit Grundplatte und Rippe.

## Entscheidungen und Annahmen

| Frage | Entscheidung | Grund |
|---|---|---|
| Was ist ein Teil? | Eine eigene Kalkulation; die Baugruppe hält deren übernommenen Stand (Tabelle `unterteil` statt `knoten`) | Teile sind so überall wiederverwendbar und werden nur an einer Stelle geändert (F15) |
| Zuschläge | Teile gehen mit Herstellkosten ein, gerechnet mit ihrem Schema und ihren Sätzen. Verwaltung, Vertrieb, Gewinn, Skonto nur an der obersten Baugruppe; kein Materialzuschlag auf Teile | nichts doppelt |
| Kaufteile | Materialposition der Baugruppe mit Materialzuschlag | gab es schon |
| Menge | Fertigungsmenge der Baugruppe (mit Ausschuss und Einstellteilen) × Menge; darauf die Mehrmenge des Teils | wie in der Fertigung |
| Rüsten | einmal je Teil und Los der Baugruppe; steckt ein Teil an mehreren Stellen im Baum, zählt es je Stelle, mit Hinweis | ein gemeinsames Los ist nicht sicher |
| Fremdstaffel | gilt beim Bedarf des Teils | Preis nach wirklicher Menge |
| Separate Einmalkosten | einmal je Teil an der Baugruppe ausgewiesen, mit deren Zuschlag | Werkzeug wird einmal gekauft |
| Welcher Stand? | Übernommen wird der heutige Stand samt Version. In Arbeit: erlaubt, mit Hinweis. Abgelöst, verworfen, Regelwerk 1: nicht neu wählbar | Preis ändert sich nie still (B7) |
| Wer liefert den Stand? | Der Server; der Browser schickt nur Nummer, Version, Menge. Ändert sich das Teil dazwischen, kommt 409 und die Seite rechnet neu | kein veralteter oder veränderter Stand |
| Freigabe | direkte Teile freigegeben (oder danach abgelöst) und unverändert übernommen | sonst steht hinter dem Preis kein freigegebener Stand |
| Verwerfen, Löschen | ein verwendetes Teil lässt sich verwerfen (Hinweis an der Baugruppe), nicht löschen | Bezug bleibt lesbar |
| Neue Version, Kopie, Vorlage | nehmen heutige Stände der Teile und nennen sie; „Preise auf heute“ und die Sammeländerung lassen Teile unverändert | Übernahme bleibt bewusst |
| Grenzen | 8 Ebenen, 200 Teile, Menge 1 bis 10 000; dasselbe Teil einmal je Baugruppe; Kreise abgewiesen, auch bei gleichzeitigem Sichern (Sperre je Mandant) | |
| Bausteine und KA14 | Kostenbaustein füllt einen Arbeitsgang, die Folge legt die Reihe der Arbeitsgänge an; Vorlagen liegen in `bausteinvorlage` mit den vorhandenen Rechten | keine zweite Folgenverwaltung |
| Zeiten aus dem Baustein | gelten weiter als „geschätzt“; seine Eingaben bleiben hinterlegt, auch wenn tr/te danach von Hand geändert werden | es sind Annahmen, keine Messwerte |

Regelwerk bleibt 2, vorhandene Schemata bleiben unverändert: „Unterteile (Herstellkosten)“ erscheint nur bei Baugruppen als eigene Zeile vor den Herstellkosten.

## Handrechnungen (Domänentests)

Zuschläge MGK 10, Fremdleistung 10, VwGK 10, VtGK 5, Gewinn 10, Skonto 2 %.

- **Einstufig, 10 Stk:** Platte 144 + 20 Rippen 103 + Kaufteil 11 + Schweißen 100 + Verzinken 121 (Mindestpreis 85 + 25, + 10 %) = 479,00 € Herstellkosten;
  Selbstkosten 550,85 €, Preis 61,83 €.
- **Zweistufig, 5 Gestelle:** 479 + 82,25 + 80 = 641,25 €.
- **Ausschuss:** 12 gefertigte Baugruppen → Bedarf 24 → 29 gefertigte Teile, 140,35 €.
- **Staffelgrenze der Fremdleistung:** 124 Baugruppen × 4 = 496 Stk 218,24 €, 125 × 4 = 500 Stk 154,00 €.
- **Staffel 10/100:** 479,00 / 3.457,50 €.
- **Pulver:** 0,12 m² × 80 µm × 1,5 g/cm³ / 60 % = 0,024 kg = 0,156 €; 4 min / 6 Stk = 0,6667 min.

Referenzpreise unverändert: 25,03 / 202,35 / 217,27 / 29,62 €.

## Migration

`20261223060114_Baugruppen`: Tabelle `unterteil`, Spalte `arbeitsgang.baustein`; nur hinzufügend. Geprüft mit einem Host aus v2026.12.20 und zehn Kalkulationsständen
(freigegeben, neue Version, geändert): nach dem Update alle Felder und Preise gleich. Zurück migriert verlieren Baugruppen ihre Teile.

## Mit erledigt

- Strg+Enter in der Schnellkalkulation meldet bei offener Rückfrage „gesichert, Rückfrage noch offen“.
- F8 fügt die erkannte Oberfläche als Fremdarbeitsgang hinzu, Umschalt+F8 führt ins m²-Feld.
- Lieferantennummer steht am Fremdarbeitsgang, verlinkt auf den Partner.

## Probe als demo.kalkulator

Gehäuse aus fünf Teilen (Mengen 1, 2, 4, 1, 1), Kaufteil, Schweißen, Verzinken, 20 Stk: 117,81 € je Stück, Staffel 5/20/50/200 = 160,56 / 117,81 / 109,26 / 104,99 €.
Gezählt per Skript, ohne Denkzeit: fünf Teile 44 Felder, 13 Klicks, 13 Tasten; Baugruppe 18 Felder, 9 Klicks, 8 Tasten; Staffel nachtragen 1 Feld und Strg+S;
Teil ändern und übernehmen 1 Feld, 1 Klick, 2-mal Strg+S.

Dabei behoben: Kaufteil brauchte vier Schritte über „mehr“ (jetzt eigener Knopf); „Teile gesamt“ zeigte 0,00, solange nicht gerechnet war; Tab führte über den
Link des Teils statt zur Menge.

## Offen

- Jedes Teil muss vorher als eigene Kalkulation gesichert sein. Neue Teile direkt in der Baugruppe anzulegen (Bezeichnung, Material, ein Arbeitsgang) spart die meisten Wege.
- Freigeben geht Teil für Teil; „Teile mit freigeben“ fehlt. Artikel und Index braucht jedes Teil.
- Das Fertiggewicht steht unter „Weitere Angaben“ und kostet je Teil einen Klick.
- Im Tab-Weg der KA01 liegt ein Halt mehr („Teil hinzufügen“ nach „Material hinzufügen“).
- Kein gemeinsames Los für dasselbe Teil an mehreren Stellen im Baum.
- Kostenbaustein bisher nur Pulverbeschichtung.
