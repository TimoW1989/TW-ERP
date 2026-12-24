# Welle 8: Abrundung

Stand 24.12.2026. Kleine Lücken aus der Nutzung.

## Gebaut

- **Artikelsuche (MM03):** Steht ein Maß in der Suche („PE 1000 schwarz 20“, „20mm“, „2050x1020“), kommen Artikel mit genau diesem Maß zuerst. Gefunden wird dasselbe wie vorher. Wer eine Spalte sortiert, bekommt seine Reihenfolge.
- **Toleranz ganzer gehobelter Platten:** bis 30 mm ± 0,2, über 30 bis 120 mm ± 0,3, darüber ± 0,5 mm. Grenzen und Werte stehen in OMB1. In VA22 lässt sie sich je Position ändern und wird gedruckt. Pressblank (−0/+4) und Zuschnitte (± 0,2) bleiben.
- **Preisliste als PDF:** Knopf „PDF“ in VK12 und VK13, mit Briefkopf, Seitenfuß und Demobeleg wie beim Angebot.
- **Kachel „Angebote nachfassen“ (VA25)** auf der Startseite.
- **VA22 bei 1280 px:** Das × zum Entfernen einer Position ist ganz zu sehen, auch mit Rollbalken und Fokusrahmen.
- **Bild „Angebot Toleranz“:** hängt nicht mehr am Tag des Testlaufs.

## Entscheidungen

| Frage | Entscheidung | Warum |
|---|---|---|
| Was zählt als Dicke? | Endstärke, sonst das erste Maß (bei Stangen der Durchmesser). Die Zahl eines Werkstoffnamens („PE 1000“, „PA 6“) zählt nicht | Sonst stünden 1000 mm dicke Teile vorn |
| Toleranz am Artikel und Staffel | Der Wert am Artikel geht vor, der Wert an der Position vor beiden | Das Genauere gewinnt |
| Welche Preislisten gibt es als PDF? | Entwurf (mit Aufdruck), gültige und künftige. Abgelaufene, ersetzte und zurückgezogene nicht | Alte Preise sollen nicht aus Versehen hinausgehen; die Druckansicht zeigt abgelaufene und ersetzte weiter |
| Ablegen des PDF? | nein | Die Preise einer freigegebenen Version ändern sich nicht; das PDF lässt sich jederzeit neu erzeugen. Kopf und Fuß sind dann aber die von heute |
| Was steht nicht im PDF? | Bemerkungen und Bearbeiter | intern |
| Wer sieht die Kachel VA25? | wer Angebote ändern darf | Die anderen fassen nicht nach. Die Reihe hatte noch Platz, es entfällt keine Kachel |
| Bild „Toleranz“ | Uhr im Browser fest; die zwei Tage, die der Server ausrechnet, ersetzt der Test in der Antwort | „gültig bis“ kommt vom Server, die Uhr im Browser allein reicht nicht |

## Datenbank

Eine Migration `Plattentoleranzen` im Modul Material, nur neue leere Spalten. Leer heißt Auslieferungswert.

## Offen

- **Freigabe vereinbarter Preise (VK19) mehr als 5 % unter dem Standardpreis:** nicht gebaut. Der Freigabeweg des Angebots hängt am Angebot und lässt sich nicht mitbenutzen. Der Entwurf steht im Konzept [Preise](konzepte/preise.md), Abschnitt 12a, mit einer offenen Frage. Bis dahin gelten Vereinbarungen wie bisher sofort.
- Preisliste nur auf Deutsch, ohne Ansprechpartner.
- Bildvorlagen mit OMB1, Startseite, VK12 und VA22 weichen durch die neuen Felder und Knöpfe ab; die Abnahme erneuert sie.
