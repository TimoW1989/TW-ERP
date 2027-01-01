# Entwicklung (.NET-Seite)

Kurzanleitung für Bauen, Starten und die Prüfstufen des Backends. Die Weboberfläche
und ihre Prüfungen beschreibt [TESTSTRATEGIE.md](TESTSTRATEGIE.md).

## Vorgehen je Modul

Verbindliche Regeln: [LEITPLANKEN.md](LEITPLANKEN.md) (vom Nutzer freigegeben). Modulkarte und Verträge:
[ARCHITEKTUR.md](ARCHITEKTUR.md). Reihenfolge der Punkte: [BACKLOG.md](BACKLOG.md).

**Entlang der Prozesskette:** Anfrage → Kalkulation → Angebot → Auftrag → Arbeitsvorbereitung/Plantafel →
Fertigung (Werker-Terminal) → Prüfung → Versand/Lieferschein → Abschluss. Jedes Modul wächst in drei Ausbaustufen:

| Stufe | Inhalt | Ziel |
|---|---|---|
| Kern | kleinster fachlich vollständiger Ablauf mit Stammdaten, Rechten, Protokoll, Mandant | die Kette lässt sich ohne Medienbruch durchspielen |
| Ausbau | Fachtiefe (Varianten, Sonderfälle, Auswertungen, Verbindungen zu Nachbarmodulen) | die Fachrolle erledigt ihre tägliche Arbeit vollständig im System |
| Komfort | Automatik, Vorschläge, Massenänderung, Monitore, Kanäle | weniger Klicks, weniger Rückfragen |

Grundsatz (Vorschlag, Entwurf): die Kette zuerst in der Kernstufe schließen, dann je Modul ausbauen.

**Schritte je Modul (und je größerem Paket):**

1. **Wunschregister und Leitplanken prüfen:** alle Einträge zum Modul im internen Wunschregister und in
   LEITPLANKEN.md (öffentlich) bzw. den internen Leitplanken sammeln; Widersprüche notieren.
2. **Recherche:** Fachablauf, Normen, übliche Lösungen am Markt; Ergebnis als Quellenliste im Konzept
   (ohne Seiten von Software-Anbietern, Leitplanke S10; solche Quellen ins interne Repo).
3. **Konzept** unter `docs/konzepte/<modul>.md`, mit Abhängigkeiten:
   - Verträge: welche fremden `*.Contracts` werden genutzt, welche eigenen angeboten (Eintrag in ARCHITEKTUR.md);
   - Berechtigungen, Rollen und Feldrechte im Manifest (sensible Felder benennen);
   - Änderungsprotokoll (`[Protokolliert]`-Entitäten) und Mandantenbezug (`IMandantEigen`);
   - DMS und Artikelindex (welche Dokumente, welche Vorgänge speichern Artikel + Index);
   - Vorgang-Modul (welche Vorgangstypen, wer entscheidet, Folgeaktion);
   - Prod/Dev (Migration, Demodaten nur Mandant 900, Verhalten beim Update);
   - **Paketzuschnitt** mit Abnahmekriterien je Paket (jedes Kriterium später mit Test, siehe TESTSTRATEGIE.md).
4. **Gebündelte Rückfragen an den Nutzer:** nur echte Entscheidungen, gesammelt in einer Runde, jede mit
   eigener begründeter Empfehlung. Ohne Antwort gilt die Empfehlung als Annahme (BACKLOG „Annahmen“).
5. **Bau paketweise:** je Paket alle Prüfstufen grün (unten und TESTSTRATEGIE.md), Doku im selben Commit;
   danach TW-ERP im Demomandanten **in der Fachrolle** mit einer realistischen Aufgabe bedienen und Befunde ins
   Backlog („Offene Punkte“) schreiben.
6. **Unabhängiges Gutachten an Meilensteinen** (Modul in einer Stufe fertig, vor Phasenwechsel); Befunde ins Backlog.
7. **Release erst Dev, dann Prod:** Release veröffentlichen, in Dev einspielen und prüfen, erst dann in Prod
   aktiv schalten (`twerp-betrieb`, siehe [BETRIEB.md](BETRIEB.md)).

## Voraussetzungen

Dieser Abschnitt beschreibt Windows; für einen Mac siehe [Entwicklung unter macOS](#entwicklung-unter-macos). Auf jedem System sagt `npm run einrichtung`, was noch fehlt, und nennt den Befehl dazu.

- .NET SDK 10.0.405 oder neueres Feature-Band (siehe `global.json`), installiert z. B. mit
  `winget install --id Microsoft.DotNet.SDK.10 --exact`.
- PostgreSQL 18 als Windows-Dienst auf Port 5432 (Einrichtung siehe [Datenbank](#datenbank)).
- Node.js 24 für Oberfläche und Web-Prüfungen (siehe [TESTSTRATEGIE.md](TESTSTRATEGIE.md)).
- Lokale Werkzeuge (Stryker, dotnet-ef) einmalig: `dotnet tool restore`
- PowerShell-Skripte unter Windows mit `powershell -ExecutionPolicy Bypass -File …` aufrufen,
  falls die Ausführungsrichtlinie Skripte sperrt.

## Bauen und Starten

```powershell
dotnet build TwErp.slnx                       # Debug
dotnet build TwErp.slnx -c Release            # wie CI, Warnungen sind Fehler
dotnet run --project src/Host/TwErp.Host      # http://localhost:5080
```

## Entwicklung unter macOS

Bauen, Starten und Testen gehen auf einem Mac mit Apple-Prozessor (arm64) genauso wie unter Windows. Ausgeliefert wird dafür nichts: Pakete gibt es nur für `win-x64` und `linux-x64`.
Der Workflow „Entwicklung unter macOS“ (`mac.yml`) lässt alle Tests auf einem Mac laufen, eingerichtet mit den Schritten 3 bis 6; Node.js und .NET bringt dort der Läufer mit.

### Schritt für Schritt

Alles geschieht im Programm „Terminal“ (Programme → Dienstprogramme): Zeile hineinkopieren, Eingabetaste, warten, bis wieder die Eingabemarke `%` erscheint. Fragt es nach dem Passwort, ist das
des Mac-Kontos gemeint; beim Tippen erscheint nichts.

**Zuerst [Homebrew](https://brew.sh)** mit der Zeile von dort installieren. Am Ende zeigt es unter „Next steps“ Zeilen, die den Befehl `brew` bekannt machen: auch diese kopieren und ausführen.
Geprüft mit `brew --version`; kommt „command not found“, fehlen die „Next steps“.

| Schritt | Befehl | Was er tut |
|---|---|---|
| 1. Werkzeuge | `brew install node@24 postgresql@18 gh powershell` | Node.js 24, PostgreSQL 18, GitHub-Programm, PowerShell 7 |
| | `brew link --overwrite node@24` | macht `node` und `npm` bekannt |
| | `brew install --cask dotnet-sdk@10` | .NET SDK 10 (`global.json`: 10.0.405 oder neuer). Ohne `@10` käme die neueste Hauptversion, und die passt nicht |
| | Terminal schließen und neu öffnen | sonst kennt es `dotnet` noch nicht |
| 2. Anmelden, Code holen | `gh auth login` | Antworten: „GitHub.com“, „HTTPS“, „Yes“, „Login with a web browser“; dann den gezeigten Code im Browser eingeben |
| | `gh repo clone TimoW1989/TW-ERP` | legt den Ordner `TW-ERP` im aktuellen Ordner an |
| | `cd TW-ERP` | wechselt hinein. Alles Weitere gilt in diesem Ordner, auch nach jedem neuen Öffnen des Terminals |
| 3. Hook einschalten | `git config core.hooksPath .githooks` | prüft vor jedem Push |
| 4. Pakete | `npm ci` | |
| | `npx playwright install chromium` | Browser für die E2E-Tests |
| 5. Datenbank | `brew services start postgresql@18` | startet PostgreSQL, künftig auch nach jedem Neustart |
| | `npm run einrichtung -- datenbank` | legt Rolle und Datenbank `twerp` an |
| 6. Bauen | `npm run build` | Oberfläche |
| | `dotnet build TwErp.slnx` | Server; am Ende steht „0 Fehler“ oder „0 Error(s)“ |
| 7. Nachsehen | `npm run einrichtung` | jede Zeile beginnt mit „gut“; sonst steht darunter der Befehl, der hilft |
| 8. Starten | `npm run host` | läuft, bis man Ctrl+C drückt; im Browser <http://localhost:5080> öffnen |

- **Schritt 5** richtet die Datenbank ein wie im Betrieb (Rolle ohne besondere Rechte, Sortierung ICU `de-DE`) und hinterlegt die Verbindung als User Secret des Hosts. Das Passwort ist zufällig und wird
  nirgends angezeigt. Ist eines davon schon da, ändert der Befehl nichts.
- **Datenbank neu anfangen** (löscht alle Daten darin): `npm run host` beenden, diese Zeilen ausführen, dann noch einmal `npm run einrichtung -- datenbank`.

  ```sh
  /opt/homebrew/opt/postgresql@18/bin/dropdb twerp
  /opt/homebrew/opt/postgresql@18/bin/dropuser twerp
  dotnet user-secrets remove 'ConnectionStrings:TwErp' --project src/Host/TwErp.Host
  ```

- **Beim ersten Start** legt der Host Schemas und Demodaten an; anmelden im Mandanten 900, zum Beispiel als `demo.kalkulator`. Die Passwörter der Demobenutzer stehen in
  `src/Kernel/TwErp.Kernel.Data/Benutzer/BenutzerStart.cs`, weitere Rollen unter [Anmeldung](#anmeldung-und-berechtigungen).
- **Port 5080 belegt:** `TW_E2E_PORT=5081 npm run host`. Umgebungsvariablen stehen in zsh vor dem Befehl, nicht als `$env:…`.

### Testen

| Was | Befehl |
|---|---|
| Web: Typen, Lint, Kontrast, Unit-Tests | `npm run typecheck; npm run lint; npm run contrast; npm test` |
| alle .NET-Tests samt Datenbanktests | `dotnet test TwErp.slnx` |
| ein Projekt | `node tools-dotnet/testen.mjs Preise` |
| E2E und axe | `npm run test:e2e` |
| alles, was hier läuft | `npm run test:all` |
| Freigabe | `pwsh tools-dotnet/freigabe.ps1 -Nachweis github` |

### Was ein Mac nicht prüfen kann und wer es stattdessen prüft

| Teil | Grund | geprüft von |
|---|---|---|
| Paket `win-x64` aus schreibgeschütztem Ordner, Rauchtest unter Windows | Programme und Dateirechte von Windows | „Prüfung“, Auftrag „Windows“ (`freigabe.ps1 -NurPaket`) |
| Dateirechte, Verknüpfungen und Dienste des Betriebswerkzeugs, Schutz des Leseprozesses unter Windows (Tests mit `WindowsFact`) | dasselbe | „Prüfung“, Auftrag „Windows“ |
| Sichern und Rückfall mit PostgreSQL 18 unter Windows (`PostgresEchtTests`) | Programme von Windows; die Tests selbst laufen auch hier, aber mit den Programmen für macOS | „Entwicklung unter macOS“, Auftrag „Betriebswerkzeug unter Windows mit PostgreSQL 18“ |
| Schutz des Leseprozesses unter Linux (Landlock, seccomp) | Kern von Linux | „Prüfung“, Auftrag „.NET-Tests“; Selbsttest im Release |
| Bildvergleich | Der Browser zeichnet je System anders, die Vorlagen kommen aus dem Container | „Prüfung“, Auftrag „Bildvergleich“; mit Docker auch `node tools/bilder.mjs vergleichen` |
| Uhrentests | stellen die Uhr mit einer Linux-Bibliothek | „Uhrentests“ |
| Testversion (`testversion.ps1`) | packt PostgreSQL für Windows ein | niemand; sie wird nur unter Windows gebaut |

Ausliefern vom Mac aus: den Commit nach `pruefung/<name>` pushen und warten, bis „Prüfung vollständig“ grün ist. Ist `src/Betrieb` seit dem letzten Release geändert, denselben Commit auch nach `pruefung/mac-<name>`
pushen. `freigabe.ps1 -Nachweis github` und der Hook vor dem Push verlangen beides für genau diesen Commit (`node tools/nachweis.mjs windows`); fehlt es, ist die Freigabe rot, und der Hook
sperrt den Push nach `main` und den eines Tags. Unter Windows liefen stattdessen alle Tests hier; auf dem Mac überspringen sich die für Windows, deshalb gibt es diesen Ersatz dort nicht.

### Leseprozess unter macOS

`twerp-auslesen` benutzt dieselben Fassungen von PDFium und Tesseract, für `osx-arm64`. Der Schutz ist eine Sandbox des Systems (kein Netz, kein Schreiben, Lesen nur im Programm- und Systembereich), dazu Grenzen für
Rechenzeit und Speicher. Die Tests dazu laufen auch hier. Für den Betrieb reicht das nicht: Die Schnittstelle gilt bei Apple als veraltet, die Speichergrenze überwacht der Prozess selbst (für die Texterkennung, ein eigenes Programm, gilt sie nicht), und ob es eine Datei
gibt, darf er überall nachsehen. Deshalb:

- `SchutzMacos.cs` wird nur für `osx-arm64` übersetzt (`ENTWICKLUNG_MACOS`). Builds für Windows und Linux enthalten nichts davon, auch wenn sie auf einem Mac entstehen.
- `dotnet publish` für macOS bricht mit einer Meldung ab. Läge doch etwas davon in einem Paket, wäre die Prüfung der Lizenzhinweise rot (`bblanchon.PDFium.macOS` steht nicht in `THIRD-PARTY-NOTICES.txt`).

## Prüfstufen

| Stufe | Befehl |
|---|---|
| Format/Codestil | `dotnet format TwErp.slnx --verify-no-changes` |
| Analyse (Analyzer `latest-recommended`, Codestil im Build) | `dotnet build TwErp.slnx -c Release` (muss ohne Warnung bauen) |
| Unit- und Eigenschaftstests (xUnit, FsCheck) | `dotnet test tests/TwErp.Kalkulation.Tests`, `dotnet test tests/TwErp.Ressourcen.Tests`, `dotnet test tests/TwErp.Kernel.Tests` (Mengen), `dotnet test tests/TwErp.Material.Tests`, `dotnet test tests/TwErp.Vorgang.Tests`, `dotnet test tests/TwErp.Partner.Tests` |
| Architekturtests (Modulgrenzen) | `dotnet test tests/TwErp.ArchitectureTests` |
| Integrationstests (Host im Speicher, HTTP, ohne Datenbank) | `dotnet test tests/TwErp.Host.Tests` |
| Betriebswerkzeug (Einrichten, Update, Rückfall, Freigaberegel; simulierte Dienste) | `dotnet test tests/TwErp.Betrieb.Tests` |
| Datenbanktests (echte PostgreSQL, überspringen sich ohne Verbindung) | `dotnet test tests/TwErp.Datenbank.Tests` |
| Alle Tests | `dotnet test TwErp.slnx` |
| Coverage (lokal, ohne Schwellen) | `dotnet test TwErp.slnx --collect:"XPlat Code Coverage" --results-directory TestResults` → `TestResults/*/coverage.cobertura.xml` |
| Mutationstests (Stryker.NET, Kalkulation) | `cd tests/TwErp.Kalkulation.Tests; dotnet stryker` → `StrykerOutput/*/reports/mutation-report.html` |
| Mutationstests Mengen (Ziel ≥ 90 %) | `cd tests/TwErp.Kernel.Tests; dotnet stryker` (nur `Kernel/Mengen`) |
| Schwachstellen (NuGet, transitiv) | `powershell -ExecutionPolicy Bypass -File tools-dotnet/check-vulnerable.ps1` (Exit 1 bei Funden) |
| Freigabe (Format, Release-Build, Tests, Schwachstellen, Start-Rauchtest) | `powershell -ExecutionPolicy Bypass -File tools-dotnet/freigabe.ps1` |

Abgeschwächte Analyzer-Regeln stehen mit Begründung in den `.editorconfig`-Dateien
(`tests/.editorconfig`: CA1707 für Testnamen mit Unterstrichen).

Die Freigabe baut, prüft Format und Schwachstellen nebeneinander, testet danach allein und endet nach der ersten roten Stufe (`-Alles` macht weiter). Für jede Stufe stehen Beginn,
Dauer und Hinweis in der Ausgabe. Tests, die für denselben Commit schon grün waren, wiederholt sie auf Wunsch nicht:

```powershell
npm run test:all; if ($?) { powershell -ExecutionPolicy Bypass -File tools-dotnet/freigabe.ps1 -Nachweis test-all }           # alles hier, .NET-Tests einmal
npm run test:all -- --github; if ($?) { powershell -ExecutionPolicy Bypass -File tools-dotnet/freigabe.ps1 -Nachweis github }  # .NET-Tests und E2E auf GitHub
```

Der Nachweis gilt nur für genau diesen Commit, einen unveränderten Arbeitsordner und einen Lauf ohne übersprungene Tests (`tools/nachweis.mjs`); fehlt er, ist die Stufe rot.
Ohne `-Nachweis` laufen alle Tests.

Die Freigabe startet den Host aus `bin/Release` auf Port 5099 (Parameter `-Port`), fragt
`/health` und `/api/system` ab und beendet ihn wieder. Scheitert der Start, steht das Startprotokoll (Ausgabe und Fehler, ohne
Zugangsdaten) gleich in der Ausgabe. Exit 0 nur, wenn alle Stufen grün sind.

## Datenbank

PostgreSQL 18, eine Datenbank `twerp`, je Modul ein Schema: `kern` (Mandantenstamm `kern.mandant`),
`kalkulation` (gespeicherte Kalkulationen `kalkulation.kalkulation` mit `regelwerk` und Schnappschuss, `.arbeitsgang`
samt Fremdarbeitsgängen, `.einmalkosten`),
`ressourcen` (Arbeitsplatzstamm: `.arbeitsplatzgruppe`, `.schichtmodell` mit Schichten als jsonb,
`.arbeitsplatz`, `.kalendertag` für Feiertage und Betriebsurlaub), `material` (`.werkstoff`, `.artikel`,
`.artikel_einheit`), `partner` (`.partner`, `.rolle`, `.adresse`, `.ansprechpartner`, `.sperre`, `.vorgabe`, `.bedingung`); eigene Zähleinheiten in `kern.mengeneinheit`. Migrationsreihenfolge kern → benutzer → material → übrige.
Jedes Schema hat seine eigene Migrationshistorie (`<schema>.__ef_migrations_history`) und seinen
eigenen DbContext; Module sehen keine fremden Schemas. Namen sind snake_case. Jede Abfrage auf
mandanteneigene Tabellen ist automatisch nach dem Mandanten gefiltert; ohne Mandant (weder Sitzung noch
`Systemkontext`) bricht sie mit `InvalidOperationException` ab, statt still leer zu antworten. Jedes Schema hat
zusätzlich `ausgang`/`eingang` (Ereignisse), der Kern `kern.nummernkreis`.

**Datenbankverbindungen.** Eine Anfrage hält höchstens eine Verbindung. Braucht ein Endpunkt in seiner Transaktion eine zweite (Nummernkreis im Schema `kern`, Rechteauskunft
eines anderen Moduls), trägt er `.ZweiVerbindungen()`: Höchstens ein Drittel des Pools steht diesen Anfragen gleichzeitig offen, sonst warteten sie alle aufeinander. Ein Dienst
hinter einem Vertrag belegt den Platz selbst (`Verbindungsvorrat.BelegenAsync` vor der Transaktion, der Endpunkt trägt `eigeneGrenze: true`), denn andere Module rufen ihn ohne
Endpunkt. Lieber vorher lesen, dann schreiben. In den Datenbanktests zählt `Verbindungszaehler` mit; eine zweite Verbindung ohne Kennzeichen und jede dritte lässt die Anfrage scheitern. Ist keine Verbindung
frei (Pool, `53300`, Datenbank startet), antwortet der Host 503 mit `Retry-After`; die Oberfläche wiederholt lesende Anfragen zweimal und zeigt sonst „Der Server ist gerade
ausgelastet“. Jeder andere unerwartete Fehler ist ein 500 mit deutscher Meldung und einer Kennung, unter der er im Protokoll steht.
Lässt sich der Inhalt einer Anfrage nicht lesen (Stückzahl 2,5, Text statt Zahl), antwortet `Eingabefehler` mit 400 und Meldung am Feld wie jede andere Prüfung.

**Ohne Verbindungszeichenfolge** startet der Host trotzdem: Rechen-Endpunkte (`/berechnen`,
`/staffel`, `/beispiel`, …) arbeiten, Persistenz-Endpunkte antworten 503 mit ProblemDetails.
So laufen CI und die Web-E2E-Tests ohne Datenbank.

### Einrichtung (einmalig)

Rolle und Datenbank als Superuser `postgres` anlegen; das Passwort fragt `psql` ab (`\password`),
es steht so in keinem Befehlsverlauf:

```powershell
& 'C:\Program Files\PostgreSQL\18\bin\psql.exe' -U postgres -c "CREATE ROLE twerp LOGIN" -c "CREATE DATABASE twerp OWNER twerp"
& 'C:\Program Files\PostgreSQL\18\bin\psql.exe' -U postgres -c "\password twerp"
```

Die Rolle braucht kein `CREATEDB`: die Datenbanktests arbeiten mit Schemapräfix in `twerp` (s. u.).

Verbindungszeichenfolge als User Secret des Hosts setzen, Passwort verdeckt eingeben:

```powershell
$pw = Read-Host 'Passwort für twerp' -AsSecureString
$klar = [Runtime.InteropServices.Marshal]::PtrToStringBSTR([Runtime.InteropServices.Marshal]::SecureStringToBSTR($pw))
dotnet user-secrets set 'ConnectionStrings:TwErp' "Host=localhost;Port=5432;Database=twerp;Username=twerp;Password=$klar" --project src/Host/TwErp.Host
Remove-Variable klar, pw
```

Nicht `dotnet user-secrets list` ausführen (zeigt das Passwort). User Secrets gelten nur in
`Development`; in Produktion kommt die Verbindung aus der Umgebung (`ConnectionStrings__TwErp`).

### Konfiguration

| Schlüssel | Standard | Bedeutung |
|---|---|---|
| `ConnectionStrings:TwErp` | – | Verbindung; fehlt sie, antworten Persistenz-Endpunkte 503 |
| `Datenbank:MigrationBeimStart` | `true` nur in Development | Host wendet ausstehende Migrationen beim Start an (kern zuerst, dann Module) |
| `Datenbank:DemoBeimStart` | wie `MigrationBeimStart` | Demomandant 900 „Demo Lohnfertigung GmbH“ samt Beispielkalkulation anlegen (idempotent) |
| `Datenbank:SchemaPraefix` | leer | Präfix vor jedem Schema, nur für Tests (`t_1a2b3c4d_kern`) |
| `Datenbank:Poolgrenze` | `60` | höchstens so viele Verbindungen dieses Hosts (5 bis 1000), wenn die Verbindungszeichenfolge keine eigene nennt. PostgreSQL erlaubt ab Werk 100, davon 97 für Anwendungen; mehrere Hosts am selben Server teilen sie sich |
| `Umgebung:Kennung` | leer | `prod` \| `dev` für Installationen ([BETRIEB.md](BETRIEB.md)); leer = Entwicklung/Testversion. Bestimmt Cookie (`twerp-dev.sitzung`), Data-Protection-Name (`TW-ERP-dev`), Kennung in `/api/system` und ShellBar; Prod erzwingt `DemoBeimStart=false` |
| `Umgebung:Name` | `PROD`/`DEV` | Anzeigename in Chip und Titel (Dev-Hinweis: „Entwicklung“ bzw. eigener Name) |
| `Umgebung:Partner:Adresse` | leer | Startadresse der anderen Umgebung (z. B. `http://dev.twerp.localhost:5200`), nur http/https ohne Anmeldedaten, Abfrage, Anker; sonst startet der Host nicht. Kommt als `partner { kennung, name, adresse }` in `/api/system`; die Anmeldeseite zeigt damit „Produktiv \| Entwicklung“. Setzt `twerp-betrieb` |
| `Umgebung:Partner:Name` | `DEV`/`PROD` | Anzeigename der Partnerumgebung |
| `Ereignisse:Zusteller` | `true` | Hintergrunddienst stellt Ereignisse aus allen Ausgangsbüchern zu (Datenbanktests: `false`, sie rufen `Ereigniszusteller.ZustellenAsync` selbst) |
| `Ereignisse:IntervallMillisekunden` | `2000` | Abstand der Durchläufe (mindestens 100) |
| `Ereignisse:MaxVersuche` | `10` | danach Totliste (`ausgang.tot`); Abstand der Wiederholungen 2^Versuch s, höchstens 1 h |
| `Material:Dublettenlauf` | `true` | Paare möglicher Dubletten im Hintergrund rechnen (Datenbanktests: `false`, dort rechnet sie das Öffnen von MM07) |
| `Vorgang:Waechter` | `true` | Fristenwächter als Hintergrunddienst (Datenbanktests: `false`, sie rufen `Fristenwaechter.LaufAsync` selbst) |
| `Vorgang:IntervallSekunden` | `60` | Abstand der Fristprüfung (Eskalation) |
| `Vorgang:AbgleichMinuten` | `10` | Abstand des vollständigen Abgleichs aller Automatiken; nach dem Sichern eines Objekts folgt seine Aufgabe ohnehin in unter zwei Sekunden |
| `Betrieb:Ordner` | aus `--konfig` | Ordner `betrieb` der Installation (Aufträge, Zustand des Betriebsdienstes). Ergibt sich aus `<Wurzel>/<umg>/konfig/twerp.json`; ohne Installation leer |
| `Betrieb:Updatewaechter` | `true` | Hintergrunddienst, der geplante Updates übergibt und Ergebnisse einträgt (Tests rufen `Updatesteuerung.DurchlaufAsync` selbst) |
| `Dokumente:MaxMegabyte` | `50` | größte Datei beim Ablegen (1 bis 1000) |
| `Dokumente:MaxJeObjekt` | `200` | Dokumente je Objekt (1 bis 1000) |
| `Dokumente:EingangStunden` | `72` | so lange bleibt eine hochgeladene, nie übernommene Datei im Eingang (1 bis 8760) |
| `Auslesen:Sekunden` | `90` | Zeit je Zeichnung samt Texterkennung (5 bis 600) |
| `Auslesen:MaxSpeicherMegabyte` | `1024` | Speicher je Leseprozess (256 bis 8192) |
| `Auslesen:MaxSeiten` | `5` | gelesene Seiten je Datei (1 bis 50) |
| `Auslesen:Gleichzeitig` | `2` | so viele Dateien werden zugleich gelesen, weitere warten (1 bis 16) |
| `Betrieb:ForwardedHeaders` | `false` | X-Forwarded-For/-Proto nur von 127.0.0.1/::1 übernehmen (hinter einem Reverse Proxy, Paket 3) |

**Umgebungsmarke** `kern.installation` (eine Zeile): Mit Kennung startet der Host nur, wenn die Marke passt; ohne
Kennung nur gegen eine Datenbank ohne Marke (die Entwicklung kann nie eine Prod-/Dev-Datenbank migrieren).
Gesetzt wird sie nur von `TwErp.Host migrieren --marke-setzen` auf einer leeren Datenbank (Einrichtung).

**Befehle des Hosts:** `TwErp.Host --version` (Kalender-Version aus `Directory.Build.props`),
`TwErp.Host migrieren [--marke-setzen] --konfig <pfad>` (Exit 0, 3 = Umgebung passt nicht, 1 = Fehler; Ausgabe
`MIGRATIONEN_ANGEWENDET=n`). Konfiguration außerhalb des Programmordners mit `--konfig <pfad>` oder `TWERP_KONFIG`.
`GET /health` meldet `{ status, version, umgebung, datenbank, ausstehendeMigrationen }`: 200 bei erreichbarer
Datenbank ohne ausstehende Migrationen (ohne konfigurierte Datenbank `datenbank: "nicht konfiguriert"`, ebenfalls 200), sonst 503.
Als Windows-Dienst bzw. unter systemd läuft der Host ohne Zusatz (`AddWindowsService`, `AddSystemd`).

**Betriebswerkzeug** `src/Betrieb/TwErp.Betrieb` (`twerp-betrieb`, liegt im Release neben dem Host): einrichten,
status, aktualisieren (mit Sicherung und Rückfall), zurueck, sichern; Dienste, PostgreSQL, Host, Health, Rechte und
Verknüpfungen hinter Schnittstellen (`Adapter.cs`), Tests mit Fakes in `tests/TwErp.Betrieb.Tests`. `twerp-betrieb dienst` ist der
**Betriebsdienst** `TwErp-Betrieb` (`Dienst.cs`, ein Durchlauf = `TaktAsync`); sein Dateiformat teilt er mit dem Host über
`src/Betrieb/TwErp.Betrieb.Vertrag` (ohne Abhängigkeiten). Sicherheitsmodell: [installation-betrieb.md](konzepte/installation-betrieb.md) 4.5.
Was der Dienst startet oder liest, darf kein niedriger berechtigtes Konto ändern können: neue Ordner in `Betriebsdiensteinrichtung.cs` mit
`IRechte` absichern, Pfade und Schalter nie aus Dateien des Hosts übernehmen. Auf einem Entwicklungsrechner nichts davon als Administrator
ausprobieren; `RechteTests` und `PostgresEchtTests` arbeiten mit Temp-Ordnern ohne Verwalterrechte.

**Update über die Oberfläche** (`Betrieb/Update*.cs` in der Kernpersistenz, Seite `UpdatePage.tsx`, Hinweis `Updatehinweis.tsx`):

| Methode | Pfad unter `/api/system/update` | Bedeutung |
|---|---|---|
| GET | `/hinweis` | jeder Angemeldete, alle 20 s aus dem Speicher: `{ jetzt, version, lauf: { status, auf, faelligAm, schritt } \| null }`; verlängert die Sitzung nicht |
| GET | – | Seite: installiert, Dienstzustand, Einrichtungsbefehl, neuere `versionen` mit `sperrgrund`, `umgebungen`, offener `lauf`, `protokoll`, Einstellungen |
| POST | – | `{ version, vorlaufMinuten: 0–120, passwort }` → 202; 400 am Feld, 409 mit Klartext (gesperrt, läuft schon, Dienst fehlt) |
| POST | `/abbrechen`, `/pruefen` | Vorlauf abbrechen (409, wenn schon übergeben); Versionen neu laden lassen |
| PUT | `/einstellungen` | `{ taeglichPruefen, vorlaufMinuten }` |

Alles außer `/hinweis` verlangt `system.update.ausfuehren` **und** das Kennzeichen Systemverwalter. Tabellen `kern.updatelauf` (höchstens eine offene
Zeile) und `kern.updateeinstellung`.

Releases: Tag `v<JJJJ.M.N>` → `.github/workflows/release.yml` (Prerelease mit `win-x64`/`linux-x64`, `SHA256SUMS`).

Der Mandant kommt aus der Sitzung (Anmeldung, Abschnitt „Anmeldung und Berechtigungen“); `X-Mandant`
gibt es nur noch im Test-Schema der Testhilfen. Unbekannte Mandanten → 404, ungültige Nummern → 400,
nicht zugeordnete → 403.

### Anmeldung und Berechtigungen

Konzept: `docs/konzepte/benutzerverwaltung.md` (Paket A und B umgesetzt; PIN/Ausweis/Terminal kommen mit dem Werker-Terminal).

- **Anmeldung:** ASP.NET Core Identity (nur Core, PBKDF2) im Schema `benutzer`, Sitzung als Cookie
  `twerp.sitzung` (HttpOnly, SameSite=Strict, 8 h gleitend, höchstens 12 h). Data-Protection-Schlüssel in
  `benutzer.schluessel`, Sitzungen überleben daher einen Neustart. Benutzer gelten installationsweit,
  Rollen je Mandant; der aktive Mandant steht in der Sitzung (`POST /api/system/ich/mandant` wechselt).
- **CSRF:** jede nicht lesende Anfrage unter `/api` braucht `X-TW-Anfrage: 1` und kein fremdes
  `Sec-Fetch-Site`, sonst 403; Inhalt nur JSON (sonst 415). `web/src/lib/api.ts` setzt den Kopf.
- **Berechtigungen** meldet jedes Modul im Manifest an (`Berechtigung`-Liste, Rollenvorschlag je
  mitgelieferter Rolle); `ModuleCatalog` prüft sie beim Start. Jeder Endpunkt trägt genau eines:
  `.Berechtigung(schluessel)`, `.Anonym()` oder `.NurAngemeldet()` (Architekturtest
  `EndpunktschutzTests`). 401/403 kommen als ProblemDetails, 403 mit `berechtigung`. Hängt ein Recht vom Inhalt der
  Anfrage ab, zusätzlich `.PrueftSelbst(schluessel)` und im Endpunkt `Endpunktschutz.KeineBerechtigung` (Beispiel:
  `kalkulation.zuschlaege.aendern` bei POST/PUT einer Kalkulation).
- **Erstinstallation:** Gibt es keinen aktiven Systemverwalter, schreibt der Start einen Einrichtungscode
  ins Log und in `einrichtung.txt` neben der exe (`Anmeldung:Einrichtungsdatei`); die Anmeldeseite bietet
  dann „Ersteinrichtung“.
- **Demobenutzer** je Rolle im Mandanten 900 (`demo.system`, `demo.admin`, `demo.kalkulator`, `demo.av`, `demo.vertrieb`, `demo.vertriebsleitung`, `demo.meister`,
  `demo.werker`, `demo.pruefmittel`, `demo.qualitaet`, `demo.werkzeug`, `demo.lesen`; Passwörter in `BenutzerStart.cs` und im LIESMICH der Testversion). Das
  Zurücksetzen des Demomandanten stellt sie wieder her (Ids bleiben, Sitzungen auch). `demo.system` trägt das Kennzeichen
  Systemverwalter nur zum Ansehen (SCC4, SPAM): Neue Funktionen für die ganze Installation prüfen `Systemverwalter && !Demo`.
- **Ohne Datenbank** in Development greift der Gast (alle Berechtigungen, Mandant 900), in Production nie
  (`Anmeldung:OhneDatenbank` = `Gast` | `Gesperrt`).
- **Entwickler-Konto (optional):** das User Secret `Anmeldung:EntwicklerPasswort` legt in Development den
  Systemverwalter `entwickler` an (abschaltbar mit `Anmeldung:Entwickler = false`).
- **Feldfilter (Paket B):** Berechtigungen mit `Felder` (z. B. `kalkulation.details.sehen`,
  `ressourcen.saetze.sehen`) sind Feldrechte. Ein globaler Endpunktfilter (`MitFeldfilter()` in
  `Program.cs`) entfernt die genannten JSON-Eigenschaften aus jeder Antwort unter `/api/<modul>`, wenn das
  Feldrecht fehlt; neue sensible Felder also im Modulmanifest unter `Felder` eintragen. Schreiben ohne
  Feldrecht: Arbeitsplatz behält Sätze/Kostenstelle, Betriebsmittel den Anschaffungswert, Energiepreise lehnen 403 ab; Kalkulationen ohne `details.sehen` sind ohnehin nur lesbar.
  Test `PaketBDatenbankTests` prüft generisch alle GET-Endpunkte je Feldrecht.
- **Änderungsprotokoll:** Tabelle `aenderung` in jedem Modulschema, geschrieben von `ModulDbContext` in
  derselben `SaveChanges`-Transaktion. Protokolliert werden Entitäten mit `[Protokolliert("Art", Schluessel=…)]`,
  Kinder mit `[ProtokollTeil]`; `[NichtProtokolliert]`, `[OhneWert]` (nur „geändert“) und
  `[Feldberechtigung]` (Feld nur mit Feldrecht sichtbar), `[AuchBeimAnlegen]` (gesetzter Wert steht schon in „Angelegt“) an Eigenschaften. Lesen: `Aenderungsprotokoll.LesenAsync`;
  je Objekt `GET /api/kalkulation/{id}/aenderungen`, `GET /api/ressourcen/arbeitsplaetze/{id}/aenderungen`
  (Recht „sehen“ des Objekts), zentral `GET /api/system/protokoll` und `GET /api/system/anmeldeprotokoll`
  (`system.protokoll.sehen`). Demodaten-Reset schreibt nur einen Hinweis (`Protokollschalter.Aus`).
  Neues Feld: `TW_PROTOKOLLFELDER=schreiben` und der Architekturtest `Liste_der_Protokollfelder_ist_aktuell` schreiben `tests/protokollfelder.json` neu, der Klartext kommt in `web/src/lib/protokoll.ts`; ohne ihn
  scheitert `protokollfelder.test.ts`. Die Anzeige (`Aenderungen.tsx`) liest nach jedem Schreibvorgang nach (`beiSchreiben` in `lib/api.ts`).
- **Mandantenverwaltung (SCC4):** `GET/POST /api/system/mandantenverwaltung`, `PUT …/{nummer}` (Name, Sperre),
  nur Systemverwalter. Wer anlegt, wird Administrator im neuen Mandanten. Gesperrte Mandanten erlauben keine
  Anmeldung und keinen Wechsel. Ohne jeden Mandanten verlangt die Ersteinrichtung `mandantNummer`/`mandantName`
  (`/api/system` meldet `ersterMandantNoetig`).
- **Oberfläche:** `berechtigungFuer(route)` in `web/src/lib/router.ts` nennt den Schlüssel je Seite; Startseite,
  T-Code-Feld und Direktaufruf (Seite „Keine Berechtigung“ mit Schlüssel) richten sich danach. Seiten fragen
  `useDarf()` für Knöpfe und schalten Formulare ohne Änderungsrecht per `<fieldset disabled>` auf nur lesen.

- **Ungesicherte Änderungen:** Jede Pflegeseite hält ihr Formular mit `useFormular` (`laden` nach Laden/Sichern,
  `vorbelegen` für Vorschlagswerte) und meldet sich mit `useUngesichert(geaendert && !nurLesen)` an
  (`web/src/lib/ungesichert.ts`); nach dem Löschen `freigeben()` vor dem Verlassen. Die Rückfrage selbst stellt nur
  `useRoute` (`navigate`, Links, Zurück/Vorwärts, `vorVerlassen` für Abmelden) bzw. der Browser beim Schließen.
- **Suche in Listen:** überall dieselben Regeln, neue Fälle in `tests/suchfaelle.json` prüfen alle Umsetzungen. Kleiner Stamm im Browser:
  `sucher(eingabe)(feld1, feld2, …)` aus `web/src/lib/suche.ts`. Server: `Suchtext` (Kern), kleine Tabellen `abfrage.Suche(eingabe, x => x.Feld, …)`
  (`TwErp.Kernel.Data/Suche/Suchfilter.cs`), große Tabellen eine Suchspalte mit Trigramm-Index ([So baut man eine Liste](#so-baut-man-eine-liste)).
  Umlaut und Umschrift sind dasselbe („fraeser“ = „Fräser“, „strasse“ = „Straße“): `Umlaute.Schreibweisen` fächert das Suchwort auf (höchstens acht Formen; ab vier Fundstellen steht das ß überall, nirgends, nur zuerst oder nur zuletzt), gespeicherte
  Texte und Suchspalten bleiben unverändert. Wie getippt steht zuerst, wo die Liste selbst ordnet (`Suchfilter.WieGetippt`, Auswahllisten); eine Sortierung nach Spalte gilt unverändert.
- **Feldwert zuerst lesen:** `onChange={(e) => { const wert = e.target.value; setForm((x) => ({ ...x, name: wert })) }}`, nie `e.target.value` in der inneren Funktion. React rechnet sie
  manchmal erst später aus; setzt die Seite dazwischen den Fokus, steht im Feld wieder der alte Wert und das Getippte ist weg. Prüft ESLint (`twerp/ereigniswert`, `tools/eslint-ereignis.mjs`).
- **Regenerat:** So heißt es überall, wo Menschen lesen. Gespeichert bleibt der Schlüsselwert `Rezyklat` (Datenbank, API, Protokoll, Bezeichner im Code).
  Kommt der Schlüsselwert auf den Bildschirm oder in einen Text, dann über `einordnungText` (`web/src/lib/einordnung.ts`) bzw. `Fachbegriffe.Anzeige`
  (Kern). Die Suche findet mit jedem der beiden Wörter beide. `node tools/regenerat.mjs` ersetzt sichtbaren Text in Code und Doku, auch mehrfach und nach
  einem Zusammenführen; `--pruefen` ändert nichts. `npm test` meldet jede neue Stelle. Einen neuen Schlüsselwert im Code trägt man dort in `SCHLUESSEL` ein.

### Bausteine der Oberfläche

Browser-eigene Bedienelemente (`select`, `datalist`, `confirm`, `prompt`, `alert`) sind nicht erlaubt; der Test
`tools/browser-elemente.test.mjs` schlägt an (Ausnahmen dort mit Begründung eintragen, zurzeit keine). Stattdessen:

- **Auswahlliste** (`components/Auswahlliste.tsx`): `value`, `onChange` (wie bei input: `e.target.value`), `eintraege`
  `[{ wert, text }]`, `leer` („Alle Formen“ = leerer Wert). Drei Arten: ohne Zusatz ein Knopf für kurze feste Listen; `filter` mit
  Eingabefeld, sobald man in der Liste suchen will; `freitext`, wenn das Getippte selbst der Wert ist (Arbeitsplatz, Werkstoff, Artikel).
  Darf der Text auch neu sein (Kundenname), dazu `nurVorschlag`: Tab und Enter lassen ihn stehen, gewählt wird mit ↓ oder Klick.
  Mehrspaltig mit `spalten` und `zellen` je Eintrag (höchstens fünf), unsichtbare Suchbegriffe in `suche`, Überschriften mit `gruppe`.
  **Großer Bestand** (Artikel, Charge): `freitext` mit `lade` statt `eintraege`; der Server sucht bei jedem Öffnen und Tippen, gezeigt werden die ersten
  20 mit der Zahl aller Treffer. Fertige Suchen und `useArtikelZu(nummer)` für Angaben zum gewählten Artikel in `lib/auswahlsuche.ts`.
  Im `Field` ohne Rahmen, in Tabellen `zelle`. Sperren über `disabled` oder das `fieldset` der Seite. Sensible Spalten (Satz €/h) nur aufnehmen,
  wenn der Server das Feld mitschickt.

  ```tsx
  <Auswahlliste id="cf-arbeitsplatz" filter leer="Keiner" keineTreffer="Kein Arbeitsplatz gefunden."
    value={form.arbeitsplatz} onChange={setze('arbeitsplatz')}
    spalten={[{ kopf: 'Nr.', mono: true }, { kopf: 'Bezeichnung' }]}
    eintraege={plaetze.map((p) => ({ wert: p.nummer, text: `${p.nummer} · ${p.bezeichnung}`, zellen: [p.nummer, p.bezeichnung] }))} />
  ```
  **Text, der zu keinem Eintrag gehört,** bleibt mit Meldung stehen und hält die Hauptaktion der Seite oder des Dialogs an (`lib/offeneEingabe.ts`): Strg+S, Strg+Enter, Absenden, hervorgehobener
  Knopf, Knopf mit „sichern“ im Text. Gibt ein anderer Knopf die Eingaben weiter („Ins Angebot“, „Freigeben“), bekommt er `data-hauptaktion`. Filter, die sofort wirken, bekommen `wirktSofort`.
- **Druckansicht** (Preisliste, Verschnittplan): `tw-vk-druckseite` und `tw-vk-blatt` verwenden und in `e2e/druck.spec.ts` mit langem Inhalt aufnehmen; `e2e/pdftext.ts` liest den Text der gedruckten Seiten.
- **Menüknopf** (`components/Menueknopf.tsx`) für Befehle mit Auswahl („Element hinzufügen“); `steuerung` öffnet ihn per Taste.
  Beide nutzen `Klappe` (popover in der obersten Ebene): nichts wird an Karten- oder Dialogrändern abgeschnitten.
- **Rückfrage** (`lib/rueckfrage.ts`): `if (!(await bestaetige({ titel, text, aktion: 'Löschen' }))) return`; Pflichttext mit
  `await frageText({ titel, aktion, feld: 'Sperrgrund' })` (null = abgebrochen). Löschen fragt immer. Wer den Dialog aus
  einem Esc heraus öffnet, ruft vorher `e.preventDefault()`, sonst schließt dasselbe Esc ihn wieder.
- **Erfolg nach dem Löschen**: `meldeNachWechsel('Artikel … gelöscht.')` vor `onOpen(liste)` (`lib/seitenmeldung.ts`); steht über der Liste.
- **Pfadanzeige** (`components/Pfadanzeige.tsx`, einmal in `App.tsx`): Bereich und Titel kommen aus `Transaktionscodes` im Modulmanifest
  (`transaktionen` in `GET /api/system/ich`). Eine neue Seite braucht nur Manifest, `TCODES`, `tcodeFuer` und einen Hilfetext in `lib/hilfe.ts` (ein Test meldet Fehlendes); trägt ihre Adresse eine
  technische Id, meldet sie den Namen mit `useObjektname(name)`. Den Transaktionscode im Untertitel einer Liste nicht wiederholen.
- **Listen** (`components/Liste.tsx`): `Suchfeld` (Enter öffnet den einzigen Treffer), `Trefferzahl` direkt hinter den Filtern,
  `KeineTreffer` mit „Filter zurücksetzen“. Große Bestände seitenweise vom Server: `Sortierkopf`, `Seitenwahl`, `useListenzustand`, `useListe`
  ([So baut man eine Liste](#so-baut-man-eine-liste)).
- **Fokus** (`lib/fokus.ts`): Der Startfokus kommt von selbst (Suchfeld, sonst erstes freies Feld; nicht auf Touch, nicht in der Anzeige). Nach einer
  abgelehnten Eingabe `mitFehlerfokus(() => setFeldfehler(fehler))` statt `setFeldfehler(fehler)`.
- **Nur Anzeige**: `<fieldset className={nurLesen ? 'tw-fieldset-plain tw-nur-lesen' : 'tw-fieldset-plain'} disabled={nurLesen || laedt}>`.
- **Fehlermeldungen** immer mit `fehlertext(e)` (`lib/api.ts`), nie `e.message`: nur `ApiError` trägt Klartext, alles andere wird zur allgemeinen Meldung (Einzelheit in der
  Konsole). Antwortet ein Endpunkt ohne Inhalt, ist das Ergebnis `undefined`, gleich mit welchem Status. Nachgestellte Antworten in Tests richten sich nach dem echten Host;
  für das Update steht der Vertrag in `tests/updateantworten.json` und wird gegen den Host geprüft.
- **Zeitpunkte** vom Server (UTC) als Tag mit `formatTag(iso)`, nie `iso.slice(0, 10)`.
- **Eingabetabelle mit Tasten** (`lib/tabellentasten.ts`): Zeilen mit `data-zeile`, Felder mit `data-spalte`; `zeilenrichtung(e)` und `feldInZeile` führen Enter
  und Pfeile, `fokussiere` markiert den Wert. Zahlenspalten: `th` mit `tw-end tw-th-eingabe`, Feld über die volle Spaltenbreite, dann stehen Kopf und Zahl übereinander.
  Zahlen liest nur `parseNumber` (Punkt nur in echten Tausendergruppen), die Meldung am Feld macht `zahlmeldung`; beim Verlassen gruppiert `lib/zahlenfeld.ts` jedes Feld mit `inputMode="decimal"`, ganze Zahlen mit `data-gruppiert`.
  Breite Tabellen in `<div className="tw-tabelle-region">`: reicht der Platz nicht, scrollt nur die Tabelle.
- **Aufklappen** im Formular mit `Anzeigeknopf` (`components/Anzeigeknopf.tsx`, geht auch im gesperrten `fieldset`) oder `details`. Abweichende Werte bleiben zugeklappt als
  Text sichtbar, ein Fehler im zugeklappten Teil klappt auf (sonst findet `mitFehlerfokus` das Feld nicht).
- **Änderungsprotokoll**: Neue protokollierte Felder in `FELDER` (`lib/protokoll.ts`) mit Bezeichnung und Einheit eintragen; Namen, die nur die Seite kennt (Schemazeilen, Ids),
  über `<Aenderungen namen={…}>`. Leere Felder neuer oder entfernter Kindzeilen schreibt der Kern nicht mit.
- **Schritte** (geführte Anlage): `Schrittleiste` mit `aria-current="step"`, erledigte Schritte anklickbar; beim Wechsel Fokus ins erste Feld, „Schritt 2 von 4“ als `role="status"`, Strg+Enter = weiter.
- **Nach dem Sichern** behalten Tabellenzeilen ihren `key` (`behalteSchluessel`), sonst geht der Fokus bei Strg+S verloren.
- **Startseite** (`lib/funktionen.ts`, [Welle 18](welle18-startseite.md)): Jede Seite mit T-Code, die ohne Nummer aufgeht, steht im Funktionskatalog: Gruppe, Kürzel, Titel, ein Satz,
  dazu `einrichten` für Stammdaten und Einstellungen, `anlegen` für das „+“ und `zaehler`. Der Test meldet Fehlendes; das Recht gehört auch in `testdaten/funktionsrechte.ts`. Nichts aus Platzgründen weglassen (B13).
- **Befehlsfeld** (`components/Befehlsfeld.tsx`): Vorschläge aus dem Funktionskatalog mit der Suchregel aus `lib/suche.ts`. Was Enter tut, steht in `lib/befehl.ts`; App führt es aus, die Fußzeile sagt es vorher. Nie einen Vorschlag vorwählen: Enter ohne Pfeiltaste geht immer an Kürzel und Nummernsuche, sonst bliebe ein Scan hängen.
- **Zuletzt bearbeitet** (`lib/zuletzt.ts`): neue Objektart in `ARTEN` und `namen` eintragen. Sechs Einträge; in einer schmalen Karte blendet `app.css` die letzten drei aus. Im Browser liegen nur Art und Nummer; gefragt wird der
  Listenendpunkt mit `?nummern=…&nummern=…`, nie die ganze Liste.

### So baut man eine Liste

**Kleiner Stamm** (Arbeitsplätze, Werkstoffe, Betriebsmittel, Benutzer, Schemata …: wächst mit dem Betrieb, nicht mit den Aufträgen): der Endpunkt
liefert alles, die Seite filtert mit `sucher`. Blättern brächte dort nur Klicks. Der Endpunkt steht mit Begründung in `ListenendpunktTests`.
**Alles, was mit Aufträgen, Artikeln oder Belegen wächst,** antwortet seitenweise. Ein neuer GET-Endpunkt, der weder das eine noch das andere ist,
lässt den Architekturtest scheitern.

Vertrag (`TwErp.Kernel/Listen`), für alle Listen gleich:

| Anfrage | Bedeutung |
|---|---|
| `seite`, `groesse` | ab 1; Vorgabe 100, höchstens 200 Zeilen |
| `suche` | Wörter wie in „Suche in Listen“, höchstens 200 Zeichen |
| `sortierung` | JSON-Name eines Zeilenfelds, absteigend mit `-` davor (`-geaendertAm`) |
| `nummern` | wiederholbar: genau diese Objekte, ohne den Statusfilter der Liste |

Antwort `{ zeilen, treffer, gesamt, seite, groesse }` und die Zähler der Seite; `treffer` zählt über alle Seiten, `gesamt` ohne Suche und Filter. Falsches → 400
am Feld, Sortieren nach einem Feld ohne Feldrecht → 403 (schon die Reihenfolge verriete die Werte).

1. **Endpunkt:** `api.MapGet("/dinge", Liste).Seitenweise<DingZeile>(Sortierung).Berechtigung(…)`, der Handler nimmt `[AsParameters] Listenanfrage anfrage`
   entgegen. `Seitenweise` prüft Grenzen, Sortierfeld und Feldrecht und lässt keine Antwort ohne Seitengrenze hinaus.

   ```csharp
   private static readonly Listensortierung<DingEintrag> Sortierung = new Listensortierung<DingEintrag>("-nummer", d => d.Id)  // Id = eindeutiger Nachrang
       .Mit("nummer", d => d.Nummer)
       .Mit("kunde", d => d.Kunde, d => d.Kunde == null);                                                                      // ohne Wert immer am Ende
   …
   var seite = await treffer.SeiteAsync(alle, anfrage, Sortierung, q => q.Include(d => d.Kinder), ct);  // Laden nur für die Zeilen der Seite
   return Results.Ok(seite.Mit<DingZeile>([.. seite.Zeilen.Select(Zeile)]));
   ```
2. **Suche:** `d.HatSuchspalte(x => x.Suche, "nummer", "bezeichnung", …)` am Modell (berechnete Spalte und `gin`-Index mit `gin_trgm_ops`), Bedingung je Wort
   `Suchfilter.InSpalte<DingEintrag>(wort, x => x.Suche)`; die Eigenschaft `Suche` mit `[NichtProtokolliert]`. Felder aus einer kleinen Nachbartabelle vorher in
   Schlüssel auflösen (`ArtikelEndpunkte.Passt`: Werkstoff), nicht mit verketten. Suchwörter unter drei Zeichen lesen die ganze Spalte (bei 50.000 Zeilen einige zehn ms).
   Nummern mit Trennzeichen (Bestellnummer, Zeichnung) stehen zusätzlich ohne sie in der Spalte; gesucht wird dann mit `Suchfilter.MitNummern`. Ändert eine Migration die berechnete Spalte, muss sie den Index
   selbst neu anlegen: PostgreSQL wirft ihn mit der alten Spalte weg, EF merkt es nicht.
   Mehrzahl und Tippfehler verzeiht `Aehnlichsuche` (derselbe Index, Vorbild `Auftragsliste`): nur wenn die genaue Suche ohne die übrigen Filter nichts findet, nur für Wörter aus mindestens fünf Buchstaben,
   nie für Nummern. Die Antwort trägt dann `aehnlich: true`, die Seite zeigt `AehnlicheTreffer`, und Enter öffnet nichts von selbst.
3. **Kennzahlen** (Preise, Summen) stehen als Spalten in der Tabelle, nicht als Nachladen je Zeile. Ist ein Schnappschuss (jsonb) die Quelle, sind sie
   `GENERATED ALWAYS AS (…) STORED`: die Migration füllt den Bestand, und sie können nicht abweichen (Kalkulationsliste).
4. **Oberfläche:** `useListenzustand({ suche: '', status: '' }, '-nummer')` hält Suche, Filter, Sortierung und Seite in der Adresse (`#/dinge?suche=rund&seite=2`,
   überlebt „Zurück“ und Neuladen, kein eigener Verlaufsschritt je Tastendruck); `useListe<Listenseite<Ding>>(dingeUrl({ ...filter, sortierung, seite }), blaettere)` lädt.
   Dazu `Suchfeld` mit `aktuell`, `Trefferzahl`, `Sortierkopf`, `KeineTreffer`, `Seitenwahl` (Alt+Bild ab/auf). Vorbild: `KalkulationenPage.tsx`.
5. **Tests:** Grenzen, Sortierfelder und Feldrechte prüft `ListenDatenbankTests` für jeden Endpunkt von selbst; eigene Tests braucht nur, was die Liste besonders macht.

`pg_trgm` legt die Kern-Migration `Trigramme` an. Die Erweiterung ist *trusted*: der Eigentümer der Datenbank (Rolle `twerp` bzw. die der Installation) braucht
keinen Superuser. Unter Linux liegt sie im Paket `postgresql-18` bzw. `postgresql18-contrib`.

| Schlüssel | Standard | Wirkung |
|---|---|---|
| `Anmeldung:AnmeldungenJeMinute` | `10` | Anmeldeversuche je IP und Minute (`0` = aus, E2E) |
| `Anmeldung:StempelPruefungSekunden` | `300` | so oft prüft die Sitzung den Sicherheitsstempel in der Datenbank; Deaktivieren und Passwortwechsel wirken unabhängig davon sofort |
| `Anmeldung:HashIterationen` | Identity-Standard | PBKDF2-Iterationen (Tests: 1000) |
| `Anmeldung:OhneDatenbank` | `Gast` in Development | ohne Datenbank: `Gast` oder `Gesperrt` |
| `Anmeldung:Einrichtungsdatei` | `einrichtung.txt` neben der exe | Ablage des Einrichtungscodes |

**Tests:** `tests/TwErp.Testhilfen` liefert das Schema „Test“: `factory.Als(Systemrollen.Kalkulator)` setzt
`X-Test-Rolle` (bzw. `MitBerechtigungen(...)` → `X-Test-Berechtigungen`) und `X-Mandant`; ohne diese Köpfe
reicht es an das Cookie-Schema weiter. Echte Anmeldungen nur in `BenutzerDatenbankTests`. E2E: `e2e/global-setup.ts`
meldet je Rolle einmal an (`test-results/.auth/<rolle>.json`), Standard ist `admin`, andere Rollen per
`test.use({ rolle: 'vertrieb' })`; `request` sendet Sitzung und CSRF-Kopf.

### Migrationen

Je DbContext ein eigenes Projekt und Verzeichnis. Neue Migration nach Modelländerung:

```powershell
dotnet tool restore
# Kern (Schema kern)
dotnet ef migrations add <Name> --project src/Kernel/TwErp.Kernel.Data --startup-project src/Kernel/TwErp.Kernel.Data --context KernDbContext --output-dir Kern/Migrations
# Kalkulation (Schema kalkulation)
dotnet ef migrations add <Name> --project src/Modules/Kalkulation/TwErp.Kalkulation --startup-project src/Modules/Kalkulation/TwErp.Kalkulation --context KalkulationDbContext --output-dir Persistenz/Migrations
# Benutzer (Schema benutzer)
dotnet ef migrations add <Name> --project src/Kernel/TwErp.Kernel.Data --startup-project src/Kernel/TwErp.Kernel.Data --context BenutzerDbContext --output-dir Benutzer/Migrations
# Ressourcen (Schema ressourcen)
dotnet ef migrations add <Name> --project src/Modules/Ressourcen/TwErp.Ressourcen --startup-project src/Modules/Ressourcen/TwErp.Ressourcen --context RessourcenDbContext --output-dir Persistenz/Migrations
# Vorgang (Schema vorgang)
dotnet ef migrations add <Name> --project src/Modules/Vorgang/TwErp.Vorgang --startup-project src/Modules/Vorgang/TwErp.Vorgang --context VorgangDbContext --output-dir Persistenz/Migrations
# Material (Schema material)
dotnet ef migrations add <Name> --project src/Modules/Material/TwErp.Material --startup-project src/Modules/Material/TwErp.Material --context MaterialDbContext --output-dir Persistenz/Migrations
# Dokumente (Schema dms)
dotnet ef migrations add <Name> --project src/Modules/Dms/TwErp.Dms --startup-project src/Modules/Dms/TwErp.Dms --context DmsDbContext --output-dir Persistenz/Migrations
# Partner (Schema partner)
dotnet ef migrations add <Name> --project src/Modules/Partner/TwErp.Partner --startup-project src/Modules/Partner/TwErp.Partner --context PartnerDbContext --output-dir Persistenz/Migrations
# Belegdruck (Schema druck)
dotnet ef migrations add <Name> --project src/Modules/Druck/TwErp.Druck --startup-project src/Modules/Druck/TwErp.Druck --context DruckDbContext --output-dir Persistenz/Migrations
# Preise (Schema preise)
dotnet ef migrations add <Name> --project src/Modules/Preise/TwErp.Preise --startup-project src/Modules/Preise/TwErp.Preise --context PreiseDbContext --output-dir Persistenz/Migrations
# Angebot (Schema angebot)
dotnet ef migrations add <Name> --project src/Modules/Angebot/TwErp.Angebot --startup-project src/Modules/Angebot/TwErp.Angebot --context AngebotDbContext --output-dir Persistenz/Migrations
# Auftrag (Schema auftrag)
dotnet ef migrations add <Name> --project src/Modules/Auftrag/TwErp.Auftrag --startup-project src/Modules/Auftrag/TwErp.Auftrag --context AuftragDbContext --output-dir Persistenz/Migrations
# Fertigung (Schema fertigung)
dotnet ef migrations add <Name> --project src/Modules/Fertigung/TwErp.Fertigung --startup-project src/Modules/Fertigung/TwErp.Fertigung --context FertigungDbContext --output-dir Persistenz/Migrations
# Prüfmittel (Schema pruefmittel)
dotnet ef migrations add <Name> --project src/Modules/Pruefmittel/TwErp.Pruefmittel --startup-project src/Modules/Pruefmittel/TwErp.Pruefmittel --context PruefmittelDbContext --output-dir Persistenz/Migrations
dotnet ef migrations add <Name> --project src/Modules/Werkzeuge/TwErp.Werkzeuge --startup-project src/Modules/Werkzeuge/TwErp.Werkzeuge --context WerkzeugeDbContext --output-dir Persistenz/Migrations
# Qualität (Schema qualitaet)
dotnet ef migrations add <Name> --project src/Modules/Qualitaet/TwErp.Qualitaet --startup-project src/Modules/Qualitaet/TwErp.Qualitaet --context QualitaetDbContext --output-dir Persistenz/Migrations
```

`migrations add` braucht keine Datenbank. Der Architekturtest `Migrationen_passen_zum_Modell`
schlägt fehl, wenn eine Modelländerung ohne Migration eingecheckt wird. Migrationsdateien gelten
als generierter Code (`.editorconfig`, `[**/Migrations/*.cs]`).

**Modul umbenennen** (Beispiel Backlog 2d: `fertigungsplanung` → `ressourcen`): Kennung, Schema, Rechtepräfix und
Route ändern sich gemeinsam; die alte Kennung kommt ins Manifest (`FruehereKennungen`) und darf nie wieder vergeben
werden. In den bestehenden Migrationen wird nur der Schemaname ersetzt (Ids bleiben). Beim Migrieren benennt
`Schemaumzug` das alte Schema vor den Migrationen um (`ALTER SCHEMA … RENAME`; Tabellen, Daten, Änderungsprotokoll
und `__ef_migrations_history` ziehen mit, EF findet die angewendeten Migrationen im neuen Schema wieder);
`AusstehendeMigrationenAsync` meldet bis dahin „Schema … umbenennen“. Gibt es altes und neues Schema zugleich, bricht
der Start mit Meldung ab (keine Daten überschreiben). Beim Start schreibt `BenutzerStart.RollenAbgleichenAsync` die
Rechte aller Rollen mit altem Präfix um (`ModuleCatalog.Umgeschrieben`); eine Migration des Moduls schreibt
Feldrechtsschlüssel im eigenen Änderungsprotokoll um (`Umbenennung`). Einträge in `benutzer.aenderung` (frühere
Rollenänderungen) bleiben wörtlich. Test: `RessourcenUmzugDatenbankTests` baut den Stand v2026.12.1 auf und migriert.

### Migration-Bundles (Auslieferung)

Für Installation und Update werden die Migrationen als eigenständige Programme ausgeliefert
(ein Bundle je Schema, Reihenfolge kern → benutzer → Module):

```powershell
dotnet ef migrations bundle --project src/Kernel/TwErp.Kernel.Data --startup-project src/Kernel/TwErp.Kernel.Data --context KernDbContext -o artifacts/migrationen/kern.exe --force
dotnet ef migrations bundle --project src/Kernel/TwErp.Kernel.Data --startup-project src/Kernel/TwErp.Kernel.Data --context BenutzerDbContext -o artifacts/migrationen/benutzer.exe --force
dotnet ef migrations bundle --project src/Modules/Material/TwErp.Material --startup-project src/Modules/Material/TwErp.Material --context MaterialDbContext -o artifacts/migrationen/material.exe --force
dotnet ef migrations bundle --project src/Modules/Kalkulation/TwErp.Kalkulation --startup-project src/Modules/Kalkulation/TwErp.Kalkulation --context KalkulationDbContext -o artifacts/migrationen/kalkulation.exe --force
# für einen Zielrechner ohne .NET zusätzlich: --self-contained -r win-x64
```

Ausführen: die Bundles lesen die Verbindung aus `ConnectionStrings__TwErp` (nicht `--connection`
verwenden, sonst steht das Passwort im Befehlsverlauf):

```powershell
$env:ConnectionStrings__TwErp = '<aus dem Tresor bzw. per Read-Host wie oben>'
.\artifacts\migrationen\kern.exe; .\artifacts\migrationen\benutzer.exe; .\artifacts\migrationen\material.exe; .\artifacts\migrationen\kalkulation.exe
Remove-Item Env:ConnectionStrings__TwErp
```

In Produktion `Datenbank:MigrationBeimStart` aus lassen und die Bundles vor dem Start des Hosts ausführen.

### Demomandant zurücksetzen

`POST /api/system/demo/zuruecksetzen` (aktiver Mandant der Sitzung, Berechtigung `system.demo.zuruecksetzen`)
löscht alle Daten des Mandanten in allen Modulen und legt die Demodaten neu an (auch die Demobenutzer). Für Mandanten ohne Demokennzeichen → 403.

```powershell
Invoke-RestMethod -Method Post http://localhost:5080/api/system/demo/zuruecksetzen
```

Mehrere Rücksetzungen laufen nacheinander, jede antwortet mit 200. Eine begonnene läuft zu Ende, auch wenn der Aufrufer aufgibt. Das Protokoll des Hosts nennt die Dauer je Modul
(„Demomandant 900 zurückgesetzt in … ms“).

### Testdaten ergänzen (Zusatzpakete)

`GET /api/system/demo/zusatz` nennt die Pakete, `POST /api/system/demo/zusatz/{kennung}` legt eines an und antwortet mit `angelegt`, `vorhanden` und
`hinweise` (dieselbe Berechtigung wie das Zurücksetzen). Oberfläche: Mandanten (SCC4), Karte „Testdaten ergänzen“. Nur für Mandanten mit
Demokennzeichen und nie bei `Umgebung:Kennung = prod` (leere Liste bzw. 403). Pakete laufen weder beim Start noch beim Zurücksetzen mit.

Ein Modul liefert ein Paket über `IDemozusatz` (Kernel). Es ergänzt nur, ist mehrfach aufrufbar und zählt Vorhandenes. Bisher: `saege-hobel` (Ressourcen) und `lagerplatten`
(Material, `Demo/Lagerplatten.cs`): 377 gehobelte Platten samt Sonderwerkstoffen. Pakete und Rücksetzungen laufen im Host nacheinander; einen Platz im `Verbindungsvorrat`
belegt ein Paket erst, wenn es an der Reihe ist.

### API gespeicherte Kalkulationen

| Methode | Pfad | Antwort |
|---|---|---|
| GET | `/api/kalkulation?suche=&nummer=&status=&artikel=` | seitenweise, neueste Nummer zuerst, je Kalkulation die neueste Version (`versionsnummer`, `status`, `freigegebeneVersion`, `artikel`, `index`, `kunde`), dazu `inArbeit` und `freigegeben` als Zähler; Kennzahlen als berechnete Spalten aus dem Schnappschuss, Sortieren nach `herstellkostenJeStueck` nur mit `kalkulation.details.sehen`: `nummer`, Bezeichnung, Losgröße, `herstellkostenJeStueck`, `verkaufspreisJeStueck` (ungerundet), `preiseinheit`, `preisJePreiseinheit`, `positionswert`, `regelwerk` (1 = Altbestand, Werte aus dem Schnappschuss), `kalkulationsschema` („STANDARD 1“), `geaendertAm` |
| GET | `/api/kalkulation/arbeitsplaetze?stichtag=` | Auswahl für Arbeitsgänge: nicht gesperrte Arbeitsplätze `{ nummer, bezeichnung, gruppe, maschinenstundensatzEuro, lohnstundensatzEuro, energieGetrennt, energieBetriebEuro, energieBereitschaftEuro, gesperrt }` (Sätze und Energie am Stichtag, Vorgabe heute, unter `ressourcen.saetze.sehen`); ohne Modul Ressourcen oder Datenbank leer (200) |
| GET | `/api/kalkulation/vorgaben` | Vorgabe der Verrechnung je Einmalkostenart (Werkzeug/Vorrichtung separat, Programmierung/Erstmuster/Sonstiges umlegen), Vorgabeschema `schema { kennung, version }` |
| GET | `/api/kalkulation/{id}` | Auftrag + Ergebnis (Regelwerk 2: Schema mit `exakt`/`jePreiseinheit`, Arbeitsgänge mit Rüst-/Lauf-/Fremdkosten, `preisJePreiseinheit`, `positionswert`, `einmalkostenSeparat`, `hinweise`), `nummer`, `version`, `regelwerk`, `schnappschuss` (Regelwerk 1: Stand von damals; Regelwerk 2: beim Sichern eingefroren mit `schemaBezug`, `ergebnis`, `benutzer`, `zeitpunkt`), `abgleich` je Arbeitsgang (`stammMaschinensatzEuro`, `stammLohnsatzEuro`, Energie, `satzUngeteilt`, `gesperrt`, `bekannt`, `abweichung`) |
| GET | `/api/kalkulation/{id}/staffel?losgroessen=` | Staffel je Menge: `preiseinheit`, `preisJePreiseinheit`, `positionswert`; mit `details.sehen` auch `verkaufspreisExakt` und jede Menge, sonst höchstens zehn vom Zehntel der kleinsten bis zum Zehnfachen der größten gesicherten (400) |
| POST | `/api/kalkulation` | Body `Kalkulationsauftrag` (Arbeitsgänge mit `maschinensatzEuro`, `lohnsatzEuro`, `bedienanteil`, Energie, `fremd`; `einmalkosten`, `preiseinheit`, `fertiggewichtKg`, `oberflaecheM2`, `einstellteile`, `ausschussProzent`, `schema { kennung, version }` (fehlt = Vorgabeschema; nur aktive Versionen), `saetze [{ zeile, wert }]` nur Übersteuerungen) → 201 mit fortlaufender `nummer` je Mandant; nicht rechenbar, unbekannter oder gesperrter Arbeitsplatz, Schema nicht aktiv, Satz nicht übersteuerbar → 400; `saetze` ohne `kalkulation.zuschlaege.aendern` → 403 |
| PUT | `/api/kalkulation/{id}` | Body `{ version, auftrag }` → 200, rechnet mit Regelwerk 2 und dem Schema (bisherige, auch abgelöste Version oder eine aktive) und schreibt den Schnappschuss neu; veraltete Version → 409; andere `saetze` oder anderes Schema ohne `kalkulation.zuschlaege.aendern` → 403, nichts gesichert |
| GET | `/api/kalkulation/schemata/auswahl?kennung=&version=` | Schemata zur Wahl (aktive, dazu die genannte Version) mit Zeilen; ohne Datenbank STANDARD 1 (`kalkulation.kalkulation.sehen`) |
| GET | `/api/kalkulation/schemata[/{id}]` | KS02/KS03: Liste bzw. Version mit `zeilen`, `fehler` (Prüfung), `verwendungen`, `versionen`; Sätze unter `kalkulation.details.sehen` (`kalkulation.schema.sehen`) |
| POST | `/api/kalkulation/schemata/probe` | `{ kennung, bezeichnung, zeilen, kalkulationId? }` → `{ fehler, kalkulation, ergebnis, vergleichSchema, vergleichPreisJePreiseinheit }` mit dem Beispielteil oder der Kalkulation; braucht zusätzlich `details.sehen` |
| POST/PUT/DELETE | `/api/kalkulation/schemata[/{id}]` | KS01: Entwurf anlegen (Version 1, nur formale Prüfung), Entwurf ändern bzw. löschen; kein Entwurf → 409 (`kalkulation.schema.aendern`) |
| POST | `/api/kalkulation/schemata/{id}/stilllegen` | `{ version }`: aktives Schema ohne Nachfolger ablösen (Fehlanlage aus der Auswahl nehmen); Vorgabe, verwendet oder nicht aktiv → 409 mit Grund (`kalkulation.schema.aendern`) |
| POST | `/api/kalkulation/schemata/{id}/aktivieren` \| `/neue-version` \| `/vorgabe` | `{ version, gueltigAb? }`: aktivieren prüft fachlich (400 mit Feld wie `zeilen[3].basis`) und löst die aktive Version ab; neue Version kopiert in einen Entwurf (einer je Kennung); Vorgabe nur aktive |
| GET | `/api/kalkulation/schemata/{id}/aenderungen` | Protokoll der Schemaversion |
| DELETE | `/api/kalkulation/{id}?version=n` | 204; `version` optional, veraltet → 409 |
| GET | `/api/kalkulation/detail/technologien` | Katalog der Technologien; mit `baustein: true` die ganze Beschreibung (`kopffelder`, `zeitvorgaben`, `gliederung`, `elementtypen` mit Eingabeschema, `tabellen`), aus der die Oberfläche den Dialog zeichnet; ohne Datenbank |
| GET | `/api/kalkulation/detail/stamm` | Stammlisten der Schnittwerttabelle: Werkstoffgruppen (ISO P–H, Kunststoff KW/KT), Schneidstoffe, Bearbeitungen; `elementtypen` (auch `/detail/elementtypen`) nur noch eine Version lang als Sicht auf Drehen |
| POST | `/api/kalkulation/detail/berechnen` | Body `{ arbeitsplatz?, detail: { technologie, regelwerk, kopf: { werte, auswahl, verteilzeitProzent … }, aufspannungen: [{ bezeichnung, werkstueckwechselS, ruestzeitMin, elemente: [{ typ, bezeichnung, werkzeug, werte }] }] } }` → `Detailergebnis` (te, tr, th, tn, `maschinenzeitMin`, `personenzeitMin`, `bedienanteil`, je Element Rechenweg und Meldungen). Altformat (ohne `technologie`, Drehfelder direkt im `kopf`) gilt als Drehen; Technologie ohne Baustein → 400 mit Klartext. Maschinendaten des Arbeitsplatzes und Schnittwerte des Mandanten nur mit Datenbank, sonst Richtwerte ohne Grenzen; formal ungültig → 400 |
| GET/PUT | `/api/kalkulation/{id}/arbeitsgaenge/{nr}/detail` | Detail lesen (neu gerechnet, `abweichung`, wenn übernommene tr/te davon abweichen) bzw. speichern `{ version, detail, uebernehmen }`: übernehmen setzt tr/te und `zeitenUebersteuert = false` (Bedienanteil nur, wenn die Technologie Personenzeit trennt), nicht rechenbar → 400; veraltet → 409 |
| GET | `/api/kalkulation/schnittwerte?werkstoffgruppe=&schneidstoff=` | Schnittwerttabelle des Mandanten mit `herkunft` je Zeile (Richtwert/Firma) |
| PUT | `/api/kalkulation/schnittwerte/{id}` | `{ vcMMin, fMmU, apMm, fzMm, zaehne, aeProzent, hinweis, version }` → Herkunft „Firma“; 400/409 |
| POST | `/api/kalkulation/schnittwerte/richtwerte` | fehlende Richtwert-Zeilen ergänzen (Schnittwerte und Tabellen der Technologien) `{ angelegt, vorhanden }`; eigene Werte bleiben |
| GET | `/api/kalkulation/richtwerte?technologie=&tabelle=` | Zeilen der Richtwerttabellen `{ schluessel[], werte, herkunft, hinweis, version }`; Spalten und Grenzen stehen in `/detail/technologien` |
| PUT | `/api/kalkulation/richtwerte/{id}` | `{ werte, hinweis, version }` mit allen Spalten → Herkunft „Firma“; Fehler je Spalte 400, veraltet 409 |
| GET/POST/DELETE | `/api/kalkulation/detail/vorlagen[/{id}]` | Bausteinbibliothek `{ name, elemente }`; doppelter Name 400 |

**Versionen, Teil, Material** (Paket 3). `{id}` ist immer eine Version; `version` ist die Zeilenversion für Konflikte, `versionsnummer` die Zahl in „12/2“.

| Methode | Pfad | Antwort |
|---|---|---|
| GET | `/api/kalkulation/{id}/freigabevorschau` | was „Freigeben“ einschließt: die Kalkulation und ihre noch offenen Teile von unten nach oben, je Zeile mit Hindernissen und Warnungen (`kalkulation.kalkulation.freigeben`) |
| POST | `/api/kalkulation/{id}/freigeben` | `{ version, teile?, grund? }` → Version freigegeben, die bisher freigegebene abgelöst, Ereignis `kalkulation.kalkulation.freigegeben`; weicht der Werkstoff von Position oder Artikel ab, ist `grund` Pflicht (400) und steht in den Änderungen; Hindernisse (Artikel, Index, Altbestand) → 400 am Feld. `teile` (Id und Version aus der Vorschau) gibt noch offene Teile einer Baugruppe im selben Zug mit frei; weicht der Stand ab → 409 (`kalkulation.kalkulation.freigeben`) |
| POST | `/api/kalkulation/{id}/verwerfen` | `{ version, grund }`; nur in Arbeit (`kalkulation.kalkulation.freigeben`) |
| POST | `/api/kalkulation/{id}/neue-version` | `{ version, grund }` → 201, Kopie aller Eingaben mit ihrem Stand; schon eine in Arbeit → 409 (`kalkulation.kalkulation.aendern`) |
| GET | `/api/kalkulation/teile?suche=` \| `?nummer=` | Artikel als Teil oder Einsatzmaterial: Indizes, Werkstoff, Zerspanungsgruppe, Dichte, Stückgewicht, Form, Maße, Zahl der Kalkulationen |
| GET | `/api/kalkulation/unterteile?suche=&baugruppe=` | Kalkulationen, die Teil einer Baugruppe sein können (höchstens 50), ohne die Baugruppe selbst und alles, worin sie steckt; `/unterteile/{nummer}/{version}` liefert den Stand `{ menge, status, uebernommenAm, auftrag, teilschema }` zum Einsetzen in `auftrag.unterteile`. Beim Sichern nimmt der Server den gesicherten oder den heutigen Stand, nie den gesendeten; inzwischen geändert → 409 mit `errors.unterteile`, Kreis → 400. Beim Lesen: `unterteilabgleich` (neuer Stand je Teil), `verwendetIn` |
| GET/POST | `/api/kalkulation/kostenbausteine` \| `/berechnen` \| `/vorlagen` | Eingabeschema der Kostenbausteine; `{ typ, werte }` → `{ trMin, teMin, verbrauchJeStueckEuro, kostenweg, meldungen, rechenbar }`; benannte Vorlagen (`kalkulation.vorlagen.sehen`/`.aendern`) |
| GET | `/api/kalkulation/materialauswahl` | Werkstoffe mit Dichte, Zuschnittformen mit Maßfeldern |
| GET | `/api/kalkulation/wiederholteil?artikel=&index=` | letzte freigegebene (sonst gesicherte) Kalkulation: Alter, Staffel damals und heute, `abweichungen` in Klartext, `auftrag` mit heutigen Sätzen und Materialpreisen; ohne Kalkulation 204 |
| POST | `/api/kalkulation/materialpreise` | `{ positionen, eigeneEinheit }` → je Position der heutige Preis mit Herkunft und Stichtag oder die Meldung, warum es keinen gibt; null ohne Modul Preise (`kalkulation.details.sehen`) |
| GET/PUT | `/api/kalkulation/richtpreise[/{werkstoff}]` | KA13, Altwerte; nach der Übernahme in VK16 nur noch lesbar (409, `gesperrt`): `{ preisEuro, stand?, version }`, `preisEuro` null entfernt; ohne `stand` gilt heute (`kalkulation.richtpreis.sehen` / `.aendern`) |
| GET/POST/PUT/DELETE | `/api/kalkulation/fremdleistungen[/{kennung}]`, `/{kennung}/preise`, `/preise/{id}`, `/uebliche` | KA12: Fremdleistungen mit Suchbegriffen und Preisen je Lieferant (`kalkulation.fremdleistung.sehen` / `.aendern`); veralteter Stand → 409 |
| POST | `/api/kalkulation/fremdleistungen/vorschlag` | Art und Bedarf → gültige Preise, der günstigste zuerst, mit Rechenweg und Hinweis, wenn bei anderen Staffelmengen ein anderer günstiger ist |
| GET/POST | `/api/kalkulation/fremdleistungen/oberflaeche` | Oberfläche laut Zeichnung → passende Fremdleistungen; POST merkt, ob der Vorschlag angenommen wurde |
| GET/POST/PUT/DELETE | `/api/kalkulation/arbeitsgangfolgen[/{id}]` | KA14: Folgen ohne Sätze und Preise; Lesen `kalkulation.kalkulation.sehen`, Pflege `kalkulation.arbeitsgangfolge.aendern` |
| POST, GET | `/api/kalkulation/aehnlich`, `/{id}/kopie` | Ähnlichteile mit Punkten und Gründen; Arbeitsgänge und Material eines Teils mit heutigen Sätzen und Preisen; mit `?anfrageposition=` oder `?artikel=` in dessen Werkstoff und Maßen, `pruefen` nennt, was anzusehen ist |
| POST | `/api/kalkulation/oberflaeche` | `{ form: Quader \| Rund, laenge, breite, hoehe, durchmesser, innendurchmesser }` → m² mit Rechenweg |
| GET | `/api/material/artikel/{id}/indizes/verwendung` | offene Vorgänge anderer Module mit ihrem Index (`IIndexverwendung`) |

- **Unveränderlich:** Nur eine Version in Arbeit lässt sich ändern oder löschen, sonst 409. Regeln in `Domain/Versionsregeln.cs`; zwei eindeutige Teilindizes sichern
  „höchstens eine in Arbeit, höchstens eine freigegeben“ auch bei gleichzeitigen Anfragen.
- **Teil** (`teil { artikel, index, kunde, ohneArtikel }`): Artikel und Index sind Pflicht, außer `ohneArtikel` ist gesetzt; so gekennzeichnet lässt sich nichts freigeben.
  Gesperrter Index und archivierter Artikel sind für neue Bezüge gesperrt, bestehende bleiben.
- **Materialposition** (`Domain/Materialposition.cs`): Zuschnitt oder feste Menge je Teil. Fehlende Form, Dicke, Dichte und Preis ergänzt der Server aus Artikel, Werkstoff und
  Materialpreis (`Persistenz/Materialstamm.cs`, Preise nur über `Persistenz/Materialpreise.cs`); fehlt der Preis, scheitert das Rechnen mit dem Grund, nie wird 0 oder ein alter Wert eingesetzt. Das Gewicht rechnet immer `IHalbzeugrechner`. Je Los wird auf ganze Zuschnitte aufgerundet, der Preis gilt für die
  Ausgangsdicke. Das pauschale „Material je Stück“ bleibt und kommt dazu.
- **Zeitbezug** am Arbeitsgang: `JeTeil`, `JeZuschnitt` (Teile je Zuschnitt des ersten Zuschnitts), `JeAufspannung` mit `teileJeAufspannung`.
- **Staffel:** `staffelmengen` neben der Losgröße (Hauptmenge), zusammen höchstens zehn; die Preise stehen im Schnappschuss.

Arbeitsgang mit Arbeitsplatz (`arbeitsplatz`, `satzUebersteuert`): Ein neuer Arbeitsgang (keine bisherige
Zeile am gleichen Arbeitsplatz mit gleicher AG-Nummer oder gleichen Sätzen) bekommt beim Sichern den Stammsatz (Maschine + Lohn),
außer `satzUebersteuert`. Bestehende Arbeitsgänge behalten ihren Satz; ändert sich später der Stamm, meldet
`abgleich[].abweichung` das, die Oberfläche bietet „Stammsatz übernehmen“. Gesperrte Arbeitsplätze sind nur
erlaubt, wenn die bisherige Fassung sie schon verwendet (Warnung), sonst 400. Regeln: `Domain/Arbeitsplatzzuordnung.cs`.

Tabellen `kalkulation.schema` (je Mandant, eindeutig Kennung + `schema_version`, Status, gültig ab, Vorgabe) und
`kalkulation.schemazeile` (Nummer, Zeilenart, Kostenarten, Basis, Satz, Betrag, Bezug, Rolle, Optionen); an der
Kalkulation `schema_kennung`, `schema_version`, `saetze` (jsonb, nur Übersteuerungen). Prüfregeln:
`Domain/Schemapruefung.cs`; Standardschema: `Domain/Kalkulationsschema.cs`. Oberfläche `/nKS01` anlegen,
`/nKS02` ändern (Startseite: „Einrichten“), `/nKS03` anzeigen. „Rüsten/Laufen teilen“ ersetzt im ganzen Schema Rüsten und
Laufen durch Maschine, Lohn und Energie (`teileKostenarten`/`fasseKostenartenZusammen` in `lib/schema.ts`), das Ergebnis bleibt gleich.

Oberfläche: Startseite „Anfrage und Kalkulation“, `/nKA01` Kalkulation anlegen (leer, Sätze des Vorgabeschemas;
`#/kalkulation/beispiel` mit dem Beispielteil, ohne Datenbank rechenbar; `/nKA01 <Artikel>` mit gewähltem Teil), `/nKA02 <Nummer>[/<Version>]` bearbeiten
(`#/kalkulationen/<Nummer>[/<Version>]`), `/nKA03` bzw. `/nKA02` ohne Nummer Liste. Arbeitsplatz je Arbeitsgang über ein
Eingabefeld mit Vorschlagsliste (Nummer tippen oder auswählen); Satz und Bezeichnung werden vorbelegt, ein anderer
Satz gilt als übersteuert. Schema und Staffel (Staffelmengen im Kopf, z. B. „50 200 500“) rechnen live über
`/berechnen` und `/staffel`, gesichert wird erst mit Strg+S.

**Aufbau der Kalkulationsseite:** `pages/KalkulationPage.tsx` lädt, rechnet und sichert; Anzeige und Eingabe liegen in
`components/kalkulation/` (`Kalkulationskopf` mit `Teilzeile` und `Oberflaechenhilfe`, `Materialkarte`, `Arbeitsgaenge`/`Arbeitsgangzeile`, `Versionskarte`, `Wiederholteilkarte`, `Einmalkostenkarte`, `Schemasaetze`, `Ergebnis`, für KS01–KS03
`Schemazeilen`). Diese Bausteine kennen weder Seite noch Server: Daten als Eigenschaften hinein, Änderungen über `aendern(f)` hinaus. So
kann die Anfragemappe sie neben einer Positionsliste verwenden. Der Umbruch richtet sich mit `@container` nach der Breite der Seite
(`.tw-objpage-kalk`) bzw. der Karte, nicht nach dem Fenster: ab 1.600 px Ergebnis neben den Arbeitsgängen, ab 1.200 px darunter in zwei
Spalten, sonst untereinander; ohne Recht auf Kosten ab 1.000 px nebeneinander. Neue Spalten in `Arbeitsgaenge` brauchen eine feste Breite in
`app.css` (`.tw-ag-…`) und den Test `e2e/kalkulationsseite.spec.ts` „kein Überlauf“ bei 1024, 1280, 1500 und 1707 px.

**Tasten in den Arbeitsgängen:** Enter/↓ und ↑ gleiche Spalte der nächsten bzw. vorigen Zeile (`lib/tabellentasten.ts`), Einfg neuer Arbeitsgang
hinter der Zeile mit Fokus auf dem Arbeitsplatz, Strg+↑/↓ Arbeitsgang verschieben (die Nummern bleiben aufsteigend), Strg+Entf Zeile entfernen (mit Rückfrage), F2 Nebenwerte auf und zu, F6 Detail. Entf allein
löscht nur Text.

### Anfragemappe (KA21–KA23)

| Methode | Pfad unter `/api/kalkulation/anfragen` | Bedeutung |
|---|---|---|
| GET | `` , `/{nummer}`, `/{nummer}/staffel`, `/{nummer}/staffel.csv` | Liste (`status`, `nurMeine`, `suche`), Mappe, Staffelübersicht, Export; nur Preise, nie Kosten |
| GET | `/vorgaben?kunde=`, `/zustaendige`, `/{id}/aenderungen`, `/{id}/positionen/{pid}/aenderungen` | Mengen der letzten Anfrage und Gründe; Personen; Protokoll |
| GET | `/gleiche-referenz?kunde=&partner=&referenz=&ausser=` | höchstens drei Anfragen desselben Kunden mit derselben Kundenreferenz, neueste zuerst; Groß-/Kleinschreibung und Leerzeichen zählen nicht |
| POST | `/einlesen` | Text aus Zwischenablage oder CSV → Spalten und `Positionszeile`n; sichert nichts |
| POST | `/text` | `{ text }` oder `{ dokument: { dokument, version }, dateiname }` (Mail, Anschreiben im Eingang) → Kunden, Kopffelder, Positionen, Anhänge und Hinweise, je Wert Stufe, Quelle und Zitat; sichert nichts |
| POST | `/pruefen` | Zeilen → Befund, Fehler je Feld, bekannter Artikel und letzte Kalkulation; sichert nichts |
| POST | `` , `/{id}/positionen` | Anfrage mit Zeilen bzw. weitere Zeilen; ganz oder gar nicht, wiederholbar ohne Dublette; `dateien` (`{ eingang, zeile }`) hängen danach am Index ihres Teils, auch bei übersprungenen Zeilen; was sich nicht ablegen lässt, steht in `nichtAbgelegt` |
| POST | `/{id}/positionen/aktion`, `/{id}/positionen/{pid}/index`, `…/zeichnung`, `/{id}/abschluss` | Übernehmen, Zuweisen, Rückfrage, Antwort, Nicht machbar …; Index bzw. Zeichnung nachreichen; Abschluss mit Grund |
| POST | `/{id}/positionen/entfernen/vorschau` | je Position, ob ihr Vorartikel oder Index mit entfällt oder warum er bleibt; ändert nichts |
| PUT, DELETE | `/{id}`, `/{id}/positionen/{pid}` | Kopf bzw. Angaben der Position (je eigene Zeilenversion); Löschen nur ohne Positionen |
| POST | `/{id}/nachkalkulation`, `/{id}/nachkalkulation/ruecknahme` | Geänderte Angaben nachkalkulieren lassen bzw. zurücknehmen |
| GET, POST | `/{id}/positionen/{pid}/nachkalkulation`, `…/uebernehmen` | Bisher gegen neu; neue Angaben in die nächste Fassung (Regeln in `docs/konzepte/anfragebearbeitung.md` Abschnitt 10) |

`POST /api/kalkulation?anfrageposition=<id>` und `…/neue-version` mit `anfrageposition` verknüpfen Kalkulation und Position in einer Transaktion; bearbeitet jemand anderes die
Position, kommt 409. `GET /api/kalkulation/bekannt?artikel=…` nennt die letzte Kalkulation je Artikel (Preis nur mit Recht).

**Zeichnungen (Paket A5):** `useZeichnungslauf` (`lib/zeichnungslauf.ts`) legt Dateien in den Eingang und liest sie, zwei zugleich, jede mit eigener Zeitgrenze. `lib/zeichnungen.ts` entscheidet
ohne Netz und getestet, was vorbelegt, was nur angeboten wird und welche Dateien zu einem Teil gehören. Das Ergebnis sind Zeilen derselben Tabelle wie bei einer eingefügten Liste; `eigene`
nennt die Felder, die der Benutzer oder seine Liste gefüllt hat, daran ändert das Auslesen nichts. Ein Index wird nie zu „offen“, ohne dass es jemand bestätigt. F7 springt zur nächsten Stelle zum
Prüfen, F4 übernimmt den nächsten angebotenen Wert.

**Karte „Teile“ (Konzept Abschnitt 11):** Eine Tabelle für alles, `components/anfrage/Teiletabelle.tsx`: gesicherte Positionen (`TeilGesichert`), darunter noch nicht gesicherte Zeilen und immer
eine leere (`TeilEntwurf`). Tippen, Einfügen und Auslesen ändern nur Zeilen im Browser; `lib/teile.ts` hält die Regeln dazu ohne Oberfläche.

- Gesichert wird mit Strg+S in dieser Reihenfolge: Kopf, geänderte Zellen einzeln mit ihrer Zeilenversion, neue Zeilen. Eine neue Anfrage geht mit ihren Zeilen in einem Aufruf. Vorher prüft
  `useTeilpruefung` den aktuellen Stand; eine halbe Zeile hält alles an.
- Geänderte Zellen merken sich den Wert, von dem sie ausgingen (`Teilaenderung`). Nach „Neu laden“ steht der Wert des anderen daneben, das Getippte bleibt; im Kopf mischt `mischeKopf`.
- Jede Zeile ist mit `memo` gebaut und bekommt nur stabile Eigenschaften (`useStabil`): Bei 500 Zeilen zeichnet ein Tastendruck eine Zeile neu. Vorschläge bekommen nur getippte Zeilen.
- Was mit dem Artikel geschieht, sagt die Spalte Artikel vorher (`artikelfolge`, Zähler `standText`): neu, vorhanden oder neuer Index. `Zeilenpruefung.BisherigerIndex` nennt den Index, dem er folgt.
- Ein PDF ohne Schriftfeld (`OhneAngaben`) wird keine Zeile, sondern steht unter „Dateien zuordnen“ mit dem Ziel „Allgemein zur Anfrage“; Strg+S legt es dort ab.
- Mails und Briefe gehen durch `useNachrichtenlauf` (`lib/nachrichtenlauf.ts`): in den Eingang, lesen, Anhänge holen, Eingang leeren. `lib/anfragetext.ts` macht daraus Vorschläge für Kopf und Zeilen,
  danach laufen die Anhänge wie abgelegte Dateien. Was Mail und Zeichnung verschieden sagen, führt `mitText` (`lib/zeichnungen.ts`) als Angebote nebeneinander. Die Nachricht selbst wird Unterlage der Anfrage.
- Bis 1400 px steht das Zeichnungsblatt unter der aktiven Zeile. Nach einem Mausklick wandert es erst, wenn der Klick angekommen ist.
- **Entfernen nimmt mit, was die Position angelegt hat:** `Angelegt` (`Stammanteil`) an der Position sagt, ob der ganze Vorartikel oder nur sein Index durch sie entstand; ältere Positionen haben
  nichts, ihr Artikel bleibt. `IVorartikel.VerwerfenAsync` prüft unter der Sperre der Zeichnung: Vorartikel, nicht gesperrt, kein Index freigegeben, keine Charge, kein Zuschnitt, kein Beleg
  (`IArtikelverwendung`, für einen Index `IIndexverwendung.BelegeAsync`). Dokumente ziehen vorher zur Anfrage um. Wer gerade noch einmal angefragt ist, bleibt: Dessen Position wird vielleicht eben gesichert.
- **Teil ohne Zeichnung:** Zeichnung und Index leer, Bezeichnung gefüllt, keine Datei. Der Index heißt dann `ohne` (`Zeichnungsindex.Ohne`), die Zeichnungsnummer ist eine `Ersatzkennung`
  (`OZ-<Anfrage>-<Position>`, belegt: Buchstabe dahinter), vergeben in `Listenuebernahme`. Anders als bei „offen“ entsteht keine Rückfrage, und freigeben geht. Der Übernahmeplan zählt gleiche Teile
  nach Bezeichnung und Werkstoff, damit zweimal Einfügen nichts verdoppelt; die Dublettensuche vergleicht die Ersatzkennung nicht, Belege drucken sie nicht. „Zeichnung nachreichen“
  (`IVorartikel.ZeichnungNachreichenAsync`) ersetzt beides am selben Artikel; das Ereignis `ArtikelindexNachgereicht` trägt dann auch die Nummer.
- **Zeichnungsnummer berichtigen** geht in der Zelle bis zur ersten Kalkulation, mit den Rechten von „Berichtigen“ in MM05 (`ZeichnungsnummerBerichtigenAsync`), und gilt für alle offenen Positionen des Artikels.
- **Mengen:** Eine Zahl in der Zeile heißt „nur diese Menge“, mehrere ersetzen die Mengen für alle, leer heißt „wie alle“. Die Hauptmenge heißt in der Oberfläche „Preis in der Liste bei“.
- `Auswahlliste` mit `zeilentasten`: ↑ ↓ Enter und F4 gehören der Tabelle, solange kein Treffer gewählt ist.

**Oberfläche:** `pages/AnfragePage.tsx` mit Bausteinen in `components/anfrage/`; `pages/AnfragepositionPage.tsx` legt die `Positionsleiste` über die `KalkulationPage` (Eigenschaft
`position`), Strg+Enter kennzeichnet als kalkuliert und öffnet die nächste offene, Alt+↑/↓ blättert, F3 führt zur Anfrage.
Für das Kalkulieren stehen daneben `Positionsliste` und `Zeichnungsansicht` (F9, Wahl je Browser gemerkt).
`[data-startfeld]` nennt das Feld für den Startfokus, wenn alles davor schon ausgefüllt ist.

**Schnellkalkulation (A3) und Fremdleistungen (KA12):**

- Der Rechenkern kennt keine Staffelpreise. `Kalkulationsrechnung` (`Domain/Fremdleistungen/Fremdstaffel.cs`) setzt vorher je Menge den Preis der Stufe ein; wer rechnet, ruft sie und nicht
  `Rechenkern` direkt.
- Stufe „ab Menge“ gilt einschließlich und für die ganze Menge des Loses, mit Einstellteilen und Ausschuss. Pauschal hat genau eine Stufe, die erste beginnt bei 0.
- Der Arbeitsgang hält Art, Preis, Staffel und Preisstand fest (B7). Weicht KA12 später ab, meldet das der `Fremdabgleich`; übernommen wird nur auf Knopfdruck. Wer Preis, Abrechnung,
  Mindestpreis oder Transport von Hand ändert, löst die Verbindung.
- `useFremdhilfe` holt den Preis nach, sobald Losgröße, Gewicht oder Fläche dastehen, und wiederholt einen eigenen Vorschlag, dem diese Angabe fehlte. Eine vollständige oder von
  Hand getroffene Wahl bleibt stehen, nur die Begründung wird neu.
- Geschätzt oder gerechnet wird nicht gespeichert: Gerechnet ist eine Zeit, die unverändert aus der Detailkalkulation kommt (`Zeitherkunft`, `zeitherkunft`).
- Eine Folge (`Arbeitsgangfolge`) trägt Arbeitsplatz und Richtzeiten, nie Sätze oder Preise. F7 ersetzt belegte Zeilen erst nach Rückfrage und lässt sich zurücknehmen.
- Ähnlichkeit (`Domain/Folgen/Aehnlichkeit.cs`): Verfahren 30, Werkstoff 30 (gleiche Zerspanungsgruppe 15), Maße 15, Gewicht 15, gleicher Kunde 10 Punkte; die
  Gründe stehen dabei, unter 30 Punkten ist ein Teil kein Vorschlag.
- `POST /anfragen/{id}/positionen/sammelaenderung/vorschau` rechnet Mengen, Schema und Preisstand vor, ohne zu sichern; `/sammelaenderung` sichert ganz oder gar nicht, mit Version je Position.
- Tasten: F7 Folge, F9 Zeichnung, Strg+Enter nächste eigene, Alt+↑/↓ blättern; in der Mappe ↑/↓ und Umschalt+↑/↓ wählen Positionen, Strg+A alle, Strg+B zuweisen.

### Direktaufruf per Link

Jeder Transaktionscode lässt sich als Link öffnen, z. B. für Lesezeichen oder E-Mails:
`http://localhost:5080/#/t/KA03`, `http://localhost:5080/#/t/KA02/12`, `http://localhost:5080/#/t/CR02/3101`
oder `http://localhost:5080/?t=KA03` (`?t=KA02%2012`). `?t=` wird beim Start in die Hash-Adresse umgeschrieben
(`#/kalkulationen`). Unbekannte Codes führen zur Startseite. Logik: `web/src/lib/router.ts` (`parseHash`, `startRoute`).

### Modulgrenzen und Contracts

Ein Fachmodul referenziert nur den Kern (`TwErp.Kernel`, `TwErp.Kernel.Data`) und **öffentliche Verträge
anderer Module** (`src/Modules/<Modul>/TwErp.<Modul>.Contracts`), nie deren Implementierung. Ein Contracts-Projekt
enthält nur Schnittstellen, records, Enums und Konstantenklassen, referenziert höchstens `TwErp.Kernel` und keine
Persistenz; das eigene Modul implementiert jede Schnittstelle (außer Erweiterungspunkten) und registriert sie in
`RegisterServices`. Der Nutzer löst den Dienst optional auf (`GetService`), damit er ohne das andere Modul lauffähig
bleibt (Lizenzierung). Fremde Daten werden nur über fachliche Schlüssel referenziert (z. B. Arbeitsplatznummer), keine
Fremdschlüssel über Schemas. Geprüft in `tests/TwErp.ArchitectureTests` (`ModulgrenzenTests`, `PlattformTests`);
neue Module und Verträge findet der Test selbst (`Modullandschaft`), es gibt keine Handliste mehr.

**Manifest** (`<Modul>Module.Manifest`): positional Kennung, Name, Version, `DependsOn` (Pflicht), Berechtigungen,
Rollen; dazu `Schicht` (Kern/Plattform/Stammdaten/Vorgaben/Abwicklung/Technologie/Sichten), `Nutzt` (optional genutzte
Module, deren Vertrag referenziert wird), `Veroeffentlicht`/`Abonniert` (Ereignistypen), `Vorgangstypen`,
`Nummernkreise`, `Transaktionscodes` (Code, Bezeichnung, Berechtigung). `DependsOn ∪ Nutzt` muss genau den
referenzierten Verträgen entsprechen; Verweise nur nach unten (`Schichtregel`, innerhalb nur Stammdaten und
Abwicklung), keine Zyklen. T-Codes stehen zusätzlich in `web/src/lib/router.ts` (Seite und Recht müssen passen).

**Erweiterungspunkt** (`[Erweiterungspunkt]` an einer Schnittstelle im Kern oder im Vertrag eines unteren Moduls):
höhere Module implementieren und registrieren ihn (`services.AddScoped<IArbeitsplatzverwendung, …>()`), der
Definierende löst alle auf (`IEnumerable<T>`) und kommt ohne sie aus. Beispiele: `IEinheitenverwendung`,
`INummernkreisBestand`, `IDemodaten` (Kern), `IArbeitsplatzverwendung` (Ressourcen), `IBetriebskalender`
(Kern, `mehrfach: false`, implementiert das Modul Ressourcen).

**Neue Technologie der Detailkalkulation:** `IDetailtechnologie` in `Domain/Detail/<Technologie>/` implementieren, Kennung aus
`Technologie.Alle` (Vertrag `ressourcen`), in `Detailtechnologien.Standard` eintragen (oder im eigenen Modul als `IDetailtechnologie`
registrieren). `Berechne` ruft meist nur `Detailrechner.Rahmen`; Formeln stehen in den Elementen. Kopffelder haben nie einen Standardwert, ihre
Namen sind gespeicherte Schlüssel und bleiben stabil; `Regelwerk` steigt nur bei geänderter Formel. Die Oberfläche braucht keinen eigenen
Code (Skizzen in `Elementskizze.tsx` sind freiwillig). Der Vertragstest in `DetailtechnologieTests` läuft über die Bausteine seiner Liste;
dazu je Element ein Referenzwert von Hand und Eigenschaftstests (Q5). Muster für Kopf, Tabelle und mannlose Zeit: `Testpresse` (nur Tests).

**Feldrechte in Verträgen:** sensible Eigenschaften eines Vertrags-records tragen
`[property: Feldrecht(<Modul>Feldrechte.<Recht>)]`; der Feldfilter lässt sie unter jeder Route weg, wenn dem Benutzer
das Recht fehlt (z. B. `ArbeitsplatzInfo.StundensatzEuro` unter `/api/kalkulation/arbeitsplaetze`). Der
Architekturtest verlangt das Attribut für jede Vertragseigenschaft, deren JSON-Name in den `Felder` einer
Feldberechtigung des Besitzers steht.

**Nummernkreise:** Kreis im Manifest anmelden (`new NummernkreisDefinition("<modul>.<objekt>", "Bezeichnung",
"{JJ}-{N:6}")`; Platzhalter `{N}`, `{N:k}` mit k Stellen, `{JJ}`/`{JJJJ}` = Kreis je Jahr), `INummernkreisBestand`
im Modul implementieren (höchste vorhandene Laufnummer → Startwert beim ersten Zug) und `INummernkreise`
verwenden: `NaechsteAsync` (atomar per `UPDATE … RETURNING`, eigene kurze Anweisung, nebenläufigkeitssicher,
lückenarm), `VorschauAsync` (ohne zu verbrauchen), `NachziehenAsync` (manuell vergebene Nummer im Format zieht den
Kreis nach). „Höchste Nummer + 1“ verbietet ein Architekturtest.

**Heute und Jahr:** nur über `Betriebsuhr` im Kern: `Heute(zeit)` mit dem `TimeProvider` des Moduls, `Tag(zeitpunkt)` für einen gespeicherten Zeitpunkt; das Jahr ist `.Year` davon.
Nie `DateTime.Now`, `GetLocalNow`, das Datum aus UTC oder `current_date`: Nachts wäre das je nach Rechner gestern. In der Oberfläche `formatTag` und `isoDate` statt abgeschnittenem ISO-Text.
`KalendertagTests` lehnt neue Stellen ab; Ausnahmen stehen dort mit Grund. Der Betriebsdienst schreibt Protokolle und Sicherungsnamen in der Ortszeit des Rechners.

Optional hat ein Kreis einen **Bereich** (`Von`, `Bis` in der Definition, je Mandant in SNRO änderbar) und eine Warnschwelle
(Vorgabe 90 %). `StandAsync` liefert Bereich, letzten Wert, freie Nummern und Warnung. Ist der Bereich voll, wirft `NaechsteAsync`
`NummernkreisErschoepftException` → 409 mit Klartext; in einen fremden Bereich weicht der Dienst nie aus. Kreise, die dieselbe
Nummer bilden können (dreiteilige Kennung mit gleichem Objekt, z. B. `material.artikel.*`), dürfen sich nicht überschneiden; das
prüfen der Katalog beim Start und SNRO beim Sichern. `Bis` geht nie unter den letzten Wert, `Von` nur am unbenutzten Kreis.

**Rechte nur gezielt:** `Berechtigung` mit `NurGezielt` (heute `material.artikelnummer.vorgeben`) steht in keiner mitgelieferten Rolle,
auch nicht beim Administrator; wer es braucht, bekommt es über eine eigene Rolle.

**Ereignisse (Ausgangsbuch):** Ereignis als versiegelten record im eigenen Vertrag anlegen
(`[Ereignis("material.artikelindex.freigegeben", 1)] … : IEreignis`), im Manifest unter `Veroeffentlicht` nennen
und im Endpunkt `db.Veroeffentlichen(new …)` vor `SaveChangesAsync` aufrufen – Zeile und Fachänderung in einer
Transaktion. Abonnieren: im höheren Modul `Ereignisbehandler<T, TDb>` ableiten (prüft und schreibt das Eingangsbuch
des eigenen Schemas in derselben Transaktion wie die Verarbeitung → idempotent je Ereignis-Id), als
`IEreignisbehandler<T>` registrieren und unter `Abonniert` nennen. Der Zusteller ruft jeden Behandler in einem
eigenen Scope im `Systemkontext` des Mandanten aus der Zeile (`IAktuellerBenutzer.Name` = `system (Ereignis …)`);
Fehler → Wiederholung, nach `MaxVersuche` Totliste. Ereignisse ändern ihre Form nur mit neuer Version.
Hintergrundarbeit ohne Ereignis: `await using var scope = Systemkontext.Beginnen(dienste, mandant, "Zweck")`.
Beispiel: `TwErp.Ressourcen.Contracts.IArbeitsplatzAuskunft` (Nummer, Bezeichnung, Gruppe, Stundensatz
gesamt, gesperrt) – implementiert von `Persistenz/ArbeitsplatzAuskunft.cs`, genutzt von der Kalkulation.

### Aufgaben und Automatiken

**Aufgabe aus einer Benutzeraktion** (z. B. Rückfrage in der Anfragemappe): Vorgangstyp im Manifest anmelden (`Vorgangstypen`: Kennung, Objektart,
Leserecht am Objekt, zuständige Rolle, Frist in Arbeitsstunden, Eskalation), `IObjektbezugAufloeser` für die Objektart anbieten und nach dem Sichern
`IAufgaben` aufrufen (`GetService`, das Modul Vorgang kann fehlen):

```csharp
await aufgaben.AnlegenAsync(new("kalkulation.anfrage.rueckfrage", "1000012", "rueckfrage:3", "Toleranz an Maß 40 klären") { Rolle = Systemrollen.Vertrieb, FristTag = abgabe }, ct);
await aufgaben.ErledigenAsync("kalkulation.anfrage.rueckfrage", "1000012", "rueckfrage:3", "Antwort eingetragen.", ct);
```

Der **Anlass** ist der Schlüssel gegen Doppelte: gleicher Anlass = dieselbe Aufgabe, neuer Fall = neuer Anlass. Hat das System sie erledigt, öffnet derselbe
Anlass sie wieder; hat ein Mensch sie erledigt, bleibt sie es. Der Text ist für jeden sichtbar, der das Objekt lesen darf: keine Preise oder Sätze.
`FristStunden` zählt in Arbeitszeit nach Betriebskalender, `FristTag` ist ein Kalendertag (Termin gegenüber dem Kunden).

**Rückfrage an einem Objekt** (jemand fragt, ein anderer antwortet): Vorgangstyp mit `Rueckfrage = new() { … }` im Manifest anmelden: Optionen, `Datumsfeld`, `ZurKenntnis`, `AmTerminal` und `Stichworte` für das
Gerät. Dazu `IRueckfragenobjekt` anbieten (wann ist das Objekt abgeschlossen, welche Typen passen nicht dazu, welche Zeichnungen hängen daran) und die Karte einsetzen:
`<Rueckfragenkarte objekt={…} />`, in Listen `useFragezeichen(objekt, nummern)` mit `<Fragezeichen … />`. Fragen, Antworten, Fristen, Rechte und Verlauf führt `vorgang`.
Soll eine Entscheidung am Objekt etwas bewirken, der Option eine `Folge` und dem Typ das nötige `Antwortrecht` geben, sonst entscheidet jeder frei gewählte Empfänger; `RueckfrageEntschieden` abonnieren, daraus einen Vorschlag machen und nach der Übernahme `IRueckfragen.FolgeErledigtAsync` rufen.
Demofragen legt das Modul des Objekts nach seinen Demodaten über `IDemofragen` an. Vorbild: `Auftragsfragen` und `Terminvorschlaege` (Auftrag).

**Aufgabe aus einem Zustand** (Frist naht, Freigabe fehlt): `IAufgabenquelle` implementieren und als Automatik anmelden. Sie nennt nur, welche Aufgaben jetzt offen
sein sollen; Anlegen, Erledigen und Nachholen übernimmt der Fristenwächter. Nach dem Sichern `IAufgabenanstoss.Anstossen(mandant, automatik, schluessel)`, am einfachsten
in `SaveChangesAsync` des eigenen DbContext. Vorbilder: `Freigabeaufgaben` (Material), `Pruefaufgaben` (Ressourcen).

**Automatik** (Leitplanke F16): im Manifest unter `Automatiken` mit Stufe anmelden, selbsttätige nur mit Rücknahme. Vor jeder Wirkung
`IAutomatiken.IstAktivAsync(kennung)` fragen; Hintergrundarbeit läuft in `Systemkontext.AlsAutomatik(dienste, mandant, kennung)`, dann steht sie im Änderungsprotokoll als
„System: <Bezeichnung>“ (`vomSystem`, `automatik`, `automatikBezeichnung`). Stufe Vorschlagen: `IVorschlaege.VorschlagenAsync`, und wenn der Benutzer entscheidet,
`EntscheidenAsync` (null = abgelehnt, gleicher Wert = angenommen, anderer = geändert); SM36 zählt mit. Den Wert übernimmt das Modul selbst mit den Rechten des Benutzers.

**Rechte:** Eine Aufgabe erscheint nur, wenn der Benutzer das Leserecht `Sehen` des Typs hat, auch wenn seine Rolle zuständig ist. Bezeichnung, Text und Verlauf
fehlen, wenn `IObjektbezugAufloeser` das einzelne Objekt nicht liefert. Weitergeben und Eskalieren gehen nur an Rollen, die Aufgabe und Objekt sehen dürfen.

**Zähler und Hinweise**, die jeder Browser von selbst abfragt, tragen `.Hintergrundabfrage()`: sie verlängern die Sitzung nicht.

Eigenes SQL in Migrationen (`migrationBuilder.Sql`) schreibt das Schema immer in Anführungszeichen
(`"kalkulation".tabelle`); der Generator ersetzt es in Tests durch das Schema mit Präfix.

### Modul Ressourcen (Arbeitsplatzstamm)

`src/Modules/Ressourcen/TwErp.Ressourcen`, Kennung `ressourcen`, Schema `ressourcen` (Stammdatenschicht; bis v2026.12.1
`fertigungsplanung`, siehe „Modul umbenennen“). Fertigungsaufträge kommen in `fertigung`, die Belegung in `plantafel`;
der Kapazitätsabgleich `CM01` bleibt bis zur Plantafel hier.
`Domain/` ist persistenzfrei: `Schichtmodell` (Schichten je Wochentag, über Mitternacht zählt zum
Beginntag), `Kapazitaetsrechnung` (Stunden je Tag = Schichtstunden ohne Pausen × Plätze × Nutzungsgrad,
**je Tag kaufmännisch auf 2 Nachkommastellen gerundet**, Wochen und Summe addieren die gerundeten Tage;
Feiertage und Betriebsurlaub 0 h; Wochen nach ISO-8601), `Kapazitaetsuebersicht` (Stunden je Platz, Gruppe und KW;
Zellen = Summe der gerundeten Tage, Gruppen und Gesamt addieren die Zellen), `Feiertage` (bundesweit, Ostern nach Meeus;
Landesfeiertage aller 16 Länder nach Stand 2026 mit Einführungsjahren für Frauentag, Weltkindertag, Reformationstag Nord;
Mariä Himmelfahrt in Bayern mit Hinweis „nur in Gemeinden mit überwiegend katholischer Bevölkerung“, Saarland ohne;
Fronleichnam einzelner Gemeinden in Sachsen/Thüringen nicht enthalten; 24./31.12. optional als betriebsfrei, Art `Betriebsurlaub`),
`ArbeitsplatzRegeln` (Feldprüfungen mit deutschen Meldungen), `Betriebsmittelregeln` (Art, Status, Eigentum eigen/Kunde,
Fristzustand mit 30 Tagen Vorlauf, einsetzbar = verfügbar und kein überfälliges Prüfmittel) und `Energiekosten`
(Preis am Stichtag = jüngster Eintrag mit `gueltigAb ≤ Stichtag`; Kosten = Leistung × Zeit × Preis über
`Leistungsrechnung.Energie` im Kern, W/kW × s/min/h → Wh, `Preis.Je`; Betrieb ohne Angabe = Anschlussleistung,
Bereitschaft ohne Angabe = 0; ohne Preis 0 €/h mit Hinweis; intern ungerundet). Demodaten Mandant 900: Gruppen BLE, ZER, SWE,
NAC, Schichtmodelle „2-Schicht Mo–Fr“ und „1-Schicht“, sechs Arbeitsplätze mit Energiebedarf, Feiertage 2026 und 2027,
Energiepreise (Strom 0,24 €/kWh ab 2026 und 0,26 € ab 2027, Gas 0,085 €, Druckluft 0,31 € je kWh), sieben Betriebsmittel
(Kundenform BM-00006 „Demokunde 10001“ bald fällig; Fristen relativ zum Tag des Anlegens). Prüfmittel PM-00001 … PM-00009 liegen im Modul
`pruefmittel`: überfällig, bald fällig, frei und ausgegeben, gesperrt, ungeprüft, Hilfsmittel, Normal mit erledigter Sendung, zu bewerten mit fertigem Messprotokoll, beim Labor. Die Energie ist noch nicht im Stundensatz (`ArbeitsplatzInfo.StundensatzEuro` = Maschine + Lohn).

Alle Pfade unter `/api/ressourcen`; ohne Datenbank 503, Fehler als ProblemDetails (400 mit
`errors` je Feld, 409 bei veralteter `version` mit `aktuelleVersion` oder wenn ein Stammsatz noch verwendet wird).

| Methode | Pfad | Antwort |
|---|---|---|
| GET | `/arbeitsplaetze?nummer=` | Liste (optional genau eine Nummer) mit Satz und Kapazität je Standardwoche |
| GET, PUT, DELETE | `/arbeitsplaetze/{id}` | PUT mit `version` → 200, Nummer nicht änderbar; `energiebedarf` `[{ energieart, einheit: W\|KW, anschlussleistung, leistungBetrieb?, leistungBereitschaft? }]` (fehlt das Feld: unverändert; Fehler unter `energiebedarf[i].feld`); `technologien` (erste = Haupttechnologie, `[]` = Vorgabe der Gruppe, fehlt das Feld: unverändert), Ausgabe wirksam mit `technologienAusGruppe`; DELETE `?version=n` → 204, mit zugeordneten Betriebsmitteln 409 |
| POST | `/arbeitsplaetze` | 201; doppelte Nummer, unbekannte Gruppe/Schichtmodell → 400 |
| GET | `/arbeitsplaetze/{id}/kapazitaet?von=&bis=` | Tage, ISO-Wochen, Summe; Standard: 4 Wochen ab Montag; höchstens 366 Tage |
| GET, POST, PUT, DELETE | `/gruppen`, `/gruppen/{id}` | Arbeitsplatzgruppen mit `technologie` (Vorgabe für ihre Arbeitsplätze, null = keine); Löschen in Verwendung → 409 |
| GET | `/technologien` | fester Katalog `{ kennung, bezeichnung }` ohne Datenbank |
| GET, POST, PUT, DELETE | `/schichtmodelle`, `/schichtmodelle/{id}` | Schichten `{ wochentag 1–7, beginn, ende "HH:mm", pauseMinuten }`, Ausgabe mit `anzahlArbeitsplaetze`; Überschneidung, doppelter Name → 400; PUT mit veralteter `version` → 409 |
| GET, POST, PUT, DELETE | `/kalender?jahr=`, `/kalender/{id}` | Kalendertage `{ datum, bezeichnung, art: Feiertag\|Betriebsurlaub }` |
| POST | `/kalender/zeitraum` | `{ von, bis, bezeichnung, art }` legt fehlende Tage an (z. B. Betriebsurlaub) |
| POST | `/kalender/feiertage?jahr=&bundesland=&heiligabendSilvester=` | übernimmt fehlende Feiertage (ohne `bundesland` nur bundesweite) → `{ angelegt, vorhanden }` |
| GET | `/feiertage/vorschlag?jahr=&bundesland=&heiligabendSilvester=` | Vorschlag ohne Datenbank (1583–9999): `{ datum, bezeichnung, art, hinweis }`; Kürzel BW … TH, unbekannt → 400 |
| GET | `/feiertage/bundeslaender` | 16 Länder `{ kuerzel, name }` ohne Datenbank |
| GET | `/arbeitsplaetze/{id}/energie?stichtag=` | Bedarf je Energieart und `energiekosten` (`zeilen` mit Preisstand und Rechenweg, `betriebEuroJeStunde`, `bereitschaftEuroJeStunde`; Feldrecht `saetze.sehen`), `hinweise`; Standard heute |
| GET | `/betriebsmittel/stamm` | Arten, Status, Eigentum mit Texten, Einheiten der Standmenge (Anzahl, Zeit, Länge), `vorlaufTage`; ohne Datenbank |
| GET | `/betriebsmittel?nummer=&art=&arbeitsplatz=` | Liste mit `frist` (Keine, InOrdnung, BaldFaellig, Ueberfaellig), `einsetzbar`, `anschaffungswertEuro` (Feldrecht) |
| GET | `/betriebsmittel/vorschlag` | nächste Nummer des Kreises `ressourcen.betriebsmittel` (`BM-00001`), ohne sie zu vergeben |
| GET, POST, PUT, DELETE | `/betriebsmittel`, `/betriebsmittel/{id}` | Nummer leer → Kreis, von Hand → Kreis zieht nach; Kunde Pflicht bei `eigentum: Kunde`, bei `Eigen` geleert; Arbeitsplatz als Nummer (muss es im Mandanten geben); Nummer nicht änderbar; 409 bei veralteter `version` |
| GET | `/betriebsmittel/{id}/aenderungen`, `/energiepreise/{id}/aenderungen` | Änderungsprotokoll (Energiepreis je Energieart) |
| GET, POST, PUT, DELETE | `/energiepreise?energieart=`, `/energiepreise/{id}` | `{ energieart: Strom\|Gas\|Druckluft, gueltigAb, energiepreisEuro, preismenge, preiseinheit: KWH\|WH }`, Ausgabe mit `aktuell`; doppeltes Datum je Energieart → 400; Energieart beim Ändern fest; Pflege braucht `stammdaten.aendern` und `saetze.sehen` (sonst 403) |
| GET | `/kapazitaet/uebersicht?ab=&wochen=` | CM01: ab Montag der Woche von `ab` (Standard heute), 1–26 Wochen (Standard 8); `wochen` mit `freieTage`, `gruppen[].arbeitsplaetze[]` mit `stunden` je KW, `summe`, `belastungStunden` (bis zur Plantafel null); gesperrte nicht enthalten (`gesperrteNichtEnthalten`) |

Oberfläche: Startseite „Fertigung und Kapazität“, `/nCR01` Liste, `/nCR02 [Nummer]` Arbeitsplatz ändern,
`/nSCAL` Betriebskalender (Feiertagsvorschlag je Bundesland, Auswahl im Browser gemerkt: localStorage
`tw-erp.feiertagsvorschlag`), `/nOP4A` Gruppen und Schichtmodelle (Schichtmodell ändern mit Hinweis auf betroffene
Arbeitsplätze, 409 mit „Neu laden“), `/nCM01` Kapazitätsübersicht (Gruppen aufklappbar, KW-Spalten, Summenzeile).
CR01 blendet gesperrte Arbeitsplätze standardmäßig aus (Schalter „Gesperrte anzeigen (n)“) und kennzeichnet „Technologie fehlt“. CR02 pflegt den
Energiebedarf (Karte „Energiebedarf“) und zeigt mit `saetze.sehen` die Energiekosten mit Rechenweg zum heutigen Tag.
`/nCF01 [Vorlage]` Betriebsmittel anlegen, `/nCF02 [Nummer]` ändern, `/nCF03 [Nummer]` anzeigen (Liste mit Suche, Art,
Eigentum, Frist-Badges; „Betriebsmittel“ auf der Startseite öffnet CF03), `/nOP4E` Energiepreise (auch Link aus CR02).

### Mengen (Kern) und Modul Material

Konzept: `docs/konzepte/kern-datenmodell.md` (Paket A). `TwErp.Kernel/Mengen` ist persistenzfrei und rechnet nur mit
`decimal`: Katalog `Einheiten` (feste Kennungen `STK`, `KG`, `M2` …, ganzzahlige Faktoren zur kleinsten Einheit),
`Menge`, `Preis.Je` (Betrag × Menge in Preiseinheit ÷ Preismenge), `Leistungsrechnung.Energie` (Leistung W/kW × Zeit → Wh,
Dimension `Leistung` mit `W` und `KW`), `Umrechner.Umrechnen/Weg/Pruefe` (Stern um die
Basiseinheit, ein Bruch je Weg, Fehler als Klartext in `Ergebnis<T>`). Eigene Zähleinheiten (`PLATTE`, `SACK` …) je
Mandant in `kern.mengeneinheit`; Module melden ihre Verwendung über `IEinheitenverwendung`.

Modul `src/Modules/Material/TwErp.Material` (Kennung/Schema `material`, Vertrag `TwErp.Material.Contracts`:
`IWerkstoffAuskunft`, `IArtikelAuskunft`, `Zerspanungsgruppe.Alle` mit den Kennungen der Schnittwerttabelle).
`Domain/Halbzeuggeometrie.cs` (kg/m = A · ρ ÷ 1 000, kg/m² = d · ρ, kg/Stk = L · B · d · ρ ÷ 10⁶, Rechenweg als Text),
`Domain/Stammregeln.cs` (Werkstoff- und Artikelregeln). Berechnete Brücken schreibt der Server beim Sichern neu (auch
bei geänderter Werkstoffdichte für Artikel ohne eigene Dichte); manuelle Brücken übersteuern berechnete derselben
Dimension.

**Artikelarten und Vorlagen:** `Domain/Artikelarten.cs` (neun Arten, Ziffer, Kreis) und `Domain/Artikelvorlagen.cs` (Vorlagen mit einer
Regel je Feld: Entfällt, Kann, Pflicht, Vorbelegt, Fest). Server und Oberfläche nutzen dieselbe Tabelle (`GET /artikelvorlagen`,
`zeigtFeld`/`mitVorlage` in `lib/material.ts`); eine neue Vorlage ist eine Zeile dort, danach `web/src/testdaten/artikelvorlagen.json` neu erzeugen
(`MaterialHostTests` vergleicht). Die Nummer vergibt `Artikelnummern` beim Sichern und
überspringt belegte. **Vorartikel:** `Domain/Vorartikel.cs` (Status, Dublettenschlüssel, Freigabehindernisse),
`Persistenz/Vorartikeldienst.cs` (`IVorartikel`, idempotent, Sperre je Schlüssel plus eindeutiger Index). Module, die Artikel
verwenden, prüfen `ArtikelInfo.Status`; `SucheAsync` liefert ohne `mitVorartikeln` nur freigegebene.

**Dubletten:** `Domain/Artikeldubletten.cs` urteilt über zwei Artikel (`Sicher`, `Wahrscheinlich`, mit Grund), `Namensvergleich` und `Zeichnungsvergleich` über Schreibweisen. Gesucht wird
nur über `artikel.dublettenschluessel` (GIN): Was als Dublette gelten soll, muss einen Schlüssel teilen (`ArtikeldublettenTests.Auffindbar`). Wer die Regel ändert, erhöht
`Artikeldubletten.Regelstand`; dann rechnet `Dublettenlauf` Schlüssel und Paare neu, beim Update schon im Schritt `migrieren`
(`IMigrationsnacharbeit`, ohne Zeitgrenze: 50.000 Artikel brauchen rund 35 s, der Health-Check nach dem Start wartet nur 60 s), sonst beim nächsten Start. Beim Sichern verlangt der Server bei neuen sicheren Treffern `dublettengrund` (400 am Feld).

**Geführte Anlage:** `pages/ArtikelAnlegenPage.tsx` führt MM01 und die Freigabe eines Vorartikels (`#/vorartikel/<nr>`, `/nMM05 <nr>`); Schritte, Zuordnung Feld → Schritt, Wechsel
der Vorlage und Einstieg (`#/artikel-anlegen/<vorlage|art|ziffer|nr>`) sind reine Funktionen in `lib/artikelanlage.ts`, die Schritte Bausteine in `components/artikel/anlage`. Jedes
Artikelfeld gibt es einmal (`components/artikel/Artikelfelder.tsx`, `<Artikelfeld name="…" k={…} />`) für MM01 und MM02: ein neues Feld kommt dort, in `Artikelvorlagen` (Regel je
Vorlage) und bei Bedarf in `angaben()` dazu. Prüfung, Gewicht, Bezeichnung (`Domain/Artikelbezeichnung.cs`), Einordnung und Dubletten (`Persistenz/Dublettensuche.cs`) liefert die Vorschau
des Servers (`useArtikelvorschau`). **Sorten:** `Domain/Sorten.cs`; gepflegt mit dem Werkstoff. Das Kennzeichen im Stamm gilt, sonst der Name:
`Sortenregeln.IstRein` und `istRein` (`lib/material.ts`), gemeinsame Fälle in `tests/sortenfaelle.json`.

Demodaten 900: 14 Werkstoffe (Kunststoffe mit Sorten), 26 Artikel (jede Art belegt, davon drei Vorartikel 50000004–50000006) und die Chargenkette 26-000001 … 26-000014 mit drei Zeugnissen.

| Methode | Pfad | Antwort |
|---|---|---|
| GET, POST | `/api/system/mengeneinheiten` | `{ feste, eigene[{ kennung, bezeichnung, gesperrt, verwendung }] }`; Kennung A–Z/0–9 ≤ 8, keine Katalogkennung → 400 |
| PUT, DELETE | `/api/system/mengeneinheiten/{id}` | Kennung fest; veraltet 409; verwendet → 409 mit Artikeln |
| GET | `/api/material/werkstoffe/stamm`, `/api/material/artikel/stamm` | Arten, Zerspanungsgruppen, Formen mit Maßfeldern, Einheiten (ohne Datenbank) |
| GET, POST | `/api/material/werkstoffe?suche=&nummer=` | Suche (Wörter einzeln, siehe „Suche in Listen“) in Nummer, Bezeichnung, Kurzname, Werkstoffnummer, Norm; `anzahlArtikel` |
| GET, PUT, DELETE | `/api/material/werkstoffe/{id}`, `…/aenderungen` | Nummer fest; Löschen mit Artikeln → 409 (sperren); `sorten[{ id?, bezeichnung, neuware, farben[], gesperrt }]` = ganzer neuer Stand, fehlt das Feld: unverändert; Fehler unter `sorten[i].feld` |
| GET | `/api/system/nummern?nummer=` | Belege, Arbeitsplätze und Betriebsmittel mit dieser Nummer, die der Benutzer sehen darf: `[{ art, bezeichnung, transaktion }]`; kennt niemand die Nummer, suchen Aufträge und Angebote nach dem Text (`INummernsuche.SucheAsync`, je höchstens fünf) |
| GET, PUT | `/api/system/nummernkreise[/{kreis}]`, `…/aenderungen` | Bereich, letzte und nächste Nummer, frei, Füllgrad, Warnung; PUT `{ von, bis, warnschwelleProzent, version }` |
| GET | `/api/material/artikelvorlagen`, `/api/material/artikel/naechste-nummer?art=` | Arten, Vorlagen mit Feldregeln (ohne Datenbank) / voraussichtliche Nummer, frei, Warnung |
| GET, POST | `/api/material/artikel?suche=&werkstoff=&form=&art=&vorlage=&auswahl=&gesperrt=&chargenpflichtig=&nummer=` | seitenweise; `form` und `art` wiederholbar; `auswahl` = `Freigegeben` (Vorgabe), `MitVorartikeln`, `Vorartikel`, `Archiviert`, `Alle`; POST mit `vorlage`, ohne `nummer`, ohne `bezeichnung` gilt der Vorschlag (sonst 400, außer mit `material.artikelnummer.vorgeben`); Artikel mit `einheiten[{ einheit, zaehler, nenner, herkunft, einsInBasis, basisInEinheit, rechenweg }]`; nennt die Suche ein Maß („20 mm“, „2050x1020“) und fehlt `sortierung`, steht genau dieses Maß vorn |
| GET, PUT, DELETE | `/api/material/artikel/{id}`, `…/aenderungen` | Nummer fest; gesperrter Werkstoff nur, wenn er schon am Artikel hing; `gesperrt` verlangt beim Sperren `sperrgrund`; Löschen nur in den ersten 24 Stunden, nie zum Auftrag freigegeben, nicht erneut angefragt und ohne Verwendung, sonst 409 |
| GET, POST | `/api/material/artikel/{id}/freigabe`, `…/freigeben`, `…/wiederaufnehmen` | was zur Freigabe fehlt / Vorartikel freigeben (`material.artikel.freigeben`; `{ version, index?, indexFreigeben? }` gibt den Index mit frei, dazu `material.index.freigeben`) / aus dem Archiv holen |
| GET, POST | `/api/material/vorartikel?suche=&ansicht=` | seitenweise: Arbeitsliste (`Offen`, `IndexOffen`, `Archivvorschlag`, `Archiviert`, je mit Zähler) mit `fehlend`, `berichtigbar`, `werkstoffText`, `sperrgrund`; POST `{ kunde, zeichnungsnummer, index, bezeichnung, vorlage, werkstoff?, kundenSachnummer? }` → `befund` `Angelegt`, `Gefunden`, `IndexErgaenzt`, `Reaktiviert`, dazu `gesperrt`/`sperrgrund`, `abweichungen[{ feld, vorhanden, neu, wert, uebernehmbar }]` (am Artikel ändert sich nichts) und `werkstoffvorschlaege` |
| PUT | `/api/material/vorartikel/{id}` | Berichtigen: `version` und nur die geänderten Felder; `werkstoff` = Text der Zeichnung, `werkstoffNummer` ordnet zu und lässt den Text stehen. Eigene mit `material.vorartikel.anlegen`, fremde nur mit `material.artikel.aendern` (403); freigegeben, archiviert oder gesperrt → 409 |
| GET | `/api/material/werkstoffe/vorschlaege?text=` | bis zu drei passende Werkstoffe zum Text einer Zeichnung |
| POST, PUT | `/api/material/vorartikel/archivieren`, `…/einstellung` | Sammelarchivierung (nennt Übersprungene) / Frist in Monaten |
| POST | `/api/material/artikel/vorschau?id=&freigabe=` | wie beim Sichern, ohne zu sichern: `fehler`, `einheiten`, `bezeichnungsvorschlag`, `rezyklat`, `chargenpflichtig`, `sorteBekannt`, `dubletten[{ nummer, bezeichnung, grund, sicher, neuerIndex, nachfolger, kunde }]`; mit `id` wie beim Ändern, mit `freigabe=true` samt offenen Punkten der Freigabe |
| GET | `/api/material/dubletten?ansicht=Offen\|KeinDuplikat&sicher=&suche=` | seitenweise (MM07, Recht `material.dublette.pruefen`): Gruppen mit Artikeln und Paaren samt Begründung, `offenePaare`, `keinDuplikat`, `inArbeit` |
| GET | `/api/material/dubletten/verwendung?artikel=` | wo der Artikel steht (Belege, Chargen, Zuschnitte), vor dem Ersetzen |
| POST, DELETE | `/api/material/dubletten/ersetzen/{id}`, `…/kein-duplikat[/{entscheid}]` | `{ durch, version }` sperrt und trägt den Nachfolger ein; `{ a, versionA, b, versionB, grund }` merkt die Entscheidung, bis sich ein Merkmal ändert |
| GET | `/api/material/belegangaben`, `…/{vorlage}`, `…/{vorlage}/aenderungen` | Vorlagen mit Belegarten; Regeln einer Vorlage mit Stufe je Belegart, Vorgabe und festen Grenzen (OMB1, `material.artikel.sehen`) |
| PUT, DELETE | `/api/material/belegangaben/{vorlage}[?version=]` | `{ version, regeln: [{ angabe, stufen }] }` in Druckreihenfolge / zurück auf die Vorgabe (`material.belegangabe.aendern`); 400 an festen Grenzen |
| GET, PUT | `/api/material/toleranzen` | Toleranzen ohne andere Vereinbarung (OMB1): `gehobelt`, `pressblank`, `laengeBreite`, `platte { duenn, mittel, dick, duennBisMm, mittelBisMm }` für ganze gehobelte Platten; was fehlt, geht auf die Auslieferung zurück; PUT mit `material.belegangabe.aendern` |
| POST | `/api/material/belegangaben/{vorlage}/vorschau` | Musterposition mit erfundenen Werten, auch mit ungesicherten Stufen |
| GET | `/api/material/vorartikel/aehnlich` | ähnliche Artikel zu einer Zeichnung oder Bezeichnung (MM05); andere Kunden mit Namen nur mit `partner.stamm.sehen` |
| POST, DELETE | `/api/material/artikel/{id}/indizes[/{indexId}?version=]` | Zeichnungsindex anlegen (`in Arbeit`, Grund Pflicht) bzw. löschen (nur `in Arbeit`) |
| POST | `/api/material/artikel/{id}/indizes/{indexId}/freigeben`, `…/aktuell`, `…/sperren` | `{ version, grund? }`; Freigabe macht den Index aktuell, ältere bleiben freigegeben (bestellbar); sperren nur mit Grund, nicht den aktuellen; Recht `material.index.freigeben` |
| POST | `/api/material/umrechnen` | Proberechner `{ basiseinheit, einheiten, wert, von, nach, preis? }` → `{ ergebnis, weg, betrag }`; fehlende Brücke 400 |

Chargen (Paket B1): `Domain/Chargen.cs` (`Rezyklatrechnung` Σ(m · a) ÷ Σ m mit Rechenweg, `Rezyklatregel` für Abnehmer
„kein Regenerat“, `Chargenmassen` aus Maß × Dichte bzw. Umrechnung), `Domain/Genealogie.cs` (reine Funktion, Tiefe 50,
Ringprüfung), `Persistenz/Chargenkette.cs` (rekursive Abfrage über `chargenbezug`; Tests vergleichen beide).
Verträge `IChargenAuskunft`, `IRezyklatPruefung` (Abnehmer als record mit `Rezyklatvorgabe`). T-Codes MSC1 (anlegen,
`MSC1 26-000003` mit Eltern), MSC2 (ändern), MSC3 (anzeigen), MB56 (Verwendungsnachweis).

| Methode | Pfad | Antwort |
|---|---|---|
| GET | `/api/material/chargen/stamm` | Stufen mit Herkunft, Status, Bezugsarten, Zeugnisarten (ohne Datenbank) |
| GET, POST | `/api/material/chargen?suche=&nummer=&artikel=&stufe=&status=` | seitenweise; Kurzform mit Masse, Regeneratanteil, Werkstoff und `nichtVerwendetKg`/`nichtVerwendeteMenge` (Entstehung − Verwendung, kein Lagerbestand); POST mit `eltern[{ charge, art, menge, einheit, masseKg?, ueberbuchungsgrund? }]`, Nummer leer = Vorschlag; mehr als der Rest ohne Grund → 400 an `eltern[i].ueberbuchungsgrund` |
| POST | `/api/material/chargen/vorschau?id=` | wie beim Sichern, ohne zu sichern: `{ fehler, masseKg, einsatzKg, eltern[{ charge, art, nichtVerwendetKg, bezugKg, ueberbucht }], hinweise }` |
| GET | `/api/material/chargen/vorschlag` | `{ nummer }` (JJ-NNNNNN) |
| GET, PUT, DELETE | `/api/material/chargen/{id}`, `…/aenderungen` | mit Eltern, Kindern, `rezyklatweg`, `masseRechenweg`, Zeugnissen (eigene und der Vorfahren); Ring → 400; Kern ändern oder löschen mit Kindern → 409 |
| GET | `/api/material/chargen/{id}/verwendung?richtung=rueckwaerts\|vorwaerts` | Knoten mit Ebene, Pfad, Bezugsmenge und -masse; `abgeschnitten`, `gesperrte`, `rezyklatQuellen` |
| GET, POST | `/api/material/zeugnisse?suche=&charge=` | seitenweise; Art, Nummer (eindeutig je Aussteller), Datum, Ablage, Chargen (mind. eine) |
| GET, PUT, DELETE | `/api/material/zeugnisse/{id}`, `…/aenderungen` | Recht `material.zeugnis.aendern` zum Schreiben |
| GET | `/api/material/rezyklat/pruefung?charge=\|artikel=&vorgabe=&abnehmer=` | `{ zulaessig, anteilProzent, begruendung, ursachen }`; Vorgabe Standard `KeinRezyklat` |

### Verschnittplan (`KA31`, `OMB2`)

[Konzept](konzepte/verschnittplan.md). Drei Schichten, jede ohne Kenntnis der nächsten:

- **Rechenkern** `Material/Domain/Verschnitt` hinter `IVerschnittrechner`: eine Platte, ein Bedarf, nur Schnitte von Kante zu Kante. Rechnet in Zehntelmillimetern,
  begrenzt nach Rechenschritten statt nach Zeit (gleiche Eingabe, gleicher Plan auf jedem Rechner) und läuft in einem eigenen Faden mit großem Stapel, weil die Suche
  tief verschachtelt. `Bestmoeglich` heißt: Mit weniger Platten geht es nachweislich nicht.
- **Zuschnittplanung** `Kalkulation/Domain/Zuschnitt`: Plattendicke, Fuge, Rohmaß der Fertigteile, Vergleich der Formate, Meldungen. Keine Preise (der Kilopreis enthält den Verschnitt).
- **Oberfläche** `VerschnittPage`, `lib/verschnitt.ts`: speichert nichts. Zeichnung und Tabellen kommen aus denselben Daten.

| Methode | Pfad | Zweck |
|---|---|---|
| GET | `/api/kalkulation/verschnitt/stamm`, `…/platten?werkstoff=` | Vorgaben, Kunststoffe und Sägen; Lagerplatten eines Werkstoffs (`kalkulation.verschnitt.rechnen`) |
| POST | `/api/kalkulation/verschnitt/berechnen` | Bedarf → Wege mit Plan; 400 mit Meldung je Feld (`zeilen[0].laengeMm`). Höchstens zwei Rechnungen zugleich. `anschlagMm` ist das Maß, das abfällt, auch beim Besäumen; `lage` die Seite, an der das Stück zuletzt geklemmt war |
| GET, PUT | `/api/material/zuschnittvorgaben`, `…/aenderungen` | OMB2 (`material.zuschnittvorgabe.aendern`); ohne eigene Zeile gelten die Werte aus `Zuschnittregeln.Auslieferung` |

**Übernahme (V2).** `Verschnittebene` legt KA31 über die aufrufende Seite; diese bleibt geladen und verborgen (`.tw-durchgang[hidden]`), damit
ungesicherte Eingaben, Fokus und Stelle erhalten bleiben. Neue Aufrufer bauen einen `Planaufruf` (`lib/planaufruf.ts`, je Platte ein Blatt) und lassen ihre eigenen Tasten ruhen,
solange er offen ist. Angebot und Preisauskunft bekommen nichts zurück. „Ins Angebot“ schlägt die Oberfläche nur vor (`oberflaechenvorschlag`): Sie ändert den Preis und steht deshalb
änderbar in der Rückfrage (`frageTextMitAuswahl`). Die Kalkulation bekommt eine `Planuebernahme`; `uebernimmPlan` (`lib/materialFormular.ts`) setzt Rohmaß,
Plattendicke, Endstärke, Teile je Zuschnitt und `verschnittProzent` (Abfall ÷ (Zuschnitte + Lagerplatten), ohne verwertbare Reste). Der Satz **ersetzt** den von Hand. Herkunft steht in
`Materialposition.Verschnittnachweis` und `Verschnittmenge`; `ohneAltenPlan` löscht sie bei jeder Änderung von Hand, `Materialanpassung` beim Übertragen auf ein anderes Teil.

Demodaten: Zusatzpaket `saege-hobel` (SCC4) legt die Plattensägen `6101` (klein, Klemmrand 120 mm) und `6102` (groß, 150 mm) und die Hobelmaschine `6201` an, als Beispiel benannt; nicht im Demostamm, damit Kapazitäten und Bildvorlagen gleich bleiben.

Grenzen der Säge und Span beim Hobeln stehen am Arbeitsplatz (CR02, Karten „Plattensäge“ und „Hobeln“, nur bei dieser Technologie); leer = nicht geprüft.

**Klemmrand** (Platz für den Spanner): gilt bei jedem Schnitt; das gehaltene Stück darf ein gutes Teil sein. Reihenfolge: Eingabe im Plan, Säge (CR02), Vorgabe aus OMB2 (150 mm).
Bedeutung an einer Stelle: `Suchrahmen` in `Schnittbaum.cs`. Mit `Planschnitt.Klemmseite` und `HaltMm` sagt die Schnittfolge, wo geklemmt, gedreht und gewendet wird.

**Pressplatte** (`formate[].pressplatte`): Besäumrand von der Pressform, sonst `pressrandMm` aus OMB2; 0 schaltet ab. Mit `auffuellen` füllt `Lagerfuellung` den freien Platz mit
Lagerplatten aus dem Artikelstamm (`lagergrenzen` je Artikel, 0 = abgewählt), nie mit einer zusätzlichen Pressplatte. Lagerplatten tragen im Plan `lager = true` und zählen nicht als Verschnitt.

### Pressen (`CR02`, `CF01`, `OP4P`)

[Konzept](konzepte/pressen.md). Alles liegt in `ressourcen`:

- **Presse** = Arbeitsplatz mit Technologie `plattenpressen`; Etagen und Bereich der Rohdicke in CR02. „Über 100 mm nur auf der 4 × 2“ steht in diesem Bereich, nicht im Programm.
- **Pressform** = Betriebsmittel der Art `Pressform` mit Format L × B vor dem Besäumen und Besäumrand je Seite (leer = OMB2); ihr Arbeitsplatz ist die Presse, auf der sie läuft.
- **Presszeiten** (`OP4P`): feste Minuten je Werkstoff und Rohdicke von–bis, wahlweise für eine Presse. Die Zeile für eine Presse geht vor. Regeln in `Domain/Presszeiten.cs`, Wahl der Presse in `Domain/Pressenwahl.cs`.
- Zyklus = Heizen + Halten + Kühlen + Entnahme, mindestens aber die Vorbereitung, die nebenher läuft. Je Platte = Zyklus ÷ Etagen.

| Methode | Pfad | Zweck |
|---|---|---|
| GET | `/api/ressourcen/presszeiten`, `…/{id}/aenderungen` | Zeilen mit Zyklus und Zeit je Platte, Lücken, Pressen, Werkstoffe (`ressourcen.arbeitsplatz.sehen`) |
| GET | `/api/ressourcen/presszeiten/auskunft?werkstoff=&dicke=&gehobelt=&laenge=&breite=` | Rohdicke und je Presse Eignung, Gründe, Formen, Zyklus |
| POST, PUT, DELETE | `/api/ressourcen/presszeiten[/{id}]` | Pflege (`ressourcen.presszeit.aendern`); Überschneidung 400 am Feld, veralteter Stand 409 |

Beispielpressen mit Formen und Zeiten legt im Demomandanten das Zusatzpaket „Pressen“ an (SCC4, „Testdaten ergänzen“).

### Modul Dokumente (`dms`)

Entscheidungen (Speicherort, Sicherheit, Annahmen): [Konzept Dokumente](konzepte/dokumente.md). Dokumente hängen an einem `Objektbezug(Modul, Objektart, Schluessel)`; `dms` kennt kein Fachmodul.

**Dokumente an ein weiteres Objekt hängen:** `TwErp.Dms.Contracts` referenzieren (Manifest `Nutzt`), `IDokumentobjekt` implementieren und registrieren – `FindeAsync` sagt, ob es das
Objekt gibt, was der Benutzer daran darf und ob Zeichnungen festgeschrieben sind (Vorbild `ArtikelindexDokumente`). Nach dem Löschen des Objekts
`IDokumentablage.ObjektGeloeschtAsync` rufen. In der Oberfläche genügt `<Dokumentekarte objekt={…} />`; höchstens eine Fläche zum Ablegen je Seite.
Neuer Dateityp: eine Zeile in `Domain/Dateityp.cs` mit Erkennung am Inhalt; `Ansicht` nur für Formate, die der Browser ohne Ausführen anzeigt.

| Methode | Pfad | Antwort |
|---|---|---|
| GET | `/api/dms/stamm` | Größengrenze, erlaubte Endungen, Dokumentarten (ohne Datenbank) |
| GET | `/api/dms/dokumente?modul=&objektart=&schluessel=&entfernte=` | `{ objekt { darfAblegen, darfEntfernen, festgeschrieben, darfFestesAendern }, dokumente[{ id, art, dateiname, stand, versionen[], entfernt }] }`; 404 ohne Recht am Objekt |
| POST | `/api/dms/dokumente` | `{ modul, objektart, schluessel, dateiname, art?, dokument?, stand?, grund?, bloecke: [Base64 …] }`, `bloecke` zuletzt, je höchstens 128 KB; `befund` `Angelegt` (201), `NeueVersion`, `Vorhanden`; 400 am Feld (`grund` fehlt), 403 festgeschrieben, 409 veraltet, 413 zu groß |
| PUT | `/api/dms/dokumente/{id}` | `{ art, stand, grund? }` |
| POST | `/api/dms/dokumente/{id}/entfernen` | `{ stand, grund }` |
| GET | `/api/dms/dokumente/{id}/versionen/{nummer}/inhalt?ansicht=`, `…/{id}/aenderungen` | Datei als Download, mit `ansicht=true` PDF und Bilder im Browser / Änderungsprotokoll |

### Zeichnungen auslesen

Entscheidungen, Stufen der Verlässlichkeit, Schutz und Messwerte: [Konzept Dokumente](konzepte/dokumente.md#zeichnungen-auslesen-paket-a5). Vertrag `IZeichnungsauslesung` (lesen, bestätigen, vergessen)
und `IDokumenteingang` (Datei vom Eingang an ihr Objekt legen und die Lage je Kunde lernen) in `TwErp.Dms.Contracts`; optional auflösen (T4).

| Methode | Pfad unter `/api/dms` | Antwort |
|---|---|---|
| POST | `/dokumente` mit `modul: "dms"`, `objektart: "Eingang"`, `schluessel: <neue Guid>` | Datei ohne Objekt ablegen, je Datei ein Platz |
| POST | `/dokumente/{id}/versionen/{nr}/auslesen` | `{ kunde? }` → Stand, Meldung, je Feld Vorschlag, weitere Werte und Fundstelle; 404 ohne Recht am Objekt |
| GET | `/dokumente/{id}/versionen/{nr}/seite/{seite}` | Seite als PNG; 404, wenn es kein Bild gibt |
| GET | `/dokumente/{id}/versionen/{nr}/anhang/{anhang}` | Anhang einer Mail als Download (`application/octet-stream`); 404 ohne Recht oder ohne diesen Anhang |
| POST | `/eingang/{eingang}/uebernehmen` | `{ modul, objektart, schluessel, kunde?, bestaetigt? }` → wie beim Ablegen; für einzelne Dateien (MM05) |
| DELETE | `/eingang/{eingang}` | Datei verwerfen; wiederholbar |

**In eine weitere Seite einbauen** (Vorbild `VorartikelPage`): `useZeichnungslauf` → `lageAus` → Felder; `<Zeichnungsblatt>` zeigt das Blatt mit Rahmen; nach dem Sichern `uebernimmDatei`.

**Teile:** Regeln `Dms/Domain/Auslesen/`, Leseprozess starten und einsperren `Dms/Auslesen/`, Programm `src/Auslesen/TwErp.Auslesen` (`twerp-auslesen`), Austauschformat `Rohformat.cs` (in beiden
Projekten dieselbe Datei). Programm, Bibliotheken und Sprachdaten landen mit dem Host in jedem Build und Paket.

### Anfragen aus Mail und Brief lesen

Der Weg: Datei im Eingang → Leseprozess (`MimeLeser`, `MsgLeser`, `HtmlZeilen`, `PdfLeser`) → `Rohpruefung` → `IMailauslesung` (`TwErp.Dms.Contracts`): Zeilen mit Seite, Nummer und Zellen, bei
Mails Kopf und Anhänge → `Anfragetext` (`Kalkulation/Domain/Anfragen`, ohne Datenbank) → `POST /anfragen/text`. Das Modul `dms` weiß nicht, was eine Anfrage ist; `kalkulation` weiß nicht, was ein PDF ist.

- **Brief oder Zeichnung** entscheidet `Tabellenleser.IstAnschreiben`: Anrede, Gruß, Bitte um ein Angebot gegen Maßstab, Toleranzen, Projektion. Im Zweifel Zeichnung. `Ausleseergebnis.Anschreiben` sagt es
  der Oberfläche, die dann `/text` ruft.
- **Tabellen im PDF** entstehen aus der Lage der Wörter: Überschriften (auch zweizeilig), Spaltengrenzen aus Linien oder der Lücke, durch die am wenigsten Wörter ragen, umgebrochene Zellen an ihre
  Zeile, Folgeseiten mit und ohne wiederholten Kopf. Gelesen werden so viele Seiten wie `Auslesen:MaxSeiten` (5); fehlende nennt ein Hinweis.
- **`Nachrichtenschnitt`** trennt ältere Nachrichten, Signatur und Fußtext ab. Eine weitergeleitete Mail ohne eigenen Inhalt wird gelesen, aber nichts daraus ist „sicher“.
- **`Summenzeilen`** gilt für jede Tabelle, eingefügt, aus Mail oder Brief: Summe, Gesamt, Total, Übertrag werden nie ein Teil.
- **Kunde** kommt nur aus dem Stamm (`IKundenAuskunft.ZumAbsenderAsync`: Adresse sicher, Domäne oder Firmenname wahrscheinlich). Ein Name, den der Stamm nicht kennt, wird nur angeboten.
- **Grenzen:** `Rohgrenzen` (Zeilen, Zellen, Anhänge, Verschachtelung), Zeit und Speicher des Leseprozesses, 300 000 Zeichen eingefügter Text. HTML wird nur in Zeilen zerlegt, nie angezeigt; Verweise und Bilder
  werden nicht geladen. Eine angehängte Mail wird nicht geöffnet, sondern als Unterlage abgelegt.
- **Ausschalten** je Mandant: `kalkulation.anfragetext.lesen` in SM36. Eine Mail ist dann nur Unterlage.
- **Messen:** `AnfragebestandTests` zählt je Feld richtig, falsch, leer, angeboten über `tests/TwErp.Dms.Tests/Anfragen` und lässt keinen falschen Wert zu. Alle Dateien dort sind bekannt; das schützt nur vor
  Rückschritten. Was unbekannte Mails erwarten lässt, zeigt nur ein neuer Bestand, gemessen, bevor eine Regel geändert wird (Zahlen im [Konzept](konzepte/anfragebearbeitung.md), Abschnitt 11.11).

### Zum Leseprozess

- **Im Paket ist manches anders als im Build.** Ohne `twerp-auslesen.deps.json` sucht der Start die Bibliotheken im Ordner zusammen, und das darf der eingesperrte Prozess nicht: Er endete, bevor er
  etwas las, während `twerp-auslesen selbsttest` gut aussah. Deshalb liest `freigabe.ps1` eine Zeichnung aus dem veröffentlichten, schreibgeschützten Programmordner.
- **Messen:** `dotnet run --project tools-dotnet/auslesemessung -c Release -- <Ordner mit sollwerte.json> --einzeln`; eine Datei `-- --seite <Datei.pdf>`; ein Paket `-- --paket <Programmordner> <Datei.pdf>`.
  Echte Zeichnungen bleiben auf dem Rechner, nie ins Repo.
- **Neue Paketfassungen:** `bblanchon.PDFium` mit jedem Release auf den neuesten Stand heben, Lücken darin meldet NuGet nicht. Danach die Lizenztexte nachziehen, siehe „Lizenzhinweise“.
- **Linux:** Fehlen native Teile oder der Schutz des Kerns, überspringen sich die Tests des Leseprozesses mit Grund (`LeseprozessFact`), ebenso `e2e/zeichnungen.spec.ts`; die CI zeigt das Ergebnis des
  Selbsttests als Hinweis. Im Release ist er Pflicht.
- **Arbeitskopie unter `C:\Users\…`:** „Benutzer“ dürfen sie nicht lesen, das Auslesen meldet dann „nicht verfügbar“ oder schlägt fehl.

### Fertigung: Material, Los und Rest

`fertigung.materialeinsatz` ist die Wahrheit, `material` bekommt über `IChargen.AbgleichenAsync(Losvorgabe)` jedes Mal den **ganzen Stand** eines Auftrags (Los mit Einsätzen, Reststücke) und gleicht seine Chargen
daran an. Wer eine neue Buchungsart einführt, ändert deshalb nur `Losabgleich`, der den Stand zusammenstellt, nie die Genealogie. Der Abgleich läuft in der Anfrage; misslingt er, bleibt `abgleich_offen` stehen und
`Losabgleichlauf` holt ihn nach (`Fertigung:Losabgleich=false` schaltet nur diesen Lauf ab, für Tests). Endpunkte, die Material buchen oder Stück melden, tragen `.ZweiVerbindungen()`.

| Methode | Pfad | Antwort |
|---|---|---|
| POST | `/api/fertigung/auftraege/{nummer}/material` | `{ schluessel, charge, material?, menge?, grund?, karte? }`; ohne Menge der offene Bedarf; dieselbe Charge noch einmal bucht nichts. 400 mit Grund am Feld, 409 bei Halt oder ungültiger Karte |
| POST | `/api/fertigung/auftraege/{nummer}/rest` | Maße oder Menge des Stücks, das übrig ist; Antwort mit Nummer der neuen Charge |
| POST | `/api/fertigung/materialbuchungen/{id}/storno`, `…/gedruckt` | Gegenbuchung (nach der ersten Stückmeldung nur mit `fertigung.rueckmeldung.korrigieren` und Grund) / Aufkleber ist gedruckt |
| GET | `/api/fertigung/materialbuchungen/{id}/aufkleber.pdf`, `…/auftraege/{nummer}/sperrkarte.pdf` | PDF 100 × 50 mm / 100 × 150 mm; die Sperrkarte nur, solange der Auftrag steht |
| POST | `/api/fertigung/auftraege/{nummer}/index` | `{ version, umstellen }`; Umstellen hält an, bis eine neue Karte gedruckt ist |
| GET | `/api/fertigung/chargen/{nummer}/verfolgung` | Aufträge, in denen die Charge oder ein Rest von ihr steckt; Kunde unter Feldrecht |
| GET | `/api/material/chargen/{id}/aufkleber`, `…/sperrkarte` | dieselben Drucke zur Charge |

Halt aus Sperren setzt `Sperrabgleich` auf die Ereignisse `material.charge.gesperrt/freigegeben` und `material.artikelindex.gesperrt/freigegeben` hin; er rechnet jedes Mal neu und verträgt jede Reihenfolge.
`[NichtProtokolliert]` an einer Liste (`Einsaetze`) hält ihre Zeilen aus dem Änderungsprotokoll.

### Belegdruck

`IBelegdruck.ErzeugenAsync(Beleg)` macht aus einem neutralen Belegmodell ein PDF; `Beleg` enthält fertige Texte und Beträge, gerechnet wird hier nichts. Das Fachmodul legt das Ergebnis selbst über
`IDokumentablage` mit der Dokumentart `Angebot` unter `Druckergebnis.Dateiname` ab. Danach ist es fest: keine neue Version, keine andere Art, kein Entfernen, auch nicht für den Administrator; dieselbe Datei noch einmal abgelegt
ergibt `Vorhanden`.

| Methode | Pfad unter `/api/druck` (`druck.vorlage.aendern`, Bank ändern `druck.bankverbindung.aendern`) | Antwort |
|---|---|---|
| GET | `/stamm` | Belegarten, Rechtsformen mit Pflichtfeldern, Funktionen, Platzhalter, Grenzen des Logos (ohne Datenbank) |
| GET, PUT | `/firma`, GET `/firma/aenderungen` | `{ daten, version }`; unvollständig erlaubt, falsch nicht (400 je Feld) |
| GET | `/pruefliste` | je Belegart die Pflichtangaben mit Grundlage, Feld und Stand; `erfuellt` null = kommt vom Beleg |
| GET, POST, PUT, DELETE | `/bankverbindungen[/{id}]`, GET `/bankverbindungen/aenderungen` | genau ein Standard; löschen geht erst, wenn ein anderer Standard ist |
| GET, PUT | `/briefkopf`, GET `/briefkopf/aenderungen` | `{ absenderzeile, kopfzeilen, zusatz, zusatzEn, zusatzPruefen, logo, version }`; `version` 0 = noch nicht gepflegt |
| GET, PUT, DELETE | `/briefkopf/logo` | PUT `{ dateiname, inhalt (Base64), version }`; PNG oder JPEG am Inhalt erkannt, bis 1 MB und 2000 Bildpunkte je Kante |
| GET, POST, PUT, DELETE | `/textbausteine[/{id}]`, `…/aenderungen` | je Kennung und Sprache einer; Vorgabe je Platz, Sprache und Kunde höchstens eine |
| GET | `/muster?sprache=De\|En&umfang=Kurz\|Lang\|Staffel&belegart=…` | PDF mit erfundenen Positionen, auf jeder Seite als Muster gekennzeichnet; wird nicht abgelegt |

- **Pflichtangaben:** `Domain/Pruefliste.cs` ist die Liste als Daten (Belegart, Rechtsform, Grundlage, Pflicht oder Hinweis), `Rechtsformregel` sagt, was eine Rechtsform verlangt. Fehlt etwas, lehnt
  `ErzeugenAsync` den endgültigen Beleg ab; `Druckergebnis.Fehlend` nennt es mit Sprungziel (`#/t/OX02?feld=sitz`). Entwurf und Muster gehen, mit Hinweis. Was nur der Beleg weiß (Leistungszeitpunkt,
  Steuerausweis, Bezug auf die Rechnung), gibt das Fachmodul als `Beleg.Pflichtangaben` mit; der Belegdienst druckt es. Eine neue Belegart: `Belegart` ergänzen, Zeilen in die Prüfliste, Name in
  `Belegaufbau.Art`.
- **Positionsangaben:** `Belegposition.Unterzeilen` und `Fehlend` kommen fertig aus `IPositionsangaben` (`material`): Das Belegmodul fragt mit Belegzweck, Artikel, Index und dem, was nur die Position weiß.
  Der Belegdienst kennt keine Werkstoffe. Neue Angaben entstehen in `Belegkatalog`, die Wortlaute beider Sprachen in `Belegworte` (einzelne Werte übersetzt `IPositionsangaben.Englisch`), ein Muster je Vorlage in `Belegmuster`.
- **Mengen in m² oder kg:** `Mengenzeile.Stueck` und `JeStueck` setzen Stückzahl und Stückpreis groß, Fläche und Preis je m² klein darunter; der Betrag kommt immer aus der Preismenge.
- **Prüfen ohne PDF:** `IBelegdruck.PruefeAsync` nennt, was den endgültigen Beleg anhielte. Entwürfe zeigen es vor dem Klick.
- **Feste Sätze** (`Belegsaetze`: Nettohinweis, Fristbeginn, Lieferzeit, Zwischenmengen, Eigentum, Bestellweg …) haben eine Vorgabe in beiden Sprachen und lassen sich in OVT1 je Kunde ersetzen. Ein eigener deutscher Satz
  ohne englische Fassung hält den englischen Beleg an.
- **Konditionen** stehen auf jedem Beleg. Zahlungs- oder Lieferbedingung, die fehlen, halten an; fehlende Durchwahl, Lieferzeit und Eigentum sind Hinweise.
- **Zusammen bleiben:** Alternative mit ihrer Hauptposition; Summe, Konditionen und Schlusstext mit der letzten Position. Ein kurzer Beleg kann dadurch zwei Seiten haben.
- **PDF:** Sprachkennung, Titel, Lesereihenfolge und Verweise nur auf Adressen, die der Belegdienst selbst als E-Mail oder Internetadresse erkennt. Strukturmarken (Tagged PDF) kann die Bibliothek nicht.
- **Seitenfuß:** `Belegfuss` baut ihn aus den Feldern, in der Sprache des Belegs. Bank: gültig am Belegdatum, dann Währung, Vorbelegung der Belegart, Standard; dazu die als „immer nennen“ markierten, zusammen
  höchstens drei. Eine IBAN bricht nicht um.
- **Demobeleg:** Echt ist ein Beleg nur bei `Umgebung:Kennung=prod` und einem Mandanten, der kein Demomandant ist; alles andere trägt „DEMOBELEG“ auf jeder Seite, im Dateinamen und in den Metadaten. Das gilt auch
  für die Entwicklung ohne Kennung. Es gibt keinen Schalter. Wer weitere Daten zum Beleg erzeugt, übernimmt `Druckergebnis.Demobeleg`.
- **Gleiche Daten, gleiche Datei:** kein Erstellzeitpunkt im PDF, die Kennung ist aus dem Inhalt gerechnet. Das gilt bei gleicher Programmfassung; ein abgelegter Beleg wird deshalb nie neu erzeugt.
- **Bibliothek:** PdfPig 0.1.16 (Apache-2.0), rein verwaltet, ohne Folgepakete; Umbruch, Übertrag und Kopf macht das Modul selbst. Geprüft am 23.12.2026: PDFsharp/MigraDoc ist seit 6.5.0 AGPL-3.0 oder
  kommerziell, SkiaSharp bringt große native Bibliotheken mit, QuestPDF nennt eine eigene Lizenz (Text nicht gelesen).
- **Gemessen** (Entwicklungsrechner, Release): 200 Positionen auf 14 Seiten in 135 ms einschließlich Zurücklesen, zehn solche Belege gleichzeitig in 543 ms bei 36 MB Spitze.
- **Schriften:** `Schriften/*.ttf` stammen aus `@fontsource/ibm-plex-sans` (`node tools/belegschriften.mjs`, Test prüft die Gleichheit). Zeichen, die sie nicht haben, werden „?“ und als Hinweis gemeldet;
  in OVT1 lehnt der Server sie gleich ab.
- **Ansehen:** `TWERP_BELEGPROBEN=<Ordner>` vor `dotnet test tests/TwErp.Druck.Tests` schreibt Proben als PDF. Nach Änderungen am Layout jede Seite ansehen.

### Verkaufspreise (`preise`)

Andere Module fragen über `IPreisAuskunft.PreisAsync`; das Ergebnis trägt Preis, Herkunft, Hinweise und Rechenweg oder den Grund, warum es keinen gibt. Regeln im [Konzept](konzepte/preise.md).

| Methode | Pfad unter `/api/preise` | Antwort |
|---|---|---|
| GET | `/listen?suche=&kunde=` | seitenweise; Kundenfilter und Nummernsuche finden auch Blätter unter einer ersetzten Kundennummer (`preise.liste.sehen`) |
| GET, POST, PUT, DELETE | `/listen[/{id}]`, `/listen/nummer/{nummer}`, `…/aenderungen` | Entwurf anlegen, ändern, löschen; Freigegebenes ist unveränderlich (`preise.liste.aendern`) |
| GET | `/listen/{id}/pdf` | Preisliste als PDF über den Belegdienst (`preise.liste.sehen`): Entwurf mit Aufdruck, gültige und künftige endgültig; 400 mit `fehlend`, 409 wenn sie nicht mehr gilt. Wird nicht abgelegt |
| POST | `/listen/{id}/version` | neue Version als Entwurf |
| POST | `/listen/{id}/freigeben`, `…/zurueckziehen` | `{ version, grund? }` (`preise.liste.freigeben`) |
| POST | `/auskunft` | `{ artikel, index?, kunde?, menge, einheit, stichtag?, preismenge?, zuschnitt? }` → Preis mit Rechenweg; `zuschnitt` = `{ laengeMm, breiteMm, staerkeMm?, ausgangsdickeMm?, teileJeZuschnitt?, werkstoff?, sorte?, farbe?, oberflaeche?, dickentoleranzMm?, kante?, rezyklat? }` statt oder zu `artikel`; `ware` beschreibt den Zuschnitt für den Beleg; `beleg` zeigt Zuschläge und Mindermenge, als wäre es ein eigener Auftrag. Gibt es zu einer verlangten Angabe keine Platte, kommt kein Preis, sondern der Grund und in `vorschlag` die passende Platte |
| GET, POST | `/vereinbarungen?suche=&kunde=`, `/vereinbarungen/pruefen`, `/{id}/beenden`, `/{id}/aenderungen` | VK19; `pruefen` schreibt nichts (Anlegen, Beenden: `preise.vereinbarung.aendern`) |
| PUT, GET, POST | `/vereinbarungen/{id}`, `/{id}/freigabe`, `/{id}/freigeben`, `/{id}/zurueckgeben` | wartende ändern (`preise.vereinbarung.aendern`); Vergleich je Stufe für die Entscheidung; `{ version, grund? }` (`preise.liste.freigeben`, nie durch Beteiligte: 409) |
| GET, POST | `/sammelaenderung/auswahl`, `/vorschau[/{nummer}]`, ``, `/laeufe`, `/{id}/zuruecknehmen`, `/{id}/freigeben` | VK15, alles nur mit `preise.liste.freigeben` |
| POST | `/listen/einlesen/vorschau`, `/listen/einlesen` | CSV prüfen (Fehler je Zeile) und als Entwurf anlegen, das Original liegt im `dms` (`preise.liste.aendern`) |
| GET | `/kunden/{nummer}` | Preisabschnitt am Kunden: Blätter, Vereinbarungen (`preise.liste.sehen`) |
| GET, POST, PUT, DELETE | `/einsatz[/{id}]`, `/einsatz/{id}/aenderungen` | VK16 Materialpreise: anlegen, berichtigen (Material und Beginn stehen fest), löschen (`preise.einsatz.sehen` / `.aendern`) |
| GET, POST | `/einsatz/uebernahme`, `/einsatz/uebernahme/{id}/zuruecknehmen` | Vorschau der Altwerte, übernehmen (die gezeigten Zeilen gehen mit; weicht eine ab: 409), zurücknehmen, solange nichts geändert ist |
| GET, PUT | `/einstellung`, `/einstellung/aenderungen` | Verhalten bei abgelaufenem Kundenblatt, Freigabe durch eine zweite Person, Vorgabe der Basis, Rundungsstufe, Mindermenge, Vorwarnzeit vor dem Ablauf (Ändern: `preise.regel.aendern`) |
| GET, POST, PUT, DELETE | `/regeln[/{id}]`, `/regeln/{id}/aenderungen` | Zuschläge je Kunde und Preisgruppe (Ändern: `preise.regel.aendern`) |

- **Rang:** Vereinbarung (Kunde, Artikel, Index) → Kundenblatt → Standard. Eine Vereinbarung geht auch vor, wenn sie höher ist, und wird nicht mehr gerundet; unter ihrer kleinsten Menge gilt sie nicht.
  Bei Überschneidung gilt der spätere Beginn, dann die höhere Nummer. Verglichen wird der Tag des Bestelleingangs, Anfang und Ende einschließlich.
- **Freigabe:** Weit unter dem Standardpreis wartet eine Vereinbarung auf eine zweite Person; `IPreisAuskunft` übergeht sie solange und nennt sie als Hinweis. Die Regel steht nur in `Domain/Preisfreigabe.cs`; neue Wege zu einer Vereinbarung gehen über `Vereinbarungsdienst`.
- **Preis aus einem Beleg festhalten:** `IPreisvereinbarung.VorschlagenAsync` zeigt je Position das Ergebnis, `AnlegenAsync` legt alle oder keine an (eigene Transaktion, idempotent je Belegart, Nummer, Version
  und Position). Es gilt das Recht `preise.vereinbarung.aendern` des angemeldeten Benutzers; `ZuAsync` prüft kein Recht, das tut der Aufrufer.
- **Einsatzmaterial (VK16):** Einkaufspreise für die Kalkulation, eigene Tabelle `einsatzpreis`, eigener Vertrag `IEinsatzpreisAuskunft`. `IPreisAuskunft` liefert sie nie, auch nicht mit `Preisart.Einsatzmaterial`.
  Rang: Artikel → Werkstoff; dort Sorte, dann Form, dann der engere Dickenbereich. Je Material gilt nur die Zeile mit dem spätesten Beginn; läuft sie ab, lebt die vorige nicht auf. Passt ein genauerer
  Preis nicht (abgelaufen, nicht umrechenbar), gilt der allgemeinere mit Hinweis. Umrechnung über Gewicht, Fläche und Länge auf sechs Nachkommastellen, erst die Kosten je Los runden auf Cent.
- **Altwerte:** Wer Preise mitbringt, meldet `IEinsatzpreisVorlaeufer` an. Solange welche da und nicht übernommen sind, sagt `FuehrtAsync` nein, und der Vorläufer führt weiter; gepflegt wird immer nur an einer Stelle.
- **Neue Antwort mit Materialpreis:** Betrag hinter `preise.einsatz.sehen` oder `kalkulation.details.sehen`; Herkunft, Hinweis und Meldung nennen nie einen Betrag und dürfen deshalb in Fehlern stehen.
- **Sammeländerung:** Die Vorschau schreibt nichts. Ausführen legt je Liste eine neue Version als Entwurf an, zurücknehmen geht, bis eine davon freigegeben ist. Beginn frühestens heute, auch noch bei der Freigabe.
- **CSV:** Mehrdeutige Zahlen („1.250“) hält der Server an, bis der Benutzer sagt, was der Punkt bedeutet; nie still umdeuten. Die Spaltenzuordnung merkt sich das System je Kopfzeile.
- **Neue Antwort mit Kundenpreis:** immer hinter `preise.liste.sehen`; Preise gehören nicht in Aufgabentexte, Suchtreffer, Ereignisse oder Fehlermeldungen anderer Module.
- **Belege:** Je Position `PreisAsync`, dann `Preisergebnis.Position` mit eigener `Nr` an `BelegregelnAsync`; die Zeilen kommen fertig gerundet zurück. Bei einem Nachlass den `Positionswert` vorher ändern.
  Der Mindestauftragswert kommt vom Kunden; wer `partner.konditionen.sehen` nicht hat, darf die Zeile „Mindermengenzuschlag“ nicht sehen (der Aufrufer filtert).
- **Zuschnitt auf dem Beleg:** `Preisergebnis.Ware` nennt Material, Endmaß, Oberfläche und Kanten; `null` heißt „nicht festgelegt“ und wird nicht ersetzt.
- **Größere Menge billiger:** `Belegregeln.Mengenvorteile` ist ein interner Hinweis und gehört nie auf ein Dokument. `Belegposition.Groessere` trägt die Kandidaten dorthin; wer den Positionswert ändert, rechnet
  sie um oder leert sie.
- **Reihenfolge:** Preis → Rundung → Positionswert → Mindestpreis der Zeile → Zuschläge je Position → Warenwert → Zuschläge auf den Beleg → Mindestauftragswert (misst nur den Warenwert).

### Angebote (`angebot`)

Kosten kennt das Modul nicht: Es liest über `IKalkulationAuskunft` nur Verkaufspreise und separate Einmalkosten, und auch das nur mit `kalkulation.kalkulation.sehen`. Ein neues Feld an einer Antwort
hier darf nie aus `Herstellkosten` oder `Preisgrenze` kommen. Der Browser rechnet nicht: `/rechnen` geht denselben Weg wie das Sichern. Regeln im [Konzept](konzepte/angebot.md).

| Methode | Pfad unter `/api/angebot` | Antwort |
|---|---|---|
| GET | `/angebote?suche=&status=&anfrage=&kunde=&faellig=&bei=` | seitenweise, je Version eine Zeile; ohne `status` nur laufende; `faellig` (`Ueberfaellig`, `Heute`, `Woche`) nach „gültig bis“ ausgegebener und versendeter Versionen, `bei` = Betreuer oder `-`; `nachfassen` (`Offen`, `Faellig`, `NichtVersendet`, `Abgelaufen`, `Freigabe`) für VA25 (`angebot.angebot.sehen`) |
| POST | `/angebote` | `{ anfrage, trotzdem? }` → Entwurf aus der Mappe; 409 mit `angebot`, wenn schon eines läuft. Ohne Anfrage `{ partner? oder kunde?, positionen?, kalkulation? }` mit Positionen wie beim Sichern (`angebot.angebot.anlegen`); 409 mit `warnungen`, wenn die Kalkulation schon angeboten ist oder zu einer offenen Anfrage gehört |
| GET, POST | `/kalkulationen/{nummer}/ziele?partner=`, `/angebote/{id}/kalkulation` | Kunde der Kalkulation und seine Entwürfe oder `grund`, warum sie sich nicht anbieten lässt; `{ version, kalkulation }` hängt sie an (beides zusätzlich `kalkulation.kalkulation.sehen`) |
| POST | `/angebote/{id}/kopie/vorschau`, `/kopie` | was übernommen wird, mit altem und neuem Preis und `schluessel`; mit ihm anlegen. Derselbe Schlüssel legt nur einmal an |
| GET | `/angebote/{id}`, `/angebote/nummer/{nummer}?version=`, `…/aenderungen` | ohne Version die neueste, die nicht verworfen ist |
| PUT, POST | `/angebote/{id}`, `/{id}/rechnen` | Entwurf sichern oder nur rechnen. Preis null = kalkuliert, Nachlass in %, Kopf- und Fußtext null = Textbaustein, `sprache` de oder en (`angebot.angebot.aendern`; Preis, Nachlass, freie Position: `angebot.preis.aendern`) |
| POST | `/angebote/{id}/kundendaten`, `/preise`, `/anfrageposition`, `/positionen/{pid}/neue-kalkulation` | Angaben neu holen, jeweils `{ version, … }`; `kundendaten` mit `partner` ordnet einen Kunden zu; `preise` holt Listenpreise, Zuschläge und Mindestauftragswert von heute |
| POST | `/angebote/{id}/version`, `/verwerfen` | neuer Entwurf als Kopie, mit `neueKalkulation` gleich auf der geltenden Fassung; Entwurf mit Grund beenden |
| GET, POST | `/angebote/{id}/vorschau`, `/ausgeben`, `/versendet` | PDF mit Aufdruck; PDF ablegen und Version festschreiben; Weg und Empfänger melden, löst frühere Versionen ab (`angebot.angebot.ausgeben`) |
| POST | `/angebote/{id}/freigabe/anfordern`, `/freigabe/entscheiden` | `{ version, grund? }` und `{ version, freigeben, grund? }`; Zurückgeben braucht den Grund (`angebot.angebot.freigeben`) |
| POST | `/angebote/{id}/nachfassen` | `{ version, text, wieder? }`: Notiz und nächster Termin (`angebot.angebot.abschliessen`, ebenso die nächsten drei Zeilen) |
| GET, POST | `/angebote/{id}/annahme` | Warnungen lesen; Bestellung mit Positionen, Mengen, Bestellnummer und -datum. Ungesehene Warnungen → 400 am Feld `entscheidung`; Warnungen mit `nurBestaetigen` brauchen keinen Grund. `restOffen: true` lässt den Rest ohne Grund offen; dann nimmt derselbe Weg die nächste Bestellung an |
| POST | `/angebote/{id}/annahme/pruefen` | `{ positionen: [{ position, menge }] }` → Preis und Wert je Position für genau diese Mengen, Bestellwert, Mindermenge, Warnungen, `vorschlag` (größere Menge, die insgesamt weniger kostet); ändert nichts |
| POST | `/angebote/{id}/absage`, `/oeffnen` | Grund aus `GET /absagegruende`, ohne `positionen` das ganze Angebot; Bestellung oder Absage zurücknehmen |
| GET, POST | `/angebote/{id}/vereinbarung` | bestellte Preise als Preisvereinbarung vorschlagen und anlegen (zusätzlich `preise.vereinbarung.aendern`) |
| GET, PUT | `/einstellung` | Seite OVA2: Gültigkeit, Endbetrag, Freigabegrenzen, Vier-Augen, Fristen zum Nachfassen (`angebot.einstellung.aendern`) |

- **Freigabe:** `Freigaberegel` nennt die Gründe, `Freigabedienst` vergleicht mit dem freigegebenen Stand. Ausgeben antwortet ohne nötige Freigabe 409. Die Preisgrenze steht in keiner Antwort; ohne
  `kalkulation.preisgrenze.sehen` heißt der Grund „Preisabweichung“. Ein neuer Freigabegrund gehört in die Regel, nie in die Oberfläche.
- **Vertrag `IAngebotAnnahme`** (`TwErp.Angebot.Contracts`): Das Auftragsmodul nimmt über denselben Weg an wie VA22. Er prüft die Rechte des angemeldeten Benutzers, ohne Mensch `KeinRecht`; dieselbe Bestellnummer
  mit denselben Positionen liefert `Vorhanden`. Ereignisse `angebot.angebot.versendet`, `.angenommen`, `.abgesagt`, `.geoeffnet`.
- **Stand von damals:** Der Entwurf fragt die Positionsangaben bei jedem Lesen neu, Ausgeben schreibt sie als `position.angaben` (jsonb) fest. Alte Angebote ohne diesen Stand zeigen die Zeilen, die damals galten.
- **Hinweise:** `Fehlt` hält das Ausgeben an und trägt ein `sprungziel` (`#/t/MM02?artikel=…&feld=…`); `Warnung` und `Information` halten nicht an.
- **Zuschnitt und Lagerartikel:** Position mit `art` `Zuschnitt` (`werkstoff`, `sorte`, `farbe`, `rezyklat`, `laengeMm`, `breiteMm`, `staerkeMm`, `ausgangsdickeMm`, `dickentoleranzMm`, `masstoleranzMm`, `kante`, `oberflaeche`; Menge = Zuschnitte)
  oder `Artikel` (`artikel`, nur bei neuen Positionen). Den Preis liefert `IPreisAuskunft`; sein Stand liegt je Mengenzeile als `preisstand` (jsonb). Neu gefragt wird nur bei anderer Ware oder Menge und über `/preise`, sonst bleibt der gespeicherte Preis.
- **Zuschläge** und das Auffüllen auf den Mindestauftragswert kommen aus `BelegregelnAsync` und stehen als `zuschlaege` (jsonb) am Angebot; ihr Betrag steckt in `netto`. Bei Staffeln gibt es keine Summe, dann steht die Regel als Satz da.
- **Zählweise:** `zaehlweise` `Alternative` oder `Optional`, `zu` ist die Stelle der Hauptposition in der Eingabe. Beide zählen weder in Summe noch Zuschläge; Einmalkosten zählen wie ihre Position.
- **Nur für den Vertrieb:** `mengen[].herkunft` und `mengen[].vorschlag` brauchen `preise.liste.sehen`, der Vorschlag auch das Änderungsrecht. Der Beleg entsteht ohne sie; ein Test liest das PDF.
- **Abweichung vom Artikel** erscheint nur, wenn der Artikel selbst einen Wert hat; „Vom Artikel übernehmen“ leert den Wert der Position.

### Aufträge (`auftrag`)

Einstieg `Auftragsdienst` (anlegen, übernehmen), `Auftragspreise` (Preis je Position), `Termindienst`, `Auftragspruefung` („Offen vor der Bestätigung“). Der Browser rechnet nicht: `/rechnen` geht denselben Weg wie das
Sichern. Kosten, Zuschlagssätze und Preisgrenzen kennt das Modul nicht. Regeln im [Konzept](konzepte/auftrag.md).

| Methode | Pfad unter `/api/auftrag` | Antwort |
|---|---|---|
| GET | `/auftraege?suche=&status=&wartetAuf=&meine=&kunde=&von=&bis=` | seitenweise; ohne `status` nur laufende; `von` und `bis` meinen den Eingang; `aehnlich` siehe [Suche](#so-baut-man-eine-liste) |
| POST | `/auftraege` | `{ angebot, doppelgrund?, angebotsbestellung? }` übernimmt eine Bestellung zum Angebot (ohne Nummer die erste ohne Auftrag), 409 mit `auftrag`, wenn es schon einen gibt; sonst `{ partner, bestellart, bestellnummer, positionen, … }` (`auftrag.auftrag.anlegen`) |
| POST | `/auftraege/rechnen` | wie Anlegen, speichert nichts; Bestellnummer und Besteller dürfen noch fehlen |
| GET, PUT, DELETE | `/auftraege/{nummer}`, POST `/{nummer}/rechnen` | lesen, sichern, rechnen; Löschen nur vor der Bestätigung, ohne Dokumente und mit `?version=` (`auftrag.auftrag.aendern`; Preis von Hand `auftrag.preis.aendern`) |
| POST | `/auftraege/{nummer}/termine` | `{ zusagen: [{ position, version, termin, materialeingang?, grund? }] }`; `version` ist die der Einteilung (`auftrag.termin.zusagen`) |
| POST | `/auftraege/{nummer}/freigeben`, `/freigabe/zurueck`, `/freigabe/vorlegen` | zweite Person; zurückgeben mit `grund`; der Vertrieb legt erneut vor |
| POST | `/auftraege/{nummer}/bestaetigen`, `/versendet` | PDF ablegen und festschreiben, 400 mit `fehlend`; schriftlich bestellt nur mit `entspricht: true`; Weg und Empfänger melden |
| POST, DELETE | `/auftraege/{nummer}/abgleich`, `/abweichungen`, `/abweichungen/{id}?version=` | „Bestellung entspricht“; `{ version, position?, merkmal, laut?, zahl?, je?, entscheidung, grund? }`, Weggelassenes bleibt; entfernen (`auftrag.auftrag.aendern`) |
| POST | `/auftraege/{nummer}/klaerung` | `{ position, art, version, erledigt?, tag?, menge?, tage?, vermerk?, antwort? }`; `version` ist die des Punkts, 0 = neu (technisch `auftrag.klaerung.bearbeiten`, sonst `auftrag.auftrag.aendern`) |
| GET, POST | `/auftraege/{nummer}/artikelvorschlaege?position=&artikel=`, `/artikel` | passende Artikel mit Unterschieden; zuordnen oder auf den Nachfolger umstellen, bei Unterschieden nur mit `grund` |
| GET | `/auftraege/{nummer}/vorschau`, `/aenderungen` | PDF mit Aufdruck; Protokoll |
| POST, PUT | `/auftraege/{nummer}/aenderung/rechnen`, `/aenderung` | Änderung eines bestätigten Auftrags rechnen oder als Antrag sichern: `{ version, ausloeser, grund?, positionen: [{ id, menge?, preis?, … }] }`, je Position nur Geändertes, `storno` oder `neu` (`auftrag.auftrag.aendern`; Preis `auftrag.preis.aendern`) |
| POST | `/auftraege/{nummer}/aenderung/stand`, `/freigeben`, `/verwerfen`, `/bestaetigen`; GET `/vorschau` | Stand und Termine der Arbeitsvorbereitung (`auftrag.termin.zusagen`); zweite Person; neue Version ausgeben, mit Storno nur mit `auftrag.auftrag.stornieren` |
| POST | `/auftraege/{nummer}/halt` | `{ version, halt, grund?, position? }` (`auftrag.auftrag.aendern`) |
| POST | `/auftraege/{nummer}/lieferung`, `/lieferung/{id}/zurueck` | `{ datum, lieferschein, vermerk?, zeilen: [{ position, menge }] }`; Rücknahme mit `grund` (`auftrag.lieferung.melden`) |
| GET, POST | `/pruefliste` | bestätigte Positionen mit neuer Sperre oder Vorgabe; Entscheidung je Zeile |
| GET | `/termine?zeitraum=&kunde=&meine=&suche=`, `/termine/rueckstand` | VA06: bestätigte offene Teillieferungen, seitenweise; `zeitraum` `Ueberfaellig`, `DieseWoche`, `NaechsteWoche` (ohne Angabe) oder `Alle`; Rückstand gesamt und je Kunde, Termintreue |
| GET | `/kunden/{partner}`, `/kunden/{partner}/zuletzt` | Karte „Aufträge“ am Kunden; zuletzt bestellte Teile ohne Preis (`auftrag.auftrag.anlegen`) |
| GET | `/auftraege/{nummer}/vorlage?position=` | Wiederholteil: `{ auftrag, eingang, neu, hinweise, preishinweise }`, gerechnet wie ein neuer Auftrag, nichts gesichert (`auftrag.auftrag.anlegen`); beim Anlegen nennt `vorlage` den früheren Auftrag |
| GET | `/angebote`, `/angebote/{nummer}`, `/bestellnummer?partner=&nummer=&auftrag=`, `/terminlast`, `/stamm` | angenommene Angebote ohne Auftrag; Stand eines Angebots; dieselbe Bestellnummer in anderen Aufträgen; Zusagen je Woche; Einheiten |
| GET | `/rahmen?partner=` | woraus sich gerade abrufen lässt: bestätigt, nicht abgelaufen, mit Rest, je Ware eine Zeile, höchstens 200 |
| POST | `/auftraege/{nummer}/verlaengern` | `{ version, bis, grund? }`: neues Ende der Laufzeit samt nächster Fassung der Auftragsbestätigung (`auftrag.auftrag.bestaetigen`) |
| GET, PUT | `/einstellung` | Seite OVA1: übliche Lieferzeiten, wer zusagt, Endbetrag, Freigabegrenzen (nur mit Preisrecht; `auftrag.einstellung.aendern`) |

- **Rahmen und Abruf:** `art: "Rahmen"` mit `laufzeitVon`, `laufzeitBis`, `mindermengeJeAbruf` und `positionen[].mindestabruf` legt einen Rahmen an; `{ rahmen, rahmenposition?, abrufnummer?, abrufgrund?, positionen: [{ menge, wunschtermin }] }`
  einen Abruf, alles Fehlende kommt aus dem Rahmen. Fachregeln in `Rahmenregel`, Laden und Prüfen in `Rahmendienst`. Der Rest steht in keiner Spalte. Wer Mengen von Abrufen ändert, nimmt vorher die Sperre „rahmen“, und zwar immer als letzte;
  sonst verklemmen sich zwei Anfragen.
- **Eine Regel für Staffel und Mehrmenge:** Sie steht im Modul Angebot. Der Auftrag fragt `IAngebotAuskunft` und rechnet nichts nach.
- **Stichtag** ist der Bestelleingang (`eingang`). Ein Preis bleibt stehen, bis sich Kunde, Ware, Menge oder Eingang ändert; verglichen wird `Preisstand.Frage`.
- **Zwei Bearbeiter:** Zusagen ändern die Version der Einteilung, nicht die des Auftrags. Vertrieb und Arbeitsvorbereitung stören sich deshalb nicht.
- **Zusage liest den Kalender vor der Transaktion**, weil der Betriebskalender eine eigene Verbindung öffnet.
- **Ohne `auftrag.preis.sehen`** fehlen alle Felder aus `Preisfelder.Alle` und die Dokumente. Ein neues Feld, das einen Preis verrät, gehört in diese Liste.
  Bei den Abweichungen entfernt der Filter ganze Zeilen (Preis, Zahlungsbedingung, Sonstiges), weil schon das Merkmal etwas verrät.
- **Grenzen in Euro** gelten nur für Beträge in Euro. In fremder Währung braucht ein Preis ohne Vergleich immer eine zweite Person, im Auftrag wie im Angebot.
- **„Bestellung entspricht“** gilt für den Stand, den der Bearbeiter gesehen hat (`Abgleichpruefsumme`); eine Änderung an Preis, Menge, Bedingungen oder Anschrift hebt es auf.
- **Freigabe:** Eine Regel und eine Prüfsumme, vor der Bestätigung wie bei jeder Änderung. Neue Regeln gehören in `Freigaberegel.Gruende`, neue Angaben zu Teil, Preis oder Bedingung in `AuftragEintrag.Freigabepruefsumme`; sonst gilt eine
  alte Freigabe für ein anderes Geschäft. Die Änderung gibt zusätzlich den bestätigten Stand mit (`Auftragsdienst.Freigabefall`): Entschiedenes fragt niemand noch einmal, gemessen wird an `position.vereinbart`. Diesen Preis setzen nur die
  erste Bestätigung und eine neue Position.
- **Werkstoffe** vergleicht nur `Artikelvergleich.GleicherWerkstoff`, und zwar genau. Kein `Contains`: PA6 steckt in PA66.
- **Überfällig, Verzug, Termintreue** stehen in `Rueckstandsregel` und `Termindienst.StichtagAsync`/`VerzugAsync`; nirgends sonst mit `< heute` vergleichen. Viele Tage zählt `IBetriebskalender.ArbeitstageNachAsync` mit einer Abfrage.
- **Terminaufgaben:** `Terminwaechter` entscheidet für beide Automatiken zugleich, wer dran ist. Eine dritte Stelle gehört dorthin, sonst gibt es Doppelte.
- **Aufgaben** zu Klärung, Bestätigung und Freigabe entstehen aus drei `IAufgabenquelle` in `Auftragsaufgaben`, auch für Änderung und Storno. Ihr Text nennt nie einen Preis. `Aufgabensoll.Titel` nennt den Anlass („Termin zusagen“, „Storno bestätigen“), `Bedarf` den frühesten
  Wunschtermin; nach ihm, sonst nach der Frist, ordnet SBWP; eine überschrittene Frist geht vor.
- **Bestätigt heißt fest:** Der Auftrag ändert sich erst mit `/aenderung/bestaetigen`, in einer Transaktion mit der neuen Version des Belegs. Der Antrag speichert seine Werte getrennt (`aenderungsantrag.werte`);
  `Auftragsdienst.Anwenden` legt sie über eine frisch geladene Kopie, nie über den verfolgten Auftrag.
- **Status** folgt aus Einteilungen und Lieferungen (`Lieferstand`), nie von Hand setzen.

### Lizenzhinweise

`THIRD-PARTY-NOTICES.txt` nennt jedes ausgelieferte Paket Dritter mit Fassung und Text und liegt im Programmordner. Die Datei entsteht mit `npm run lizenzen` (veröffentlicht dafür beide Pakete); von Hand
ändert sie niemand. Texte kommen aus den Paketen selbst; wo eines keinen mitbringt, und für die Teile der nativen Programme, steht die Quelle in `tools/lizenzquellen.mjs`, der Text in `lizenzen/texte`.

- **Neues Paket oder neue Fassung:** `npm run lizenzen`. Bis dahin sind `tools/lizenzen.test.mjs` (Oberfläche, verwiesene NuGet-Pakete), `freigabe.ps1` und `release.yml` (fertiges Paket, auch mittelbare) rot.
- **Neue Fassung von PDFium, Tesseract oder EF Core:** Stände in `tools/lizenzquellen.mjs` nachführen, `node tools/lizenzen.mjs holen`, dann `npm run lizenzen`. Bei PDFium stehen sie in der Datei `DEPS` des Zweigs.
- GPL, AGPL, LGPL und ähnliche Lizenzen lehnt das Skript ab.

### Modul Partner (`partner`)

Entscheidungen: [Konzept Geschäftspartner](konzepte/partner.md). Ein Satz je Firma; Rollen (Kunde, Lieferant, Fremdbearbeiter, Spediteur) kommen dazu, die Nummer bleibt.
Kopf und Rollen sichern gemeinsam mit der Version des Partners. Adressen, Ansprechpartner, Sperren und Vorgaben haben eigene Versionen und sichern sofort; die Antwort ist immer der ganze Partner.

**Kunde an einem Beleg:** Text und Partnernummer nebeneinander (`Kunde`, `Partner`). `<Kundenname onChange={(e, partner) => …} />` (für Lieferanten mit `rolle`) schlägt Kurznamen vor und liefert die Nummer dazu, Freitext bleibt; darunter zeigt
`<Partnermarke nummer text artikel />` Nummer, Sperre und „kein Regenerat“. Im Server prüft jede Erfassung mit `Partnerangabe.PruefenAsync` (Kern): `partner` fehlt = bleibt bei gleichem Text, leer = nur Text, Nummer = muss
es geben und wählbar sein, der Text wird ihr Kurzname. Eine unveränderte Nummer bleibt samt altem Text, auch wenn der Partner inzwischen gesperrt ist.

**Partner in einem Beleg wählen:** `<Partnerwahl id label rolle value onChange />` (`components/partner/Partnerwahl.tsx`). Wert ist immer die Partnernummer oder leer; getippter Text
allein ist keine Wahl. Suche am Server, Schnellanlage ohne Seitenwechsel, Name zur gespeicherten Nummer holt der Baustein selbst. Im Server über `IKundenAuskunft` bzw. `ILieferantenAuskunft`
(optional auflösen): `LesenAsync` liefert alles zum Vorbelegen und löst ersetzte Sätze auf (`ErsetztFuer`), `PruefeAsync(nummer, Vorhaben)` die Wirkung der Sperren (Frei, Warnung, Gesperrt).

**Regenerat für einen Kunden** immer über `IKundenRezyklatpruefung`, nie selbst einen `Abnehmer` bauen: nur so gilt überall dieselbe Regel (Artikel vor Lieferadresse vor Kunde).

**Partner in eigenen Daten:** `IPartnerbezug` (Kern, `Objekte/Partnerbezug.cs`) implementieren; dann schützt `VerwendungAsync` vor dem Löschen, und BP09 ordnet zu. Sätze mit `IPartnertraeger` (`Kernel.Data`) erben Zuordnen und
Zurücknehmen von `Partnerzuordnungen`. Die Kalkulation führt die Nummer in einer eigenen Tabelle (`kalkulation.partnerzuordnung`, je Nummer und Name; Kunden und Lieferanten von Fremdarbeitsgängen), damit freigegebene Versionen unberührt bleiben.

**Kunde + Zeichnung:** Mit Partnernummer ist sie der Schlüssel, sonst der Name (zwei eindeutige Teilindizes); gesperrte Artikel mit „Ersetzt durch“ zählen nicht. Gesucht wird immer über `Partnerbezug.FindeAsync` (Material), nie
über `KundeSchluessel` allein. Nennt eine Anfrage nur den Namen, trägt der neue Vorartikel die Nummer, wenn dieser Name schon eindeutig zugeordnet oder genau ein Kurzname ist (Automatik `material.kunde.zuordnen`).

**Zuordnen (BP09)** läuft über alle Module nacheinander, je Mandant ein Lauf gleichzeitig; scheitert ein Modul, nimmt der Lauf die übrigen zurück. **Einlesen (BP08)** rechnet Vorschau und Ausführung mit derselben Auswertung
(`Domain/Import`), hält dazwischen nichts fest und legt in einer Transaktion an.

**Neue Kundenvorgabe:** eine Zeile in `Domain/Vorgaben.cs` (Art im Vertrag, Werte, Prüfpunkt). `Automatisch` erst auf `true`, wenn ein Modul sie wirklich prüft; bis dahin steht „wirkt noch nicht automatisch“ dabei.

**Personenbezogenes:** Kontaktfelder hängen am Feldrecht `partner.ansprechpartner.sehen`, auch im Protokoll und in der Suche. Anonymisieren leert den Satz und seine Werte in `partner.aenderung`; in
Sicherungen und in abgelegten Dokumenten bleiben sie stehen.

| Methode | Pfad | Antwort |
|---|---|---|
| GET | `/api/partner/stamm` | Länder, Sprachen, Währungen, Steuerfälle, Verfahren, Sperren, Vorgaben mit Werten und Prüfpunkt (ohne Datenbank) |
| GET | `/api/partner?suche=&rolle=&status=&betreuer=&gesperrte=` | seitenweise; Suche in Nummer, Name, PLZ, Ort, mit Feldrecht auch Person, Telefon, E-Mail bzw. USt-IdNr., Buchungsnummern; gesperrte Stammsätze nur mit `gesperrte=true` oder `nummern` |
| POST | `/api/partner` | `{ name, rollen?, ort?, telefon?, eMail?, ansprechpartner?, land?, ustIdNr?, dublettengrund? }`; ohne Rolle Interessent, „12345 Ort“ wird getrennt |
| POST | `/api/partner/dubletten` | Hinweis mit `stufe` (`Moeglich`, `Wahrscheinlich`, `Sicher`) und `gruende`; nur gleiche USt-IdNr. verlangt beim Sichern `dublettengrund` |
| GET, PUT, DELETE | `/api/partner/{id}`, `/api/partner/nummer/{nummer}`, `…/aenderungen` | PUT mit `rollen` = ganzer neuer Stand; aktive Rollen lassen sich nicht entfernen; Löschen nur ohne aktive Rolle und ohne Verwendung, sonst 409 |
| POST | `/api/partner/{id}/rollen/{rolle}/aktivieren` | 400 nennt, was fehlt |
| POST, PUT | `/api/partner/{id}/adressen[/{id}]`, `…/ansprechpartner[/{id}]`, `…/ansprechpartner/{id}/anonymisieren` | je Adressart eine Vorgabe, je Beleg ein Empfänger; Anonymisieren mit `partner.stamm.loeschen` |
| POST | `/api/partner/{id}/sperren`, `…/sperren/{id}/aufheben` | `{ art, sperrgrund, sperrtext?, bis?, ersetztDurch? }` / `{ version, grund }`; Recht `partner.sperre.setzen` |
| POST, PUT, GET | `/api/partner/{id}/vorgaben[/{id}]`, `…/vorgaben/{id}/entfernen`, `…/vorgaben/wirksam?lieferadresse=&artikel=&stichtag=` | `{ art, wert, zusatz?, lieferadresse? oder artikel?, gueltigAb?, quelle? }`; Regenerat erlauben nur mit `quelle`; Entfernen mit `grund` |
| GET | `/api/partner/rezyklat/pruefung?kunde=&charge=\|artikel=&lieferadresse=` | `{ zulaessig, begruendung, vorgabe { herkunft }, hinweis }`; verlangt zusätzlich `material.rezyklat.pruefen` |
| GET | `/api/partner/hinweise?nummer=&artikel=` | `{ nummer, kurzname, meldungen[{ art, warnung, text }] }`: Ersetzung, Sperre, „kein Regenerat“ (mit Artikel gleich geprüft); 204 ohne solchen Kunden |
| GET | `/api/partner/zuordnung` | BP09: `gruppen[{ texte[{ text, fundstellen }], vorschlaege[{ nummer, grund, eindeutig }] }]`; Recht `partner.zuordnung.ausfuehren` |
| POST | `/api/partner/zuordnung/vorschau`, `/api/partner/zuordnung` | `{ zeilen[{ text, bezug, partner }] }`; Vorschau nennt je Zeile Fundstellen und `konflikte`; Ausführen ordnet zu, was ohne Konflikt ist, der Rest steht in `offen` |
| GET, POST | `/api/partner/zuordnung/laeufe[/{id}/zuruecknehmen]` | die letzten 50 Läufe; Zurücknehmen mit `version`, spätere Handänderungen bleiben |
| POST | `/api/material/artikel/{id}/ersetzen` | `{ durch, grund?, version }`: sperrt diesen Artikel und verweist auf den gültigen mit derselben Zeichnung; Recht `material.artikel.aendern` |
| GET | `/api/partner/import/stamm`, `…/vorlage`, `…/laeufe` | Felder und Zeichensätze, leere CSV-Vorlage (ohne Datenbank), die letzten 20 Importe; Recht `partner.import.ausfuehren`, ab Werk nur Administrator |
| POST | `/api/partner/import/vorschau`, `/api/partner/import` | `{ dateiname, inhalt (Base64), zeichensatz?, mitKopf?, spalten?, rolle, aktivWennVollstaendig, anlegen[], alleAnlegen, fehlerAuslassen, erwartet? }`; höchstens 10 MB und 10.000 Zeilen; ganz oder gar nicht, weicht `erwartet` ab 409 |
| GET, PUT | `/api/kalkulation/partnerbezug?nummern=`, `/api/kalkulation/partnerbezug/{nummer}` | Partner zum Kunden der neuesten Version; PUT `{ partner }` nach dem Sichern, ohne Angabe aus Anfrage oder Artikel |
| GET, POST, PUT, DELETE | `/api/partner/bedingungen[/{id}]`, `…/aenderungen` | Zahlungs- und Lieferbedingungen (OBB8), je Art eine Vorgabe |

### Qualität (`/api/qualitaet`)

Was eine Reklamation an Teil, Index, Charge und Menge nennt, steht nur am Befund. Die Menge in Klärung bucht `fertigung`; ein Entscheid, den sie ablehnt, wird nicht gespeichert.
Partner und Kosten lässt der Server ohne Feldrecht weg. `schluessel` beim Melden und Entscheiden macht doppeltes Senden unschädlich.

| Methode | Pfad | Antwort |
|---|---|---|
| GET, POST | `/befunde?zustand=&herkunft=&fehlerart=&fertigungsauftrag=&suche=` | seitenweise mit `zahlen` je Zustand; POST meldet, mit `richtung` und `partner` entsteht die Reklamation gleich mit |
| GET, PUT | `/befunde/{nummer}`, `…/aenderungen`, `…/sperrkarte.pdf` | Befund mit Entscheiden und dem, was der Benutzer darf |
| POST | `/befunde/{nummer}/entscheide`, `…/entscheide/{id}/freigabe`, `…/entscheide/{id}/buchen` | entscheiden, Sonderfreigabe erteilen oder ablehnen, einen nur vermerkten Entscheid nachbuchen |
| PUT, POST | `/befunde/{nummer}/sperre`, `…/sperrmenge`, `…/reklamation` | Auftrag oder Charge sperren und freigeben, Stück in Klärung nehmen, reklamieren |
| GET, PUT | `/reklamationen[/{nummer}]`, `…/aenderungen`, `…/bericht.pdf` | `bericht.pdf` ist der Entwurf |
| POST | `/reklamationen/{nummer}/abschluss`, `…/oeffnen`, `…/bericht` | 409 nennt, was zum Abschluss fehlt; `bericht` legt eine neue Version im `dms` ab |
| POST, PUT | `/reklamationen/{nummer}/massnahmen[/{nr}]`, `…/erledigt`, `…/entfallen`, `…/wirksamkeit` | Maßnahme mit Person, Frist und Prüftag |
| GET | `/massnahmen`, `/personen`, `/fehlerwahl`, `/fertigungsauftraege/{nummer}` | Listen und Auswahl für die Masken |
| GET, PUT | `/einstellung`, `/fehlerarten[/{schluessel}]` | `OQM1`; Gründe werden gesperrt, nie gelöscht |

Demodaten Mandant 900: ein entschiedener Ausschuss an 4000001, ein offener Lagerfund, eine beantragte Sonderfreigabe, eine Reklamation vom Kunden mit drei Maßnahmen.

### Datenbanktests

`tests/TwErp.Datenbank.Tests` startet den Host gegen die lokale Datenbank. Verbindung: Umgebungsvariable
`TWERP_TEST_DB` oder das User Secret des Hosts. Fehlt beides (CI), werden die Tests übersprungen.
Jede Testklasse startet einen eigenen Host, der alle Migrationen anwendet und die Demodaten anlegt. Der größte Teil der Rechenzeit ist Übersetzen, denn jeder Host übersetzt seine Abfragen
neu; `datenbank.runsettings` schaltet dafür das Optimieren ab und teilt die Speicherbereinigung auf. Das gilt bei jedem `dotnet test` von selbst.
Da die Rolle `twerp` keine Datenbanken anlegen darf, isoliert jeder Testlauf seine Daten über ein
Schemapräfix (`t_<8 hex>_kern`, `t_<8 hex>_kalkulation`, `t_<8 hex>_ressourcen`) und löscht diese Schemas danach. Nach einem
abgebrochenen Lauf übrig gebliebene Schemas: `select nspname from pg_namespace where nspname ~ '^t_[0-9a-f]{8}_'`.

**Wo die Zeit bleibt (gemessen Welle 16).** Rund sechzig Testhosts starten nacheinander und nebeneinander in einem Prozess. Vom Prozessor gingen 283 von 394 Sekunden ins Übersetzen von Code, kaum etwas in die Migrationen.
Zwölf Klassen mit 107 Tests, derselbe Rechner, je Lauf nur eine Änderung:

| Änderung | Dauer |
|---|---|
| Ausgangsstand | 135 s |
| Schemas aus einer Vorlage kopieren statt migrieren | 111 s |
| Speicherbereinigung in vier Bereichen (`gcServer`) | 106 s |
| ohne Optimieren (`JITMinOpts`) | 93 s |
| beides zusammen (**übernommen**) | 70 s |

Verworfen:

- **Vorlage:** zusammen mit den Laufzeiteinstellungen kein Gewinn mehr (454 s gegen 437 s im ganzen Lauf). Außerdem veränderte die Kopie Zeilenumbrüche. Die Klassen gehen deshalb
  weiter alle den echten Weg über die Migrationen.
- **`synchronous_commit=off`:** kein messbarer Unterschied (104 s gegen 105 s).

Der ganze Lauf der Datenbanktests, allein auf demselben Rechner: vorher 12 min 25 s (607 Tests), danach 7 min 1 s (631 Tests).

**Speicher.** Der Testprozess wächst weiterhin auf über 5 GB. Zwei Annahmen sind geprüft:

- EF Core hält Modelle beendeter Hosts nicht fest. Ein Aufräumer dafür änderte nichts und ist wieder draußen.
- Fest bleibt das Gerüst jedes Hosts: Die Ratenbegrenzung von ASP.NET Core legt je Host einen Zeitgeber an und beendet ihn nie (`System.Threading.RateLimiting`). Im Betrieb gibt es einen
  Host je Prozess, dort ist das ohne Belang. Von außen ist es nicht mit wenig Aufwand zu lösen; wie viel davon auf das Gerüst entfällt, ist nicht gemessen.

Auf GitHub verteilt sich der Lauf auf vier Prozesse mit je einem Viertel der Tests.

### Gezielt testen und schwere Läufe sperren

`dotnet test` mit leerem oder falschem Projektpfad startet alle Tests. Deshalb für einzelne Projekte:

```powershell
node tools-dotnet/testen.mjs Preise --filter "FullyQualifiedName~Zuschnitt"   # Projekt ohne TwErp. und .Tests
```

Ein fehlendes oder unbekanntes Projekt, ein leerer Filter und ein Filter ohne Treffer sind Fehler. Weitere Angaben gehen an `dotnet test`.

Datenbanktests, E2E und Lasttests mehrerer Arbeitskopien dürfen nicht gleichzeitig laufen. Die Sperre ist der Ordner `<Hauptkopie>-wt/.db-test` mit der Datei `wer`:

```powershell
$env:TW_SPERRE_WARTEN = 900                                                    # Sekunden; ohne Angabe wird nicht gewartet
node tools-dotnet/sperre.mjs <paket> node tools-dotnet/testen.mjs Datenbank
```

- Das Skript gibt die Sperre nach dem Befehl frei, auch bei rotem Lauf und nach Strg+C, und reicht dessen Endwert weiter. Endwert 75: belegt.
- `wer` nennt Paket, Uhrzeit und Prozessnummern. Nur wenn keiner dieser Prozesse mehr lebt, gilt die Sperre als verwaist und wird übernommen. Eine von Hand oder
  von einem anderen Skript angelegte bleibt immer stehen, auch wenn sie eine Nummer nennt; darüber entscheidet, wer sie angelegt hat. Wer wartet, bekommt das gemeldet.
- Eigene Skripte (Release, Abnahme) starten ihren schweren Teil am besten über `sperre.mjs`. Wer den Ordner selbst anlegt, prüft vor dem Löschen, dass in `wer` noch der eigene Eintrag steht.

## Testversion bauen

Portables ZIP zum Ansehen auf einem Windows-Rechner ohne .NET, ohne PostgreSQL und ohne Adminrechte:

```powershell
powershell -ExecutionPolicy Bypass -File tools-dotnet/testversion.ps1          # -OhneWebBuild: vorhandenes wwwroot nutzen
# Ergebnis: artifacts/testversion/TW-ERP-Testversion-<Version>-win-x64.zip (rund 90 MB)
```

Das Skript baut die Oberfläche (npm), veröffentlicht den Host self-contained (`win-x64`, Release, ohne
pdb), kopiert die PostgreSQL-Laufzeit aus `C:\Program Files\PostgreSQL\18` (nur `bin`, `lib`, `share`
ohne Doku, Stack Builder, Import-Bibliotheken; Parameter `-PostgresPfad`) samt Lizenzdateien und
VC++-Laufzeit-DLLs und legt die Vorlagen aus `tools-dotnet/testversion/` dazu (Startskripte, LIESMICH.txt).

Ablauf beim Nutzer („TW-ERP starten.cmd“ → `skripte/start.ps1`): beim ersten Start `initdb` nach
`daten\pg` (Superuser `twerp`, scram-sha-256, Zufallspasswort, nur `localhost`), Datenbank `twerp`;
dann `pg_ctl start` (Port ab 55432), Host in Umgebung `Production` (Port ab 5080, Ausgabe nach
`daten\logs\twerp.log`), Browser. Verbindung und `Datenbank:MigrationBeimStart`/`DemoBeimStart`
stehen in `programm\appsettings.Local.json`; die liest der Host optional aus seinem Programmordner
(`AppContext.BaseDirectory`, gilt auch lokal in der Entwicklung, gitignored). Fenster schließen oder
Strg+C stoppt Host und PostgreSQL (`pg_ctl stop -m fast`); „TW-ERP beenden.cmd“ räumt notfalls auf,
„Demodaten zurücksetzen.cmd“ ruft `POST /api/system/demo/zuruecksetzen`.

## CI

- `.github/workflows/ci.yml` bei Push und Pull Request: Job `dotnet` (Restore, Format, Build,
  Tests mit Coverage-Artefakt, Schwachstellen) und Job `web` (Typen, Lint, Kontrast, Unit-Tests).
- `.github/workflows/pruefung.yml` nachts auf `main`, von Hand und bei Push auf `pruefung/**`: vollständige Prüfung in Teilen (TESTSTRATEGIE „Prüfung in Teilen“). Die CI läuft auf diesen Zweigen nicht
  zusätzlich. Von Hand starten lässt sich der Workflow erst, wenn er auf `main` liegt.
  Paket und Rauchtest allein: `freigabe.ps1 -NurPaket`.
  E2E läuft darin gegen PostgreSQL 18 als Service-Container (Wegwerfpasswort nur für den Lauf, Verbindung als Umgebungsvariable
  `ConnectionStrings__TwErp`). Lokal nutzt der Host das User Secret; ohne Datenbank überspringen sich die
  Arbeitsplatz-Tests. Ist Port 5080 belegt: `$env:TW_E2E_PORT = 5081`.
- `.github/workflows/mac.yml` bei Push auf `pruefung/mac-**`, von Hand und wöchentlich auf `main`: Bauen, Starten und alle Tests unter macOS, dazu das Betriebswerkzeug unter Windows mit PostgreSQL 18
  ([Entwicklung unter macOS](#entwicklung-unter-macos)).
- `.github/workflows/bilder.yml` von Hand und bei Push auf `pruefung/bilder-**`: siehe [unten](#bildvorlagen-von-github).
- `.github/workflows/uhr.yml` nachts und manuell: Tests mit verstellter Uhr (TESTSTRATEGIE „Prüfung in Teilen“, Datum). Rot nachstellen: das Datum im Test festhalten, nicht die Uhr des Rechners verstellen.

### Bildvorlagen von GitHub

Der Bildvergleich benutzt auf GitHub einen Browser aus einem festen Container (`tools/bilder.mjs`, Abbild mit Prüfsumme). Host, Datenbank und Tests laufen wie sonst; der Browser erreicht sie
über die Verbindung zu Playwright. Damit hängen die Bilder weder am Betriebssystem noch an dessen Schriften, und am Arbeitsplatz entstehen mit Docker dieselben:
`node tools/bilder.mjs vergleichen` oder `erneuern`.

Vorlagen erneuern, ohne dass ein Workflow schreiben darf:

1. Workflow „Bildvorlagen“ von Hand starten oder den Stand nach `pruefung/bilder-<name>` pushen. Er erzeugt alle Bilder zweimal und ist nur grün, wenn sich die beiden Sätze in keinem Bildpunkt sichtbar unterscheiden (Farbschwelle des Vergleichs, ohne die 200 erlaubten Bildpunkte).
2. Artefakt `bildvorlagen` herunterladen (`gh run download <Lauf> -n bildvorlagen -D <Ordner>`) und `uebersicht/uebersicht.html` ansehen: vorher, neu, Unterschied.
3. `node tools/bilder.mjs umstellen <Ordner>/vorlagen`, `git add -A e2e/visual/__screenshots__`, einchecken. Der Befehl ersetzt den ganzen Satz oder gar nichts. Mit den ersten Vorlagen aus dem Container gehen die von Windows weg; ab da vergleicht der Workflow „Prüfung“.
4. Der Lauf muss zu genau dem Stand gehören, in den die Bilder eingecheckt werden: erst alle Zweige zusammenführen, dann erzeugen.

Neue Fassung von Playwright: Name und Prüfsumme des Abbilds in `tools/bilder.mjs` mit ändern, danach die Vorlagen erneuern.

**Läufer:** Stand der offiziellen Seiten, Dezember 2026: Für öffentliche Repositories sind die Standardläufer kostenlos und nicht begrenzt, mit 4 Kernen und 16 GB
([Läufer](https://docs.github.com/en/actions/reference/runners/github-hosted-runners)). Im freien Konto laufen höchstens 20 Aufträge nebeneinander, jeder höchstens 6 Stunden
([Grenzen](https://docs.github.com/en/actions/reference/limits)). Die Prüfung braucht zwölf.

**Release:** `release.yml` testet nicht selbst. Es baut nur, wenn der Commit auf `main` liegt und „Prüfung vollständig“ für genau ihn grün ist (`tools/pruefnachweis.sh`). Die Tests, die Windows brauchen, sowie
Bilder und Rauchtest laufen nur am Arbeitsplatz; das prüft auf GitHub niemand nach.

## Git-Hook vor dem Push

`.githooks/pre-push` baut und testet die Solution und bricht den Push bei Fehlern ab.
Wie viel er testet, entscheidet `tools/push-umfang.mjs`: Zweige unter `pruefung/` nur bauen (die Tests laufen gleich danach auf GitHub);
ebenso `main` und Tags, wenn genau dieser Commit dort schon vollständig grün ist und die Prüfung den Windows-Teil verlangt. Ist `src/Betrieb` seit dem
letzten Release geändert, laufen dazu die `PostgresEchtTests` hier, weil der Windows-Läufer PostgreSQL 18 nicht hat; ohne Windows-Rechner verlangt der Hook stattdessen den grünen Auftrag aus `mac.yml`. Alles andere und jeder Zweifel: voll.
Aktivieren, einmal je Klon: `git config core.hooksPath .githooks`

## Stand (20.12.2026)

Fertig und lokal grün: Analyzer/Format, .NET-Tests (Architektur, Kalkulation inkl. FsCheck-Eigenschaften,
Integration ohne Datenbank, Datenbanktests gegen PostgreSQL), Coverage, Stryker (98 %, Bruchschwelle 75 %),
Schwachstellencheck, Freigabe-Skript, CI-Workflows, pre-push-Hook, Persistenz (Schemas kern und
kalkulation, Migrationen, Bundles, Demomandant).

Offen:
- CI noch nie auf GitHub gelaufen (kein Commit/Push bisher); Datenbanktests laufen dort mangels Verbindung nicht (übersprungen).
- Beim ersten `git add`: `git update-index --chmod=+x .githooks/pre-push` (Windows setzt das Ausführungsbit nicht).
- Stryker (Kalkulation): Score 98 % (vorher 20 % inkl. Persistenz, 56 % vor der Persistenz). Neu:
  `KalkulationGrenzfallTests` (Nullwerte, Skonto im Hundert, halber Cent, große Lose, Rechenwege, Staffel),
  `KalkulationValidierungTests` (exakte Meldungen), Referenz um Schemabezeichnungen, Basis/Satz und
  Arbeitsgangliste erweitert. Config: Host-Tests als zweites Testprojekt, `coverage-analysis: off`
  (Startcode läuft in der Klassen-Fixture, Coverage je Test ordnet ihn nur dem ersten Test zu),
  `Persistenz/**` ausgenommen (nur mit Datenbanktests prüfbar). Übrig: Modulversion, DbContext-Registrierung,
  OpenAPI-Tag in `KalkulationModule`. Als Nächstes: Persistenz über Datenbanktests mutieren (optional).
- Mandant kommt seit der Benutzerverwaltung (Paket A, 21.12.2026) aus der Sitzung.

## Arbeiten in Wellen

Ab 22.12.2026 entstehen Pakete in Wellen: zwei bis drei gleichzeitig, danach ein gemeinsames Release.

1. **Aufteilen:** Pakete einer Welle liegen in verschiedenen Modulen. Zwei Pakete im selben Modul oder mit Migrationen im selben
   Schema gehören in verschiedene Wellen. Gemeinsame Dateien (Kernel, `App.tsx`, Kopfleiste, BACKLOG) ändert höchstens ein Paket.
2. **Arbeitskopie:** je Paket ein `git worktree` mit eigenem Zweig, eigenem Port und eigenem Schemapräfix.
3. **Prüfen im Zweig:** Build ohne Warnungen und die Tests der geänderten Teile (Leitplanke Q2).
4. **Zusammenführen:** Zweige nacheinander in einen Wellenzweig, dann Bildvorlagen einmal neu, alle Prüfstufen, Testrunde in einer Rolle.
5. **Ausliefern:** erst dann `main`, Tag und ein Release. Eilige Fehler gehen als eigenes kleines Release dazwischen.

Erfahrungen aus Welle 1:

- **Keine von Hand gezählten Summen in Tests.** Zahl der Migrationen, Schemas und Module kollidiert in jeder Welle. Module kommen aus `Modullandschaft.Katalog`, Migrationen
  zählt `DatenbankTests` selbst. Bleiben muss nur die Rollentabelle in `EndpunktschutzTests` (sie ist die Prüfung).
- **Gemeinsamer Kerntyp:** Brauchen zwei Pakete denselben neuen Typ, vorab festlegen, wer ihn anlegt; das andere übernimmt die Datei wortgleich.
- **Stand je Paket** in `docs/welle<n>-<paket>.md` (gebaut, Annahmen, Funde, offen). Beim Zusammenführen ins Backlog bzw. Konzept übernehmen und löschen; nicht aus Code darauf verweisen.
- **Zusammenspiel** prüft kein Zweig allein: `e2e/zusammenspiel.spec.ts` ergänzen, sobald zwei Pakete am selben Objekt hängen.
- **Playwright-Filter** ist ein Muster über den ganzen Pfad und trifft auch den Ordner der Arbeitskopie: in `TW-ERP-wt/fraesen` läuft mit `fraesen` alles. `e2e/fraesen.spec.ts` angeben.
- **Visual immer mit einem Worker** (Vorgabe der Konfiguration): mehrere setzen sich gegenseitig den Demomandanten zurück.
- **Bildvorlagen** erneuert `npm run test:visual:update` vollständig. Kleine Änderungen (unter 200 Pixel, z. B. ein Symbol in der Kopfleiste) lässt der Vergleich durch; ohne
  vollständiges Erneuern sammeln sie sich an. Danach die Änderungen gegen das letzte Release ansehen.

Erfahrungen aus Welle 2:

- **Migration am echten Vorgänger prüfen:** letztes Release mit `git archive` auspacken, Host starten, Daten anlegen, jede Antwort speichern; dann den neuen Stand auf dieselben
  Schemas und feldweise vergleichen. Der Test im Zweig baut den alten Stand nur über die Rückwärtsmigration nach.
- **Fehler an der Naht zeigen sich erst in der Testrunde.** „Kalkulieren“ am Artikel und Sichern waren je für sich geprüft, der Weg von einem zum anderen nicht: danach galt die
  gesicherte Kalkulation als ungesichert. Je Welle eine Aufgabe quer durch alle neuen Seiten spielen.
- **Verbindungen:** Ein voller Lauf der Datenbanktests belegte 64 von 97 Verbindungen, ein E2E-Lauf 12; zwei Läufe der Datenbanktests zugleich sprengten die Grenze. Jetzt sind
  es rund 40 und höchstens 25: zwei Arbeitskopien passen nebeneinander. Trotzdem Datenbanktests nicht neben E2E derselben Kopie starten, die Laufzeiten verfälschen sich.
- **Gerechnete Beispiele** aus der Oberfläche mit einem eigenen kleinen Skript nachrechnen, das keine Zeile aus dem Programm übernimmt.

Erfahrungen aus Welle 3:

- **Das fertige Paket prüfen, nicht nur den Build.** Alle Tests waren grün, und trotzdem las das veröffentlichte Programm keine Zeichnung. Was als eigenes Programm mitgeliefert wird, läuft in `freigabe.ps1`
  einmal aus dem Paket, schreibgeschützt.
- **Pakete der Welle erst zusammen bauen, dann anbinden:** Der Baustein kam mit Vertrag und Messung, die Oberfläche danach in einem Zug; am Baustein selbst war dafür nur das Seitenbild neu.

Erfahrungen aus Welle 4:

- **Zwei Migrationen im selben Schema:** Migration und Modellabbild des zweiten Zweigs verwerfen, das Abbild des ersten zurückholen, `migrations add` mit demselben Namen. So bleibt je Paket eine Migration,
  und eine Änderung, die erst an der Naht auffällt, kommt gleich mit hinein. Geht nur, solange nichts ausgeliefert ist.
- **Zwei Fassungen desselben Bausteins** (hier `Kundenname`): eine Schnittstelle wählen und alle Aufrufer umstellen, nicht beide nebeneinander behalten.
- **Ein Lauf je Port und Präfix, auch im selben Zweig:** Eine Testrunde neben laufenden E2E-Tests beendete deren Host und änderte ihre Daten; der Lauf war wertlos. Erst das Ende abwarten.
- **Wackler sind oft echte Fehler:** Der eine dieser Welle war eine verschluckte Taste.

Erfahrungen aus Welle 5:

- **Zurücksetzen mit verstellten Einstellungen prüfen:** Der Demo-Reset ließ eine neue Tabelle aus, und kein Test merkte es, weil sie ab Werk leer ist. Vor dem Zurücksetzen in jedem neuen Modul etwas ändern,
  danach mit einer leeren Datenbank vergleichen, Zeilen und Werte.
- **Funde der Zweige beim Zusammenführen lösen:** „Der andere Vertrag bietet das nicht“ gilt nur im Zweig. Nach dem Merge gehören beide Seiten demselben, der es zusammenbringt.
- **Startzeit nur im Vergleich messen:** alten und neuen Stand abwechselnd auf demselben Rechner. Ein gedrosselter Prozessor machte aus 4,6 s zeitweise 13 s, beim alten Stand genauso.
- **Der erste Treffer einer Suche ist eine Zusage:** Tab übernimmt ihn. Wer eine Nummer tippt, muss sie vor allem anderen bekommen, auch wenn neuere Sätze dieselben Ziffern enthalten.
- **Bildvorlagen gegen die letzte Version vergleichen, nicht nur ansehen:** Alt und neu nebeneinander zeigte, dass ein neuer Zusatz den Lieferantennamen auf „Demo …“ gekürzt hatte; einzeln betrachtet fiel es nicht auf.
- **Das erste Zurücksetzen nach dem Start** dauert auf einem langsamen Rechner rund 10 s, danach 2–4 s. `e2e/global-setup.ts` macht es deshalb einmal vorab mit eigener Frist.

Erfahrungen aus Welle 6:

- **Ausgeliefert ist, was als Tag auf `origin` steht.** Der Update-Dienst und die nächste Welle richten sich nach dem Tag, nicht nach dem Commit auf `main` oder einer Meldung „fertig“: `git ls-remote --tags origin`.
  Erst danach die Zweige der nächsten Welle anlegen, sonst fehlen ihnen die letzten Korrekturen und dieselbe Prüfung ist in jedem Zweig rot.
- **Umbenannte Migration und gemeinsame Entwicklungsdatenbank:** Wer die Migration eines Zweigs neu erzeugt, ändert ihre Kennung. Hat eine Datenbank schon die alte, startet dort kein Host mehr. Deshalb nie ohne eigenes
  Präfix aus einem Worktree starten (wird jetzt verhindert). Reparatur ohne Verlust: sichern, Unterschied der beiden Fassungen von Hand nachziehen, Kennung anpassen, mit `pg_dump --schema-only` gegen eine frische vergleichen.
- **Der alte Stand mit Daten entsteht am schnellsten durch seine eigenen E2E-Tests:** Release mit `git archive` auspacken, mit eigenem Präfix starten, dort alle E2E-Tests laufen lassen, dann den neuen Host auf dieselben Schemas.
- **Ein Umweg im Test ist ein Fund:** „Der Test wartet, bis die Liste geladen ist“ beschrieb einen Fehler, den Benutzer genauso haben.

Erfahrungen aus Welle 7:

- **Attrappen in Tests so lang wie die Wirklichkeit:** Der axe-Test zu SCC4 benutzte eine kurze Beschreibung; mit der echten lag der Knopf unter der Nachbarkarte. Texte im Test vom Host holen und den Knopf dort drücken.
- **Den zweiten Klick messen:** Ein Paket, das nichts mehr anzulegen hat, war langsamer als das erste Anlegen (jeder Satz mit jedem verglichen).
- **Eine Rückfrage muss zu ihrem Feld führen:** „Die Farbe angeben“ nützt nichts, wenn das Feld zugeklappt ist. In der Testrunde Meldungen befolgen, ohne das Programm zu kennen.
- **Leistung an Befehlen und Verhältnissen prüfen, nicht an Sekunden** (TESTSTRATEGIE „Zuverlässige Tests“). EF Core übersetzte in der Testsammlung Abfragen dauernd neu, weil sein Speicher voll war; `Uebersetzungsspeicher` hält
  jetzt 100.000 Einheiten je Host.
- **Begriff umbenennen:** sichtbaren Text mit einem Werkzeug ersetzen (`tools/regenerat.mjs`), gespeicherte Schlüssel lassen, nach jedem Zusammenführen noch einmal laufen lassen.

### Mehrere Arbeitskopien

Ohne Angabe laufen Host, E2E, axe und Visual wie bisher auf Port 5080 und in den Schemas ohne Präfix. Eine zweite Arbeitskopie bekommt beides eigen, dann teilt sie
mit der ersten weder Port noch Demodaten, Demo-Reset, Benutzer oder Sitzungen:

```powershell
git worktree add ../TW-ERP-w2 -b welle/w2; cd ../TW-ERP-w2; npm ci
$env:TW_E2E_PORT = '5082'; $env:TW_E2E_SCHEMA = 'w2_'
npm run host                                  # Entwicklungsstart; npm run dev daneben auf 5175 (5173 + Abstand zu 5080)
npm run test:e2e; npm run test:visual         # starten den Host selbst
node tools/datenbank.mjs aufraeumen w2_       # am Ende, bei beendetem Host: löscht nur die Schemas w2_<modul>
```

- Präfix: 2 bis 19 Kleinbuchstaben und Ziffern mit `_` am Ende, mit eigenem Port (sonst bricht der Lauf ab, statt den Host einer anderen Kopie zu benutzen).
  Der erste Start legt die Schemas mit Demodaten an.
- In einem Git-Worktree sind beide Angaben Pflicht: Ohne `TW_E2E_SCHEMA` brechen Playwright und `npm run host` ab, bevor sie die Datenbank berühren. Sonst
  wendeten sie noch nicht zusammengeführte Migrationen auf die gemeinsamen Schemas an (so geschehen am 23.12.2026). Hauptkopie und CI sind nicht betroffen.
- Die Datenbanktests haben ohnehin je Lauf ein eigenes Präfix `t_…`. Allen gemeinsam sind nur die Datenbank `twerp`, ihre Erweiterungen und die User Secrets.
- Der Lasttest (Port 5091, Präfix `lasttest_`) und der Rauchtest von `freigabe.ps1` (Port 5099, `-Port`) laufen nur einmal gleichzeitig.
