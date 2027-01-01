# Betrieb: TW-ERP mit Prod und Dev

Anleitung für die Installation als Windows-Dienste mit Aufruf aus dem Browser und, für den Dauerbetrieb,
[auf einem Linux-Server](#auf-einem-linux-server) samt Umzug dorthin. Hintergrund:
[konzepte/installation-betrieb.md](konzepte/installation-betrieb.md).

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
   Die mitgelieferte Erweiterung `pg_trgm` (Suche in langen Listen) legt das erste Update mit der eigenen Rolle selbst an, ohne Superuser;
   Sicherung und Rückfall schließen sie ein.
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

## Update über die Oberfläche

Seite **Update** unter System (Transaktionscode `SPAM`), nur für Systemverwalter. TW-ERP selbst darf keine Programme
austauschen; das übernimmt ein eigener kleiner Windows-Dienst, der **Betriebsdienst** `TwErp-Betrieb`.

### Einrichtung (einmalig, ein Befehl)

Neue Installationen haben ihn schon: `einrichten` legt ihn mit an. Bestehende Installationen (bis 2026.12.14) bringen erst Dev und
Prod wie bisher von Hand auf die neue Version (nächster Abschnitt). Danach **einmal** in einer PowerShell als Administrator:

```powershell
& "C:\TW-ERP\prod\aktuell\twerp-betrieb.exe" einrichten --umgebung prod
```

Das gilt für beide Umgebungen; keine wird dafür neu gestartet. Denselben Befehl zeigt die Seite „Update“, solange der Dienst fehlt.
Der Befehl

- legt den Dienst `TwErp-Betrieb` an (Konto SYSTEM, startet mit Windows) samt Ordner `C:\TW-ERP\betrieb`,
- **setzt die Dateirechte der ganzen Installation neu**: Ordner unter `C:\` erben von Windows Änderungsrechte für jeden angemeldeten
  Benutzer. Bis 2026.12.14 konnte deshalb jedes Konto auf diesem Rechner Programme, Datenbankdateien und Sicherungen von TW-ERP ändern.
  Danach dürfen das nur noch Administratoren und Windows selbst; Datenbank, Sicherungen, Konfiguration und Einrichtungscode sind für
  andere auch nicht mehr lesbar,
- entfernt Versionen in `releases`, die keine Umgebung benutzt (sie werden bei Bedarf neu geladen und geprüft).

Haben auf dem Rechner auch andere ein Windows-Konto, das Programm für diesen einen Aufruf frisch laden und die Prüfsumme vergleichen
(wie bei der Erstinstallation, Schritt 1) und `.\twerp-betrieb.exe einrichten --umgebung prod` aus dem entpackten Ordner starten.

### Ablauf

1. **In Dev anmelden**, `SPAM` öffnen. „Jetzt prüfen“ fragt nach neuen Versionen; ohne Knopfdruck geschieht das höchstens einmal täglich
   (abschaltbar). Abgefragt wird nur die öffentliche Liste der Versionen, über Betrieb und Benutzer wird nichts gesendet.
2. Änderungen ansehen, „… einspielen“, Vorlauf wählen und mit dem eigenen Passwort bestätigen (Fehlversuche zählen für die Kontosperre).
3. Alle Angemeldeten sehen „Update in 5 Minuten, bitte sichern“. Bis zum Start lässt es sich abbrechen.
4. Der Betriebsdienst lädt das Paket, prüft die Prüfsumme, sichert die Datenbank, hält TW-ERP an, passt die Datenbank an, startet die neue
   Version und prüft sie. Offene Seiten sperren sich so lange, behalten ihre Eingaben und verbinden sich selbst wieder. Klappt etwas nicht,
   läuft die vorige Version mit der Datenbank von vor dem Update weiter; der Grund steht auf der Seite.
5. In Dev ausprobieren, dann dasselbe **in Prod**. Dort ist eine Version gesperrt, bis sie in Dev erfolgreich lief; über die Oberfläche
   lässt sich das nicht übergehen.

Nach einem Update von Prod übernimmt der Betriebsdienst die neue Version auch für sich und startet dafür kurz neu. Demobenutzer können keine
Updates starten, weil ihre Passwörter bekannt sind. Die Seite führt Protokoll: wer, wann, von, auf, Ergebnis.

### Was dabei sicher ist und was nicht

- TW-ERP legt nur einen Auftrag mit Umgebung, Version, Benutzer und Zeit ab. Der Betriebsdienst prüft alles selbst: strenges Format, nur neuere
  Versionen `JJJJ.M.N`, nur die eigene Umgebung, Prod nur nach Dev, höchstens 10 Minuten alt, jeder Auftrag einmal, nie zwei Updates zugleich.
  Die Bezugsquelle steht nur in `C:\TW-ERP\betrieb\konfig\betriebsdienst.json` (nur Administratoren).
- Vor jedem Lauf prüft er, dass kein niedriger berechtigtes Konto die Programmordner ändern kann; sonst lehnt er ab und nennt den Ordner.
- **Grenze:** Paket und Prüfsumme stammen aus derselben Quelle. Die Prüfsumme erkennt Übertragungsfehler, aber kein absichtlich
  untergeschobenes Release: Wer dort veröffentlichen kann, bestimmt, was auf diesem Rechner mit Systemrechten läuft – auch schon beim Update
  von Dev. Eine Signatur der Pakete ist noch offen.

### Notfall

| Lage | Was tun (PowerShell als Administrator) |
|---|---|
| „Der Betriebsdienst antwortet nicht“ | `Start-Service TwErp-Betrieb`; Ursache in `C:\TW-ERP\betrieb\intern\dienst.log` |
| „Ein unterbrochenes Update … ließ sich noch nicht aufräumen“ | Der Dienst versucht es jede Minute erneut. Läuft die Datenbank (`Get-Service TwErp-*-pg`)? Der Grund steht im selben Protokoll |
| Strom weg während eines Updates | nichts: der Betriebsdienst stellt beim Hochfahren den vorigen Stand her |
| „Unsichere Dateirechte“ | den Einrichtungsbefehl oben noch einmal ausführen |
| „Lauf-Marke … unlesbar oder zeigt aus der Installation heraus“ | `twerp-betrieb.exe status --umgebung <umg>`; läuft die gewünschte Version, die genannte Datei löschen, sonst vorher mit der Sicherung `vor-update-…` zurück |
| Betriebsdienst startet nach seinem eigenen Update nicht mehr | die vorige Kopie liegt in `C:\TW-ERP\betrieb\programme\`: Verknüpfung `aktuell` darauf setzen: `cmd /c rmdir C:\TW-ERP\betrieb\aktuell`, `cmd /c mklink /J C:\TW-ERP\betrieb\aktuell C:\TW-ERP\betrieb\programme\<Version>`, `Start-Service TwErp-Betrieb` |
| Oberfläche ganz weg | Update und `zurueck` von Hand, siehe unten; der Betriebsdienst stört dabei nicht |
| Update über die Oberfläche nicht gewünscht | `Stop-Service TwErp-Betrieb`, `sc.exe delete TwErp-Betrieb`; nur die Versionsabfrage: `VersionspruefungErlaubt` in `betriebsdienst.json` auf `false` und den Dienst neu starten |

## Update von Hand: erst Dev, dann Prod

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
| Update unterbrochen (Strom, Strg+C) | der Betriebsdienst stellt beim nächsten Start den alten Stand her, ohne ihn der nächste Aufruf des Werkzeugs |
| Betriebsdienst oder ein zweites Fenster arbeitet gerade | Abbruch, nichts geändert (Exit 8) |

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
`vor-update-<version>-<zeit>.dump`. Eine beliebige Sicherung derselben Umgebung spielt `ruecksichern --umgebung prod --datei <datei>` ein (nennt erst, was
passieren würde; mit `--bestaetigt` ersetzt es alle Daten und gleicht danach ab). Nächtliche Sicherungen gibt es [auf dem Linux-Server](#5-sicherungen);
unter Windows bei Bedarf `sichern` von Hand.

Abgelegte Dokumente (Zeichnungen, STEP, E-Mails) liegen in der Datenbank und sind in jeder Sicherung enthalten; es gibt keinen Ordner, den man zusätzlich
kopieren muss. Sicherung und Update dauern dadurch mit der Menge der Dateien länger (rund anderthalb Minuten je GB). Größte Datei: `Dokumente:MaxMegabyte` in
`twerp.json` (Vorgabe 50), wirksam nach einem Neustart des Dienstes.

**Zeichnungen auslesen** läuft vollständig auf diesem Rechner, ohne Netz, in einem eigenen, eingesperrten Programm (`twerp-auslesen`) aus dem Programmordner. Es braucht nichts Zusätzliches: „Benutzer“
dürfen den Programmordner lesen, das setzt `einrichten` ohnehin. Dauer rund 0,2 s je PDF, 1 bis 3 s je Scan; ein Kern je Datei ist dabei ausgelastet, zwei Dateien laufen zugleich (`Auslesen:Gleichzeitig`).
Dasselbe Programm liest E-Mails (.eml, .msg) und Briefe; dabei wird nichts aus dem Netz nachgeladen. Ausschalten je Mandant in SM36 („Zeichnungen auslesen“, „Anfrage aus Mail und Text vorschlagen“); erfassen und ablegen geht dann von Hand weiter. Meldet die Oberfläche „steht auf diesem Server nicht zur Verfügung“, nennt das Protokoll des
Dienstes den Grund: Das Programm fehlt, oder der Schutz lässt sich nicht einrichten. Ungeschützt gelesen wird nie. Dateien, die jemand hochlädt und nie übernimmt, löscht der Dienst nach drei Tagen
(`Dokumente:EingangStunden`). Lizenzhinweise der mitgelieferten Programme: `THIRD-PARTY-NOTICES.txt` im Programmordner.

## Auf einem Linux-Server

Für den Dauerbetrieb: TW-ERP läuft Tag und Nacht, alle Arbeitsplätze öffnen es über einen Namen im Netz mit HTTPS. Die Anleitung setzt keine
Linux-Kenntnisse voraus; die Befehle lassen sich zeilenweise kopieren. `erp.example` und `erp-dev.example` stehen für Ihre eigenen Namen.

### 1. Maschine vorbereiten

Nötig ist ein frisches **Debian 13** (64 Bit, Intel oder AMD), **eine Maschine je Umgebung**: eine für Prod, eine für Dev.

| | empfohlen |
|---|---|
| Art | **virtuelle Maschine** |
| Prod | 2 Kerne, 3 GB Arbeitsspeicher, 40 GB Platte (mehr, wenn viele Zeichnungen abgelegt werden) |
| Dev | 2 Kerne, 2 GB Arbeitsspeicher, 20 GB Platte |

Warum eine virtuelle Maschine: Zeichnungen und E-Mails von außen liest TW-ERP in einem eingesperrten Programm, und die Sperre setzt der Kern des
Betriebssystems durch. In einer virtuellen Maschine ist das ein eigener Kern, in einem Container der des Rechners darunter. Ein **unprivilegierter
Container** geht auch und braucht weniger Speicher; dann in seinen Einstellungen am besten gleich die Verschachtelung („nesting“) einschalten. Manche Rechner
brauchen sie; fehlt sie dort, sagt es die Einrichtung. Container für einzelne Programme (ohne systemd) gehen nicht.

Beim Installieren von Debian genügen „SSH-Server“ und „Standard-Systemwerkzeuge“, keine grafische Oberfläche. Dann:

1. Der Maschine im Router immer dieselbe IP-Adresse geben.
2. Im Router (oder im eigenen Namensdienst) den Namen eintragen, z. B. `erp.example` → Adresse der Prod-Maschine, `erp-dev.example` → Dev-Maschine.
3. An einem Arbeitsplatz prüfen: `ping erp.example` zeigt die richtige Adresse.

### 2. Einrichten

An der Maschine anmelden (z. B. `ssh benutzer@erp.example`) und zu root wechseln (`su -`, Passwort von root; auf manchen Systemen `sudo -i`). Dann,
mit der Version, die eingerichtet werden soll:

```bash
V=2027.1.3
apt-get update && apt-get install -y curl
curl -fLO "https://github.com/TimoW1989/TW-ERP/releases/download/v$V/TW-ERP-$V-server-einrichten.sh"
bash "TW-ERP-$V-server-einrichten.sh" --umgebung prod --adresse erp.example
```

Auf der Dev-Maschine genauso mit `--umgebung dev --adresse erp-dev.example`. **Zuerst Dev einrichten**, dann Prod mit dem Zusatz
`--partner erp-dev.example`: So weiß Prod, welche Versionen in Dev schon laufen, und die Anmeldeseite bietet beide Umgebungen an. Auf Dev zeigt
`--partner erp.example` zurück auf Prod.

Das dauert wenige Minuten und richtet ein: PostgreSQL 18 mit eigenem Datenbank-Cluster, TW-ERP als Dienst unter einem eigenen Benutzer ohne Rechte, den
Reverse Proxy mit HTTPS und eigener Zertifizierungsstelle, die nächtliche Sicherung, den Betriebsdienst für Updates und die deutsche Zeitzone. Von
außen erreichbar sind nur HTTPS (443) und HTTP (80, leitet um); TW-ERP und die Datenbank hören nur auf die Maschine selbst.

- Bricht die Einrichtung ab (Netz weg, Fenster zu), denselben Befehl noch einmal ausführen; in einem neuen Fenster zuerst wieder die Zeile `V=…`.
- Ab jetzt gibt es auf der Maschine den Befehl `twerp-betrieb`. Mit ihm lässt sich die **Einrichtung wiederholen**, das Skript braucht es dafür nicht mehr:
  `twerp-betrieb einrichten --umgebung prod`. Er ergänzt, was fehlt, und ändert sonst nichts („Nichts zu tun“).
- Steht am Ende **„Leseschutz … wirksam“**, ist auch das Auslesen von Zeichnungen und E-Mails bereit. Eine **WARNUNG zum Leseschutz** heißt: TW-ERP läuft,
  liest aber nichts aus, weil es das nie ungeschützt tut.
- Prod und Dev auf **einer** Maschine geht ebenfalls: den Befehl zweimal ausführen, mit zwei verschiedenen Namen und ohne `--partner`.

### 3. Geräten das Zertifikat bekannt machen

Es gibt zwei Wege. Nach der Einrichtung gilt der linke; wechseln lässt sich jederzeit, auch zurück, und jede Umgebung für sich.

| | eigene Zertifizierungsstelle | [öffentliches Zertifikat](#3b-stattdessen-eigene-domain-mit-öffentlichem-zertifikat) |
|---|---|---|
| Nötig | nichts weiter | eine eigene Internet-Domain, deren DNS-Anbieter einen Zugangsschlüssel für Programme ausgibt |
| Auf jedem Gerät | Zertifikat einmal installieren | nichts |
| Internet | nicht nötig | die Maschine muss hinaus können, von außen erreichbar ist nichts |
| Passt für | wenige, eigene Geräte; Netz ohne Internet | viele Geräte, Tablets, Gäste |

Für die eigene Zertifizierungsstelle: Sie gehört nur Ihnen, deshalb warnt jeder Browser, bis das Gerät sie kennt. Einmal je Gerät `http://erp.example/stammzertifikat.crt`
öffnen und das Zertifikat „TW-ERP Stammzertifikat“ installieren (für Dev noch einmal mit dessen Namen):

| Gerät | Weg |
|---|---|
| Windows | Datei öffnen → Zertifikat installieren → Lokaler Computer → „Alle Zertifikate in folgendem Speicher“ → **Vertrauenswürdige Stammzertifizierungsstellen** |
| macOS | Datei öffnen (Schlüsselbundverwaltung, Schlüsselbund „System“) → Zertifikat doppelt anklicken → Vertrauen → **Immer vertrauen** |
| iPhone, iPad | Datei in Safari öffnen → Einstellungen → Profil geladen → installieren; danach Einstellungen → Allgemein → Info → **Zertifikatsvertrauenseinstellungen** → einschalten |
| Android | Datei laden → Einstellungen → Sicherheit → Verschlüsselung → Zertifikat installieren → **CA-Zertifikat** |

Firefox übernimmt unter Windows und macOS die Einstellung des Systems. Danach den Browser neu starten. Das Zertifikat gilt zehn Jahre; der geheime
Schlüssel dazu verlässt die Maschine nie. Wer sichergehen will, vergleicht den Fingerabdruck:
`openssl x509 -noout -fingerprint -sha256 -in /opt/twerp/oeffentlich/stammzertifikat.crt`.

### 3b. Stattdessen: eigene Domain mit öffentlichem Zertifikat

Ein öffentlicher Zertifikatsdienst (Let's Encrypt) bestätigt, dass Ihnen die Domain gehört. Der Nachweis ist ein kurzlebiger Eintrag im DNS der Domain;
den setzt und löscht das Programm [lego](https://github.com/go-acme/lego) (MIT-Lizenz). Der Befehl lädt es beim ersten Mal von github.com, in fester Version und mit
geprüfter Prüfsumme, nach `/opt/twerp/betrieb/lego/`; neuere Versionen kommen mit den Updates von TW-ERP. Ein Konto oder eine E-Mail-Adresse braucht es nicht.
Mit dem ersten Abruf stimmen Sie den Nutzungsbedingungen des Dienstes zu. `firma.example` steht für Ihre Domain.

**0. Nur bei Servern mit 2027.1.3 oder älter: zuerst das Update.** Mit 2027.1.3 gehen Cloudflare und einige andere Anbieter nicht. Der Befehl `twerp-betrieb` folgt der Version in Prod (ohne Prod auf der
Maschine: der in Dev). Also erst Dev aktualisieren und prüfen, **dann auch Prod**. Beides über die Oberfläche (SPAM) eingespielt, kennt `twerp-betrieb` den neuen Befehl
kurz danach. Wer Prod von Hand mit `twerp-betrieb aktualisieren` einspielt, führt danach `systemctl restart TwErp-Betrieb` aus und wartet eine halbe Minute.
`twerp-betrieb version` zeigt dann die neue Version. „Unbekanntes Argument '--probe'“ oder „Unbekannter Befehl“ heißt: noch die alte.

**1. Name eintragen.** `erp.firma.example` und `erp-dev.firma.example` müssen im eigenen Netz zur **internen** Adresse der Maschine führen. Entweder im Router
oder eigenen Namensdienst eintragen, oder als A-Eintrag beim DNS-Anbieter der Domain. Dabei beachten:

- Bietet der Anbieter an, den Verkehr über sich zu leiten (Proxy), das für diese Namen ausschalten („nur DNS“).
- Viele Router verwerfen Antworten aus dem Internet, die auf interne Adressen zeigen (**DNS-Rebind-Schutz**). Dann dort `erp.firma.example` und
  `erp-dev.firma.example` als Ausnahme eintragen, nicht die ganze Domain und nicht den Schutz abschalten.
- Mit `ping erp.firma.example` an einem Arbeitsplatz prüfen.

**2. Zugangsschlüssel anlegen.** Beim DNS-Anbieter einen eigenen Schlüssel nur für TW-ERP erzeugen, so eng wie möglich: nur diese eine Domain, nur DNS-Einträge
ändern, nie der Hauptschlüssel des Kontos. Wer ihn hat, kann alle Einträge der Domain ändern, auch die anderer Dienste. Kennung und Variablennamen Ihres Anbieters
stehen in der [Liste von lego](https://go-acme.github.io/lego/dns/). Drei Beispiele:

| Anbieter | `--anbieter` | `--zugang` | Rechte |
|---|---|---|---|
| Cloudflare | `cloudflare` | `CF_DNS_API_TOKEN` | API-Token mit „Zone – DNS – Bearbeiten“ und „Zone – Zone – Lesen“, Ressource: nur diese Zone. Die Vorlage „Edit zone DNS“ bringt nur das erste mit |
| IONOS | `ionos` | `IONOS_API_KEY` | eigener API-Schlüssel, einzugeben als `Präfix.Geheimnis` mit dem Punkt dazwischen |
| eigener Namensserver (BIND) | `rfc2136` | `RFC2136_NAMESERVER,RFC2136_TSIG_ALGORITHM,RFC2136_TSIG_KEY,RFC2136_TSIG_SECRET` | nur TXT unter `_acme-challenge.erp.firma.example` |

**3. Ausprobieren, dann umstellen.** Als root, bei Prod und Dev auf einer Maschine erst Dev:

```bash
twerp-betrieb zertifikat --umgebung dev --art oeffentlich --adresse erp-dev.firma.example --anbieter cloudflare --zugang CF_DNS_API_TOKEN --probe
twerp-betrieb zertifikat --umgebung dev --art oeffentlich --adresse erp-dev.firma.example
twerp-betrieb zertifikat --umgebung prod --art oeffentlich --adresse erp.firma.example
systemctl restart TwErp-dev
```

Der erste Befehl fragt verdeckt nach dem Schlüssel; **nie gehört er in die Befehlszeile**. Er holt ein Übungszertifikat und stellt nichts um. Warnt er, der Name
führe nicht zu dieser Maschine, zuerst Punkt 1 in Ordnung bringen: Nach dem Umstellen gilt nur noch der neue Name. Der zweite holt das
echte, prüft es, stellt um und ruft TW-ERP darüber auf. Der dritte benutzt denselben Schlüssel ohne neue Eingabe. Der Neustart am Ende gibt der Umgebungswahl
von Dev den neuen Namen von Prod. TW-ERP ist je Umstellung einige Sekunden weg. Geht etwas schief, läuft alles wie vorher weiter und die Meldung nennt den Grund.
Wiederholen schadet nicht: Ein gültiges Zertifikat holt der Befehl nicht noch einmal. Fiel mittendrin der Strom aus oder wurde der Befehl hart beendet, denselben Befehl noch einmal ausführen. Antwortet der Browser danach nicht: `systemctl restart caddy`.

Auf **zwei Maschinen** je Maschine dasselbe mit ihrer Umgebung und dem Schlüssel; danach auf der anderen den neuen Namen nennen, z. B. auf Prod
`twerp-betrieb einrichten --umgebung prod --partner erp-dev.firma.example`.

**Was sich mit dem Namen ändert:** Der alte gilt nicht mehr. Alle melden sich neu an, Lesezeichen sind anzupassen, Tablets mit Gerätekopplung koppeln Sie neu.
Daten, Benutzer und Passwörter bleiben. Wer den bisherigen Namen behält, lässt `--adresse` weg und spart das; das geht nur, wenn er schon zur eigenen Domain gehört.

**Gut zu wissen:**

- **Die Namen werden öffentlich.** Jedes öffentliche Zertifikat steht in für alle lesbaren Listen, dauerhaft. Erreichbar ist TW-ERP dadurch nicht, aber der Name sollte
  nichts verraten.
- **Verlängert wird von selbst**, täglich geprüft und ab dem letzten Drittel der Laufzeit (unter zehn Tagen ab der Hälfte). Klappt es bis zum letzten Viertel nicht,
  warnt TW-ERP wie bei der Sicherung: in SPAM, mit einem Streifen für Systemverwalter und in `twerp-betrieb status`. Bei 90 Tagen bleiben dann gut drei Wochen.
  Sofort versuchen: `twerp-betrieb zertifikat --umgebung prod`; den Grund der letzten Nacht zeigt `journalctl -u TwErp-prod-zertifikat -n 50`.
- **Neuer Schlüssel** beim Anbieter: den Befehl mit `--art oeffentlich`, `--anbieter` und `--zugang` wiederholen. Ist das Zertifikat noch lange gültig, mit `--probe`
  prüfen, ob der neue Schlüssel geht.
- Der Schlüssel liegt nur für root lesbar in `/opt/twerp/betrieb/konfig/dns-zugang.json`, unverschlüsselt: Eine Kopie der ganzen Maschine enthält ihn.
- **Zurück:** `twerp-betrieb zertifikat --umgebung prod --art eigen --adresse erp.example`, danach Schritt 3 auf den Geräten. Braucht ihn keine Umgebung mehr, wird der
  Schlüssel gelöscht; beim Anbieter sperren Sie ihn selbst.

### 4a. Neu anfangen

`cat /opt/twerp/prod/daten/einrichtung.txt` zeigt den Einrichtungscode. `https://erp.example` öffnen, Code eingeben, ersten Systemverwalter anlegen – wie unter
Windows.

### 4b. Bestehende Windows-Installation übernehmen

Alles, was Sie erfasst haben, steht in der Datenbank: auch Zeichnungen, E-Mails, Benutzer, Passwörter und Anmeldeschlüssel. Eine Sicherung genügt also,
und nichts davon ist an den alten Rechner gebunden. Die alte Installation bleibt unverändert, bis Sie sie selbst entfernen.

1. Die Version auf dem Server muss **gleich oder neuer** sein als die unter Windows; sonst bricht das Einspielen ab, ohne etwas zu ändern.
2. **Auf dem Windows-Rechner** (PowerShell als Administrator) TW-ERP anhalten, damit niemand mehr etwas erfasst, und sichern:

   ```powershell
   Stop-Service TwErp-prod
   & "C:\TW-ERP\prod\aktuell\twerp-betrieb.exe" sichern --umgebung prod
   ```

   Die letzte Zeile der Ausgabe nennt die Datei, z. B. `C:\TW-ERP\prod\sicherungen\manuell-20270105-180000.dump`.
3. Auf den Server kopieren (im selben Fenster; der Doppelpunkt am Ende gehört dazu):

   ```powershell
   scp C:\TW-ERP\prod\sicherungen\manuell-20270105-180000.dump benutzer@erp.example:
   ```

4. **Auf dem Server** (als root) erst ansehen, was passieren würde, dann einspielen:

   ```bash
   twerp-betrieb ruecksichern --umgebung prod --datei /home/benutzer/manuell-20270105-180000.dump
   twerp-betrieb ruecksichern --umgebung prod --datei /home/benutzer/manuell-20270105-180000.dump --bestaetigt
   ```

   Der erste Befehl endet mit „Zum Ausführen erneut mit --bestaetigt aufrufen“ und ändert nichts. Der zweite hält TW-ERP an, bis er fertig ist.
   Danach steht dort **„Abgleich: alles angekommen“**. Dafür sichert das Werkzeug den neuen Stand und vergleicht ihn Tabelle für Tabelle mit der
   Vorlage: Zahl der Zeilen, Inhalt samt aller abgelegten Dateien, Zählerstände. Die Liste liegt in `/opt/twerp/prod/logs/abgleich-….txt`. Weicht etwas
   ab, kommt der vorige Stand zurück und die Meldung nennt die Stelle.
5. `https://erp.example` öffnen und mit dem gewohnten Benutzer und Passwort anmelden. Ein paar Belege und eine Zeichnung ansehen.
6. Erst wenn alles stimmt: unter Windows `Set-Service TwErp-prod -StartupType Disabled`, damit niemand versehentlich im alten Stand weiterarbeitet. Die
   Kopie auf dem Server löschen (`rm /home/benutzer/manuell-….dump`).

Dev genauso mit `dev` statt `prod`; oder Dev frisch beginnen, es enthält nur Demodaten. Prod-Daten lassen sich nicht nach Dev einspielen und umgekehrt.

Nicht in der Sicherung stehen von Hand geänderte Einträge in `C:\TW-ERP\prod\konfig\twerp.json` (z. B. `Dokumente:MaxMegabyte`) und in
`C:\TW-ERP\betrieb\konfig\betriebsdienst.json`. Wer dort etwas geändert hat, trägt es in `/opt/twerp/prod/konfig/twerp.json` nach und startet mit
`systemctl restart TwErp-prod` neu. Die Datenbankverbindung darin nie übernehmen. Tablets mit Gerätekopplung koppeln Sie neu, weil sich die Adresse ändert.

### 5. Sicherungen

Jede Nacht gegen ein Uhr entsteht eine geprüfte Sicherung in `/opt/twerp/<umg>/sicherungen/`. Prod behält 14 Nächte und acht Wochen, Dev drei Nächte, dazu
die letzten fünf vor einem Update; was Sie mit `sichern` von Hand anlegen, bleibt immer. War die Maschine nachts aus, holt sie es beim Start nach.

Scheitert eine nächtliche Sicherung, versucht sie es noch einige Male. Die Transaktion SPAM zeigt, wann die letzte gute lief. **Ist sie gescheitert, älter als
36 Stunden oder nie gelaufen, warnt TW-ERP** dort und mit einem Streifen über jeder Seite; das sehen nur Systemverwalter mit dem Recht für Updates. Als root nachholen:

```bash
twerp-betrieb sichern --umgebung prod --naechtlich
```

Gelingt es, verschwindet die Warnung nach einer halben Minute; sonst nennt der Befehl den Grund. Den der vergangenen Nacht zeigt
`journalctl -u TwErp-prod-sicherung -n 50`, den nächsten Termin `systemctl list-timers TwErp-prod-sicherung.timer`. Eine Sicherung von Hand ohne `--naechtlich`
oder vor einem Update zählt dafür nicht. War die Maschine länger aus, steht die Warnung da, bis die nachgeholte Sicherung fertig ist. TW-ERP verschickt keine
E-Mail, und solange der Betriebsdienst nicht antwortet, sagt es zur Sicherung nichts; `twerp-betrieb status` geht immer.

**Diese Sicherungen liegen auf derselben Maschine.** Gegen einen Defekt hilft nur eine Kopie an einem anderen Ort: entweder die ganze Maschine sichern
(das kann jeder Virtualisierer) oder den Ordner `sicherungen` regelmäßig wegkopieren. Einmal ausprobieren, ob sich eine Kopie wieder einspielen lässt.

```bash
twerp-betrieb status --umgebung prod                                     # nennt auch die letzte Sicherung und warnt, wenn die nächtliche fehlt
twerp-betrieb sichern --umgebung prod
twerp-betrieb ruecksichern --umgebung prod --datei <datei> --bestaetigt  # ersetzt alle Daten; der bisherige Stand wird vorher gesichert
```

### 6. Updates

Wie unter Windows: in Dev über die Oberfläche (Transaktion SPAM) einspielen und prüfen, dann in Prod. Von Hand:

```bash
twerp-betrieb aktualisieren --umgebung dev --version 2027.1.3
twerp-betrieb zurueck --umgebung dev --bestaetigt
```

Prüfsumme, Sicherung vorher und automatischer Rückfall bei Fehlern sind dieselben. Bei zwei Maschinen fragt Prod alle fünf Minuten, was in Dev gesund läuft
(`--partner` beim Einrichten); nur das bietet es an. Hat Dev ein öffentliches Zertifikat, genügt das. Sonst gilt nur das Zertifikat, das Prod beim Einrichten von Dev geholt hat. Wurde Dev neu aufgesetzt,
auf Prod `/opt/twerp/betrieb/konfig/dev-stammzertifikat.crt` löschen, danach `twerp-betrieb einrichten --umgebung prod --partner erp-dev.example`.

Das Betriebssystem etwa monatlich aktualisieren, abends: `apt-get update && apt-get upgrade`, danach `reboot`. TW-ERP startet von selbst.

### 7. Wenn etwas nicht geht

| Anzeichen | Abhilfe |
|---|---|
| Browser findet die Adresse nicht | Namen im Router prüfen; `ping erp.example` |
| Browser warnt vor der Verbindung | Schritt 3 auf diesem Gerät, danach Browser neu starten; mit öffentlichem Zertifikat `twerp-betrieb status --umgebung prod` |
| Name der eigenen Domain geht im Büro nicht, unterwegs aber schon | DNS-Rebind-Schutz des Routers ([3b](#3b-stattdessen-eigene-domain-mit-öffentlichem-zertifikat), Punkt 1) |
| Oberfläche: „Das Zertifikat läuft bald ab“ oder „… ist abgelaufen“ | `twerp-betrieb zertifikat --umgebung prod`; der Befehl verlängert oder nennt den Grund |
| „lego … ließ sich nicht laden“ | Die Maschine muss `github.com` erreichen; Internet, Proxy und Firewall prüfen, dann den Befehl wiederholen |
| „lego kennt den DNS-Anbieter … nicht“ mit 2027.1.3, obwohl er in der Liste steht | erst auf 2027.1.4 oder neuer aktualisieren, auch Prod (3b, Punkt 0). Ein dabei installiertes Paket `lego` der Distribution wird nicht mehr benutzt und darf weg |
| „… hat den Zugang abgelehnt“ | Schlüssel beim DNS-Anbieter prüfen oder neu anlegen, dann wie in 3b mit `--anbieter` und `--zugang` neu angeben |
| „… gehört zu keiner Domain, die dieser Zugang verwalten darf“ | Schreibweise des Namens und Rechte des Schlüssels prüfen. Leitet beim DNS-Anbieter ein Stern-Eintrag (`*.firma.example`, CNAME) auf eine fremde Domain, dort zusätzlich die A-Einträge aus 3b, Punkt 1 anlegen |
| „Ratenbegrenzung“ | bis zur genannten Zeit warten, zum Ausprobieren `--probe` benutzen |
| Browser meldet Fehler 502 | TW-ERP startet noch oder steht: `twerp-betrieb status --umgebung prod`, dann `journalctl -u TwErp-prod -n 50` |
| „Dieser Container erlaubt dem System nicht, Dienste abzuschotten“ | Verschachtelung einschalten, Container neu starten, Befehl wiederholen |
| Oberfläche: „Die nächtliche Sicherung ist ausgefallen“ oder „… gescheitert“ | `twerp-betrieb sichern --umgebung prod --naechtlich`; der Befehl holt sie nach oder nennt den Grund ([Sicherungen](#5-sicherungen)) |
| Zeichnungen werden nicht ausgelesen | `twerp-betrieb einrichten --umgebung prod`; der Befehl prüft den Leseschutz und nennt den Grund |
| Oberfläche: „Der Betriebsdienst antwortet nicht“ | `systemctl restart TwErp-Betrieb`; Protokoll: `/opt/twerp/betrieb/intern/dienst.log` |
| Anderer Name gewünscht | `twerp-betrieb einrichten --umgebung prod --adresse neu.example`; mit öffentlichem Zertifikat `twerp-betrieb zertifikat --umgebung prod --art oeffentlich --adresse neu.firma.example` |
| `twerp-betrieb`: „Befehl nicht gefunden“ oder „Bitte als root ausführen“ | zu root wechseln mit `su -` (der Strich gehört dazu) oder `sudo -i` |
| Einspielen oder Update brach ab (Strom weg, Fenster zu) | nichts tun: Der Betriebsdienst stellt binnen weniger Minuten den vorigen Stand her; `twerp-betrieb status --umgebung prod` |
| Datenbank oder Maschine defekt | neue Maschine wie in Schritt 2 einrichten, dann die jüngste Kopie einer Sicherung einspielen wie in Schritt 4b, Punkt 4. Geräten das neue Zertifikat bekannt machen (Schritt 3) oder 3b wiederholen |

Dienste: `TwErp-prod`, `TwErp-prod-pg` (Datenbank), `TwErp-Betrieb`, `caddy` (Reverse Proxy), `TwErp-prod-sicherung.timer`,
mit öffentlichem Zertifikat `TwErp-prod-zertifikat.timer`. Alles von TW-ERP liegt unter `/opt/twerp`,
gegliedert wie unter [Ordner](#ordner), die Dienste in `/etc/systemd/system/TwErp-*`, der Reverse Proxy in `/etc/caddy/twerp/`. Eigene Änderungen an einem Dienst nur mit
`systemctl edit TwErp-prod`; die Dateien selbst setzt `einrichten` zurück.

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
C:\TW-ERP\betrieb\aktuell          Verknüpfung auf das Programm des Betriebsdienstes in programme\<version>
C:\TW-ERP\betrieb\konfig           betriebsdienst.json: Bezugsquelle, Gültigkeit der Aufträge – nur Administratoren
C:\TW-ERP\betrieb\intern           Gedächtnis, Laufsperre, dienst.log – nur Administratoren
C:\TW-ERP\betrieb\auftraege\<umg>  Aufträge: der TW-ERP-Dienst dieser Umgebung darf nur Dateien anlegen
C:\TW-ERP\betrieb\zustand\<umg>    zustand.json: der TW-ERP-Dienst dieser Umgebung darf nur lesen
```

Nur auf dem Linux-Server mit öffentlichem Zertifikat: `/opt/twerp/zertifikate/<umg>/` (Zertifikat samt Schlüssel, nur root und der Reverse Proxy) in
`/opt/twerp/betrieb/lego/` das Programm, das sie holt, sowie in `/opt/twerp/betrieb/konfig/` `zertifikat-<umg>.json` (Name, Zertifikatsdienst) und `dns-zugang.json` (nur root).

## Entfernen (falls nötig)

Als Administrator, z. B. für Dev: `sc.exe stop TwErp-dev`, `sc.exe delete TwErp-dev`,
`sc.exe stop TwErp-dev-pg`, `sc.exe delete TwErp-dev-pg`, danach `C:\TW-ERP\dev` löschen. Bei Prod vorher sichern.
Den Betriebsdienst (`TwErp-Betrieb`, `C:\TW-ERP\betrieb`) erst mit der letzten Umgebung entfernen.

## Neues Release veröffentlichen (Entwicklung)

Version in `Directory.Build.props` setzen (`JJJJ.M.N`), committen, Tag `v<Version>` pushen. Der Workflow
`.github/workflows/release.yml` baut beide Pakete (`win-x64`, `linux-x64`), das Einrichtungsskript für Server, `SHA256SUMS` und `CHANGES.md` und legt
ein **Prerelease** an. Vorher `tools-dotnet/freigabe.ps1`: Es prüft auch, dass das Auslesen aus dem fertigen, schreibgeschützten Paket läuft. Nach der Dev-Abnahme kann der Prerelease-Haken entfernt werden
(`gh release edit v<Version> --prerelease=false`); geprüft wird das vom Werkzeug erst ab Paket 2.
