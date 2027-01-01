# Leitplanken TW-ERP

> **Vom Nutzer freigegeben am 21.12.2026.** Änderungen nur nach Rückfrage beim Nutzer.

Kurze, prüfbare Regeln für jede Arbeit an TW-ERP. **Muss** = ohne Ausnahme; Abweichung nur nach Rückfrage beim
Nutzer und mit Vermerk im Backlog unter „Annahmen“. **Soll** = Regelfall; Abweichung mit Begründung im Commit oder
Konzept. Absicherung: **Test** (mit Fundstelle), **Review** (Prüfung beim Bauen und im Gutachten), **–** (noch nicht
abgesichert, kommt mit dem genannten Modul). Vorgehen je Modul: [ENTWICKLUNG.md](ENTWICKLUNG.md#vorgehen-je-modul),
Modulkarte: [ARCHITEKTUR.md](ARCHITEKTUR.md), Prüfstufen: [TESTSTRATEGIE.md](TESTSTRATEGIE.md).

## Bedienung

| Nr | Regel | Stufe | Begründung | Absicherung |
|---|---|---|---|---|
| B1 | Jede Seite hat einen Transaktionscode nach dem in ERP-Systemen üblichen Muster (`xx01` anlegen, `xx02` ändern, `xx03` anzeigen), aufrufbar über `/n<Code>` und als Direktlink `#/t/<Code>`. | Muss | Klassische ERP-Bedienung mit Transaktionscodes ist Vorgabe; Fachanwender kennen das Muster. | Test: `router.test.ts`, E2E je Modul |
| B2 | Launchpad nach Fachrolle gruppiert; Kacheln und T-Codes erscheinen nur mit Recht, Direktaufruf ohne Recht → „Keine Berechtigung“ mit Schlüssel. | Muss | Jede Rolle sieht ihren Arbeitsvorrat, nicht das ganze System. | Test: `router.test.ts`, `e2e/berechtigungen.spec.ts` |
| B3 | Fachrolle zuerst: Jede Funktion wird aus Sicht ihrer Fachrolle entworfen und nach dem Bau im Demomandanten in dieser Rolle mit einer realistischen Aufgabe bedient; Befunde kommen ins Backlog („Aus der Nutzung“). | Muss | Software für Anwender, nicht für Entwickler. | Review |
| B4 | Tastatur geht immer: Strg+S sichern, Esc verwirft ohne Änderung, bestehende Funktionstasten (z. B. F6, Einfg, Strg+Enter) bleiben gleich belegt. | Soll | Vielnutzer arbeiten mit Tastatur, einheitlich über Module. | Test: E2E je Seite |
| B5 | Die Detailkalkulation zeigt, wie sich ihre Zeiten berechnen. Anderswo steht ein Rechenweg nur, wo er beim Prüfen oder Erklären hilft (z. B. Kalkulationsschema), möglichst einklappbar; er ist keine Pflicht für jedes berechnete Ergebnis. Dass Ergebnisse stimmen, sichert Q5. | Muss | Zeiten muss der Kalkulator nachvollziehen können; Rechenwege überall machen Seiten unübersichtlich. | Test: `CalcSchema.test.tsx`, Detailkalkulation; sonst Review |
| B6 | Richtwerte sind als Richtwert gekennzeichnet, firmenspezifisch übersteuerbar, und die Herkunft (Richtwert / Firma / übersteuert) ist sichtbar. | Muss | Es gibt keine eigenen Tabellen; Richtwerte dürfen nicht wie Firmenwissen aussehen. | Test: `DetailkalkulationTests`, `e2e/detailkalkulation.spec.ts` |
| B7 | Übernommene Stammwerte bleiben im Beleg „Stand von damals“; Abweichungen zum Stamm werden angezeigt und nur per Knopf übernommen. | Soll | Belege dürfen sich nicht still ändern. | Test: `ArbeitsplatzzuordnungTests`, `e2e/kalkulationen.spec.ts` |
| B8 | Zahlen und Daten deutsch (1.234,56 €; TT.MM.JJJJ); Meldungen deutsch, am Feld, in Klartext. | Muss | Zielgruppe deutschsprachige Fertigung. | Test: `format.test.ts`, E2E „Validierung“ |
| B9 | Gleichzeitige Änderung führt zu einer verständlichen Meldung mit „Neu laden“, nie zu stillem Überschreiben. | Muss | Mehrbenutzerbetrieb im Firmennetz. | Test: E2E „Konflikt“, `api.test.ts` |
| B10 | Barrierefreiheit in Hell **und** Dunkel: Kontrast nach WCAG (Text 4,5:1, Rand/Fokus 3:1), axe ohne critical/serious auf jeder Seite; Modus umschaltbar und gemerkt. | Muss | Lesbarkeit an Büro- und Hallenarbeitsplätzen. | Test: `npm run contrast`, `e2e/a11y.spec.ts`, `theme.test.ts` |
| B11 | Eigenes CSS nur über Design-Tokens, keine festen Farben, Abstände oder Schriftgrößen. | Muss | Ein Designsystem, Hell/Dunkel ohne Sonderfälle. | Test: `npm run lint` (`lint-design`) |
| B12 | Ohne Änderungsrecht ist ein Formular schreibgeschützt; Felder ohne Feldrecht fehlen in Anzeige und Antwort. | Muss | Oberfläche zeigt, was die Rolle darf. | Test: `PaketBDatenbankTests`, `e2e/berechtigungen.spec.ts` |
| B13 | Auf der Startseite sind „Heute“ und „Häufig“ immer ohne Scrollen sichtbar, das ganze Verzeichnis „Alle Funktionen“ ab 1707×960; keine Funktion wird aus Platzgründen weggelassen; Werker-Seiten werden touchtauglich mit großen Zielen (Handschuhe). | Soll | Typische Bildschirme; Hallenbedienung. | Test: E2E „kein Seitenscrollen“; Werker: – (Werker-Terminal) |
| B14 | Das System nimmt Routine ab: Was es weiß oder ableiten kann, fragt es nicht, und nichts wird zweimal eingegeben. Jedes Konzept nennt die wiederkehrenden Handgriffe der Rolle und was davon entfällt; die Testrunde misst den Eingabeaufwand je Aufgabe. | Muss | Mitarbeiter sollen sich um Kunden und Fertigung kümmern, nicht um Dateneingabe. | Review; Testrunden je Rolle |

## Fachlich allgemein

| Nr | Regel | Stufe | Begründung | Absicherung |
|---|---|---|---|---|
| F1 | Papierlos: Jeder Schritt von der Anfrage über Kalkulation, Angebot, Auftrag, Arbeitsvorbereitung, Fertigung, Prüfung und Versand bis zum Abschluss läuft im System, ohne Medienbruch (keine Zettel, Mails oder Tabellen nebenher). Gedruckte Kennzeichnung von Material und Ware (Materialkarte, Aufkleber, Sperrkarte, Begleitschein außer Haus) sowie von Betriebs- und Prüfmitteln (Etikett) ist erlaubt, solange sie keine Angabe trägt, die nicht im System steht. | Muss | Durchgängiger digitaler Weg ist Ziel des Projekts. | Review (Konzept je Modul) |
| F2 | Dokumente hängen am Vorgang bzw. Beleg (DMS) mit Version; Fachmodule speichern nur Verweise, keine Dateikopien. | Muss | Eine Quelle je Dokument, nachvollziehbare Versionen. | – (DMS) |
| F3 | Zeichnungen hängen mit Index am Artikel; der Index ist Pflicht, mit Historie und Status (in Arbeit / freigegeben / gesperrt), genau einer ist „aktuell“. | Muss | Zeichnungsstand gehört zum Teil, nicht zum einzelnen Auftrag. | Test: `ArtikelindexTests`, `MaterialDatenbankTests` |
| F4 | Mehrere Indizes dürfen freigegeben sein; Bestellen mit älterem freigegebenem Index ist erlaubt; Sperren nur bewusst mit Grund und eigenem Recht. | Muss | Kunden bestellen oft auf alten Ständen. | Test: `ArtikelindexTests` |
| F5 | Jeder Vorgang (Kalkulation, Angebot, Auftrag, Fertigungsauftrag, Bestand) speichert Artikel **und** Index. | Muss | Sonst ist nach einer Indexänderung unklar, was gilt. | Review; Test je Modul |
| F6 | Bei einer Indexänderung werden alle offenen Vorgänge und Bestände mit altem Index aufgelistet und je Zeile entschieden (beibehalten / umstellen / Kunde fragen) mit Vermerk. | Soll | Keine vergessenen Altstände in der Fertigung. | – (Änderungsdienst) |
| F7 | Mengen immer mit Einheit über die Kernel-Mengen (`Menge`, `Einheiten`, `Umrechner`), Preise mit Preismenge und Preiseinheit über `Preis.Je`; keine eigene Umrechnung im Modul. | Muss | Eine Umrechnungslogik, ein Fehlerbild; Einkauf und Verkauf rechnen in verschiedenen Einheiten. | Test: `MengenTests`, Architekturtest `Mengen_im_Kern_sind_persistenzfrei_und_ohne_double`; Module: Review |
| F8 | Geld und Mengen nur `decimal`, intern ungerundet; gerundet wird nur bei Anzeige und Beleg. | Muss | Keine Rundungsdrift über Staffeln und Summen. | Test: Architekturtest (Mengen), `KalkulationGrenzfallTests`; sonst Review |
| F9 | Gewicht von Platten, Zuschnitten und Halbzeugen wird aus Maß und Dichte berechnet (nicht gewogen). | Muss | Preis und Versand hängen am Gewicht; Wiegen ist kein Prozessschritt. | Test: `HalbzeugTests`, `HalbzeugEigenschaftsTests` |
| F10 | Regenerat ist im System gekennzeichnet: Anteil in % an der Charge, Herkunft über die Eltern-Chargen; ein Artikel „Neuware“ nimmt keine Charge mit Regenerat an. | Muss | Regeneratfreiheit muss belegbar sein. | – (Material Paket B, Chargen) |
| F11 | Eine Regenerat-Sperre („kein Regenerat“) wird bei Reservierung, Zuschnitt, Kommissionierung und Lieferschein geprüft; Ausnahme nur mit Recht `material.rezyklat.freigeben` und Begründung. | Muss | Fehlteile beim Kunden sind teuer. | – (Material Paket B, Kunden/Angebot) |
| F12 | Chargenpflicht nur, wenn gefordert (Schalter je Artikel, z. B. Zeugnis 3.1); sonst keine Chargenerfassung erzwingen. | Muss | Aufwand nur, wo Kunde oder Norm es verlangen. | Review; Test mit Chargen (Material Paket B) |
| F13 | Nummern fachlicher Objekte sind je Mandant eindeutig und nach dem Anlegen unveränderlich; verwendete Stammsätze werden gesperrt statt gelöscht (Löschen in Verwendung → 409). | Muss | Nummern sind Schlüssel zwischen Modulen; Belege behalten ihren Bezug. | Test: `RessourcenDatenbankTests`, `MaterialDatenbankTests` |
| F14 | Abstimmung zwischen Abteilungen (Rückfrage, Terminwunsch, Verzögerung) läuft als Vorgang am Objekt mit Status und Verlauf, nicht per Mail oder Zuruf. | Soll | Entscheidungen bleiben am Auftrag nachvollziehbar. | – (Modul `vorgang`) |
| F15 | Das ERP ist die eine verbindliche Quelle (Single Source of Truth). Jede Angabe hat genau ein führendes Modul; andere Systeme erhalten oder liefern Daten nur über die Schnittstelle, wer führt, ist je Schnittstelle festgelegt. Nebenlisten sind ein Zeichen für eine fehlende Funktion. | Muss | Das ERP ist der wichtigste Baustein der IT; widersprüchliche Stände kosten Zeit und Geld. | Review (Konzept je Modul), Test: Architekturtests (T2) |
| F16 | Automatisiert wird in Stufen: **vorbelegen** → **vorschlagen und bestätigen** → **selbsttätig mit Protokoll und Rücknahme**. Selbsttätig läuft nur, was regelbasiert, geprüft und umkehrbar ist; jede Automatik ist je Mandant abschaltbar und zeigt, dass das System gehandelt hat. Was nach außen bindet oder Geld bewegt (Angebot, Auftragsbestätigung, Bestellung, Rechnung, Freigabe), bestätigt ein Mensch, bis der Betrieb es ausdrücklich anders einstellt. | Muss | Entlastung ohne Kontrollverlust. | Review; Test je Automatik |

## Technik

| Nr | Regel | Stufe | Begründung | Absicherung |
|---|---|---|---|---|
| T1 | Modularer Monolith: ein Host, jedes Fachmodul implementiert `IModule` mit `ModuleManifest` (Kennung, Version, Schicht, `DependsOn`, genutzte Module, Berechtigungen, Rollen, Ereignisse, Vorgangstypen, Nummernkreise, T-Codes) und wird im `ModuleCatalog` eingetragen. Das Manifest muss den tatsächlichen Verweisen entsprechen. | Muss | Einfacher Betrieb, trotzdem trennbare Module; Manifest ist die prüfbare Modulbeschreibung. | Test: `ModuleCatalogTests`, `Modullandschaft` |
| T2 | Ein Fachmodul referenziert nur den Kern und fremde `*.Contracts`, nie fremde Implementierungen; der Kern kennt kein Fachmodul. | Muss | Module bleiben austauschbar. | Test: `ModulgrenzenTests` |
| T3 | `*.Contracts` enthalten nur Schnittstellen, records und Enums, referenzieren höchstens `TwErp.Kernel`, sind persistenzfrei und im eigenen Modul implementiert. | Muss | Verträge ohne versteckte Logik. | Test: `ModulgrenzenTests` |
| T4 | Fremde Verträge werden optional aufgelöst (`GetService`); ein Modul bleibt ohne das andere lauffähig. | Muss | Installation mit Teilmengen von Modulen. | Review |
| T5 | Zwischen Modulen nur fachliche Schlüssel (Artikelnummer, Arbeitsplatznummer …), keine Fremdschlüssel über Schemas. | Muss | Schemas bleiben unabhängig migrierbar. | Review |
| T6 | `Domain/` jedes Fachmoduls ist persistenzfrei (reine Fachlogik). | Muss | Fachlogik schnell und vollständig testbar. | Test: `Domain_der_Fachmodule_ist_persistenzfrei` |
| T7 | Jedes Modul hat ein eigenes Schema (= Modulkennung) mit eigener Migrationshistorie; jede Modelländerung bringt ihre Migration mit; eigenes SQL nennt das Schema in Anführungszeichen. | Muss | Module unabhängig aktualisierbar; Tests mit Schemapräfix. | Test: `Jeder_DbContext_nutzt_das_Schema_seines_Moduls…`, `Migrationen_passen_zum_Modell` |
| T8 | Architekturtests finden Module und Verträge selbst (Ordnerstruktur, keine Handlisten) und prüfen Schichtregel (Verweise nur nach unten, nach oben nur Ereignisse und Erweiterungspunkte), Zyklenfreiheit sowie Manifest gegen echte Verweise und T-Codes. | Muss | Grenzen bleiben bei 30–40 Modulen ohne Pflegeaufwand prüfbar. | Test: `Modullandschaft`, `PlattformTests` |
| T9 | Mandantendaten implementieren `IMandantEigen` (automatischer Abfragefilter); der Mandant kommt aus der Sitzung, nie aus einem Kopf oder Parameter. | Muss | Keine Daten über Mandantengrenzen. | Test: `BenutzerDatenbankTests`, Mandantentrennung in den Datenbanktests |
| T10 | Jeder Endpunkt trägt genau eine Schutzart: `.Berechtigung(schluessel)`, `.NurAngemeldet()` oder `.Anonym()`; anonym nur die festgelegten. | Muss | Kein vergessener Endpunkt. | Test: `EndpunktschutzTests` |
| T11 | Berechtigungen heißen `<modul>.<objekt>.<aktion>`, stehen im Manifest mit Rollenvorschlag, und jeder Schlüssel wird benutzt. | Muss | Einheitliches Rechtemodell, keine toten Rechte. | Test: `EndpunktschutzTests`, `BerechtigungskatalogTests` |
| T12 | Sensible Felder (Sätze, Zuschläge, Kosten, Gewinn) sind Feldrechte im Manifest; der Server entfernt sie aus jeder Antwort ohne Recht. | Muss | Vertrieb sieht Preise, nicht die Kalkulationsbasis. | Test: `PaketBDatenbankTests` (generisch über alle GET) |
| T13 | Fachliche Entitäten sind `[Protokolliert]`; das Änderungsprotokoll entsteht in derselben Transaktion; jedes Objekt hat `…/{id}/aenderungen`. | Muss | Wer hat wann was geändert – nachvollziehbar. | Test: `PaketBDatenbankTests`; neue Entitäten: Review |
| T14 | Schreibende Anfragen nur mit CSRF-Kopf `X-TW-Anfrage` und JSON; Fehler als ProblemDetails (400 mit `errors` je Feld, 409 mit `aktuelleVersion`, 503 ohne Datenbank). | Muss | Sicher und einheitlich für die Oberfläche. | Test: `SicherheitHostTests`, Host-Tests je Modul |
| T15 | Kein Cloud-Dienst: TW-ERP läuft vollständig auf eigener Hardware; keine Laufzeitabhängigkeit von fremden Diensten (SaaS, Telemetrie, CDN). Einzige Verbindung nach außen: das Betriebswerkzeug lädt Releases. | Muss | Vorgabe des Nutzers; Daten bleiben im Haus. | Review |
| T16 | Prod und Dev strikt getrennt: eigene Ordner, Dienste, Datenbank-Cluster und Ports; die Datenbank trägt eine Umgebungsmarke, der Host startet nicht gegen die falsche. | Muss | Tests und Demodaten dürfen Produktivdaten nie berühren. | Test: `UmgebungsmarkeDatenbankTests`, `UmgebungHostTests`, `BetriebsablaufTests` |
| T17 | Demodaten nur in Dev und nur im Mandanten 900; Prod startet ohne Demodaten und ohne Demobenutzer. | Muss | Produktivdaten bleiben sauber. | Test: `BetriebsablaufTests` (`DemoBeimStart` je Umgebung) |
| T18 | Release erst in Dev, dann in Prod aktiv schalten; `--ohne-dev` nur im begründeten Notfall. | Muss | Fehler fallen in Dev auf, nicht im Betrieb. | Test: `BausteineTests.Freigaberegel` |
| T19 | Gast-Zugang (alle Rechte) nur in Development ohne Datenbank, nie in Production. | Muss | Kein Hintertürchen im Betrieb. | Test: `SicherheitHostTests`, `BenutzerDatenbankTests` |

## Sicherheit und Datenschutz

| Nr | Regel | Stufe | Begründung | Absicherung |
|---|---|---|---|---|
| S1 | Keine Passwörter, Verbindungszeichenfolgen, Tokens oder Schlüssel im Repo: lokal User Secrets oder `appsettings.Local.json` (gitignored), im Betrieb Konfiguration außerhalb des Programmordners. | Muss | Das Repo wird öffentlich. | Review; `.gitignore` |
| S2 | Keine Passwörter, Verbindungsdaten oder Sitzungsdaten im Log; einzige Ausnahme ist der einmalige Einrichtungscode. | Muss | Logs werden weitergegeben und gesichert. | Review |
| S3 | Passwörter nur als Hash (Identity, PBKDF2); Sperre nach Fehlversuchen; falsches Passwort und unbekannter Name sind nicht unterscheidbar. | Muss | Stand der Technik. | Test: `BenutzerDatenbankTests` |
| S4 | Bekannte Demopasswörter nur für Demobenutzer im Mandanten 900; bei Serverinstallation sperren oder Wechsel erzwingen. | Muss | Demozugänge dürfen kein Einfallstor sein. | Review |
| S5 | Im öffentlichen Repo keine Geschäftsinhalte (Sortiment, Preise, Kunden, Lieferanten, Geschäftspläne), keine Namen realer Firmen (Kunden, Lieferanten, frühere Arbeitgeber) und keine Heimnetzdaten (Hostnamen, IP-Adressen, Domain, Infrastruktur, E-Mail-Adressen). Das gehört ins private Repo `TW-ERP-intern`. | Muss | Das Repo wird öffentlich; Geschäftsideen und Netz bleiben privat. | Review; Suche nach privaten Begriffen vor jedem Commit |
| S6 | Demodaten sind erfunden; Maschinen dürfen mit Hersteller und Typ benannt sein (nur in Demodaten), Werkstoffe generisch, keine echten Personen, Kunden oder Lieferanten. | Muss | Demomandant geht mit der Testversion hinaus. | Review |
| S7 | Testzugänge (`X-Test-…`-Köpfe) gibt es nur in Testprojekten, nie im Produktivcode. | Muss | Kein Umgehen der Anmeldung. | Test: `Keine_Produktiv_Assembly_kennt_die_Testkoepfe` |
| S8 | Personenbezogene Daten (Mitarbeiter, Ansprechpartner) nur soweit nötig, Zugriff über Rechte, Änderungen protokolliert. | Soll | DSGVO-Grundsätze; HR kommt später. | Review |
| S9 | Abhängigkeiten ohne bekannte Schwachstellen (NuGet transitiv, npm). | Muss | Server im Firmennetz. | Test: `tools-dotnet/check-vulnerable.ps1` (CI), Dependabot-Warnungen |
| S10 | Öffentliches Repo so allgemein wie möglich: keine Namen von Vergleichssoftware, Zielplattformen/Hosting oder eigenen anderen Projekten in Doku, Code und Oberfläche; Herstellernamen nur in Demodaten. Details gehören nach TW-ERP-intern. | Muss | Repo ist öffentlich. | Review, Suche vor dem Commit |
| S11 | Secret Scanning mit Push Protection bleibt eingeschaltet. | Muss | Zweites Netz zu S1. | GitHub-Einstellung |
| S12 | KI ist ein austauschbarer Helfer über eine eigene Schnittstelle und läuft lokal; Betriebs- und Kundendaten gehen nicht ohne ausdrückliche Freigabe an fremde Dienste. Sie schlägt vor, entscheidet nicht, hält die Rechte des Benutzers ein, und ihr Beitrag ist gekennzeichnet. Ohne KI bleibt das ERP voll benutzbar; Preise, Gewichte und Zeiten rechnet immer der geprüfte Rechenkern. | Muss | Vertrauliche Zeichnungen und Preise; Rechenergebnisse müssen stimmen (Q5). | – (kommt mit der ersten KI-Funktion) |

## Qualität

| Nr | Regel | Stufe | Begründung | Absicherung |
|---|---|---|---|---|
| Q1 | Jedes Akzeptanzkriterium hat einen Test, und die Zuordnung steht in [TESTSTRATEGIE.md](TESTSTRATEGIE.md). | Muss | Nur Geprüftes gilt als erfüllt. | Review |
| Q2 | In den Hauptstand (`main`) und in ein Release kommt nur, was alle Prüfstufen bestanden hat: `npm run test:all` und `tools-dotnet/freigabe.ps1` (Format, Release-Build, Tests, Schwachstellen, Start-Rauchtest). In Arbeitszweigen einer Welle genügen Build ohne Warnungen und die Tests der geänderten Teile; nach dem Zusammenführen laufen alle Prüfstufen auf dem gemeinsamen Stand. Ein grüner Lauf des Workflows „Prüfung“ für genau diesen Commit zählt für die Stufen, die er enthält; `main` nimmt auf GitHub nur solche Commits an. | Muss | Parallel arbeiten, ohne Ungeprüftes auszuliefern (Nutzer 22.12.2026). | pre-push-Hook, CI, `freigabe.ps1` |
| Q3 | 0 Warnungen: Release-Build mit Warnungen als Fehler, `dotnet format` ohne Änderung, ESLint `--max-warnings 0`. | Muss | Warnungen verdecken echte Fehler. | CI, `freigabe.ps1` |
| Q4 | Hooks werden nie übersprungen (`--no-verify`); Analyzer-Regeln nur mit Begründung in `.editorconfig` abschwächen. | Muss | Prüfstufen sind nicht verhandelbar. | Review |
| Q5 | Rechnungen im ERP müssen nachweislich stimmen: Jede Fachrechnung hat je Fall einen unabhängig von Hand gerechneten Referenzwert (Rechenweg im Testkommentar) und Eigenschaftstests (FsCheck, fast-check). Mutationstests ergänzen das (Kalkulation über der Bruchschwelle, Mengen ≥ 90 %). | Muss | Fehler in Formeln fallen sonst niemandem auf, erst recht ohne sichtbaren Rechenweg; Tests müssen Fehler auch finden. | Review; Stryker (`dotnet stryker`, `npm run test:mutation`) |
| Q6 | Neue Seiten bekommen E2E-, a11y- und Visual-Tests in Hell und Dunkel (E2E scheitert bei Konsolenfehlern); neue Persistenz bekommt Datenbanktests mit eigenem Schemapräfix. | Muss | Oberfläche und SQL sind Teil des Produkts. | Test: `e2e/`, `tests/TwErp.Datenbank.Tests` |
| Q7 | Doku wächst mit: ENTWICKLUNG.md (API, Befehle), TESTSTRATEGIE.md (Kriterien), BACKLOG.md (Stand, Annahmen), ARCHITEKTUR.md (Module, Verträge) im selben Commit. | Soll | Der nächste Bearbeiter startet ohne Vorwissen. | Review |
| Q8 | Unabhängiges Gutachten an Meilensteinen (Modul fertig, vor Phasenwechsel); Befunde kommen ins Backlog. | Soll | Zweite Meinung bei großen Entscheidungen. | Review |
