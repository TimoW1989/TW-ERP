# Betrieb: TW-ERP auf dem Laptop mit Prod und Dev

Anleitung für die Installation als Windows-Dienste mit Aufruf aus dem Browser. Hintergrund und spätere
Ausbaustufen (Linux-Server, HTTPS, Admin-Seite): [konzepte/installation-betrieb.md](konzepte/installation-betrieb.md).

## Was Sie bekommen

| | **Dev** (Prüfumgebung) | **Prod** (echter Betrieb) |
|---|---|---|
| Adresse im Browser | `http://dev.twerp.localhost:5200` | `http://twerp.localhost:5100` |
| Kennzeichen | kleiner Hinweis „Entwicklung · Version …“ in der Kopfleiste, Titel `[DEV] TW-ERP`, eigenes Favicon | Chip „PROD“ in der Kopfleiste |
| Daten | Demomandant 900 mit Demodaten und Demobenutzern, „Demodaten zurücksetzen“ möglich | **keine Demodaten** – nur Ihr eigener Mandant und Ihre Benutzer |
| Datenbank | eigener PostgreSQL-Dienst `TwErp-dev-pg`, Port 5434 | eigener PostgreSQL-Dienst `TwErp-prod-pg`, Port 5433 |
| TW-ERP-Dienst | `TwErp-dev` | `TwErp-prod` |
| Ordner | `C:\TW-ERP\dev\` | `C:\TW-ERP\prod\` |

Beide laufen gleichzeitig und sind strikt getrennt: eigene Datenbank-Cluster, eigene Passwörter, eigene
Anmeldecookies, eigene Benutzer. Ein Dev-Programm, das versehentlich auf die Prod-Datenbank zeigt, startet nicht
(Umgebungsmarke in der Datenbank). Prod legt nie Demodaten an, auch nicht bei falscher Konfiguration.

**Anmeldung mit Umschalter:** Sind beide Umgebungen eingerichtet, zeigt die Anmeldeseite oben „Produktiv |
Entwicklung“; die aktuelle Umgebung ist markiert. Ein Klick (oder Tab und Enter) auf die andere öffnet deren
Anmeldeseite – dort melden Sie sich mit den Benutzern **dieser** Umgebung an. Es wird nichts mitgenommen: keine
Sitzung, kein Anmeldename, kein Passwort. Die Adresse der anderen Umgebung steht in `twerp.json` unter
`Umgebung:Partner` (trägt `twerp-betrieb` ein; eine von Hand geänderte Adresse bleibt erhalten).

Die Entwicklung (Claude, `dotnet run` auf Port 5080, Datenbank `twerp` auf 5432) bleibt davon unberührt.

Updates laufen immer **erst in Dev, dann in Prod**: Prod nimmt nur Versionen, die auf diesem Laptop vorher in Dev
erfolgreich liefen.

## Voraussetzungen (einmalig)

1. **PostgreSQL 18** ist installiert (`C:\Program Files\PostgreSQL\18`) – ist auf dem Laptop schon da. Das Werkzeug
   nutzt nur dessen Programme und legt eigene Datenordner an; der vorhandene Dienst auf 5432 bleibt, wie er ist.
2. **GitHub-CLI** angemeldet, damit Updates direkt geladen werden können:
   `winget install --id GitHub.cli`, danach `gh auth login` (Ihr eigenes Konto, Browser-Anmeldung).
   Ohne GitHub-CLI geht es auch: Paket und `SHA256SUMS` von der Release-Seite herunterladen und `--quelle <Ordner>` angeben.

## Erstinstallation

Alle Befehle in einer **PowerShell als Administrator** (Startmenü → PowerShell → Rechtsklick „Als Administrator
ausführen“, UAC-Abfrage bestätigen). Datenbank-Passwörter erzeugt das Werkzeug selbst; Sie müssen keines kennen.

1. Neuestes Release holen und entpacken (Version anpassen, Liste: `gh release list -R TimoW1989/TW-ERP`):

   ```powershell
   $v = '2026.12.1'
   $ziel = "$env:USERPROFILE\Downloads\TW-ERP-$v"
   gh release download "v$v" -R TimoW1989/TW-ERP -p "TW-ERP-$v-win-x64.zip" -p SHA256SUMS -D $ziel
   # Prüfsumme vergleichen: beide Werte müssen gleich sein
   (Get-FileHash "$ziel\TW-ERP-$v-win-x64.zip" -Algorithm SHA256).Hash.ToLower()
   Select-String "win-x64.zip" "$ziel\SHA256SUMS"
   Expand-Archive "$ziel\TW-ERP-$v-win-x64.zip" "$ziel\programm"
   cd "$ziel\programm"
   ```

2. **Dev einrichten** (legt Ordner, PostgreSQL-Cluster und -Dienst, Rolle, Datenbank, Konfiguration und den
   Dienst `TwErp-dev` an, aktiviert diese Version, startet alles und prüft `/health`):

   ```powershell
   .\twerp-betrieb.exe einrichten --umgebung dev
   ```

3. **Prod einrichten**:

   ```powershell
   .\twerp-betrieb.exe einrichten --umgebung prod
   ```

   Ein zweiter Aufruf ändert nichts („Nichts zu tun – alles war schon eingerichtet.“) und ist ungefährlich.
   Sobald beide Umgebungen da sind, trägt `einrichten` in beiden Konfigurationen die jeweils andere als Partner ein
   (Umschalter auf der Anmeldeseite) und startet Dev dafür neu. Prod wird von einem Dev-Ablauf nie neu gestartet:
   wird Dev nach Prod eingerichtet, erscheint der Umschalter in Prod erst nach dessen nächstem Neustart oder Update.

4. **Ersteinrichtung je Umgebung im Browser.** Der Einrichtungscode steht in
   `C:\TW-ERP\<umgebung>\daten\einrichtung.txt` (nur für Administratoren lesbar):

   ```powershell
   Get-Content C:\TW-ERP\prod\daten\einrichtung.txt
   ```

   - **Prod:** `http://twerp.localhost:5100` öffnen → „Ersteinrichtung“ → Code eingeben, **Ihren ersten Mandanten**
     (Nummer und Name Ihrer Firma) und den **ersten Systemverwalter** mit eigenem Passwort (mindestens 12 Zeichen)
     anlegen. Weitere Mandanten und Benutzer danach in TW-ERP (SCC4, SU01).
   - **Dev:** `http://dev.twerp.localhost:5200` → ebenso einen Systemverwalter mit eigenem Passwort anlegen.
     Der Demomandant 900 und die Demobenutzer (`demo.admin`, `demo.kalkulator`, … Passwörter wie in der Testversion)
     sind schon da.

Wichtig: Prod und Dev immer über die Namen oben aufrufen, nicht über `localhost:5100` – so trennt der Browser die
Anmeldungen sicher.

## Update: erst Dev, dann Prod

1. Neue Version in Dev (lädt das Paket, prüft `SHA256SUMS`, sichert die Datenbank, stoppt den Dienst, migriert,
   schaltet um, startet und prüft `/health`; bei Fehler automatisch zurück auf die vorige Version):

   ```powershell
   C:\TW-ERP\dev\aktuell\twerp-betrieb.exe aktualisieren --umgebung dev --version 2026.12.2
   ```

2. In Dev prüfen (Hinweis „Entwicklung · Version …“ in der Kopfleiste zeigt die neue Version), mit Demodaten ausprobieren.
3. Dann Prod:

   ```powershell
   C:\TW-ERP\prod\aktuell\twerp-betrieb.exe aktualisieren --umgebung prod --version 2026.12.2
   ```

   Ist die Version in Dev nicht (erfolgreich) gelaufen, lehnt Prod ab. Übergehen nur im Notfall mit `--ohne-dev`
   (wird im Log vermerkt).

`aktualisieren` ergänzt eine fehlende Partnerangabe (Umschalter auf der Anmeldeseite) gleich mit. **Bestehende
Installation bis 2026.12.2:** Das Update läuft noch mit dem alten Werkzeug, das den Umschalter nicht kennt. Nach dem
Update beider Umgebungen deshalb einmal das neue Werkzeug aufrufen – es trägt den Partner in beide Konfigurationen
ein und startet beide Dienste neu:

```powershell
C:\TW-ERP\prod\aktuell\twerp-betrieb.exe einrichten --umgebung prod
```

Ohne GitHub-CLI: `--quelle <Ordner>` mit Paket `TW-ERP-<v>-win-x64.zip` und `SHA256SUMS` darin.

Was bei Fehlern passiert:

| Situation | Ergebnis |
|---|---|
| Prüfsumme passt nicht | Abbruch, nichts geändert (Exit 4) |
| Version in Dev nicht gelaufen (Prod) bzw. vorher mit `zurueck` verlassen | Abbruch, nichts geändert (Exit 5); verlassene Version erzwingen mit `--erneut` |
| Migration schlägt fehl | Sicherung von eben zurückgespielt, alte Version läuft weiter (Exit 6) |
| Neue Version antwortet nicht gesund (60 s) | alte Version wieder aktiv, Datenbank aus der Sicherung, Dienst läuft (Exit 6) |
| Update unterbrochen (Strom, Strg+C) | beim nächsten Aufruf räumt das Werkzeug zuerst auf und stellt den alten Stand her |

Ergebnis des letzten Updates: `C:\TW-ERP\<umgebung>\update-ergebnis.json`, Verlauf in
`C:\TW-ERP\<umgebung>\logs\betrieb.log`. Meldungen des laufenden Dienstes: Ereignisanzeige → Windows-Protokolle →
Anwendung (Quelle `TwErp-dev` bzw. `TwErp-prod`).

## Weitere Befehle

```powershell
twerp-betrieb.exe status  --umgebung dev                 # aktive/vorige Version, Dienste, Health
twerp-betrieb.exe sichern --umgebung prod                # Sicherung nach C:\TW-ERP\prod\sicherungen\manuell-….dump
twerp-betrieb.exe zurueck --umgebung prod                # nennt, was passieren würde (ändert nichts)
twerp-betrieb.exe zurueck --umgebung prod --bestaetigt   # zurück auf die vorige Version
```

`zurueck` spielt die Sicherung von vor dem letzten Update zurück: **seitdem erfasste Daten gehen verloren.** Die
verlassene Version wird danach nicht mehr angeboten. Vor jedem Update entsteht automatisch eine Sicherung
`vor-update-<version>-<zeit>.dump`. Nächtliche Sicherungen mit Aufbewahrung und Kopie auf ein zweites Sicherungsziel kommen mit Paket 2;
bis dahin bei Bedarf `sichern` von Hand.

## Ordner

```
C:\TW-ERP\releases\<version>\     entpackte Versionen (die letzten drei bleiben)
C:\TW-ERP\freigaben.json          welche Version lief in Dev, welche scheiterte
C:\TW-ERP\<umg>\aktuell, vorher   Verknüpfungen auf die aktive bzw. vorige Version
C:\TW-ERP\<umg>\konfig\           twerp.json (Verbindung) – nur Administratoren und der Dienst (lesen)
C:\TW-ERP\<umg>\admin\            pg-superuser.txt (Superuser des Clusters) – nur Administratoren
C:\TW-ERP\<umg>\daten\            einrichtung.txt (Einrichtungscode)
C:\TW-ERP\<umg>\pg\               Datenbank-Cluster
C:\TW-ERP\<umg>\sicherungen\      Sicherungen
C:\TW-ERP\<umg>\logs\betrieb.log  Protokoll des Werkzeugs
```

## Entfernen (falls nötig)

Als Administrator, z. B. für Dev: `sc.exe stop TwErp-dev`, `sc.exe delete TwErp-dev`,
`sc.exe stop TwErp-dev-pg`, `sc.exe delete TwErp-dev-pg`, danach `C:\TW-ERP\dev` löschen. Bei Prod vorher sichern.

## Neues Release veröffentlichen (Entwicklung)

Version in `Directory.Build.props` setzen (`JJJJ.M.N`), committen, Tag `v<Version>` pushen. Der Workflow
`.github/workflows/release.yml` baut beide Pakete (`win-x64`, `linux-x64`), `SHA256SUMS` und `CHANGES.md` und legt
ein **Prerelease** an. Nach der Dev-Abnahme kann der Prerelease-Haken entfernt werden
(`gh release edit v<Version> --prerelease=false`); geprüft wird das vom Werkzeug erst ab Paket 2.
