# Welle 9: Funde der Testrunde zu 2026.12.25

Behoben auf `welle9/funde`. Keine Migration; bereits ausgegebene Belege bleiben unverändert.

| Fund | Ursache | Jetzt |
|---|---|---|
| 1 Toleranz wandert mit | `neuerZuschnitt` kopierte auch Toleranzen, Kanten und Regenerat-Vorgabe | Übernommen werden Werkstoff, Sorte, Farbe, Dicke und Oberfläche. Wechselt die Oberfläche, fällt eine Sondertoleranz weg und die Position sagt es. Pressblank mit engerer Toleranz lehnen VK33 und VA22 ab |
| 2 Bruchteile von Stück | nur beim Sichern des Angebots geprüft | eine Regel, `Einheiten.Genauigkeit`, für Angebot, Bestellung und Preisauskunft |
| 3 Zwei Versionen bestellt | jede Version prüfte nur sich selbst | eine Bestellung je Angebotsnummer; neuere Version und doppelte Bestellnummer verlangen eine Bestätigung |
| 4 Größere Menge | nur kleinere Mengen fragten nach dem Listenpreis | größere ebenso, alter und neuer Preis stehen da |
| 5 Vereinbarung verdrängt | nur ein Hinweistext | Vergleich je Menge, Warnung bei „teurer“, Bestätigung auch am Server |
| 6 Einheit der Lagerplatte | Verkaufseinheit des Artikels überschrieb die Vorgabe | Platten beginnen in Stück (VA22 und VK33); zur Wahl stehen nur Einheiten des Artikels; der Wechsel rechnet die Menge sichtbar um |
| 7 Zuschnitt größer als die Platte | nur Hinweis | Ausgeben gesperrt, auch mit Preis von Hand; Ausweg: anderes Maß, andere Platte oder bewusst eine freie Position |
| 8 bis 13, PDF | siehe Commits | umgesetzt |

## Entscheidungen

- Zwischen zwei angebotenen Mengen bleibt der Preis der erreichten Stufe, weil der Beleg ihn so zusagt. Der Listenpreis gilt nur unter der kleinsten und über der größten Menge.
- Mehr als angeboten wird je Stück nie teurer. Gibt es keinen Listenpreis, bleibt der angebotene, mit Bestätigung.
- Eine Bestellung lässt sich immer wieder öffnen, auch wenn es eine neuere Version gibt; diese gilt dann.
- Eine Alternative übernimmt weiter alle Angaben ihrer Hauptposition: Sie ist dieselbe Ware mit einer Änderung.
- Im Kopffeld führt ein Suchwort ohne Treffer in die Listen Partner und Artikel, soweit der Benutzer sie öffnen darf.

## Bildvorlagen, die abweichen (nicht erneuert)

- `angebot-abschluss-bestellt-light`, `-dark`: „Preise vereinbaren …“ fehlt, weil die Position keinen Artikel hat.
- `angebot-entwurf-1280`, `angebot-staffel-1280`, `angebot-zuschnitt-1280`, `angebot-toleranz-1280`, `angebot-anzeigen-1280`: Bezeichnung und Herkunft brechen um, statt in die Menge zu laufen.
