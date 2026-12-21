# Installation und Betrieb: Server, Umgebungen Prod/Dev, Releases und Updates

Stand 21.12.2026 · Paket 1 umgesetzt (Anleitung [BETRIEB.md](../BETRIEB.md)), Pakete 2–4 offen · Bezug: Backlog 13 „Serverinstallation und Update“,
[Benutzerverwaltung](benutzerverwaltung.md) 2.5 (Erstinstallation), [ENTWICKLUNG.md](../ENTWICKLUNG.md)
(Konfiguration, Migration-Bundles, Testversion).

Wunsch des Nutzers (21.12.): Serverinstallation mit Aufruf aus dem Browser früh einplanen, zuerst auf dem
Entwicklungs-Laptop testen, **Produktiv- und Dev-Umgebung strikt getrennt**, später Datenbank und Host auf dem
Proxmox-Mini-Host (eine bestehende VM darf dafür weichen), Updates wie im Vorbildprojekt: Releases erst in Dev, dann in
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
- Admin-Seite für Updates, Kiosk-Tablets und HTTPS-Feinschliff lohnen erst mit dem Proxmox-Betrieb; der Laptop
  ist zum Testen gut, als Dauerserver nicht (Ruhezustand, mobil, nicht 24/7 für Tablets erreichbar).

## 2. Zielbild: zwei Umgebungen, strikt getrennt

Drei Ebenen, die nie verwechselt werden dürfen:

| Ebene | Wofür | Datenbank | ASP.NET-Umgebung |
|---|---|---|---|
| **Entwicklung** | Claude/Entwickler: `dotnet run`, Tests, E2E | PostgreSQL-Dienst 5432, Datenbank `twerp` (wie heute) | `Development` |
| **Dev** | Nutzer prüft ein Release vor der Freigabe, Schulung, Demodaten | eigener Cluster | `Production` |
| **Prod** | echter Betrieb | eigener Cluster | `Production` |

Wichtig: **Dev ist nicht `ASPNETCORE_ENVIRONMENT=Development`.** Development schaltet Gast-Modus, User Secrets,
Entwickler-Konto und Migration beim Start ein – das gehört nicht in eine Nutzer-Umgebung. Die Umgebung wird
über einen eigenen Schlüssel `Umgebung:Kennung` (`prod` | `dev`) gesteuert.

Was je Umgebung getrennt ist:

| Punkt | Prod | Dev |
|---|---|---|
| PostgreSQL | eigener Cluster (Laptop: Port 5433, eigener Dienst; Proxmox: eigener Container) | eigener Cluster (Laptop: 5434; Proxmox: eigener Container) |
| Rollen/Passwörter | Rolle `twerp_prod`, Zufallspasswort, kein Superuser | Rolle `twerp_dev`, anderes Zufallspasswort |
| Host-Dienst | `TwErp-prod` | `TwErp-dev` |
| Adresse (Laptop) | `http://twerp.localhost:5100` | `http://dev.twerp.localhost:5200` |
| Adresse (Proxmox) | `https://erp.<domäne>` | `https://erp-dev.<domäne>` |
| Konfiguration | `…\prod\konfig\twerp.json` | `…\dev\konfig\twerp.json` |
| Data-Protection | Schlüssel in `benutzer.schluessel` der eigenen DB (schon so), `ApplicationName` = `TW-ERP-prod` | dito, `TW-ERP-dev` |
| Cookies | `twerp.sitzung`, `twerp.geraet` | `twerp-dev.sitzung`, `twerp-dev.geraet` |
| Benutzer | eigene Ersteinrichtung (Einrichtungscode), eigene Passwörter | eigene Ersteinrichtung, Demobenutzer erlaubt |
| Demomandant 900 | **nein** (`DemoBeimStart=false`) | **ja** |
| Backups | eigener Ordner/Ziel, längere Aufbewahrung | eigener Ordner, kurze Aufbewahrung |
| Kennung in der ShellBar | dezenter Chip „PROD“ (neutral/blau) | auffälliges Band „DEV · Version“ (Warnfarbe), Titel `[DEV] TW-ERP`, eigenes Favicon |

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
4. Host bindet auf dem Laptop nur an `127.0.0.1`; auf Proxmox nur an `127.0.0.1` hinter Caddy.

Demomandant: In Prod gibt es keinen Mandanten 900 und keine Demobenutzer mit bekannten Passwörtern. Schulung
läuft in Dev. Der Reset-Endpunkt bleibt in Prod wirkungslos (kein Demomandant vorhanden).

## 3. Varianten

| | **A Laptop, Windows-Dienste** | **B Proxmox: Debian-LXC + systemd + Caddy** | **C Docker Compose auf Proxmox-VM** |
|---|---|---|---|
| Aufbau | je Umgebung ein PostgreSQL-Cluster (`pg_ctl register`, Binaries aus `C:\Program Files\PostgreSQL\18`) und ein Host-Dienst | je Umgebung ein unprivilegierter Debian-13-LXC mit PostgreSQL 18 (PGDG-Paket), Host als systemd-Dienst, Caddy für HTTPS | eine VM mit Docker, Compose-Stack je Umgebung (Host-Image + postgres:18), Volumes |
| Aufwand | gering – Bausteine gibt es (Testversion macht `initdb`, Zufallspasswort, scram) | mittel – einmal Container anlegen, Rest per Werkzeug | mittel bis hoch – Images bauen, Registry (ghcr privat → Token), Volume-Backups, auf dem Laptop Docker Desktop nötig |
| Robustheit | nur solange der Laptop läuft; Ruhezustand, mobil | 24/7, Neustart-fest, kleine Angriffsfläche | gut, aber eine Schicht mehr (Docker-Daemon, Netz, Images) |
| Backup | `pg_dump` vor Update + nächtlich (Aufgabenplanung) → NAS | `pg_dump` + Proxmox-Snapshot vor jedem Update + `vzdump` je Container | `pg_dump` im Container + VM-Snapshot; Volumes sind schwerer zu prüfen |
| Updates | Werkzeug tauscht Release-Ordner, Dienst neu | gleiches Werkzeug, `systemctl` statt `sc` | Image-Tag wechseln, `compose up`; Migration als Einmal-Container |
| Ressourcen | ~1 GB RAM je Umgebung | Prod 2 GB/2 vCPU/32 GB, Dev 1,5 GB/2 vCPU/16 GB | wie B plus Docker-Overhead (~0,5 GB), eine größere VM |
| Trennung Prod/Dev | Cluster, Dienst, Ordner getrennt; gleicher Rechner | **eigene Container, eigene IP, eigene Snapshots** – am stärksten | eigene Stacks, gleicher Daemon |

**Empfehlung: A jetzt, dann B – ohne Neubau.** Beide nutzen dieselben Release-Artefakte (self-contained
`win-x64` bzw. `linux-x64`, Oberfläche eingebettet), dieselbe Ordnerlogik und dasselbe Betriebswerkzeug; nur
der Dienst-Adapter unterscheidet sich (`sc.exe` ↔ `systemctl`). Der Umzug Laptop → Proxmox ist ein
`pg_dump`/`pg_restore` je Umgebung. C bringt für ein einzelnes .NET-Programm plus PostgreSQL wenig, kostet aber
Registry, Image-Pflege und auf Windows Docker Desktop. Ein anderes Vorbildprojekt hatte Docker wegen vieler Dienste; TW-ERP braucht
das nicht.

Hinweise zu B:
- Debian braucht für self-contained .NET `libicu` (deutsche Formate; nicht auf `InvariantGlobalization` umstellen).
- Hinter Caddy: `UseForwardedHeaders` (nur von `127.0.0.1` vertrauen) – sonst gelten Cookies nicht als `Secure`
  und das Anmelde-Limit „10 je IP und Minute“ trifft alle Nutzer gemeinsam, weil jede Anfrage von `127.0.0.1` kommt.
- Proxmox-Bestand und freie Ressourcen: im internen Repo festgehalten (Frage 1).

Ordnerlogik (Windows | Linux):

```
C:\TW-ERP\releases\<version>\            | /opt/twerp/releases/<version>/      (entpackt, nur lesen)
C:\TW-ERP\<umg>\aktuell  → Junction       | /opt/twerp/<umg>/aktuell → Symlink   (aktive Version)
C:\TW-ERP\<umg>\vorher   → Junction       | /opt/twerp/<umg>/vorher  → Symlink   (Rückfall)
C:\TW-ERP\<umg>\konfig\twerp.json         | /etc/twerp/<umg>.json                (ACL: nur Dienstkonto + Admins)
C:\TW-ERP\<umg>\pg\  logs\  sicherungen\  | /var/lib/twerp/<umg>/ …, /var/backups/twerp/<umg>/
```

Der Host liest die Konfiguration aus `--konfig <pfad>` bzw. `TWERP_KONFIG` (neu; heute nur
`appsettings.Local.json` im Programmordner – das bleibt für Testversion und Entwicklung).

## 4. Release- und Update-Ablauf

### 4.1 Was das Vorbildprojekt macht

Das Vorbildprojekt ist eine Electron-App mit **Git-basiertem Update**: Der Entwicklungsrechner folgt `main`, der
Arbeitsrechner dem Zweig **`freigabe`**. `npm run freigabe` prüft (sauberer Stand = `origin/main`, Typen,
Unit-Tests, Bau, **Upgrade-Probe** vom Datenstand des Arbeitsrechners, Start-Rauchtest), zeigt Stories seit der
letzten Freigabe, fragt „Kurz gesagt“ ab, schlägt die **Kalender-Version `JJJJ.M.N`** vor, setzt Tag `v<Version>`,
rückt `freigabe` vor und pusht nach zweiter Rückfrage. Update in der App („Nach Updates suchen“) oder per
`update.cmd`: vorher `app` → `app.prev`, Marke `.update-running.json`, bei Fehler `git reset --keep` + alter Stand
zurück, Ergebnis in `.update-result.json`, ein Startwächter räumt halbe Updates auf. `zurueck.cmd` geht auf die
vorige Freigabe und nennt die passende „Sicherung vor einem Update“, wenn das Datenformat schon neuer ist; die
verlassene Version wird nicht wieder angeboten (`.update-zurueck.json`). Fehlertexte sind zwischen Skript und App
per Test abgeglichen.

**Direkt übernehmen:** Freigabe-Prüfskript als Tor (TW-ERP hat `tools-dotnet/freigabe.ps1` – um Versionsvorschlag,
Änderungsliste und Tag erweitern), Kalender-Version, Upgrade-Probe von einem festgehaltenen Prod-Stand, Sicherung
vor jedem Update, „vorher“-Stand für den Rückfall, Lauf-Marke + Ergebnisdatei + Aufräumen beim nächsten Start,
„verlassene Version nicht erneut anbieten“, kurze deutsche Zeilen im Fenster und Details ins Log, Pfadschutz
(`NoDefaultCurrentDirectoryInExePath`). **Nicht übernehmen:** `git pull` + Bau auf dem Zielrechner – TW-ERP
liefert fertige Binärpakete; der Zweig `freigabe` wird durch den **Freigabestatus des GitHub-Release** ersetzt.

### 4.2 Bauen und veröffentlichen

- Version: `JJJJ.M.N` in `Directory.Build.props` (ersetzt `0.1.0`), Tag `v2026.12.1`. Die bisherigen
  `testversion-*`-Prereleases laufen aus; das portable ZIP kann aus demselben Workflow mitentstehen.
- `freigabe.ps1 -Release` (lokal): alle Prüfstufen grün → Version setzen, Commit „Freigabe …“, Tag, Push nach
  Rückfrage.
- `.github/workflows/release.yml` auf Tag `v*` (GitHub-Runner `ubuntu-latest`, kein self-hosted nötig):
  `npm ci && npm run build` → `dotnet publish` Host self-contained für `win-x64` und `linux-x64` (wwwroot
  eingebettet, ohne pdb) → Betriebswerkzeug dazu → `TW-ERP-<v>-win-x64.zip`, `TW-ERP-<v>-linux-x64.tar.gz`,
  `SHA256SUMS`, `CHANGES.md` (aus Backlog/Commits) → `gh release create --prerelease`.
  Signatur der `SHA256SUMS` (cosign/minisign) ist eine spätere Ausbaustufe.
- **Upgrade-Probe in CI:** PostgreSQL-Service-Container, vorige Release-Version herunterladen, deren Migration +
  Demodaten ausführen, dann neue Version migrieren und Rauchtest (`/health`, Anmeldung, eine Kalkulation lesen).

### 4.3 Freigabestatus „erst Dev, dann Prod“

| Status | Bedeutung | Wo |
|---|---|---|
| Kandidat | Release ist gebaut | GitHub: **Prerelease** |
| in Dev geprüft | in Dev aktiv, Health grün, Nutzer hat „Abnahme“ bestätigt | lokal: `freigaben.json` je Installation |
| freigegeben | darf nach Prod | GitHub: Prerelease-Haken entfernt (`gh release edit --prerelease=false`) |
| zurückgezogen | nicht mehr anbieten | GitHub: Hinweis im Release-Text bzw. Label; lokal Marke wie `.update-zurueck.json` |

Regeln im Werkzeug: Dev bietet Kandidaten und Freigaben an; Prod nur Freigaben, **und** nur Versionen, die auf
dieser Installation in Dev erfolgreich liefen (abschaltbar nur mit `--ohne-dev`, wird protokolliert).

### 4.4 Betriebswerkzeug und Update-Schritte

Empfehlung: **`twerp-betrieb`**, ein kleines .NET-Konsolenprogramm im Release-Ordner (gleiche Laufzeit wie der
Host, xUnit-testbar, läuft unter Windows und Linux, keine zusätzliche Abhängigkeit wie pwsh). Befehle:
`einrichten`, `status`, `holen`, `aktualisieren`, `abnehmen`, `zurueck`, `sichern`, `ruecksichern`.
Eine Admin-Seite in TW-ERP (System › Version) **zeigt** zunächst nur Version, Umgebung, letzte Sicherung und
verfügbare Releases. Auslösen aus dem Browser kommt später: Die Seite legt einen Auftrag ab, ein privilegierter
Zeitgeber (Aufgabenplanung bzw. systemd-Timer) führt `twerp-betrieb` aus – der Web-Dienst selbst bekommt nie
Rechte, sich zu stoppen oder Dienste zu verwalten.

`twerp-betrieb aktualisieren --umgebung dev --version 2026.12.3`:

1. **Holen:** Laptop über `gh release download` (angemeldet); Server mit fine-grained Token „nur lesen, nur
   dieses Repo“ in `/etc/twerp/github-token` (600). Freigaberegel 4.3 prüfen.
2. **Prüfen:** SHA-256 gegen `SHA256SUMS`; Abweichung → Abbruch, nichts geändert. Entpacken nach
   `releases\<v>`; `TwErp.Host --version` muss die erwartete Version melden.
3. **Sichern:** `pg_dump -Fc` nach `sicherungen\vor-update-<v>-<zeit>.dump`, `pg_restore --list` als Lesetest;
   auf Proxmox zusätzlich `pct snapshot` (vom Host aus, Paket 3). Marke `update-laeuft.json`.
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
   `update-laeuft.json`, wird zuerst aufgeräumt (wie der Startwächter im Vorbildprojekt).
9. Erfolg: alte Releases über die letzten drei hinaus löschen, Vor-Update-Dumps nach Aufbewahrungsregel.

`zurueck` = Schritte 4, 8 bewusst ausgelöst; nennt vorher, welche Sicherung dafür zurückgespielt wird und dass
seitdem erfasste Daten verloren gehen. Nächtliche Sicherung: `twerp-betrieb sichern` per Aufgabenplanung/Timer,
Aufbewahrung Prod 14 täglich + 8 wöchentlich, Dev 3; Kopie aufs NAS; einmal im Monat Probe-Rücksicherung nach
Dev (`--prod-kopie`).

## 5. Browserzugriff und Kiosk-Tablets (kurz)

- Laptop: nur `localhost`, kein HTTPS nötig (localhost gilt als sicherer Kontext); Tablets erst mit Proxmox.
- Proxmox: feste IP je Container, Namen `erp.<domäne>` / `erp-dev.<domäne>` im lokalen DNS (Router/Pi-hole).
- HTTPS, bevorzugt: **eigene Internet-Domain + Let's Encrypt per DNS-01** (Caddy mit DNS-Plugin), Name zeigt nur
  im LAN auf die interne IP – Tablets müssen nichts installieren. Sonst: **eigene Stamm-CA** (Caddy `tls internal`
  oder mkcert, eine CA für beide Umgebungen), Stammzertifikat auf alle Geräte (Android: Nutzer-CA, Chrome
  akzeptiert sie; iPad: Profil + „Zertifikatsvertrauen“ einschalten; Windows: Zertifikatspeicher).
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
2. Beide laufen gleichzeitig: `twerp.localhost:5100` zeigt „PROD“, `dev.twerp.localhost:5200` das DEV-Band;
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

Nächtliche Sicherung mit Aufbewahrung und NAS-Kopie, `ruecksichern` (mit `--prod-kopie`), automatische
Rücksicherung bei Migrationsfehler, Upgrade-Probe in CI, `abnehmen` + Freigabe per `gh release edit`,
`freigabe.ps1 -Release`, Admin-Seite „System › Version“ (nur anzeigen).

### Paket 3 – Proxmox

Linux-Adapter (`systemctl`, `pg_dump` im Container), Einrichtungsskript für den Container, Caddy + TLS,
Forwarded Headers an, Umzug Laptop → Proxmox per Dump, `vzdump`-Zeitplan, Snapshot vor Update.

### Paket 4 – Komfort

Update aus der Admin-Seite (Auftrag + Zeitgeber), getrennte DB-Rollen für Migration und Betrieb, Signatur der
Prüfsummen, Kiosk-Tablets.

### Was der Nutzer selbst tun muss

- Paket 1: `twerp-betrieb einrichten` einmal **als Administrator** starten (UAC-Abfrage bestätigt er selbst);
  je Umgebung den Einrichtungscode eingeben und den ersten Systemverwalter mit eigenem Passwort anlegen;
  Dev-Abnahme bestätigen. Datenbank-Passwörter erzeugt das Werkzeug, niemand muss sie kennen.
- Paket 3: Platz auf dem Proxmox-Host schaffen (nicht mehr benötigte VM per `vzdump` archivieren), zwei Debian-13-LXC
  anlegen bzw. das Einrichtungsskript in der Proxmox-Shell ausführen, IP/DNS-Namen vergeben, fine-grained
  GitHub-Token (nur lesen) anlegen und hinterlegen, ggf. DNS-API-Zugang für Let's Encrypt, NAS-Freigabe.

## 7. Offene Fragen an den Nutzer

1. **Proxmox-Host:** RAM, CPU-Kerne und freier Plattenplatz insgesamt und nach Entfernen einer bestehenden VM? Gibt es
   einen Proxmox Backup Server, und welche VMs bleiben (Build-VM, Docker-VM …)?
2. **Namen und Zertifikat:** Gibt es eine eigene Internet-Domain (dann Let's Encrypt ohne Zertifikat auf den
   Tablets) oder nur interne Namen (dann eigene Stamm-CA)? Welche Namen sollen es sein?
3. **Sicherungsziel:** NAS vorhanden (SMB/NFS)? Wie lange sollen Prod-Sicherungen aufbewahrt werden?
4. **Prod auf dem Laptop:** schon echte Daten (dann ab Paket 1 Migrationen eingefroren) oder nur Probebetrieb,
   der beim Umzug auf Proxmox noch neu aufgesetzt werden darf?

## Befund Proxmox-Host

Der Befund (Ressourcen, vorhandene VMs, Sicherungsziele) steht im internen Repo. Ergebnis: Zwei
Debian-LXC (Prod, Dev) mit PostgreSQL + Host brauchen zusammen etwa 3–4 GiB RAM und passen auf den Host;
Sicherung täglich als LXC-Sicherung, zusätzlich `pg_dump` je Umgebung mit Kopie außer Haus.

## Entscheidung Hostnamen/Zertifikat (Nutzer 21.12.: „erstmal relativ einfach“)

- Zunächst Namen im lokalen Netz über den Router (z. B. `twerp` und `twerp-dev`) und Caddy mit
  eigener interner Zertifizierungsstelle (`tls internal`); das Stammzertifikat wird einmal auf
  Laptop und Tablets importiert.
- Später möglich: Let's-Encrypt-Zertifikat über die eigene Domain (DNS-Challenge), ohne Umbau
  der Anwendung.
