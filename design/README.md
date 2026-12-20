# TW-ERP Designsystem

TW-ERP ist ein ERP für Lohnfertiger in Zerspanung, Schweißen und Blechbearbeitung, mit der Kalkulation im Zentrum. Die Oberfläche folgt der Arbeitsweise von SAP: eine dunkle Shell-Kopfleiste, Objektseiten im Fiori-Stil, dichte Tabellen und Transaktionscodes. Sie ist davon inspiriert, trägt aber kein SAP-Logo, keine SAP-Namen und keine SAP-Farben 1:1.

Das System hat zwei Dichten für zwei Orte:

- **Büro (kompakt):** Kalkulation, Vertrieb, Arbeitsvorbereitung. Maus und Tastatur, viele Daten auf einem Bildschirm, Zeilenhöhe `--control-compact` (28px).
- **Werkstatt (Touch):** Werker-Terminal an Laser, CNC und Schweißplatz. Große Ziele für Handschuhe, wenige Entscheidungen je Bildschirm, Mindesthöhe `--touch-target` (56px).

Beide nutzen dieselben Farben und Komponentenregeln; nur Schriftgrößen und Höhen wechseln.

## Grundsätze

1. **Der Rechenweg ist sichtbar.** Jeder Preis, jede Zeit und jeder Zuschlag lässt sich ohne Suchen nachvollziehen. Ergebnisse stehen nie allein: `CalcSchema` zeigt Basis, Satz und Betrag.
2. **Dichte vor Luft im Büro.** Ein Kalkulator vergleicht Zahlen. Tabellen zeigen viel, Abstände folgen dem 4px-Raster (`--space-1` bis `--space-7`).
3. **Tastatur zuerst.** Alles ist ohne Maus bedienbar, Transaktionscodes öffnen Anwendungen direkt.
4. **Farbe bedeutet Status.** `--accent` ist die einzige Schmuckfarbe. Grün, Orange und Rot tragen immer eine Bedeutung und erscheinen nie ohne Text.
5. **In der Werkstatt zählt der Daumen.** Eine Hauptaktion je Bildschirm, große Knöpfe, keine Texteingabe, wo ein Scan oder eine Auswahl reicht.

## Sprache und Texte

- **Deutsch, sachlich, ohne Anrede.** Knöpfe und Menüs im Infinitiv: „Angebot anlegen“, „Kalkulation freigeben“, „Fertig melden“. Kein „Bitte“, kein Ausrufezeichen.
- **Fachbegriffe der Branche** verwenden, so wie Kalkulatoren und Werker sie sagen: Rüstzeit, Stückzeit, Losgröße, Schachtelplan, Restblech, Charge, WPS. Keine Anglizismen, wo es ein deutsches Wort gibt (nicht „Job“, sondern „Auftrag“).
- **Meldungen:** erst die Sache, dann was zu tun ist. „Losgröße muss größer 0 sein.“ statt „Ungültige Eingabe“. Fehler nennen das Feld.
- **Belegnummern** in Monoschrift (`--font-mono`): AN-2026-0418, KA-2026-0418, SP-2026-1188.

## Zahlen, Datum, Einheiten

- Deutsches Format: **1.234,56**. Beträge mit geschütztem Leerzeichen vor der Währung: 25,03 €. Im Code: `TwErp.formatNumber` und `TwErp.formatCurrency`.
- Zahlen stehen **rechtsbündig** und mit Tabellenziffern (`font-variant-numeric: tabular-nums` ist im ganzen System gesetzt), damit Kommas untereinander stehen.
- Einheit **im Feld** oder im Spaltenkopf, nie in jeder Zelle wiederholt: „Stückzeit min“, „Stundensatz €/h“.
- Datum TT.MM.JJJJ (20.12.2026), Uhrzeit HH:MM. Zeiten in der Kalkulation in Minuten mit zwei Nachkommastellen, am Terminal in h:mm.
- Beträge je Stück mit zwei, Sätze in Prozent mit einer Nachkommastelle.

## Farben

| Token | Rolle |
| --- | --- |
| `--shell`, `--on-shell` | Kopfleiste, immer dunkel |
| `--page`, `--surface`, `--surface-alt` | Seite, Karten und Tabellen, Tabellenkopf und berechnete Felder |
| `--ink`, `--ink-muted` | Haupttext, Beschriftungen und Einheiten |
| `--line`, `--control-line` | Trennlinien; Ränder von Feldern und Knöpfen (3:1) |
| `--accent` | Hauptaktion, Links, aktiver Reiter, Fokus, Status Information |
| `--positive`, `--warning`, `--negative`, `--neutral` | Status; jeweils mit `-soft` für helle Hintergründe und `on-` für Text auf der vollen Farbe |

Statusfarben sind fest vergeben und gelten in Büro und Werkstatt gleich: neutral = angelegt oder Rüsten, information = in Arbeit, positive = fertig oder freigegeben, warning = Aufmerksamkeit oder unterbrochen, negative = Fehler oder Störung. Alle Text-Flächen-Paare erreichen 4,5:1 in Hell und Dunkel; Feldränder und Fokus 3:1.

Das dunkle Thema ist für Leitstände und Hallen mit wenig Licht gedacht. Die Werkstatt-Terminals starten hell, weil Hallen meist hell beleuchtet sind.

## Schrift

**IBM Plex Sans** für alles, **IBM Plex Mono** für Transaktionscodes, Belegnummern und Formeln. Beide stehen unter der SIL Open Font License und dürfen mit dem Produkt ausgeliefert werden. Für den Einzelplatz ohne Internet liegen die Schriftdateien später im Installer; bis dahin lädt `bundle.css` sie von Google Fonts.

| Stil | Größe | Wofür |
| --- | --- | --- |
| `title-l` | 20/28, 600 | Titel der Objektseite |
| `title-m` | 16/24, 600 | Abschnitt, Kartenkopf |
| `body` / `body-strong` | 14/20 | Text, Feldwerte, Knöpfe; Zwischensummen |
| `table` | 13/18 | Tabellenzellen |
| `label` / `caption` | 12/16 | Feldbeschriftung, Tabellenkopf; Hilfetexte |
| `figure` | 24/28, 600 | Kennzahlen im Objektkopf |
| `touch-title` … `touch-number` | 18 bis 32 | Werker-Terminal; nichts unter 18px |

## Layout-Muster

- **Launchpad:** Shell, darunter Kachelgruppen nach Arbeitsbereich (`Tile`), unten die persönliche Arbeitsliste als `DataTable`.
- **Objektseite:** `ObjectHeader` mit zwei bis vier Kennzahlen, darunter `Tabs`, je Reiter Karten mit Formularen und Tabellen. Die Hauptaktion oben rechts im Kopf.
- **Liste:** Filterzeile, Werkzeugleiste mit transparenten Knöpfen, `DataTable` über die volle Breite, Summenzeile unten.
- **Werker-Terminal:** Kopf in `--shell` mit Arbeitsplatz, Status und Benutzer; links der Arbeitsvorrat, Mitte Schachtelplan, Zeichnung oder Arbeitsanweisung, rechts die `TouchAction`-Spalte und Zähler.
- **Klassische Ansicht:** Für Umsteiger aus SAP GUI gibt es eine dichte Variante der Objektseite mit Menüleiste und Werkzeugleiste. Sie nutzt dieselben Tokens.

## Tastatur

| Taste | Wirkung |
| --- | --- |
| `Strg+S` | Sichern |
| `F3` | Zurück |
| `F4` | Wertehilfe zum Feld |
| `F8` | Ausführen (Liste, Neu kalkulieren) |
| `Strg+F` | Suche in der Shell |
| `/n` + Code, Enter | Anwendung öffnen, z. B. `/nKA01` Kalkulation anlegen |

Knöpfe mit Kürzel zeigen es an (`Button` mit `shortcut`). Der Fokus ist immer sichtbar: 2px Ring in `--focus` mit 1px Abstand.

## Ikonografie

Symbole kommen aus dem Satz der UI5 Web Components (`@ui5/webcomponents-icons`, Apache-2.0), einfarbig in der Textfarbe, 16px im Büro und 24px in der Werkstatt. Ein Symbol steht nie allein für eine Aktion ohne Beschriftung, außer bei allgemein bekannten (Suche, Schließen, Drucken), und hat dann einen Tooltip. Ein Logo gibt es noch nicht: der Produktname steht in Plex Sans 700 in der Shell.

## Umsetzung mit UI5 Web Components

Die Anwendung baut auf den UI5 Web Components auf (React-Wrapper, Apache-2.0). Ihr Erscheinungsbild wird über deren CSS-Parameter auf diese Tokens gelegt, zum Beispiel:

| UI5-Parameter | Token |
| --- | --- |
| `--sapBrandColor`, `--sapButton_Emphasized_Background` | `--accent` |
| `--sapShellColor` | `--shell` |
| `--sapBackgroundColor` | `--page` |
| `--sapBaseColor`, `--sapList_Background` | `--surface` |
| `--sapTextColor` | `--ink` |
| `--sapContent_LabelColor` | `--ink-muted` |
| `--sapPositiveColor`, `--sapCriticalColor`, `--sapNegativeColor`, `--sapNeutralColor` | `--positive`, `--warning`, `--negative`, `--neutral` |
| `--sapFontFamily` | `--font-sans` |

Die Komponenten in diesem System (`window.TwErp`) sind die Referenz für Aussehen und Verhalten. Im Produkt werden sie, wo es passt, durch die entsprechenden UI5-Komponenten mit diesem Mapping ersetzt; eigene Komponenten bleiben für das, was UI5 nicht hat: `CalcSchema`, `TouchAction` und das Werker-Terminal.

## Barrierefreiheit

- Kontrast 4,5:1 für Text, 3:1 für Feldränder, Fokus und Symbole, in beiden Themen.
- Status nie nur über Farbe: Badges haben Text, Touch-Knöpfe einen Füllpunkt.
- Alle Bedienelemente mit Tastatur erreichbar; Tabellenzeilen per Tab und Enter auswählbar.
- Bewegung nur als kurzer Übergang und abgeschaltet bei „Bewegung reduzieren“.
