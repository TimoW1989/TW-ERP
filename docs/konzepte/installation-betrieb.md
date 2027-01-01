# Installation und Betrieb: Server, Umgebungen Prod/Dev, Releases und Updates

Stand 31.12.2026 · Paket 1, das Update über die Oberfläche (4.5, aus Paket 4 vorgezogen) und Paket 3 „Linux-Server“ (6) umgesetzt (Anleitung
[BETRIEB.md](../BETRIEB.md)), Reste von Paket 2 und 4 offen · Bezug: Backlog 13 „Serverinstallation und Update“,
[Benutzerverwaltung](benutzerverwaltung.md) 2.5 (Erstinstallation), [ENTWICKLUNG.md](../ENTWICKLUNG.md)
(Konfiguration, Migration-Bundles, Testversion).

Wunsch des Nutzers (21.12.): Serverinstallation mit Aufruf aus dem Browser früh einplanen, zuerst auf dem
Entwicklungs-Laptop testen, **Produktiv- und Dev-Umgebung strikt getrennt**, später Datenbank und Host auf einem
Server oder einer VM im eigenen Netz, Updates mit Freigabe: Releases erst in Dev, dann in
Prod aktiv schalten.

## 1. Bewertung: Lohnt sich das jetzt schon?

**Ja, als Gerüst – nicht als Komfortpaket.** Gründe dafür:

- Die Betriebsform greift in den Code ein: Konfigurationspfad außerhalb des Programmordners, Cookie-Namen je
  Umgebung, Umgebungsmarke in der Datenbank, Migration als eigener Schritt, Health-Check mit Datenbank,
  Windows-Dienst/systemd, Forwarded Headers hinter einem Reverse Proxy. Jetzt sind das kleine Änderungen; mit
  zehn Modulen werden sie teuer.
- Der Nutzer kann ab dem ersten Release echte Abläufe im Browser ausprobieren, ohne dass die Entwicklung
  (`dotnet run`, E2E-Tests, Datenbank `twerp` auf 5432) seine Daten berührt.
- Release-Workflow und Update mit Rückfall sind einmal Arbeit und danach Routine.

Ehrliche Einschränkungen:

- **Ab der ersten Prod-Installation sind Migrationen eingefroren:** nie mehr umschreiben oder zusammenfassen,
  nur neue anhängen. Das bremst das MVP-Tempo etwas. Solange „Prod“ nur Probebetrieb ist, darf sie bei Bedarf
  noch neu aufgesetzt werden (Frage 4).
- Jede Freigabe kostet künftig eine Upgrade-Probe (alte Datenbank → neue Version). Das ist gewollt, aber Zeit.
- Admin-Seite für Updates, Kiosk-Tablets und HTTPS-Feinschliff lohnen erst mit dem Serverbetrieb; der Laptop
  ist zum Testen gut, als Dauerserver nicht (Ruhezustand, mobil, nicht 24/7 für Tablets erreichbar).

## 2. Zielbild: zwei Umgebungen, strikt getrennt

Drei Ebenen, die nie verwechselt werden dürfen:

| Ebene | Wofür | Datenbank | ASP.NET-Umgebung |
|---|---|---|---|
| **Entwicklung** | Entwickler und KI-Werkzeuge: `dotnet run`, Tests, E2E | PostgreSQL-Dienst 5432, Datenbank `twerp` (wie heute) | `Development` |
| **Dev** | Nutzer prüft ein Release vor der Freigabe, Schulung, Demodaten | eigener Cluster | `Production` |
| **Prod** | echter Betrieb | eigener Cluster | `Production` |

Wichtig: **Dev ist nicht `ASPNETCORE_ENVIRONMENT=Development`.** Development schaltet Gast-Modus, User Secrets,
Entwickler-Konto und Migration beim Start ein – das gehört nicht in eine Nutzer-Umgebung. Die Umgebung wird
über einen eigenen Schlüssel `Umgebung:Kennung` (`prod` | `dev`) gesteuert.

Was je Umgebung getrennt ist:

| Punkt | Prod | Dev |
|---|---|---|
| PostgreSQL | eigener Cluster (Laptop: Port 5433, eigener Dienst; Server: eigener Container bzw. eigene VM) | eigener Cluster (Laptop: 5434; Server: eigener Container bzw. eigene VM) |
| Rollen/Passwörter | Rolle `twerp_prod`, Zufallspasswort, kein Superuser | Rolle `twerp_dev`, anderes Zufallspasswort |
| Host-Dienst | `TwErp-prod` | `TwErp-dev` |
| Adresse (Laptop) | `http://twerp.localhost:5100` | `http://dev.twerp.localhost:5200` |
| Adresse (Server) | `https://erp.<domäne>` | `https://erp-dev.<domäne>` |
| Konfiguration | `…\prod\konfig\twerp.json` | `…\dev\konfig\twerp.json` |
| Data-Protection | Schlüssel in `benutzer.schluessel` der eigenen DB (schon so), `ApplicationName` = `TW-ERP-prod` | dito, `TW-ERP-dev` |
| Cookies | `twerp.sitzung`, `twerp.geraet` | `twerp-dev.sitzung`, `twerp-dev.geraet` |
| Benutzer | eigene Ersteinrichtung (Einrichtungscode), eigene Passwörter | eigene Ersteinrichtung, Demobenutzer erlaubt |
| Demomandant 900 | **nein** (`DemoBeimStart=false`) | **ja** |
| Backups | eigener Ordner/Ziel, längere Aufbewahrung | eigener Ordner, kurze Aufbewahrung |
| Kennung in der ShellBar | dezenter Chip „PROD“ (neutral/blau) | kleiner Hinweis „Entwicklung · Version …“ (Warnfarbe auf hellem Grund), Titel `[DEV] TW-ERP`, eigenes Favicon |
| Umgebungswahl der Anmeldung | `Umgebung:Partner` → Dev | `Umgebung:Partner` → Prod; Link auf die Anmeldeseite der anderen Umgebung, keine Sitzung über die Grenze |

Warum eigene Cookie-Namen: Browser trennen Cookies nach **Hostname, nicht nach Port**. `localhost:5100` und
`localhost:5200` würden sich `twerp.sitzung` teilen. Deshalb verschiedene Hostnamen (`*.localhost` löst Chrome,
Edge und Firefox ohne hosts-Eintrag auf `127.0.0.1` auf) **und** verschiedene Cookie-Namen als zweite Sicherung.
Heute ist der Name eine Konstante (`BenutzerDienste.CookieName`) und wird konfigurierbar.

**Keine Querzugriffe – technisch erzwungen:**

1. **Umgebungsmarke in der Datenbank:** Tabelle `kern.installation` (eine Zeile: `umgebung`, `angelegt_am`,
   `installations_id`). Beim Start vergleicht der Host sie mit `Umgebung:Kennung`; passt sie nicht, startet er
   nicht („Dev-Host zeigt auf die Prod-Datenbank“). Die Marke setzt nur die Einrichtung.
2. Jede Rolle hat nur `CONNECT` auf ihre eigene Datenbank; Cluster getrennt, also auch keine gemeinsamen Superuser.
3. Rücksicherung prüft die Marke: Ein Prod-Dump geht nur mit ausdrücklichem Schalter `--prod-kopie` nach Dev
   (Marke wird dabei auf `dev` umgeschrieben, Sitzungen und Gerätekopplungen gelöscht); ein Dev-Dump geht nie
   nach Prod.
4. Host bindet auf dem Laptop nur an `127.0.0.1`; auf dem Server nur an `127.0.0.1` hinter dem Reverse Proxy.

Demomandant: In Prod gibt es keinen Mandanten 900 und keine Demobenutzer mit bekannten Passwörtern. Schulung
läuft in Dev. Der Reset-Endpunkt bleibt in Prod wirkungslos (kein Demomandant vorhanden).

## 3. Varianten

| | **A Laptop, Windows-Dienste** | **B Linux-Server: Container oder VM je Umgebung + systemd + Reverse Proxy** | **C Container-Stack (Images) auf einer VM** |
|---|---|---|---|
| Aufbau | je Umgebung ein PostgreSQL-Cluster (`pg_ctl register`, Binaries aus `C:\Program Files\PostgreSQL\18`) und ein Host-Dienst | je Umgebung ein unprivilegierter Linux-Container oder eine kleine VM mit PostgreSQL 18, Host als systemd-Dienst, Reverse Proxy für HTTPS | eine VM mit Container-Laufzeit, ein Stack je Umgebung (Host-Image + PostgreSQL-Image), Volumes |
| Aufwand | gering – Bausteine gibt es (Testversion macht `initdb`, Zufallspasswort, scram) | mittel – einmal Container anlegen, Rest per Werkzeug | mittel bis hoch – Images bauen, private Registry (→ Token), Volume-Backups, auf dem Laptop zusätzlich eine Container-Laufzeit nötig |
| Robustheit | nur solange der Laptop läuft; Ruhezustand, mobil | 24/7, Neustart-fest, kleine Angriffsfläche | gut, aber eine Schicht mehr (Container-Laufzeit, Netz, Images) |
| Backup | `pg_dump` vor Update + nächtlich (Aufgabenplanung) → zweites Sicherungsziel | `pg_dump` + Snapshot von Container bzw. VM vor jedem Update + nächtliche Sicherung je Container bzw. VM | `pg_dump` im Container + VM-Snapshot; Volumes sind schwerer zu prüfen |
| Updates | Werkzeug tauscht Release-Ordner, Dienst neu | gleiches Werkzeug, `systemctl` statt `sc` | Image-Tag wechseln, Stack neu starten; Migration als Einmal-Container |
| Ressourcen | ~1 GB RAM je Umgebung | Prod 2 GB/2 vCPU/32 GB, Dev 1,5 GB/2 vCPU/16 GB | wie B plus Overhead der Container-Laufzeit (~0,5 GB), eine größere VM |
| Trennung Prod/Dev | Cluster, Dienst, Ordner getrennt; gleicher Rechner | **eigene Container, eigene IP, eigene Snapshots** – am stärksten | eigene Stacks, gleicher Daemon |

**Empfehlung: A jetzt, dann B – ohne Neubau.** Beide nutzen dieselben Release-Artefakte (self-contained
`win-x64` bzw. `linux-x64`, Oberfläche eingebettet), dieselbe Ordnerlogik und dasselbe Betriebswerkzeug; nur
der Dienst-Adapter unterscheidet sich (`sc.exe` ↔ `systemctl`). Der Umzug Laptop → Server ist ein
`pg_dump`/`pg_restore` je Umgebung. C bringt für ein einzelnes .NET-Programm plus PostgreSQL wenig, kostet aber
Registry, Image-Pflege und auf Windows eine zusätzliche Container-Laufzeit. Container-Stacks lohnen sich bei vielen Diensten; TW-ERP braucht
das nicht.

Hinweise zu B:
- Linux braucht für self-contained .NET `libicu` (deutsche Formate; nicht auf `InvariantGlobalization` umstellen).
- Hinter dem Reverse Proxy: `UseForwardedHeaders` (nur von `127.0.0.1` vertrauen) – sonst gelten Cookies nicht als `Secure`
  und das Anmelde-Limit „10 je IP und Minute“ trifft alle Nutzer gemeinsam, weil jede Anfrage von `127.0.0.1` kommt.
- Zielserver und freie Ressourcen: im internen Repo festgehalten (Frage 1).

Ordnerlogik (Windows | Linux):

```
C:\TW-ERP\releases\<version>\            | /opt/twerp/releases/<version>/      (entpackt, nur lesen)
C:\TW-ERP\<umg>\aktuell  → Junction       | /opt/twerp/<umg>/aktuell → Symlink   (aktive Version)
C:\TW-ERP\<umg>\vorher   → Junction       | /opt/twerp/<umg>/vorher  → Symlink   (Rückfall)
C:\TW-ERP\<umg>\konfig\twerp.json         | /opt/twerp/<umg>/konfig/twerp.json  (nur Dienstkonto + Admins)
C:\TW-ERP\<umg>\pg\  logs\  sicherungen\  | /opt/twerp/<umg>/pg/ logs/ sicherungen/
```

Unter Linux bewusst dieselbe eine Wurzel statt `/etc` und `/var/lib`: Der Host leitet aus dem Ort seiner Konfiguration den Ordner des
Betriebsdienstes ab, die Rechteprüfung hat eine Grenze, und eine Anleitung gilt für beide Systeme.

Der Host liest die Konfiguration aus `--konfig <pfad>` bzw. `TWERP_KONFIG` (neu; heute nur
`appsettings.Local.json` im Programmordner – das bleibt für Testversion und Entwicklung).

## 4. Release- und Update-Ablauf

### 4.1 Bewährtes Muster für Freigabe und Update

Ein bewährtes Muster für Freigabe und Update: Ein Freigabe-Skript prüft vor jeder Freigabe (sauberer Stand =
`origin/main`, Typen, Unit-Tests, Bau, **Upgrade-Probe** von einem echten Datenstand, Start-Rauchtest), zeigt die
Änderungen seit der letzten Freigabe, schlägt eine **Kalender-Version `JJJJ.M.N`** vor, setzt Tag `v<Version>` und
pusht nach Rückfrage. Das Update sichert vorher den alten Stand, setzt eine Lauf-Marke, fällt bei Fehler auf den
alten Stand zurück und schreibt eine Ergebnisdatei; ein Startwächter räumt halbe Updates auf. „Zurück“ geht auf die
vorige Freigabe und nennt die passende „Sicherung vor einem Update“, wenn das Datenformat schon neuer ist; die
verlassene Version wird nicht wieder angeboten. Fehlertexte sind zwischen Skript und Anwendung per Test abgeglichen.

**Direkt übernehmen:** Freigabe-Prüfskript als Tor (TW-ERP hat `tools-dotnet/freigabe.ps1` – um Versionsvorschlag,
Änderungsliste und Tag erweitern), Kalender-Version, Upgrade-Probe von einem festgehaltenen Prod-Stand, Sicherung
vor jedem Update, „vorher“-Stand für den Rückfall, Lauf-Marke + Ergebnisdatei + Aufräumen beim nächsten Start,
„verlassene Version nicht erneut anbieten“, kurze deutsche Zeilen im Fenster und Details ins Log, Pfadschutz
(`NoDefaultCurrentDirectoryInExePath`). **Nicht übernehmen:** `git pull` + Bau auf dem Zielrechner – TW-ERP
liefert fertige Binärpakete; statt eines Freigabe-Zweigs gilt der **Freigabestatus des GitHub-Release**.

### 4.2 Bauen und veröffentlichen

- Version: `JJJJ.M.N` in `Directory.Build.props` (ersetzt `0.1.0`), Tag `v2026.12.1`. Die bisherigen
  `testversion-*`-Prereleases laufen aus; das portable ZIP kann aus demselben Workflow mitentstehen.
- `freigabe.ps1 -Release` (lokal): alle Prüfstufen grün → Version setzen, Commit „Freigabe …“, Tag, Push nach
  Rückfrage.
- `.github/workflows/release.yml` auf Tag `v*` (GitHub-Runner `ubuntu-latest`, kein self-hosted nötig):
  `npm ci && npm run build` → `dotnet publish` Host self-contained für `win-x64` und `linux-x64` (wwwroot
  eingebettet, ohne pdb) → Betriebswerkzeug dazu → `TW-ERP-<v>-win-x64.zip`, `TW-ERP-<v>-linux-x64.tar.gz`,
  `SHA256SUMS`, `CHANGES.md` (aus Backlog/Commits) → `gh release create --prerelease`.
  Signatur der `SHA256SUMS` ist eine spätere Ausbaustufe.
- **Upgrade-Probe in CI:** PostgreSQL-Service-Container, vorige Release-Version herunterladen, deren Migration +
  Demodaten ausführen, dann neue Version migrieren und Rauchtest (`/health`, Anmeldung, eine Kalkulation lesen).

### 4.3 Freigabestatus „erst Dev, dann Prod“

| Status | Bedeutung | Wo |
|---|---|---|
| Kandidat | Release ist gebaut | GitHub: **Prerelease** |
| in Dev geprüft | in Dev aktiv, Health grün, Nutzer hat „Abnahme“ bestätigt | lokal: `freigaben.json` je Installation |
| freigegeben | darf nach Prod | GitHub: Prerelease-Haken entfernt (`gh release edit --prerelease=false`) |
| zurückgezogen | nicht mehr anbieten | GitHub: Hinweis im Release-Text bzw. Label; lokal Marke in `freigaben.json` |

Regeln im Werkzeug: Dev bietet Kandidaten und Freigaben an; Prod nur Freigaben, **und** nur Versionen, die auf
dieser Installation in Dev erfolgreich liefen (abschaltbar nur mit `--ohne-dev`, wird protokolliert).

### 4.4 Betriebswerkzeug und Update-Schritte

Empfehlung: **`twerp-betrieb`**, ein kleines .NET-Konsolenprogramm im Release-Ordner (gleiche Laufzeit wie der
Host, xUnit-testbar, läuft unter Windows und Linux, keine zusätzliche Abhängigkeit wie pwsh). Befehle:
`einrichten`, `status`, `holen`, `aktualisieren`, `abnehmen`, `zurueck`, `sichern`, `ruecksichern`.
Aus dem Browser löst die Seite „Update“ aus (4.5); der Web-Dienst selbst bekommt nie Rechte, sich zu stoppen oder
Dienste zu verwalten.

`twerp-betrieb aktualisieren --umgebung dev --version 2026.12.3`:

1. **Holen:** Laptop über `gh release download` (angemeldet); Server
   und Betriebsdienst über HTTPS ohne Anmeldung (das Repository ist öffentlich). Freigaberegel 4.3 prüfen.
2. **Prüfen:** SHA-256 gegen `SHA256SUMS`; Abweichung → Abbruch, nichts geändert. Entpacken nach
   `releases\<v>`; `TwErp.Host --version` muss die erwartete Version melden.
3. **Sichern:** `pg_dump -Fc` nach `sicherungen\vor-update-<v>-<zeit>.dump`, `pg_restore --list` als Lesetest;
   einen Snapshot der Maschine löst das Werkzeug nicht aus, dafür bräuchte es Rechte am Rechner darunter. Marke `update-laeuft.json`.
4. **Stoppen:** Dienst `TwErp-<umg>` stoppen (PostgreSQL läuft weiter).
5. **Migrieren:** neuer Host als Einmal-Befehl `TwErp.Host migrieren --konfig …` (gleicher Code wie
   `BereiteDatenbankVorAsync`, Reihenfolge kern → benutzer → Module, Exit-Code). Ein Binary statt vier
   EF-Bundles je Plattform; `MigrationBeimStart` bleibt in Prod und Dev aus. Vorher/nachher
   `__EFMigrationsHistory` merken.
6. **Umschalten und starten:** `vorher` ← bisheriges `aktuell`, `aktuell` → neues Release, Dienst starten.
7. **Health-Check:** bis 60 s `GET /health` → 200 mit `{ version, umgebung, datenbank: ok, ausstehendeMigrationen: 0 }`
   (heute liefert `/health` nur „ok“ – wird erweitert).
8. **Bei Fehler Rückfall:** Dienst stoppen, `aktuell` ← `vorher`; wurden Migrationen angewendet, Dump aus
   Schritt 3 zurückspielen (EF-`Down` wird nicht benutzt); starten, Health prüfen, Ergebnis in
   `update-ergebnis.json` und Log, Version als „gescheitert“ markieren. Liegt beim nächsten Aufruf noch
   `update-laeuft.json`, wird zuerst aufgeräumt (Startwächter).
9. Erfolg: alte Releases über die letzten drei hinaus löschen, Vor-Update-Dumps nach Aufbewahrungsregel.

`zurueck` = Schritte 4, 8 bewusst ausgelöst; nennt vorher, welche Sicherung dafür zurückgespielt wird und dass
seitdem erfasste Daten verloren gehen. Nächtliche Sicherung: `twerp-betrieb sichern` per Aufgabenplanung/Timer,
Aufbewahrung Prod 14 täglich + 8 wöchentlich, Dev 3; Kopie auf ein zweites Sicherungsziel; einmal im Monat Probe-Rücksicherung nach
Dev (`--prod-kopie`).

### 4.5 Update über die Oberfläche (umgesetzt 22.12.2026)

```
Browser ──Passwort──▶ Host (eingeschränktes Konto) ──Auftrag──▶ betrieb/auftraege/<umg>/<Kennung>.json
   ▲                     ▲                                              │ prüft, löscht, führt aus
   └── Hinweis, Schritte ┴──── betrieb/zustand/<umg>/zustand.json ◀── Betriebsdienst TwErp-Betrieb (SYSTEM)
```

**Wer darf was.** Der Host legt nur Dateien an, der Betriebsdienst (`twerp-betrieb dienst`) vertraut ihnen nicht. Ein eigener Dienst statt
eines Zeitgebers, weil er auch aufräumt, Lebenszeichen gibt und Fortschritt meldet.

| Grenze | Umsetzung |
|---|---|
| Auftrag | feste Felder `format, kennung, art, umgebung, version, benutzer, zeitpunkt`; höchstens 2 KB; unbekannte, doppelte und fehlende Felder → verworfen. Art nur `aktualisieren` oder `pruefen`. Nie Pfade, Adressen oder Schalter |
| Auftragsordner | je Umgebung einer; das Dienstkonto des Hosts darf nur Dateien anlegen: nicht auflisten, lesen, löschen, keine Unterordner (also keine Ordnerverknüpfungen), auch als Besitzer keine Rechte ändern (OWNER RIGHTS). Der Betriebsdienst öffnet ausschließend, folgt keiner Umleitung und prüft am offenen Handle: gewöhnliche Datei, genau ein Verweis. Hält jemand eine Datei fest, wartet nur diese Umgebung |
| Umgebung | ergibt sich aus dem Ordner; nennt der Auftrag eine andere, wird er verworfen |
| Version | `JJJJ.M.N`, neuer als die aktive, veröffentlicht; Prod nur, was in Dev erfolgreich lief und dort nicht verlassen wurde. Kein `--ohne-dev`, kein `--erneut` |
| Wiederholung | Kennung wird vor der Ausführung gemerkt und die Datei gelöscht: nie zweimal, auch nicht nach einem Absturz. Verfall nach 10 min |
| Gleichzeitigkeit | ein Dienst arbeitet nacheinander; eine Laufsperre schließt Befehle von Hand aus |
| Bezugsquelle | `betrieb/konfig/betriebsdienst.json`, nur Administratoren; nur HTTPS, Größengrenzen, allgemeiner User-Agent, keine Anmeldung |
| Programme | alles, was der Dienst startet, muss für niedrigere Konten unveränderbar sein (Rechte und Besitzer, samt übergeordneter Ordner), sonst Ablehnung. `einrichten` setzt die Rechte der ganzen Installation |
| Verknüpfungen, Lauf-Marke | `aktuell`/`vorher` und die Pfade in `update-laeuft.json` müssen in diese Installation zeigen |

**Host.** `SPAM` verlangt das Recht `system.update.ausfuehren` **und** das Kennzeichen Systemverwalter (ein Update betrifft alle Mandanten), keine
Demobenutzer, das Passwort noch einmal (zählt für die Kontosperre) und den CSRF-Kopf. Der Vorlauf liegt beim Host (`kern.updatelauf`, zugleich
Protokoll): Er übersteht einen Neustart, ist bis zur Übergabe abbrechbar und verfällt, wenn TW-ERP zum Termin stillstand. Das Ergebnis trägt
der Host nach dem Neustart aus der Zustandsdatei ein, auch nach einem Rückfall mit zurückgespielter Datenbank.

**Abbruch in jedem Schritt.** Ab der Lauf-Marke führt jeder Fehler zum Rückfall. Fällt der Rechner aus, startet der Betriebsdienst vor den Hosts
(diese starten verzögert) und stellt den alten Stand her; solange das nicht gelingt, nimmt er keine Aufträge an. Marke, Ergebnis und
Freigaben werden als ganze Datei ersetzt. War nur noch die Marke zu löschen, bleibt das fertige Update.

**Zurückspielen.** Vor `pg_restore` entfernt das Werkzeug alle Schemas der Umgebungsrolle. Ohne das scheiterte der Rückfall, sobald die neue
Version eine Tabelle angelegt hatte.

**Selbstaktualisierung.** Der Dienst läuft aus einer eigenen Kopie `betrieb/programme/<version>`. Erst wenn eine Version in **Prod** läuft,
kopiert er sie, prüft, dass sie startet, stellt `betrieb/aktuell` um und beendet sich; Windows bzw. systemd startet ihn mit der neuen Kopie.

**Angreifersicht.**

| Angreifer | Erreicht | Erreicht nicht |
|---|---|---|
| Host-Konto übernommen | eine echte, neuere Version der eigenen Umgebung ohne Vorlauf und Passwort einspielen lassen (Ausfallzeit), einen falschen Benutzernamen im Protokoll, den Auftragsordner füllen | andere Umgebung, ältere oder fremde Programme, Prod ohne Dev, Systemrechte |
| angemeldeter Benutzer | sieht Hinweis und Version | Seite, Start, Abbruch; mit fremder Sitzung fehlt das Passwort (5 Versuche, dann Sperre) |
| Windows-Benutzer ohne Verwalterrechte | nach `einrichten` nichts; **davor** konnte er alles in `C:\TW-ERP` ändern | – |
| Bezugsquelle übernommen | Code mit Systemrechten, schon beim Update von Dev | – (Signatur offen, Paket 4) |

Offene Restrisiken: keine Signatur; der Dienst und unter Windows auch `TwErp.Host migrieren` laufen als SYSTEM (eigenes Konto mit gezielten Rechten wäre
enger); das Protokoll des Betriebsdienstes nennt den Benutzer nach Angabe des Hosts.

**Linux** (umgesetzt 31.12.2026): derselbe Dienst als systemd-Unit unter root, dieselben Prüfungen. Migriert wird dort als Dienstbenutzer. Der Auftragsordner
gehört root, die Gruppe des Hosts darf nur anlegen (`1730`: kein Auflisten, das Sticky-Bit schützt fremde Dateien). Anders als unter Windows darf der Host
seine eigenen, noch nicht abgeholten Aufträge wieder lesen und löschen; das nützt niemandem. Gelesen wird ohne Verknüpfungen zu folgen, geprüft am offenen
Deskriptor (gewöhnliche Datei, ein Verweis), eine Pipe hält den Dienst nicht an.

## 5. Browserzugriff und Kiosk-Tablets (kurz)

- Laptop: nur `localhost`, kein HTTPS nötig (localhost gilt als sicherer Kontext); Tablets erst mit dem Server.
- Server: feste IP je Container bzw. VM, Namen `erp.<domäne>` / `erp-dev.<domäne>` im lokalen DNS (z. B. im Router).
- HTTPS, bevorzugt: **eigene Internet-Domain + öffentliches Zertifikat per ACME-DNS-Challenge** (umgesetzt 1.1.2027,
  Paket 3), Name zeigt nur im LAN auf die interne IP – Tablets müssen nichts installieren. Sonst: **eigene
  Stamm-CA** (interne Zertifizierungsstelle des Reverse Proxy, eine CA für beide Umgebungen), Stammzertifikat auf
  alle Geräte (Tablets und Arbeitsplatzrechner, je nach Betriebssystem als Nutzer-CA, Profil oder im
  Zertifikatspeicher).
- Tablets nur auf Prod; Gerätekopplung gilt je Hostname, also je Umgebung getrennt. Kiosk-Details (Kiosk-Browser,
  geführter Zugriff, PIN/Ausweis) siehe Backlog 13 und Benutzerverwaltung 2.6.

## 6. Umsetzung in Paketen

### Paket 1 – Laptop mit Prod und Dev (eine Sitzung, voll)

Code: `Umgebung:Kennung`/`Umgebung:Name` + Feld `umgebung` in `GET /api/system` + Kennung in der ShellBar und im
Seitentitel; `--konfig`/`TWERP_KONFIG`; Cookie-Namen und Data-Protection-`ApplicationName` aus der Umgebung;
Tabelle `kern.installation` mit Startprüfung; Befehle `TwErp.Host migrieren` und `--version`; `/health` mit
Datenbank/Version/ausstehenden Migrationen; `UseWindowsService()`/`AddSystemd()`; `UseForwardedHeaders`
vorbereitet (aus). Release: Kalender-Version, `release.yml` (zwei Plattformen, `SHA256SUMS`, Prerelease).
Werkzeug: `twerp-betrieb einrichten|status|aktualisieren|zurueck|sichern` mit Windows-Adapter.
Wird es knapp: automatische Rücksicherung bei Migrationsfehler nach Paket 2, Rückfall auf `vorher` bleibt in 1.

Abnahme:
1. `twerp-betrieb einrichten --umgebung prod` und `--umgebung dev` (als Administrator) legen Cluster, Rolle,
   Dienste, Konfiguration an; zweiter Aufruf ändert nichts.
2. Beide laufen gleichzeitig: `twerp.localhost:5100` zeigt „PROD“, `dev.twerp.localhost:5200` den Dev-Hinweis in der Kopfleiste;
   Anmeldung in Dev meldet Prod nicht an; Dev hat Mandant 900, Prod nicht.
3. Dev-Host mit Prod-Verbindung startet nicht (automatischer Test mit `DatenbankFixture`).
4. Tag `v2026.12.1` erzeugt ein Prerelease mit beiden Paketen und `SHA256SUMS`.
5. Update in Dev: falsche Prüfsumme → Abbruch ohne Änderung; absichtlich kaputter Health-Check → Rückfall auf
   die vorige Version, Dienst läuft; Normalfall → neue Version aktiv, Vor-Update-Dump vorhanden.
6. Prod lehnt eine Version ab, die in Dev nicht lief.
7. Entwicklung bleibt unberührt: `dotnet run` auf 5080, Datenbank `twerp` auf 5432, E2E grün.

Tests: Unit-Tests für Freigaberegel, Prüfsumme, Rückfall-Entscheidung, Ordner-Umschaltung (Adapter für Dienste,
`pg_dump` und Dateisystem als Fakes); Host-Tests für `/api/system`-Umgebung, Cookie-Namen, `/health`;
Datenbanktest Umgebungsmarke; Playwright: Kennung in der ShellBar; manueller Durchlauf 1–7 als Protokoll.

### Paket 2 – Sicherheit im Ablauf

Nächtliche Sicherung mit Aufbewahrung und Kopie auf ein zweites Sicherungsziel, `ruecksichern` (mit `--prod-kopie`), automatische
Rücksicherung bei Migrationsfehler, Upgrade-Probe in CI, `abnehmen` + Freigabe per `gh release edit`,
`freigabe.ps1 -Release`.

Davon erledigt mit Paket 3: `ruecksichern` (beide Systeme) sowie nächtliche Sicherung mit Aufbewahrung (Linux). Offen: Kopie auf ein zweites Ziel, `--prod-kopie`,
Zeitplan unter Windows.

### Paket 3 – Linux-Server (umgesetzt 31.12.2026)

Anleitung: [BETRIEB.md](../BETRIEB.md#auf-einem-linux-server). Ein Skript (`TW-ERP-<v>-server-einrichten.sh`, liegt jedem Release bei) installiert die Pakete,
prüft das Release gegen `SHA256SUMS` und ruft `twerp-betrieb einrichten`; alles Weitere ist C# und damit testbar.

| Punkt | Entscheidung |
|---|---|
| Maschine | Debian 13, eine je Umgebung; VM empfohlen, unprivilegierter Container mit Verschachtelung möglich. Beide Umgebungen auf einer Maschine gehen auch |
| Datenbank | PostgreSQL 18 aus der Paketquelle des Projekts; eigener Cluster unter eigenem Benutzer `twerp-<umg>-pg`, nur 127.0.0.1, kein Unix-Socket, Prüfsummen an |
| Host | Unit `TwErp-<umg>` unter `twerp-<umg>`: keine Fähigkeiten, Dateisystem schreibgeschützt bis auf `daten` und den Auftragsordner, Netz nur zum eigenen Rechner. Ohne `MemoryDenyWriteExecute`: .NET übersetzt zur Laufzeit |
| Leseschutz | Landlock und seccomp setzt der Leseprozess selbst. Die Einrichtung und jedes Update starten `twerp-auslesen selbsttest` und die Gegenprobe `schutzprobe` als Unit mit genau der Härtung des Hosts (ein Test hält beide gleich). Greift der Schutz nicht: laute Warnung, Exit-Code 11, TW-ERP läuft ohne Auslesen |
| HTTPS | Caddy aus der Distribution, eigene Zertifizierungsstelle, Fernsteuerung aus. Über HTTP nur Umleitung und Stammzertifikat. `X-Forwarded-*` gilt nur von 127.0.0.1 |
| Öffentliches Zertifikat | wahlweise je Umgebung, auch nachträglich: `twerp-betrieb zertifikat` holt es mit `lego` per DNS-Nachweis und übergibt es Caddy als Datei. Das Caddy der Distribution hat keine DNS-Module, und ein selbst gebautes bekäme keine Sicherheitsupdates. Jeder von lego unterstützte DNS-Anbieter geht, im Code steht keiner |
| lego | die offizielle Ausgabe des Projekts, Version und Prüfsummen fest im Code (`Legofassung`), bei Bedarf geladen und vor jedem Lauf geprüft. Das Paket der Distribution (bis 2027.1.3 benutzt) ist ohne viele Anbieter gebaut, darunter Cloudflare, obwohl `lego dnshelp` sie auflistet. Nicht im TW-ERP-Paket, weil es um 15 MB wüchse und die meisten es nicht brauchen. Lässt sich eine neuere Fassung nicht laden, läuft die vorhandene weiter |
| Zugang zum DNS | nur verdeckte Eingabe oder Standardeingabe, abgelegt nur für root, an lego über die Umgebung; aus Meldungen geschwärzt |
| Umstellen | erst holen und prüfen (Name, Kette, Laufzeit, Schlüssel), dann umstellen, dann `/health` über HTTPS; sonst kommt der vorige Stand zurück |
| Verlängern | Timer täglich, anteilig zur Laufzeit: ab dem letzten Drittel (unter zehn Tagen ab der Hälfte), Warnung im letzten Viertel. So passt es auch zu kürzeren Laufzeiten |
| ACME-Konto | ohne Kontakt; lego 5 legt es selbst an und verlangt keine E-Mail-Adresse |
| Erst Dev, dann Prod | bei zwei Maschinen fragt Prod das `/health` von Dev über HTTPS (`--partner`) und vertraut dabei einem öffentlichen Zertifikat oder dem Stammzertifikat, das es bei der Einrichtung geholt hat |
| Sicherung | Timer je Umgebung, Aufbewahrung wie in 4.4; Handsicherungen bleiben |
| Umzug | `ruecksichern`: Umgebungsmarke und Datenbankschritte müssen passen, der bisherige Stand wird gesichert, danach Abgleich je Tabelle (Zeilen, SHA-256 je Zeile unabhängig von Reihenfolge und Zeitzone, Zähler) zwischen Vorlage und neuem Dump; Abweichung → Rückfall |

**Wo Daten liegen (geprüft 31.12.2026):** Alles Fachliche steht in der Datenbank, auch die abgelegten Dateien (`dms`), Benutzer mit Passwort-Hash und die
Data-Protection-Schlüssel (`benutzer.schluessel`). Diese sind unverschlüsselt abgelegt, also **nicht** per DPAPI an Windows gebunden; fände sich doch ein
gebundener, meldet ihn das Einspielen, und alle melden sich neu an. Außerhalb liegen nur `twerp.json` (Verbindung, Handeinstellungen), `betriebsdienst.json`,
Freigaben und Protokolle; sie gehören zur Maschine und ziehen nicht um.

**Geprüft** auf echten Maschinen mit systemd: Workflow „Server“ (`.github/workflows/server.yml`), Debian 13 als unprivilegierter Container und als VM,
dazu Ubuntu 24.04; Umzug aus einer Windows-Installation der veröffentlichten Version.

### Paket 4 – Komfort

~~Update aus der Admin-Seite~~ (4.5), getrennte DB-Rollen für Migration und Betrieb, Signatur der Prüfsummen (vom Betriebsdienst
gegen einen mitgelieferten Schlüssel geprüft), engeres Konto für den Betriebsdienst, Kiosk-Tablets.

### Was der Nutzer selbst tun muss

- Paket 1: `twerp-betrieb einrichten` einmal **als Administrator** starten (UAC-Abfrage bestätigt er selbst);
  je Umgebung den Einrichtungscode eingeben und den ersten Systemverwalter mit eigenem Passwort anlegen;
  Dev-Abnahme bestätigen. Datenbank-Passwörter erzeugt das Werkzeug, niemand muss sie kennen.
- Paket 3: Platz auf dem Zielserver schaffen, zwei VMs (oder Container) mit Debian 13 anlegen, Namen im Router vergeben, das
  Einrichtungsskript ausführen, Stammzertifikat auf die Geräte bringen, eine Kopie der Sicherungen außer Haus einrichten.

## 7. Offene Fragen an den Nutzer

1. **Zielserver:** RAM, CPU-Kerne und freier Plattenplatz? Gibt es schon eine Sicherungslösung für Container
   bzw. VMs?
2. **Namen und Zertifikat:** Gibt es eine eigene Internet-Domain (dann öffentliches Zertifikat, nichts auf den
   Tablets) oder nur interne Namen (dann eigene Stamm-CA)? Welche Namen sollen es sein?
3. **Sicherungsziel:** zweites Sicherungsziel im Netz vorhanden (SMB/NFS)? Wie lange sollen Prod-Sicherungen aufbewahrt werden?
4. **Prod auf dem Laptop:** schon echte Daten (dann ab Paket 1 Migrationen eingefroren) oder nur Probebetrieb,
   der beim Umzug auf den Server noch neu aufgesetzt werden darf?

## Befund Zielserver

Der Befund (Ressourcen, vorhandene Systeme, Sicherungsziele) steht im internen Repo. Ergebnis: Zwei
Linux-Container (Prod, Dev) mit PostgreSQL + Host brauchen zusammen etwa 3–4 GiB RAM und passen auf den Server;
Sicherung täglich je Container, zusätzlich `pg_dump` je Umgebung mit Kopie außer Haus.

## Entscheidung Hostnamen/Zertifikat (Nutzer 21.12.: „erstmal relativ einfach“)

- Zunächst Namen im lokalen Netz über den Router (z. B. `twerp` und `twerp-dev`) und Reverse Proxy mit
  eigener interner Zertifizierungsstelle; das Stammzertifikat wird einmal auf
  Laptop und Tablets importiert.
- Dazu seit 1.1.2027 wahlweise: öffentliches Zertifikat über die eigene Domain (ACME-DNS-Challenge), siehe Paket 3.
  Die eigene Zertifizierungsstelle bleibt die Vorgabe, weil sie ohne Domain und ohne Internet geht.
