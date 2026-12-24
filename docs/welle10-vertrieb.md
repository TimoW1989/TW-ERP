# Welle 10: Funde der Testrunde im Vertrieb

Notizen zum Branch `welle10/vertrieb` (Stand 24.12.2026, Grundlage v2026.12.26). Keine Migration. Regeln stehen in [Angebot](konzepte/angebot.md) und [Preise](konzepte/preise.md), die Tests in der
[Teststrategie](TESTSTRATEGIE.md).

## Verhalten, das sich ändert

- **Auswahlfelder mit nachgeladenen Treffern** (Partner, Artikel, Werkstoff): Wer tippt und sofort weitergeht, bekommt den Treffer trotzdem. Bis dahin steht kein Preis da; ohne Kunden sagt `VK33` „Standardpreis ohne Kunde“.
- **Preisgrenze:** Beim Tippen verrät keine Antwort mehr etwas. Am gesicherten Stand heißt der Grund „Preisabweichung“, jeder Versuch steht im Protokoll.
- **Bestellung:** Es zählt das Bestelldatum. Einmalkosten stehen als eigene Zeilen, die Meldung steht am fehlenden Häkchen.
- **Teilabsage:** Angebotssumme und offener Wert getrennt, einzelne Absage zurücknehmbar.
- **Vereinbarter Preis mit Index in Arbeit:** Der Hinweis nennt die Arbeitsvorbereitung statt einer gesperrten Seite.
- **PDF:** „Lieferzeit: siehe Positionen“ nur, wenn jede Position eine hat. Bereits ausgegebene Belege bleiben, wie sie sind.

## Für das BACKLOG

- **Freigabe und Preiserhöhung:** Im BACKLOG steht, ein höherer Preis hebe die Freigabe nicht auf. Genauer: Er hebt sie nicht auf, solange der Angebotswert höchstens 10.000 € beträgt oder nicht über den
  freigegebenen Wert steigt. Steigt er darüber, verfällt sie zu Recht. Bitte dort ergänzen.
- Nicht gebaut, wie vereinbart: Angebot kopieren und Folgeangebot, Freigabe vereinbarter Preise (VK19).
