# Welle 8: Pressen (Paket P1)

Stand 24.12.2026. Maßgeblich ist das Konzept [Pressen](konzepte/pressen.md); hier stehen Stand, Annahmen und Lücken.

## Gebaut

- Presse in `CR02`: Etagen, Rohdicke von–bis, zugeordnete Pressformen. Pressform als Betriebsmittel (`CF01`/`CF02`) mit Format L × B.
- Presszeiten `OP4P`: Vorbereitung, Heizen, Halten, Kühlen, Entnahme je Werkstoff und Rohdicke, wahlweise je Presse. Anzeige von Zyklus und Zeit je Platte. Überschneidungen werden abgelehnt, Lücken genannt.
- Auskunft „Welche Presse kann das?“ oben in `OP4P`: Rohdicke, geeignete Pressen und Formen, Zyklus, Grund je ungeeigneter Presse.
- `KA31`: Pressformate der gepflegten Formen zur Auswahl bei den eigenen Formaten; Warnung, wenn die Presse die Plattendicke nicht kann.
- Zusatzpaket „Pressen“ in `SCC4` (nur Demomandant): 12 × 2, 6 × 2 und 4 × 2. Alle Werte sind Beispiele, die Zeiten tragen „Beispiel, kein Richtwert“.

## Annahmen

- Material = Werkstoff. Sorte und Farbe ändern die Zeit nicht; das passt zur Regel „verschiedene Farben je Zyklus, eine je Form“.
- Die Tabelle rechnet mit der Rohdicke, beide Grenzen zählen mit, Schritt 0,1 mm. Auf „bis 50“ folgt „ab 50,1“.
- Zyklus = Heizen + Halten + Kühlen + Entnahme. Die Vorbereitung der nächsten Form läuft nebenher und zählt nur, wenn sie länger dauert.
- Zeit je Platte = Zyklus ÷ Etagen, also eine Form je Etage und alle Etagen belegt.
- Pressblank: Rohdicke = Fertigdicke, bis +4 mm gilt als maßhaltig. Geprüft wird die Presse mit der Fertigdicke. Gehobelt: Fertigdicke + Zugabe aus `OMB2`, mindestens 2 mm insgesamt.
- Das angefragte Format wird gegen das Innenmaß der Form geprüft, auch gedreht. Besäumen und Schwindung sind nicht abgezogen.
- „Über 100 mm nur auf der 4 × 2“ ergibt sich aus dem gepflegten Dickenbereich. Wer an der 12 × 2 mehr einträgt, hebt die Regel auf.
- Fehlt eine Zeit, bleibt die Presse geeignet; die Auskunft sagt, dass keine Zeit gepflegt ist.

## Nicht gebaut

- Pressauftrag, Chargen der Pressung, Planung, Formel für Presszeiten, Zeitvorschlag im Arbeitsgang.
- Besäumrand, Rahmenhöhe, mehrere Formen je Etage, Presskraft, Temperatur, Schwindung.
- Pressplatte als Artikel wird nicht angelegt; das bleibt gelagerten oder verkauften Platten vorbehalten.
- Keine Kachel auf der Startseite (sie würde dadurch scrollen); Aufruf über den T-Code oder die Suche.
