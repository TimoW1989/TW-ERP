# Teststrategie TW-ERP

**Regel: Jedes Akzeptanzkriterium braucht einen Test.** Ein Kriterium gilt erst als erfüllt, wenn ein Test es prüft (Unit, E2E, a11y oder Visual) und dieser Test grün ist.

Alle Befehle an der Wurzel `D:\TW-ERP`. `dotnet` kommt aus dem PATH. Die Skriptnamen sind ein Vertrag: die CI ruft sie so auf.

| Stufe | Befehl | Was | Wann |
| --- | --- | --- | --- |
| Typprüfung | `npm run typecheck` | `tsc --noEmit` für `web/`, `e2e/` und die Konfigurationen | jede Änderung, CI |
| Lint | `npm run lint` | ESLint (typescript-eslint, react-hooks, `--max-warnings 0`), danach `tools/lint-design.mjs`: keine festen Farben, Abstände/Radien/Schriftgrößen nur über Tokens oder 0, nur bekannte Tokens (CSS in `web/src/styles`, `style`-Attribute in TSX; `tokens.css` ausgenommen) | jede Änderung, CI |
| Kontrast | `npm run contrast` | WCAG-Kontrast aller Text-Flächen-Paare aus `design/tokens.json` in Hell und Dunkel (Text 4,5:1, Feldrand und Fokus 3:1); Exit 1 bei Verstoß | Änderung an Tokens, CI |
| Unit | `npm test` | Vitest: `web/src/**/*.test.ts(x)` (jsdom per Kopfzeile) und `tools/**/*.test.mjs`; TZ Europe/Berlin; Eigenschaftstests mit fast-check | jede Änderung, CI |
| Abdeckung | `npm run coverage` | Vitest mit v8, Bericht in `coverage/`, keine Schwellen | bei Bedarf |
| Mutation | `npm run test:mutation` | Stryker auf `web/src/lib/**`, Bericht in `reports/mutation/` | vor Freigaben, bei Änderungen an `lib/` |
| Build | `npm run build` | Tokens erzeugen, Vite baut nach `src/Host/TwErp.Host/wwwroot` | vor E2E/Visual |
| E2E + a11y | `npm run test:e2e` (`test:e2e:nobuild` ohne Build) | Playwright/Chromium gegen den echten .NET-Host (startet selbst, lokal wird ein laufender Host auf 5080 wiederverwendet), 1707×960, 4 Worker, 1 Retry; jeder Test scheitert bei Konsolen- oder Seitenfehlern. `e2e/a11y.spec.ts`: axe auf Launchpad, Kalkulation (Beispiel und leer), Kalkulationsliste, Kalkulation bearbeiten, Arbeitsplatzliste, Arbeitsplatz (ändern und anlegen), Betriebskalender und Gruppen/Schichtmodelle in Hell und Dunkel, critical/serious scheitern. Tests mit Datenbank (`e2e/arbeitsplaetze.spec.ts`, `e2e/kalkulationen.spec.ts`, a11y der gespeicherten Daten) überspringen sich, wenn die API 503 meldet; sie legen eigene Arbeitsplätze mit eindeutiger Nummer an und löschen sie wieder. Port über `TW_E2E_PORT` änderbar | jede Änderung an Oberfläche oder API, CI |
| Visual | `npm run test:visual` (`test:visual:update` erneuert Baselines) | `toHaveScreenshot` (maxDiffPixels 200, threshold 0.2) für Launchpad, Kalkulation (Beispiel), Kalkulationsliste, Kalkulation bearbeiten (Demo Konsole und Distanzbuchse), Arbeitsplatzliste und Arbeitsplatz 3101 (Demo vorher zurückgesetzt, Uhr fest auf 24.03.2027, Änderungsdatum maskiert) in Hell und Dunkel; Baselines `e2e/visual/__screenshots__/*-win32.png`, unter Windows erzeugt und eingecheckt | Änderung am Aussehen; nach gewollter Änderung `:update` und Bilder prüfen |
| Gesamt | `npm run test:all` | einmal bauen, dann `dotnet test TwErp.slnx -c Release`, E2E und Visual; Abbruch bei Rot (`-- --alles` macht weiter), Zusammenfassung mit Testzahlen | vor dem Einchecken größerer Änderungen |
| Prüfung in Teilen | Workflow „Prüfung“ (`.github/workflows/pruefung.yml`), nachts auf `main`, von Hand oder bei Push auf `pruefung/**` | alles außer Bildern, auf sechzehn Läufern nebeneinander (mit Bildvergleich achtzehn; zwanzig sind zugleich erlaubt); siehe [unten](#prüfung-in-teilen) | vor dem Zusammenführen |
| Uhrentests | Workflow „Uhrentests“ (`.github/workflows/uhr.yml`), nachts, von Hand oder bei Push auf `pruefung/uhr-**` | .NET-Tests, Datenbanktests und E2E an sechs heiklen Tagen; siehe [unten](#prüfung-in-teilen) | nach Änderungen an Fristen und Terminen; sonst nachts |
| macOS | Workflow „Entwicklung unter macOS“ (`.github/workflows/mac.yml`), wöchentlich, von Hand oder bei Push auf `pruefung/mac-**` | Build, Web, alle .NET-Tests, Datenbanktests, E2E und der Selbsttest des Leseprozesses auf einem Mac; überspringen darf sich nur, was Windows oder Linux braucht (`tools/pruefung.mjs macos`). Zählt nicht zu „Prüfung vollständig“; was ein Mac nicht prüfen kann, steht in [ENTWICKLUNG.md](ENTWICKLUNG.md#entwicklung-unter-macos) | nach Änderungen am Leseprozess, an Skripten und Werkzeugen |
| Server | Workflow „Server“ (`.github/workflows/server.yml`), nachts, von Hand oder bei Push auf `pruefung/server-**` | Einrichtung, Neustart, HTTPS, Sicherung, Umzug von Windows, Update und öffentliches Zertifikat (eigener Namensserver und Zertifikatsdienst in der Maschine) auf echten Linux-Maschinen: Debian 13 als Container und als VM, Ubuntu 24.04 (`tools/servertest.mjs`) | nach Änderungen an `twerp-betrieb`, Units, Rechten, Leseschutz; sonst nachts |

Einmalig nach `npm ci`: `npx playwright install chromium`.

## Prüfung in Teilen

`.github/workflows/pruefung.yml` prüft einen Stand vollständig auf Läufern von GitHub: Format, Build und Schwachstellen, die Webstufen, alle .NET-Tests ohne Datenbank (2 Teile),
unter Windows die Testprojekte Betrieb und Dms, das Paket win-x64 und den Rauchtest, die Datenbanktests mit PostgreSQL 18 und einer Rolle ohne besondere Rechte (4 Teile) und E2E samt axe (6 Teile). Aufgeteilt und gezählt wird in `tools/pruefung.mjs`:

- **Aufteilung:** Datenbanktests nach Klassen, E2E nach Dateien (nur `a11y.spec.ts` je Ansicht), .NET nach Projekten. Neues läuft ohne Eintrag irgendwo mit. Damit die Teile gleich lange dauern, stehen gemessene
  Sekunden in `tools/pruefdauer.json`; „Prüfung vollständig“ druckt sie bei jedem Lauf neu. Von Hand übernehmen, wenn die Teile auseinanderlaufen.
- **Wackler:** Ein Test, der erst im Neuversuch grün wird, steht mit Überschrift oben in der Zusammenfassung und als Warnung am Lauf. Die Spur des roten Versuchs liegt als `spuren-e2e-…` dabei. Er ist ein Fehler, dessen Ursache
  noch fehlt, kein Erfolg.
- **axe:** Jede Ansicht wird einmal geöffnet und hell und nach dem Umschalten dunkel geprüft. Beide Schemata hinterlassen einen Vermerk; fehlt einer, ist die Prüfung rot.
- **Kein Test fällt heraus:** Jeder Teil legt die Liste aller Tests neben sein Ergebnis. „Prüfung vollständig“ vergleicht beides und ist rot, wenn ein Test fehlt, doppelt oder rot ist oder
  sich übersprungen hat, wenn ein Testprojekt in keinem Teil vorkommt oder ein Teil nicht grün ist. Nur dieses Ergebnis zählt.
- **Zwei Systeme:** Betrieb und Dms (`WINDOWS`) laufen unter Linux und Windows, gezählt wird je System. Überspringen darf sich dort nur ein Test, der auf dem anderen System ganz grün war; die
  Zusammenfassung nennt diese Klassen. In allen übrigen Projekten ist jeder übersprungene Test ein Fehler. Ein Test, der auf dem falschen System still endet, zählte als grün; das verhindert `tools/pruefung.test.mjs`.
- **Bildvergleich** in 3 Teilen, sobald Vorlagen aus dem Container eingecheckt sind (`*-container.png`). Bis dahin steht er als übersprungen da, die Zusammenfassung sagt es, und er läuft am Arbeitsplatz gegen die Vorlagen von Windows.
  Umstellen: [ENTWICKLUNG.md](ENTWICKLUNG.md#bildvorlagen-von-github).
- **Laden aus dem Netz** (Code, npm, Browser) hat eine kurze Frist und einen Neuversuch (`tools/netz.sh`). Systempakete lädt für den Browser niemand nach: Der Läufer bringt die nötigen mit.

Den Rest am Arbeitsplatz erledigen `npm run test:all -- --github` und `freigabe.ps1 -Nachweis github`. Beide verlangen einen grünen Lauf für genau diesen Commit bei unverändertem Arbeitsordner.

**Laufzeit:** Kein Test darf an feste Sekunden oder das Tempo des Rechners gebunden sein. Wer Aufwand prüft, misst im selben Lauf eine kleinere Menge mit, so oft, dass beides etwa gleich lang
dauert, und vergleicht das Verhältnis; bei Rot bis zu dreimal (`tests/Laufzeitvergleich.cs`).

**Datum:** Kein Test darf an einem bestimmten Tag ausfallen. Wer ein festes Datum braucht, stellt auch die Uhr fest (`TimeProvider`, `page.clock`) und gibt jedes Datum an, das der Server sonst von heute nähme, etwa den Eingang
zu einer festen Frist. Sonst rechnet er von heute aus. Der Workflow „Uhrentests“ (`uhr.yml`, nachts und von Hand) lässt dafür
alle Tests außer axe und Bildern an sechs Tagen laufen: 31.12., 02.01., 29.02., ein Samstag, Umstellung auf Sommerzeit während des Laufs und um 0:05 Uhr, wenn in UTC noch gestern ist. Host, Tests, Browser und Datenbank gehen gleich weit vor (`tools/uhr.mjs`), und
vor den Tests wird das nachgesehen: Geht nur eine Uhr falsch, sind die Tests aus dem falschen Grund rot.
Dass „heute“ überall nach deutscher Uhr bestimmt wird, sichern `KalendertagTests` (Quelltext), `ZeitgrenzenTests` (Regel) und `KalendertagDatenbankTests` (Rechner in UTC, Stichtag einer Kalkulation).

## Akzeptanzkriterien der ersten Oberfläche und ihre Tests

| Kriterium | Test |
| --- | --- |
| Startseite zeigt Mandant und DEMO-Kennzeichen | `e2e/app.spec.ts` „lädt mit Mandant und DEMO-Kennzeichen“ |
| „+“ an der Kachel öffnet eine neue Kalkulation | „„+“ an der Kachel öffnet eine neue Kalkulation“ |
| `/nKA01` im Transaktionscode-Feld | „Transaktionscode /nKA01 …“, `router.test.ts` |
| Losgröße 50 → 25,03 €, 1 → höherer Preis, 0 → Meldung des Servers | `e2e/app.spec.ts` (Kalkulation), `api.test.ts` |
| Zahlen deutsch (1.234,56 €) | `format.test.ts` (inkl. fast-check) |
| Kalkulationsschema mit Rechenweg, Zwischensummen, Ergebnis | `CalcSchema.test.tsx` |
| Hell/Dunkel umschaltbar und gemerkt | „Theme-Umschalter …“, `theme.test.ts` |
| Verzeichnis der Startseite: Eine Gruppe ab sechs Zeilen steht nur dann auf zwei Spalten (Überschrift mit „weiter“), wenn sonst keine Zeile Reserve bleibt; drei weitere Funktionen passen noch | `funktionen.test.ts`, `e2e/startseite.spec.ts` |
| Startseite je Rolle (B13): genau das Erlaubte, „Heute“ und „Häufig“ ohne Scrollen von 400 bis 2000 px, alles ab 1707×960, gleiche Breite, keine gekürzten Namen; mindestens eine Zeile Reserve für jede Rolle bei 1707×960 mit Maus und Finger und bei 1366×768 mit Maus | `e2e/startseite.spec.ts` „Startseite als …“ |
| Recht im Betrieb entzogen: Funktion, Zahl und Vorschlag verschwinden ohne Neuladen, kein bleibender Ladefehler | `LaunchpadPage.test.tsx`, `api.test.ts`, `e2e/startseite.spec.ts` „Selbst gebaute Rolle …“ |
| Benutzerwechsel am selben Gerät: Startseite statt Beleg des Vorgängers, eigenes „Zuletzt“ und „Einrichten“ | `tabstand.test.ts`, `e2e/anmeldung.spec.ts` „Nächster Benutzer …“ |
| Befehlsfeld: Fußzeile und Ansage sagen, was Enter tut; gewählter Vorschlag bleibt im niedrigen Fenster im Bild | `befehl.test.ts`, `Befehlsfeld.test.tsx`, `e2e/befehlsfeld.spec.ts` |
| Startseite: nichts springt beim Laden (Maus und Touch), „Einrichten“ bleibt offen, Fehlerzustand, Tastatur, Ziele ab 44 px in der Werkstatt | `e2e/startseite.spec.ts`, `LaunchpadPage.test.tsx` |
| Befehlsfeld: Funktionen nach Namen, nur Erlaubtes; Kürzel, Nummer, `/n…` und Scan (Zeichen und Enter in einem Zug) gehen an der Vorschlagsliste vorbei | `funktionen.test.ts`, `Befehlsfeld.test.tsx`, `e2e/befehlsfeld.spec.ts` |
| Funktionskatalog vollständig, Rechte je Funktion gegen eine von Hand gepflegte Tabelle | `funktionen.test.ts` |
| Barrierefreiheit, Kontrast | `e2e/a11y.spec.ts`, `npm run contrast` |
| Nur Tokens im eigenen CSS | `npm run lint` (`tools/lint-design.test.mjs`) |

## Akzeptanzkriterien GUI-Rahmen (G1) und ihre Tests

| Kriterium | Test |
| --- | --- |
| Startseite über Haus-Symbol, „TW-ERP“ und Pfadanzeige von jeder Seite, auch per Tastatur; Rückfrage bei ungesicherten Änderungen | `e2e/rahmen.spec.ts` „Startseite von jeder Seite …“ (34 Seiten), „Kopfleiste per Tastatur“ |
| Pfadanzeige: Bereich, Titel, T-Code aus dem Manifest, Nummer bzw. Name statt Id, Anzeige-Code ohne Änderungsrecht, `aria-current` | `pfad.test.ts`, `Rahmen.test.tsx`, `HostApiTests` „Ich_nennt_Transaktionen…“, `e2e/rahmen.spec.ts` |
| Auswahlliste hell auf hell und dunkel auf dunkel: gemessene Hintergrundfarbe gleich der Karte, Schrift mit Abstand | `e2e/rahmen.spec.ts` „Arbeitsplatz im Arbeitsgang: Farben …“ |
| Auswahlliste: Filter mit gemeinsamer Suchlogik, Pfeile, Pos1, Ende, Enter, Esc, Tab, Gruppen, leere Auswahl, gesperrt, ungültig, freier Text | `Auswahlliste.test.tsx`, `e2e/rahmen.spec.ts` |
| Nichts abgeschnitten: Liste im Fenster, über Karten- und Dialogrand hinaus; Touch 44 px | `Auswahlliste.test.tsx` (`klappenlage`), `e2e/rahmen.spec.ts` (Maus, Detaildialog, Touch) |
| Satz €/h in der Auswahl nur mit Recht | `e2e/rahmen.spec.ts` „ohne Recht auf Sätze …“ (API), `KalkulationArbeitsplatzDatenbankTests` |
| Kein `select`, `datalist`, `confirm`, `prompt`, `alert` in `web/src` | `tools/browser-elemente.test.mjs` |
| Rückfrage: Fokus auf Abbrechen, Esc und Seitenwechsel = nein, Pflichttext | `Rahmen.test.tsx`, E2E Löschen je Modul, `e2e/material.spec.ts` (Sperrgrund) |
| „Zuletzt bearbeitet“: je Benutzer und Mandant, höchstens sechs (schmale Karte drei), ohne gelöschte und nicht erlaubte, keine Bezeichnungen im Browser | `zuletzt.test.ts`, `e2e/rahmen.spec.ts` |
| Modultabelle unter System (SM01) | `e2e/app.spec.ts`, `router.test.ts`, `PlattformTests` (T-Codes Manifest = Oberfläche) |
| Trefferzahl, „Filter zurücksetzen“, Enter öffnet den einzigen Treffer | `Rahmen.test.tsx`, `e2e/rahmen.spec.ts` |
| Startfokus, Fokus nach Fehler, CR02 ohne sofortige Meldung, Esc in MSC1 fragt, Anzeigemodus erkennbar, Meldung nach Anlegen/Löschen | `Rahmen.test.tsx`, `e2e/rahmen.spec.ts`, `e2e/chargen.spec.ts` |
| „Geändert am“ nach Mitternacht mit richtigem Tag | `datum.test.ts` (`formatTag`) |
| Barrierefreiheit Hell/Dunkel (offene Liste, Menü, Rückfrage, SM01, nur lesen), Aussehen | `e2e/a11y.spec.ts`, `e2e/visual/rahmen.visual.ts` (1707 und 1280 px) |

In E2E-Tests wählen `waehle(feld, wert)` und `waehleMenue(…)` aus `e2e/fixtures.ts` (statt `selectOption`), `bestaetige(page, titel)` beantwortet Rückfragen.

## Akzeptanzkriterien Kalkulationsseite (G2) und ihre Tests

| Kriterium | Test |
| --- | --- |
| Kein waagerechtes Scrollen, nichts abgeschnitten (Seite, Tabellen, Bezeichnungen) bei 1024, 1280, 1500, 1707 px in Hell und Dunkel, drei Demokalkulationen und KS01; darunter scrollt nur die Tabelle | `e2e/kalkulationsseite.spec.ts` „kein Überlauf …“, „Schmaler als die Tabelle …“ |
| Bei 1280 px: Tabellen am Partner und in den Preisregeln passen in ihre Karte, Platzhalter der Suche, AG-Nummer mit Buchstabe und Maße der Skizzen sind ganz zu lesen | `e2e/abgeschnitten.spec.ts`, `Elementskizze.test.tsx` |
| Zahlen stehen unter ihrem Kopf (rechte Textkante höchstens 1,5 px versetzt) | `e2e/kalkulationsseite.spec.ts` (gemessen je Spalte) |
| „Weitere Angaben“: abweichende Werte in der Zusammenfassung, Fehler klappt auf (auch „braucht das Fertiggewicht“ vom Server) | `Kalkulationskopf.test.tsx`, `kalkulationFormular.test.ts`, `e2e/kalkulationsseite.spec.ts` „fehlende Angabe“ |
| Nebenwerte je Zeile aufklappbar, abweichende von selbst offen bzw. als Text, Fehler klappt auf | `Arbeitsgaenge.test.tsx`, `kalkulationFormular.test.ts`, `e2e/kalkulationsseite.spec.ts` „Aufklappen“ |
| Tastaturfluss: Tab entlang der Eingabe, Enter/Pfeile in der Spalte, Einfg mit Fokus auf dem Arbeitsplatz (auch dazwischen), Entf löscht nur Text, Strg+Entf fragt, F2, Fokus bleibt nach Strg+S | `Arbeitsgaenge.test.tsx`, `kalkulationFormular.test.ts` (fast-check: Nummern eindeutig und aufsteigend), `e2e/kalkulationsseite.spec.ts` „nur Tastatur“, „Einfg mitten …“ |
| Schema: Kurzfassung statt Textblock, voller Rechenweg aufklappbar | `rechenweg.test.ts`, `CalcSchema.test.tsx`, `e2e/kalkulationsseite.spec.ts` |
| Preis und Sichern beim Scrollen sichtbar, Fokus nie unter dem Kopf | `e2e/kalkulationsseite.spec.ts` „Ergebnis und Sichern bleiben …“ |
| Spalten nach Recht (Kalkulator, AV, Vertrieb, Nur lesen), keine leeren Spalten, Aufklappen auch schreibgeschützt | `Arbeitsgaenge.test.tsx`, `e2e/kalkulationsseite.spec.ts` „Rolle …“, `e2e/berechtigungen.spec.ts` |
| Referenzen 25,03 / 202,35 / 217,27 / 29,62 € | `e2e/kalkulationsseite.spec.ts` „Referenzen centgleich“, `ReferenzkalkulationTests` |
| „Rüsten/Laufen teilen“ rechnet gleich, verteilte Teile sperren den Schalter | `KalkulationsschemaEigenschaftsTests` „Ruesten_und_Laufen_geteilt …“, `schema.test.ts` (fast-check), `e2e/kalkulationsseite.spec.ts` |
| Stilllegen nur aktiv, unbenutzt, nicht Vorgabe, mit Recht; danach nicht mehr wählbar | `KalkulationsschemaDatenbankTests` „Stilllegen …“, `e2e/kalkulationsseite.spec.ts` |
| Kalkulationsschemata auf der Startseite nur mit Recht | `funktionen.test.ts`, `e2e/kalkulationsseite.spec.ts` „Rolle …“ |
| Änderungsprotokoll mit fachlichen Bezeichnungen und Einheiten, übersteuerte Sätze je Zeile, neue Kindzeilen ohne leere Felder | `protokoll.test.ts`, `Berechtigungen.test.tsx`, `PaketBDatenbankTests` „Neue_Kindzeile …“, `e2e/kalkulationsseite.spec.ts` „Änderungsprotokoll …“ |
| Barrierefreiheit Hell/Dunkel (auf- und zugeklappt), Aussehen 1707 und 1280 px | `e2e/a11y.spec.ts`, `e2e/visual/kalkulationen.visual.ts` |

## Akzeptanzkriterien Arbeitsplatzstamm (Modul Ressourcen) und ihre Tests

.NET: `tests/TwErp.Ressourcen.Tests` (Domain, FsCheck), `tests/TwErp.Host.Tests/RessourcenHostTests.cs`
(ohne Datenbank), `tests/TwErp.Datenbank.Tests/RessourcenDatenbankTests.cs` (PostgreSQL, Schemapräfix).

| Kriterium | Test |
| --- | --- |
| Kapazität = Schichtstunden ohne Pausen × Plätze × Nutzungsgrad, je Tag auf 2 Stellen gerundet | `KapazitaetsrechnungTests` (Laser 12,75 h/Tag, Rundung 0,505 → 0,51), Eigenschaften in `KapazitaetsEigenschaftsTests` (Summen konsistent, 0–24 h × Plätze, monoton im Nutzungsgrad, doppelte Plätze ≈ doppelte Stunden) |
| Feiertage und Betriebsurlaub ohne Kapazität, Wochen nach ISO 8601 | `KapazitaetsrechnungTests` (Osterwochen 2027: 51 / 51 / 63,75 / 63,75, KW 53/2026), Eigenschaft „Kalendertage 0“, `RessourcenDatenbankTests` (Betriebsurlaub 14 Tage) |
| Schichten über Mitternacht, keine Überschneidung, Pause kürzer als Schicht | `StammdatenRegelnTests`, `RessourcenDatenbankTests` (3-Schicht 112,5 h, Überschneidung → 400) |
| Bundesweite Feiertage mit Ostern | `StammdatenRegelnTests` (2027, Himmelfahrt = 1. Mai 2008), Eigenschaft Ostersonntag 22.3.–25.4., `RessourcenHostTests` (Vorschlag ohne DB) |
| CRUD, doppelte Nummer, Nummer unveränderlich, 409 mit aktueller Version, Löschen in Verwendung → 409, Mandantentrennung, Demo-Reset | `RessourcenDatenbankTests` |
| Ohne Datenbank 503 mit ProblemDetails | `RessourcenHostTests` |
| Liste zeigt die Demo-Arbeitsplätze, Suche und Gruppenfilter | `e2e/arbeitsplaetze.spec.ts`, `Ressourcen.test.tsx` (`filterArbeitsplaetze`) |
| `/nCR01`, `/nCR02 3101`, `/nSCAL`, `/nOP4A` | `e2e/arbeitsplaetze.spec.ts`, `router.test.ts` |
| Anlegen und Sichern (Strg+S), Änderung bleibt nach Neuladen; Als Vorlage kopieren; Sperren/Freigeben | `e2e/arbeitsplaetze.spec.ts` |
| Validierungsfehler am Feld (Nutzungsgrad 150, Pflichtfelder, keine Zahl) | `e2e/arbeitsplaetze.spec.ts` „Validierung“, `arbeitsplatzFormular.test.ts`, `Ressourcen.test.tsx` (`Field`) |
| Gleichzeitige Änderung verständlich (409, Neu laden) | `e2e/arbeitsplaetze.spec.ts` „Konflikt“, `api.test.ts` |
| Kapazitätsvorschau 4 Wochen ab Montag | `e2e/arbeitsplaetze.spec.ts` (Uhr 24.03.2027), `datum.test.ts` (fast-check: Montag, ISO-Rundreise) |
| Betriebsurlaub von–bis eintragen und löschen | `e2e/arbeitsplaetze.spec.ts` „Betriebskalender“, `kalender.test.ts` (Gruppierung) |
| Schichtmodell aus einfacher Eingabe (gleiche Schichten an gewählten Tagen) | `kalender.test.ts` („Schichten“) |
| Barrierefreiheit Hell/Dunkel, Aussehen | `e2e/a11y.spec.ts`, `e2e/visual/arbeitsplaetze.visual.ts` |

## Akzeptanzkriterien Kosten ohne Rückschluss (Welle 11)

| Kriterium | Test |
| --- | --- |
| Rolle × rechnender Endpunkt; Rechnen mit freien Kosten oder freiem Schema nur mit `details.sehen`; jeder Endpunkt, der ohne dieses Recht Eingaben annimmt, ist einzeln entschieden | `RueckschlussHostTests` |
| Ohne `details.sehen` kein Betrag mit mehr als zwei Nachkommastellen in Kalkulation, Liste, Protokoll, Anfrage und Staffel; andere Mengen nur im Bereich der gesicherten | `RueckschlussDatenbankTests`, `e2e/berechtigungen.spec.ts` |

## Akzeptanzkriterien Kalkulation und Verwaltung (Welle 11)

| Kriterium | Test |
|---|---|
| Element größer als das Rohteil: Fehler am Feld, kein Übernehmen; Überlauf und Bearbeitung über die Kante bleiben erlaubt; Gesichertes bleibt ladbar | `RohteilgrenzenTests` |
| Material passt nicht zum Rohteil: Warnung in KA01 und vor der Freigabe | `MaterialpassungTests`, `Ergebnis.test.tsx` |
| Einmalkosten zwischen „umlegen“ und „separat“ gewechselt: Grund und vergleichbare Änderung | `kalkulationsteil.test.ts`, `KalkulationVersionenDatenbankTests` |
| Deaktivieren und neues Startpasswort beenden Sitzungen mit der nächsten Anfrage, auch nach dem Reaktivieren (Prüfabstand 5 min) | `BenutzerDatenbankTests` |
| Arbeitsplatz ohne Stammdatenrecht: Namen statt Kennungen, keine Fehlermeldung; Titel und Pfad „anzeigen“, Startseite ohne „ändern“ | `ArbeitsplatzPage.test.tsx`, `pfad.test.ts`, `funktionen.test.ts` |
| Unbekannte Adresse zeigt „Seite nicht gefunden“ | `router.test.ts`, `Berechtigungen.test.tsx` |
| Detaildialog bei 1280 × 800 ohne Überlauf | `e2e/detailkalkulation.spec.ts` |

## Akzeptanzkriterien Preise, Suche, Belege (Welle 11)

| Kriterium | Test |
|---|---|
| Genaue Nummer zuerst; Enter und Tab wählen weder Gesperrte noch reine Telefontreffer | `Partnerwahl.test.tsx`, `Kundenname.test.tsx`, `auswahlsuche.test.ts` |
| „Preise neu holen“ ohne bisherigen Preis, kein veralteter Grund | `AngebotFundeDatenbankTests` |
| Neue Version aus CSV: „Gültig ab“ Pflicht, abgelöste Versionen und Lücken vor der Freigabe | `PreislisteEinlesenPage.test.tsx`, `preislistenfolgen.test.ts` |
| CSV: eine Meldung je Ursache mit den Zeilen der Datei | `PreisePflegeDatenbankTests` |

## Akzeptanzkriterien Betriebsmittel und Energie (Kern-Datenmodell Paket B2)

| Kriterium | Test |
| --- | --- |
| Energie = Leistung × Zeit mit Einheiten (W/kW × s/min/h → Wh), Dimensionsfehler im Klartext, Überlauf | `LeistungsrechnungTests` (Referenz, FsCheck linear, einheitenunabhängig, monoton) |
| Energiekosten je Stunde: Konzeptbeispiel 6,72 €/h, Preis am Stichtag, vor dem ersten Preis 0 mit Hinweis, Rechenweg, Zerlegung = Summe | `EnergiekostenTests` (inkl. FsCheck), `BetriebsmittelDatenbankTests` „Energiepreise…“ (Laser 5,76 / 6,24 / 7,20 €/h) |
| Fristzustand (30 Tage Vorlauf, Grenzen), einsetzbar, Feldregeln, Kreis-Laufnummer | `BetriebsmittelregelnTests` |
| CRUD mit Nummernkreis BM-NNNNN, von Hand vergebene Nummer zieht nach, Kundeneigentum, 409, Protokoll, Arbeitsplatz mit Betriebsmitteln nicht löschbar, Mandantentrennung | `BetriebsmittelDatenbankTests` |
| Feldrecht Anschaffungswert, Energiepreise und -kosten; Pflege der Preise nur mit `saetze.sehen` | `BetriebsmittelDatenbankTests` (Werker, Nur lesen, Kalkulator), `PaketBDatenbankTests` (generisch alle GET) |
| Verträge `IBetriebsmittelAuskunft`, `IEnergieAuskunft` | `BetriebsmittelDatenbankTests` „Vertraege…“ |
| Auswahllisten ohne Datenbank, 503, Rechte | `RessourcenHostTests`, `SicherheitHostTests` (Werker) |
| CF01–CF03, OP4E, CR02 Energie: Bedienung, nur lesen | `e2e/betriebsmittel.spec.ts`, `router.test.ts`, `betriebsmittel.test.ts` |
| Barrierefreiheit Hell/Dunkel, Aussehen | `e2e/a11y.spec.ts` (CF01, CF02, CF03, OP4E, CR02 Energie), `e2e/visual` (CR02, Launchpad) |

## Akzeptanzkriterien Arbeitsvorbereitung aus der Nutzung (OP4A ändern, CR01 gesperrte, SCAL je Bundesland, CM01)

| Kriterium | Test |
| --- | --- |
| Schichtmodell ändern und umbenennen, wirkt auf die Kapazität der Plätze, 409 mit aktueller Version, doppelter Name → 400, Anzahl betroffener Plätze | `RessourcenDatenbankTests` „Schichtmodell_aendern…“, `schicht.test.ts` (Editorzeilen, fast-check), `api.test.ts`, `e2e/arbeitsvorbereitung.spec.ts` „Schichtmodell ändern“ |
| CR01: gesperrte standardmäßig aus, Schalter mit Zähler | `Ressourcen.test.tsx` (`filterArbeitsplaetze`), `e2e/arbeitsvorbereitung.spec.ts` „Arbeitsplatzliste“, `e2e/arbeitsplaetze.spec.ts` „Sperren und Freigeben“ |
| Landesfeiertage aller 16 Länder (Anzahl 2027, Bayern, Sachsen, BB/HE-Sonntage, Einführungsjahre), Buß- und Bettag, 24./31.12. betriebsfrei, Kürzel | `LandesfeiertageTests` (inkl. Eigenschaft Buß- und Bettag), `RessourcenHostTests` (Vorschlag BY, 400, Länderliste) |
| Feiertage je Bundesland übernehmen, idempotent; Auswahl im Browser gemerkt | `RessourcenDatenbankTests` „Feiertage_Bayern…“, `feiertagsauswahl.test.ts`, `e2e/arbeitsvorbereitung.spec.ts` „Betriebskalender je Bundesland“ |
| CM01: 8 KW ab Montag, Stunden je Platz/Gruppe/Summe passen zusammen, freie Tage je KW, gesperrte nicht enthalten, Belastung leer, Mandantentrennung | `KapazitaetsuebersichtTests` (Demo ab Weihnachten 2026, Bayern, Eigenschaft Summen), `RessourcenDatenbankTests` „Kapazitaetsuebersicht…“, `kapazitaet.test.ts`, `Kapazitaetsuebersicht.test.tsx`, `e2e/arbeitsvorbereitung.spec.ts` „Kapazitätsübersicht“, `router.test.ts` (CM01) |
| Barrierefreiheit Hell/Dunkel, Aussehen | `e2e/a11y.spec.ts` (Kapazitätsübersicht, Schichtmodell ändern), `e2e/visual/kapazitaet.visual.ts` (CM01, SCAL Bayern) |
| Umbenennung `fertigungsplanung` → `ressourcen` (2d): Stand v2026.12.1 zieht beim Migrieren um (Schema, Daten, Historie, Änderungsprotokoll mit Feldrechten), Rechte eigener und mitgelieferter Rollen umgeschrieben ohne Doppel, altes und neues Schema zugleich → Abbruch ohne Datenverlust; frühere Kennung eindeutig und nicht wieder vergeben | `RessourcenUmzugDatenbankTests`, `ModuleCatalogTests` (frühere Kennung) |

## Akzeptanzkriterien Kalkulation mit Arbeitsplätzen (KA01/KA02/KA03) und ihre Tests

| Kriterium | Test |
| --- | --- |
| Kalkulation kennt das Modul Ressourcen nur über `TwErp.Ressourcen.Contracts` | `ModulgrenzenTests` (Kern + Contracts, Vertrag ohne Logik/Persistenz, Implementierung vorhanden) |
| Neuer AG übernimmt den Stammsatz, übersteuerter bleibt, bestehender behält seinen Satz, Arbeitsplatzwechsel → neuer Stammsatz | `ArbeitsplatzzuordnungTests`, `KalkulationArbeitsplatzDatenbankTests` |
| Stammsatz geändert → `abweichung`, Übernahme per Knopf | `ArbeitsplatzzuordnungTests`, `KalkulationArbeitsplatzDatenbankTests`, `kalkulationFormular.test.ts`, `e2e/kalkulationen.spec.ts` „Stammsatz geändert“ |
| Gesperrter Arbeitsplatz: neu 400, bestehend erlaubt mit Warnung; unbekannter 400 | `ArbeitsplatzzuordnungTests`, `KalkulationArbeitsplatzDatenbankTests`, `e2e/kalkulationen.spec.ts` |
| Auswahl nur aktive Plätze mit Satz; ohne Datenbank leer | `KalkulationArbeitsplatzDatenbankTests`, `HostApiTests` |
| Kalkulationsnummer fortlaufend je Mandant, Liste mit HK/VK je Stück, `?nummer=` | `KalkulationArbeitsplatzDatenbankTests`, `Kalkulationen.test.tsx` |
| Demo-Kalkulation verweist auf 3101/3301/3201/4101 (auch alte Demodaten werden nachgetragen) | `ArbeitsplatzzuordnungTests`, `KalkulationArbeitsplatzDatenbankTests`, `HostApiTests` |
| Anlegen mit Arbeitsplatz-Auswahl, Satz vorbelegt, übersteuern, Strg+S, Liste, öffnen, kopieren | `e2e/kalkulationen.spec.ts` |
| 409 verständlich mit „Neu laden“, Löschen mit Bestätigung | `e2e/kalkulationen.spec.ts` „Konflikt und Löschen“ |
| `/nKA02 n`, Links `#/t/KA03`, `?t=KA03` | `e2e/kalkulationen.spec.ts`, `router.test.ts` |
| Barrierefreiheit Hell/Dunkel, Aussehen | `e2e/a11y.spec.ts` (KA01 leer, KA03, KA02, Distanzbuchse mit „genau“), `e2e/visual/kalkulationen.visual.ts` (KA03, KA02 Konsole und Distanzbuchse, Detail) |

## Akzeptanzkriterien Rechenkern (Regelwerk 2, Paket 1) und ihre Tests

| Kriterium | Test |
|---|---|
| Referenz Distanzbuchse je Zeile und Staffel 100/500/1.000/5.000; Konsole 25,03 € (n = 50), 202,35 € (n = 1); Welle | `ReferenzkalkulationTests`, `e2e/app.spec.ts`, `e2e/kalkulationen.spec.ts` „Demo Distanzbuchse“ |
| Preis unabhängig von der Einheit der Menge; Umrechnung und Preis in einem Bruch, Reste geteilter Zahlen kosten keinen Cent. Grenze: `decimal` hat 28 Nachkommastellen, eine Menge von 10⁻¹⁹ m also nur neun Ziffern. Die erlaubte Abweichung ist genau diese halbe letzte Stelle mal Preis; bei üblichen Größen muss der Cent gleich sein | `MengenEigenschaftsTests` (FsCheck), `MengenTests`, `GeldrundungTests`, `KalkulationGrenzfallTests`, `PreisfindungTests` (von Hand gerechnet) |
| Preiseinheit 1/10/100/1.000: Preis je PE auf Cent, Positionswert aus dem gerundeten Preis, `VK(m)` unabhängig von der PE | `RechenkernEigenschaftsTests` (FsCheck), `e2e/app.spec.ts` „Preiseinheit 100“, `CalcSchema.test.tsx` |
| Sätze Maschine/Lohn/Rüstlohn, Bedienanteil; Energie nur mit Schalter am Arbeitsplatz (Stichtag) | `ReferenzkalkulationTests`, `KalkulationArbeitsplatzDatenbankTests` „Energie_getrennt…“, `kalkulationFormular.test.ts` |
| Fremdarbeitsgang Stk/kg/m²/pauschal, Mindestpreis bis zur Grenzmenge, Transport | `ReferenzkalkulationTests`, `RechenkernEigenschaftsTests` (stetig, monoton, ≥ Mindestpreis + Transport), `e2e/app.spec.ts` „Fremdarbeitsgang je kg“ |
| Einmalkosten separat ändern den Stückpreis nicht; umgelegt/amortisiert nie mehr als der Betrag; Vorgaben je Art | `RechenkernEigenschaftsTests`, `kalkulationFormular.test.ts`, `e2e/app.spec.ts` |
| Bedienanteil 1, Energie 0, Summe der Sätze = alter Satz ⇒ Fertigungskosten wie Regelwerk 1 | `RechenkernEigenschaftsTests`, `Regelwerk1Tests` |
| Altbestand: Migration M1–M4, Schnappschuss Regelwerk 1 beim Start, Preis unverändert, Sichern → Regelwerk 2 | `KalkulationAltbestandDatenbankTests` (Stand vor der Migration aufgebaut) |
| Rechenweg je Zeile, Hinweise und Prüfmeldungen (Feld und Arbeitsgang im Text); Mutationstest `Rechenkern.cs` 95 % | `RechenkernRechenwegTests`, Stryker (`dotnet stryker` in `tests/TwErp.Kalkulation.Tests`) |
| Ohne `details.sehen` keine Sätze, HK, Einmalkosten- und Fremdbeträge; Arbeitsplatz bleibt bekannt | `KalkulationAltbestandDatenbankTests` (Vertrieb), `e2e/berechtigungen.spec.ts`, `ArchitekturTests` (Vertragsfelder mit `[Feldrecht]`) |

## Akzeptanzkriterien Kalkulationsschema als Daten (Paket 2) und ihre Tests

| Kriterium | Test |
|---|---|
| STANDARD 1 (auch über die Tabellenform) rechnet bitgleich wie Paket 1; Referenzen 25,03 / 202,35 / 217,27 € | `KalkulationsschemaEigenschaftsTests` (FsCheck, unabhängige Nachrechnung), `KalkulationsschemaTests` |
| Zweites Schema FGK auf Lohn + Provision im Hundert rechnet die Handreferenz (Konsole 29,62 €) | `KalkulationsschemaTests`, `e2e/schemata.spec.ts` |
| Zufällige gültige Schemata (nur Rückwärtsbezüge, jede Kostenart einmal) sind gültig, rechnen deterministisch; Kostenart-Zeilen = Mengengerüst; Sätze 0 ⇒ VK = HK | `KalkulationsschemaEigenschaftsTests` (Generator innerhalb der Wertgrenzen) |
| Ungültige Schemata (Vorwärtsbezug, unbekannte Basis, fehlende/doppelte Kostenart, Rolle, doppelt im Preis) mit Meldung am Feld | `KalkulationsschemaTests`, `KalkulationsschemaDatenbankTests` (Aktivieren 400), `e2e/schemata.spec.ts` |
| Übersteuerung mit Herkunft; nicht übersteuerbar/unbekannt abgelehnt; Festbetrag je Stück/Los/Staffelmenge | `KalkulationsschemaTests`, `CalcSchema.test.tsx`, `schema.test.ts` |
| Schnappschuss verlustfrei, gleich der Neuberechnung; spätere Schemaversion ändert ihn nicht | `KalkulationsschemaEigenschaftsTests`, `KalkulationsschemaDatenbankTests` |
| Lebenszyklus Entwurf → aktiv → abgelöst, Umstellen, Mandantentrennung, Feldrecht im Schnappschuss, Migration M5 hin und zurück | `KalkulationsschemaDatenbankTests`, `KalkulationAltbestandDatenbankTests` |
| Rechte KS01–KS03 und Sätze nur mit `details.sehen` | `SicherheitHostTests`, `ArchitectureTests` (Rollentabelle, T-Codes), `e2e/schemata.spec.ts`, `a11y.spec.ts` (KS01–KS03 hell/dunkel) |

## Akzeptanzkriterien Detailkalkulation Etappe 1 (Drehen, Bohren/Gewinde, Planzeit) und ihre Tests

| Kriterium | Test |
|---|---|
| Je Elementtyp ein von Hand gerechneter Referenzfall (Rechenweg im Kommentar) | `DetailkalkulationTests` (14 Typen) |
| Plandrehen/Abstechen mit n max abschnittsweise (Grenz-Ø), Ø30 → 0,0151 statt 0,0125 min | `DetailkalkulationTests.Plandrehen_Ø30_bis_Mitte_mit_n_max_4000_nicht_zu_kurz` |
| Werkstückwechsel je Aufspannung Pflicht (leer Fehler, 0 Warnung), Umspannen und Rüstanteil je Aufspannung | `DetailkalkulationTests`, `e2e/detailkalkulation.spec.ts` |
| th wächst mit L, fällt mit f; n nie über n max; te wächst mit zv | `DetailkalkulationEigenschaftsTests` (FsCheck) |
| Demo-Welle: tr 50, te 2,53 min auf 2101, Detail gespeichert und ohne Abweichung | `DetailkalkulationTests`, `DetailkalkulationDatenbankTests`, `DetailHostTests` |
| Richtwerte 8 Gruppen × 13 Bearbeitungen × HM/HSS, gekennzeichnet; eigene Zeile = „Firma“ und wirkt | `DetailkalkulationTests`, `DetailkalkulationDatenbankTests`, `e2e/detailkalkulation.spec.ts` (KA11) |
| Detail speichern/übernehmen/übersteuern, 409, 400 bei nicht rechenbar; Bausteine | `DetailkalkulationDatenbankTests` |
| Maschinendaten am Arbeitsplatz: Regeln, Vertrag, CR02 | `StammdatenRegelnTests`, `DetailkalkulationDatenbankTests`, `arbeitsplatzFormular.test.ts` |
| Elementtypen gehören zu einer Technologie und sind persistenzfrei | `ModulgrenzenTests` |
| Dialog: öffnen (Knopf, F6), Element hinzufügen (Einfg), live te, Übernehmen (Strg+Enter), sichern, wieder öffnen; Esc ohne Änderung | `e2e/detailkalkulation.spec.ts`, `detailFormular.test.ts`, `kalkulationFormular.test.ts` |
| Barrierefreiheit und Aussehen Hell/Dunkel | `e2e/a11y.spec.ts` (Detailkalkulation Welle, Schnittwerte), `e2e/visual/kalkulationen.visual.ts` (Detailkalkulation) |

## Akzeptanzkriterien Detailkalkulation Fräsen und Bohren (Paket 5b) und ihre Tests

| Kriterium | Test |
|---|---|
| Je Element mindestens zwei von Hand gerechnete Referenzwerte (Rechenweg im Kommentar), zwei Praxisteile | `FraesenTests` |
| Mehr Zustellung = nie mehr Schnitte; mehr Teile je Aufspannung = nie längere Stückzeit; Anfahrwege; Maschinengrenzen verkürzen nie; Tasche ≥ Volumen / Q; Anzahl k = k-fache Hauptzeit | `FraesenEigenschaftsTests` (FsCheck) |
| Drehen unverändert (126 Referenzfälle) | `DrehenReferenzTests` |
| n max, größter Vorschub und Antriebsleistung begrenzen; Arbeitsraum und Vakuumplatte nur als Hinweis | `FraesenTests`, `FraesenDatenbankTests` |
| Richtwerte gekennzeichnet; Migration ersetzt nur Richtwerte, keine Firmenwerte | `FraesenTests`, `FraesenDatenbankTests` |
| Arbeitsraum am Arbeitsplatz: Regeln, Vertrag, CR02 | `StammdatenRegelnTests`, `FraesenDatenbankTests`, `arbeitsplatzFormular.test.ts`, `e2e/fraesen.spec.ts` |
| Halteplatte und Gleitleiste als Kalkulator, Zahl der Eingaben begrenzt | `e2e/fraesen.spec.ts` |
| Skizze je Fräselement; Barrierefreiheit und Aussehen Hell/Dunkel | `Elementskizze.test.tsx`, `e2e/a11y.spec.ts`, `e2e/visual/kalkulationen.visual.ts` |

## Akzeptanzkriterien Benutzerverwaltung Paket A (Anmeldung, Rollen, Durchsetzung) und ihre Tests

| Kriterium | Test |
|---|---|
| Jeder Endpunkt trägt genau eine Schutzart; anonym nur `GET /api/system`, `/health`, Anmeldung, Einrichtung; Schlüssel im Katalog und im Modul der Route; jeder Nicht-Feld-Schlüssel benutzt; kein `X-Test-` im Produktivcode | `EndpunktschutzTests` |
| Manifestprüfung (Schreibweise, Präfix, Doppelte, Voraussetzungen, Rollen); Rollen = Tabelle 2.3 | `BerechtigungskatalogTests` |
| Ohne Anmeldung 401 als ProblemDetails an jedem nicht anonymen Endpunkt | `SicherheitHostTests` |
| Rolle × Endpunkt → erlaubt/403 (alle Endpunkte, alle mitgelieferten Rollen), 403 nennt den Schlüssel; Stichproben von Hand | `SicherheitHostTests` |
| CSRF: ohne `X-TW-Anfrage` oder mit fremdem `Sec-Fetch-Site` 403, kein JSON 415 | `SicherheitHostTests`, `BenutzerDatenbankTests` |
| Gast nur ohne Datenbank in Development, nie in Production oder mit Datenbank | `SicherheitHostTests`, `BenutzerDatenbankTests` |
| Echte Anmeldung (Cookie-Eigenschaften), falsches Passwort = unbekannter Name, Sperre nach 5 Fehlversuchen, Entsperren, Ablauf | `BenutzerDatenbankTests` |
| Startpasswort erzwingt Wechsel, Passwortregeln; Abmelden; Sitzung überlebt Neustart; Deaktivieren beendet sie | `BenutzerDatenbankTests` |
| Mandant aus der Sitzung, `X-Mandant` wirkungslos, Wechsel nur in zugeordnete Mandanten, Entzug wirkt sofort | `BenutzerDatenbankTests` |
| Letzter Administrator/Systemverwalter, Selbstschutz, Mandanten-Admin nur eigene Mandanten | `BenutzerDatenbankTests` |
| Benutzer- und Rollen-CRUD mit Versionskonflikt, Voraussetzungen ergänzt, mitgelieferte Rollen fest, Rollenabgleich beim Start, Demobenutzer nach Zurücksetzen | `BenutzerDatenbankTests` |
| Erstinstallation mit Einrichtungscode genau einmal | `EinrichtungDatenbankTests` |
| Oberfläche: CSRF-Kopf, 401 → abgemeldet, 403-Meldung, `darf()`, Berechtigungsbaum und Voraussetzungen | `api.test.ts`, `benutzer.test.ts`, `router.test.ts` |
| Anmelden/Abmelden/falsches Passwort, Direktlink nach Anmeldung, `/nEX`, SU01 Benutzer anlegen und damit anmelden, PFCG Rolle kopieren, Sitzungsablauf behält Eingaben | `e2e/anmeldung.spec.ts` |
| Barrierefreiheit und Aussehen der Anmeldeseite, SU01, PFCG, SU3 | `e2e/a11y.spec.ts`, `e2e/visual/pages.visual.ts` |

## Akzeptanzkriterien Benutzerverwaltung Paket B (Oberfläche, Feldfilter, Protokoll, Mandanten) und ihre Tests

| Kriterium | Test |
|---|---|
| Ohne Feldrecht steht kein sensibles Feld im JSON – generisch über alle GET-Endpunkte je Feldrecht und Rolle ohne dieses Recht | `PaketBDatenbankTests`, `SicherheitHostTests` (ohne DB) |
| Vertrieb: Liste und VK ja, Sätze/Zuschläge/Schema nein, Sichern 403; Arbeitsplatz ändern ohne Satzrecht behält die Sätze | `PaketBDatenbankTests`, `e2e/berechtigungen.spec.ts` |
| Änderung wird in derselben Transaktion protokolliert (wer, wann, Feld alt/neu), scheitert das Sichern, bleibt kein Eintrag; Felder ohne Recht ausgeblendet und gezählt; Demodaten-Reset nur als Hinweis | `PaketBDatenbankTests` |
| Mandant anlegen (doppelt 409), umbenennen, sperren (aktiver nicht), wechseln; nur Systemverwalter; Anmeldeprotokoll; Einrichtung ohne Mandant legt den ersten an | `PaketBDatenbankTests` |
| Seiten-Schlüssel je Route und T-Code, `darf('systemverwalter')`, Startseite ohne leere Gruppen, „Keine Berechtigung“, Anzeige der Änderungen | `router.test.ts`, `benutzer.test.ts`, `funktionen.test.ts`, `Berechtigungen.test.tsx`, `Kalkulationen.test.tsx` |
| Vertrieb: Startseite, T-Code KA01 abgewiesen, Direktaufruf → „Keine Berechtigung“, KA02 nur lesen; Nur lesen: CR02 schreibgeschützt; Kalkulator: Zuschlag ändern und im Abschnitt „Änderungen“ finden | `e2e/berechtigungen.spec.ts` |


## Akzeptanzkriterien Kern-Datenmodell Paket B1 (Chargen, Genealogie, Regeneratanteil, Zeugnis) und ihre Tests

| Kriterium | Test |
| --- | --- |
| 80 kg Neuware + 20 kg Mahlgut ⇒ 20 % mit Rechenweg; Zuschnitt daraus 20 %; Mahlgut aus reiner Platte 100 % | `ChargenTests` (Referenz), `ChargenDatenbankTests` „Pressung_80_kg…“, Demokette (20 % / 100 % / 30 % / 0 %) |
| Mischung 0–100 % und zwischen Minimum und Maximum der Eltern, Massenerhaltung, Mahlgut = 100 %, Teilung erhält den Anteil, nur Neuware ⇒ 0 % | `ChargenEigenschaftsTests` (FsCheck) |
| Genealogie ohne Ringe: Vorfahren/Nachfahren invers, keine Charge ihr eigener Vorfahre, unabhängig von der Reihenfolge, Ring erkannt, Tiefe 50 gemeldet | `ChargenEigenschaftsTests`, `ChargenDatenbankTests` (Ring 400, Tiefe 50) |
| Rekursive SQL-Abfrage = reine Funktion für jede Demo-Charge | `ChargenDatenbankTests` „Rekursive_Abfrage_gleich_reiner_Funktion…“ |
| Abnehmer „kein Regenerat“ weist den Zuschnitt ab und nennt die Mahlgut-Charge; reine Kette zulässig; Kennzeichen genügt | `ChargenTests`, `ChargenDatenbankTests` „Regeneratsperre…“, `e2e/chargen.spec.ts` |
| Masse aus Maß × Dichte bzw. Umrechnung, Handeingabe nur ohne Rechenweg; Neuware (Sorte REIN) nimmt kein Regenerat an; nur chargenpflichtige Artikel | `ChargenTests`, `ChargenDatenbankTests` „Masse_aus_Mass…“, `e2e/chargen.spec.ts` |
| Eltern mit Kindern fest (409), Status bleibt änderbar, Version 409, Löschen mit Kindern 409; Artikel mit Chargen nicht löschbar, Basiseinheit fest | `ChargenDatenbankTests` |
| Fertigungslos aus C45-Charge zeigt deren 3.1-Zeugnis; Zeugnis eindeutig je Aussteller, mind. eine Charge | `ChargenDatenbankTests`, `e2e/chargen.spec.ts` |
| Mandantentrennung, Rechte (Nur lesen, Kalkulator), ohne Datenbank 503, Stammdaten ohne Datenbank | `ChargenDatenbankTests`, `MaterialHostTests`, `EndpunktschutzTests` (Rollentabelle) |
| MSC1–MSC3, MB56 (T-Code mit Nummer), Rechte je Seite; Formularfunktionen | `router.test.ts`, `chargen.test.ts`, `e2e/chargen.spec.ts` (Admin, AV, Nur lesen), axe hell/dunkel in `e2e/a11y.spec.ts` |

## Akzeptanzkriterien Paket R1 (Funde der AV-Testrunde) und ihre Tests

| Kriterium | Test |
| --- | --- |
| Ohne Begründung bleibt die Summe der Verwendungen ≤ Entstehung; genau der Rest geht, 1 g Rundung wird gekürzt; Altbestand änderbar, wächst nicht | `ChargenverwendungTests` (Referenz, FsCheck) |
| Rest in Liste und Charge; Überverbrauch nur mit Grund (400 am Feld), Grund am Bezug und im Protokoll auch beim Anlegen; Einsatz und Teilung zählen zusammen; Hinweis bei schwererer Folgecharge; Vorschau sichert nichts | `ChargenverwendungDatenbankTests`, `chargen.test.ts`, `e2e/chargen.spec.ts` „Rest und Überverbrauch“ |
| 12 gleichzeitige Verwendungen und gleichzeitiges Ändern überbuchen nicht | `ChargenverwendungDatenbankTests` „Parallele_Verwendungen…“ |
| Überbuchter Altbestand lesbar und änderbar; verwendete Charge mit umgerechneter Masse in Texten änderbar | `ChargenverwendungDatenbankTests` |
| Eine Suchlogik: dieselben Fälle (`tests/suchfaelle.json`) im Server, in SQL und im Browser; nur Parameter, LIKE-Zeichen maskiert; Mandant und Rechte unverändert | `SuchtextTests` (FsCheck), `SucheDatenbankTests`, `suche.test.ts` (fast-check) |
| MM03, CR01, CF03, MSC3 (auch Werkstoffnummer), KA03 finden „rundstahl 40“, „Ø40“, „rund c45“, „cnc drehen“ | `e2e/suche.spec.ts`, `SucheDatenbankTests` |
| Werkstoff am Artikel über Kurznamen, mehrdeutig mit Treffern, unbekannt mit Vorschlag | `SucheDatenbankTests`, `material.test.ts`, `e2e/suche.spec.ts` |
| Rückfrage bei ungesicherten Änderungen je Pflegeseite (T-Code), dazu F3, „Zur Liste“, Link, Zurück/Vorwärts, Tab schließen, Abmelden, Detaildialog; ohne Änderung, nach Sichern und Löschen keine | `e2e/ungesichert.spec.ts` (20 Seiten), `useRoute.test.tsx`, `ungesichert.test.tsx` |
| AV: anlegen, ändern, Detail übernehmen, Kosten sehen; Zuschläge, Gewinn, Schemawechsel → 403 mit Klartext, nichts gesichert; kein Löschen, kein Schema | `ZuschlagsrechtTests`, `ZuschlagsrechtDatenbankTests`, `SicherheitHostTests` (Stichproben), `BerechtigungskatalogTests` (Tabelle 2.3), `e2e/berechtigungen.spec.ts` |
| Nur lesen/Vertrieb: Detailkalkulation lesend; Material-Rechenweg nur mit `details.sehen`, auch im alten Protokoll | `ZuschlagsrechtDatenbankTests`, `SicherheitHostTests`, `KalkulationAltbestandDatenbankTests` „Alte_Protokollzeilen…“, `e2e/berechtigungen.spec.ts` |
| Update: Standardrolle bekommt neue Rechte, eigene Rolle bleibt | `BenutzerDatenbankTests` „Rollenabgleich_gibt_der_Standardrolle…“ |
| Gleichzeitige Anmeldungen nach einem Fehlversuch gelingen alle, gleichzeitige Fehlversuche zählen alle | `BenutzerDatenbankTests` „Gleichzeitige_…“, `e2e/anmeldung.spec.ts` (20-fach ohne Retry) |
| Barrierefreiheit Hell/Dunkel: Rückfrage, Folgecharge mit Überverbrauch, Detail nur lesen | `e2e/a11y.spec.ts` |

## Akzeptanzkriterien Umgebungswahl bei der Anmeldung (Backlog 2f) und ihre Tests

| Kriterium | Test |
| --- | --- |
| `Umgebung:Partner` (Adresse, Name optional) kommt über `/api/system` an die Oberfläche, nur mit Kennung und Adresse; ungültige Adresse (kein http/https, Anmeldedaten, Abfrage, Anker) verhindert den Start | `UmgebungHostTests` „Api_system_liefert_die_Partnerumgebung…“, „Ohne_Partneradresse…“, „Ungueltige_Partneradresse…“, „Partnername…“ |
| Umschalter „Produktiv \| Entwicklung“, aktuelle Umgebung ausgewählt, die andere verweist auf die Startadresse der Partnerumgebung ohne Abfrage, Anker oder Anmeldedaten; ohne Partner kein Umschalter | `umgebung.test.ts` „umgebungswahl“, `e2e/app.spec.ts` „Umgebungswahl bei der Anmeldung“ (Tastatur: Enter auf dem Link öffnet die Partneranmeldung, Eingaben bleiben zurück) |
| Dev-Hinweis „Entwicklung · Version …“ klein in der Kopfleiste statt Band; Titel `[DEV]`, eigenes Favicon, PROD-Chip unverändert | `umgebung.test.ts` „umgebungsanzeige“, `e2e/app.spec.ts` „Umgebungskennung“ |
| Barrierefreiheit und Aussehen Hell/Dunkel (Anmeldung Dev mit Umschalter und Hinweis) | `e2e/a11y.spec.ts` „Anmeldung Dev mit Umgebungswahl“, `e2e/visual/pages.visual.ts` `anmeldung-dev-*`, `npm run contrast` (`warning` auf `warning-soft`) |
| `twerp-betrieb einrichten` trägt den Partner in beide `twerp.json` ein, sobald beide Umgebungen da sind; Dev startet neu, Prod nie aus einem Dev-Ablauf; vorhandene (auch angepasste) Angaben bleiben; zweiter Aufruf ändert nichts | `BetriebsablaufTests` „Einrichten_traegt_die_Umgebungswahl…“, „Ein_Dev_Ablauf_startet_Prod_nie_neu…“ |
| `aktualisieren` ergänzt die fehlende Partnerangabe bestehender Installationen, danach ohne Änderung | `BetriebsablaufTests` „Aktualisieren_ergaenzt_die_Umgebungswahl…“ |

## Akzeptanzkriterien Pakete N1, N2, A1 (Nummernkreise, Artikelarten, Vorartikel) und ihre Tests

| Kriterium | Test |
| --- | --- |
| Jede vergebene Nummer liegt im Bereich und steigt streng; voller Kreis meldet sich mit Klartext (409) und weicht nie aus | `NummernbereichTests` (FsCheck), `NummernkreisbereichDatenbankTests` |
| Parallele Züge: keine Nummer doppelt, genau so viele Treffer wie freie Nummern | `NummernkreisbereichDatenbankTests` |
| Bereich nie unter den letzten Wert, keine Überschneidung, 409 bei veralteter Version, Protokoll; Kreise ohne Bereich unverändert | `NummernkreisbereichDatenbankTests`, `NummernbereichTests`, `e2e/nummernkreise.spec.ts` |
| Je Art eine Nummer aus ihrem Kreis; mitgeschickte Nummer → 400, mit Recht übernommen; belegte Nummern übersprungen | `ArtikelartenDatenbankTests`, `ArtikelartenTests` |
| Vorlagen: Pflicht, fest, entfällt; Zuschnitt erbt von der Platte; Endstärke ≤ Dicke, Gewicht aus der Endstärke; pressblank | `ArtikelartenTests`, `ArtikelartenDatenbankTests`, `material.test.ts` (fast-check), `Artikelkarten.test.tsx`, `e2e/material.spec.ts` |
| Migration mit echtem Altstand v2026.12.10: Demo 900 umnummeriert, Chargen der Trägerartikel umgehängt; Mandant 100 mit handvergebener 50000001 behält alles und legt neue Artikel ohne Kollision an; zweiter Start ändert nichts; Down | `ArtikelumstellungDatenbankTests` (`Altstand/material-v2026.12.10.sql`) |
| Zwei Schreibweisen einer Zeichnung ergeben nie zwei Artikel; paralleles `AnlegenOderFinden` → ein Artikel, eine Nummer | `VorartikelTests` (FsCheck), `VorartikelDatenbankTests` |
| Freigabe nur mit Recht und vollständig, Ereignis einmal; Suche und Auskunft ohne Vorartikel; keine Charge auf Vorartikel; Archivvorschlag nach Frist, nichts automatisch | `VorartikelDatenbankTests`, `e2e/vorartikel.spec.ts` |
| Rechte je Rolle, `NurGezielt` in keiner Rolle, T-Codes MM05 und SNRO | `EndpunktschutzTests`, `MaterialHostTests`, Architekturtests, `router.test.ts`, `Berechtigungen.test.tsx` |
| Oberfläche hell/dunkel, axe, Bilder Zuschnitt, Vorartikel, MM05, SNRO | `e2e/a11y.spec.ts`, `e2e/visual/material.visual.ts` |

## Akzeptanzkriterien Paket N3 (geführte Artikelanlage, Sortenstamm) und ihre Tests

| Kriterium | Test |
| --- | --- |
| Jede der neun Artikelarten vollständig bis zur vergebenen Nummer aus ihrem Kreis, Gewicht vor dem Sichern sichtbar | `e2e/artikelanlage.spec.ts` „Jede Artikelart bis zur Nummer“ (neun Durchläufe) |
| Platte und Drehteil nur mit der Tastatur: Ziffer, Enter, Strg+Enter, Strg+S; Fokus je Schritt im richtigen Feld; doppeltes Strg+Enter legt einmal an | `e2e/artikelanlage.spec.ts` „Nur Tastatur …“, `ArtikelAnlegenPage.test.tsx` |
| Zurück verliert nichts; Wechsel der Art verwirft nur Unpassendes, nennt es und lässt sich rückgängig machen; Abbruch verbraucht keine Nummer | `artikelanlage.test.ts` (fast-check), `ArtikelAnlegenPage.test.tsx`, `e2e/artikelanlage.spec.ts` |
| Einstieg über Liste (fragt die Art), Vorlage, Ziffer, Kopie; dieselbe Adresse beginnt nach dem Anlegen neu | `artikelanlage.test.ts`, `ArtikelAnlegenPage.test.tsx`, `router.test.ts`, `e2e/artikelanlage.spec.ts` |
| Bezeichnung je Vorlage nach Konzept, immer sauber und höchstens 120 Zeichen, verschiedene Platten heißen verschieden; überschrieben bleibt sie fest | `ArtikelbezeichnungTests` (Referenzen, FsCheck), `SortenDatenbankTests`, `ArtikelAnlegenPage.test.tsx` |
| Gewicht aus Maß und Dichte mit Rechenweg (37,2 kg) | `ArtikelbezeichnungTests` (FsCheck), `HalbzeugTests`, `e2e/artikelanlage.spec.ts` |
| Dublettenregel: symmetrisch, unabhängig von der Schreibweise, Größen einer Reihe verschieden; jeder Treffer teilt einen Schlüssel; Grenzen für Treffer und Fehlalarme an zwei Beispiellisten | `ArtikeldublettenTests` (FsCheck, `tests/dublettenbeispiele.json`) |
| Sicherer Treffer verlangt vom Server einen Grund (Anlegen, Ändern, Freigabe), auch bei zwei gleichzeitigen Anlagen; Migration mit Bestand; Kundennamen nur für Berechtigte | `DublettenDatenbankTests` |
| Vorhandenen verwenden, Eingaben gehen mit und zurück; MM07 mit „kein Duplikat“, Wiederaufleben, Ersetzen; Teileliste umstellen | `e2e/dubletten.spec.ts`, `dubletten.test.ts`, `DublettenPage.test.tsx`, `AnfragePage.test.tsx` |
| Kennzeichen im Stamm gilt, sonst der Name (REIN = Neuware) – Server, Browser und Migration gleich (`tests/sortenfaelle.json`), auch im leeren Mandanten; Haken für REIN vorbelegt; Pflege widerspricht keinem Artikel; Protokoll, 409, Rechte | `SortenTests`, `SortenDatenbankTests`, `MaterialHostTests`, `material.test.ts`, `Sortenkarte.test.tsx`, `e2e/artikelanlage.spec.ts` „Sortenstamm“ |
| Migration eines Mandanten ohne Demodaten: Stamm aus Freitext, Artikel zeilengleich, zweimal und nach Down gleich; Bestand bleibt änderbar | `SortenDatenbankTests` „Migration …“ |
| Dickentoleranz, Kanten, Hersteller-Teilenummer nur bei den Vorlagen des Konzepts | `ArtikelartenTests` (Tabelle 3.2), `SortenDatenbankTests` |
| Vorartikel aus MM05: erster fehlender Schritt, Zwischensichern, Artikel und Index zusammen frei, nur mit beiden Rechten, sonst nichts gesichert | `SortenDatenbankTests`, `MaterialHostTests`, `ArtikelAnlegenPage.test.tsx`, `e2e/artikelanlage.spec.ts`, `e2e/vorartikel.spec.ts` |
| Testdaten der Oberfläche gleichen den Endpunkten (Vorlagen, Formen) | `MaterialHostTests` „Testdaten_der_Oberflaeche …“ |
| axe je Schritt hell/dunkel, Bilder je Schritt hell/dunkel bei 1707 und 1280 px, Kacheltitel auf gleicher Höhe, kein waagerechtes Scrollen bei 1024 px | `e2e/a11y.spec.ts`, `e2e/visual/material.visual.ts`, `e2e/artikelanlage.spec.ts` |

## Akzeptanzkriterien Paket 5a (Detailkalkulation je Technologie: Grundlage und Drehen) und ihre Tests

| Kriterium | Test |
| --- | --- |
| Drehen unverändert: te, tr, Rechenweg, Meldungen und Schnittwerte zeichengleich zum Stand vor dem Umbau, Eingaben im Altformat; Schreiben und Lesen im neuen Format stabil | `DrehenReferenzTests` gegen `Referenz/drehen-regelwerk2.json` (126 Fälle aus Demo, Unit-, Host-, Datenbank- und E2E-Eingaben, Elemente × Werkstoffgruppen, Stichprobe der Eigenschaftstests); die Datei wird nicht neu erzeugt, solange Regelwerk 2 gilt |
| Gespeicherte Details umgestellt (auch über die ältere Gruppen-Migration hinweg), Zahlen gleich | `DetailNacharbeitDatenbankTests` „Migration_ueberfuehrt …“ |
| Technologie-Katalog stabil; Vorgabe der Gruppe, eigene Liste, „Sonstige“ allein; Bestand nur bei eindeutigem Gruppennamen | `TechnologiezuordnungTests`, `RessourcenDatenbankTests` „Technologien_erben …“, `DetailNacharbeitDatenbankTests` „Migration_setzt …“, `technologie.test.ts`, `arbeitsplatzFormular.test.ts`, `e2e/arbeitsplaetze.spec.ts` „Technologie an der Gruppe“ |
| Vertrag je Baustein: Kennung im Katalog, Felder eindeutig und ohne Vorbelegung, Kürzel, Grenzen, Richtwerte gekennzeichnet, leerer Auftrag meldet am Feld | `DetailtechnologieTests` (Drehen und Testtechnologie `Testpresse`), `DetailHostTests` (Katalogabgleich) |
| Ohne Arbeitsplatz erst Technologie wählen, keine Drehfelder, nichts vorbelegt; mehrere wählbar, eine fest; ohne Baustein Hinweis und Zeiten von Hand | `detailFormular.test.ts` (`technologielage`), `DetailDialog.test.tsx`, `e2e/detailkalkulation.spec.ts` |
| Arbeitsplatzwechsel: Detail bleibt, Warnung in Seite, Dialog und Rechnung, Entfernen nur ausdrücklich | `DetailtechnologieTests`, `DetailtechnologieDatenbankTests`, `kalkulationFormular.test.ts`, `e2e/detailkalkulation.spec.ts` |
| Maschinen- und Personenzeit getrennt (Referenz 52,25 / 11,00 min, Bedienanteil 0,2105), Person wächst nicht mit mannloser Zeit; Drehen lässt den Bedienanteil des Arbeitsgangs stehen | `DetailtechnologieTests` (von Hand, FsCheck), `DetailtechnologieDatenbankTests` (Laufkosten 3.116,67 €), `kalkulationFormular.test.ts` |
| Richtwerttabelle je Technologie: mitgeliefert, Firma geht vor, Stand von damals, Grenzen am Feld, 409, 403, Protokoll; Pflege aus der Definition gezeichnet | `DetailtechnologieTests`, `DetailtechnologieDatenbankTests`, `DetailDialog.test.tsx` (`Richtwertpflege`) |
| Technologiewahl, leerer Drehkopf und Hinweis ohne Baustein: axe hell/dunkel, Bild hell/dunkel | `e2e/a11y.spec.ts`, `e2e/visual/kalkulationen.visual.ts` |
| Rückfrage bei „Zurück“ auch, wenn die Adresse vor dem ersten Rendern wechselte (Ursache des Wacklers im Detaildialog) | `e2e/ungesichert.spec.ts` „Adresswechsel, während die Anwendung noch lädt“, `useRoute.test.tsx` |

## Paket R2: Fehler aus dem Praxisweg

| Kriterium | Test |
| --- | --- |
| Bekannte Zeichnung: Werkstoff, Verfahren, Sachnummer, Bezeichnung als vorhanden/neu; ohne Klick bleibt der Artikel unverändert, am Vorartikel je Feld übernehmbar, freigegeben nur Anzeige | `PraxiswegDatenbankTests`, `VorartikelPage.test.tsx`, `e2e/praxisweg.spec.ts` |
| Sperren nur mit Grund (gespeichert, angezeigt, Protokoll); alte Sperren ohne Grund bleiben; erneute Anfrage nennt Sperre und Grund, auch aus dem Archiv | `VorartikelTests`, `PraxiswegDatenbankTests`, `vorartikel.test.ts`, `e2e/material.spec.ts`, `e2e/praxisweg.spec.ts` |
| „Index offen“: Ansicht mit Zähler, öffnen, freigeben nur mit `material.index.freigeben` | `PraxiswegDatenbankTests`, `MaterialHostTests`, `VorartikelPage.test.tsx`, `e2e/praxisweg.spec.ts` |
| Löschschutz: nur frisch, nie freigegeben, nicht erneut angefragt, ohne Verwendung (`IArtikelverwendung`), sonst 409 mit Klartext | `VorartikelTests`, `PraxiswegDatenbankTests`, `VorartikelDatenbankTests`, `e2e/praxisweg.spec.ts` |
| Vertrieb berichtigt nur selbst Erfasstes bis zur Freigabe; Dublettenprüfung erneut, Protokoll, 409 bei veralteter Version | `VorartikelTests`, `PraxiswegDatenbankTests`, `MaterialHostTests`, `VorartikelPage.test.tsx`, `e2e/praxisweg.spec.ts` |
| Werkstofftext der Zeichnung blockiert nie, schlägt vor, steht sonst bei „zur Freigabe fehlt“ | `WerkstofftextTests` (mit FsCheck), `PraxiswegDatenbankTests`, `e2e/praxisweg.spec.ts` |
| Migration mit Altdaten eines eigenen Mandanten: Sperren gültig, Erfasser aus dem Protokoll, sonst nichts geändert, hin und zurück | `PraxiswegDatenbankTests` |
| MM01 nimmt Ziffer und Enter schon während des Ladens an | `ArtikelAnlegenPage.test.tsx`, `e2e/artikelanlage.spec.ts` |
| Oberfläche hell/dunkel, axe, Bilder Abweichung und „Index offen“ | `e2e/a11y.spec.ts`, `e2e/visual/material.visual.ts` |

Datenbanktests legen eigene Schemas immer unterhalb von `DatenbankFixture.Praefix` an; nur dann räumt die Fixture jedes Schema weg, auch das eines neuen Moduls.
E2E räumt eigene Artikel mit `artikelLoeschen` weg: löschen, wo der Löschschutz greift, archivieren.

## Paket 7a: Update über die Oberfläche

| Kriterium | Test |
| --- | --- |
| Auftrag führt erst Dev, dann Prod aus, meldet Schritte und Ergebnis; Rückfall mit Grund; falsche Prüfsumme ändert nichts | `BetriebsdienstTests` |
| Abgelehnt oder verworfen: Pfade, Schalter, Zusatz-, doppelte, fehlende Felder, Übergröße, fremde Dateinamen, andere Umgebung, gleich/älter, Prod ohne Dev oder nach Verlassen, verfallen, vordatiert, doppelt, während eines Vorgangs von Hand; Inhalt nie im Protokoll | `BetriebsdienstTests` |
| Stromausfall in jedem Schritt, nach dem Ergebnis, gescheiterter Rückfall, verfälschte Lauf-Marke | `BetriebsdienstTests` |
| Verknüpfung, Mehrfachverweis, festgehaltene oder halb geschriebene Datei im Auftragsordner | `BetriebsdienstTests`, `RechteTests` (echte Windows-Rechte, eigenes Konto als Host bzw. Verwalter) |
| Beschreibbare Programmordner erkannt, abgelehnt, durch `einrichten` abgesichert; ein Aufruf rüstet eine bestehende Installation nach | `RechteTests`, `BetriebsdienstTests` |
| Selbstaktualisierung erst nach Prod, alte Kopie bleibt, unbrauchbare wird nicht übernommen | `BetriebsdienstTests` |
| Scheitert die Migration mittendrin, gilt wieder der Stand von vorher: echter Host, echte Datenbank, echte Sicherung | `PostgresEchtTests` „Fehler_mitten_in_der_Migration…“ (rund 25 s) |
| Die Meldung dazu nennt die innerste Ursache, aber keine Verbindungsdaten | `UmgebungHostTests` „Migrationsfehler…“, „Unlesbare_Verbindung…“, „Kennwort_verschwindet…“ |
| Rückspielen auch nach neuen Tabellen und Schemas, wiederholbar | `PostgresEchtTests` (eigener Wegwerf-Cluster, übersprungen ohne PostgreSQL 18) |
| Bezugsquelle: HTTPS, fester Ort, allgemeiner User-Agent, Klartext ohne Internet | `HttpsQuelleTests` |
| Rechte, Systemverwalter, Demobenutzer, CSRF, Passwort und Kontosperre, Vorlauf, Abbrechen, einmalige Übergabe, Ergebnis nach Neustart, Verfall, Versionsprüfung höchstens täglich und abschaltbar; Hinweis verlängert die Sitzung nicht | `UpdateDatenbankTests` |
| Hinweis, Sperre, Wiederverbinden, Ergebnis, Neuladen; Eingaben bleiben | `update.test.ts`, `UpdatePage.test.tsx`, `e2e/update.spec.ts` (Betriebsdienst simuliert) |
| Antworten des Hosts (Status, Inhalt, Felder) = was Oberfläche und nachgestellte Antworten annehmen: gemeinsame Datei `tests/updateantworten.json` | `UpdateDatenbankTests` „Antworten_des_Hosts …“ (echter Host), `UpdatePage.test.tsx`, `e2e/update-dienst.ts` |
| Nächtliche Sicherung (Linux-Server): letzte gute, gescheitert, älter als 36 Stunden, nie gelaufen, vor der ersten Nacht; `.teil`, von Hand und vor einem Update zählen nicht; Windows und ältere Betriebsdienste ohne Angabe; Dienst und Programm verschieden alt | `NachtsicherungTests` (feste Uhr), `UpdateDatenbankTests` „Naechtliche_Sicherung…“, `UpdatePage.test.tsx`, `e2e/update.spec.ts`, `tools/servertest.mjs` |
| Öffentliches Zertifikat (Linux-Server): holen, prüfen, umstellen, Rückfall, Wiederholung, zweite Umgebung mit demselben Zugang, Verlängerung anteilig zur Laufzeit, Warnung, Rückweg; Zugangsdaten in keiner Ausgabe, keinem Protokoll und für keinen Dienst lesbar | `ZertifikatTests`, `LegoquelleTests`, `SystemdTests`, `UpdateDatenbankTests` „Zertifikat_steht…“, `UpdatePage.test.tsx`, `tools/servertest.mjs` Teil „domain“ |
| Warnung im Hinweis nur mit Recht und als Systemverwalter | `UpdateDatenbankTests` „Naechtliche_Sicherung…“ |
| Leere Antwort mit jedem Status, unlesbare Antwort und Programmfehler ergeben nie einen technischen Text | `api.test.ts` (`fehlertext`) |
| „Jetzt prüfen“: wird geprüft, dann neue Version, neuester Stand oder ohne Ergebnis | `UpdatePage.test.tsx`, `e2e/update.spec.ts` |
| axe und Bilder hell/dunkel | `e2e/a11y.spec.ts`, `e2e/visual/update.visual.ts` |

Nicht automatisch prüfbar (braucht Windows-Dienste und Verwalterrechte): Anlegen und Neustart des Dienstes `TwErp-Betrieb`, Rechte der
Dienstkonten `NT SERVICE\TwErp-*`, `initdb` auf dem abgesicherten Ordner. Einmal von Hand nach [BETRIEB.md](BETRIEB.md) prüfen, zuerst in Dev.

## Belegdruck (`druck`)

| Kriterium | Test |
| --- | --- |
| Umbruch mit Übertrag und wiederholtem Kopf, lange Bezeichnungen, Staffel, Alternativen nicht in der Summe | `SatzTests`, `AufbauTests` |
| PDF lesbar und durchsuchbar, Schriften eingebettet, Umlaute, €, m²; gleiche Daten = gleiche Bytes; Muster und Entwurf gekennzeichnet | `PdfTests`; Seiten mit `TWERP_BELEGPROBEN` ansehen |
| Logo: Format am Inhalt, Größe, beschädigte und übergroße Dateien; schädliche Texte bleiben Text | `LogoTests`, `PdfTests`, `e2e/belegvorlagen.spec.ts` |
| Ausgegebener Beleg unveränderlich, wiederholbar abgelegt, bleibt nach dem Löschen des Objekts | `AblageregelnTests`, `DruckDatenbankTests` „Abgelegter_Beleg…“, `Belegvorlagen.test.tsx` |
| Briefkopf, Logo, Texte je Mandant, Konflikt, Protokoll; genau eine Vorgabe auch bei gleichzeitigem Sichern; Text des Kunden geht vor | `DruckDatenbankTests` |
| Rechtsform → Pflichtfelder, gemeldet wird genau, was fehlt; Prüfziffern von IBAN und USt-IdNr. (Eigenschaftstests) | `FirmendatenTests`, `KennnummernTests` |
| Seitenfuß je Rechtsform vollständig, umfangreiche Angaben passen, IBAN bricht nicht um | `FirmendatenTests`; mit `TWERP_BELEGPROBEN` ansehen |
| Demobeleg auf jeder Seite, im Dateinamen und in den Metadaten; echt nur in Prod ohne Demomandant | `PdfTests`, `AufbauTests`, `FirmendatenTests`, `UmgebungsmarkeDatenbankTests` „Nur_Prod…“ |
| Bankverbindung: genau ein Standard auch gleichzeitig, alt und neu in Rückfrage und Protokoll, eigenes Recht | `DruckDatenbankTests`, `Firmendaten.test.tsx`, `DruckHostTests`, `e2e/belegvorlagen.spec.ts` |
| Abgelegter Beleg behält die Firmendaten von damals | `DruckDatenbankTests` „Abgelegter_Beleg…“ |
| Migration leer, vom Stand v2026.12.20 mit Daten und vom Stand v2026.12.21 mit freiem Seitenfuß | `DruckDatenbankTests` „Migration_…“ |
| Konditionen immer, Fehlendes vorher; Lieferzeit je Position oder einmal; Alternative gekennzeichnet, nicht in der Summe, nie von der Hauptposition getrennt; Schluss bei der Summe | `KonditionenTests` (Umbruch mit FsCheck), `PdfTests` „Proben“ (Seitenzahl) |
| Feste Sätze je Sprache; fehlende Übersetzung hält an, Vorschau geht; Sprachkennung, Lesereihenfolge, Verweise nur auf erkannte Adressen | `KonditionenTests`, `PdfTests` |
| Rechte je Rolle, 503 ohne Datenbank | `DruckHostTests` |
| axe und Bilder hell/dunkel | `e2e/a11y.spec.ts`, `e2e/visual/belegvorlagen.visual.ts`, `e2e/visual/firmenangaben.visual.ts` |

## Belegangaben (`material`, Paket B1)

| Kriterium | Test |
| --- | --- |
| Matrix aus Abschnitt 3 des Konzepts, Regeln für jede Vorlage und Belegart, höchstens drei Zeilen, Vergleichstexte, Gewicht und Fläche von Hand | `BelegangabenTests` |
| Übersteuern, Zurücksetzen, Mandanten, Konflikt, Protokoll; feste Grenzen und Recht; Auskunft liest die Artikelfelder | `BelegangabenDatenbankTests` |
| „Aus Platte …“ und eigene Artikelnummer sind getrennt; in OMB1 gespeicherte Einstellungen gelten für beide weiter | `BelegangabenTests`, `BelegangabenDatenbankTests` |
| Fehlendes hält das Ausgeben an (Vorschau geht); Ausgegebenes bleibt nach Änderung des Artikels; englische Bezeichnung; Bezug der Einmalkosten nach neuer Nummer und in neuer Version | `AngebotDatenbankTests` „Angaben_kommen…“, „Englisches_Angebot…“ |
| Alter Einmalkostentext wird im Entwurf zum Verweis, Ausgegebenes bleibt Wort für Wort | `AngebotDatenbankTests` „Migration_macht…“ |
| Pflegeseite OMB1 mit Muster, Rolle ohne Recht; Fehlliste, Nachtragen, Ausgeben | `belegangaben.test.ts`, `e2e/belegangaben.spec.ts` |
| axe und Bilder hell/dunkel | `e2e/a11y.spec.ts`, `e2e/visual/belegvorlagen.visual.ts` (Ansichten in `e2e/belegangaben-ansichten.ts`) |

## Verschnittplan (`material`, `kalkulation`, Paket V1)

| Kriterium | Test |
| --- | --- |
| Von Hand gerechnete Sollwerte (Konzept Abschnitt 6 und Auftrag: 12, 20/22, 76/78, 50/36), Grenzen der Säge, Feldmeldungen | `VerschnittTests` |
| Zufallsaufträge: jeder Plan wird mit einem unabhängigen Prüfer (`Verschnittpruefung`) Schnitt für Schnitt nachgesägt; keine Überlappung, alles in der Platte, Flächenbilanz; Gegenprobe mit einfacher Vollsuche; Reihenfolge und Wiederholung ändern nichts | `VerschnittEigenschaftsTests` |
| Laufzeit üblicher und ungünstiger Aufgaben, tiefe Verschachtelung ohne Stapelüberlauf, Abbruch | `VerschnittEigenschaftsTests` |
| Plattendicke, Hobeln, Fuge, Rohmaß, Vergleich, Ausschluss mit Grund, Meldungen | `ZuschnittplanungTests` |
| Vorgaben je Mandant, Konflikt, Protokoll; Lagerformate, Säge aus CR02; Rechte | `VerschnittDatenbankTests` |
| Formular und Sätze; Ablauf als Vertrieb, Fertigteil, OMB2 | `verschnitt.test.ts`, `zuschnittvorgaben.test.ts`, `e2e/verschnitt.spec.ts` |
| Besäumen: Sollwerte 12250, 6140, 4140, 6100, 4100 × 2080 mit 15 mm; 17,5 mm geht, 18 mm verliert eine Platte je Reihe; Fuge 7 | `VerschnittTests`, `ZuschnittplanungTests` |
| Grundregel: Kein Schnitt der fertigen Folge ist länger als die Säge kann, jeder hält Anschlag, Klemmmaß und Stufenzahl ein; Stückzahlen 11/4, 5/2, 4/1 auf beiden Sägen; die Probe findet verfälschte Folgen; Zufallsfälle auch mit Dicke und Gewicht der Platte | `SaegbarkeitTests`, `ZuschnittplanungTests` „Kein_angebotener_Weg…“ |
| Anschlag misst immer, was abfällt (Besäumen 10 + 5 = 15); jede Zeile nennt Maß und letzte Lage des Stücks; nicht besäumter Rest mit echtem Maß | `SaegbarkeitTests`, `Verschnittpruefung`, `verschnitt.test.ts` |
| Zeichnung: Text gedreht oder als Liste darunter statt unlesbar klein, Streifennummern ohne Überdeckung | `plattenskizze.test.ts` |
| Druckblatt nennt alle Warnungen und Hinweise des Plans | `VerschnittPage.test.tsx` „KA31 Druckblatt“ |
| Hinweise auf Lagerplatten nennen fertige und ungehobelte Dicke | `ZuschnittplanungTests` „Fertige_und_ungehobelte_Dicke…“ |
| Unlesbare Eingabe (Stückzahl 2,5) → 400 am Feld | `VerschnittDatenbankTests` „Unlesbare_Eingabe…“ |
| Transaktionsfeld: Arbeitsplatz- und Betriebsmittelnummern nur mit Leserecht; Pressform, Säge, Presse führen zur Pflege | `LeitungDatenbankTests` „Nummer_findet_Arbeitsplatz…“, `hilfe.test.ts`, `nummern.test.ts` |
| Werkstoff per Tab: eindeutiger Kurzname wird zugeordnet, sonst Meldung am Feld | `Materialkarte.test.tsx` |
| Klemmrand: genau 120 und 119,9 mm; 9 → 8 Stück bei 100-mm-Teilen; 12, 22 und 50 Stück bleiben mit 120 und 150 mm; Herkunft Säge, OMB2, von Hand | `VerschnittTests`, `ZuschnittplanungTests`, `VerschnittDatenbankTests` |
| Auffüllen: Zuschnitte nie weniger, Pressplatten nie mehr, Höchstzahl je Format, Flächenbilanz mit Lagerplatten und Rand; geteilter Abfall 3,89 % von Hand | `VerschnittEigenschaftsTests`, `ZuschnittplanungTests`, `VerschnittDatenbankTests` |
| Schnittfolge lückenlos: Jedes „Von“ wurde vorher erzeugt, die Klemmseite stimmt, im Spanner bleibt genug | `Verschnittpruefung` (in allen Verschnitttests) |
| Pressformat → Zuschnitte → auffüllen → drucken → übernehmen | `e2e/verschnitt-uebernahme.spec.ts` |
| V2: Verschnitt für die Kalkulation ohne verwertbaren Rest (2,65 % und 5,50 % von Hand) | `ZuschnittplanungTests` |
| V2: Materialeinsatz vor und nach der Übernahme (37,816218 → 35,28940707 kg), Herkunft gesichert und gelöscht, Beispielsäge begrenzt den Plan, Antwort ohne Preisfelder | `VerschnittDatenbankTests` |
| V2: Blätter je Platte, Staffel, Alternativen; Satz ersetzt statt ergänzt, Preis von Hand bleibt, Herkunft endet bei Änderung | `planaufruf.test.ts`, `materialFormular.test.ts`, `MaterialanpassungTests` |
| V2: Angebot, Preisauskunft und Kalkulation → KA31 und zurück (Angebotssumme gleich, Ungesichertes bleibt), KA31 → Angebot | `e2e/verschnitt-uebernahme.spec.ts` |
| „Ins Angebot“ zeigt die vorgeschlagene Oberfläche mit Grund vor dem Anlegen; ändern oder offen lassen geht | `VerschnittPage.test.tsx`, `planaufruf.test.ts`, `e2e/verschnitt-uebernahme.spec.ts` |
| axe und Bilder hell/dunkel | `e2e/a11y.spec.ts`, `e2e/visual/verschnitt.visual.ts` |

## Abrundung Welle 8

| Kriterium | Test |
| --- | --- |
| Artikelsuche mit Maß: genau diese Dicke oder dieses Format zuerst, gleiche Treffer wie nach Nummer, Seiten ohne Lücken, eigene Sortierung geht vor; „PE 1000“ und „PA 6“ sind keine Dicke | `SuchmasseTests`, `LagerplattenDatenbankTests` „Suche_mit_Mass…“, `e2e/suche.spec.ts` |
| Toleranz ganzer gehobelter Platten an den Grenzen 30, 30,1, 120, 120,1 mm; pressblank und Zuschnitt unverändert; je Position änderbar, im PDF, in der neuen Version; Recht, Konflikt, verdrehte Grenzen | `BelegangabenTests`, `AngebotDatenbankTests` „Ganze_gehobelte_Platte…“, `BelegangabenPage.test.tsx`, `Angebotspositionen.test.tsx`, `e2e/angebot-telefon.spec.ts` |
| Preisliste als PDF: Mengenstufen statt Beträge, Demobeleg, Anschrift, nichts Internes, nicht mehr nach Ablauf oder Rückzug, Recht | `AufbauTests`, `PreisePflegeDatenbankTests` „Preisliste_als_PDF…“, `e2e/preise.spec.ts` |
| Startseite der Leitung mit VA25 ohne Scrollen bei 1707×960 | `e2e/leitung.spec.ts` |
| VA22: × ganz sichtbar bei 1280 px, auch mit Rollbalken | `e2e/angebot.spec.ts` |

## Pressen (`ressourcen`, Paket P1)

| Kriterium | Test |
| --- | --- |
| Rohdicke, Zyklus und Zeit je Platte von Hand gerechnet; Grenze genau 100 und 100,1 mm; Überschneidung, Lücken, Vorrang der Presse; Gründe je Presse | `PressenTests` |
| Angaben am Arbeitsplatz und Format der Pressform | `StammdatenRegelnTests`, `BetriebsmittelregelnTests` |
| Pflege, Konflikt, Protokoll, Rechte, Sperren beim Löschen, Demopaket, Formate in KA31 | `PressenDatenbankTests` |
| Alle Testdatenpakete (SCC4) nacheinander, doppelt, in beiden Reihenfolgen und nach dem Zurücksetzen; jeder Knopf ist zu treffen | `PressenDatenbankTests` „Alle_Zusatzpakete…“, `e2e/app.spec.ts` „Mandanten (SCC4)…“ |
| Formular, Sätze, Warnung bei Pressformat und Plattendicke | `pressen.test.ts` |
| Ablauf CR02, CF01, OP4P, KA31; Werker nur lesend | `e2e/pressen.spec.ts` |
| axe und Bilder hell/dunkel (vorgegebene Daten) | `e2e/a11y.spec.ts`, `e2e/visual/pressen.visual.ts` |

## Dokumente (`dms`-Minimum)

| Kriterium | Test |
| --- | --- |
| Typ am Inhalt, Erlaubnisliste, gesäuberte Namen (Pfade, Umbrüche, Leserichtung), Vorschlag der Art | `DateitypTests` (mit FsCheck), `DokumenteDatenbankTests` „Angriffsfaelle …“ |
| Gleicher Name = neue Version, gleicher Inhalt = nichts, Konflikt bei veraltetem Stand; gleichzeitiges Ablegen lückenlos, Inhalt je Mandant einmal | `AblageregelnTests`, `DokumenteDatenbankTests` |
| Freigegebener Index: Zeichnung und STEP nur mit Recht und Grund ersetzbar, auch nicht über die Dokumentart | `AblageregelnTests`, `DokumenteDatenbankTests`, `Dokumentekarte.test.tsx`, `e2e/dokumente.spec.ts` |
| Rechte über das Objekt, auch über die Id; fremder Mandant, unbekannte Objektart → 404; Rollen; CSRF, 401, 503 | `DokumenteDatenbankTests`, `DmsHostTests`, Architekturtests |
| Dokumente der Kalkulation (Einkaufspreise) nur mit `kalkulation.details.sehen`: Liste, Zahl, Inhalt, Verlauf, Ablegen, auch über die Id; keine Karte und kein Zähler in KA02 | `DokumenteDatenbankTests` „Dokumente_der_Kalkulation_nur_mit_Recht…“, `e2e/dokumente.spec.ts` |
| Aufgabe „Artikel freigeben“ führt zur Zeichnung des offenen Index und erledigt sich; Löschen nimmt Aufgabe und Dokumente mit | `e2e/zusammenspiel.spec.ts` |
| Auslieferung: fester Typ, `nosniff`, CSP, nur PDF und Bilder im Browser | `DokumenteDatenbankTests` |
| Große Datei unverändert zurück (40 MB, 35 MB über den echten Server), ein Byte zu viel → 413 ohne Reste; abgeschnittene Übertragung hinterlässt nichts | `DokumenteDatenbankTests`, `e2e/dokumente.spec.ts` |
| Entfernen nur mit Recht und Grund als Kennzeichen; gelöschte Objekte geben Dokumente nicht an gleichnamige neue weiter | `DokumenteDatenbankTests`, `e2e/dokumente.spec.ts` |
| Ziehen, Wählen, Einfügen, mehrere Dateien, Ablage neben der Fläche verlässt die Seite nicht; MM05 samt Zeichnung in einem Zug | `dokumente.test.ts`, `Dokumentekarte.test.tsx`, `e2e/dokumente.spec.ts` |
| axe und Bilder hell/dunkel | `e2e/a11y.spec.ts`, `e2e/visual/dokumente.visual.ts` (feste Antworten aus `e2e/dokumente-ansichten.ts`) |

PDF in der Ansicht: Der Testbrowser hat keinen PDF-Betrachter; geprüft von Hand mit Chromium und Edge (`channel`).

## Paket 7b: Lange Listen und Betrieb unter Last

| Kriterium | Test |
| --- | --- |
| Seiten ohne Lücken und Doppelte, auch bei gleichen Sortierwerten und wechselnder Reihenfolge der Datenbank; Zeilen ohne Wert am Ende | `ListenTests` (FsCheck), `ListenDatenbankTests`, `e2e/listen.spec.ts` |
| Grenzen (Seite, höchstens 200 Zeilen, Suche, Nummern, Sortierfeld) an jedem Listenendpunkt → 400 am Feld | `ListenTests`, `ListenDatenbankTests` (findet die Endpunkte selbst) |
| Kein GET-Endpunkt liefert unbegrenzt: seitenweise oder begründete Ausnahme; Sortierfelder sind Felder der Zeile | `ListenendpunktTests` (Architektur) |
| Nach verborgenen Feldern sortiert niemand (403 mit Schlüssel), alle Rollen und Listen | `ListenDatenbankTests`, `e2e/listen.spec.ts` (Vertrieb) |
| Kennzahlen der Kalkulationsliste = Schnappschuss, auch nach Ändern, im Altbestand und ohne Schnappschuss | `ListenDatenbankTests`, `KalkulationAltbestandDatenbankTests` |
| Personen am Partner in beiden Schreibweisen, nur mit Feldrecht; Name vor Ort auch in anderer Schreibweise | `PartnerDatenbankTests` „Suche_findet…“, „Genaue_Nummer…“ |
| Umlaut und Umschrift finden einander in allen Listen; wie getippt zuerst; 20.000 Artikel über den Index | `tests/suchfaelle.json`, `SuchtextTests`, `SucheDatenbankTests` „Umlaut_und_Umschrift…“, `suche.test.ts`, `Auswahlliste.test.tsx` |
| Getipptes geht nicht verloren, wenn die Seite im selben Augenblick den Fokus setzt; kein neues Formular liest den Feldwert zu spät | `PartnerAnlegenPage.test.tsx`, Lint-Regel `twerp/ereigniswert` mit `tools/eslint-ereignis.test.mjs` |
| Suchspalte findet wie Server und Browser (`tests/suchfaelle.json`, Umlaute), Trigramm-Index an allen drei Tabellen | `ListenDatenbankTests`, `SucheDatenbankTests` |
| `pg_trgm` ohne Superuser; Sichern, Zurückspielen und Rückfall auf einen Stand davor | `PostgresEchtTests` (Wegwerf-Cluster) |
| Suche, Filter, Sortierung und Seite in der Adresse, „Zurück“, Neuladen, Seite hinter dem Ende, Alt+Bild | `listen.test.tsx` (fast-check), `Rahmen.test.tsx`, `e2e/listen.spec.ts` |
| Enter vor der Antwort gilt für das Ergebnis, nie für alte Zeilen (Suchfeld und Auswahlliste) | `Rahmen.test.tsx`, `Auswahlliste.test.tsx`, `e2e/listen.spec.ts` |
| Artikel, Charge und Eltern-Charge sucht der Server; „Zuletzt bearbeitet“ fragt nur nach den gemerkten Nummern | `Auswahlliste.test.tsx`, `zuletzt.test.ts`, `ListenDatenbankTests` |
| Im Betrieb keine SQL-Befehle im Protokoll; Antworten komprimiert, `/api/system` (Anmeldung, Benutzer) nie | `HostApiTests` |
| axe und Bilder hell/dunkel (Seiten, Sortierung, offene Suche) | `e2e/a11y.spec.ts`, `e2e/visual/material.visual.ts` |

### Lasttest (von Hand, nicht Teil von `test:all`)

`tools/lasttest.mjs` legt in der Entwicklungsdatenbank Schemas mit dem Präfix `lasttest_` an, füllt sie aus den Demodaten (50.000 Artikel, 50.000 Chargen,
20.000 Kalkulationen mit je 5 Arbeitsgängen) und misst gegen einen eigenen Host auf Port 5091. Vor größeren Datenübernahmen und nach Änderungen an Listen:

```powershell
dotnet build TwErp.slnx -c Release
node tools/lasttest.mjs anlegen
node tools/lasttest.mjs messen --vu 100,400 --dauer 60   # je Endpunkt, dann Büro-Mix mit Denkpausen
node tools/lasttest.mjs sql plan.sql                     # z. B. EXPLAIN ANALYZE, {p} = Präfix
node tools/lasttest.mjs aufraeumen
```

Ziel: 95 % unter 300 ms. Vergleich mit einem anderen Stand über `--exe <TwErp.Host.exe>`. Messwerte vom 22.12.2026 (Entwicklungsrechner, Host, Datenbank und
Lastgenerator zusammen; Median / 95 %, übertragene Größe):

| Messung | vorher | nachher |
| --- | --- | --- |
| Artikelliste, erste Seite | 3.279 / 4.006 ms, 71 MB | 38 / 119 ms, 50 KB |
| Artikel suchen, ein Treffer | 559 / 617 ms | 22 / 37 ms |
| Chargenliste, erste Seite | 942 / 1.122 ms, 31 MB | 15 / 48 ms, 18 KB |
| Chargen suchen, ein Treffer | 836 / 1.114 ms | 13 / 38 ms |
| Kalkulationsliste, erste Seite | 5.345 / 7.209 ms, 9 MB | 10 / 32 ms, 9 KB |
| „Zuletzt bearbeitet“: Artikel | 2.218 / 3.020 ms, 74 MB | 5 / 8 ms, 2 KB |
| Büro-Mix 100 Benutzer | 3.191 / 14.585 ms, 11 von 365 gescheitert | 16 / 54 ms, kein Fehler |
| Büro-Mix 400 Benutzer | nicht benutzbar, 502 von 720 gescheitert | 16 / 60 ms, kein Fehler |

## Paket 9a: Aufgaben, Fristenwächter und Grundlage der Automatik

| Kriterium | Test |
| --- | --- |
| Frist in Arbeitszeit über Feiertag, Wochenende, Feierabend und beide Zeitumstellungen (Referenzwerte von Hand); zwischen Beginn und Frist liegen genau die Arbeitsstunden, Minute für Minute gegengezählt | `ArbeitszeitTests` (FsCheck), Betriebskalender: `VorgangDatenbankTests` |
| Keine doppelte Aufgabe je Anlass; vom System Erledigtes öffnet sich wieder, von Hand Erledigtes nicht; zweimal abgleichen ändert nichts | `AufgabenregelnTests` (FsCheck), `VorgangDatenbankTests` |
| Zwei Host-Instanzen gleichzeitig wirken einmal (Aufgabe, Verlauf, Protokoll) | `VorgangDatenbankTests` |
| Nach einem Stillstand wird nachgeholt, je Lauf höchstens eine Eskalationsstufe; Kette je Rolle, Rollen ohne Leserecht werden übersprungen | `VorgangDatenbankTests`, `AufgabenregelnTests` |
| Vorartikel, dem nur die Freigabe fehlt, und neuer Index in Arbeit → Aufgabe der AV, mit der Freigabe erledigt | `VorgangDatenbankTests` |
| Prüffrist naht oder ist überschritten → Aufgabe zum Prüfdatum, mit der nächsten Frist erledigt | `VorgangDatenbankTests`, `e2e/aufgaben.spec.ts` |
| Ohne Leserecht am Objekt keine Zeile, keine Zahl, kein Einzelabruf, keine Aktion; gelöschtes Objekt verrät keinen Text; Mandanten getrennt | `VorgangDatenbankTests` |
| Automatik je Mandant abschaltbar, zieht offene Aufgaben zurück, nur mit Recht; Kennung, Rücknahme und Vorgangstyp im Manifest geprüft | `VorgangDatenbankTests`, `PlattformTests`, `e2e/aufgaben.spec.ts` |
| Änderungsprotokoll und Verlauf zeigen „vom System“ mit Automatik | `VorgangDatenbankTests`, `aufgaben.test.ts`, `e2e/aufgaben.spec.ts` |
| Vorschlagsspeicher: ein offener Vorschlag je Feld, erste Entscheidung zählt, ausgeschaltet kein Vorschlag | `VorgangDatenbankTests` |
| Annehmen, weitergeben (nur an Berechtigte), zurückstellen, kommentieren, erledigen mit Begründung, wieder öffnen; Konflikt mit „Neu laden“ | `VorgangDatenbankTests`, `AufgabenPage.test.tsx`, `e2e/aufgaben.spec.ts` |
| Zähler in der Kopfleiste, Startseite mit direktem Weg zum Objekt; der Zähler verlängert die Sitzung nicht | `AufgabenPage.test.tsx`, `VorgangDatenbankTests`, `e2e/aufgaben.spec.ts` |
| axe und Bilder hell/dunkel | `e2e/a11y.spec.ts`, `e2e/visual/aufgaben.visual.ts` |

## Kalkulation Paket 3: Artikel mit Index, Versionen, Material

| Kriterium | Test |
| --- | --- |
| 50 Teile bei 4 je Zuschnitt → 13 Zuschnitte, 45,3375 kg; je Staffelmenge und je Los eigens aufgerundet; Preis je kg, Zuschnitt, m, m²; Verschnitt, Kaufteil, Beistellung (Sollwerte von Hand) | `MaterialpositionTests` |
| Zwischenstärke 23 aus 25 mm: Material nach Ausgangsdicke, Abtrag und Späne; großer Abtrag meldet, sperrt nicht; pressblank wird nicht gehobelt | `MaterialpositionTests`, `KalkulationVersionenDatenbankTests` |
| Mehr Teile je Zuschnitt nie mehr Einsatz; ein Teil je Zuschnitt = Pauschale von früher; Endstärke ändert nie den Preis; Zeitbezug mit einem Teil = je Teil | `MaterialpositionTests` (FsCheck) |
| te je Zuschnitt, je Aufspannung, je Teil | `MaterialpositionTests`, `e2e/kalkulation-versionen.spec.ts` |
| Zuschnittgewicht je Form aus der Geometrie des Moduls Material, Meldung am fehlenden Maß | `HalbzeugrechnerTests` |
| Statusautomat bei beliebigen Folgen: höchstens eine in Arbeit, eine freigegeben, Festes bleibt fest | `VersionsregelnTests` (FsCheck) |
| Freigabe nur mit Recht (nicht AV), mit Artikel, Index und aktuellem Ergebnis; danach unveränderlich über jeden Weg; neue Version mit Grund rechnet gleich; acht gleichzeitige Freigaben → eine | `KalkulationVersionenDatenbankTests` |
| Vertrag liefert nur freigegebene und abgelöste Versionen; Ereignis in derselben Transaktion; Kosten, Richtpreis und Preisgrenze fehlen ohne Feldrecht | `KalkulationVersionenDatenbankTests`, `PaketBDatenbankTests`, `PlattformTests` |
| Artikel und Index geprüft: gesperrter Index nicht wählbar, älterer freigegebener schon; ohne Artikel nur ausdrücklich | `KalkulationVersionenDatenbankTests`, `materialFormular.test.ts`, `e2e/kalkulation-versionen.spec.ts` |
| Materialpreis: gesicherte Kalkulation behält ihren Preis und meldet die Abweichung (B7), freigegebene ändern sich nie; fehlend oder abgelaufen wird gemeldet; keine Abfrage über eine Proberechnung; ohne Modul Preise von Hand | `EinsatzpreiseDatenbankTests`, `KalkulationVersionenDatenbankTests`, `materialFormular.test.ts`, `e2e/materialpreise.spec.ts` |
| Wiederholteil: letzte freigegebene Kalkulation mit Alter, Preisen damals und heute, Abweichungen; Übernahme ergibt den genannten Preis | `KalkulationVersionenDatenbankTests`, `e2e/kalkulation-versionen.spec.ts` |
| Kalkulierter Artikel: nicht löschbar, bei Version in Arbeit nicht archivierbar, für den Vertrieb nicht mehr zu berichtigen; neuer Index nennt offene Kalkulationen | `KalkulationVersionenDatenbankTests`, `e2e/kalkulation-versionen.spec.ts` |
| Aufgabe an den Vertrieb nach der Freigabe, neue Version ersetzt sie, abschaltbar | `KalkulationVersionenDatenbankTests` |
| Verschobene Arbeitsgänge behalten Sätze und Preis | `KalkulationVersionenDatenbankTests`, `materialFormular.test.ts`, `e2e/kalkulation-versionen.spec.ts` |
| Migration M6 vom Stand v2026.12.17: Version 1 in Arbeit, Preis und Schnappschuss unverändert, zweimal ohne Wirkung, zurück und wieder vor | `KalkulationAltbestandDatenbankTests` |
| Oberfläche in m² für Quader, Zylinder, Hülse (von Hand), symmetrisch und monoton | `VersionsregelnTests` |
| Werkstoffgruppe, Rohteil und Teile je Zuschnitt stehen in der neuen Detailkalkulation; Rohteil aus dem Detail als Vorschlag fürs Material | `materialFormular.test.ts`, `e2e/kalkulation-versionen.spec.ts` |
| axe und Bilder hell/dunkel (Version mit Vergleich, Wiederholteil, Richtpreise) | `e2e/a11y.spec.ts`, `e2e/visual/kalkulation-versionen.visual.ts` |
| Mutationstest nur `Materialposition.cs` und `Staffelregeln.cs`: 96,5 % (vorher 68,8 %) | Stryker |

## Kalkulation: Preise für Fremdleistungen (KA12) und Schnellkalkulation (A3)

| Kriterium | Test |
| --- | --- |
| Je Stück, kg, m² und pauschal mit Mindestpreis, Transport und Staffelgrenzen (knapp darunter, genau, darüber) von Hand gerechnet; Referenzpreise 25,03 / 202,35 / 217,27 / 29,62 € unverändert | `FremdleistungTests` |
| Staffel: beliebige gültige Staffeln treffen genau eine Stufe; ohne Staffel rechnet alles wie zuvor | `FremdleistungTests` (FsCheck) |
| Günstigster gültiger Preis mit Begründung; abgelaufene, noch nicht gültige und nicht rechenbare zählen nicht | `FremdleistungTests`, `SchnellkalkulationDatenbankTests` |
| Stand von damals bleibt, Abweichung wird gemeldet und nur auf Knopfdruck übernommen; von Hand geändert löst sich die Verbindung | `SchnellkalkulationDatenbankTests`, `fremdleistungen.test.ts`, `e2e/schnellkalkulation.spec.ts` |
| Gewicht oder Losgröße kommt nach der Art: Preis wird nachgeholt, überholte Antworten zählen nicht | `fremdhilfe.test.tsx` |
| Rechte und Feldrecht Kosten für KA12, Vorschlag und Kalkulation; Vertrieb gesperrt | `SchnellkalkulationDatenbankTests`, `e2e/schnellkalkulation.spec.ts` |
| Folge rechnet gleich der Handeingabe; Zeiten eines Ähnlichteils zählen als geschätzt | `arbeitsgangfolgen.test.ts`, `FolgenTests` |
| Ähnlichkeit: Reihenfolge, Gründe, Schreibweisen des Werkstoffs | `FolgenTests` |
| Fünf Positionen nur mit der Tastatur, keine Eingabe verloren; Blättern fragt bei Ungesichertem; Zuweisen per Tastatur | `e2e/schnellkalkulation.spec.ts` |
| Zwei Bearbeiter: Sammeländerung, Folge und Preis mit altem Stand werden abgewiesen; fremde Position bleibt schreibgeschützt | `SchnellkalkulationDatenbankTests`, `e2e/schnellkalkulation.spec.ts`, `e2e/anfragen.spec.ts` |
| Migration vom Stand v2026.12.19: vorhandene Fremdarbeitsgänge unverändert, zurück und wieder vor | `FremdleistungMigrationDatenbankTests` |
| Kein Überlauf und lesbare Bezeichnung bei 1024, 1280 und 1707 px mit Zeichnung; axe und Bilder hell/dunkel | `e2e/schnellkalkulation.spec.ts`, `e2e/a11y.spec.ts`, `e2e/visual/anfragen.visual.ts` |

## Kalkulation Paket 4: Baugruppen und Kostenbausteine

| Kriterium | Test |
|---|---|
| Ein- und zweistufige Baugruppe, Ausschuss, Einmalkosten, Kaufteil, Fremdstaffel genau an der Grenze von Hand gerechnet; Summe = Teile plus eigene Kosten | Domänentests in `TwErp.Kalkulation.Tests` (mit FsCheck) |
| Übernommener Stand bleibt, bis jemand den neuen übernimmt; gleichzeitige Änderung → 409; Kreise und zu tiefe Bäume abgewiesen; verwendete Teile nicht löschbar | `BaugruppenDatenbankTests`, `e2e/baugruppen.spec.ts` |
| Teile mit freigeben: Vorschau von unten nach oben, ganz oder gar nicht, Hindernis eines Teils verhindert alles, veraltete Vorschau → 409 | `BaugruppenDatenbankTests`, `kalkulationsteil.test.ts`, `e2e/baugruppen.spec.ts` |
| Die getippte Nummer steht in der Auswahl vorn, auch bei vielen neueren Kalkulationen mit denselben Ziffern | `BaugruppenDatenbankTests` „Auswahl_nennt…“ |
| Kalkulationen aus v2026.12.20 rechnen nach dem Update gleich | `FremdleistungMigrationDatenbankTests` |

## Geschäftspartner (`partner`, Pakete 1 und 2)

| Kriterium | Test |
|---|---|
| Interessent braucht nur den Namen, bekommt sofort seine Nummer; Wechsel zum Kunden prüft „fehlt noch“, nichts wird neu erfasst | `PartnerDatenbankTests` „Interessent_braucht_nur_den_Namen…“, `PartnerregelnTests`, `e2e/partner.spec.ts` |
| Name, Ort und Telefon genügen nach einem Anruf; mit Ansprechpartner gehören die Kontaktdaten der Person | `PartnerDatenbankTests` „Drei_Angaben…“, `e2e/partner.spec.ts` |
| Ein Stammsatz bei mehreren Rollen, dieselbe Nummer; aktive Rollen verschwinden nicht | `PartnerDatenbankTests`, `e2e/partner.spec.ts` „Dublettenhinweis beim Tippen…“ |
| Nummern sechsstellig ab 100000, bei gleichzeitigem Anlegen eindeutig, unveränderlich; veraltete Version 409 | `PartnerDatenbankTests` |
| Schreibweisen und Rechtsformen desselben Namens fallen zusammen, die Form ist idempotent | `NamensformTests` (FsCheck) |
| Dublettenhinweis über Name, Ort, USt-IdNr., E-Mail-Domäne, Telefon; ohne Verbot; keine Gründe aus verborgenen Feldern; abschaltbar | `DublettenregelTests`, `PartnerDatenbankTests` |
| USt-IdNr.: Aufbau je Land, Prüfziffer je Verfahren mit handgerechnetem Referenzwert, jeder einzelne Tippfehler (DE) fällt auf | `UstIdNrTests` (FsCheck) |
| Rechte und Feldrechte je Rolle; Schreiben ohne Feldrecht lässt verborgene Angaben stehen | `PartnerHostTests`, `PartnerDatenbankTests`, `PaketBDatenbankTests` (generisch), `e2e/partner.spec.ts` „nur lesen“ |
| Auftragssperre: Angebot mit Warnung, Auftrag gesperrt; Liefersperre eigene Stufe; eine Sperre mehr lockert nie; Frist; Ereignis ohne Grund | `SperrregelTests` (Tabelle, FsCheck), `PartnerDatenbankTests` |
| Engere Geltung gewinnt; die Sperre einer Lieferadresse geht ohne Adresse nicht verloren | `VorgabenTests` (FsCheck gegen unabhängige Suche) |
| „Kein Regenerat“ wirkt sofort an Charge und Artikel, auch über Lieferadresse, Artikel und ersetzten Satz; Unbekanntes nie zulässig | `PartnerDatenbankTests` „Kein_Rezyklat…“, `e2e/partner.spec.ts` |
| Ansprechpartner im Protokoll nur mit Feldrecht; nach dem Anonymisieren weder im Satz noch im Protokoll | `PartnerDatenbankTests` „Ansprechpartner_im_Protokoll…“ |
| Je Adressart eine Vorgabe, Teile gleichzeitig anlegen; Löschen nur ohne Verwendung; Mandanten getrennt; Dokumente nach Recht | `PartnerDatenbankTests` |
| Mindestauftragswert: eigener Wert vor Standard, 0 bleibt 0, Unsinn abgewiesen; neuer Standard wirkt nur auf Kunden ohne eigenen Wert; Vertrieb ändert das Feld, nicht den Standard; Protokoll, Feldrecht, Import, Migration mit vorhandenen Kunden | `MindestwertTests` (FsCheck), `MindestauftragswertDatenbankTests`, `Rollenkarte.test.tsx`, `partner.test.ts`, `e2e/partner.spec.ts` |
| Partnerwahl: Wert ist die Nummer, Text allein keine Wahl, Schnellanlage und „Diesen nehmen“ | `Partnerwahl.test.tsx`, `e2e/partner.spec.ts` |
| axe und Bilder hell/dunkel | `e2e/a11y.spec.ts`, `e2e/visual/partner.visual.ts` (Ansichten in `e2e/partner-ansichten.ts`) |

### Überführung (Paket 3, BP08 und BP09)

| Kriterium | Test |
|---|---|
| Zuordnen über alle Module und Zurücknehmen ergibt den Ausgangsstand; freigegebene Kalkulation Zeile für Zeile unverändert; Löschschutz; spätere Handänderungen bleiben | `UeberfuehrungDatenbankTests` „Zuordnen_ueber_alle_Module…“, „Ruecknahme_laesst…“, `e2e/ueberfuehrung.spec.ts` |
| Gleiche Zeichnung in zwei Schreibweisen wird nie ausgeführt, bis ein Mensch einen Artikel ersetzt; danach führt jeder Weg zum gültigen | `UeberfuehrungDatenbankTests` „Gleiche_Zeichnung…“, `Ueberfuehrung.test.tsx`, `e2e/ueberfuehrung.spec.ts` |
| Gleichzeitig zuordnen, ersetzen, erfassen: ein Lauf gewinnt, ein Artikel je Teil; scheitert ein Modul, ist nichts geändert | `UeberfuehrungDatenbankTests` „Gleichzeitig…“, „Scheitert_ein_Modul…“ |
| Vorschläge mit Grund, eindeutig nur ohne ebenso guten zweiten; nichts ist vorgewählt | `ZuordnungsregelTests` (FsCheck), `ueberfuehrung.test.ts`, `Ueberfuehrung.test.tsx` |
| Neue Erfassungen tragen die Nummer, Freitext bleibt möglich; Sperre und Regeneratvorgabe stehen am Beleg | `UeberfuehrungDatenbankTests` „Neue_Erfassungen…“, `Kundenname.test.tsx`, `e2e/ueberfuehrung.spec.ts` |
| Lieferanten aus KA12 und an Fremdarbeitsgängen: eigener Bezug neben dem Kunden, freigegebene Kalkulation unverändert, Löschschutz, Rücknahme lässt Handänderungen | `UeberfuehrungDatenbankTests` „Lieferanten_von_Fremdleistungen…“ |
| Zwei Kunden mit gleichem Kurznamen: Vorschau und Übernahme einer Teileliste folgen der Partnernummer der Anfrage | `UeberfuehrungDatenbankTests` „Teileliste_nimmt_den_Partner…“ |
| Strg+S in MM05 während des Auslesens: sagt, worauf es wartet, legt danach an; Unsicheres und Weiterschreiben halten an | `VorartikelPage.test.tsx`, `e2e/dokumente.spec.ts` |
| Beliebige Dateien werfen nie; Zeichensätze, Trennzeichen, Anführungszeichen, Grenzen; geschrieben und gelesen ist gleich | `DateileserTests` (FsCheck) |
| Deutsche Schreibweisen (Land, PLZ ohne Null, gerundete Telefonnummern); Personen nie von selbst, nie gemerkt | `ImportleserTests`, `UeberfuehrungDatenbankTests` „Import_ganz_oder_gar_nicht…“ |
| Import ganz oder gar nicht, zweiter Lauf ohne Doppel, 5.000 Zeilen, drei gleichzeitige Läufe legen einmal an, voller Nummernkreis | `ImportdublettenTests` (FsCheck), `UeberfuehrungDatenbankTests` „Import_…“ |
| Rechte je Rolle; Vorlage ohne Personen | `PartnerHostTests` |
| Migration vom Stand v2026.12.19 vor, zurück und vor: Kundennamen bleiben, nichts ist zugeordnet | `UeberfuehrungDatenbankTests` „Migration_vom_Stand…“ |
| axe und Bilder hell/dunkel | `e2e/a11y.spec.ts`, `e2e/visual/ueberfuehrung.visual.ts` (Ansichten in `e2e/ueberfuehrung-ansichten.ts`) |
| Kundenname als Text mit Vorschlägen aus dem Stamm (Artikel, Vorartikel, Kalkulation, Betriebsmittel); Teiltreffer ersetzen nie den getippten Namen; ohne Recht oder Antwort gewöhnliches Feld | `Kundenname.test.tsx`, `e2e/zusammenspiel.spec.ts` |

## Verkaufspreise (`preise`, Pakete 1 bis 4)

| Kriterium | Test |
|---|---|
| Rechenbeispiele 2 bis 7 und 9 des Konzepts mit Rechenweg im Kommentar | `PreisfindungTests` |
| Höherer Rang gewinnt immer; Reihenfolge egal; Stufe ab ihrer Grenze; außerhalb der Gültigkeit kein Preis; kein Treffer nie 0; Rundung | `PreisfindungEigenschaftsTests` (FsCheck), `GeldrundungTests` |
| Liste prüfen: doppelte Zeilen, Dickenbereiche getrennt oder ineinander, Staffel ab 0 | `ListenregelnTests` |
| Entwurf, Freigabe, neue Version, Rückzug; freigegeben unveränderlich; gleichzeitige Zugriffe; Löschschutz für Kunde, Artikel und Werkstoff; Mandanten getrennt | `PreiseDatenbankTests` |
| Blätter unter einer ersetzten Kundennummer gelten für den Nachfolger; sein eigenes Blatt geht vor | `PreiseDatenbankTests` |
| Rechte je Rolle; Preise im Protokoll nur mit Recht | `PreiseHostTests`, `PreiseDatenbankTests` |
| Migration zurück und vor | `PreiseDatenbankTests` |
| Auskunft bei 200 Listen und 50.000 Zeilen: höchstens 22 Befehle und 900 gelesene Seiten, mit alter und frischer Statistik; 50 Blätter kosten höchstens das 8-fache einer Auskunft ohne Kunden im selben Lauf | `PreiseDatenbankTests` „Auskunft_bleibt…“, `PreisePflegeDatenbankTests` „Volle_Listen…“ |
| Abfragen bleiben übersetzt, auch wenn der Host zweitausend andere kennt | `PreiseDatenbankTests` „Abfragen_bleiben…“ |
| Zuschnitt: Platte und Zwischenstärke wählen, Gewicht vor dem Hobeln, ganze Zuschnitte, Rundungsstufe, Mindestpreis; Beispiele 1, 2, 6, 8 und 15 | `ZuschnittTests`, `PreiseDatenbankTests` „Zuschnitt_…“ |
| Verlangte Neuware oder Regenerat, Farbe und Oberfläche werden nie übergangen; passende Platte als Vorschlag, sonst kein Preis und kein Ausgeben | `ZuschnittTests` (FsCheck), `AngebotDatenbankTests` „Verlangte_Neuware…“, `Angebotspositionen.test.tsx`, `PreisauskunftPage.test.tsx` |
| Zuschnitt für den Beleg: Material, Endmaß, Oberfläche, Kanten; gehobelt oder pressblank wird gefragt, nie geraten; Zwischenstärke immer gehobelt | `ZuschnittTests`, `PreiseDatenbankTests`, `PreisauskunftPage.test.tsx`, `e2e/preise.spec.ts` |
| Belegzeilen: Beispiele 10 bis 14, 180 € bei 250 € → 70 €, genau 250 €, eigener Wert, 0; feste Reihenfolge, Mindestauftragswert hängt nie an Zuschlägen | `BelegrechnungTests`, `BelegregelnEigenschaftsTests` (FsCheck) |
| Größere Menge billiger: 33 Stk 667,92 €, 34 Stk 627,30 €; Grenze, mehrere Grenzen, Mindestauftragswert; gleich der Vollsuche; nie in Hinweis, Rechenweg oder Belegzeile | `PreisfindungTests`, `BelegrechnungTests`, FsCheck in beiden Eigenschaftstests |
| Matrix: Zeilen und Zellen sind dieselben Daten, Pfeile, F2, Einfügen aus einem Tabellenprogramm | `preismatrix.test.ts`, `Preismatrix.test.tsx`, `e2e/preise.spec.ts` |
| Migration vom Stand von Paket 1 mit Daten: Listen bleiben, Vorgaben Cent und Auffüllen | `PreiseDatenbankTests` „Migration_vom_vorigen_Stand…“ |
| Bedienung mit Tastatur, Konflikt, Rollen; axe und Bilder hell/dunkel, auch 1280 px | `preise.test.ts`, `PreisauskunftPage.test.tsx`, `PreisregelnPage.test.tsx`, `e2e/preise.spec.ts`, `e2e/a11y.spec.ts`, `e2e/visual/preise.visual.ts` (Ansichten in `e2e/preise-ansichten.ts`) |

### Vereinbarung und Pflege (Paket 3)

| Kriterium | Test |
|---|---|
| 6,80 → 6,46 frei, 6,45 wartet; je Stufe, je 100, fremde Währung, kleine Schritte, früher Beginn; niemand entscheidet über Eigenes; gleichzeitig freigeben und ändern: genau eines gewinnt; Liste, Sammeländerung, Bestand | `PreisfreigabeTests`, `VereinbarungsfreigabeDatenbankTests`, `VereinbarungPage.test.tsx` |
| Freigegebene Vereinbarung ist im Auftrag ein gefundener Preis, eine wartende nicht; freigegebenes Angebot reicht | `AuftragFreigabeDatenbankTests`, `AngebotAbschlussDatenbankTests` |
| Rang Vereinbarung → Kundenblatt → Standard, auch wenn sie teurer ist; Grenztage einschließlich; Überschneidung; anderer Index, andere Menge; keine zweite Rundung | `VereinbarungTests` (von Hand und FsCheck), `PreisePflegeDatenbankTests` „Vereinbarung_gilt_vor…“ |
| Sammeländerung: Rundung von Hand, nichts rückwirkend, alles oder nichts, zurücknehmbar bis zur Freigabe | `SammelaenderungTests`, `PreisePflegeDatenbankTests` „Sammelaenderung…“, „Entwurf_einer…“, `e2e/preise.spec.ts` „VK15 …“ |
| CSV: „1.250“ hält an, Fehler je Zeile, Spalten gemerkt, Original im dms | `PreisdateiTests` (von Hand und FsCheck), `PreisePflegeDatenbankTests` „Einlesen…“, `e2e/preise.spec.ts` „CSV einlesen …“ |
| Kundenpreis ohne Recht oder beim falschen Kunden: nicht in Antwort, Suche, Aufgabe, Protokoll, Löschschutz | `PreisePflegeDatenbankTests` „Ohne_Recht…“, `PreiseHostTests` (Rollen), `e2e/preise.spec.ts` „VK19 …“ |
| Ablauf meldet eine Aufgabe, eine Folgeversion erledigt sie | `PreisePflegeDatenbankTests` „Ablaufende…“ |
| Materialpreise (VK16): Rang, Stichtag, Einheiten kg, m, m², Stk und Rundung von Hand und mit Zufallsfällen | `EinsatzpreisfindungTests` (von Hand und FsCheck) |
| Materialpreis je Platte, m² oder m gilt über die Einheiten des Artikels auch je kg; geht das nicht, bleibt die Warnung in KA01 stehen | `EinsatzpreisfindungTests`, `EinsatzpreiseDatenbankTests` „Preis_je_Platte…“, `Materialkarte.test.tsx` |
| Übernahme aus KA13: Altwerte gelten bis zur Bestätigung, Vorschau weicht ab → 409, Rücknahme; alle Demokalkulationen mit Staffeln vorher und nachher gleich | `EinsatzpreiseDatenbankTests` „Uebernahme_aendert_keine…“, `e2e/materialpreise.spec.ts` |
| Materialpreis ohne Kostenrecht: nicht in Auskunft, Listen, Suche, Aufgaben, Protokoll, Fehlern, Rechenergebnis | `EinsatzpreiseDatenbankTests` „Ohne_Kostenrecht…“, `e2e/materialpreise.spec.ts` |
| `IPreisvereinbarung`: alle oder keine, zweiter Aufruf legt nichts an, Recht des Benutzers | `PreisePflegeDatenbankTests` „Vertrag_legt…“ |
| Abgelöste Vereinbarung heißt nicht „gültig“; alter Materialpreis nennt seinen letzten Tag; Vorschau der Preisrunde zeigt alt und neu | `PreisePflegeDatenbankTests` „Abgeloeste…“, `EinsatzpreiseDatenbankTests` „Alter_Preis…“, `Vertriebslisten.test.tsx` |
| Migration vom Stand 2026.12.23 mit Daten | `PreisePflegeDatenbankTests` „Migration_von…“ |
| Preisrunde über 200 Listen mit 50.000 Zeilen: höchstens 80 Befehle, je Liste höchstens doppelt so lange wie bei 20 Listen im selben Lauf | `PreisePflegeDatenbankTests` „Volle_Listen…“ |

## Angebote (`angebot`, Paket V, 1 bis 3)

| Kriterium | Test |
|---|---|
| Rechenbeispiele 1 bis 9 des Konzepts mit Rechenweg im Kommentar | `PreisrechnungTests` |
| Summe = Summe der zählenden Positionswerte, Alternativen ändern sie nie; Nachlass und Preis ineinander umrechenbar; Freigabegründe monoton; nur erlaubte Statuswechsel | `PreisrechnungEigenschaftsTests` (FsCheck) |
| Beleg trägt dieselben Zahlen wie das Angebot; Staffel ohne Summe; Endbetrag nur mit Schalter | `BelegTests`; das abgelegte PDF gelesen: `AngebotDatenbankTests` „Ausgeben…“ |
| Aus der Mappe ohne Eingabe, Preise bis zum Einzelwert von Hand; gleichzeitige Klicks ein Angebot; zwei Bearbeiter; `/rechnen` = Sichern | `AngebotDatenbankTests` |
| Werkstoff mit Nummer, Oberfläche, Zeichnung mit Index und Gewicht je Position; nie die Artikelnummer als Zeichnung; Fehlendes warnt; spätere Änderung der Anfrage ändert das Angebot nicht | `PositionsangabenTests`, `AngebotDatenbankTests` „Werkstoff…“ |
| Ausgegeben unveränderlich über jeden Weg, Versionen, PDF bytegleich; neuere Kalkulation erst auf Wunsch | `AngebotDatenbankTests` |
| Kosten und Zuschläge in keiner Antwort, keinem Fehler, keinem Protokoll; Preise ändern nur mit Recht; Rechte je Rolle | `AngebotDatenbankTests`, `AngebotHostTests`, `EndpunktschutzTests` |
| Auftragssperre warnt, Stammsatzsperre hält an; Löschschutz; Mandanten; Migration vom vorigen Stand mit Daten | `AngebotDatenbankTests` |
| Zuschläge, Auffüllen, Alternativen, Mengenhinweis mit Nachlass von Hand gerechnet, erst ohne Datenbank, dann bis ins PDF | `ZuschlagTests`, `BelegTests`, `AngebotDatenbankTests` (`AngebotZuschnittDatenbankTests.cs`) |
| Mengenhinweis nie im PDF; ohne Preislistenrecht weder Herkunft noch neuer Listenpreis; Mindestauftragswert nur mit Konditionenrecht | `AngebotDatenbankTests` „Mengenhinweis…“, „Mindestauftragswert…“ |
| Geholter Preis bleibt, bis ihn jemand neu holt; neue Mengen der Anfrage in neuer Version mit altem Nachlass | `AngebotDatenbankTests` „Preis_bleibt…“, „Neue_Mengen…“ |
| Fristzahl der Leitungsübersicht = Treffer der gefilterten Liste | `AngebotDatenbankTests` „Fristen…“ |
| Kopie und offene Positionen: Auswahl, alter und neuer Preis von Hand gerechnet, anderer Kunde, Preise von Hand nur auf Wunsch, Doppelklick, Bestand nach der Migration | `KopierregelnTests`, `AngebotDatenbankTests` (`AngebotKopieDatenbankTests.cs`), `Kopierdialog.test.tsx`, `e2e/angebot-kopie.spec.ts` |
| Kalkulierte Euro stehen nie als andere Währung im Angebot, eine zweite Person gibt frei und ihre Freigabe gilt; Absagetext in der Sprache des neuen Kunden, keine Angaben einer alten Zeichnung | `AngebotKopieDatenbankTests.cs` „Kein_Weg_bringt…“ (acht Wege), „Entwurf_mit_nicht_umgerechneter…“, „Kalkulierte_Euro…“, „Kopie_uebersetzt…“, `FreigabeTests` |
| Neue Preisliste stößt ihre Aufgabe zum Ablauf sofort an, im eigenen Mandanten | `VorgangDatenbankTests` „Neue_Preisliste…“ |
| MM07 rechnet Paare, während jemand einen der Artikel löscht: kein Serverfehler | `DublettenDatenbankTests` „Artikel_waehrend…“ |
| Freie Kalkulation ins Angebot: Preise, Einmalkosten, neue Fassung und Staffel, Rückfrage, Doppelklick; keine Kosten in Suche und Angebot | `AngebotDatenbankTests` (`AngebotFreieKalkulationDatenbankTests.cs`), `Kalkulationswahl.test.tsx`, `e2e/angebot-kalkulation.spec.ts` |
| Listenpreis ändert sich am Tag des Holens: Hinweis mit beiden Preisen | `AngebotDatenbankTests` „Eine_spaeter…“ |
| Nummer eines gesperrten Kunden wird in KA21 kein freier Text | `AnfrageDatenbankTests` „Nummer_eines…“, `Kundenname.test.tsx`, `e2e/welle12-kleines.spec.ts` |
| Demo-Systemverwalter sieht nur an und erreicht keinen anderen Mandanten; Ersteinrichtung bleibt offen | `PaketBDatenbankTests` „Demo_Systemverwalter…“, `e2e/welle12-kleines.spec.ts` |
| Zuschnitt am Telefon mit gezählten Eingaben und Klicks; Zeichnungsteil, Zuschnitt und Alternative | `e2e/angebot-telefon.spec.ts` |
| Verträge `IAnfragemappe`, `KalkulationInfo`, `KundeInfo` | `VertragTests`, `AngebotDatenbankTests` „Vertraege…“ |
| Freigabegrenzen je einen Cent darunter, genau und darüber (10.000,00 €, 5 %, Preisgrenze, 500,00 €), von Hand gerechnet; Verschlechterung hebt die Freigabe auf, Verbesserung nicht | `FreigabeTests` |
| Ausgeben gesperrt bis zur Freigabe; Vier-Augen auch für Administratoren; Preisgrenze in keiner Antwort und keinem Protokoll; Freigabe gegen gleichzeitige Änderung | `AngebotDatenbankTests` (`AngebotAbschlussDatenbankTests.cs`) |
| Nicht lieferbar: pressblank mit engerer Toleranz (VK33 und VA22), Zuschnitt größer als die Platte, Bruchteile zählbarer Einheiten; bestellt wird nur eine Version; größere Menge zum Listenpreis; Vereinbarung verdrängt nur bestätigt | `AngebotDatenbankTests` (`AngebotFundeDatenbankTests.cs`) |
| Neuer Zuschnitt ohne Sonderangaben des vorigen, Wechsel der Oberfläche, Einheit der Lagerplatte, Bestätigungen in der Oberfläche | `angebot.test.ts`, `Angebotspositionen.test.tsx`, `Abschlussdialoge.test.tsx`, `e2e/angebot-telefon.spec.ts` |
| Fristen in Arbeitstagen, Staffelwahl, Absage je Position, Bestellwert, Statusfolge | `AbschlussTests` |
| Annahme mit Warnungen, doppelte Bestellung, Preisvereinbarung, Anfrage folgt dem Angebot, Vertrag `IAngebotAnnahme`, Migration mit Daten | `AngebotDatenbankTests` (`AngebotAbschlussDatenbankTests.cs`) |
| Freigabeaufgabe nie an den, der sie anfordert; andere Bestellmenge zum Listenpreis mit Bestätigung; Bestellwert, Mindermenge und Kundensperre im Dialog | `AngebotDatenbankTests` „Wer_die_Freigabe…“, „Weniger_Zuschnitte…“, `Abschlussdialoge.test.tsx` |
| Vertrieb → Freigeber → Vertrieb; Versand, Nachfassen, Bestellung, Preisvereinbarung; Absage und Wieder öffnen | `e2e/angebot-abschluss.spec.ts`, `Abschlussdialoge.test.tsx`; axe und Bilder über `e2e/angebot-abschluss-ansichten.ts` |
| Beim Tippen hängt keine Antwort an der Preisgrenze, jeder gesicherte Versuch steht im Protokoll; genau 5 % Nachlass, auf Cent gerundet, ist frei, 1 Cent darunter nicht | `FreigabeTests`, `AngebotDatenbankTests` „Beim_Tippen_verraet_nichts…“ |
| Das Protokoll unterscheidet nicht zwischen Preisen über und unter der Preisgrenze, wenn die Freigabe schon aus einem anderen Grund nötig ist | `AngebotDatenbankTests` „Das_Protokoll_unterscheidet…“ |
| Jede Eingabe macht aus einer leeren Zeile eine angefangene, auch bei künftigen Feldern (Vergleich mit der Ausgangszeile) | `angebot.test.ts` |
| Bestelldatum entscheidet über Ablauf und Preisvergleich; Zukunft abgelehnt; Einmalkosten als eigene Zeilen; Meldung am fehlenden Häkchen | `AngebotDatenbankTests` „Rechtzeitig_bestellt…“ (`AngebotVertriebDatenbankTests.cs`), `Abschlussdialoge.test.tsx` |
| Offener Wert nach Teilabsage von Hand, in Angebot und Listen; einzelne Absage zurücknehmen mit Recht und Konflikt; Termin nach „Wieder öffnen“ | `FreigabeTests` „Offener_Wert…“, `AngebotDatenbankTests` „Teilabsage_trennt…“, „Wieder_geoeffnet…“, `Vertriebslisten.test.tsx` |
| Vereinbarter Preis mit Index in Arbeit: Klartext mit Zuständigkeit, nach der Freigabe holt „Preise neu holen“ Index und Preis | `VereinbarungTests`, `BelegangabenTests`, `AngebotDatenbankTests` „Vereinbarter_Preis_mit…“ |
| Weg Anfrage bis PDF, Tastatur, Konflikt, Rolle; axe und Bilder hell/dunkel, auch 1280 px | `angebot.test.ts`, `Angebotspositionen.test.tsx`, `e2e/angebot.spec.ts`, `e2e/a11y.spec.ts`, `e2e/visual/angebot.visual.ts` (Ansichten in `e2e/angebot-ansichten.ts`) |

## Aufträge (`auftrag`, Pakete 1 und 2)

| Kriterium | Test |
|---|---|
| Rechenbeispiele 1 bis 4, 6, 7, 9, 10 des Konzepts mit Rechenweg; höherer Rang gewinnt immer; frühester Termin monoton und ein Arbeitstag; Kopfstatus folgt aus den Positionen | `PreisfindungTests`, `TerminUndStatusTests` (FsCheck). Beispiel 5 rechnet `preise`; dass der Eingang der Stichtag ist: `AuftragDatenbankTests` „Wiederholteil…“ |
| Ein Klick am Angebot, gleichzeitige Klicks ein Auftrag; Preis, Mengen und Einmalkosten von Hand; PDF gelesen und gegen den Auftrag geprüft; danach unveränderlich, auch nach Änderung des Artikels | `AuftragDatenbankTests` „Auftrag_aus_dem_Angebot…“ |
| Zuschnitte am Telefon mit Mindestauftragswert; genaues Material, Oberfläche, Maß und Toleranz im PDF; englischer Beleg ohne deutschen Festtext | `AuftragDatenbankTests` „Zuschnitte_am_Telefon…“, „Auftragsbestaetigung_auf_Englisch“ |
| Genau 5 % und genau 500 € sind frei; Freigabe nur durch eine zweite Person und nur für den gesehenen Stand | `PreisfindungTests`, `AuftragDatenbankTests` „Preis_von_Hand…“ |
| Fremde Währung: Angebot in anderer Währung nennt keinen Preis; jeder Preis von Hand ohne Vergleich braucht eine zweite Person; die Freigabe nennt den Wert in der Währung des Angebots | `AuftragDatenbankTests` „Angebot_in_anderer_Waehrung…“, `PreisfindungTests` „In_anderer_Waehrung…“, `FreigabeTests` „Angebotswert_steht…“ |
| Andere Preiseinheit ist ein anderer Preis (Vier-Augen); gleiche Telefonbestellung am selben Tag ist ein Hinweis | `AuftragDatenbankTests` „Eine_andere_Preiseinheit…“, „Gleiche_Telefonbestellung…“ |
| Zugleich bestätigen gibt eine Bestätigung und Konflikte, kein Beleg mit ungesehenem Termin; Vorschlag ist immer ein Arbeitstag | `AuftragDatenbankTests` „Bestaetigen_zugleich…“, „Vorschlag_ist_ein_Arbeitstag…“ |
| Startseite der Arbeitsvorbereitung zählt Aufträge ohne Termin; angehängte Bestellung gilt als ungesichert | `LaunchpadPage.test.tsx`, `AuftragPage.test.tsx` |
| Zugesagte Lieferungen je Woche: Laden und Fehler heißen nicht „nichts zugesagt“ | `Terminlastkarte.test.tsx` |
| Zusage und Änderung zugleich; früher als möglich nur mit Grund; Beistellung ab Materialeingang | `AuftragDatenbankTests` „Zusage_und_Aenderung…“, `TerminUndStatusTests` |
| Sperrmatrix; Mandanten; Nur-Lesen und Arbeitsvorbereitung ohne Preis in Antwort, Ereignis und Protokoll | `AuftragDatenbankTests`, `AuftragHostTests` (je Rolle und Endpunkt), `EndpunktschutzTests` |
| Ohne Angebot, Preise, Belegdruck und Kalender benutzbar | `AuftragDatenbankTests` „Ohne_Nachbarmodule…“ |
| Neue Dokumentarten lassen abgelegte Dokumente unverändert; Demodaten | `AuftragDatenbankTests` „Migration_der_Belegarten…“, „Demoauftraege…“ |
| Fall 1 bis 3 mit gezählten Eingaben und Klicks, Konflikt, Tastatur, Rolle; axe und Bilder hell/dunkel, auch 1280 px und ohne Preise | `e2e/auftrag.spec.ts`, `e2e/a11y.spec.ts`, `e2e/visual/auftrag.visual.ts` (Ansichten in `e2e/auftrag-ansichten.ts`), `auftrag.test.ts`, `AuftragPage.test.tsx` |
| Abweichungen: −150,00 € (3,23 %) frei, −300,00 € (6,45 %) mit zweiter Person; andere Preiseinheit; genau an der Grenze; einstellbare Grenzen und Vorgabe 5 % / 500 € für bestehende Mandanten | `AbgleichTests`, `AuftragDatenbankTests` (`AuftragAbgleichDatenbankTests.cs`) |
| Angebotswert und Preis von Hand in fremder Währung: im Zweifel Freigabe, nie eine Grenze in Euro | `FreigabeTests`, `PreisfindungTests` |
| Abweichungsblock in der AB, deutsch und englisch, ohne Gründe und ohne Sonstiges; „Versand am“, „ab Werk“ nur bei passender Lieferbedingung | `AbweichungTests` (Druck), `AuftragAbgleichDatenbankTests.cs` |
| Falscher Artikel nur nach Gegenüberstellung und mit Grund; Name und Nummer eines Werkstoffs sind derselbe; Zusage bleibt bei gleichem Teil; der Auftrag bleibt bei der Arbeitsvorbereitung, solange dort etwas offen ist | `AuftragZuordnungDatenbankTests.cs`, `AuftragAbgleich.test.tsx` |
| Klärung, Aufgaben und Artikelfreigabe: eine Aufgabe für dieselbe Sache, Rückfrage und Antwort, Zurückgeben und erneut vorlegen | `AuftragAbgleichDatenbankTests.cs`, `VorartikelDatenbankTests`, `e2e/auftrag.spec.ts` |
| Arbeitsvorbereitung ohne Preise: Antworten, Abweichungen, Aufgaben, Ereignisse, Protokoll | `AuftragHostTests`, `AuftragAbgleichDatenbankTests.cs`, `e2e/auftrag.spec.ts` „Fall 4…“ |
| Kein Umweg um Abgleich und Freigabe: Die Zeile zu einem anderen Artikel bleibt, eine abgetippte Lieferbedingung braucht die zweite Person, ein neuer Artikel einen neuen Grund | `AuftragAbgleichSchutzDatenbankTests` |
| Der Normalfall kostet keinen Klick mehr; eine Abweichung ein Feld und zwei Klicks | `e2e/auftrag.spec.ts` (gezählt), `AuftragAbgleich.test.tsx` |
| Änderung nach der Bestätigung: Staffel neu geprüft, 15,39 % / 7,85 % / 8,68 % mit zweiter Person, viele kleine Schritte und Storno mit neuer Position umgehen nichts | `AenderungTests`, `AuftragAenderungDatenbankTests` |
| Summe aller Abweichungen: 400 € frei, 600 € mit zweiter Person; Aufschläge gleichen nichts aus; jede Änderung am Stand lässt die Freigabe verfallen | `AenderungTests` „Kleine_Abweichungen…“, `AuftragAenderungDatenbankTests` |
| Eine Freigaberegel auch für die Änderung: Nachlass im Angebot 7,72 %, stornierte Einmalkosten, selbst angelegte Vereinbarung, anderer Artikel nach der Freigabe, PA66 statt PA6 | `AenderungTests`, `AuftragAenderungFreigabeDatenbankTests` |
| Änderung: Vermerk mit Preis bleibt der Arbeitsvorbereitung verborgen, Antrag auch nach vollständiger Lieferung verwerfbar, andere Preiseinheit versteckt keinen Nachlass, Storno des Rests mit Preisfrage, Gesamtgewicht folgt der neuen Menge | `AuftragAenderungLueckenDatenbankTests`, `AuftragAenderung.test.tsx` |
| Anfrage: Teil ohne Zeichnung mit Ersatzkennung, keine Rückfrage, kalkulierbar und freigebbar; zweimal eingefügt nichts doppelt, gleichzeitig verschiedene Teile je ein Artikel; Nachreichen ersetzt die Kennung am selben Artikel, Dokument und Kalkulation ziehen mit, danach greift die Dublettenprüfung | `AnfrageTests` (FsCheck), `AnfrageDatenbankTests`, `anfragen.test.ts`, `teile.test.ts`, `e2e/anfragen.spec.ts` |
| Anfrage: Entfernen nimmt den unbenutzten Vorartikel oder nur seinen Index mit, sonst steht da, warum er bleibt; Zeichnung liegt danach an der Anfrage; gleichzeitig wieder angefragt bleibt keine Position ohne Artikel; Zeichnungsnummer in der Zeile berichtigen; eine Zahl = nur diese Menge | `VorartikelTests`, `AnfrageTests` (FsCheck), `AnfrageDatenbankTests`, `teile.test.ts`, `e2e/anfragen.spec.ts` |
| Anfrage: Brief ohne Schriftfeld hält das Sichern nicht auf; Spalte Artikel sagt vorher neu, vorhanden oder neuer Index samt bisherigem; Blatt bei 1280 px unter der aktiven Zeile | `anfragen.test.ts`, `AnfragePage.test.tsx`, `AnfrageDatenbankTests`, `e2e/zeichnungen.spec.ts`, `e2e/anfragen.spec.ts` |
| Teile der Anfrage: Tippen und Einfügen legen nichts an, Strg+S sichert Kopf und Teile zusammen, halbe Zeile hält an und bekommt den Fokus, Einfügen zurücknehmen, Zelle gleichzeitig geändert, reine Zahlen fallen auf | `AnfragePage.test.tsx`, `teile.test.ts`, `AnfrageTests`, `e2e/anfragen.spec.ts` |
| Änderung ohne Lieferzeit hat keinen vorbelegten Termin; „bei:“, Liste, Aufgabe, Titel und Bedarf stimmen für Änderung, Halt und Storno; betont ist nur der nächste Schritt, danach „Nächster Auftrag“ | `AuftragAenderungFreigabeDatenbankTests` „Aenderung_ohne_Lieferzeit…“, `AuftragAenderung.test.tsx` |
| Alter Stand gilt bis zur Bestätigung; jede Version bleibt abrufbar; zwei Personen zugleich | `AuftragAenderungDatenbankTests` „Gleichzeitige_Aenderungen…“, `e2e/auftrag-aenderung.spec.ts` |
| Storno: 340,02 € − 302,24 € + 212,22 € Mindermenge = 250,00 €; Menge am Angebot nicht noch einmal bestellbar | `AuftragAenderungDatenbankTests` „Storno_…“ |
| Teillieferung 500 = 200 + 300, offen 50; Über- und Unterlieferung nach Kundenvorgabe; Geliefertes ist fest | `AenderungTests`, `AuftragAenderungDatenbankTests`, `auftragAenderung.test.ts` |
| Vergleich zur vorigen Version im Beleg, deutsch und englisch | `Druck.Tests`, `AuftragAenderungDatenbankTests` „Position_dazu…“ |
| Rechte: Arbeitsvorbereitung ohne Preise im Antrag, Storno nur mit Recht, Termine nur wer zusagen darf | `AuftragHostTests`, `EndpunktschutzTests`, `AuftragAenderung.test.tsx` |
| Migration lässt bestätigte Aufträge und Belege unverändert | `AuftragAenderungDatenbankTests` „Migration_laesst…“ |
| Klicks je Weg: andere Menge 1 Feld und 3 Klicks, früherer Termin 1 Feld und 4 + 1 Klicks, Storno 4 + 1 + 2, Teilmenge 2 Felder und 2 Klicks | `e2e/auftrag-aenderung.spec.ts`, `e2e/auftrag.spec.ts` |

## Versandtermine, Kunde und Wiederholteil (Auftrag Paket 4)

| Kriterium | Test |
|---|---|
| Handrechnung 11: 50 Stück offen, 690,00 €, 4 Arbeitstage, Termintreue 1 von 2; Handrechnung 12: 280 von 300 bei 10 % Unterlieferung erledigt | `RueckstandTests`, `AuftragTermineDatenbankTests` „Handrechnung_11…“ |
| Zeitraum, Kunde, Suche, Reihenfolge; Wert nicht sortierbar; anderer Mandant sieht nichts | `AuftragTermineDatenbankTests` „Zeitraum_…“ |
| Je Auftrag höchstens eine Terminaufgabe: Lieferung melden, dann Betreuer; droht nur mit Hindernis; weg nach Lieferung | `RueckstandTests`, `AuftragTermineDatenbankTests` „Ueberschrittener_…“, „Gefaehrdeter_…“ |
| 100.000 offene Teillieferungen: wenige angefasste Zeilen je Abfrage, keine Sekunden | `AuftragTermineDatenbankTests` „Versandtermine_lesen…“ |
| Wiederholteil: 75,56 statt 70,00 € (+7,9 %), neuer Index, anderer Werkstoff, Einmalkosten bleiben weg | `AuftragTermineDatenbankTests` „Wiederholteil_…“, `TerminePage.test.tsx` |
| Arbeitsvorbereitung sieht nirgends einen Betrag | `AuftragTermineDatenbankTests`, `AuftragHostTests`, `e2e/auftrag-termine.spec.ts` |
| Klicks: Wiederholteil 2, Lieferung aus VA06 2 | `e2e/auftrag-termine.spec.ts` |

## Rahmen und Abruf (Auftrag Paket 5)

| Kriterium | Test |
|---|---|
| Handrechnung 13: 1.200 − 850 = 350 übrig, Abruf 400 sind 50 zu viel und brauchen einen Grund; Mindestabruf, Laufzeit, Status, Vorschlag für das neue Ende | `RahmenTests`, `AuftragRahmenDatenbankTests` |
| Der Rest wird nie unbemerkt negativ, gleich in welcher Folge abgerufen, gekürzt und storniert wird | `RahmenTests` (FsCheck) |
| Fünf Abrufe zugleich, zwei Änderungen zugleich, Storno neben neuem Abruf: Der Rest wird nie doppelt vergeben | `AuftragRahmenDatenbankTests` |
| Storno, Kürzung und Löschen geben die Menge zurück; ein überholter Antrag fragt neu | `AuftragRahmenDatenbankTests` |
| Nur der Abruf erreicht die Fertigung | `AuftragRahmenDatenbankTests` |
| Doppelte Bestellnummer: verschiedene Abrufe nie, dieselbe Abrufnummer immer | `RahmenTests`, `AuftragRahmenDatenbankTests`, `e2e/rahmenauftrag.spec.ts` |
| Aufgabe „Rahmen läuft aus“, Verlängern mit neuer Fassung; anderer Mandant sieht nichts | `AuftragRahmenDatenbankTests` |
| Adressen und Kürzel, Schreibmarke in der Menge, Grundfeld, Hinweis beim neuen Auftrag, Rechte | `Rahmenauftrag.test.tsx` |
| Mehr als vereinbart zählt in der Freigabe wie ein eigener Preis, mit zweiter Person; neuer Preis oder Index im Rahmen hält die Bestätigung an, auch wenn er erst währenddessen kommt | `AuftragRahmenAbnahmeDatenbankTests`, `RahmenTests` (Überzug, FsCheck), `Rahmenauftrag.test.tsx` |
| Rest nach Teillieferung, Teilstorno und Kürzung (1.000 − 200 − 250 = 550), ausgeschöpft und wieder offen; Kürzen des Rahmens neben einem Abruf | `AuftragRahmenAbnahmeDatenbankTests` |
| Am Kunden, in den Versandterminen und im Rückstand zählt nur der Abruf und nur einmal; Rahmenpreis kommt nicht über „noch einmal bestellen“ in einen Auftrag | `AuftragRahmenAbnahmeDatenbankTests` |
| Ohne Preisrecht nennt keine Antwort Preis, Wert oder Grund; Sperren von Kunde und Artikel gelten auch für Abrufe | `AuftragRahmenAbnahmeDatenbankTests` |
| Zuschlag je Kilogramm für 5 aus 10 Platten: 23,25 € statt 46,50 €; gleiche Auftragsnummer in zwei Mandanten; Rahmen weder in der Prüfliste noch in „zuletzt bestellt“; stornierte Ware ist wieder frei, auch wenn Einmalkosten am Abruf bleiben | `AuftragDatenbankTests` „Zuschlag_je_Kilogramm_…“, „Gleiche_Nummer_in_zwei_Mandanten_…“, „Neuer_Index_…“, „Nur_der_Abruf_zaehlt_…“, „Stornierte_Ware_…“ |
| Lange Bezeichnung verdeckt Rest und „Abruf“ bei 1280 px nicht; Enter sichert nichts, ein Doppelklick wirkt einmal | `e2e/rahmenauftrag.spec.ts` |
| Klicks: Abruf 2, Verlängern 1; Arbeitsvorbereitung ohne Preise; axe und Bilder | `e2e/rahmenauftrag.spec.ts`, `e2e/a11y.spec.ts`, `e2e/visual/rahmenauftrag.visual.ts` (Ansichten in `e2e/rahmenauftrag-ansichten.ts`) |

## Funde der Testrunde (Welle 14)

| Kriterium | Test |
|---|---|
| Suche nach Zeichnung, Bezeichnung, Sachnummer, Besteller und Bestellnummer ohne Trennzeichen; sie nutzt den Index (Zahl der gelesenen Seiten, keine Sekunden) | `AuftragFundeDatenbankTests` „Suche_…“, `SuchtextTests` |
| Mehrere Termine als Spanne, je Position mit einem Klick, ohne den Auftrag zu öffnen | `AuftragFundeDatenbankTests` „Mehrere_Termine…“, `Vertriebslisten.test.tsx` |
| Rest offen bleibt im Nachfassen, zweite Bestellung bis zum Auftrag, nichts doppelt, auch gleichzeitig; Ablauf; Rest absagen; Bestand nach der Migration gleich | `AngebotTeilbestellungDatenbankTests`, `AuftragFundeDatenbankTests` „Zweite_Teilbestellung…“, „Migration_zu…“, `AbschlussTests`, `Abschlussdialoge.test.tsx`, `e2e/angebot-abschluss.spec.ts` |
| Suche nennt Treffer in anderen Ständen; „Filter zurücksetzen“ behält die Suche | `AngebotTeilbestellungDatenbankTests` „Suche_kennt…“, `Vertriebslisten.test.tsx` |
| Günstigere größere Menge als Hinweis, nie im Beleg, Menge bleibt | `AbschlussTests`, `AuftragFundeDatenbankTests` „Mengenhinweis…“, `Abschlussdialoge.test.tsx` |
| Jedes protokollierte Feld aller Module hat einen Klartext; das Protokoll ist nach dem Sichern aktuell | `ModulgrenzenTests` „Liste_der_Protokollfelder…“, `protokollfelder.test.ts`, `Aenderungen.test.tsx` |

## Datenbankverbindungen und unerwartete Fehler

| Kriterium | Test |
| --- | --- |
| Keine Anfrage hält mehr als eine Verbindung, gekennzeichnete Endpunkte höchstens zwei | `Verbindungszaehler` in allen Datenbanktests |
| 40 schreibende Anfragen mit je zwei Verbindungen und 40 lesende gleichzeitig, sechs Verbindungen im Pool: alle erfolgreich (ohne Begrenzung scheitern alle 80) | `VerbindungenDatenbankTests` „Vierzig_gleichzeitig…“ |
| Keine Verbindung frei oder vom Server abgelehnt (`53300`, `57P03`): 503 in Klartext mit `Retry-After`, nichts gesichert; andere Datenbankfehler nicht | `VerbindungenDatenbankTests` |
| Unerwarteter Fehler: deutsche Meldung mit Kennung, kein SQL, keine Klassennamen | `VerbindungenDatenbankTests` „Unerwarteter_Fehler…“ |
| Oberfläche wiederholt lesende Anfragen bei Überlast zweimal, schreibende nie | `api.test.ts` |

## Begriff „Regenerat“

| Kriterium | Test |
|---|---|
| Kein sichtbarer Text und keine Doku mit dem alten Wort; das Skript lässt Schlüsselwerte, Ids, SQL und Kommentare stehen, ein zweiter Lauf ändert nichts | `tools/regenerat.test.mjs` |
| Gespeicherte Artikelbezeichnungen bekommen nur das neue Wort, sonst ändert sich kein Feld; Text von Hand bleibt | `RegeneratDatenbankTests` |
| Die Suche findet mit jedem der beiden Wörter beide, auch angefangen ab vier Buchstaben | `tests/suchfaelle.json`, `RegeneratDatenbankTests` |
| Dublettenschlüssel und „Kein Duplikat“ von früher gelten weiter | `ArtikeldublettenTests` |

## Testdaten ergänzen (Zusatzpaket „Lagerplatten“)

| Kriterium | Test |
|---|---|
| 377 Platten samt Sonderwerkstoffen; vorhandene gleichwertige zählen und bleiben unverändert, ein zweiter Lauf legt nichts an, auch bei zwei Klicks zugleich, und dauert nicht länger als der erste | `LagerplattenDatenbankTests` |
| Nummer, Bezeichnung, Einordnung, Chargenpflicht nach den Regeln von MM01; Gewicht an sechs Platten von Hand gerechnet | `LagerplattenDatenbankTests` |
| Eigene Dichte, Farben und Sperren im Werkstoffstamm bleiben; was dadurch nicht geht, steht in der Rückmeldung | `LagerplattenDatenbankTests` |
| Nur im Demomandanten, nie in Prod, nur mit dem Recht zum Zurücksetzen | `LagerplattenDatenbankTests`, `SicherheitHostTests` |
| Wartende Klicks belegen keinen Platz im Verbindungsvorrat; auch neben einer Rücksetzung gelingen alle | `VerbindungenDatenbankTests` „Klicks_auf_Testdaten…“ |
| Knopf mit der Beschreibung des Hosts bei 1280 und 1707 px zu klicken | `e2e/app.spec.ts` „Mandanten (SCC4)…“ |
| Karte in SCC4: Rückmeldung, Fehler, ohne Angebot keine Karte; axe Hell und Dunkel | `Demozusatz.test.tsx`, `e2e/a11y.spec.ts` |

## Anfragemappe (Paket A2)

| Kriterium | Test |
| --- | --- |
| Einfügen: Trennzeichen, Überschriften, deutsche Zahlen, Anführungszeichen; Spalten erkannt und änderbar | `AnfrageTests` (mit FsCheck), `e2e/anfragen.spec.ts` |
| Übernehmen ganz oder gar nicht, zweimal und gleichzeitig ohne Dublette, 200 Zeilen in einem Zug | `AnfrageDatenbankTests`, `AnfragePage.test.tsx`, `e2e/anfragen.spec.ts` (40 Zeilen; 500 Zeilen tippen, am eigenen kleinen Fall gemessen) |
| „Index offen“: kalkulierbar, nicht freigebbar; nachgereichter Index ersetzt ihn überall, Dokumente ziehen mit | `AnfrageDatenbankTests`, `e2e/anfragen.spec.ts` (Mappe, MM05) |
| Zwei Bearbeiter: fremde Position nur lesend bis zum Übernehmen, danach 409 beim anderen | `AnfrageDatenbankTests`, `e2e/anfragen.spec.ts` |
| Export ohne Kosten, keine Formeln aus Kundentext; Rechte je Rolle | `AnfrageTests`, `AnfrageDatenbankTests` „Staffeluebersicht_und_Export…“, „Rechte_je_Rolle“ |
| Eine Aufgabe je Anfrage und Anlass, abschaltbar | `AnfrageDatenbankTests` „Aufgaben_eine_je…“, „Nahende_Frist…“ |
| Datei → Position nach Nummer im Namen; Mehrdeutiges und kurze Nummern nie still; Widerspruch zur Zeichnung markiert | `anfragen.test.ts` (mit fast-check), `e2e/anfragen.spec.ts` |
| Bekannte Zeichnung: Preis und Alter in Mappe und MM05, neue Version statt neuer Nummer | `AnfrageDatenbankTests`, `e2e/anfragen.spec.ts` |
| Weg mit Tasten: Strg+V, Strg+Enter, F8, Alt+↑/↓, F3 | `e2e/anfragen.spec.ts` |
| Kein Überlauf bei 1024, 1280 und 1707 px; axe und Bilder hell/dunkel | `e2e/anfragen.spec.ts`, `e2e/a11y.spec.ts`, `e2e/visual/anfragen.visual.ts` (Ansichten in `e2e/anfrage-ansichten.ts`) |

## Nachkalkulation (Welle 7)

| Kriterium | Test |
| --- | --- |
| Nur kalkulationsrelevante Angaben zählen, Texte und vorhandene Mengen nie; Staffel von Hand nachgerechnet | `NachkalkulationTests`, `NachkalkulationDatenbankTests` „Texte_und…“, `anfragen.test.ts` |
| Neue Fassung mit neuen Mengen, alles andere übernommen; die freigegebene bleibt Wert für Wert gleich | `NachkalkulationDatenbankTests` „Vom_Vertrieb…“, „Neue_Version_aus_KA02…“, „Werkstoff_Index…“ |
| Rücknahme nur vor dem Beginn; Rücknahme und Übernahme gleichzeitig: genau einer gewinnt | `NachkalkulationDatenbankTests` „Ruecknahme…“, „Gleichzeitig…“, `e2e/nachkalkulation.spec.ts` |
| Freigabe mit überholten Angaben nur mit Grund, mit unbekanntem Werkstoff nur mit Bestätigung | `NachkalkulationDatenbankTests` „Aendert_der_Vertrieb…“, „Unbekannter_Werkstoff…“ |
| Verträge melden neuere Mengen und neue Fassung; Vertrieb sieht keine Kosten | `NachkalkulationDatenbankTests` „Vertraege…“, „Vom_Vertrieb…“ |
| Weg über beide Rollen, axe und Bilder hell/dunkel | `e2e/nachkalkulation.spec.ts`, `e2e/a11y.spec.ts`, `e2e/visual/nachkalkulation.visual.ts` |

## Zeichnungen auslesen (Paket A5)

| Kriterium | Test |
|---|---|
| Schriftfeld, Aufbauten, leere Felder, Stückliste, Änderungstabelle, Widersprüche, Scan nie ohne Dateinamen sicher | `SchriftfeldleserTests` (mit FsCheck) |
| Beschriftungen, Werteformen, Gewicht, Dateiname, Lesefehler, Grenzkontrolle der Antwort | `AusleseregelnTests` |
| Lesen in vier Drehungen, Texterkennung, Textebene eines Scanners, STEP | `LeseprozessTests` |
| Kein Netz, keine fremde Datei, kein Schreiben; ohne Schutz liest das Programm nichts | `LeseprozessTests` „Eingesperrter_Prozess…“, „Ohne_Schutz…“ |
| Kaputte PDF, Packbombe, Riesenbild, Verschachtelung, Frist: Host läuft weiter | `LeseprozessTests` |
| Rechte, Mandanten, Schalter, Lernen je Kunde (gleichzeitig, einmal je Dokument, vergessen) | `AuslesenDatenbankTests` |
| Seitenbild wie im Betrachter, gedreht, kaputt, ohne Seite; unterschnittenes Leerzeichen trennt Wörter | `LeseprozessTests` „Seite_als_Bild…“, „Unterschnittenes…“ |
| Eingang nur für den, der hochgeladen hat, auch nicht für den Administrator; „Nur lesen“ legt nichts ab | `ZeichnungseingangDatenbankTests` „Eingang_gehoert…“ |
| Übernehmen hängt Dateien an den Index, vorhandene und doppelte Teile nicht zweimal; eine fehlende Datei hält nichts auf; Lage je Kunde gelernt | `ZeichnungseingangDatenbankTests` „Anfrage_aus_Dateien…“ |
| Aufräumen löscht nur, was niemand übernommen hat, geteilte Inhalte bleiben | `ZeichnungseingangDatenbankTests` „Aufraeumen…“, `e2e/zeichnungen.spec.ts` „Verwerfen…“ |
| Sicher und wahrscheinlich vorbelegt, unsicher nie; „offen“ nur auf Bestätigung; PDF und STEP ein Teil; Eigenes bleibt | `zeichnungen.test.ts` (mit fast-check), `e2e/zeichnungen.spec.ts` |
| Fehler und Zeitgrenze je Datei, höchstens zwei zugleich, ausgeschaltet bedienbar, auch ohne HTTPS | `zeichnungslauf.test.ts`, `e2e/zeichnungen.spec.ts` |
| Anfrage nur aus Dateien mit F7, F4, Strg+Enter; Rahmen an der Fundstelle; MM05 | `e2e/zeichnungen.spec.ts`, axe und Bilder über `e2e/anfrage-ansichten.ts` |
| Fertiges Paket liest aus schreibgeschütztem Programmordner | `tools-dotnet/freigabe.ps1` „Paket win-x64“; Linux: Selbsttest in `release.yml` |
| Jedes ausgelieferte Paket Dritter hat seinen Lizenzhinweis; ein neues ohne Hinweis ist rot | `tools/lizenzen.test.mjs`, fertiges Paket: `freigabe.ps1`, `release.yml` |

## Anfragen aus Mail und Brief

| Kriterium | Test |
|---|---|
| Ganze Mails und Briefe (deutsch, englisch, unordentlich, Scan): kein falscher Wert vorbelegt; Quote je Feld im Testprotokoll | `AnfragebestandTests` über `tests/TwErp.Dms.Tests/Anfragen` |
| Zeichensätze, HTML ohne Skript und Verstecktes, Anhänge Byte für Byte, Namen ohne Pfad | `MailTests` |
| Verschachtelung, viele Teile, offene Klammern, verdrehte Outlook-Datei: Befund statt Absturz, Grenzen halten | `MailTests` „Boesartige…“, „Verdrehte…“ |
| Beliebiger Text und beliebige Lagen werfen nicht; Aufwand wächst nicht quadratisch (Verhältnis statt Sekunden) | `AnfragetextTests`, `TabellenleserTests` (mit FsCheck) |
| Summe, Gesamt, Total, Übertrag werden nie ein Teil, gleich in welcher Spalte | `AnfragetextTests`, `TabellenleserTests` |
| Zeichnung ist kein Brief; Umbrüche, Zwischenüberschriften, Folgeseite mit und ohne Kopf; fehlende Seiten genannt | `TabellenleserTests` |
| Kunde aus Adresse, Domäne, Name; fremder Eingang; Ansprechpartner nur mit Feldrecht; keine Mailadresse in der Antwort | `ZeichnungseingangDatenbankTests` |
| Fälle a und d mit gezählten Handgriffen, Widerspruch, kaputte Mail, F7 und F4 im Kopf; axe und Bilder | `e2e/anfragetext.spec.ts`, `e2e/anfrage-ansichten.ts` |

Ohne native Teile oder Schutz (möglich unter Linux) überspringen sich `LeseprozessTests` und `e2e/zeichnungen.spec.ts` mit Grund; unter Windows nie.

## Release 2026.12.23: Fehler einer Testrunde zum ersten Arbeitstag

| Kriterium | Test |
| --- | --- |
| Jede Anlegen-Transaktion öffnet leer: vom geöffneten Satz, mit und ohne `/n`, noch einmal auf derselben Seite, mit „Zurück“; Ungesichertes nur nach Rückfrage verloren | `e2e/anlegen.spec.ts`, `useRoute.test.tsx` |
| Punkt nur in echten Tausendergruppen, sonst Meldung mit dem Vorschlag in Kommaschreibweise; Eingabe bleibt, gesichert wird nichts | `format.test.ts` (Eigenschaftstests), `e2e/zahlen.spec.ts` |
| Nach dem Verlassen steht die Zahl gruppiert da; bloßes Durchlaufen ändert nichts; Nummern bleiben | `zahlenfeld.test.tsx`, `e2e/zahlen.spec.ts` |
| Teileliste, Mindestauftragswert, Maße aus der Bezeichnung: dieselbe Regel; mehrdeutiges Gewicht wird mit beiden Lesarten genannt | `AnfrageTests` (mit FsCheck), `MindestwertTests`, `FolgenTests` |
| Einfügen in die Preismatrix nennt mehrdeutige und ungültige Werte | `preismatrix.test.ts`, `Preismatrix.test.tsx` |
| Kopie eines Ähnlichteils: Werkstoff und Maße der Position gehen vor, der Preis gehört zum richtigen Material (von Hand gerechnet), Unpassendes steht als zu prüfen da | `MaterialanpassungTests`, `SchnellkalkulationDatenbankTests`, `e2e/schnellkalkulation.spec.ts` „Kopie nimmt …“ |
| Abweichender Werkstoff: Freigabe warnt und verlangt einen Grund, er steht in den Änderungen | wie oben |
| VK33: Farbe steht neben der Sorte, sobald es mehrere gibt | `PreisauskunftPage.test.tsx` |
| VK33: Vorgabe „kein Regenerat“ (Kunde oder Lieferadresse) warnt und nennt die Neuware; ohne Vorgabe unverändert | `PreiseDatenbankTests` „Kunde_ohne_Rezyklat…“, `e2e/preise.spec.ts` |
| Gleiche Kundenreferenz beim selben Kunden: Hinweis mit Link, keine Sperre; Schreibweise und Leerzeichen egal | `AnfrageDatenbankTests` „Gleiche_Kundenreferenz…“, `e2e/anlegen.spec.ts` |
| „Entgraten“ einzeilig bei 1024 bis 1707 px neben der Zeichnung | `e2e/schnellkalkulation.spec.ts` „kein Überlauf …“ |

## Zuverlässige Tests (Welle 7)

Regeln: Leistung wird an Befehlen, gelesenen Seiten und Zeilen geprüft (`Abfragemesser`), Zeit nur im Verhältnis zu einer Bezugsmessung im selben Lauf (`Zeitvergleich`). Eine Frist, die nur das Warten
auf ein Scheitern begrenzt, ist keine Leistungsgrenze und darf großzügig sein. Jede neue Grenze wird einmal mit absichtlicher Verschlechterung rot gesehen.

| Kriterium | Test |
| --- | --- |
| Leseprozess endet mit der Frist, nicht erst mit der Rechenzeitgrenze des Betriebssystems | `LeseprozessTests` „Nach_der_Frist…“ |
| Vier gleichzeitige Demo-Rücksetzungen gelingen; eine begonnene läuft zu Ende, die nächste wartet | `DatenbankTests` „Gleichzeitige_Demo…“, „Eine_begonnene_Demo…“ |
| Datei weggelassen oder übernommen, bevor das Vorschaubild da ist: kein Abruf ins Leere, keine falsche Meldung | `Zeichnungsblatt.test.tsx`, `e2e/anfragen.spec.ts` „Weggelassen und gesichert…“ |
| Sperre und gezielter Testlauf: unbekanntes Projekt, belegt, verwaist, Abbruch | `tools/sperre.test.mjs` |

## Funde nach v2026.12.25 (Welle 9)

| Kriterium | Test |
| --- | --- |
| Lange Preisliste und langer Verschnittplan stehen vollständig im Druck: jede Zeile ungeteilt, Kopf auf jeder Seite, keine leere Seite | `e2e/druck.spec.ts` |
| Leeres oder 0 eingetragenes Maß bricht keine Detailrechnung ab | `ElementeLeerUndNullTests` |
| Preismenge steht am Preis, auch bei der Eingabe | `Preismatrix.test.tsx` |
| Verlauf der Anfrage zeigt Rückfrage, Antwort, Index, Bearbeiter und Kalkulation der Positionen, ohne Kosten | `AnfrageDatenbankTests` „Aenderungen_der_Anfrage…“, `Aenderungen.test.tsx` |
| Nummer getippt und Feld verlassen, bevor die Treffer da sind (50, 300, 1000 ms): Die Suche läuft zu Ende, Preis und Sichern warten, nach 5 s ohne Antwort steht eine Meldung da | `Auswahlliste.test.tsx`, `Partnerwahl.test.tsx`, `PreisauskunftPage.test.tsx` |
| Nicht zugeordneter Text hält das Sichern an und bleibt mit Meldung stehen | `Auswahlliste.test.tsx` „Text, der zu keinem Eintrag gehört“, `Partnerwahl.test.tsx` |
| Gleicher Preis mit anderer Schreibweise ist keine Änderung | `PreisePflegeDatenbankTests` „Neue_Version_der_Demoliste…“ |
| Meldungen beim Einlesen nennen die Zeile der Datei | `ListenregelnTests`, `PreisePflegeDatenbankTests` „Einlesen_nennt…“ |
| Geeignete Pressen nach Zeit je Platte, Grund „zu dünn“ mit Toleranz | `PressenTests` |
| Pressplatte mit Spanner, Lagerplatten und mehreren Aufteilungen steht vollständig im Druck: Flächen, Lagerliste, jede Zeichnung, jede Schnittfolge | `e2e/druck.spec.ts` „Pressplatten mit Spanner…“ |
| Auch Knöpfe ohne Hervorhebung, die sichern oder Eingaben weitergeben, halten bei nicht zugeordnetem Text an; „Ins Angebot“ geht nie mit dem vorigen Werkstoff weiter | `Auswahlliste.test.tsx` „Knopf ohne Hervorhebung…“, `VerschnittPage.test.tsx` „hält „Ins Angebot“…“ |
| Zuschnitt größer als jede Lagerplatte: „Ins Angebot“ sagt es vor dem Anlegen | `planaufruf.test.ts` „sagt vorher…“ |
| „je 1.000“ und die Abweichung vom Listenpreis sind bei 1280 px ganz zu lesen | `e2e/angebot-telefon.spec.ts`, `e2e/preise.spec.ts` „ganz zu lesen“ |

## Fertigung (`fertigung`, Paket 1)

| Kriterium | Test |
|---|---|
| Rechenbeispiele des Konzepts: Bedarf, Soll- und Ist-Zeit über Pausen und Schichtgrenzen, Mengen je Topf | `RechenbeispielTests`, `SchichtfolgeTests` (Nachtschicht, Feiertag, Zeitumstellung) |
| Kein Stück entsteht oder verschwindet; Zurücknehmen stellt den Stand davor her | `RueckmeldungTests` |
| Dieselbe Meldung achtmal zugleich bucht einmal; zwei Geräte zugleich buchen nicht doppelt | `FertigungDatenbankTests` „Dieselbe_Meldung…“, „Zwei_Terminals…“ |
| Netzabbruch: Schlüssel und Inhalt bleiben gleich, eine neue Meldung ist so lange gesperrt | `RueckmeldenPage.test.tsx`, `e2e/fertigung.spec.ts` „Netzabbruch…“ |
| Bestätigter Auftrag legt einmal an, nach der Freigabe fragt er | `AuftragFertigungDatenbankTests` |
| Eigene Menge und eigener Termin der Arbeitsvorbereitung überstehen Halt und Lieferung; mit offener Kundenänderung keine Freigabe; Abgelehntes fragt erst nach einer neuen Änderung wieder | `AuftragFertigungDatenbankTests` „Eigene_Menge…“ |
| Mehrmenge nach „Fertig“ lässt sich melden; ein neuer Index löscht keine Rückmeldungen | `AuftragFertigungDatenbankTests` „Mehrmenge…“, „Neuer_Index…“ |
| Mehrmenge nach dem Abschluss wird ein neuer Auftrag über den Rest, einmal; kein Abschluss mit offener Kundenänderung | `AuftragFertigungDatenbankTests` „Mehrmenge_nach_dem…“, „Kein_Abschluss…“ |
| Fertigung bleibt im eigenen Mandanten, auch bei gleicher Auftragsnummer (Lesen, Ändern, Karte, Scan, Meldung) | `FertigungDatenbankTests` „Andere_Mandanten…“ |
| Kundenaufträge ohne Fertigungsauftrag: Rest nach Teillieferung, Storniertes fehlt, Gehaltenes mit Halt, ohne Arbeitsplan entsteht nichts, Abgebrochenes nur durch einen Menschen neu | `AuftragOhneFertigungDatenbankTests` „Ohne_…“, „Bewusst_…“, „Abgeschlossene_…“ |
| Achtmal zugleich angelegt entsteht jeder Fertigungsauftrag einmal; zugleich angelegt und ausgeblendet gilt nur eines; Ausgeblendetes bleibt auch für die Automatik ohne; zweiter Mandant sieht und ändert nichts | `AuftragOhneFertigungDatenbankTests` „Gleichzeitig_…“, „Zugleich_…“, „Ausgeblendet_…“ |
| Bricht jemand den Fertigungsauftrag einer von mehreren Teillieferungen ab, fehlt genau ihre Menge; ein Ersatz von Hand deckt sie | `DeckungsregelTests`, `AuftragOhneFertigungDatenbankTests` „Abbruch_einer_Teillieferung…“ |
| Keine Überfertigung: 60 von Hand und die Automatik ergeben 100, auch bei Kundenänderung, Teillieferung, Lieferung, Abbruch und gleichzeitig | `DeckungsregelTests`, `AuftragUeberfertigungDatenbankTests` |
| `CO01` schlägt für einen weiteren den offenen Rest vor; gedeckt bleibt das Feld leer, bewusst mehr geht | `AuftragUeberfertigungDatenbankTests` „Vorschlag_…“, `FertigungsauftragAnlegenPage.test.tsx` |
| 300 zufällige Folgen (Kunde ändert, storniert Mengen, liefert; Hand anlegen, ändern, abbrechen, abschließen; freigeben, Fragen beantworten) gegen eine eigene Nachrechnung: Jede Abweichung wird genannt oder gefragt, von selbst entsteht nie zu viel; ein Fehlschlag nennt Startwert und Schritte. Vier Folgen auch durch Anwendung und Datenbank | `DeckungsfolgenTests`, `AuftragDeckungDatenbankTests` „Zufaellige_Folgen…“ |
| Von Hand angelegter wird größer, Kunde will weniger als von Hand, freigegebener Rest nach Lieferung und Abbruch | `DeckungsregelTests`, `AuftragDeckungDatenbankTests` |
| Lieferung aus dem Lager vor der Freigabe: Statt einer Karte über die alte Menge kommt die neue Menge oder eine Frage; ganz geliefert entfällt der Auftrag | `DeckungsregelTests` „Vor_der_Freigabe…“, `AuftragDeckungDatenbankTests` „Freigabe_nach_einer_Lieferung…“ |
| Fertigungsaufträge aus der Version davor (ohne Lieferstand) rechnen nach dem Update richtig weiter | `AuftragDeckungDatenbankTests` „Auftraege_aus_der_Version_davor…“ |
| Zugleich freigeben, liefern und abbrechen: kein Serverfehler, kein Stück verloren, ein älterer Lieferstand überschreibt keinen neueren | `AuftragDeckungDatenbankTests` „Zugleich_…“, „Aelterer_Lieferstand…“ |
| `CO01` stand offen, der Kunde hat geändert: nichts entsteht, neue Menge am Feld | `AuftragDeckungDatenbankTests` „Inzwischen_…“, `FertigungsauftragAnlegenPage.test.tsx` |
| Freie Teile zählen nicht als fehlend und stehen für sich | `AuftragOhneFertigungDatenbankTests` „Ohne_Arbeitsplan…“, `FertigungslistenPages.test.tsx` |
| Abschließen mit Fehlmenge oder Nacharbeit fragt zuerst; ohne Recht steht da, wer über die Kundenänderung entscheidet | `FertigungsauftragPage.test.tsx` |
| Überfällig ist, was gestern fertig sein sollte und noch zu fertigen ist: heute, fertig, abgebrochen und abgeschlossen zählen nicht; Liste, Vorrat und Kachel zeigen dasselbe | `FertigungDatenbankTests` „Ueberfaellig_…“, `FertigungslistenPages.test.tsx`, `LaunchpadPage.test.tsx`, `RueckmeldenPage.test.tsx` |
| Nächste Karte mit ungemeldeten Mengen: nichts geht verloren, zurück und melden 2 Klicks | `RueckmeldenPage.test.tsx`, `e2e/fertigung.spec.ts` |
| Der nächste Scan beginnt, während die Karte erscheint oder die Seite wechselt: kein Zeichen geht verloren; der Test legt den Zeitpunkt fest, nicht der Rechner | `RueckmeldenPage.test.tsx` „der nächste Scan beginnt…“, `useScan.test.tsx` „Der erste Scan öffnet…“ |
| Fertig mit Fehlmenge: am Gerät ohne zusätzlichen Klick, danach eine Aufgabe, die mit Nachfertigung, Klärung oder Abschluss endet; Ausschuss, Unterlieferung und mehrere Arbeitsgänge von Hand gerechnet | `RechenbeispielTests` „Fehlmenge_ist…“, `FertigungDatenbankTests` „Fehlmenge_…“, `RueckmeldenPage.test.tsx`, `e2e/fertigung.spec.ts` |
| Arbeitsplan eines früheren Auftrags: 2 Klicks, nie Mengen oder Termine, nie still ersetzt, nicht nach der Freigabe; gesperrte Plätze werden genannt | `FertigungDatenbankTests` „Arbeitsplan_aus…“, `FertigungsauftragPage.test.tsx`, `e2e/fertigung.spec.ts` |
| Schalter zeigen während des Ladens keine 0 | `FertigungslistenPages.test.tsx` |
| Stand der Fertigung ohne Eingabe nennt, was die Werkstatt gemeldet hat | `AuftragFertigungDatenbankTests` „Stand_ohne_Eingabe…“ |
| 20.000 Kundenaufträge, 2.000 offen: vier Abfragen, gleich wie viele Zeilen; Klicks: anlegen 3 | `AuftragOhneFertigungDatenbankTests` „…liest_bei_20000…“, `FertigungslistenPages.test.tsx`, `e2e/fertigung.spec.ts` |
| Arbeitsgänge am Tablet hochkant lesbar | `e2e/fertigung.spec.ts` |
| Von Hand Angelegtes wird nicht verdoppelt und folgt dem Storno; Geliefertes wird nicht noch einmal gefertigt | `AuftragFertigungDatenbankTests` „Von_Hand…“ |
| Gemeinsames Gerät: Name gilt nur für eine Karte, ein Scan ins Textfeld bucht nichts | `RueckmeldenPage.test.tsx` |
| Ersetzte Karte nimmt keine Meldung an; Halt sperrt jedes Gerät | `FertigungDatenbankTests`, `e2e/fertigung.spec.ts` |
| Werkstatt sieht keinen Kunden, niemand Kosten; fehlende Vorgabezeit löscht beim Sichern nichts | `FertigungDatenbankTests` „Niemand_sieht_Kosten…“, „Fehlende_Vorgabezeit…“, `FertigungHostTests` |
| 20.000 erledigte Aufträge: Liste, Suche, Vorrat und Scan fassen nur wenige Zeilen an | `FertigungDatenbankTests` „Viele_erledigte…“ |
| Klicks: sechs Aufträge freigeben 2; Arbeitsgang 2, mit Ausschuss 4; Tasten mindestens 15 mm, höchstens sechs je Schritt | `e2e/fertigung.spec.ts` |

## Material und Rückverfolgung (`fertigung`, Paket 2)

| Kriterium | Test |
|---|---|
| 27 Zuschnitte = 76,95 kg, 28 = +2,85 kg = +3,70 %; ganze Zuschnitte; Rest mindert den Einsatz nur so weit wie möglich | `MaterialregelTests`, `ReststueckeTests` |
| Vorwärts und rückwärts richtig nach Teilmenge, Rest, Storno der mittleren Buchung und Chargenwechsel; mit Kunde nur mit Recht | `FertigungMaterialDatenbankTests` |
| Bedarf folgt der geänderten Auftragsmenge; nach einem Abbruch wird alles Zugeordnete wieder frei | `FertigungMaterialDatenbankTests` „Bedarf_folgt…“ |
| Derselbe Scan mehrfach und gleichzeitig bucht einmal; zwei Aufträge teilen eine Charge nicht doppelt | `FertigungMaterialDatenbankTests` |
| Falsches Material, zu klein, Regenerat, fehlendes Zeugnis, gesperrte Charge oder Herkunft werden abgewiesen | `FertigungMaterialDatenbankTests` |
| Charge zwischen Scan und Buchung gesperrt: Halt; Freigabe oder Tausch löst ihn | `FertigungMaterialDatenbankTests`, `e2e/fertigung.spec.ts` „gesperrte Charge…“ |
| Neuer Index: weiter bis zur Entscheidung, Umstellen hält an bis zur neuen Karte, gesperrter Index lässt kein Bleiben zu | `FertigungMaterialDatenbankTests` „Neuer_Index…“, `FertigungsauftragPage.test.tsx` |
| Fehlt das Los nach einem Abbruch des Servers, holt es der Lauf nach; ein zweiter ändert nichts | `FertigungMaterialDatenbankTests` „Nachholer…“, `LosdienstDatenbankTests` |
| Zufällige Folgen (zuordnen, Rest, tauschen, Gutes und Ausschuss melden, abbrechen, Rest neu anlegen) mit festen Startwerten gegen eine eigene Nachrechnung: frei, eingesetzt und Reste ergeben nach jedem Schritt das Gewicht der Charge, Verfolgung vorwärts und rückwärts gleich | `FertigungMaterialDatenbankTests` „Zufallsfolge…“ |
| Umwege: zwei Positionen aus einer Charge, Teile zuerst am zweiten Arbeitsgang, Herkunft nach dem Melden weg, letzter Arbeitsgang entfällt, Umstellen auf gesperrten Index, Regenerat kommt erst später ins Los, Klärung und Korrektur im Halt, Charge steckt im abgebrochenen Auftrag | `FertigungMaterialUmwegeDatenbankTests.cs` |
| Einführung: ohne Charge melden nur bis zum Tag aus `OCO1`, danach nur begonnene Aufträge | „Uebergang…“, `FertigungslistenPages.test.tsx` |
| Update einer Firma mit Aufträgen: 90 Tage ohne Charge weitermelden, Eintrag im Protokoll, Aufgabe 30 Tage vorher; ohne Aufträge keine Frist | `FertigungMaterialUebergangDatenbankTests.cs`, `FertigungslistenPages.test.tsx` |
| Doppelter Scan nach einer Teilmenge oder für eine zweite Position bucht nichts | `FertigungMaterialTauschDatenbankTests.cs` „Doppelter_Scan…“, `RueckmeldenPage.test.tsx` |
| Mehr Stück als Material zugeordnet: nur mit Grund, nach Resten mit Spielraum | „Mehr_Stueck…“, „Nach_einem_Rest…“, `MaterialregelTests` „Zugeordnetes_Material…“ |
| Tausch und neuer Index mitten im Los: Fertige Teile behalten Charge und Index, die Verfolgung zeigt beide Chargen | „Tausch…“, „Wechsel…“, „Umstellen_mitten…“, `RueckmeldenPage.test.tsx`, `FertigungsauftragPage.test.tsx` |
| Rechte je Rolle; zwei Geräte zugleich; Verbindungsabbruch bei Scan, Rest und Rücknahme; ersetzte Karte | `FertigungMaterialGeraeteDatenbankTests.cs` |
| Verfolgung und Rückmelden brauchen gleich viele Abfragen, egal in wie vielen Aufträgen die Charge steckt | `FertigungMaterialLastDatenbankTests.cs` |
| Hindernis beim Abgleich steht am Auftrag und als Aufgabe da und wird nachgeholt | „Gescheiterter_Abgleich…“ |
| Lange Nummern, Namen und Gründe überdecken sich auf Aufkleber und Sperrkarte nicht und bleiben lesbar | `AufkleberTests` „Lange_Texte…“ |
| Anderer Mandant sieht und bucht nichts; wer gescannt hat, steht nicht im Änderungsprotokoll | `FertigungMaterialDatenbankTests` |
| Scan bucht nie in ein Mengenfeld, ohne Karte gar nicht; Eingaben überstehen Fehler, Rest und Netzabbruch | `RueckmeldenPage.test.tsx`, `e2e/fertigung.spec.ts` „der Scan bucht nie…“ |
| Getippte Mengen gehen beim Unterbrechen und bei einer Störung nicht still verloren; gemeldet wird nur, was getippt ist | `RueckmeldenPage.test.tsx`, `e2e/fertigung.spec.ts` „Schichtende…“ |
| Scan gleich nach der Platzwahl landet im Scanfeld; „4000001/0020“ öffnet diesen Arbeitsgang | `useScan.test.tsx`, `RueckmeldenPage.test.tsx`, `FertigungDatenbankTests` „Nummer_mit_Arbeitsgang…“, `e2e/fertigung.spec.ts` „Schichtende…“ |
| Rest in Metern statt Millimetern wird abgewiesen | `ReststueckeTests` „Meter_statt_Millimeter…“ |
| Klicks: Material 0, mit Ausschuss und Rest 5 und zwei Zahlen | `e2e/fertigung.spec.ts` „Material scannen…“ |
| Aufkleber 100 × 50 mm, Sperrkarte 100 × 150 mm, Charge auf der Karte, nichts ragt über den Rand | `AufkleberTests`, `KartenTests` |

## Prüfmittel (`pruefmittel`, Stufen 1 bis 3)

| Kriterium | Test |
|---|---|
| Fällig am Monatsende, auch über Jahreswechsel und Schaltjahr; Storno stellt den Stand davor her | `TwErp.Pruefmittel.Tests`, `PruefmittelDatenbankTests` „Storno_rechnet…“ |
| Umzug aus gefülltem Bestand: Nummern bleiben, drei Starts, einer nach Abbruch, zwei Mandanten | `PruefmittelDatenbankTests` „Umzug_aus_gefuelltem_Bestand…“ |
| Übersteuern höchstens 14 Tage ab dem ersten Mal | `PruefmittelDatenbankTests` „Ueberfaelliges_laesst_sich…“, `e2e/pruefmittel.spec.ts` |
| Gleichzeitig gesperrt und kalibriert geht keine Meldung verloren; alter Stand bekommt 409 | `PruefmittelDatenbankTests` |
| Werkstatt sieht keine Kosten, andere Mandanten nichts; jeder Endpunkt mit jeder Rolle | `PruefmittelDatenbankTests` „Werker_sieht_keine_Kosten…“, `PruefmittelHostTests` |
| 20.400 Prüfmittel, die meisten ausgemustert: Liste, Schalter und Suche fassen nur wenige Zeilen an | `PruefmittelDatenbankTests` „Viele_ausgemusterte…“ |
| Späte Antworten überschreiben keine Eingaben | `PruefmittelPages.test.tsx`, `e2e/pruefmittel.spec.ts` |
| Klicks: anlegen mit Etikett 3, kalibrieren 3, sperren 2; Startseite je Rolle ohne Scrollen | `e2e/pruefmittel.spec.ts` |
| Rechenregeln des Konzepts (6.3, Fälle 1, 2, 4, 5, 6) von Hand gerechnet: genau auf der Grenze, Vorzeichen, Einheit, Längenanteil, Schutzband | `BewertungTests` |
| Nur ein kalibriertes, freies Normal in der Frist zählt, auch noch beim Abschluss und nie rückwirkend | `MessprotokollDatenbankTests` „Nur_ein_kalibriertes…“, „Faellt_das_Normal…“, „Spaeter_kalibriertes_Normal…“, `e2e/messprotokoll.spec.ts` |
| Abgeschlossenes Protokoll bleibt gleich, wenn Plan, Grenze oder Normal sich ändern | `MessprotokollDatenbankTests` „Abgeschlossenes_bleibt…“ |
| Sperre während der Messung verlangt ein neues Protokoll; Durchgefallenes sperrt mit dem Einreichen und wird nur durch Abschluss oder Storno frei | `MessprotokollDatenbankTests` „Eine_Sperre…“, „Nach_einer_Sperre…“, „Meister_misst…“, „Sperre_nach_dem_Einreichen…“, `e2e/messprotokoll.spec.ts` |
| Durchgefallenes verwerfen: sperren oder Grund, auch am Server; leere Listeneinträge 400 | `MessprotokollDatenbankTests` „Durchgefallenes_verwerfen…“, „Gutes_verwerfen…“, `PruefmittelPages.test.tsx`, `e2e/messprotokoll.spec.ts` |
| Doppelt gesendet zählt einmal, alter Stand 409, andere Mandanten sehen nichts | `MessprotokollDatenbankTests` „Doppelt_gesendet…“, „Andere_Mandanten…“ |
| Kein Messwert geht verloren: Verbindung weg, neu geladen, zwei Tablets, falsche Eingabe daneben; ein Punkt wird nie gedeutet | `messprotokoll.test.ts`, `e2e/messprotokoll.spec.ts` |
| Messwerte ab 1000 bekommen keinen Tausenderpunkt und gehen hinaus | `Messkarte.test.tsx`, `zahlenfeld.test.tsx`, `e2e/messprotokoll.spec.ts` „Messwerte ab 1000…“ |
| PM11: 2 Klicks und je Messpunkt eine Zahl, Ziele auch in Rückfragen mindestens 56 px, „±“ wechselt das Vorzeichen, Werkstatt ohne Zugang | `e2e/messprotokoll.spec.ts` |
| Auch am Prüfmittel und am Typ wird ein Punkt nie gedeutet; Gesichertes über 1000 geht unverändert wieder zu | `pruefmittel.test.ts`, `PruefmittelPages.test.tsx` |
| Update aus Stufe 1 behält alle Vorgänge und Fristen | `MessprotokollDatenbankTests` „Update_behaelt…“ |
| Gesperrtes, Überfälliges, Ungeprüftes, Normale und was außer Haus ist, wird nicht ausgegeben; der Grund steht da | `VersandTests` „Ausgegeben_wird_nur…“, `VersandDatenbankTests` „Gesperrt_ueberfaellig…“, `e2e/pruefmittelversand.spec.ts` |
| Zwei Geräte scannen dasselbe Prüfmittel: eine Ausgabe, eine Sendung, der andere bekommt Klartext | `VersandDatenbankTests` „Zwei_Geraete…“, „Wettlauf_um…“, „Zugleich_angelegt…“, `e2e/pruefmittelversand.spec.ts` |
| Doppelt gelesener Code dreht keine Buchung um; ohne Antwort vom Server bucht der nächste Scan nicht blind, und keine Seite behauptet „nicht gebucht“; schnelle Scans gehen nicht verloren | `VersandPages.test.tsx`, `e2e/pruefmittelversand.spec.ts` |
| Rücklauf allein macht nichts frei; nicht bestanden bleibt gesperrt; eine Sperre von vorher überlebt die Reise | `VersandTests`, `VersandDatenbankTests` „Nicht_bestanden…“, `e2e/pruefmittelversand.spec.ts` |
| Ein Zeugnis bringt unterwegs Verlorenes nicht zurück; eine Kalibrierung von vor der Versandbuchung hebt die Rücklaufsperre nicht auf und gilt nicht als Ergebnis des Labors | `VersandTests`, `VersandDatenbankTests` „Ein_Zeugnis_bringt…“, „Am_Versandtag…“ |
| Storno nach der Rechnung: Der Anteil geht an die übrigen Prüfmittel | `VersandDatenbankTests` „Storno_nach_der_Rechnung…“ |
| Ausgabe, Sendung, Storno und Kosten je Rolle in der Antwort des Servers | `VersandDatenbankTests` „Rechte_je_Rolle“ |
| Teilrücklauf, verloren und wieder da, beim Labor verschrottet, Storno ganz und einzeln | `VersandDatenbankTests`, `e2e/pruefmittelversand.spec.ts` |
| Rechnung geht auf den Cent auf (100 € auf drei: 33,34 + 33,33 + 33,33), Kosten zählen einmal und nur mit Recht | `VersandTests`, `VersandDatenbankTests` „Kosten_je_Sendung…“, `PruefmittelHostTests` |
| Zeugnis: Vorschlag nur, wenn der Dateiname eindeutig ist; eingetragen wird erst nach dem Klick | `pruefmittelversand.test.ts`, `VersandPages.test.tsx` |
| Begleitschein nennt alles für das Labor und keine Kosten | `VersandTests`, `VersandDatenbankTests` „Begleitschein_als_PDF“ |
| Klicks: ausgeben und zurück 0, auffällig 2, Sendung mit Begleitschein 2, Rücklauf 0, je Zeugnis 3 | `e2e/pruefmittelversand.spec.ts` |
| Update aus Stufe 2 behält Vorgänge, Fristen und „außer Haus“ ohne Sendung | `VersandDatenbankTests` „Update_behaelt…“ |

## Werkzeuge (`werkzeuge`, Stufe 1)

| Kriterium | Test |
|---|---|
| Meldebestand, Bestellmenge auf volle Packung und Rüstbedarf gegen von Hand gerechnete Werte | `TwErp.Werkzeuge.Tests`, `WerkzeugeDatenbankTests` „Nachbestellen_auf_volle_Packung…“, „Verbrauch_schlaegt…“ |
| Doppelt gesendet bucht einmal, gleichzeitig geht nichts verloren, nie unter null | `WerkzeugeDatenbankTests` „Doppelt_gesendet…“, `WerkzeugPages.test.tsx` |
| Zurücknehmen einmal und nur die eigene von heute | `WerkzeugeDatenbankTests` „Zuruecknehmen_einmal…“, `e2e/werkzeuge.spec.ts` |
| Schon Bestelltes wird nicht noch einmal vorgeschlagen; zweiter Besteller bekommt 409 und behält seine Mengen | `WerkzeugeDatenbankTests`, `WerkzeugPages.test.tsx` |
| Dieselbe Bestellnummer eines Herstellers gibt es einmal, auch zugleich angelegt; die Prüfung nutzt den Index | `WerkzeugeDatenbankTests` „Zugleich_angelegt…“, „Zwanzigtausend_Komponenten…“ |
| Dieselbe Bestellnummer auch bei gleichzeitigem Ändern und Einlesen nur einmal; leer, gesperrt, gelöscht, Demodaten zurückgesetzt | `WerkzeugeDatenbankTests` „Zugleich_geaendert…“, „Bestellnummer_bei_Leeren…“ |
| Rücknahme nach einer Zählung, auf einen gesperrten Platz und lange nach der Buchung; Sperre am Schrank gilt für die Fächer | `WerkzeugeDatenbankTests` „Nach_dem_Zaehlen…“, „Zuruecknehmen_legt…“, „Eine_spaete_Ruecknahme…“, „Sperre_am_Schrank…“ |
| Freigegebene Werkzeugliste bleibt; im laufenden Auftrag lässt sie sich nicht sperren | `WerkzeugeDatenbankTests` „Werkzeugliste_…“ |
| Tabelle zweimal eingefügt legt nichts doppelt an | `WerkzeugeDatenbankTests` „Tabelle_einlesen…“, `e2e/werkzeuge.spec.ts` |
| Klasse aus üblichen Worten; was mehreres heißen kann oder das Wort nur enthält, wird gefragt; Meldungen mit Feld und getipptem Wert | `TabelleneinlesenTests` „Klasse_…“, `WerkzeugeDatenbankTests` „Tabelle_einlesen_uebliche…“, `WerkzeugPages.test.tsx`, `e2e/werkzeuge.spec.ts` |
| Werker sieht weder Preise noch Lieferanten, auch nicht über die Suche; andere Mandanten nichts; jeder Endpunkt mit jeder Rolle | `WerkzeugeDatenbankTests` „Werker_sieht…“, „Lieferant_und_Preis…“, `WerkzeugeHostTests` |
| Scan in ein Textfeld bucht nichts und verändert es nicht | `useScan.test.tsx`, `e2e/werkzeuge.spec.ts` |
| 20.000 Komponenten: Liste, Suche und Vorschläge fassen nur wenige Zeilen an | `WerkzeugeDatenbankTests` „Zwanzigtausend…“ |
| Klicks: entnehmen 2, zurückgeben 2, anlegen 5, nachbestellen 2; kein Überstehen bei 400, 800 und 1280 px | `e2e/werkzeuge.spec.ts` |

## Werkzeuge: Rüsten (`werkzeuge`, Stufe 2)

Erwartete Werte stehen als Zahl im Test und sind von Hand gerechnet, nie mit dem Programm.

| Kriterium | Test |
|---|---|
| Netto-Rüstliste: Mehrfachbedarf, mehrere gleiche Werkzeuge im Magazin, unbekannter Reststand, gesperrtes Werkzeug, volles und leeres Magazin | `RuestrechnungTests`, `WerkzeugeRuestenDatenbankTests` |
| Demoauftrag 4000003, 102 Stück: 122,4 min gebraucht, 20 min da → 3 fehlen; dazu das Schlichtwerkzeug → 4 fehlen, 11 Plätze frei | `WerkzeugeRuestenDatenbankTests`, `e2e/ruesten.spec.ts` |
| Teile im Schrank reichen nur für einen Teil des Bedarfs; gebrauchte Schneiden zählen dabei nicht | `RuestrechnungTests`, `WerkzeugeRuestenDatenbankTests` |
| Reststand 0, Reststand unbekannt, Meter gegen Minuten, Eingriff fehlt an einem Teil der Zeilen: TW-ERP sagt nie, dass es reicht | `RuestrechnungTests`, `WerkzeugeRuestenDatenbankTests`, `ruesten.test.ts`, `RuestenPages.test.tsx` |
| Mehr Reststand, als eine neue Schneide hat: erst nach Rückfrage, beim Zusammenbauen und Messen | `RuestrechnungTests`, `WerkzeugeRuestenDatenbankTests` „Mehr_Rest_als_neu…“ |
| Länge und Radius mit Punkt: abgewiesen, nie tausendfach gebucht | `RuestenPages.test.tsx` „Punkt statt Komma…“ |
| Bestand = Summe der Buchungen, in SQL nachgerechnet nach jedem Ablauf und nach 48 gleichzeitigen Buchungen; nach 200 gewürfelten Buchungen von fünf Leuten ist jedes Teil genau einmal da: im Schrank, im Halter oder verbraucht; kein Platz doppelt belegt, kein Halter an zwei Stellen | `WerkzeugeRuestenDatenbankTests` (`StimmigAsync`) |
| Doppelt gesendet bucht einmal; bleibt die Antwort aus, geht dieselbe Buchung noch einmal hinaus | `WerkzeugeRuestenDatenbankTests`, `RuestenPages.test.tsx` |
| Zurücknehmen stellt Halter, Magazin und Bestand wieder her, nur die letzte Buchung; nach einer Zählung, auf einen belegten Platz oder wenn ein Teil inzwischen anderswo steckt abgelehnt | `WerkzeugeRuestenDatenbankTests`, `e2e/ruesten.spec.ts` |
| Bruch und Verschleiß tragen den Auftrag, ohne Karte den laufenden Arbeitsgang der Maschine, nie einen unterbrochenen; laufen zwei, keinen | `WerkzeugeRuestenDatenbankTests`, `e2e/ruesten.spec.ts` |
| Arbeitsgang beendet: Jede Buchung darauf fragt erst nach, auch am Fach; schon Gebuchtes noch einmal gesendet und Zurücknehmen fragen nicht | `WerkzeugeRuestenDatenbankTests`, `RuestenPages.test.tsx` |
| Rüstliste nennt den Auftrag, der an der Maschine noch läuft; Haltegrund nur mit Einsicht in Aufträge, sonst „auf Halt“ | `WerkzeugeRuestenDatenbankTests` |
| WZ31, Karte ohne Maschine: Auswahl statt Sackgasse | `RuestenPages.test.tsx` |
| „Liste abschließen“ bietet „Rüstzeit beenden“ nur an, wenn sie an diesem Arbeitsgang läuft und der Benutzer melden darf; zweimal gesendet zählt einmal; nicht mehr Klicks als vorher | `RuestenPages.test.tsx` „nach „Liste abschließen““, `e2e/ruesten.spec.ts` |
| Preise und Lieferanten nur für die bisherigen Rollen, andere Mandanten nichts; jeder Endpunkt mit jeder Rolle | `WerkzeugeRuestenDatenbankTests`, `WerkzeugeHostTests` |
| Migration behält Daten der Stufe 1 | `WerkzeugeRuestenDatenbankTests` |
| Ein Scan löst nie den Knopf aus, der gerade den Fokus hat, auch kein fremder Code | `useScan.test.tsx`, `e2e/ruesten.spec.ts` |
| Klicks: zusammenbauen und einsetzen 3, Bruch am Magazin melden 3, entladen 2; kein Überstehen bei 400, 800 und 1280 px | `e2e/ruesten.spec.ts` |

## Rückfragen (`vorgang`, Welle 21)

| Kriterium | Test |
| --- | --- |
| Wer in welchem Stand was darf, was eine Antwort braucht, Kürzen für die Aufgabenliste | `RueckfragenregelnTests` |
| Termin sagt nur zu, wer das Recht hat: nicht der gewählte Empfänger, nicht der Vertreter, nicht per Weitergeben oder SM36 | `RueckfragenDatenbankTests` |
| Zusage gilt für einen Antrag, nur mit ihrem Tag, nach dem Verwerfen wieder offen; Gegenvorschlag ist keine Zusage | `RueckfragenDatenbankTests`, `Rueckfragen.test.tsx` |
| Sehen nur Beteiligte oder Leitung mit Recht am Objekt, auch in Zeichen, Zählern und Einzelabruf; anderer Mandant sieht nichts | `RueckfragenDatenbankTests` |
| Zwei übernehmen, entscheiden oder ziehen zugleich zurück; jede Aktion doppelt gesendet, nacheinander und zugleich; Entscheidung nach Zurückziehen | `RueckfragenDatenbankTests` |
| Abgeschlossenes Objekt schließt offene Rückfragen mit Grund und öffnet keine beantwortete; Rahmen und Lagerauftrag ohne unpassende Fragen | `RueckfragenDatenbankTests` |
| Zugesagter Termin wird Vorschlag, gültig erst durch einen Menschen, mit Nummer der Rückfrage | `RueckfragenDatenbankTests` |
| Vertretung zeigt Aufgaben, erweitert keine Rechte und wirkt auch im Kreis nur eine Person weit | `RueckfragenDatenbankTests` |
| An der Frage hängt genau die gezeigte Version der Zeichnung; antworten geht nur auf den aktuellen Stand | `RueckfragenDatenbankTests` |
| Migrationen behalten Aufgaben, Aufträge und Vorschläge von früher | `RueckfragenDatenbankTests` |
| Viele Rückfragen an einem Objekt und eine volle Listenseite brauchen so viele Abfragen wie eine | `RueckfragenDatenbankTests` |
| Karte, Listenzeichen, Gerät, Übernahme, Aufgabe von Hand, Abwesenheit | `Rueckfragen.test.tsx` |
| Zwei ganze Abläufe mit gezählten Klicks: früherer Termin, Frage aus der Werkstatt | `e2e/rueckfragen.spec.ts` |
| Barrierefreiheit und Aussehen in Hell, Dunkel, 1366 px und Tablet hochkant | `a11y.spec.ts`, `visual/rueckfragen.visual.ts` |

## Qualität (`qualitaet`, Stufe 1)

| Kriterium | Test |
|---|---|
| Ausschuss und Nacharbeit ergeben entschiedene Befunde, „Unklar“ eine Aufgabe, „Einrichtteil“ nichts | `QualitaetDatenbankTests` „Rueckmeldung_legt…“ |
| Nach jedem Entscheid stimmt die Mengenbilanz in der Fertigung; zwei zugleich buchen kein Stück doppelt | `QualitaetDatenbankTests` „Entscheide_verteilen…“, „Gleichzeitige_Entscheide…“ |
| Klärung in CO02 und Storno der Meldung ziehen den Befund nach | `QualitaetDatenbankTests` „Klaerung_am_Auftrag…“, „Storno_der_Meldung…“ |
| Sonderfreigabe nur durch eine zweite Person, außer OQM1 erlaubt es | `QualitaetDatenbankTests` „Sonderfreigabe_braucht…“, `e2e/qualitaet.spec.ts` |
| Auftrag und Charge sperren und freigeben; eine Sperre von Hand bleibt | `QualitaetDatenbankTests` „Sperrmenge…“, „Charge_sperren…“ |
| Reklamation in drei Richtungen, Bericht ohne Kosten, Abschluss nicht über offene Maßnahmen und gesperrte Stück hinweg | `QualitaetDatenbankTests` „Kundenreklamation…“, „Befund_wird…“, „Reklamation_schliesst_nicht…“ |
| Ein Katalog für alle Gründe; gesperrte stehen nicht mehr zur Wahl | `QualitaetDatenbankTests` „Fehlerkatalog_ist…“, `e2e/qualitaet.spec.ts` |
| Partner und Kosten nur mit Feldrecht, andere Mandanten nichts; jeder Endpunkt mit jeder Rolle | `QualitaetDatenbankTests`, `QualitaetHostTests` |
| Regeln für Status, Bilanz und Abschluss | `TwErp.Qualitaet.Tests` |
| Seiten: doppelt gesendet mit demselben Schlüssel, Konflikt, Rechte, fehlende Angaben | `QualitaetPages.test.tsx` |
| Klicks: melden 2, in Ordnung 1, Ausschuss 2, Sonderfreigabe beantragen 2; Tasten am Gerät mindestens 44 px | `e2e/qualitaet.spec.ts` |
| Barrierefreiheit und Aussehen in Hell, Dunkel, 1366 px und Tablet hochkant | `a11y.spec.ts`, `visual/qualitaet.visual.ts` |
