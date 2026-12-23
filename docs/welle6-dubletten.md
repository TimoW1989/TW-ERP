# Welle 6: Artikeldubletten

Stand 23.12.2026, Zweig `welle6/dubletten` auf v2026.12.21. Regeln und Endpunkte: `ENTWICKLUNG.md` „Dubletten“, Tests: `TESTSTRATEGIE.md`.

## Was gebaut ist

- **Zwei Stufen** (`Domain/Artikeldubletten.cs`), jede mit Begründung.
  - Sicher: gleiche Art, Werkstoff, Sorte, Farbe, Oberfläche und Maße; gleiche Hersteller-Teilenummer, wenn die Hersteller nicht verschieden sind; gleiche Zeichnung
    ohne Kunde. Dieselbe Zeichnung beim selben Kunden bleibt gesperrt.
  - Wahrscheinlich: Bezeichnung oder Teilenummer anders geschrieben, Länge und Breite einer Platte vertauscht, Zeichnungsnummer mit anderen Trennzeichen oder angehängtem Index,
    Maße nur in der Bezeichnung, gleiche Zeichnung bei einem anderen Kunden.
- **Anlegen (MM01), Ändern (MM02), Freigabe (MM05):** Ein sicherer Treffer hält an, auch auf dem Server (400 an `dublettengrund`). Entweder den vorhandenen verwenden, die Eingaben gehen mit
  und zurück, oder einen Grund angeben; er steht am Artikel und im Protokoll. Gesperrte mit Nachfolger führen zum Nachfolger. Zwei gleichzeitige Anlagen laufen nacheinander.
- **Vorartikel erfassen, Teileliste, ausgelesene Zeichnungen:** Warnung je Zeile mit „verwenden“, darüber „Alle n vorhandenen verwenden“; auch gleiche Teile in derselben Liste. Ohne Dublette
  kommt keine Eingabe dazu.
- **MM07 „Mögliche Dubletten prüfen“** (Recht `material.dublette.pruefen`: Administrator, Arbeitsvorbereitung): Gruppen mit Begründung; je Paar „gilt“ (sperrt den anderen, vorher mit
  Verwendung) oder „Kein Duplikat“ mit Grund. Die Entscheidung gilt, bis sich an einem der beiden ein Merkmal ändert. Zusammengelegt wird nie.

## Treffer und Fehlalarme

| Liste | Paare | Dubletten | gefunden | in der richtigen Stufe | verschieden | Fehlalarme |
|---|---|---|---|---|---|---|
| Eigene, zusammen mit der Regel geschrieben | 79 | 50 | 48 | 48 | 29 | 1 (gewollt: gleiche Zeichnung bei zwei Kunden) |
| Zweite, ohne Kenntnis der Regel geschrieben, erster Lauf | 80 | 45 | 39 | 30 | 35 | 0 |
| Zweite nach zwei Anpassungen der Regel | 80 | 45 | 40 | 38 | 35 | 0 |

Ehrlich ist nur der erste Lauf der zweiten Liste: 39 von 45 (87 %). Danach ist auch diese Liste nicht mehr unabhängig. Alle Beispiele sind erfunden; echte Stammdaten sind ungeprüft.
Nicht gefunden werden Tippfehler, Abkürzungen und andere Wörter für dasselbe Teil. Sichere Fehlalarme gab es keine.

## Gemessen (50.000 Artikel, Entwicklungsrechner, Release)

| Vorgang | Median | 95 % |
|---|---|---|
| Vorschau bei der Eingabe: Platte / Kaufteil / Zeichnungsteil | 17 / 16 / 16 ms | 34 / 29 / 23 ms |
| dieselbe, während die Paare im Hintergrund gerechnet werden | 17 / 17 / 16 ms | 32 / 31 / 24 ms |
| MM07 mit 3.001 Gruppen: erste Seite / Suche / hintere Seite | 64 / 51 / 70 ms | 93 / 71 / 105 ms |
| Artikel anlegen | 46 ms | 77 ms |
| Teileliste mit 200 Zeilen prüfen (nur 5 Läufe) | 148 ms | höchstens 310 ms |

Die Vorschau ist nacheinander gemessen, nicht mit vielen Benutzern zugleich. **Erster Start nach dem Update:** Der Host schreibt die Schlüssel aller Artikel, bevor er bereit ist. Bei 50.000 Artikeln
war er nach 49 s bereit, bei einem späteren Start mit nur 3.060 neuen nach 14 s; das Schreiben kostet also einmalig rund 35 s. Die Paare folgen im Hintergrund (etwa eine halbe Minute); MM07 zeigt solange, wie viele fehlen.

## Durchgespielt, Eingaben gezählt (Felder, Tasten, Klicks samt Aufruf)

| Weg | ohne Dublette | vorhandenen verwenden | mit Grund trotzdem anlegen |
|---|---|---|---|
| `demo.av`, Handelsware in MM01 | 5 | 5 | 7 |
| `demo.vertrieb`, Teileliste in KA21 | 4 | 5 (eine für alle Zeilen) | – |

`demo.vertrieb` hat MM07 nicht. Mit Grund angelegte Paare stehen nicht mehr unter „Offen“.

## Annahmen

1. Vertauschte Länge und Breite ist nur wahrscheinlich, weil die Walz- oder Pressrichtung zählen kann. Eine abweichende eigene Dichte macht keinen anderen Artikel.
2. Unterschiedliche Trennzeichen in der Hersteller-Teilenummer: nur wahrscheinlich.
3. Der Grund gilt für die Treffer, die der Benutzer gesehen hat; kommt inzwischen ein weiterer dazu, fragt der Server neu.
4. Alte Dubletten im Bestand halten Änderungen an anderen Feldern nicht auf; gefragt wird nur bei neu entstandenen.
5. Archivierte Artikel warnen nur. Angezeigt werden höchstens fünf Treffer je Artikel; in einer Gruppe vieler gleicher Artikel stehen deshalb nicht alle Paare.
6. MM07 ersetzt nur innerhalb derselben Artikelart und keinen freigegebenen durch einen nicht freigegebenen Artikel.
7. Mitgenommene Eingaben leben nur, solange die Seite offen ist.

## Funde

- Mit `&&` über viele Schlüssel las PostgreSQL die ganze Tabelle, und die Warteliste des GIN-Index (`fastupdate`) bremste jede Suche nach einem Massenlauf: 95 % lagen bei 191 ms, der
  Hintergrundlauf brauchte Minuten. Jetzt ein Griff je Schlüssel und Index ohne Warteliste.
- Ein Kaufteil in der Baugruppe lässt sich dort nur auswählen, nicht anlegen; eine Prüfung ist nicht nötig.
- Nach dem Umstellen der Teileliste stand der Fokus nirgends; er steht jetzt auf dem Übernehmen.

## Ungeprüft

- Echte Stammdaten; viele Benutzer gleichzeitig (die Vorschau ist nacheinander gemessen).
- Dass die Demodaten untereinander keine sicheren Dubletten haben, prüft der Datenbanktest nur für einen Teil der Artikel.
- Nicht betroffene E2E- und Visual-Dateien (Vollprüfung bei der Freigabe).
