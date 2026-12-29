# Welle 17: Prüfungen vollständig auf GitHub

Notizen zum Zweig `welle17/pruefung`. Wie geprüft wird, steht in der [Teststrategie](TESTSTRATEGIE.md#prüfung-in-teilen).

## Windows

Der Workflow „Prüfung“ hat einen Teil auf einem Windows-Läufer: die Testprojekte Betrieb und Dms, danach `freigabe.ps1 -NurPaket` (Paket win-x64, Auslesen aus dem
schreibgeschützten Programmordner, Rauchtest). Drei Tests endeten unter Linux still und zählten dort als grün; sie überspringen sich jetzt mit Grund und zählen unter Windows.

Einen Windows-Rechner vor Ort braucht weiterhin, was auch bisher nur von Hand geht: Dienste `TwErp-*` anlegen und neu starten, Rechte der Dienstkonten, `initdb` auf dem abgesicherten
Ordner ([Teststrategie](TESTSTRATEGIE.md), „Nicht automatisch prüfbar“).

Zwei Tests laufen nur unter Linux: `PostgresEchtTests` (Rücksichern, Trigramm-Erweiterung) braucht die Programme von PostgreSQL 18, auf dem Windows-Läufer liegt 17. An einem
Windows-Rechner mit PostgreSQL 18 laufen sie dort zusätzlich, daher 133 statt 131 Tests in Betrieb.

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

## Uhr

`uhr.yml` stellt nachts Host, Tests, Browser und Datenbank gemeinsam vor (`tools/uhr.mjs`). Bildvergleich und axe laufen dort nicht mit, sie hängen nicht am Datum. Der Leseprozess
bekommt eine geleerte Umgebung und behält deshalb die echte Uhr; er rechnet mit keinem Datum.

Bei Push und von Hand läuft zuerst ein einziger Auftrag (Silvester, E2E 1), die übrigen 24 nur, wenn er grün ist. Nachts laufen alle: Dann zählt, an welchen Tagen etwas rot ist.

libfaketime legt für den ersten Benutzer einen gemeinsamen Speicher an; der Start von PostgreSQL wechselt den Benutzer und brach daran ab. Der Speicher ist abgeschaltet, und die Datenbank läuft von Anfang an als `postgres`.

## Wackler

| Test | Ursache | Stand |
|---|---|---|
| `auftrag-aenderung`, `angebot-kalkulation` | Suche traf zwei Elemente, je nach Ladezustand | Suche eindeutig |
| `zeichnungen` „während des Übernehmens“, Datei fehlt am Artikel | Der Test fragte nach der Datei, sobald die Position da war; sie folgt einen Augenblick später. Mit gedrosseltem Browser und verzögerten Antworten 1 von 80 | wartet auf die Datei |
| derselbe, Meldung bleibt aus (Lauf 52454232967) | nicht nachgestellt in 98 Läufen unter Last. Der Test wartete nicht ab, ob das Sichern überhaupt losging; jetzt tut er das und wird sonst genau dort rot | offen |
| `zeichnungen` „Anfrage nur aus Dateien“, Fokus nach F7 (Lauf 52447058292) | entstand auf der früheren Seite, deren Tabelle es nicht mehr gibt; auf der heutigen in 98 Läufen unter Last nicht nachgestellt | offen, beobachten |
| `anfragetext` (Lauf 52480745600) | Jeder Worker las vor seinem ersten Test eine Probe aus. Vier zugleich, zwei Leseplätze, alles noch kalt: über 10 s | die Probe läuft einmal vor allen Tests, mit eigener Frist |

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
   Offen bleiben dabei die zwei `PostgresEchtTests`: unter Linux gedeckt, unter Windows nicht. Empfehlung: Das genügt für den Hook. Sie prüfen, ob Reihenfolge und Schalter von `pg_dump` und `pg_restore`
   einen alten Stand auch nach neuen Tabellen und mit `pg_trgm` herstellen; das entscheidet PostgreSQL 18, nicht das Betriebssystem. Ungedeckt ist nur der Aufruf unter Windows (Pfade mit Leerzeichen,
   Übergabe der Argumente, Dateisperren). Er ändert sich fast nur mit `Postgres.cs` und `Prozess.cs`. Der Hook sollte deshalb bei Änderungen an `src/Betrieb/` seit dem letzten Tag diese eine Klasse hier verlangen
   (`dotnet test tests/TwErp.Betrieb.Tests --filter PostgresEchtTests`), sonst nichts. PostgreSQL 18 auf dem Windows-Läufer nachzuladen, deckte die Lücke auch,
   hinge aber bei jedem Lauf an einem weiteren großen Download; sinnvoll, sobald der Läufer 18 mitbringt: Dann laufen beide Tests dort von selbst.
2. **`freigabe.ps1 -Nachweis github` und `test:all -- --github`:** Betrieb und Dms aus demselben Grund nicht noch einmal hier.
3. **Regeln für `main`:** „Prüfung vollständig“ als verlangte Prüfung eintragen.
