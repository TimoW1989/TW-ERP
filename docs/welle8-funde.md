# Welle 8: Funde aus der Rollenrunde

Stand 24.12.2026. Keine Migration.

## Behoben

- **Neuware verlangt, Regenerat bekommen (VA22, VK33):** Sorte, Farbe, Oberfläche und „Neuware oder Regenerat“ binden jetzt. Passt keine Platte, gibt es keinen Preis, sondern den Grund und, wenn vorhanden, die passende Platte zum Übernehmen. Ausgeben bleibt gesperrt, auch mit einem Preis von Hand.
- **Materialpreis je Platte (VK16 → KA01):** Der Preis je Stk, m² oder m wird über die Einheiten des Artikels auf kg umgerechnet. Geht das nicht, bleibt die Warnung an der Materialposition stehen.
- **Freigabe:** Wer sie anfordert oder am Angebot gearbeitet hat, bekommt die Aufgabe nicht. Gibt es sonst niemanden, sagt die Meldung, was zu tun ist. „Freigegebenes Angebot ausgeben“ und „Zurückgegebenes Angebot überarbeiten“ sind zwei Aufgaben.
- **Bestellung (VA22):** Der Dialog zeigt Maße, Menge, Preis und Bestellwert. Eine nicht angebotene Menge eines Zuschnitts bekommt den Listenpreis und braucht die Bestätigung. Unter dem Mindestauftragswert steht ein Hinweis. Die Auftragssperre hat eine eigene Meldung.
- **Verschnittplan (KA31):** F3 fragt vor dem Verwerfen. Der Vergleich zeigt die Abfallfläche in m²; empfohlen ist die kleinste. Ohne Vorgabe in OMB2 merkt sich der Browser das zuletzt übernommene Aufmaß.
- **Beleg:** „aus Platte …“ steht im Angebot nicht mehr. Nach einer Referenz mit Punkt am Ende folgt kein zweiter.
- **Meldungen:** Fehlt die Oberfläche, steht das da statt „nachkalkulieren“. Der größte Nachlass ist der eingegebene. Das Protokoll sagt „ausgegeben“, „teilweise bestellt“ und „186,20 €“. „Keine Berechtigung für …“ verschwindet beim Seitenwechsel und nennt keinen Schlüssel.

## Entscheidungen

| Frage | Entscheidung | Warum |
|---|---|---|
| Hält die Auftragssperre die Bestellannahme an? | nein, sie verlangt einen Grund, der im Protokoll steht; gesperrt ist erst der Auftrag | [Angebot](konzepte/angebot.md), Abschnitt 7, entschieden am 22.12.2026 |
| Hält die Kundenvorgabe „kein Regenerat“ das Ausgeben an? | nein, sie bleibt eine Warnung | So im Konzept. Gesperrt wird nur, was an der Position selbst verlangt ist |
| Preis einer anderen Bestellmenge | dieselbe Platte, Preise vom Angebotsdatum, derselbe Nachlass in Prozent. Ein Preis von Hand gilt nur für die angebotene Menge | Der Kunde bestellt auf dieses Angebot |
| Ab Menge gleicher Preis? | keine Bestätigung | nichts zu entscheiden |
| Nummer der Platte im Angebot | ab Werk aus, in OMB1 einschaltbar; in Auftragsbestätigung, Lieferschein und Rechnung unverändert | Sie ist eine interne Nummer |
| Aufmaß merken | je Browser, nicht je Benutzer | ohne Migration; die Vorgabe des Mandanten steht in OMB2 |

## Offen

- Bereits gespeicherte Einstellungen in OMB1 gehen der neuen Vorgabe vor.
