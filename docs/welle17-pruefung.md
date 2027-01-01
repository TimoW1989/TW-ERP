# Welle 17: Prüfungen vollständig auf GitHub

Notizen zum Zweig `welle17/pruefung`. Wie geprüft wird, steht in der [Teststrategie](TESTSTRATEGIE.md#prüfung-in-teilen).

## Windows

Der Workflow „Prüfung“ hat einen Teil auf einem Windows-Läufer: die Testprojekte Betrieb und Dms, danach `freigabe.ps1 -NurPaket` (Paket win-x64, Auslesen aus dem
schreibgeschützten Programmordner, Rauchtest). Drei Tests endeten unter Linux still und zählten dort als grün; sie überspringen sich jetzt mit Grund und zählen unter Windows.

Einen Windows-Rechner vor Ort braucht weiterhin, was auch bisher nur von Hand geht: Dienste `TwErp-*` anlegen und neu starten, Rechte der Dienstkonten, `initdb` auf dem abgesicherten
Ordner ([Teststrategie](TESTSTRATEGIE.md), „Nicht automatisch prüfbar“).

Drei Tests laufen nur unter Linux: `PostgresEchtTests` (Rücksichern, Trigramm-Erweiterung, Fehler mitten in der Migration) braucht die Programme von PostgreSQL 18, auf dem Windows-Läufer liegt 17. An einem
Windows-Rechner mit PostgreSQL 18 laufen sie dort zusätzlich, daher drei Tests mehr in Betrieb.

Verwalterrechte des Läufers ändern nichts am Ergebnis der Rechtetests: Mit ihnen und mit herabgesetzten Rechten (`runas /trustlevel:0x20000`, Verwaltergruppe nur zum Verweigern)
waren dieselben 131 Tests grün. Ein eigenes einfaches Konto scheiterte am geerbten `TEMP` des startenden Kontos, nicht an einem Test; ein weiterer Versuch brächte nichts Neues.

## axe: beide Farbschemata in einem Test

Vorher öffnete jedes Farbschema die Ansicht neu: 406 Tests. Jetzt sind es 205 mit denselben 406 Prüfungen (201 Ansichten hell und dunkel, vier Seiten ohne Anmeldung wie bisher einzeln); die Listen vorher
und nachher sind deckungsgleich. Umgeschaltet sieht eine Ansicht aus wie gleich dunkel geöffnet: Für alle 201 wurden die berechneten Farben, Rahmen, Schatten und Deckkraft je Elementart in beiden Wegen verglichen.
Bei 197 war kein gemeinsames Element anders, bei vier nur, weil Daten noch luden oder die Prüfung des Servers noch ausstand (blasse Liste, Fehlermarke), nicht wegen anderer Farben. Ein Kontrastfehler, der
nur dunkel besteht, macht den Test rot und nennt `dark`.

## Laden aus dem Netz

`playwright install --with-deps` dauerte einmal elf Minuten statt fünfzehn Sekunden. Es hing am Paketserver von Ubuntu (22 MB mit 36 kB/s), nicht am Browser (sechs Sekunden). Geladen wurden neun
Pakete mit Schriften für fremde Schriftsysteme und eine Fehlerbehebung der Textausgabe; keine Bibliothek fehlte. Jetzt lädt nur noch der Browser ohne Fenster, mit Frist und Neuversuch.

## Bilder

Der Browser läuft im Container von Playwright, über die Prüfsumme festgehalten; Host und Datenbank laufen daneben (`tools/bilder.mjs`). Gründe gegen einen Windows-Läufer: Dessen
Abbild und Schriften wechseln ohne unser Zutun, und nur dort oder auf einem gleichen Windows ließen sich die Bilder nachstellen. Der Container bringt Browser und Schriften mit und
läuft überall, wo es Docker gibt. Dass der Browser über eine Verbindung bedient wird, ändert kein Bild: Zehn Bilder entstanden so Bildpunkt für Bildpunkt wie die heutigen Vorlagen.

Gemessen auf dem Windows-Läufer: Zwei Läufe hintereinander ergaben 385 von 400 Bildern gleich, die übrigen 15 wichen um 1 bis 20 Bildpunkte ab, alle unter der Farbschwelle.
Gegen die eingecheckten Vorlagen waren 371 gleich, höchstens 199 zählende Bildpunkte anders (erlaubt sind 200). Ein Lauf mit allen Bildern dauerte dort rund 13 Minuten.

Im Container gemessen (Lauf 52473694852, verschieden aufgeteilt): Alle Bilder entstanden in 5 bis 6 Minuten je Teil. Zwischen den beiden Läufen unterschieden sich rund 28 von 382 Bildern um einzelne Bildpunkte
unter der Farbschwelle und zwei sichtbar. Diese zwei waren kein Fehler des Containers: Kamen die Artikelvorlagen nach dem Artikel an, verlor die Artikelseite ihren Startfokus. Das ist
auf der Seite behoben, mit Test (`rahmen.spec.ts`, „Startfokus bleibt …“). Verlangt wird vom zweiten Lauf, dass kein Bildpunkt sichtbar anders ist; die 200 erlaubten Bildpunkte des Vergleichs gelten dafür nicht.

Die Vorlagen in `e2e/visual/__screenshots__` sind noch die von Windows; umgestellt wird, wie in [Entwicklung](ENTWICKLUNG.md) „Bildvorlagen von GitHub“ beschrieben:
erst alle Zweige zusammenführen, dann auf genau diesem Stand erzeugen und mit `node tools/bilder.mjs umstellen` in einem Zug übernehmen.

### Durchsicht der 480 Bilder aus dem Container (Lauf 52508702668)

Alle angesehen, Auffälliges in voller Größe neben der Vorlage von Windows. Keine leere Seite, kein Ladezustand, keine unerwartete Meldung. Buchstabenbreiten und daraus folgende
Umbrüche (`automatiken-*`, `kalkulation-*`, `rahmen-auswahlliste-1707-*`, `belegangaben-*`) sind reine Schriftunterschiede. Behoben:

| Fund | Bilder | Behebung |
|---|---|---|
| Reihenfolge anders als beim Nutzer: Die Installation legt die Datenbank mit ICU `de-DE` an, das Abbild von PostgreSQL sortiert ohne Leerzeichen („Demokunde“ vor „Demo Maskinfabrik“) | `partner-liste-*`, `partner-partnerwahl-*`, `material-artikelliste-seiten-*` | `POSTGRES_INITDB_ARGS` in `pruefung.yml`, `bilder.yml` und `tools/uhr.mjs`; ein Test vergleicht mit `Postgres.cs`. Gilt damit auch für die Datenbank- und E2E-Tests |
| Jahr in KV-2026-…, ab Neujahr anders | `pruefmittel-liste-*`, `-bewerten-*`, `-nachweis-*`, `material-nummernkreise-*` | Platzhalter KV-JJJJ, Zeile abgedeckt |
| Abdeckung liegt über Dialog, Meldung oder Kopfleiste davor | `pruefmittel-sperren-*`, `-uebersteuern-*`, `anfrage-mailtext-*`, `angebot-zuschnitt-1280`, `angebot-kalkulation-1280` | `e2e/visual/verdecken.ts`: Die Fläche bleibt hinter dem, was davor liegt |

## Uhr

`uhr.yml` stellt nachts Host, Tests, Browser und Datenbank gemeinsam vor (`tools/uhr.mjs`). Bildvergleich und axe laufen dort nicht mit, sie hängen nicht am Datum. Der Leseprozess
bekommt eine geleerte Umgebung und behält deshalb die echte Uhr; er rechnet mit keinem Datum.

Bei Push und von Hand läuft zuerst Silvester mit .NET, Datenbank 1 und 2 und E2E 1, die übrigen 26 nur, wenn alle vier grün sind. Nachts laufen alle: Dann zählt, an welchen Tagen etwas rot ist.

libfaketime legt für den ersten Benutzer einen gemeinsamen Speicher an; der Start von PostgreSQL wechselt den Benutzer und brach daran ab. Der Speicher ist abgeschaltet, und die Datenbank läuft von Anfang an als `postgres`.

MSBuild brach unter verstellter Uhr nach Sekunden mit „failed to start up within 900000ms“ ab (Lauf 52486299361). Deshalb wird dort alles vorher mit echter Uhr gebaut, und Host wie
Tests starten als fertige Bibliothek (`TW_OHNE_MSBUILD`, gesetzt von `uhr.mjs laufen`); alle anderen Läufe starten wie bisher. Die Ursache träfe auch Host und Tests:
libfaketime gibt aus `pthread_cond_timedwait` sofort zurück, wenn nebenan gerade eine Bedingung angelegt wird. `tools/uhr-warten.c` umgeht das; `uhr.mjs pruefen` misst in jedem Lauf,
wie oft Warten mit und ohne diese Berichtigung zu früh endet. Lauf 52489560897: ohne 2000 von 2000, mit 0.

Was der erste vollständige Lauf (52489560897) fand:

| Rot | Ursache | Stand |
|---|---|---|
| drei Tests zu Versandterminen, wenn morgen frei ist | Fehler im Programm: Der Stichtag des Rückstands lag einen Arbeitstag zu früh. Der Testhelfer rechnete genauso und verdeckte es | behoben mit v2026.12.36, der Helfer sucht unabhängig |
| Anschreiben als PDF, ab dem 21.01.2027 | Fehler im Test: feste Angebotsfrist 20.01.2027. Eine verstrichene Frist übernimmt das Programm absichtlich nicht und sagt das als Hinweis; der Test wäre ab diesem Tag überall rot geworden | Frist liegt drei Wochen voraus; das Verhalten am letzten Tag und danach hat einen eigenen Test |

## Dauer der Datenbankteile

Lauf 52486553042, Sekunden:

| Teil | Einrichten und Ablegen | Bauen | Tests | gesamt | längste Klasse |
|---|---|---|---|---|---|
| 1 | 28 | 121 | 202 | 351 | `AngebotDatenbankTests` 168 |
| 2 | 29 | 112 | 214 | 355 | `AuftragDatenbankTests` 133 |
| 3 | 27 | 109 | 154 | 290 | `UpdateDatenbankTests` 82 |
| 4 | 32 | 98 | 117 | 247 | `AnfrageDatenbankTests` 62 |

Bauen und Einrichten kosten je Teil gut zwei Minuten, dagegen hilft keine Aufteilung. Eine Klasse läuft nacheinander: Teil 1 testete 168 s, genau so lange wie seine längste Klasse. Die
Dauer einer Klasse hängt außerdem davon ab, was daneben läuft (`VorgangDatenbankTests` 35 s, dann 103 s); die Summe sagt die Laufzeit deshalb nur grob voraus. Völlig gleichmäßig
verteilt wären es je 172 s Tests, der längste Teil also rund 40 s kürzer. Der ganze Lauf hätte davon wenig, weil E2E und .NET mit 305 bis 309 s gleich dahinter liegen, und erreichbar
ist es nur, wenn die Klasse `AngebotDatenbankTests` geteilt wird. Es bleibt deshalb, wie es ist.

## Wackler

| Test | Ursache | Stand |
|---|---|---|
| `auftrag-aenderung`, `angebot-kalkulation` | Suche traf zwei Elemente, je nach Ladezustand | Suche eindeutig |
| `zeichnungen` „während des Übernehmens“, Datei fehlt am Artikel | Der Test fragte nach der Datei, sobald die Position da war; sie folgt einen Augenblick später. Mit gedrosseltem Browser und verzögerten Antworten 1 von 80 | wartet auf die Datei |
| derselbe, Meldung bleibt aus (Lauf 52454232967) | nicht nachgestellt in 98 Läufen unter Last. Der Test wartete nicht ab, ob das Sichern überhaupt losging; jetzt tut er das und wird sonst genau dort rot | offen |
| `zeichnungen` „Anfrage nur aus Dateien“, Fokus nach F7 (Lauf 52447058292) | entstand auf der früheren Seite, deren Tabelle es nicht mehr gibt; auf der heutigen in 98 Läufen unter Last nicht nachgestellt | offen, beobachten |
| `anfragetext` (Lauf 52480745600) | Jeder Worker las vor seinem ersten Test eine Probe aus. Vier zugleich, zwei Leseplätze, alles noch kalt: über 10 s | die Probe läuft einmal vor allen Tests, mit eigener Frist |
| `angebot-telefon` „Lagerplatte bleibt in Stück“ (Lauf 52486553042) | Die Seite rechnet kurz nach der letzten Eingabe nach; da hatte das Aufräumen den Entwurf schon verworfen, Antwort 409. Mit verzögerter Anfrage nachgestellt | Aufräumen verlässt zuerst die Seite, auch in `angebot-kopie` |

Zu den beiden offenen gibt es keine Spur, weil der Lauf am Ende grün war. Seit dieser Welle werden Spuren auch dann abgelegt.

## Laufzeittests

`tests/Laufzeitvergleich.cs` misst Bezug und Arbeit unmittelbar nacheinander und etwa gleich lang. Rot wird erst, was in drei Versuchen jedes Mal über der Grenze liegt. Jede Grenze ist
enger als vorher (dort das Fünfzigfache des kleinen Laufs und eine Sekunde). Mit absichtlich langsamem Code gemessen, Vielfaches des Bezugs:

| Test | erlaubt | gesund | mit Bremse |
|---|---|---|---|
| Beleg mit 200 Positionen | 4 | 0,4 | 6,8 (quadratisch in den Positionen) |
| Zehn Belege zugleich | 2 | 0,3 | 5,4 (behindern sich) |
| Zuschnitt, 30 Zeilen auf 10 Formaten | 4 | 1,5 | 7,1 (wächst mit der vierten Potenz der Zeilen) |
| Zuschnitt mit Auffüllen | 4 | 0,8 | 7,9 |
| Zuschnitt Fertigteil | 4 | 1,5 | 7,0 |
| Verschnitt, fünf Maße | 4 | 0,4 | 218,6 (ohne Schrittgrenze) |
| Übliche Verschnittaufgaben | 4 | 0,4 | 4,8 |
| Zuordnen von 13.000 Objekten | 10 | 3,9 | 18,2 (auf dem Läufer) |
| Import von 5.000 Zeilen: Vorschau, Lauf, zweite Vorschau | 4 | 0,7 / 1,0 / 1,3 | 8,5 / 6,9 / 7,9 (auf dem Läufer) |
| Leseprozess nach der Frist, Anteil der Lesezeit | 0,15 | unter 0,15 | 0,6 (1,5 s später beendet) |

## Vorschläge, noch nicht umgesetzt

Sie ändern, was vor `main` und einem Release geprüft wird, und brauchen deshalb die Zustimmung des Inhabers:

1. **Push-Hook:** Ist „Prüfung vollständig“ für den Commit grün, auch für `main` und Tags nur noch bauen. `tools/push-umfang.mjs` liefert dann `bauen` statt `windows`; ohne Nachweis und
   bei jedem Zweifel bleibt es beim vollen Umfang. Vorher muss feststehen, dass der Nachweis den Windows-Teil verlangt.
   Offen bleiben dabei die drei `PostgresEchtTests`: unter Linux gedeckt, unter Windows nicht. Empfehlung: Das genügt für den Hook. Sie prüfen, ob Reihenfolge und Schalter von `pg_dump` und `pg_restore`
   einen alten Stand auch nach neuen Tabellen und mit `pg_trgm` herstellen; das entscheidet PostgreSQL 18, nicht das Betriebssystem. Ungedeckt ist nur der Aufruf unter Windows (Pfade mit Leerzeichen,
   Übergabe der Argumente, Dateisperren). Er ändert sich fast nur mit `Postgres.cs` und `Prozess.cs`. Der Hook sollte deshalb bei Änderungen an `src/Betrieb/` seit dem letzten Tag diese eine Klasse hier verlangen
   (`dotnet test tests/TwErp.Betrieb.Tests --filter PostgresEchtTests`), sonst nichts. PostgreSQL 18 auf dem Windows-Läufer nachzuladen, deckte die Lücke auch,
   hinge aber bei jedem Lauf an einem weiteren großen Download; sinnvoll, sobald der Läufer 18 mitbringt: Dann laufen sie dort von selbst.
2. **`freigabe.ps1 -Nachweis github` und `test:all -- --github`:** Betrieb und Dms aus demselben Grund nicht noch einmal hier.
3. **Regeln für `main`:** „Prüfung vollständig“ als verlangte Prüfung eintragen.
