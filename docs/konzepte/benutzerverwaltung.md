# Konzept Benutzerverwaltung

Stand 21.12.2026. Umsetzungsvorlage für Backlog-Punkt 2 in zwei Paketen (A, B). Zielbetrieb: ein Server im
Firmennetz, Zugriff per Browser, Werker-Tablets im Kiosk-Modus, kein Cloud-Dienst. Wo eine Annahme über das
Framework steht („prüfen“), zuerst mit einem kleinen Test absichern.

## 1 Entscheidungen

| Thema | Entscheidung | Begründung |
|---|---|---|
| Bibliothek | ASP.NET Core Identity, nur der Kern: `AddIdentityCore<Benutzer>()` mit `UserManager`, `SignInManager`, Passwort-Hasher (PBKDF2), Sperre, Sicherheitsstempel. **Keine** Identity-Rollen, keine Identity-UI, keine `MapIdentityApi`-Endpunkte. | Hash, Sperre und Stempel sind erprobt; Rollen/Berechtigungen brauchen Mandantenbezug und Modul-Katalog, das kann Identity nicht. |
| Speicher | Eigener `BenutzerDbContext : ModulDbContext` im Schema **`benutzer`**, Projekt `TwErp.Kernel.Data` (Ordner `Benutzer/`), eigene Migrationshistorie. Store: `UserOnlyStore<Benutzer, BenutzerDbContext, Guid>` (braucht nur einen `DbContext`, kein `IdentityDbContext` – prüfen). Migrationsreihenfolge kern → benutzer → Module. | Bleibt im Muster „Schema je Kontext“, Schemapräfix der Tests und snake_case wirken unverändert. `kern` bleibt der reine Mandantenstamm. |
| Sitzung | **Cookie** (`twerp.sitzung`, HttpOnly, SameSite=Strict, Secure wenn HTTPS), kein JWT/Token im Browser. | Gleiche Herkunft für SPA und API, serverseitig widerrufbar, kein Token im `localStorage`. |
| CSRF | Kein Antiforgery-Token. Stattdessen für alle Nicht-GET unter `/api`: Pflichtkopf `X-TW-Anfrage: 1`, `Sec-Fetch-Site` (falls gesendet) nur `same-origin`/`none`, Body nur JSON; CORS bleibt aus. Nur beim Cookie-Schema geprüft. | Fremde Seiten können ohne CORS keinen eigenen Kopf setzen; kein Token-Nachladen nach Anmeldung/Mandantenwechsel, kein Zustand. Antiforgery-Token nachrüsten, falls je Formular-Posts oder Uploads per `<form>` kommen. |
| Passwort | Mindestens 12 Zeichen, keine Zeichenklassen-Pflicht, nicht Benutzername/Produktname, kein erzwungener Wechsel nach Zeit. Vom Administrator gesetzte Passwörter müssen bei der ersten Anmeldung geändert werden (`passwort_wechsel_noetig`). | BSI/NIST: Länge statt Komplexität. |
| Sperre | 5 Fehlversuche → 15 min gesperrt (Identity-Lockout), Administrator kann entsperren. Zusätzlich Ratenbegrenzung der Anmelde-Endpunkte (10/min je IP, in Tests aus). Fehlermeldung immer gleich („Anmeldung nicht möglich“). | Zeitlich begrenzt, damit niemand den Administrator dauerhaft aussperren kann. |
| Sitzungsdauer | Büro: 8 h gleitend, höchstens 12 h absolut (Claim `beginn`, geprüft in `OnValidatePrincipal`), Sitzungscookie (endet mit dem Browser). Werker: 5 min gleitend, je Terminal einstellbar (1–60). Deaktivieren, Löschen und ein neues Passwort beenden bestehende Sitzungen mit ihrer nächsten Anfrage, auch wenn das Konto gleich wieder aktiv wird (`Sitzungsaenderungen`); Rollenentzug wirkt sofort. Unabhängig davon wird der Sicherheitsstempel alle 5 min geprüft. | Arbeitstag ohne Neuanmeldung; Terminal bleibt nie lange offen. |
| Schlüssel | Data-Protection-Schlüssel in `benutzer.schluessel` (`PersistKeysToDbContext`), sonst sind nach jedem Neustart alle abgemeldet. Ohne Datenbank flüchtig. | Serverinstallation bleibt in sich geschlossen (Sicherung = Datenbank). |
| Mandant | Benutzer sind installationsweit (Anmeldename eindeutig), Zuordnung Benutzer ↔ Mandant mit Rollen **je Mandant**. Aktiver Mandant = Claim `mandant` im Cookie; Wechsel stellt das Cookie neu aus. `MandantKontext` liest nur noch den Claim (bzw. `Setze` für Hintergrundarbeit). **`X-Mandant` entfällt im Produktivcode**; nur das Test-Schema (Abschnitt 5) wertet ihn weiter aus. | Mandant kann nicht mehr vom Client frei gewählt werden. |
| Werker | Registriertes Terminal (Gerätecookie) + Ausweisnummer + PIN, eingeschränkte Sitzung (Abschnitt 2.6). | PIN ist nur an bekannten Geräten nutzbar. |
| Windows/AD | Erweiterungspunkt: Tabelle `benutzer_login` (Anbieter, Schlüssel = SID) ist von Anfang an da; später Schema `Negotiate` an `GET /api/system/anmeldung/windows`, das den Benutzer über die SID findet und dasselbe Cookie ausstellt. Nichts davon in A/B bauen. | Berechtigungen bleiben in TW-ERP, AD liefert nur die Identität. |
| Ohne Datenbank | `Anmeldung:OhneDatenbank` = `Gast` (Standard nur in Development) oder `Gesperrt` (sonst). Gast = künstlicher Benutzer „gast“, Mandant 900, alle Berechtigungen; es gibt dann ohnehin nur Rechen-Endpunkte. | CI und E2E ohne PostgreSQL laufen unverändert weiter. |

## 2 Berechtigungsmodell

### 2.1 Schreibweise

`<modul>.<objekt>.<aktion>`, klein, ASCII, Regex `^[a-z]+(\.[a-z]+){2}$`; der erste Teil ist die Modulkennung
(Kern: `system`). Aktionen: `sehen`, `anlegen`, `aendern`, `loeschen`; Sonderaktionen ausgeschrieben
(`zuruecksetzen`, später `freigeben`, `buchen`). **Feldberechtigungen** sind eigene Schlüssel mit der Aktion `sehen`
auf einem Feldbündel (`kalkulation.details.sehen`). Keine Platzhalter, keine Verbote – nur Erlaubnisse, Summe über alle Rollen.

### 2.2 Deklaration im Manifest

```csharp
public sealed record Berechtigung(string Schluessel, string Bezeichnung, string Gruppe,
    bool IstFeld = false, bool AmTerminal = false,
    IReadOnlyList<string>? Voraussetzt = null,   // z. B. aendern setzt sehen voraus
    IReadOnlyList<string>? Felder = null);        // JSON-Feldnamen, die nur mit dieser Feldberechtigung ausgegeben werden

public sealed record ModuleManifest(string Id, string Name, string Version, IReadOnlyList<string> DependsOn,
    IReadOnlyList<Berechtigung>? Berechtigungen = null,
    IReadOnlyDictionary<string, IReadOnlyList<string>>? Rollen = null); // mitgelieferte Rolle → Schlüssel dieses Moduls
```

Rollennamen als Konstanten im Kern (`Systemrollen.Kalkulator` …). `ModuleCatalog` prüft beim Start: Schreibweise,
Präfix = Modulkennung, eindeutig, `Voraussetzt` und Rollenschlüssel existieren, jede Rolle erfüllt ihre
Voraussetzungen. Der Kern bringt seine `system.*`-Berechtigungen als `Kernberechtigungen` mit; `Berechtigungskatalog`
(Singleton) = Kern + alle Module. Der Katalog lebt nur im Code, nicht in der Datenbank.

### 2.3 Berechtigungen und mitgelieferte Rollen

A = Administrator, K = Kalkulator, AV = Arbeitsvorbereitung, V = Vertrieb, W = Werker, L = Nur lesen.

Die **Vertriebsleitung** (seit Welle 16) hat alle Rechte der Spalte V, dazu `angebot.angebot.freigeben`, `auftrag.auftrag.freigeben`, `auftrag.auftrag.stornieren` und `preise.liste.freigeben`. Kosten, Preisgrenzen, Einsatzpreise und Einstellungen sieht oder ändert sie
nicht. Ein Architekturtest hält fest, dass ihr kein Recht des Vertriebs fehlt. Hat eine Installation schon eine eigene Rolle dieses Namens, bleibt diese unverändert und die mitgelieferte entfällt dort.

| Schlüssel | Deckt ab | A | K | AV | V | W | L |
|---|---|---|---|---|---|---|---|
| `kalkulation.kalkulation.sehen` | Liste, Lesen, `/{id}/staffel` (ohne `details.sehen` nur im Bereich der gesicherten Mengen, 3.2), `/beispiel*`, `/detail/stamm`, `/detail/elementtypen`, `/detail/berechnen`, Detail lesen, `/arbeitsplaetze` | x | x | x | x |  | x |
| `kalkulation.kalkulation.anlegen` / `.aendern` | POST / PUT (auch Detail speichern); setzen `sehen` und `details.sehen` voraus | x | x | x |  |  |  |
| `kalkulation.kalkulation.loeschen` | DELETE; setzt `sehen` und `details.sehen` voraus | x | x |  |  |  |  |
| `kalkulation.zuschlaege.aendern` | Zuschläge und Gewinn: abweichende Sätze je Schemazeile, Schemawechsel einer gesicherten Kalkulation; prüfen POST/PUT selbst je nach Inhalt (sonst 403, nichts gesichert); setzt `sehen` und `details.sehen` voraus | x | x |  |  |  |  |
| `kalkulation.details.sehen` (Feld) | Rechnen mit freien Eingaben (`/berechnen`, `/staffel`, `/schemata/probe`), ungerundete Preise, Stundensätze, Zuschlagssätze, Gewinn, Schemazeilen, Material-/Fertigungs-/Herstell-/Selbstkosten, Kosten je Arbeitsgang, Freitext „Material (Rechenweg)“, Dokumente an der Kalkulation | x | x | x |  |  |  |
| `dms.dokument.sehen` / `.ablegen` / `.entfernen` (`sehen`: AmTerminal) | Dokumente, immer zusammen mit dem Recht am Objekt: am Zeichnungsindex das Artikelrecht, an der Kalkulation `kalkulation.details.sehen` | x | x | x | x / x / – | sehen | sehen |
| `vorgang.aufgabe.sehen` / `.bearbeiten` | Meine Aufgaben (SBWP) / annehmen, weitergeben, zurückstellen, erledigen | x | x | x | x |  |  |
| `vorgang.rueckfrage.sehen` / `.stellen` (AmTerminal) | Rückfragen am Objekt lesen / stellen; zusätzlich nur Beteiligte oder Leitung und mit dem Leserecht am Objekt | x | x | x | x | x | x |
| `vorgang.vertretung.pflegen` | Abwesenheit anderer eintragen; die eigene darf jeder | x |  |  |  |  |  |
| `kalkulation.schnittwerte.sehen` / `.aendern` | Schnittwerte lesen / ändern, Richtwerte übernehmen | x | x | x / x |  |  | x / – |
| `kalkulation.vorlagen.sehen` / `.aendern` | Bausteinbibliothek lesen / anlegen, löschen | x | x | x / – |  |  | x / – |
| `kalkulation.schema.sehen` / `.aendern` | Kalkulationsschemata lesen, mit `details.sehen` auch Proberechnung (KS02/KS03) / anlegen, Entwurf ändern, aktivieren, neue Version, Vorgabe (KS01); `.aendern` setzt `details.sehen` voraus | x | x |  |  |  | x / – |
| `kalkulation.verschnitt.rechnen` | Verschnittplan (KA31): Lagerplatten eines Werkstoffs lesen, rechnen, drucken; ohne Preise und Sätze | x | x | x | x |  |  |
| `ressourcen.arbeitsplatz.sehen` | Liste, Lesen, Kapazität (AmTerminal) | x | x | x |  | x | x |
| `ressourcen.arbeitsplatz.anlegen` / `.aendern` / `.loeschen` | POST / PUT / DELETE | x |  | x |  |  |  |
| `ressourcen.saetze.sehen` (Feld) | Maschinen-, Lohn-, Gesamtstundensatz, Kostenstelle, Energiepreise und Energiekosten, Anschaffungswert der Betriebsmittel | x | x | x |  |  |  |
| `ressourcen.stammdaten.sehen` / `.aendern` | Gruppen, Schichtmodelle, Energiepreise (pflegen nur zusammen mit `saetze.sehen`) | x | x / – | x |  |  | x / – |
| `ressourcen.presszeit.aendern` | Presszeiten (OP4P) pflegen; ansehen und Auskunft mit `ressourcen.arbeitsplatz.sehen` | x |  | x |  |  |  |
| `ressourcen.kalender.sehen` / `.aendern` | Betriebskalender, Feiertagsvorschlag (sehen: AmTerminal) | x | x / – | x |  | x / – | x / – |
| `ressourcen.betriebsmittel.sehen` | Betriebsmittel CF02/CF03, Liste, Änderungen (AmTerminal) | x | x | x |  | x | x |
| `ressourcen.betriebsmittel.anlegen` / `.aendern` / `.loeschen` | CF01, PUT, DELETE | x |  | x |  |  |  |
| `material.werkstoff.*`, `material.artikel.*` (`sehen`: AmTerminal) | Werkstoffe, Artikel, Umrechnung, Proberechner (Kern-Datenmodell Paket A) | x | x | x | sehen |  sehen | sehen |
| `material.vorartikel.anlegen` | Vorartikel erfassen, selbst erfasste bis zur Freigabe berichtigen (fremde: `material.artikel.aendern`), Arbeitsliste MM05 | x | x | x | x | | |
| `material.artikel.freigeben` / `.archivieren` | Vorartikel zum Auftrag freigeben / archivieren, wieder aufnehmen, Archivfrist | x | | x | | | |
| `material.artikelnummer.vorgeben` (nur gezielt) | Artikelnummer beim Import vorgeben; in keiner mitgelieferten Rolle, auch nicht beim Administrator | | | | | | |
| `material.dublette.pruefen` | Mögliche Dubletten (MM07): ersetzen und sperren, „kein Duplikat“ | x | | x | | | |
| `material.belegangabe.aendern` | Belegangaben (OMB1): Stufe und Reihenfolge je Vorlage und Belegart | x | | x | | | |
| `material.zuschnittvorgabe.aendern` | Zuschnittvorgaben (OMB2): Schnittfuge, Mindestrest, Zugaben | x | | x | | | |
| `material.index.freigeben` | Zeichnungsindex freigeben, als aktuell setzen, sperren (Anlegen/Löschen „in Arbeit“: `material.artikel.aendern`) | x | | x | | | |
| `material.charge.sehen` / `.anlegen` / `.aendern` / `.loeschen` (`sehen`: AmTerminal) | Chargen, Regeneratanteil, Verwendungsnachweis / anlegen / ändern, sperren / löschen ohne Kinder (Paket B1) | x | sehen, anlegen | x | sehen | sehen | sehen |
| `material.zeugnis.sehen` / `.aendern` (`sehen`: AmTerminal) | Zeugnisse (2.1 … 3.2) lesen / anlegen, zuordnen, löschen | x | x / – | x | x / – | x / – | x / – |
| `material.rezyklat.pruefen` (AmTerminal) | Regeneratsperre prüfen (Charge oder Artikel gegen Abnehmer ohne Regenerat) | x | x | x | x | x | x |
| `system.mengeneinheit.sehen` / `.aendern` | CUNI: feste Einheiten, eigene Zähleinheiten | x | x | x | x / – |  | x / – |
| `system.nummernkreis.sehen` / `.aendern` | SNRO: Bereiche und Warnschwellen der Nummernkreise | x |  |  |  |  |  |
| `system.update.ausfuehren` | SPAM: Updates prüfen, starten, abbrechen; wirkt nur zusammen mit dem Kennzeichen Systemverwalter | x |  |  |  |  |  |
| `system.benutzer.sehen` / `.anlegen` / `.aendern` / `.loeschen` | SU01 einschließlich Passwort setzen, entsperren, PIN | x |  |  |  |  |  |
| `system.rollen.sehen` / `.aendern` | PFCG | x |  |  |  |  |  |
| `system.terminal.sehen` / `.aendern` | Terminalgeräte | x |  |  |  |  |  |
| `system.protokoll.sehen` | Änderungs- und Anmeldeprotokoll | x |  |  |  |  |  |
| `system.demo.zuruecksetzen` | Demomandant zurücksetzen | x |  |  |  |  |  |

Die **Arbeitsvorbereitung** legt seit R1 (22.12.2026) Kalkulationen an, ändert Zeiten, Arbeitsgänge und Detail und sieht
Kosten, Sätze, Rechenweg und Preise; Zuschläge/Gewinn, Löschen und Schemapflege bleiben beim Kalkulator. Wer nur lesen
darf, öffnet die Detailkalkulation lesend.

Vertrieb sieht damit Bezeichnung, Losgröße, Arbeitsgänge mit Zeiten, Verkaufs- und Staffelpreise, aber keine Sätze,
Zuschläge und keinen Gewinn. **Administrator** ist die einzige Rolle ohne Liste: sie hat immer alle Schlüssel des
Katalogs (auch künftiger Module), ausgenommen Schlüssel mit dem Merkmal `NurGezielt`.

### 2.4 Rollen

- Mitgelieferte Rollen (`mitgeliefert = true`) werden bei jedem Start aus den Manifesten abgeglichen und sind in der
  Oberfläche nicht änderbar; „Kopieren“ erzeugt eine eigene Rolle.
- **Neue Rechte beim Update:** Der Start setzt jede mitgelieferte Rolle genau auf den Stand der Manifeste (neue Schlüssel
  dazu, entfallene weg); so bekommt z. B. die Arbeitsvorbereitung ihre Kalkulationsrechte ohne Zutun. Eigene Rollen fasst
  der Abgleich nie an (nur Umbenennungen unten). Folge: Spaltet ein Update ein Recht ab, fehlt es eigenen Rollen, bis der
  Betrieb es vergibt – mit R1 `kalkulation.zuschlaege.aendern` für Kopien des Kalkulators.
- Eigene Rollen sind installationsweit definiert (Name eindeutig), die **Zuordnung** gilt je Benutzer und Mandant.
  Beim Sichern werden `Voraussetzt`-Schlüssel automatisch mit angehakt; unbekannte Schlüssel (Modul deinstalliert)
  bleiben gespeichert, wirken nicht und werden grau angezeigt.
- Umbenannte Module (Manifest `FruehereKennungen`): Schlüssel mit altem Präfix werden beim Start in allen Rollen auf
  die neue Kennung umgeschrieben, z. B. `fertigungsplanung.*` → `ressourcen.*` (Backlog 2d, bis v2026.12.1).
- Löschen einer Rolle nur ohne Zuordnungen (409).

### 2.5 Systemverwalter, Administrator-Schutz, Erstinstallation, Demobenutzer

- `benutzer.systemverwalter` (bool): installationsweite Rechte – Rollen definieren, Mandanten zuordnen, alle Benutzer
  verwalten. Die Rolle Administrator wirkt dagegen **nur im aktiven Mandanten**: sie sieht und pflegt Benutzer, die
  ausschließlich Mandanten zugeordnet sind, in denen sie selbst Administrator ist, und vergibt Rollen nur dort.
  So kann der Demo-Administrator keine echten Benutzer anfassen.
- Schutz (Server, 409 mit Klartext): der letzte aktive, nicht gesperrte Systemverwalter kann weder gelöscht,
  deaktiviert noch herabgestuft werden; ebenso der letzte Administrator eines Mandanten. Niemand deaktiviert sich
  selbst oder entzieht sich selbst die Administratorrolle. Benutzer mit Anmeldungen oder Protokolleinträgen werden
  nicht gelöscht, sondern deaktiviert (DELETE → 409 mit Hinweis).
- **Erstinstallation:** Gibt es beim Start keinen Systemverwalter, erzeugt der Host einen Einrichtungscode
  (8 Zeichen, nur Hash in `benutzer.einstellung`), schreibt ihn ins Log und in `einrichtung.txt` neben
  `appsettings.Local.json`. `GET /api/system` meldet `einrichtungNoetig`; die Oberfläche zeigt die Seite „Einrichtung“
  (Code, Anmeldename, Name, Passwort). `POST /api/system/einrichtung` legt den ersten Systemverwalter an (Administrator
  in allen vorhandenen Mandanten), löscht Code und Datei und meldet ihn an. Danach antwortet der Endpunkt 409.
- **Demobenutzer** (nur mit `Datenbank:DemoBeimStart`, nur Mandant 900, Kennzeichen `demo`,
  ohne Wechselzwang; beim Zurücksetzen des Demomandanten neu angelegt). Passwörter gelten nur für die Demo und
  stehen hier und in `LIESMICH.txt` der Testversion:

| Anmeldename | Rolle | Passwort | Ausweis / PIN |
|---|---|---|---|
| `demo.system` | Administrator, Systemverwalter nur zum Ansehen | `Demo-System-900!` | – |
| `demo.admin` | Administrator | `Demo-Admin-900!` | – |
| `demo.kalkulator` | Kalkulator | `Demo-Kalkulator-900!` | – |
| `demo.av` | Arbeitsvorbereitung | `Demo-AV-900-Plan!` | – |
| `demo.vertrieb` | Vertrieb | `Demo-Vertrieb-900!` | – |
| `demo.vertriebsleitung` | Vertriebsleitung | `Demo-Vertriebsleitung-900!` | – |
| `demo.werker` | Werker | `Demo-Werker-900!` | `900100` / `1234` |
| `demo.lesen` | Nur lesen | `Demo-Lesen-900-ok!` | – |

  `demo.system` (Welle 12) zeigt SCC4 und SPAM. Weil sein Passwort bekannt ist (Leitplanke S4), ändert er dort nichts, sieht nur den Demomandanten und
  dessen Benutzer, vergibt keine Systemverwalterrechte und zählt weder für die Ersteinrichtung noch als letzter Systemverwalter.

  In Development entfällt die Einrichtung nicht automatisch: Demobenutzer zählen nicht als Systemverwalter. Für die
  Entwicklung legt `Anmeldung:Entwickler` (nur Development, User Secret `Anmeldung:EntwicklerPasswort`) einen
  Systemverwalter `entwickler` an; fehlt das Secret, erscheint die Einrichtung.

### 2.6 Werker-Anmeldung

**Verschoben zum Modul Werker-Terminal** (21.12.2026): PIN/Ausweis, Terminalkopplung, Tabelle `terminal` und TE01 kommen
mit dem Werker-Terminal, nicht mit Paket B.

1. Administrator legt ein Terminal an (Name, Mandant, optional Arbeitsplatznummer, Zeitlimit) und lässt einen
   **Kopplungscode** erzeugen (8 Zeichen, 15 min gültig, einmalig, nur Hash gespeichert).
2. Am Tablet `#/terminal/koppeln`: Code eingeben → Server setzt das Gerätecookie `twerp.geraet` (256 Bit Zufall,
   HttpOnly, SameSite=Strict, 400 Tage, bei jeder Nutzung verlängert; gespeichert als SHA-256). Sperren/Löschen des
   Terminals macht es ungültig.
3. Anmeldung `POST /api/system/anmeldung/werker` `{ ausweis, pin }`, nur mit gültigem Gerätecookie. Ausweisnummer
   (Barcode/RFID als Tastatureingabe oder getippt) ist eindeutig je Installation und wird als SHA-256 gespeichert;
   PIN 4–6 Ziffern, gehasht mit dem Identity-Hasher; dieselbe Sperre wie beim Passwort (eigener Zähler).
4. Sitzung: Claims `art = werker`, `terminal = <id>`, Mandant des Terminals (der Benutzer muss ihm zugeordnet sein).
   Wirksame Berechtigungen = Rollen des Benutzers im Mandanten ∩ Schlüssel mit `AmTerminal`. Kein Zugriff auf
   `system.*`. Oberfläche wechselt in die Terminalansicht (große Schaltflächen, „Abmelden“ immer sichtbar,
   automatische Abmeldung auch clientseitig nach dem Zeitlimit).
5. Ein Werker kann sich mit Anmeldename/Passwort auch am PC anmelden, wenn er ein Passwort hat; PIN allein nie.

## 3 Durchsetzung

### 3.1 Endpunkte

Erweiterungen in `TwErp.Kernel` (`Sicherheit/`), nutzbar an Endpunkt oder Gruppe:

```csharp
gespeichert.MapGet("", Liste).Berechtigung("kalkulation.kalkulation.sehen");
app.MapGet("/health", …).Anonym();                 // AllowAnonymous + AnonymMetadata
app.MapGet("/api/system/ich", …).NurAngemeldet();  // jeder angemeldete Benutzer
```

- `.Berechtigung(key)` hängt `BerechtigungMetadata(key)` an und verlangt eine Policy mit `BerechtigungAnforderung`;
  der `AuthorizationHandler` fragt `IBerechtigungen.Hat(key)`. Mehrere Aufrufe = alle nötig.
- `FallbackPolicy = RequireAuthenticatedUser()`: ein vergessener Endpunkt ist nie offen. Statische Dateien
  (SPA) liegen vor `UseAuthorization` und bleiben öffentlich. Reihenfolge: `UseExceptionHandler` → statische Dateien →
  `UseRateLimiter` → `UseAuthentication` → CSRF-Prüfung → `UseAuthorization` → Endpunkte.
- `IBerechtigungen` (scoped): Benutzer-Id, Mandant, Sitzungsart aus dem Principal; Schlüsselmenge aus der Datenbank,
  im `IMemoryCache` je (Benutzer, Mandant, Art) höchstens 60 s, sofort verworfen bei Änderung an Benutzer/Rolle
  (ein Server, kein verteilter Cache nötig). Das Cookie enthält **keine** Berechtigungen.
- `.PrueftSelbst(key)` ergänzt die Schutzart, wenn eine Berechtigung vom Inhalt der Anfrage abhängt: Der Endpunkt prüft
  selbst und antwortet mit `Endpunktschutz.KeineBerechtigung` (403 mit Schlüssel und Klartext).
- Anmeldung und Fehlversuchszähler sind fest gegen gleichzeitige Anmeldungen desselben Benutzers (Wiederholung am
  Concurrency-Stempel); jeder Fehlversuch zählt.
- Antworten als ProblemDetails (Cookie-Ereignisse `OnRedirectToLogin`/`OnRedirectToAccessDenied` und eigener
  `IAuthorizationMiddlewareResultHandler`, keine Umleitungen): **401** `title: "Nicht angemeldet"`; **403**
  `title: "Keine Berechtigung"`, `detail` mit der Bezeichnung, Erweiterung `berechtigung: "<schlüssel>"`.
  Fehlender CSRF-Kopf → 400.
- `ErfordertDatenbankUndMandant` bleibt (503 ohne Datenbank), prüft aber statt des Headers: Mandant des Claims
  existiert und der Benutzer ist ihm zugeordnet (sonst 403).
- Aufrufe zwischen Modulen über Contracts (z. B. `IArbeitsplatzAuskunft`) werden nicht geprüft; der Endpunkt, der die
  Daten nach außen gibt, filtert.

**Architekturtest** (`TwErp.ArchitectureTests`, Host im Speicher ohne Datenbank, `EndpointDataSource`):
jeder `RouteEndpoint` trägt genau eines von `BerechtigungMetadata`, `AnonymMetadata`, `NurAngemeldetMetadata`;
jeder verwendete Schlüssel steht im Katalog und gehört zum Modul des Routenpräfixes (`/api/<modul>/…`, Kern:
`/api/system`); jeder Nicht-Feld-Schlüssel des Katalogs wird von mindestens einem Endpunkt verwendet; die Liste der
anonymen Endpunkte ist im Test fest hinterlegt (Abschnitt 6).

### 3.2 Feldfilter

- Serverseitig, nie nur ausblenden: je Antworttyp mit sensiblen Feldern gibt es eine zweite, schmalere Form
  (`KalkulationOhneDetails`, `ArbeitsplatzOhneSaetze`) und eine Sicht-Funktion im Modul
  (`KalkulationSicht.Fuer(ergebnis, darfDetails)`); die Felder fehlen im JSON ganz (kein `null`, keine 0).
- Schreiben: Kalkulation ändern setzt `details.sehen` voraus (Katalog). Arbeitsplatz ändern ohne `saetze.sehen`
  lässt die gespeicherten Sätze unverändert und ignoriert gesendete Werte.
- Generischer Test: für jede Feldberechtigung mit `Felder` ruft ein Host-/Datenbanktest alle GET-Endpunkte des
  Moduls als Benutzer ohne diese Berechtigung auf und prüft, dass keiner der Feldnamen im JSON vorkommt.
- In **Paket A** gilt die grobe Vorstufe: Endpunkte, deren Antwort sensible Felder enthält, verlangen zusätzlich die
  Feldberechtigung (Vertrieb/Nur lesen bekommen dort 403). Paket B ersetzt das durch den Filter.
- **Umgesetzt (Paket B, 21.12.2026):** statt schmaler DTO-Formen ein globaler Endpunktfilter, der die unter `Felder`
  genannten JSON-Eigenschaften in jeder Tiefe aus Antworten unter `/api/<modul>` entfernt. Zu `details.sehen` zählen
  auch die Kosteneingaben (Materialeinzelkosten, Sondereinzelkosten, Fremdleistungspreis, Stammsatz im Abgleich) und seit
  R1 der Freitext „Material (Rechenweg)“, auch in älteren Zeilen des Änderungsprotokolls (Migration).

- **Kein Rückschluss (24.12.2026):** Ein gefiltertes Feld nützt nichts, wenn sich sein Wert aus einer anderen Antwort ausrechnen
  lässt. Preise zu frei gewählten Kosten oder Schemazeilen gibt es deshalb nur mit `details.sehen`. Wer es nicht hat, bekommt
  Preise nur zu gesicherten Kalkulationen, immer auf Cent gerundet; `verkaufspreisExakt`, `verkaufspreisJeStueck` und
  `rundungPreiseinheit` sind Kostenfelder. Ein neuer Endpunkt der Kalkulation, der ohne Sicht auf Kosten Eingaben annimmt, muss in
  `RueckschlussHostTests` eingetragen werden, sonst scheitert der Test.
- **Was bleibt:** Wer Preise für mehrere Mengen sieht, kann abschätzen, welcher Teil je Los und welcher je Stück anfällt. Das ist mit
  Staffelpreisen untrennbar verbunden und steht auch in jedem Angebot. Es verrät weder Sätze noch Zuschläge noch Herstellkosten, denn
  beide Teile enthalten sie schon. Andere Mengen einer gesicherten Kalkulation braucht der Vertrieb im Gespräch mit dem Kunden; ohne `details.sehen` sind
  es höchstens zehn auf einmal, vom Zehntel der kleinsten bis zum Zehnfachen der größten gesicherten Menge. Außerhalb passen
  Rohteil, Rüsten und Einkauf ohnehin nicht mehr, dann rechnet der Kalkulator.

### 3.3 Oberfläche

`GET /api/system/ich` → `{ benutzer: { id, anmeldename, name, demo, systemverwalter, passwortWechselNoetig },
mandant: { nummer, name, istDemo }, mandanten: [...], art: "buero"|"werker"|"gast", terminal?, berechtigungen: [...],
module: [...], sitzungEndet }`. `App.tsx` lädt beim Start `/api/system` (anonym) und `/ich`; 401 → Anmeldeseite,
die Hash-Adresse bleibt stehen und wird nach der Anmeldung geöffnet (Direktlinks `?t=KA03` funktionieren weiter).
Ein `BerechtigungenContext` mit `darf(key)`:

- `router.ts`: jede Route und jeder T-Code bekommt den nötigen Schlüssel (`TCODES: { KA01: { route, berechtigung } }`);
  ohne Berechtigung meldet das T-Code-Feld „Keine Berechtigung für KA01“, ein Direktlink zeigt die Seite „Keine Berechtigung“.
- Launchpad: Kacheln und Gruppen ohne Berechtigung werden nicht gezeichnet (leere Gruppe entfällt).
- Knöpfe (Anlegen, Sichern, Löschen) fehlen ohne Schreibrecht, Formulare sind dann nur lesbar; Spalten und Felder zu
  Feldberechtigungen fehlen, wenn das DTO sie nicht liefert (Typen in `api.ts` optional).
- `api.ts`: sendet `X-TW-Anfrage: 1` bei Nicht-GET; 401 außerhalb der Anmeldung → Zustand „abgemeldet“ (Anmeldeseite,
  ungesicherte Eingaben bleiben im Speicher stehen); 403 → Meldung aus `detail`.
- Mandantenwechsel und Abmelden laden die Seite neu und benachrichtigen andere Tabs (`BroadcastChannel`).
- ShellBar: Name, Mandant, Menü „Passwort ändern“, „Mandant wechseln“ (bei mehreren), „Abmelden“.

### 3.4 Änderungsprotokoll

- **Tabelle je Schema** `<schema>.aenderung`, bereitgestellt von `ModulDbContext` (eine Migration je Modul), damit
  das Protokoll in derselben Transaktion wie die Änderung steht und kein Modul in ein fremdes Schema schreibt.
- Module kennzeichnen Entitäten mit `[Protokolliert("Kalkulation", Schluessel = nameof(Nummer))]`; Eigenschaften mit
  `[NichtProtokolliert]` (z. B. große jsonb-Details: nur „geändert“) oder `[OhneWert]` (Geheimnisse). `SaveChangesAsync`
  der Basis schreibt je geänderter Entität eine Zeile: Anlegen, Ändern (nur geänderte Felder mit alt/neu), Löschen.
  Kindzeilen (Arbeitsgänge) laufen unter dem Schlüssel des Kopfes. Benutzer kommt aus `IAktuellerBenutzer` (Kern);
  Hintergrundarbeit schreibt „system“.
- Zusätzlich `benutzer.anmeldeereignis`: Anmeldung, Fehlversuch, Sperre, Abmeldung, Passwort/PIN geändert, Kopplung.
- Der Kern liest über `IAenderungsleser` (von der Basis je Kontext registriert) und führt die Schemas für
  `GET /api/system/protokoll` zusammen. Kein Löschen/Aufräumen in Paket B (später Aufbewahrungsfrist).
- Demodaten-Seeder und „Demo zurücksetzen“ protokollieren nicht (eine Zeile „Demomandant zurückgesetzt“).
- **Umgesetzt (Paket B, 21.12.2026):** Abschnitt „Änderungen“ in KA02 und CR02 mit dem Recht „sehen“ des Objekts
  (sensible Felder nur mit Feldrecht, sonst gezählt); zentrales Protokoll und Anmeldeprotokoll (SU01 „Anmeldungen“) mit
  neuem Schlüssel `system.protokoll.sehen` (Administrator). Der Objektverlauf beginnt beim Anlegen des Satzes, weil
  Nummern nach dem Löschen wieder vergeben werden. Eine SM20-Oberfläche fehlt noch (API steht).

## 4 Datenmodell (Schema `benutzer`)

| Tabelle | Spalten (Auszug) |
|---|---|
| `benutzer` | `id` uuid, `anmeldename` (eindeutig, normalisiert), `name`, `email` null, `passwort_hash` null, `sicherheitsstempel`, `fehlversuche`, `gesperrt_bis`, `aktiv`, `systemverwalter`, `demo`, `passwort_wechsel_noetig`, `ausweis_hash` null eindeutig, `pin_hash` null, `pin_fehlversuche`, `pin_gesperrt_bis`, `standard_mandant` null, `letzte_anmeldung`, `version` |
| `benutzer_mandant` | `benutzer_id`, `mandant_nummer` (PK beide; kein Fremdschlüssel nach `kern`, fachlicher Schlüssel) |
| `rolle` | `id`, `name` eindeutig, `beschreibung`, `mitgeliefert`, `version` |
| `rolle_berechtigung` | `rolle_id`, `schluessel` (PK beide) |
| `benutzer_rolle` | `benutzer_id`, `mandant_nummer`, `rolle_id` (PK alle drei) |
| `benutzer_login` | `anbieter`, `schluessel`, `benutzer_id` (für AD; vom Identity-Store verlangt) |
| `benutzer_claim`, `benutzer_token` | vom `UserOnlyStore` verlangt, vorerst leer |
| `terminal` | `id`, `name`, `mandant_nummer`, `arbeitsplatz_nummer` null, `zeitlimit_minuten`, `geraet_hash` null, `kopplung_hash` null, `kopplung_bis` null, `gesperrt`, `zuletzt_gesehen`, `version` |
| `anmeldeereignis` | `id`, `zeit`, `art`, `anmeldename`, `benutzer_id` null, `mandant_nummer` null, `terminal_id` null, `ip`, `erfolg` |
| `einstellung` | `schluessel`, `wert` (Einrichtungscode-Hash) |
| `schluessel` | Data-Protection-Schlüssel (`id`, `friendly_name`, `xml`) |
| `aenderung` (in **jedem** Schema) | `id`, `zeit`, `mandant_nummer` null, `benutzer_id` null, `benutzer_name`, `objektart`, `objektschluessel`, `aktion`, `aenderungen` jsonb `[{ feld, alt, neu }]` |

Die Tabellen in `benutzer` sind nicht `IMandantEigen` (installationsweit); Mandantenbezug wird in den Abfragen gesetzt.

## 5 Bestehende Tests umstellen

Grundsatz: Die echte Anmeldung (PBKDF2, Cookie) wird in wenigen eigenen Tests geprüft; alle übrigen Tests umgehen sie.

| Stufe | Vorgehen |
|---|---|
| Host-Tests (ohne DB) | Neues Projekt `tests/TwErp.Testhilfen` mit dem Schema **„Test“** (`AuthenticationHandler`): Kopf `X-Test-Rolle: Kalkulator` (Schlüssel aus den Manifesten, ohne DB) oder `X-Test-Berechtigungen: a,b`, Mandant aus `X-Mandant` (Standard 900), feste Benutzer-Id. Ohne `X-Test-*` reicht es an das Cookie-Schema weiter (401 testbar). Aktiviert per `PostConfigure<AuthenticationOptions>(o => o.DefaultScheme = "Test")` in der Factory; `IBerechtigungen` nimmt Berechtigungs-Claims nur von den Schemas Test und Gast an. `OhneDatenbankFactory.CreateClient()` wird durch `factory.Als(Systemrollen.Administrator)` ersetzt – bestehende Tests ändern nur diese eine Zeile; Factory setzt zusätzlich `Anmeldung:OhneDatenbank = Gesperrt`, damit nicht der Gast die Tests grün macht. |
| Datenbank-Tests | `DatenbankFixture.Client(mandant)` liefert einen Client mit `X-Test-Rolle: Administrator` und `X-Mandant` – die Fälle „unbekannter Mandant 404 / ungültig 400“ bleiben so erhalten. Neu: `BenutzerDatenbankTests` mit echter Anmeldung über `Factory.CreateClient()` (Cookie-Container), Hash-Iterationen per `Anmeldung:HashIterationen = 1000` gesenkt, `TimeProvider` ersetzbar für Sperre/Ablauf. |
| Architekturtests | `DbContexte()` um `BenutzerDbContext` (Schema `benutzer`) ergänzen; neue Endpunkt-Tests aus 3.1; `ModuleCatalogTests` für Manifestprüfung. |
| E2E | `e2e/global-setup.ts`: fragt `/api/system`; bei `anmeldung = "gast"` (ohne DB) nichts tun, sonst je Rolle einmal per API anmelden und `test-results/.auth/<rolle>.json` speichern. Standard `use.storageState` = Administrator; `fixtures.ts` überschreibt `request` (gleicher Zustand + `X-TW-Anfrage: 1`) und bietet `test.use({ rolle: 'vertrieb' })`. Neue Datei `e2e/anmeldung.spec.ts` ohne gespeicherten Zustand. |
| Visual | Gleicher Zustand (Administrator, damit alle Kacheln da sind); Bilder einmal neu aufnehmen (ShellBar zeigt Benutzer). Neu: Anmeldeseite hell/dunkel. |
| Freigabe/Start-Rauchtest | `/health` und `/api/system` bleiben anonym; zusätzlich `/api/system/ich` → 401 erwarten. |

Laufzeit: Host- und Datenbanktests melden sich nicht an (kein Hash je Test), E2E genau einmal je Rolle und Lauf.

## 6 API

Alle unter `/api/system`. Anonym sind nur die mit ● markierten (plus `/health`).

| Methode, Pfad | Zweck | Schutz |
|---|---|---|
| GET `/` | Produkt, Version, `anmeldung` (`normal`/`gast`), `einrichtungNoetig` – ohne Mandant und Module | ● |
| POST `/einrichtung` | erster Systemverwalter (2.5) | ● |
| POST `/anmeldung` `{ anmeldename, passwort, mandant? }` | 200 wie `/ich`; 401; ohne `mandant` der Standardmandant | ● |
| POST `/anmeldung/werker` `{ ausweis, pin }` | nur mit Gerätecookie | ● |
| GET `/terminal`, POST `/terminal/koppeln` `{ code }` | Terminal des Geräts (Name, Mandant, Zeitlimit) bzw. koppeln | ● |
| POST `/abmeldung`, GET `/ich`, POST `/ich/passwort` `{ alt, neu }`, POST `/ich/mandant` `{ nummer }` | eigene Sitzung | angemeldet |
| GET `/berechtigungen` | Katalog (Schlüssel, Bezeichnung, Gruppe, Modul, Feld, Terminal) | `system.rollen.sehen` |
| GET `/benutzer`, GET `/benutzer/{id}` | Liste/Einzelsatz mit Mandanten und Rollen | `system.benutzer.sehen` |
| POST `/benutzer`, PUT `/benutzer/{id}`, DELETE `/benutzer/{id}?version=` | anlegen (mit Startpasswort), ändern (Name, aktiv, Mandanten, Rollen, Ausweis), löschen | `.anlegen` / `.aendern` / `.loeschen` |
| POST `/benutzer/{id}/passwort`, `/pin`, `/entsperren` | neues Startpasswort, PIN setzen, Sperre aufheben | `system.benutzer.aendern` |
| GET/POST/PUT/DELETE `/rollen`, `/rollen/{id}` | Rollen mit Schlüsseln; mitgelieferte nur lesbar (409) | `system.rollen.sehen` / `.aendern` |
| GET/POST/PUT/DELETE `/terminals`, POST `/terminals/{id}/kopplungscode` | Terminalgeräte | `system.terminal.sehen` / `.aendern` |
| GET `/protokoll?modul=&objektart=&schluessel=&benutzer=&von=&bis=`, GET `/anmeldeprotokoll` | Protokolle, seitenweise | `system.protokoll.sehen` |
| POST `/demo/zuruecksetzen` | wie bisher | `system.demo.zuruecksetzen` |

Die Benutzer-Endpunkte liegen im Host bzw. in `TwErp.Kernel.Data` (`Benutzer/BenutzerEndpunkte.cs`), eingebunden über
`app.MapBenutzerverwaltung()`. Fehlerformen wie in den Modulen (400 mit `errors`, 409 mit `aktuelleVersion`).

## 7 Oberfläche

| T-Code | Seite | Inhalt |
|---|---|---|
| – | Anmeldung | Anmeldename, Passwort, Mandant nur bei mehreren; Demo-Hinweis, wenn Mandant 900 der einzige ist |
| – | Einrichtung | nur solange `einrichtungNoetig` |
| SU01 | Benutzer | Liste (Name, Rollen, Status, letzte Anmeldung); Einzelsatz: Stammdaten, Mandanten, Rollen je Mandant, Startpasswort, Ausweis/PIN, entsperren, deaktivieren |
| SU3 | Eigenes Profil | Passwort ändern; erzwungen, wenn `passwortWechselNoetig` |
| PFCG | Rollen | Liste; Einzelsatz mit Berechtigungsbaum Modul → Gruppe → Schlüssel (Feldberechtigungen markiert), Kopieren, Verwendungsnachweis |
| TE01 | Terminalgeräte | Liste, Kopplungscode anzeigen, sperren (Paket B) |
| SM20 | Protokoll | Änderungs- und Anmeldeprotokoll mit Filter (Paket B); zusätzlich „Änderungen“ am Einzelsatz |
| – | Terminal | `#/terminal`, `#/terminal/koppeln`: Ausweis + PIN mit großem Ziffernfeld (Paket B) |

Launchpad-Gruppe „System“. Abmelden über die ShellBar und `/nEX`.

## 8 Pakete

### Paket A – Anmeldung, Benutzer, Rollen, Durchsetzung

Umfang: Abschnitte 1 (ohne Werker), 2.1–2.5, 3.1, grobe Vorstufe aus 3.2, 3.3 nur Anmeldeseite/Einrichtung/401-403-Behandlung/
ShellBar-Menü, Tabellen aus 4 ohne `terminal` und `aenderung`, Abschnitt 5 vollständig, API ohne Terminal und Protokoll,
SU01, SU3, PFCG. Doku: ENTWICKLUNG.md (Abschnitt „Anmeldung und Berechtigungen“, Migration `BenutzerDbContext`,
Bundle `benutzer.exe`, `X-Mandant` gestrichen), LIESMICH der Testversion.

Abnahme:
1. Ohne Anmeldung liefert jeder nicht anonyme Endpunkt 401 als ProblemDetails; die Liste der anonymen Endpunkte entspricht Abschnitt 6.
2. Jede mitgelieferte Rolle erreicht genau die Endpunkte aus 2.3 (Tabellentest Rolle × Endpunkt → 200/403), 403 nennt den Schlüssel.
3. Mandant kommt aus der Sitzung; ein Benutzer ohne Zuordnung zu einem Mandanten kann nicht dorthin wechseln (403); `X-Mandant` wirkt im Produktivbetrieb nicht.
4. Erstinstallation mit Einrichtungscode funktioniert genau einmal; letzter Systemverwalter/Administrator ist geschützt.
5. Sperre nach 5 Fehlversuchen, Entsperren, erzwungener Passwortwechsel, Abmelden, Sitzung überlebt Host-Neustart, Deaktivieren und neues Startpasswort wirken mit der nächsten Anfrage.
6. Alle bisherigen Tests grün; `npm run test:all` höchstens 15 % langsamer als vorher (Zeiten im Commit-Text).

Tests: Manifestprüfung (Schreibweise, Präfix, Voraussetzungen); Architekturtests aus 3.1; Host-Tests 401/403/CSRF-Kopf/
Gast gesperrt; Datenbanktests Anmeldung, Sperre (mit `TimeProvider`), Passwortregeln, Mandantenwechsel, Rollenabgleich beim
Start, Benutzer-/Rollen-CRUD mit Versionskonflikt, Schutzregeln, Demobenutzer nach Zurücksetzen; Vitest `darf()`, `api.ts`
(401-Zustand, Kopf); E2E Anmeldung/Abmeldung/falsches Passwort, Direktlink nach Anmeldung, SU01 Benutzer anlegen und damit
anmelden, PFCG Rolle kopieren; a11y und Visual der Anmeldeseite.

### Paket B – Oberfläche nach Berechtigung, Felder, Werker, Protokoll

Umfang: 3.2 vollständig (Vorstufe entfernen), 3.3 vollständig, 2.6 mit `terminal` und TE01, 3.4 mit SM20.

*Umgesetzt 21.12.2026:* 3.2, 3.3, 3.4 (ohne SM20-Seite), dazu Mandantenverwaltung SCC4 (nur Systemverwalter) und
Ersteinrichtung mit erstem Mandanten. 2.6 (Terminal, PIN, TE01) verschoben zum Modul Werker-Terminal.

Abnahme:
1. Als Vertrieb und Nur lesen enthält keine Antwort eines GET-Endpunkts ein Feld aus `Felder` der fehlenden Feldberechtigungen; die Kalkulation ist für sie lesbar (Preise, Zeiten).
2. Launchpad, T-Code-Feld und Direktlinks zeigen je Rolle nur Erlaubtes; kein Knopf führt zu einem 403.
3. Werker-Anmeldung nur am gekoppelten Gerät, Sitzung endet nach dem Zeitlimit, nur `AmTerminal`-Berechtigungen wirken; gesperrtes Terminal → 401.
4. Jede Änderung an Kalkulation, Arbeitsplatz, Stammdaten, Benutzer, Rolle steht mit Benutzer, Zeit, alt/neu im Protokoll; Protokoll und Änderung sind eine Transaktion (Test mit erzwungenem Fehler).

Tests: generischer Feldfilter-Test; Arbeitsplatz ändern ohne `saetze.sehen` lässt Sätze stehen; E2E je Rolle (Kacheln,
T-Code-Meldung, fehlende Spalten); Terminal koppeln, PIN falsch/Sperre, Zeitablauf (verkürztes Limit); Protokoll je
Entität und in SM20; Visual Terminalansicht.

## 9 Risiken und Fallstricke

- **Identity ohne `IdentityDbContext`:** Zuordnung der Identity-Typen in `KonfiguriereModell` von Hand (Schlüssel, Indizes
  auf normalisierten Namen, `ConcurrencyStamp`); snake_case und Schemapräfix mit den Datenbanktests absichern, bevor der Rest entsteht.
- **Kern-Abhängigkeiten:** `TwErp.Kernel` bleibt persistenzfrei (nur Metadaten, `IBerechtigungen`, `IAktuellerBenutzer`);
  Identity-Pakete nur in `TwErp.Kernel.Data`. Architekturtests „Kern bleibt persistenzfrei“ gelten weiter.
- **HTTP im LAN:** Bis zur HTTPS-Einrichtung (Backlog 13) gehen Passwort und Cookie unverschlüsselt durchs Netz;
  `CookieSecurePolicy.SameAsRequest`, Hinweis in der Doku, HTTPS vor produktivem Einsatz Pflicht.
- **Testversion:** bringt Demobenutzer mit dokumentierten Passwörtern mit – sie lauscht deshalb weiter nur auf `localhost`.
- **Gast-Modus:** darf nur ohne Datenbank und nur in Development greifen; Test dafür, dass er mit Datenbank oder in `Production` aus ist.
- **Test-Schema** liegt ausschließlich in `tests/`; Architekturtest: keine Produktiv-Assembly kennt `X-Test-*`.
- **Seeder und Start:** laufen ohne HTTP-Kontext; `IAktuellerBenutzer` liefert dann „system“, `MandantKontext.Setze` bleibt.
- **Mehrere Tabs:** das Cookie gilt je Browser; Mandantenwechsel in einem Tab ändert alle – daher Neuladen per `BroadcastChannel`.
- **Cache:** nach Rollen-/Benutzeränderung den Berechtigungscache leeren, sonst wirken Tests und Entzug verzögert.
- **Feldfilter beim Schreiben:** schmale DTOs dürfen fehlende Felder nie als 0 zurückschreiben (3.2); gilt auch für „Als Vorlage“.
- **Protokoll und jsonb:** Detailkalkulation nicht als alt/neu ablegen (Größe); Geheimnisse (`passwort_hash`, `pin_hash`, Stempel) nie protokollieren.
- **Sperre als Störung:** Anmeldename des Administrators nicht erratbar wählen; Sperre ist zeitlich begrenzt, Ereignisse stehen im Anmeldeprotokoll.
- **Kiosk-Geräte:** Löschen der Browserdaten entkoppelt das Terminal (neu koppeln); Gerätecookie braucht dauerhaften Speicher im Kiosk-Browser.
- **Parallelarbeit:** `.Berechtigung(...)` berührt jede Endpunkt-Datei – Paket A erst beginnen, wenn die Detailkalkulation (Backlog 1) eingecheckt ist.
