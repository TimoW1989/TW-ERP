# Backlog

Arbeitsliste für die selbstständige Entwicklung. Oben steht, was als Nächstes kommt.
Jeder Punkt gilt erst als erledigt, wenn die Prüfstufen grün sind (`npm run test:all`,
`tools-dotnet/freigabe.ps1`), committet und gepusht ist. Erledigtes wandert mit Datum
und Commit nach unten.

Regeln:
- **Nutzerwünsche:** Jeder neue Wunsch oder jede Entscheidung des Nutzers kommt sofort in
  das interne Wunschregister (Register mit Status, privates Repo `TW-ERP-intern`); dort wird nichts gestrichen.
- **Selbst nutzen, aus Sicht der Fachanwender:** Jedes Modul hat seine eigenen Nutzer.
  Beim Bauen und nach jedem größeren Punkt TW-ERP im Browser in deren Rolle bedienen
  (realistische Aufgabe, Demomandant 900): Kalkulation → Kalkulator; Fertigungsplanung →
  Arbeitsvorbereiter/Fertigungsleiter; Werker-Terminal → Maschinenbediener mit Handschuhen;
  Vertrieb/CRM → Innendienst und Außendienst; Einkauf → Einkäufer; Lager/Logistik →
  Lagerist und Versand; Qualität → QS/Schweißaufsicht; Faktura → Buchhaltung; Personal →
  Personalsachbearbeitung; System → Administrator. Was hakt oder fehlt, kommt als neuer
  Punkt in diese Liste (Abschnitt „Aus der Nutzung“).
- **Fachliche Vorgaben des Nutzers:** Arbeitsplätze legt der Anwender selbst an; daraus
  ergeben sich die Kapazitäten. Die Plantafel kommt schon in Phase 2.
- Rückfragen an den Nutzer nur bei wirklich wichtigen Entscheidungen; sonst sinnvolle
  Annahme treffen und hier unter „Annahmen“ notieren.

## Als Nächstes

Reihenfolge seit 21.12.2026 nach einem internen Gutachten (Top 10).
Ziel: verkaufbares „Produkt 1“ = Kalkulation bis Angebot.

1. **Detailkalkulation Drehen – Nacharbeit:** feinere Werkstoffgruppen (z. B. P1–P4: Baustahl,
   Vergütungsstahl wie 42CrMo4, Werkzeugstahl; N: Alu vs. Messing/Kupfer), Vorgaben (zv, Grundrüsten,
   je Werkzeug, Werkstückwechsel) je Arbeitsplatz/Arbeitsplatzart statt fest im Kopf, verwendete
   Schnittwerte beim Übernehmen festhalten („Stand von damals“), Ausdrehen und „Anzahl“ an jedem
   Typ, Kurzbausteine, KA11-Filter mit Klartext; Kalibrierfaktor je Arbeitsplatz × Werkstoffgruppe.
   *Stand 21.12.2026:* umgesetzt: P1–P4/N1–N3 mit Migration (P→P2, N→N1), Vorgaben und
   Kalibrierfaktor je Arbeitsplatz (CR02, Herkunft im Detail), Schnittwertstand mit „Neu rechnen“, Anzahl,
   Ausdrehen, KA11 mit Klartext; offen: Kurzbausteine, Kalibrierfaktor je Werkstoffgruppe, Ø außen nach
   Absatz automatisch (folgt Ausgangs-Ø), Bohren außermittig ohne Prüfung angetriebener Werkzeuge.
2. **Benutzerverwaltung** (Nutzer 21.12.2026: vorgezogen). Paket A: Anmeldung (ASP.NET Core
   Identity, Cookie, Passwort-Hash), Benutzer, Rollen, Berechtigungen je Modul und Aktion (jedes
   Modul meldet seine Berechtigungen im Manifest an), Prüfung serverseitig an jedem Endpunkt
   (Architekturtest: kein Endpunkt ohne Berechtigung), Mandant aus der Anmeldung statt Header,
   Verwaltung (Benutzer/Rollen), mitgelieferte Rollen Administrator, Kalkulator,
   Arbeitsvorbereitung, Vertrieb, Werker, Nur lesen; Demobenutzer je Rolle. Paket B: Oberfläche
   nach Berechtigung (Kacheln/Knöpfe/T-Codes), sensible Felder (Stundensätze, Zuschläge, Gewinn),
   Werker-Anmeldung per PIN/Ausweis an registrierten Terminal-Geräten, Änderungsprotokoll.
   Später optional: Windows-/AD-Anmeldung. Einheitliche T-Codes (CR01 = anlegen, wie in ERP-Systemen üblich).
   *Stand 21.12.2026:* Paket A fertig und grün (Backend, SU01/SU3/PFCG, Anmeldeseite, E2E/Visual je Rolle,
   Testversion-LIESMICH, ENTWICKLUNG.md). Offen ist Paket B; dazu Mandantenverwaltung (Einrichtung ohne
   Mandant endet sonst mit 409).
   *Stand 21.12.2026 (Paket B, Backend):* Feldfilter statt Vorstufe (Felder im Manifest, entfernt in jeder Tiefe
   unter `/api/<modul>`; Arbeitsplatz ändern ohne `saetze.sehen` lässt Sätze stehen), Änderungsprotokoll
   `<schema>.aenderung` in jeder Transaktion (`[Protokolliert]`, Kindzeilen unter dem Kopf, sensible Felder nur mit
   Feldrecht lesbar), `GET …/{id}/aenderungen` für Kalkulation und Arbeitsplatz, `GET /api/system/protokoll` und
   `/anmeldeprotokoll` (`system.protokoll.sehen`), Mandantenverwaltung `/api/system/mandantenverwaltung` für
   Systemverwalter (anlegen, umbenennen, sperren), Einrichtung ohne Mandant legt den ersten an. Werker-PIN/Terminal
   verschoben zum Modul Werker-Terminal.
   *Stand 21.12.2026 (Paket B, Oberfläche):* Seiten-Schlüssel je Route/T-Code, Launchpad nur mit erlaubten Kacheln,
   T-Code ohne Recht abgewiesen, Direktaufruf → „Keine Berechtigung“ mit Schlüssel; Knöpfe nach Recht, Formulare ohne
   Änderungsrecht schreibgeschützt (KA02, CR02, OP4A, SCAL, KA11); ohne Feldrecht keine Sätze/Zuschläge/Kosten
   (Staffel gesicherter Kalkulationen rechnet der Server). Abschnitt „Änderungen“ in KA02/CR02, „Anmeldungen“ in SU01,
   SCC4 Mandantenverwaltung (nur Systemverwalter), Einrichtung mit erstem Mandanten. Offen: zentrale
   Protokollansicht (SM20-artig, API steht), Benutzeroberfläche für Mandanten-Admins ohne Systemverwalter.
2a. **Installation Paket 1** nach `docs/konzepte/installation-betrieb.md` (Nutzerwunsch 21.12.: früh,
   erst Laptop, Prod und Dev strikt getrennt, Releases erst in Dev, dann in Prod aktiv schalten):
   Umgebungskennung, Konfiguration/Cookie/Data-Protection je Umgebung, Umgebungsmarke in der DB,
   Migrieren-Befehl, /health mit DB, Windows-Dienst/systemd, release.yml, `twerp-betrieb`
   (einrichten, aktualisieren, zurück, sichern). Paket 2: Linux-Server (je Umgebung ein Container oder eine VM im eigenen Netz, Reverse Proxy, HTTPS).
   *Stand 21.12.2026:* Paket 1 fertig, alle Prüfstufen grün (format, typecheck, lint, npm test,
   test:all 482/85/20, freigabe.ps1). Umgebung `Umgebung:Kennung` (Chip PROD, Band DEV, Titel, Favicon), Cookie/
   Data-Protection je Umgebung, `kern.installation` + Startprüfung, `TwErp.Host migrieren [--marke-setzen]`,
   `--version`, `--konfig`/`TWERP_KONFIG`, `/health` mit DB, Dienstbetrieb, ForwardedHeaders, Prod ohne Demodaten,
   Version 2026.12.1, `release.yml`, `twerp-betrieb` (einrichten/status/aktualisieren/zurueck/sichern), docs/BETRIEB.md.
   Nächster Schritt: Nutzer führt `einrichten` als Administrator aus (manueller Durchlauf Abnahme 1–7 als Protokoll),
   Tag v2026.12.1 erst nach Commit. Danach Paket 2 (siehe Konzept 6).
2a+. **Repo öffentlich vorbereiten** (erledigt 21.12.2026 bis auf das Umschalten der Sichtbarkeit durch den
   Nutzer): Geschäftsunterlagen liegen im privaten Repo `TW-ERP-intern`, Historie bereinigt, LIESMICH mit
   „Alle Rechte vorbehalten“.
2a++. ~~**Neues Repo**~~ (erledigt 21.12.) (Nutzer 21.12.: „neues Repo mit bereinigter Historie anlegen“): GitHub-Repo TW-ERP →
   TW-ERP-alt (privat) umbenennen, neues privates TW-ERP mit bereinigter Historie + Tags, Releases
   (v2026.12.1, testversion-0.1.0-1/-2) samt Dateien übertragen, CI/Release prüfen, lokal umstellen.
   Öffentlich schaltet der Nutzer. Direkt nach Commit von 2b Paket A.
2b. **Kern-Datenmodell** (Querschnitt): Mengeneinheiten
   mit Umrechnung (Stk, kg, m, m², Dicke × Dichte), Chargen (mehrstufig), Betriebsmittel als zweite
   Ressource neben der Maschine (Werkzeug/Form, Pressform, Gehänge, Peripherie), Kostenart Energie.
   Früh, weil späteres Nachrüsten jede Tabelle trifft.
   Stand 21.12.2026 (Paket A, Backend): `TwErp.Kernel/Mengen` (Katalog, `Menge`, `Preis`, `Umrechner` mit Weg und
   Pflegeprüfung), `kern.mengeneinheit` + `/api/system/mengeneinheiten`, Modul `material` (Werkstoff, Halbzeuggeometrie,
   Artikel mit berechneten/manuellen Brücken, Vorschau, Proberechner, Verträge `IWerkstoffAuskunft`/`IArtikelAuskunft`,
   Demodaten 900), Rechte im Manifest, Änderungsprotokoll, Tests (Property, Referenz, Architektur, Host, Datenbank).
   Abweichung: Rechte `material.charge.*`, `.zeugnis.*`, `.rezyklat.freigeben` erst mit Paket B (jeder Schlüssel braucht
   einen Endpunkt); `Zerspanungsgruppen` als record `Zerspanungsgruppe.Alle` (Verträge nur Schnittstellen/records).
   Nachtrag Zeichnungsteil: Kennzeichen am Artikel (Zeichnungsnummer + Index Pflicht), Tabelle `material.artikel_index`
   (Index, Status in Arbeit/freigegeben/gesperrt, gültig ab, Änderungsgrund/-notiz, Sperrgrund); mehrere freigegeben
   (Kunden bestellen auch ältere), genau einer aktuell (`artikel.zeichnungsindex`); Recht `material.index.freigeben` (AV).
   Stand 21.12.2026 (Paket A, Oberfläche): CUNI, MW01/MW02, MM01–MM03 mit Live-Umrechnung, Rechenweg, Proberechner und
   Indizes; Kacheln „Material“; E2E, a11y hell/dunkel, Visual, Screenshots.
   Stand 21.12.2026 (Paket B1): Tabellen `material.charge`, `.chargenbezug`, `.zeugnis`, `.zeugnis_charge`; Charge mit
   Artikel + Index, Menge (Kernel-Mengen), Stufe → Herkunft Zugang/Produktion/Mahlgut, Status frei/gesperrt (mit Grund),
   Masse aus Maß × Dichte bzw. Umrechnung (Rechenweg gespeichert, nicht gewogen), Rezyklatanteil massengewichtet mit
   Rechenweg (Mahlgut 100 %, Sorte REIN = Neuware, Neuware nimmt kein Rezyklat an), Genealogie per rekursiver Abfrage
   (Tiefe 50, Ring 400, Eltern mit Kindern 409), Zeugnisse 2.1–3.2 mit Ablage-Platzhalter und Vererbung an Nachfahren,
   Verträge `IChargenAuskunft`, `IRezyklatPruefung` (Abnehmer als Parameter, Sperrkennzeichen „kein Rezyklat“),
   Rechte `material.charge.*`, `.zeugnis.sehen|aendern`, `.rezyklat.pruefen`; MSC1–MSC3, MB56, Kachel „Chargen“;
   Demokette 900 (Granulat + Mahlgut → Pressung 20 % → Platten → Zuschnitte/Reststück → Mahlgut → Pressung 30 %;
   reine Kette 0 %; Rundstahl C45 mit 3.1 → Fertigungslos). Tests: Property (Mischung, Genealogie), Referenz, DB, Host,
   E2E inkl. axe hell/dunkel.
   Offen: Rezyklatsperre am Kunden (Kundenmodul: `Abnehmer` aus dem Kundenstamm füllen, Prüfung in Angebot/Auftrag/
   Versand), Ausnahme `material.rezyklat.freigeben` mit dem ersten Beleg, Zeugnisdatei über DMS, Bestand/Lagerplatz je
   Charge (Lager), Chargenzuordnung aus dem Wareneingang (aus dem Fertigungsauftrag seit Welle 18).
   Bezug Kalkulation/Auftrag/Bestand je Artikel + Index, Zeichnungsdateien je Index (DMS).
   Stand 21.12.2026 (Paket B2): in `ressourcen` Tabellen `betriebsmittel` und `energiepreis`, Energiebedarf
   als jsonb am Arbeitsplatz (Migration `BetriebsmittelEnergie`, bestehende Plätze `[]`). Betriebsmittel: Art Werkzeug/
   Vorrichtung/Form/Sonstiges (Prüfmittel seit Welle 17 im Modul `pruefmittel`), Nummernkreis `ressourcen.betriebsmittel` (`BM-00001`), Status, Eigentum eigen/
   Kunde (Kunde als Text bis `partner`, Kennzeichnung des Kunden), Arbeitsplatz (Nummer) und Lagerort, Prüf-/Wartungsfrist
   als Datum mit Fristzustand (30 Tage Vorlauf), Standmenge mit Kernel-Menge, Anschaffungswert unter Feldrecht.
   Energie: Dimension `Leistung` (W, kW) und `Leistungsrechnung.Energie` im Kern; Bedarf je Energieart (Anschluss,
   Betrieb, Bereitschaft), Preise Strom/Gas/Druckluft mit „gültig ab“, Energiekosten je Stunde mit Rechenweg.
   Verträge `IBetriebsmittelAuskunft`, `IEnergieAuskunft` (noch ohne Nutzer, mit Datenbanktest); Rechte
   `ressourcen.betriebsmittel.sehen|anlegen|aendern|loeschen`, Felder unter `ressourcen.saetze.sehen`; Änderungsprotokoll;
   T-Codes CF01/CF02/CF03, OP4E, Kachel „Betriebsmittel“ (CF03; das Launchpad scrollt nicht), Energie-Karten in CR02;
   Demodaten 900 (Betriebsmittel, Kundenform, Energie der sechs Demo-Arbeitsplätze).
   Tests: Kernel/Ressourcen Unit und FsCheck (Energie linear, W/kW gleich, Zerlegung = Summe, Fristgrenzen),
   Host, Datenbank, E2E inkl. axe hell/dunkel, Visual (CR02, Launchpad).
   Offen: Energie im Stundensatz und in der Kalkulation (Maschine + Energie + Lohn nach Konzept, Anteil Betrieb/
   Bereitschaft je Arbeitsgang), Betriebsmittel am Arbeitsgang (Kalkulation/Arbeitsplan), mehrere passende
   Arbeitsplätze je Betriebsmittel, Zählerjournal und Wartungsplan (`instandhaltung`), Belegung (`plantafel`),
   Kunde aus `partner`, Ereignis `BetriebsmittelWartungFaellig`, Löschschutz für Betriebsmittel in Belegen.
2c. ~~**Stufe 0 – Plattform-Nachträge**~~ (erledigt 21.12.) (Architektur-Zielmodell 21.12., vor allen neuen Fachmodulen):
   Nummernkreisdienst im Kernel statt „höchste Nummer + 1“; Outbox je Schema mit Zusteller und Systemkontext
   (Mandant ohne Sitzung); ModuleManifest um Schicht, genutzte Contracts, Ereignisse, Vorgangstypen und T-Codes
   erweitern, Architekturtests mit automatischer Modulsuche und Schichtregel (Verweise nur nach unten,
   nach oben nur Ereignisse/Erweiterungspunkte); Feldfilter modulübergreifend (Daten aus fremden Contracts
   ebenfalls gefiltert); Erweiterungspunkte als eigene Vertragsart; `IBetriebskalender` als Kern-Schnittstelle.
   **Stand 21.12.: gebaut.** `INummernkreise` (Kern, Tabelle `kern.nummernkreis`, `UPDATE … RETURNING`, Startwert
   über `INummernkreisBestand`) für Kalkulationen (`kalkulation.kalkulation`) und Chargen (`material.charge`,
   `{JJ}-{N:6}`); Ausgangs-/Eingangsbuch in jedem Schema, `Ereigniszusteller` als Hintergrunddienst mit
   `Systemkontext`, Wiederholung und Totliste, erstes Ereignis `material.artikelindex.freigegeben` (noch ohne
   Abonnent); Manifest mit Schicht, `Nutzt`, Ereignissen, Vorgangstypen, Nummernkreisen, T-Codes; Architekturtests
   ohne Handlisten (`Modullandschaft`, `PlattformTests`); `[Feldrecht]` an Vertragsfeldern, Feldfilter
   modulübergreifend (Leck Stundensatz unter `/api/kalkulation/arbeitsplaetze` geschlossen); `[Erweiterungspunkt]`
   (`IEinheitenverwendung`, `INummernkreisBestand`, `IDemodaten`, `IBetriebskalender`, `IArbeitsplatzverwendung` –
   Arbeitsplatz in Kalkulation verwendet → nicht löschbar). Offen: Leitplanken T1 (Manifest-Inhalt) und T8
   (Handlisten in Architekturtests) an den neuen Stand anpassen – nur nach Rückfrage, Vorschlag im Bericht;
   Totliste in der Oberfläche (Systemverwaltung) und Wiederanstoß; `IBetriebskalender` nutzt noch niemand;
   Reihenfolge innerhalb der Abwicklung (R1) prüft der Test erst mit dem ersten Abwicklungsmodul (heute nur zyklenfrei).
2d. ~~**`fertigungsplanung` aufteilen:**~~ (erledigt 21.12., Umbenennung in `ressourcen`; `fertigung`/`plantafel` folgen laut 2e) Stamm (Arbeitsplätze, Kapazität, Kalender) → Modul `ressourcen`;
   Fertigungsaufträge später → `fertigung`; Plantafel → `plantafel`. Jetzt umbenennen, solange nur Demodaten
   existieren (Migration, T-Codes bleiben). Danach Kern-Datenmodell Paket B2 (Betriebsmittel, Energie) in `ressourcen`.
   *Stand 21.12.2026:* umbenannt. Projekte `TwErp.Ressourcen`/`.Contracts`/`.Tests`, Namensraum,
   Kennung, Schema und Route `/api/ressourcen`, Rechte `ressourcen.*`, Manifest „Ressourcen“, Launchpad-Gruppe
   „Ressourcen“ (Kachel „Arbeitsplätze“), T-Codes CR01/CR02/OP4A/SCAL/CM01 unverändert. Übergang bestehender
   Installationen: Manifest `FruehereKennungen = ["fertigungsplanung"]`; `Schemaumzug` benennt das alte Schema vor
   den Migrationen um (Daten, Änderungsprotokoll, Migrationshistorie ziehen mit, Ids unverändert), Migration
   `Umbenennung` schreibt Feldrechtsschlüssel im Änderungsprotokoll um, der Rollenabgleich beim Start die Rechte
   aller Rollen; Test `RessourcenUmzugDatenbankTests` (Stand v2026.12.1 aufgebaut und migriert). Der
   Kapazitätsabgleich CM01 bleibt vorerst in `ressourcen` und zieht mit `plantafel` um. `fertigung` und
   `plantafel` sind noch nicht angelegt (nur Zielmodell). **Danach B2 in `ressourcen`** (Konzept Kern-Datenmodell 5/6,
   Namen dort nachgezogen).
2f. ~~**Umgebungswahl bei der Anmeldung**~~ (erledigt 21.12., offen: gemeinsame Startadresse) (Nutzer 21.12.): Umschalter „Produktiv | Entwicklung“ auf der
   Anmeldeseite, wechselt zur Anmeldung der anderen Umgebung (Partneradresse in der Konfiguration, von
   `twerp-betrieb einrichten` gesetzt und bei bestehenden Installationen per `aktualisieren` nachgetragen);
   strikte Trennung bleibt (eigene Prozesse, Datenbanken, Cookies). Dev-Kennzeichnung dezenter: kleiner Hinweis
   „Entwicklung · Version …“ in der Kopfleiste statt Band; Titel `[DEV]` und eigenes Favicon bleiben. Optional
   gemeinsame Startadresse. Danach Release.
   *Stand 21.12.2026:* gebaut. `Umgebung:Partner:Adresse`/`:Name` → `partner` in `/api/system`;
   Anmeldeseite mit Umgebungswahl (Link auf die Partneranmeldung, aktuelle Umgebung `aria-current`); Dev-Hinweis in
   der ShellBar (`warning` auf `warning-soft`); `twerp-betrieb einrichten`/`aktualisieren` tragen den Partner nach.
   Nebenbei: Tastenhinweis im Knopf (`.tw-btn-key`) mit geladenem Mono-Schnitt 400 statt Kunstfett. Offen:
   gemeinsame Startadresse (optional), Release.
2g. **Anmeldeseite Variante A (Entwurf 21.12.)** (Nutzer 21.12.: nach Empfehlung umsetzen, Sofort und Folgepaket aus
   dem Gutachten zur Anmeldeseite). *Stand 21.12.2026:* gebaut. Umgebungswahl als beschriftete
   Zeile „Umgebung“, gewählte Umgebung hell mit Haken (`accent-soft`, in Dev `warning-soft`), `aria-current="page"`,
   Hilfetext einzeilig; Umgebungs-Badge im Kartenkopf, Version einmal in der neuen Fußzeile der Karte; Dev:
   Kartenkante und 3-px-Linie unter der Kopfleiste in `--warning` (Linie auch nach der Anmeldung). Fehlertext bei
   401 mit „Passwort neu eingeben. Anmeldedaten gelten nur in der Umgebung …“, Fokus ins Passwort; Demohinweis nur in
   Dev (ohne „LIESMICH“), sonst „Zugang vergessen? Systemverwalter fragen.“; Feststelltasten-Hinweis, „Anzeigen/
   Verbergen“ am Passwort; Tastenkürzel als Tastenkappe mit `aria-hidden` in allen Knöpfen; Mandant 96 px (`Field
   short`); „Dunkle Darstellung“ (ToggleButton, `aria-pressed`); Ladezustand „Anmelden …“ mit `aria-busy`, kein
   Doppel-Absenden. Tests: `AnmeldungPage.test.tsx`, `e2e/anmeldung-umgebung.spec.ts`, axe Dev mit Fehler, alle
   Visual-Baselines neu (Kopfleiste und Tastenkappe ändern jede Seite).

2e. **Reihenfolge (Nutzer 21.12.2026, Entwürfe und Empfehlungen freigegeben):**
   1. ~~**R1 Funde der AV-Testrunde**~~ (erledigt 22.12.): Charge nicht überbuchen (Rest vorschlagen, Überverbrauch nur mit Begründung,
      Hinweis bei Los schwerer als Einsatz); Suche nach einzelnen Wörtern, Ø und Leerzeichen egal, Werkstoff auch
      über Kurznamen; Rückfrage bei ungesicherten Änderungen auf allen Pflegeseiten; Rolle AV: Kalkulationen anlegen,
      Zeiten und Arbeitsgänge ändern, Kosten und Preise sehen (Zuschläge/Gewinn, Löschen, Freigabe beim Kalkulator).
      **Stand 22.12.:** umgesetzt. Chargen: Rest („nicht verwendet“, kein Lagerbestand) in Liste und Charge, Folgecharge
      schlägt den Rest vor, Überverbrauch nur mit Begründung (am Bezug und im Protokoll), Zeilensperre gegen gleichzeitige
      Verwendung, Hinweis bei schwererer Folgecharge schon vor dem Sichern. Eine Suchlogik für alle Listen (`Suchtext`,
      `lib/suche.ts`). Werkstoff am Artikel über Kurznamen. Rückfrage bei ungesicherten Änderungen auf allen Pflegeseiten
      (`lib/ungesichert.ts`, `lib/useRoute.ts`). Rolle AV mit neuem Recht `kalkulation.zuschlaege.aendern` (Kalkulator,
      Administrator); Detailkalkulation auch nur lesend; Material-Rechenweg nur mit `kalkulation.details.sehen`.
      Anmeldung: gleichzeitige Anmeldungen desselben Benutzers scheitern nicht mehr.
   2. ~~**G1 GUI-Rahmen**~~ (umgesetzt 22.12.) im bestehenden Stil: Startseite über Titel und Haus-Symbol, Pfadanzeige, eigene
      Auswahllisten statt nativer, flachere Kacheln mit „Zuletzt bearbeitet“, Artikelliste mit Trefferzahl.
      **Stand 22.12.:** Kopfleiste mit echtem Link zur Startseite, Darstellung als Symbolknopf rechts; Pfadanzeige aus den Manifesten;
      Auswahlliste und Menüknopf überall, Rückfragen im eigenen Dialog, beides per Test abgesichert; „Zuletzt bearbeitet“;
      Module auf eigener Seite (SM01); Trefferzahl und „Filter zurücksetzen“ in den Listen; Startfokus, Fokus nach Fehler,
      Enter in der Suche, Anzeigemodus, Erfolgsmeldungen, Datum nach Ortszeit. Bausteine: ENTWICKLUNG.md „Bausteine der Oberfläche“.
   3. ~~**G2 Kalkulationsseite**~~ (umgesetzt 22.12.): kompakter Kopf, einzeilige Arbeitsgänge ohne Überlauf ab 1280 px, Werte unter den
      Spaltenköpfen; links Platz für eine schmale Positionsliste lassen.
      **Stand 22.12.:** Kopf in einer Zeile, „Weitere Angaben“ mit den abweichenden Werten; Arbeitsgänge einzeilig mit Laufsatz, Nebenwerte
      aufklappbar (abweichende von selbst), Bezeichnung bricht um statt abzuschneiden; Schema mit Kurzfassung und aufklappbarem Rechenweg;
      Preis und Sichern bleiben beim Scrollen stehen; Enter/Pfeile, Einfg, Strg+Entf, F2 in der Tabelle, Fokus bleibt nach Strg+S stehen.
      Karten als eigene Bausteine (`web/src/components/kalkulation`), Umbruch nach ihrer Breite statt nach dem Fenster. Schemapflege mit
      aufklappbaren Einzelheiten, Schalter „Rüsten/Laufen teilen“, „Stilllegen“ und Kachel (KS02). Änderungsprotokoll mit fachlichen
      Bezeichnungen und Einheiten, neue Kindzeilen ohne leere Felder. Rechenregeln unverändert.
   4. ~~**N1+N2**~~ (umgesetzt 22.12.) Nummernkreise mit Bereich und Warnung, 8-stellige Artikelnummern je Artikelart, neun Artikelarten,
      Umnummerierung der Demo ([Konzept](konzepte/artikelanlage.md)); im selben Release **A1 Vorartikel**
      ([Konzept](konzepte/anfragebearbeitung.md)).
      **Stand 22.12.:** N1: Bereich, Stand und Warnschwelle je Kreis und Mandant, SNRO mit Rechten und Protokoll, voller Kreis → 409 mit
      Klartext. N2: neun Arten mit 25 Vorlagen (Feldregeln je Vorlage), Nummer immer vom System, Vorgabe nur mit eigenem Recht
      für den Import; Oberfläche gehobelt/pressblank, Standardzuschnitt mit Ausgangsartikel und Endstärke, Stückgewicht, Kunde,
      Kunden-Sachnummer, „Ersetzt durch“. MM01 fragt Art und Vorlage und zeigt nur deren Felder. A1: Status Vorartikel/Freigegeben/
      Archiviert, `IVorartikel.AnlegenOderFindenAsync`, MM05 (erfassen, Arbeitsliste mit „fehlt“, Archivvorschlag), Freigabe mit
      Pflichtfeldprüfung in MM02, Ereignis `material.artikel.freigegeben`. Demo 900 umnummeriert, andere Mandanten behalten ihre Nummern.
   5. ~~**N3**~~ (umgesetzt 22.12.) geführte Artikelanlage (Artikelart → Werkstoff → Angaben → Zusammenfassung).
      **Stand 22.12.:** MM01 führt in vier Schritten mit Vorschau, Gewicht mit Rechenweg und Bezeichnungsvorschlag; Kacheln per Klick oder Taste 1–9,
      Strg+Enter weiter, Strg+S legt an, sobald nichts fehlt. Einstieg auch mit Vorlage, Art, Ziffer oder Artikel zum Kopieren (`/nMM01 pressplatte`).
      Hinweis auf mögliche Dubletten. Sortenstamm am Werkstoff (MW02), aus dem Bestand aller Mandanten übernommen; Dickentoleranz und Kanten am
      Zuschnitt, Hersteller-Teilenummer an Zugekauftem. MM05 öffnet Vorartikel in derselben Führung beim ersten fehlenden Schritt und gibt Artikel und
      Index zusammen frei. MM02 nutzt dieselben Feldbausteine und führt zu den Chargen des Artikels.
   6. **Detailkalkulation je Technologie** ([Konzept](konzepte/detailkalkulation-technologien.md)): ~~5a Grundlage und
      Drehen~~ und ~~5b Fräsen mit Bohren~~ (umgesetzt 22.12.). Danach Sägen mit Hobeln und Plattenpressen vor Blech
      ([Plattenbearbeitung](konzepte/plattenbearbeitung.md): Übermaß, Zwischenstärken, Reihenfolge).
      **Stand 5a:** Technologie-Katalog in `ressourcen`, Vorgabe an der Gruppe (OP4A), eigene Liste mit Haupttechnologie am Arbeitsplatz (CR02),
      „Technologie fehlt“ in CR01. Baustein je Technologie (`IDetailtechnologie`), Drehen als erster; der Dialog zeichnet sich aus der Beschreibung.
      Ohne Arbeitsplatz erst Technologie wählen, nichts vorbelegt; ohne Baustein Zeiten von Hand; unpassendes Detail bleibt mit Warnung stehen.
      Gespeicherte Drehdetails im neuen Format, Ergebnisse zeichengleich (126 Referenzfälle). Maschinen- und Personenzeit getrennt, Tabelle
      `richtwert` und Pflege in KA11 als Gerüst (noch ohne mitgelieferte Tabelle).
      **Stand 5b:** Fräsen und Bohren rechnen als eigene Technologien mit Fräserklassen, Neben- und Wechselzeiten als Richtwerten (Konzept Abschnitt 9);
      Arbeitsraum in CR02. Drehen unverändert (126 Referenzfälle zeichengleich).
      Offen aus 5b: Gewindefräsen, Zentrieren, Aufbohren, Bohrbild als Baustein; Abtrag beim Planfräsen aus Roh- und Fertigteil; andere Teilezahl je
      Aufspannung (erst Zuschnitt, dann Einzelteile); KW/KT beim Bohren und Drehen sind aus Stahl abgeleitet und eher vorsichtig (ein neuer Ansatz ändert
      Drehzeiten, eigene Entscheidung); eine Nebenzeit je Schnitt am Arbeitsplatz geht vor die Positionierart.
      Offen aus 5a: übrige Arbeitsraumdaten (Dickenbereich, Pressform) kommen mit der Technologie, die sie prüft (5c, 5d).
   **Neue Reihenfolge ab hier (Nutzer 22.12.2026, nach dem Praxisweg Anfrage bis Kalkulation):**
   7. ~~**R2 Fehler aus dem Praxisweg**~~ (umgesetzt 22.12.).
      **Stand 22.12.:** MM05 zeigt bei bekannter Zeichnung abweichende Angaben als vorhanden/neu und übernimmt sie nur auf Klick; eine Sperre steht mit Grund
      in der Meldung, Sperren verlangt einen Grund. Ansicht „Index offen“ mit Zähler, öffnen und freigeben. Der Vertrieb berichtigt selbst erfasste
      Vorartikel. Werkstoff wie auf der Zeichnung mit Vorschlägen aus dem Stamm. Löschen nur bei einem Irrtum, sonst Sperren oder Archivieren.
   7a. ~~**Update über die Oberfläche**~~ (Nutzer 22.12.2026, umgesetzt 22.12.): Seite SPAM für Systemverwalter, Betriebsdienst `TwErp-Betrieb`
       ([Konzept](konzepte/installation-betrieb.md) 4.5, Anleitung [BETRIEB.md](BETRIEB.md)). Einmal je Rechner als Administrator einrichten.
       Fehler aus dem Betrieb behoben (22.12.): „Jetzt prüfen“ meldete trotz laufender Prüfung einen Fehler (202 ohne Inhalt); jetzt mit Ergebnis der Prüfung.
       Offen: erster Lauf mit echten Windows-Diensten (erst Dev), Signatur der Pakete, engeres Konto als SYSTEM, Linux-Dienst (Paket 3).
   7b. ~~**Lange Listen und Betrieb unter Last**~~ (umgesetzt 22.12.2026): Artikel, Vorartikel, Chargen, Kalkulationen und Zeugnisse seitenweise mit Suche,
       Filter und Sortierung am Server ([So baut man eine Liste](ENTWICKLUNG.md#so-baut-man-eine-liste)), Auswahllisten für Artikel und Chargen suchen am
       Server, Kennzahlen der Kalkulationsliste als berechnete Spalten, Suchspalte mit Trigramm-Index, SQL-Protokoll im Betrieb nur Warnungen, Antworten komprimiert.
       Bei 50.000 Artikeln, 50.000 Chargen und 20.000 Kalkulationen: 400 virtuelle Bürobenutzer ohne Fehler, 95 % höchstens 60 ms, jede Liste einzeln 95 % unter 200 ms
       ([Messwerte](TESTSTRATEGIE.md#lasttest-von-hand-nicht-teil-von-testall)). Das erste Update danach dauert bei diesem Bestand rund 30 s länger (Spalten und Index).
       Offen: Betriebsmittel seitenweise, wenn der Stamm in die Tausende wächst.
       Mehrere Host-Instanzen: Rechte-Cache, Anmelde-Ratenlimit und Start ohne Sperre offen; die Poolgröße ist einstellbar (`Datenbank:Poolgrenze`), der Betreiber muss sie auf die Hosts verteilen. Maschinendaten: nur Zustandswechsel ins
       Ausgangsbuch, Rohereignisse gebündelt mit Löschfrist (Zusteller schafft heute höchstens 50 je Sekunde und Schema).
   8. ~~**Kalkulation Paket 3**~~ (umgesetzt 22.12., [Konzept](konzepte/kalkulation-ausbau.md)): Artikel mit Index, Versionen, Staffeln, Freigabe, strukturiertes Material.
      **Stand 22.12.:** Kopf mit Artikel (auch Vorartikel), Index, Kunde, Status und Staffelmengen; Freigabe mit eigenem Recht macht die Version unveränderlich, danach neue Version mit
      Grund, Verwerfen, Vergleich. Zuschnitt aus Artikel oder Werkstoff mit Gewicht, Teilen je Zuschnitt, Ausgangsdicke und Endstärke, Kaufteile; te je Teil, Zuschnitt oder Aufspannung.
      KA13 Richtpreis je Werkstoff mit Stand und Verlauf. Wiederholteil mit Preisen damals und heute. Löschschutz für kalkulierte Artikel, offene Kalkulationen je Index am Artikel.
      Zeichnung in der Kalkulation, Arbeitsgänge verschiebbar (Strg+↑/↓), Oberfläche aus Maßen, Zähler auf der Kachel, Aufgabe an den Vertrieb. Vertrag `IKalkulationAuskunft`.
      Eingaben für eine Gleitleiste mit drei Staffelmengen: 13 Felder, 3 Knöpfe (vorher 12–24, ohne gespeicherte Staffel und Gewicht); Wiederholteil 1 Feld, 1 Knopf.
      Offen: Fertigungslos je Staffelzeile, „gültig bis“ an der Version, Rohteil aus dem Detail auch bei Sägen und Pressen, Preis eines Kaufteils über seine Artikeleinheiten
      (z. B. je Karton).
   9. ~~**`dms`-Minimum**~~ (umgesetzt 22.12., [Konzept](konzepte/dokumente.md)): Dateien am Artikelindex und an der Kalkulation ablegen, ansehen, versionieren.
      Dokumente der Kalkulation nur mit `kalkulation.details.sehen` (Einkaufspreise).
      Offen: Volltextsuche, Vorschaubilder, Ansicht von TIFF, STEP und DXF; Hinweis „keine Zeichnung am Index“ in der Freigabeprüfung
      (`IDokumente` ist dafür da); Zeugnisdatei am Zeugnis; Verlauf eines Dokuments in der Oberfläche;
      Entferntes endgültig löschen (Aufbewahrungsfristen).
   9a. ~~**`vorgang`-Kern und Grundlage der Automatik**~~ (Nutzer 22.12.2026, umgesetzt 22.12.): Aufgabenliste je Person und Rolle,
       Fristenwächter; dazu Automatik-Katalog im Manifest mit Schalter je Mandant, Herkunft „vom System“ am Änderungsprotokoll,
       Vorschlagsspeicher mit Annahme/Ablehnung. Selbsttätig läuft nur Internes (F16).
       **Stand:** SBWP, Zähler in der Kopfleiste, die drei dringendsten auf der Startseite, SM36 mit Schalter, Frist und Eskalationskette; Automatiken
       `material.freigabe.melden` und `ressourcen.pruefung.erinnern`.
       **Ausbau** (gebaut, [Welle 21](welle21-vorgang.md)): Rückfragen am Objekt mit Entscheidung und Antwort an den Absender, Frage aus der Werkstatt, Aufgabe von Hand, Vertretung.
       Offen: RF-Nummer im Befehlsfeld; Name des Fragenden an Geräten mit gemeinsamer Anmeldung; E-Mail und Abos (Empfehlung: erst mit `integration`); Aufbewahrung abgeschlossener Aufgaben und
       Rückfragen; der Vorschlagsspeicher hat noch keinen Nutzer (A5 zeigt Vorschläge nur bis zum Übernehmen und braucht ihn nicht).
   10. ~~**A2 Anfragemappe**~~ und ~~**A5 Zeichnungen auslesen**~~ (umgesetzt 23.12., Konzept [Anfragebearbeitung](konzepte/anfragebearbeitung.md), Auslesen in [Dokumente](konzepte/dokumente.md)):
       KA21 bis KA23 mit Fristen, Staffeln, Teileliste aus Zwischenablage oder CSV, Positionen mit Status, Bearbeiter und Rückfrage, Kalkulieren in Folge, Staffelübersicht mit Export.
       **A5:** Zeichnungen und STEP auf die Anfrage ziehen, auch vor dem Anlegen; Angaben aus dem Schriftfeld stehen neben dem Blatt mit Rahmen, F7 und F4 führen durch das Unklare, danach hängen die
       Dateien am Artikelindex. Dieselbe Hilfe in MM05. Text im PDF und klassische Texterkennung auf dem eigenen Rechner, ohne KI-Dienst; je Mandant abschaltbar.
       **Stand 23.12.:** 6 Zeichnungen als PDF: 14 Tasten und ein Ziehen für die ganze Anfrage; als Scan 168 Tasten und 8 Klicks (vorher 34 bis 57 Tasten je Teil).
       Offen: echte Zeichnungen messen (30 bis 50, siehe ENTWICKLUNG „Zeichnungen auslesen“), bevor sich jemand auf die Vorbelegung verlässt; STEP mit Maßen, Volumen und Gewicht (Geometriekern
       über 50 MB, eigene Entscheidung); TIFF, DXF, PNG mit Transparenz, Blätter über A3 in voller Auflösung; Auswertung der Abschlussgründe; E-Mail-Postfach erst mit `integration`.
   11. ~~**KA12 Preise für Fremdleistungen**~~ (aus Kalkulation Paket 4 vorgezogen) und ~~**A3 Schnellkalkulation**~~ (umgesetzt 23.12., Konzept [Anfragebearbeitung](konzepte/anfragebearbeitung.md)).
       **Stand 23.12.:** KA12 mit Arten, Suchbegriffen und Preisen je Lieferant (je Stück, kg, m² oder pauschal, Staffel, Mindestpreis, Transport, Gültigkeit); der Fremdarbeitsgang nimmt den günstigsten
       gültigen und begründet ihn, die Oberfläche der Zeichnung schlägt die Art vor. Positionsliste, Kalkulation und Zeichnung nebeneinander, KA14 Arbeitsgangfolgen (F7), Ähnlichteile mit Gründen,
       geschätzt/gerechnet, Sammeländerung mit Vorschau, Zuweisen mit der Tastatur. Sechs Teile vom Dateieingang bis zu 18 Preisen: 125 Tasten und 8 Klicks (siehe „Aus der Nutzung“).
       Demopreise und Folgen sind erfunden. Offen: Säge in den Demodaten, Folgen beginnen deshalb ohne Zuschnitt.
   11a. ~~**`partner` Pakete 1 und 2**~~ (vorgezogen, umgesetzt 22.12., [Konzept](konzepte/partner.md)): BP01, BP02, BP03, OBB8.
       **Stand 22.12.:** ein Satz je Firma mit Rollen, Nummer ab 100000, Interessent aus einem Namen, „fehlt noch“, Wechsel zum Kunden; Adressen, Ansprechpartner (anonymisierbar),
       Steuerangaben mit Prüfziffer, Sperren mit Wirkung, Dublettenhinweis, Dokumente. Kundenvorgaben mit Geltung und Herkunft; „kein Rezyklat“ wirkt sofort in der Prüfung an Charge und
       Artikel. Drei Automatiken in SM36. Artikel, Vorartikel, Kalkulation und Betriebsmittel schlagen den Kundennamen aus dem Stamm vor, gespeichert wird weiter Text.
       Interessent nach einem Telefonat: 3 Felder, 1 Klick. Mit 5.000 Partnern Liste, Suche und Dublettenhinweis unter 50 ms (Median).
       Offen: Paket 4 (Kundenblatt), 5 (Komfort); „chargenpflichtig“ für alle Artikel eines Kunden; Treffer über Ansprechpartner oder E-Mail nennt die Liste nicht als Grund; die freie Probe `/api/material/rezyklat/pruefung` gibt es weiter,
       Belege müssen den Vertrag des Partners nutzen. Anonymisieren erreicht keine Sicherungen, abgelegten Dokumente und Protokolle anderer Module; Fristen und Rechtsgrundlage vor echten
       Daten fachkundig prüfen.
   11b. ~~**`partner` Paket 3 Überführung**~~ (umgesetzt 23.12., [Konzept](konzepte/partner.md) Abschnitt 5): BP09 und BP08.
       **Stand 23.12.:** BP09 sammelt Kunden aus Artikeln, Betriebsmitteln, Kalkulationen und Anfragen und Lieferanten aus Fremdarbeitsgängen und KA12, schlägt Partner mit Grund vor, zeigt eine Vorschau
       und nimmt Läufe zurück. Zwei Artikel für ein Teil klärt ein Mensch. Neue Erfassungen tragen die Partnernummer, auch die Teile einer Anfrage; Sperre und „kein Rezyklat“ stehen am Beleg.
       BP08 liest Partner aus CSV mit Vorschau, Dublettenprüfung und gemerkter Spaltenzuordnung. Verwendete Kunden und Lieferanten lassen sich nicht löschen.
       Offen: Eigentümer an Chargen (Feld fehlt im Modell). Die Lieferantennummer steht seit Kalkulation Paket 4 am Arbeitsgang.
   12. ~~**Kalkulation Paket 4**~~, ~~**`preise` Paket 1**~~ und ~~**Belegdienst**~~ (umgesetzt 23.12., Konzepte [Kalkulation Ausbau](konzepte/kalkulation-ausbau.md), [Preise](konzepte/preise.md), [Angebot](konzepte/angebot.md) Paket D):
       **Stand Kalkulation Paket 4:** Baugruppen aus eigenen Kalkulationen mit übernommenem Stand, bis 8 Ebenen und 200 Teile; neuer Stand auf Knopfdruck; „Verwendet in Baugruppen“; Teile mit freigeben (Vorschau,
       ganz oder gar nicht); Kaufteil mit einem Knopf; Kostenbaustein Pulverbeschichtung. Gehäuse aus fünf Teilen: 62 Felder, 22 Klicks, 21 Tasten.
       Offen: **Teile direkt in der Baugruppe anlegen** (Bezeichnung, Material, ein Arbeitsgang; spart die meisten Wege, heute ist jedes Teil vorher eine gesicherte Kalkulation); Fertiggewicht steht unter
       „Weitere Angaben“ und kostet je Teil einen Klick; ein Halt mehr im Tab-Weg der KA01; kein gemeinsames Los für dasselbe Teil an mehreren Stellen im Baum; weitere Kostenbausteine.
       **Stand `preise` Paket 1:** VK11, VK12, VK13, VK33 mit Versionen, Staffeln, Freigabe, Rückzug und Rechenweg; Mindestauftragswert am Kunden mit Standard in OBB8. Blätter einer ersetzten Kundennummer gelten für
       den Nachfolger; Werkstoffe in Preisgruppen lassen sich nicht löschen.
       Offen: Der Hinweis auf eine andere Liste desselben Kunden im selben Zeitraum sieht Blätter der ersetzten Nummer nicht; eine Sorte ist nicht geschützt, wenn nur eine Preisgruppe sie nennt; Werkstoffe in
       Materialpositionen und Richtpreisen der Kalkulation ebenso schützen (`IWerkstoffverwendung`).
       **Stand Belegdienst:** Modul `druck`, OVT1 mit Briefkopf, Logo, Textbausteinen und Muster-Beleg; ausgegebene Belege unveränderlich im `dms`. Offen: unter Linux nur gebaut und in der CI getestet, nicht
       bedient; kein PDF/A und keine Auszeichnung für Vorleseprogramme; Bilddaten eines JPEG prüft erst der Betrachter.
   13. ~~**Welle 6**~~ (umgesetzt 23.12., Konzepte [Angebot](konzepte/angebot.md), [Preise](konzepte/preise.md), [Artikelanlage](konzepte/artikelanlage.md)):
       **Stand Firmendaten:** OX02 je Mandant mit Pflichtangaben nach Rechtsform und Belegart, mehreren Bankverbindungen (eigenes Recht, alt und neu in der Rückfrage) und Seitenfuß aus den Feldern, deutsch und
       englisch. Ohne Pflichtangaben kein endgültiger Beleg; Demobelege tragen DEMOBELEG auf jeder Seite.
       Offen: Prüfliste der Pflichtangaben (§ 35a GmbHG, § 80 AktG, §§ 37a, 125, 177a HGB, § 14 UStG, § 31 UStDV) und die englischen Fachwörter für Platten **fachkundig prüfen**; Prüfziffer der USt-IdNr. gibt es
       zweimal (`partner`, `druck`), gehört in den Kern; Textbausteine lassen sich nur für Angebote anlegen, der Server kann alle Belegarten.
       PDF/A-3 mit eingebetteter Rechnung geht mit PdfPig und eigenem Nachtrag am Dateiende (Probe); offen sind die Prüfung mit einem PDF/A-Prüfprogramm und die XMP-Erweiterung für ZUGFeRD.
       **Stand `preise` Paket 2:** Zuschnitt nach Maß (VK33) mit Abtrag, Zuschlägen und Auffüllen auf den Mindestauftragswert, Matrix in VK11 bis VK13, Regeln in OVK1, Mindestpreis je Zeile, interner Hinweis „größere
       Menge kostet weniger“. Fünf Zuschnitte nacheinander: 17 Felder, 4 Klicks (gezählt vor dem Feld „Oberfläche“).
       **Stand Verträge V und `angebot` Paket 1:** Angebot aus der Anfrage bis zum PDF (VA21 bis VA23) mit Staffel, Nachlass, Einmalkosten, Versionen und Ablage im `dms`; Angaben zum Artikel an jeder Position.
       Offen: „E-Mail vorbereiten“ (Paket 4). Freigabe, Nachfassen, Annahme, Absage und OVA2 kamen mit Welle 8. Beim Kalkulieren aus der Anfrage entsteht keine Partnerzuordnung zur Kalkulation, die Nummer kommt ersatzweise aus der Anfrage.
       **Stand Artikeldubletten:** MM01, MM02 und MM05 halten bei einem sicheren Treffer an (vorhandenen verwenden oder Grund angeben), Vorartikel, Teileliste und Zeichnungen warnen je Zeile, MM07 prüft den Bestand.
       Vorschau rund 17 ms bei 50.000 Artikeln. Trefferquote auf einer Liste, die die Regel nicht kannte: 39 von 45, kein sicherer Fehlalarm (alles erfundene Beispiele).
       Offen: an echten Stammdaten und mit vielen Benutzern zugleich ungeprüft; Tippfehler, Abkürzungen und andere Wörter für dasselbe Teil findet die Regel nicht.
   **Nächste Wellen** (Paketschnitt in [Angebot](konzepte/angebot.md) 13, [Preise](konzepte/preise.md) 12 und [Belegangaben](konzepte/belegangaben.md) 8):
   14. ~~**Welle 7**~~ (umgesetzt 23.12., Release v2026.12.24): Belegangaben B1, `angebot` 2 (Zuschnitt, Lagerartikel, Toleranzen), `preise` 3 (Vereinbarung und Pflege), Nachkalkulation, Leitungsübersicht, Nummern im
       Befehlsfeld, Hilfe, Lagerplatten als Testdaten, Begriff „Regenerat“, zuverlässige Tests. Offenes steht unter „Aus der Nutzung“.
   15. ~~**Welle 8**~~ (umgesetzt 24.12., Release v2026.12.25): `angebot` 3 (Freigabe, Nachfassen, Annahme, Absage), `preise` 4 (Materialpreise VK16), Verschnittplan V1 und V2 (KA31, OMB2, Übernahme), Pressen P1
       (Presse, Pressform, Presszeiten OP4P), Toleranz ganzer Platten, Suche nach Maß, Preisliste als PDF. Offenes steht unter „Aus der Nutzung“.
   16. ~~**Welle 9**~~ (umgesetzt 24.12., Release v2026.12.26): KA31 mit Besäumrand, Klemmrand und Lagerplatten aus der Pressplatte; vollständige Druckansichten; Korrekturen aus den Testrunden von Vertrieb und AV.
       Offenes steht unter „Aus der Nutzung“.
   17. ~~**Welle 10**~~ (umgesetzt 24.12., Release v2026.12.28, nur Korrekturen): Verschnittplan an der Säge, Funde der Testrunde im Vertrieb. Offenes steht unter „Aus der Nutzung“.
   18. ~~**Welle 11**~~ (umgesetzt 24.12., Release v2026.12.30, nur Korrekturen): Kostensicht, Sitzungen, Maße gegen Rohteil und Material, Suche, Preislisten aus CSV. Offenes steht unter „Aus der Nutzung“.
   19. ~~**Welle 12**~~ (umgesetzt 28.12., Release v2026.12.31): Angebot kopieren, offene Positionen in ein neues Angebot, freie Kalkulation direkt ins Angebot. Offenes steht unter „Aus der Nutzung“.
       Danach `angebot` 4 (Komfort) mit `partner` Paket 4 (Kundenblatt); Freigabe vereinbarter Preise (VK19, [Preise](konzepte/preise.md) 12a); Teile direkt in der Baugruppe anlegen, wenn `kalkulation` ohnehin offen ist, sonst
       früher als eigenes kleines Paket.
   20. ~~**Welle 13**~~ (umgesetzt 28.12., Release v2026.12.32): neues Modul `auftrag`, Paket 1: Kundenauftrag aus Angebot, Preisliste oder am Telefon, Terminzusage, Auftragsbestätigung als PDF. Offenes steht unter „Aus der
       Nutzung“.
   21. ~~**Welle 14**~~ (umgesetzt 28.12., Release v2026.12.33): `auftrag` Paket 2 (Abgleich und Klärung, [Auftrag](konzepte/auftrag.md) Abschnitt 17), mehrere Bestellungen je Angebot, Suche und Termine in `VA05`, Funde der
       Testrunde. Offenes steht unter „Aus der Nutzung“.
   22. ~~**Welle 15**~~ (umgesetzt 28.12., Release v2026.12.34): `auftrag` Paket 3 (Änderung nach der Bestätigung, Storno, Teillieferung, Halt, Prüfliste, [Auftrag](konzepte/auftrag.md) Abschnitt 17), Funde der Testrunde mit
       einer gemeinsamen Freigaberegel, Tippen in der Sammelerfassung. Offenes steht unter „Aus der Nutzung“.
   23. **Nächster Schritt**, Reihenfolge am 29.12. aus den freigegebenen Konzepten zusammengeführt:
       1. ~~`auftrag` Paket 4~~ (gebaut: `VA06`, Aufgaben zu überschrittenen Terminen, Aufträge am Kunden, Wiederholteil, Freigabe vereinbarter Preise, Rolle Vertriebsleitung; offen: Auftragsbestand, Auftragseingang und
          Terminverschiebungen für die Leitung, Preisvereinbarung aus dem Auftrag, [Auftrag](konzepte/auftrag.md) Abschnitt 17) und
          ~~Anfragemodul Schritte 1 bis 6~~ (gebaut mit Welle 16; offen: Schritte 7 und 8, [Anfragebearbeitung](konzepte/anfragebearbeitung.md) 11.9).
       2. **Fertigungsauftrag** Paket 1 ([Fertigung](konzepte/fertigung.md)), von Anfang an mit den Vorkehrungen aus [Qualität](konzepte/qualitaet.md) 7.1 und [Werkzeuge](konzepte/werkzeuge.md) 6.3.
       3. ~~`pruefmittel` Stufe 1~~ (gebaut, [Welle 17](welle17-pruefmittel.md)) und ~~Stufen 2 und 3~~ (gebaut, [Welle 19](welle19-pruefmittel2.md), [Welle 20](welle20-pruefmittel3.md); offen: Stufen 4 und 5, [Prüfmittel](konzepte/pruefmittel.md)) und ~~`werkzeuge` Stufe 1~~ (gebaut, [Welle 18](welle18-werkzeuge.md); offen: Stufen 3 bis 5, [Werkzeuge](konzepte/werkzeuge.md)).
       4. ~~`fertigung` Paket 2~~ (gebaut, [Welle 18](welle18-fertigung2.md)), dann ~~`werkzeuge` Stufe 2~~ (gebaut, [Welle 19](welle19-werkzeuge2.md)), dann ~~`pruefmittel` Stufe 3~~ (gebaut, [Welle 20](welle20-pruefmittel3.md)).
       5. ~~`auftrag` Paket 5 (Rahmen und Abruf)~~ (gebaut, [Welle 20](welle20-rahmen.md)), weitere Detailkalkulationen.
       6. ~~Ausbau `vorgang`~~ (gebaut, [Welle 21](welle21-vorgang.md)), dann ~~`qualitaet` Stufe 1 (Befund und Reklamation)~~ (gebaut, [Welle 22](welle22-qualitaet1.md)), vor `lager`.
       7. Weiteres: `lager` → `einkauf` → `qualitaet` Stufe 3 → übrige `fertigung` (Pakete 3 bis 5, damit `werkzeuge` Stufe 3 und `pruefmittel` Stufe 4) → `qualitaet` Stufe 2 → `plantafel` CNC → `versand` → `faktura`;
          die übrigen Stufen nach Bedarf. **A4** Anbindungen der Anfrage jeweils mit dem Modul.
   Nach jedem Paket eine Testrunde in wechselnder Rolle (Kalkulator, AV, Vertrieb, Meister, Lager/Einkauf,
   Administrator). Ausbau/Komfort laut docs/ARCHITEKTUR.md.

3. **Rechenkern berichtigen:** intern ungerundet rechnen, erst im Ergebnis runden; Preiseinheit
   (je 1/100/1000 Stk) für Kleinteile; getrennte Sätze Maschine/Lohn und Rüsten/Laufen;
   Einmalkosten (Programmierung, Vorrichtung, Werkzeug) wahlweise separat ausweisen statt
   umlegen; Mindestpreis/Mindermenge bei Fremdleistung; Fremdleistung nach Gewicht (Verzinken extern, €/kg
   mit Mindestpreis); Kalkulationsbaustein Pulverbeschichtung (m², Schichtdicke, Pulverpreis,
   Auftragswirkungsgrad, Farbwechsel). Referenzwerte neu festlegen. Umsetzung nach
   [Konzept Kalkulation – Ausbau](konzepte/kalkulation-ausbau.md); dessen sechs Fragen sind am 21.12.2026 nach
   Empfehlung entschieden (Schema-Baukasten, Einmalkosten je Position, Baugruppenbaum, Freigabe mit eigenem Recht,
   Artikel erst zum Auftrag, Vertrieb mit Feldrecht Preisgrenze).
   **Stand 21.12.:** Paket 1 „Rechenkern“ erledigt – Regelwerk 2 rechnet je Los/Staffelmenge ungerundet und rundet
   nur das Ergebnis (Preis je Preiseinheit 1/10/100/1.000, Positionswert aus dem gerundeten Preis); getrennte Sätze
   Maschine/Lohn/Rüstlohn mit Bedienanteil, Energie nur mit Schalter „Energie getrennt“ am Arbeitsplatz
   (Vertrag `ArbeitsplatzInfo` erweitert), Rüsten/Laufen je Arbeitsgang; Fremdarbeitsgang je Stk/kg/m²/pauschal mit
   Mindestpreis und Transport; Einmalkosten je Position separat/umlegen/amortisieren (Vorgaben in einer Tabelle,
   `GET /api/kalkulation/vorgaben`); Verbrauchsmaterial, Mehrmenge (Ausschuss, Einstellteile), Fertiggewicht und
   Oberfläche. Altbestand migriert (M1–M4) mit Schnappschuss Regelwerk 1 („Stand von damals“, „Neu rechnen“).
   Referenzen: Distanzbuchse 217,27 € je 100 Stk, Konsole 25,03 € (n = 50) und 202,35 € (n = 1, Regelwerk 1:
   202,36 €). Offen: Pulverbeschichtung als Baustein (Paket 4), Lieferant als Partner (mit `partner`).
4. **Kalkulationsschema als Daten je Mandant** (Zeilen, Basen, Sätze konfigurierbar) und
   Ergebnis-Schnappschuss beim Sichern. Konzept Paket 2; entschieden: Baukasten aus festen Zeilenarten.
   **Stand 22.12.:** Paket 2 umgesetzt. Zeilenarten Kostenart, Zuschlag vom/im Hundert, Summe,
   Festbetrag (je Stück/Los/Staffelmenge), Einmalkosten separat; Kostenarten Rüsten/Laufen auch geteilt in Maschine,
   Lohn, Energie (FGK auf Lohn). Schema je Mandant mit Kennung, Version, Status Entwurf/Aktiv/Abgelöst, gültig ab,
   Vorgabe; KS01 anlegen, KS02 ändern, KS03 anzeigen (Rechte `kalkulation.schema.sehen`/`.aendern`, Sätze unter
   `kalkulation.details.sehen`, Protokoll je Version). Prüfung mit Meldung am Feld (Zyklus/Vorwärtsbezug,
   unbekannte Basis, jede Kostenart genau einmal, Rollen HK/VK genau einmal, jede Zeile genau einmal im Preis),
   Probe live mit dem Beispielteil. STANDARD 1 rechnet bitgleich wie Paket 1 (FsCheck); Referenzen unverändert.
   Kalkulation speichert Schema und nur übersteuerte Sätze; Sichern friert Schemaversion und Ergebnis im
   Schnappschuss ein. Migration M5: Zuschläge → Übersteuerungen an STANDARD 1 (auch zurück); Demo 900 zusätzlich
   FGK-PROVISION 1 (FGK 60 % auf Lohn, Vertreterprovision 5 % i. H.; Konsole 29,62 €).
   Offen: Zeilenart „Unterteile“ (Paket 4), Ausweis von Zeilen im Angebot (Feld da, Auswertung mit Angebot),
   Schema je Kunde/Warengruppe automatisch vorschlagen (mit `partner`).
5. **Datenmodell Kalkulationskopf:** Kunde, Anfrage, Zeichnungsnummer/Index, Status und
   Versionen, Staffelmengen am Kopf, Baugruppenbaum (mehrstufig), Fremdleistung als Arbeitsgang (mit Paket 1
   erledigt). Konzept Pakete 3–4; entschieden: ein Baum je Kalkulation, Freigabe mit eigenem Recht ohne zweite
   Person, Zeichnungsnummer/Index ab der ersten Sicherung, Artikel ab der Anfrage als Vorartikel, Vertrieb mit Feldrecht
   `kalkulation.preisgrenze.sehen`.
6. **Detailkalkulation Fräsen** (Nutzerwunsch: noch Phase 1). Jetzt 5b nach
   [Konzept](konzepte/detailkalkulation-technologien.md): 5a und 5b umgesetzt.
7. **Bedienung wie ein Werkzeug:** Raster mit Tastatur (Pfeile, Enter, Einfg/Entf), Undo,
   Rückfrage bei ungesicherten Änderungen, fixierter Kopf mit Ergebnis, Druckansicht/PDF.
8. **Material strukturiert:** Werkstoffstamm (Dichte, Preis/kg, Werkstoffgruppe), Halbzeuge
   (Stange, Blech, Rohr), Rohteilberechnung mit Zugabe/Verschnitt; Blech: Tafel, Verschnitt.
9. **Generische Liste** (Sortierung, Filter, Spaltenauswahl, Layouts speichern, Export CSV/XLSX)
   und **Ähnlichkeitssuche** für Kalkulationen.
10. **Kunden und Angebot:** Kunde, Ansprechpartner, Angebot mit Positionen aus Kalkulationen und
    Staffel, Angebots-PDF, Nachfasstermin; Import (Kunden, Arbeitsplätze, Material per CSV/XLSX).
11. **Designsystem-Nachträge:** fehlende Tokens, Brand Book „Einheit in Zellen“ klären,
    „Klassische Ansicht“ und Kacheln „Noch nicht installiert“ streichen.
12. **Technologiedaten Laser/Kanten als Kurzbausteine**, DXF-Schnittlänge für Laserteile.
13. **Auftrag und Arbeitsplan**, **Terminierung und Plantafel** (Nutzer 21.12.: bleibt Phase 2),
    Lieferschein, **Serverinstallation und Update**: TW-ERP als Windows-Dienst (Host + PostgreSQL)
    auf einem Server im Firmennetz, Zugriff aller Arbeitsplätze per Browser; HTTPS im LAN
    (eigenes Zertifikat), Einzelplatz = dieselbe Installation auf einem PC; Werker-Tablets im
    Kiosk-Modus (Kiosk-Browser, Geräteverwaltung bzw. Kiosk-Funktion des
    Betriebssystems) mit Anmeldung per PIN/Ausweis; Update per Installer/Migration-Bundle.
    Stand 31.12.2026: Linux-Server mit HTTPS, nächtlicher Sicherung, Umzug aus der Windows-Installation und Update (Befehl und SPAM) umgesetzt, Anleitung in
    [BETRIEB.md](BETRIEB.md#auf-einem-linux-server). Offen: Sicherung selbst auf ein zweites Ziel kopieren, Prod-Kopie nach Dev (`--prod-kopie`), Signatur der
    Releases, nächtliche Sicherung unter Windows, Kiosk-Tablets. Erledigt 31.12.: Ausgefallene nächtliche Sicherung meldet die Oberfläche
    (SPAM und Streifen für Systemverwalter). Erledigt 1.1.2027: öffentliches Zertifikat für die eigene Domain (mit dem offiziellen lego; das der Distribution kennt viele DNS-Anbieter nicht). Aus der Abnahme 31.12.: `ruecksichern` braucht eine lesbare bisherige Datenbank, bei beschädigter hilft nur eine neu eingerichtete
    Maschine; Abgleich meldet das leere Datum 0001-01-01 als Abweichung, wenn der Server in einer Zeitzone westlich von UTC steht.
    Update (auch Windows, seit jeher): sichert vor dem Anhalten; nach einem Rückfall fehlt, was in diesen Sekunden erfasst wurde.
14. **Faktura als eigenes Paket** (Nutzer 21.12.: aus dem MVP herausgelöst): Rechnung,
    XRechnung/ZUGFeRD, Export an die Finanzbuchhaltung – dann vollständig. Bis dahin Übergabe an vorhandene Faktura
    (Export der Auftrags-/Lieferdaten).

Rahmen: TW-ERP ist ein ERP für Lohnfertigung (Metall und Kunststoff); fachliche Hintergründe im internen Repo.

## Vom Nutzer gewünscht

- **Detailkalkulation von Arbeitsgängen** (wie in marktüblicher Kalkulationssoftware): Im Arbeitsgang eine Detailkalkulation
  öffnen und Bearbeitungselemente (Drehen: Absätze, Einstiche, Gewinde …; Fräsen: Taschen,
  Nuten, Bohrungen …; weitere Technologien) nachvollziehbar durchrechnen; Ergebnis tr/te fließt in
  den Arbeitsgang. Plan im Projektplan, Abschnitt „Detailkalkulation von Arbeitsgängen“.
  Einplanen nach Punkt 3 (Etappe 1: Rahmen, Drehen, Bohren/Gewinde, Planzeitbausteine).
  Nutzer 21.12.2026: Dreh- und Frästeile gleich wichtig → **Fräsen direkt nach Etappe 1, noch in
  Phase 1** (Planfräsen, Kontur, Tasche, Nut, Bohren/Gewinde auf Fräsmaschine, Senken, Reiben).
  Keine eigenen Schnittwerttabellen vorhanden → allgemeine Richtwerte als Startbestand,
  deutlich als „Richtwert, firmenspezifisch anpassen“ gekennzeichnet; Lernen aus Ist-Zeiten
  gewinnt dadurch an Gewicht.

## Aus der Nutzung

Arbeitstag aller Rollen vom 01.01.2027, noch offen:

- [ ] **Kalibrierfristen gehen an die Arbeitsvorbereitung,** auch wenn es einen Prüfmittelbeauftragten gibt. Empfehlung: an ihn, sobald die Rolle besetzt ist.
- [ ] **„Fertig“ mit großer Fehlmenge (`CO11`):** 40 von 120 gehen ohne Nachfrage durch, zurücknehmen können es nur Meister und Arbeitsvorbereitung. Bewusst so; Empfehlung: ab der Hälfte nachfragen.
- [ ] **Prüfmittel (`PM05`):** Ein ausgegebenes steht als „Frei“ da, wer es hat, nennt nur `PM21`. Empfehlung: Namen in die Zeile.
- [ ] **Angenommenes Angebot:** Es bietet nur „Auftrag anlegen“. Empfehlung: „Rahmen anlegen“ daneben.
- [ ] **Offene Seiten:** Eine neue Antwort auf eine Rückfrage erscheint erst nach dem Neuladen. Empfehlung: beim Zurückkehren in das Fenster nachladen.
- [ ] **Nach „Übernehmen“ aus „Zuletzt“ (`VA01`, `VA41`)** steht der Cursor nirgends. Empfehlung: in die Menge der neuen Position.
- [ ] **Anmeldename statt Name** in „Freigegeben von …“ an Auftrag, Angebot und Preis. Empfehlung: Anzeigenamen wie bei den Rückfragen.
- [ ] **Rollen (`PFCG`):** Eine mitgelieferte Rolle zeigt alle Rechte statt nur der vergebenen. Empfehlung: Schalter „nur vergebene“.
- [ ] **Arbeitsvorrat (`CO11`)** sagt „Läuft seit“, die Karte „Rüsten seit“. Empfehlung: im Vorrat auch „Rüsten“.

Abnahme der Entwicklung unter macOS vom 31.12.2026, noch offen:

- [ ] **`MM05`, abgelehnte Dateien zu spät gemeldet:** Legt man Dateien ab, bevor die erlaubten Endungen geladen sind, meldet die Seite eine abgelehnte Endung erst beim Anlegen. Empfehlung: nach dem Laden
  noch einmal prüfen. `e2e/dokumente.spec.ts` wartet so lange und verdeckt es.
- [ ] **Teiletabelle, Tastenkürzel am Mac:** Sie gehen dort nur mit Strg, üblich ist Cmd. Empfehlung: beide annehmen.
- [ ] **Stummer Betriebsdienst:** Meldet er sich nicht mehr, steht das nur in `SPAM`, nicht im Hinweisstreifen der Systemverwalter. Empfehlung: Streifen wie bei der ausgefallenen Sicherung.
- [ ] **Bildvorlage für die Sicherungswarnung in `SPAM` fehlt,** der Bildvergleich sieht sie also nicht.
- [ ] **Zurück mit ungesicherten Eingaben:** Wechselt die Adresse zweimal, bevor die Oberfläche steht, bleibt der Eintrag dazwischen ohne Nummer. „Zurück“ fragt dann, die Adresszeile zeigt aber die
  falsche Seite. Nur beim Start möglich und sehr selten.
- [ ] **Leseprozess unter macOS:** Für die Texterkennung gilt keine Speichergrenze (eigenes Programm, der Wächter läuft dort nicht mit). Nur auf Entwicklungsrechnern.
- [ ] **`Einsatzpreise.JeGanzesStueck`** rechnet mit gerundeter Preismenge weiter; das kann die sechste Nachkommastelle ändern, keinen Cent. Empfehlung: wie `Preis.Je` in einem Bruch.

Testrunde Fertigungsauftrag und Prüfmittel vom 29.12.2026, noch offen:

- [ ] **Vertrieb sieht Papieraufträge nicht:** Steht eine Position auf „Kein Fertigungsauftrag nötig“, sagt der Kundenauftrag nichts darüber. Ändert der Kunde, weiß der Vertrieb nicht, dass in der
  Werkstatt schon mit Papier gearbeitet wird. Empfehlung: Zeile „läuft ohne Fertigungsauftrag“ unter „Stand der Fertigung“.
- [ ] **Aus dem Lager geliefert, während der Fertigungsauftrag schon freigegeben ist:** Das Programm rechnet die Lieferung ihm zu und meldet keine Abweichung, auch wenn dort noch nichts gut gemeldet ist.
  Empfehlung: bei „Lieferung melden“ fragen, ob die Ware aus dem Lager kommt, sobald mehr hinausgeht, als gut gemeldet ist.
- [ ] **Fertigungsmenge, Absturz zwischen Sichern und Nachziehen:** Der Rest zieht dann erst beim nächsten Ereignis am Auftrag nach; bis dahin steht „Menge weicht ab“ da.
- [ ] **CO01 am Handy (400 px):** Die feststehende Taste verdeckt Menge und Termin, bis man die Tabelle schiebt.
- [ ] **Rahmen, Kopfleiste am Handy (400 px):** UI5 beschriftet den Inhaltsbereich, gibt ihm bei nur einem sichtbaren Inhalt aber keine Rolle (axe `aria-prohibited-attr`, auf jeder Seite); außerdem
  überdeckt „TW-ERP“ das Symbol für die Aufgaben. Empfehlung: am Handy nur einen Inhalt übergeben und den Schriftzug weglassen; dann entfällt die Ausnahme in `e2e/fertigung.spec.ts`.
- [ ] **Musterauftrag mit Bezug auf einen Kundenauftrag** (nur über die Schnittstelle möglich) zählt als Deckung der Position.
- [ ] **Lieferung melden** schlägt die ganze offene Menge vor, auch wenn erst ein Teil gut gemeldet ist. Empfehlung: auf die Gutmenge hinweisen, nicht sperren.
- [ ] **Zuschnitte** bekommen keinen Arbeitsplatz und stehen so in keinem Arbeitsvorrat, bis ihn die Arbeitsvorbereitung einträgt. Empfehlung: Vorgabe je Mandant in `OCO1`.
- [ ] **Getipptes geht verloren, wenn die Seite gleichzeitig den Fokus setzt:** `setX((x) => ({ ...x, feld: e.target.value }))` liest das Feld zu spät. In Fertigung und Prüfmittel behoben,
  auf 35 älteren Seiten und Bausteinen steht das Muster noch 71-mal. Bekannt ist dort kein Fall. Empfehlung: alle umstellen und mit einer eigenen ESLint-Regel verbieten.
- [ ] **`CO05`, Knopf „Ohne Fertigungsauftrag“** ohne Zahl. Empfehlung: Zahl wie an den Schaltern, wenn sie ohne zweite Abfrage zu haben ist.

Offen aus Qualität Stufe 1 ([Welle 22](welle22-qualitaet1.md), „Offene Punkte mit Empfehlung“):

- [ ] **Foto gleich beim Melden in `QM01`:** Der Werker kann keines anhängen. Empfehlung: mit dem Werker-Terminal.
- [ ] **Auflage einer Sonderfreigabe auf dem Lieferschein.** Empfehlung: mit `versand`.
- [ ] **Anschrift des Lieferanten im 8D-Bericht:** Es steht nur der Name da. Empfehlung: mit `einkauf` im Vertrag `partner` ergänzen.
- [ ] **Befunde am Fertigungsauftrag (`CO02`) zeigen.** Empfehlung: Karte mit dem nächsten Paket der Fertigung; bis dahin `QM05` nach der Auftragsnummer durchsuchen.

Offen aus der Abnahme „Prüfmittel im Haus kalibrieren“ ([Welle 19](welle19-pruefmittel2.md)):

- [ ] **Istmaß des Normals:** Gerechnet wird gegen das Nennmaß. Ein Sollwert von 25,0003 lässt sich bei Messbereich 0–25 nicht eintragen. Empfehlung: Korrektur je Messpunkt als kleines eigenes Paket; zu Ausgabe und Versand (Stufe 3) gehörte sie nicht.
  Bis dahin beim Einstellring das Istmaß als Sollwert des Messpunkts eintragen (geht nur innerhalb des Messbereichs).
- [ ] **Passt das Normal?** Fordert der Plan keinen Typ, nimmt das Protokoll jedes gültige Normal, auch mit fremder Einheit oder eingeschränktem Bereich. Empfehlung: Hinweis, nicht sperren.
- [ ] **Zwei Normale, die sich gegenseitig kalibrieren**, fallen nicht auf. Empfehlung: Hinweis beim Scannen.
- [ ] **Messunsicherheit am Tablet geändert:** Die Abweichung vom Plan steht nirgends. Empfehlung: Hinweis im Protokoll und im Nachweis.
- [ ] **Nachweis (`PM13`)** zeigt Bezeichnung und Seriennummer aus dem heutigen Stamm. Empfehlung: mit dem Plan in den Vorgang kopieren.

Offen aus „Prüfmittel ausgeben und versenden“ ([Welle 20](welle20-pruefmittel3.md)):

- [ ] **Rückläufer ohne Zeugnis im Haus kalibriert:** Die Position bleibt in der Sendung offen. Empfehlung: „Zeugnis entfällt“ mit Grund, sobald es vorkommt.
- [ ] **Zeugnis zuordnen** geht nur nach dem Dateinamen. Empfehlung: Nummern im Text mit der Texterkennung im `dms`.
- [ ] **Ausweis scannen** statt Namen wählen (`PM21`). Empfehlung: mit `terminal`.
- [ ] **Begleitschein ohne Code.** Empfehlung: so lassen, bis ein Labor ihn nutzt.
- [ ] **Scan in `PM31` verwirft ungesicherte Eingaben:** Wer den Rücktermin geändert und noch nicht gesichert hat, verliert ihn mit dem nächsten Rücklaufscan. Empfehlung: offene Eingaben beim Scan stehen lassen.
- [ ] **Fremder Code im Bemerkungsfeld (`PM31`):** Steht der Fokus dort, landet ein unbekannter Code im Text und damit auf dem Begleitschein. Empfehlung: auch fremde Scans erkennen und abweisen.
- [ ] **„Zurück aus PS-…“ verdeckt den früheren Sperrgrund**, z. B. „Heruntergefallen“. Gesperrt ist es richtig; der alte Grund steht im Verlauf. Empfehlung: beide Gründe zeigen.
- [ ] **Kalibrierung nachträglich auf „im Haus“ geändert:** Der Bezug zur Sendung bleibt stehen. Zwei Kalibrierungen zur selben Sendung zeigen beide deren Betrag, die Summe stimmt. Empfehlung: Bezug beim Wechsel des Wegs leeren.
- [ ] **Große Sendungen:** Versand und Storno laden je Prüfmittel einen eigenen Verlauf (höchstens 100). Empfehlung: gesammelt laden, wenn jemand mehr als 30 auf einmal schickt.
- [ ] **Suche und „Auch zurückgegebene“ in `PM21`** sind am Tablet 28 px hoch, alles zum Buchen ist groß genug. Empfehlung: Filterleisten am Tablet für alle Seiten zusammen auf 44 px.
- [ ] **Programm endet beim Start im Windows-Auftrag** (einmal am 01.01.2027 nach 2,7 s, im zweiten Versuch grün). Seitdem zeigt `freigabe.ps1` das Startprotokoll. Empfehlung: beim nächsten Mal dort die Ursache ablesen.

Offen aus Fertigung Paket 2 ([Welle 18](welle18-fertigung2.md), Abweichungen):

- [ ] **Beigestelltes Material:** Der Eigentümer einer Charge fehlt im Stamm; ob sie dem richtigen Kunden gehört, prüft das Programm nicht. Empfehlung: Eigentümer an der Charge, vor `lager`.
- [ ] **`MSC1` neben der Fertigung:** Eine Folgecharge von Hand rechnet Zugeordnetes aus Aufträgen ohne Fertigungslos nicht ab. Empfehlung: mit `lager`.
- [ ] **Fertigungsauftrag teilen:** Sind mitten im Auftrag Teile nach dem alten Index oder aus einer gesperrten Charge, lehnt das Programm das Umstellen ab und nennt die Schritte von Hand (Menge senken oder abbrechen,
  Rest in `CO01` anlegen). Empfehlung: „Auftrag teilen“ in `CO02`, das die gefertigten Teile mit ihrem Los behält und den Rest mit Arbeitsplan, Material und Kundenauftrag als neuen Auftrag anlegt; mit Paket 3.
- [ ] **Rest-Aufkleber mit Demohinweis:** Im Demomandanten schneidet die Fußzeile des Aufklebers 100×50 das Druckdatum ab. Echte Mandanten betrifft es nicht.
- [ ] **Kopfleiste bei 400 px:** Mit einer Zahl an den Aufgaben schiebt sich das Aufgabensymbol über „TW-ERP“ (gesehen am 30.12.2026 in CO02 und OCO1 als
  Arbeitsvorbereitung). Lesbar und bedienbar, aber unsauber; betrifft jede Seite, nicht nur die Fertigung.
- [ ] **Gedruckte Zeichnung:** Fußzeile „Ausdruck vom …, gilt nur mit Index …“ fehlt. Empfehlung: mit dem Druck aus `dms`.

Offen aus Werkzeuge Stufe 2 (Abnahme 31.12.2026; was eine Entscheidung braucht, steht in [Welle 19](welle19-werkzeuge2.md) unter „Offene Punkte“):

- [ ] **Kennzeichen nur aus Ziffern** gelten eingetippt als Auftragsnummer; gescannt klappt es. Empfehlung: beim Anlegen ablehnen.
- [ ] **Fremder Code in WZ25** (Charge, Lagerplatz, Internetadresse) meldet „Halter … gibt es nicht“. Empfehlung: „Dieser Code ist keine Karte und kein Halter“.
- [ ] **Gemeinsames Futter:** Brauchen zwei Zeilen der Rüstliste dieselbe Komponente, zählt „reicht für n“ sie bei beiden. Beim Zusammenbauen stimmt der Bestand.
- [ ] **Zählung ohne Abweichung** (`WZ03`) hinterlässt keine Buchung; eine Rücknahme danach ist deshalb noch möglich.
- [ ] **„Bleibt immer in der Maschine“** wird ohne Eintrag im Verlauf umgeschaltet; wer es war, ist nicht zu sehen.
- [ ] **Verschlissene Schneide zerlegen:** Mit dem Ziel „Zerlegen“ kommt sie als „gebraucht“ zurück. Empfehlung: bei Verschlissenem nachfragen.

- Offen aus den Paketen der Welle 16 (29.12.):
  - **Angebot, Erinnerung vor dem Ablauf:** Gilt ein Angebot bis zu einem freien Tag, kommt die Erinnerung einen Arbeitstag früher als gezählt: gültig bis Samstag, drei Arbeitstage vorher ergibt
    Dienstag statt Mittwoch. Ohne Betriebskalender rechnet das Programm Mittwoch. Ursache wie beim Rückstand in `VA06` (v2026.12.36): Der Kalender geht von einem freien Tag erst auf den letzten
    Arbeitstag zurück und zählt dann. Es geht nichts verloren, deshalb ohne Eile. Empfehlung: endet die Gültigkeit an einem freien Tag, den letzten Arbeitstag davor als ersten zählen; den Kalender selbst nicht ändern,
    weil andere Fristen darauf bauen; dazu ein Test mit festen Tagen für Samstag, Sonntag und Feiertag.
  - **Auftrag, noch zu bauen:** Auftragseingang und Auftragsbestand je Monat; Auswertung verschobener Termine; Erinnerung an unbestätigte Aufträge nach einer Frist; Preisvereinbarung direkt aus dem Auftrag.
  - **Anfrage lesen:**
    - In freiem Text bleibt gut ein Drittel der Werte leer, vor allem Teile ohne Zeichnungsnummer und Teilenummern mit nur zwei Ziffern.
    - Teile, die nur zum Vergleich genannt sind oder entfallen („wie NB-600“, „entfällt“), werden mit „bitte prüfen“ vorgeschlagen.
    - Text, den eine Mail mit dem Attribut `hidden` versteckt, gilt noch als sichtbar.
    - Ein Wert mit „bitte prüfen“ lässt sich sichern, ohne dass ihn jemand bestätigt (so entschieden, Konzept 11.6).
  - **Anfrage:** Der Text beim Entfernen nennt Belegnummern anderer Module auch dem Vertrieb. Entsteht an einer Position ein neuer Index und danach noch einer, kann der erste ungenutzt stehen bleiben.
  - **Termine:** Steht eine andere Position desselben Auftrags auf Halt, zählt der Wächter das auch bei den übrigen als Hindernis.
  - **Rahmen:** Auf langen Seiten rollt am Seitenende das ganze Fenster weiter: Die Kopfleiste verschwindet, unten bleibt ein leerer Streifen (gesehen beim Anlegen einer Anfrage). Unsichtbare Hinweise (`.tw-visually-hidden`) ragen aus `.tw-main` heraus, weil es kein Bezugsrahmen ist; vermutlich genügt dort `position: relative`, danach alle Bilder vergleichen. War schon in v2026.12.34 so.
  - **Prüfung:** Ein Commit, der den Workflow „Prüfung“ selbst kürzt, weist sich mit dem gekürzten Lauf aus; Änderungen an `pruefung.yml`, `tools/pruefung.mjs` und `tools/pruefnachweis.sh` deshalb immer gegenlesen.
    Die Läufer rechnen in UTC, Fehler um Mitternacht deutscher Zeit fallen dort nicht auf.
  - **Aus der Testrunde (Vertrieb am Telefon, Vertretung in der Arbeitsvorbereitung):**
    - Ein Reststorno nach einer Teillieferung braucht Vertrieb, Arbeitsvorbereitung und Administrator. So gewollt; beobachten, wie lange es dauert.
    - Nach einem Reststorno wechselt die Herkunft des Preises von „Angebot“ zu „Kundenblatt“, obwohl er gleich bleibt.
    - `VA05` findet Lieferscheinnummern nicht (sobald es Lieferscheine gibt).
    - Beim Regenerat gegen die Kundenvorgabe nennt der Hinweis als Neuware die ganze Platte statt des Zuschnitts.
    - Das Änderungsprotokoll zeigt technische Namen („Prüfsumme des PDF“); eine neue Lieferung nach einer Rücknahme liest sich wie eine Änderung der alten.
    - Eine frühere Zusage als gewünscht zählt als Abweichung und steht im Beleg, auch noch bei stornierten Positionen. Empfehlung: nur spätere nennen.
    - Die Lieferanschrift auf der Auftragsbestätigung nennt die Bezeichnung („Werk Süd“) nicht. Klären, ob sie auf den Beleg gehört.
    - Die Aufgabe „Preis weitergeben“ bleibt offen, obwohl angeboten und bestellt ist.
    - Die Aufgabenliste ordnet nach Wunschtermin: „heute, 15:00“ steht unter „18.01.“.
    - Im Angebot steht „Vielen Dank für Ihre Anfrage Telefon Fr. Beispiel“; ein Text für Anfragen am Telefon fehlt.

- Offen aus Rahmen und Abruf (Welle 20, 01.01.2027, [Lücken](welle20-rahmen.md)):
  - Einmalkosten am Rahmen: Wann sie berechnet werden, klärt `faktura`. Empfehlung: mit dem ersten Abruf.
  - Mindestabrufmenge und Mindermengenzuschlag sind nach der Bestätigung fest. Empfehlung: erst auf Wunsch änderbar machen.
  - Lieferplan des Kunden mit vielen Abrufen einlesen. Empfehlung: mit den Anbindungen.
  - Zu groß vereinbarte Menge bringt den Staffelpreis der großen Menge, auch wenn der Kunde wenig abruft. Empfehlung: Auswertung „abgerufen gegen vereinbart“ zum Ende der Laufzeit, keine Sperre.
  - Ein Abruf, der weniger liefert und erledigt ist, gibt die Fehlmenge nicht zurück. Empfehlung: in den Hilfetext aufnehmen, sobald jemand fragt.
  - `VA05` und `VA42` nennen bei Rahmen mit mehreren Waren die ganze Bezeichnung; sehr lange machen die Zeile hoch. Empfehlung: so lassen, sonst sind zwei ähnliche Waren nicht zu unterscheiden.
- Änderungsprotokoll auf dem Telefon (400 px): Die Tabelle schiebt Auftrag und Rahmen in die Breite, schon vor Welle 20. Empfehlung: in einen eigenen Bereich zum Blättern setzen, für alle Seiten zugleich.
- Rückmelden (`CO11`): Im E2E „Charge tauschen mitten im Los“ ging einmal das erste Zeichen des Aufklebers verloren, der gleich nach der Karte gescannt wurde („HFT…“ statt „CHFT…“); die Wiederholung war grün, kein Fehler von Welle 20. Empfehlung: nachstellen und klären, ob es auch am Gerät vorkommt, wenn die Karte noch lädt; nicht nur im Test warten.
  - **Vor dem ersten echten Rahmen:** Text der Bestätigung (Laufzeit, Abnahme der Gesamtmenge, Preisbindung) fachkundig prüfen lassen.
- Offen aus den Paketen der Welle 15 (28.12.):
  - **Vor der ersten echten Änderung oder Stornierung:** Belegtexte und Stornokosten fachkundig prüfen lassen.
  - **Bekannte Umgehungen der Freigabe:** Die 500 € gelten je Auftrag, ein Geschäft lässt sich auf mehrere verteilen. Wird statt der Übernahme aus dem Angebot ein freier Auftrag erfasst, fehlt der Bezug auf dessen Einmalkosten.
  - Die Prüfliste zeigt denselben Index nach erneuter Sperre aus demselben Grund nicht noch einmal.
  - Von Hand erfasste Einmalkosten, die nicht aus dem Angebot stammen, zählen beim Storno nicht als Nachlass; den Storno bestätigt ohnehin nur, wer stornieren darf.
- Offen aus den Paketen der Welle 14 (28.12.):
  - Die Bestellung wird nicht gelesen: Eine Abweichung, die niemand einträgt, bleibt unbemerkt.
  - Aufgabe „neuen Index bewerten“ an die Kalkulation und Aufgabe „Bestellung trotz Auftragssperre“ fehlen noch.
  - Begleittext und rechtliche Wirkung des Blocks „Abweichungen“ vor dem ersten echten Beleg **fachkundig prüfen**.
  - Wer die Einstellung in `OVA1` ändern darf, kann auch die Freigabegrenzen anheben, unter denen eigene Aufträge frei sind. Es steht im Änderungsprotokoll.
- Offen aus den Paketen der Welle 13 (28.12.):
  - **Vor der ersten echten Auftragsbestätigung:** Alle Belegtexte fachkundig prüfen lassen; ab Werk sind es gekennzeichnete Beispiele.
  - Einmalkosten lassen sich im Auftrag nur aus einem Angebot übernehmen, sonst als freie Position.
- Offen aus den Paketen der Welle 12 (28.12.):
  - „Kopieren …“ steht in der Liste VA25, nicht in der Liste VA22; dort über das geöffnete Angebot.
  - Der Kalkulator darf keine Angebote anlegen und sieht „Angebot erstellen“ deshalb nicht.
  - Bei einem Kunden ohne Stammsatz bietet „Angebot erstellen“ dessen Entwürfe erst an, wenn ein Stammkunde gewählt ist.
  - Das Angebot mit den offenen Positionen behält die Anfrage, seine Positionen sind aber nicht mehr mit deren Positionen verknüpft. Hinweise zur Nachkalkulation und neue Mengen aus der Anfrage kommen dort nicht an.
  - **Fremde Währung:** Kalkulationen rechnen in Euro, ein Kurs fehlt. Den Preis in CHF trägt der Vertrieb ein, und eine zweite Person gibt ihn frei. Der Angebotswert in CHF wird mit der Freigabegrenze in Euro ohne
    Kurs verglichen.
- Offen aus den Paketen der Welle 10 (24.12.):
  - Verschnittpläne, die schon in einer Kalkulation stehen, bleiben unverändert. War ein Schnitt darin länger als die Säge kann, zeigt erst ein neuer Plan die richtige Schnittfolge; Rohmaß und Stückzahl gelten weiter.
- Offen aus den Paketen der Welle 9 (24.12.):
  - **KA31:** Die Stückzahl mit und ohne Spanner steht nur bei einem einzigen Maß da, sonst nur der Hinweis. Einlagerungsaufträge und erwarteter Zugang der mitgefertigten Lagerplatten sind Konzept
    ([Verschnittplan](konzepte/verschnittplan.md) Abschnitt 8) und brauchen `lager` und `fertigung`.
  - Ein Zuschnitt, der auf keine Lagerplatte passt, hat keinen Preis nach Liste: Er geht nur als freie Position hinaus. Eine Preisregel für eigens gepresste Formate fehlt.
  - Zwei Bildtests von KA31 meldeten einmal einen 404 in der Konsole. In der Abnahme trat er nicht wieder auf, die Ursache ist offen. Die Meldung nennt jetzt die Adresse.
- Offen aus den Paketen der Welle 8 (24.12.):
  - **Freigabe vereinbarter Preise (VK19)** mehr als 5 % unter dem Standardpreis: gebaut mit Welle 16 ([Preise](konzepte/preise.md) 12a).
  - **Pressen:** Pressauftrag, Chargen der Pressung und Planung; Zeitvorschlag im Arbeitsgang; Rahmenhöhe, mehrere Formen je Etage, Presskraft, Temperatur, Schwindung.
  - **Verschnittplan:** Sammelplan über mehrere Aufträge (V3), Lager und Reste aus dem Bestand (V4), Aufkleber (V5). Dazu mehrere Platten im Paket sägen, Zugabe für gefaste Kanten, eigener Verschnitt je
    Staffelmenge, Übernahme mehrerer Fertigteile, Metall.
  - Angebot: Die Bestellung des Kunden als Datei nimmt der Vertrag an, der Dialog fragt noch nicht danach. Auswertungen kommen mit Paket 4. Die Preisgrenze ist auf Cent je Preiseinheit
    gerundet; bei großen Preiseinheiten ist der Vergleich entsprechend grob.
  - KA31: Das zuletzt benutzte Aufmaß merkt sich der Browser, nicht der Benutzer; die Vorgabe des Mandanten steht in OMB2.
  - Materialpreise: Preise für Material eines bestimmten Kunden, Einlesen aus CSV, Aufgabe vor dem Ablauf. Wird derselbe Richtpreis im selben Augenblick in KA13 geändert und in VK16 übernommen, kann die Änderung nur
    in KA13 stehen.
  - Preisliste als PDF nur auf Deutsch und ohne Ansprechpartner. ~~KA31, OMB2, OP4P und OVA2 haben keine Kachel~~ (seit Welle 18 im Verzeichnis der Startseite).
- Praxisrunde Welle 7 (23.12.), Vertrieb und Systemverwalter: zwei Telefonzuschnitte in VK33 und VA22 bis zum PDF, einer mit ± 0,1 mm und gewählter 25-mm-Platte; Lagerplatten angelegt und gesucht. Alle Beträge
  und Gewichte von Hand gerechnet, Bildschirm und PDF gleich. Gleich behoben (siehe Erledigt, v2026.12.24). Offen:
  - Eine freie Position kann den Bezug der Einmalkosten nicht wählen, er kommt nur aus der Kalkulation.
  - Kundenzeichnungen ohne Index halten das Angebot an (F5). „ohne“ im Feld Index hilft; ob das reicht, zeigt der Betrieb.
- Offen aus den Paketen der Welle 7:
  - Toleranzen: Kalkulation von Fertigteilen, andere Norm oder unsymmetrisches Maß für Länge und Breite, unsymmetrische Toleranz am Artikel. Hobelzugabe: Wert unbekannt, gerechnet wird nichts.
  - Angebot: aus VK33 in ein vorhandenes Angebot; bestimmte Platte je Zuschnitt in VA22 (die Schnittstelle kann es).
  - Belegangaben: Aufgabe an die Stammdatenpflege, wenn jemand den Artikel nicht ändern darf; Liste „Artikel mit fehlenden Belegangaben“; Paket B2 (Lieferschein, Einkauf). Die Zeilen neben dem Logo gibt es nur in
    einer Sprache. Strukturmarken für Vorleseprogramme kann die Bibliothek nicht erzeugen.
  - Preise: Aufgabe vor dem Ende einer einzelnen Vereinbarung; Hinweis auf lange unveränderte Standardpreise; Gleitklausel wird
    aufbewahrt, nicht gerechnet. Ungeprüft: echte Preisblätter von Kunden, viele Benutzer zugleich, Ausdruck auf Papier. XLSX liest das System nicht.
  - Mengen: Die Frist der Nachkalkulation (zwei Arbeitstage) ist fest. Ist die Position schon angeboten, geht der Weg erst nach „Wieder öffnen“ der Anfrage.
  - Preisverlauf je Position (Testrunde „erster Arbeitstag“).
  - Folgebelege (aus der Prüfung von fünf Angeboten aus Kundensicht): Bestellposition des Kunden, bestätigter Termin, geliefert und offen mit Charge, Leistungsdatum, Skonto als Datum.
- Praxisrunde Welle 6 (23.12.), Administrator, Vertrieb, Kalkulator, AV: Telefon und zweite Bank in OX02 gepflegt; Anfrage mit zwei Teilen (C45, PE 1000) bis zum Angebots-PDF mit Staffel, Nachlass und Einmalkosten;
  die Platte 30000001 mit denselben Angaben noch einmal angelegt (hält an, verlangt einen Grund). Bildschirm und PDF gleich, Preise mit eigener Rechnung geprüft. Für den Vertrieb stand kein Kostenwert in Angebot, PDF,
  Protokoll, Kalkulation, Staffel oder Fehlermeldungen; dieselbe Suche findet die Werte beim Kalkulator.
  Offen: (1) Strg+Enter in KA21 direkt nach dem Einfügen, noch vor der Vorschau, bleibt ohne Wirkung. (2) Der Hinweis auf den vorhandenen Artikel steht in MM01 unten auf der Seite, bei 1707 × 960 erst nach dem Blättern;
  Strg+S führt hin. (3) Text in einem Zahlenfeld der Schnittstelle ergibt im Entwicklungshost 500 statt 400 (im Betrieb nicht geprüft; die Oberfläche schickt so etwas nicht).
- Umrechnungstabelle am Artikel bei 1280 px (Abnahme Welle 6): Zeilen mit umbrochenem Rechenweg stoßen ohne Abstand an die Zellränder. War schon vor Welle 6 so.
- Praxisrunde Welle 5 (23.12.), Administrator, Vertrieb, Kalkulator, AV: Briefkopf und Standard-Mindestauftragswert geändert, Kundenblatt mit abgelaufenem Zeitraum freigegeben; eigener Mindestauftragswert am
  Kunden, Preis eines Zuschnitts gesucht; zweistufige Baugruppe mit Ausschuss und Verzinken kalkuliert. Läuft durch, alle Beträge mit eigener Rechnung geprüft und gleich.
  Gleich behoben: Wer in OBB8 tippte, bevor der Betrag geladen war, verlor die Eingabe. Nach der Freigabe einer neuen Preisliste stand noch „wirkt erst nach der Freigabe“ daneben. Die Freigabe eines schon
  abgelaufenen Zeitraums sagt das jetzt vorher. In der Baugruppe übernahm Tab nach einer getippten Nummer manchmal eine andere, neuere Kalkulation mit denselben Ziffern in der Bezeichnung.
  Der Demo-Reset ließ den Standard-Mindestauftragswert verstellt.
  Offen: Die AV darf jede Kalkulation in Arbeit ändern und sieht Kosten und Preislisten (siehe „Meister“: Rechte der Rolle überdenken); am Kunden sieht sie den Mindestauftragswert zu Recht nicht.
  Der Beleg im Rahmen von OVT1 war im Testbrowser nicht zu sehen (eigenes Fenster geht), in Edge schon.
- Praxisrunde Welle 4 (23.12.), Vertrieb, Kalkulator, AV, Administrator: Anfrage nur aus sechs PDF, auf zwei Personen aufgeteilt, alle Teile in der Schnellkalkulation, Freitextkunden zugeordnet,
  Staffelübersicht exportiert. Läuft durch; Preise mit eigener Rechnung geprüft (Mindestpreis, Staffelgrenze genau bei 100 kg, m², zwei Lieferanten an einem Teil), alle gleich.
  Eingaben: Erfassen 27 Tasten und 2 Klicks für alle sechs, 4,5 Tasten je Teil (zuerst 34 bis 57); Aufteilen 18 Tasten; Kalkulieren 3 bis 5 Felder je Teil (zuerst 12 bis 24), mit Befehlen und Klicks 7,3 Eingaben.
  Die Zeiten waren vorgegeben: Gezählt ist das Eintippen, nicht das Schätzen. Zuordnen: 1 Taste, 4 Klicks für 20 Objekte.
  Gleich behoben: Strg+S in MM05 tat während des Auslesens nichts; jetzt sagt die Seite, worauf sie wartet, und legt danach an. Fundstellen in BP09 ohne Mehrzahl.
  Mit Kalkulation Paket 4 behoben: Strg+Enter nennt die offene Rückfrage; F8 fügt die Oberfläche hinzu, Umschalt+F8 führt ins m²-Feld.
- Praxisrunde Welle 3 (23.12.), Vertrieb, Kalkulator, AV: zwei Anfragen nur aus Dateien (6 PDF, dieselben 6 als Scan), Index einer Zeichnung offen bestätigt, Kalkulieren auf zwei Personen aufgeteilt,
  ein Teil nicht machbar, Staffelübersicht exportiert. Läuft durch, Preise nachgerechnet, der Vertrieb sieht keine Kosten.
  Eingaben je Position (bisher 34 bis 57 Tasten): PDF 2,5, Scan 29,3. Falsch vorbelegt: 0 von 32 Werten (PDF) und 0 von 15 (Scan). Von drei der sechs Scans (96 bis 144 dpi) wurde nichts gelesen;
  dort wird getippt, das Blatt steht daneben. Aufteilen: 11 Tasten, 11 Klicks.
  Gleich behoben: Im fertigen Paket las das Programm gar nichts (Abhängigkeitsliste fehlte, siehe ENTWICKLUNG); „EN AW-6082“ kam als „ENAW-6082“; nach dem Anlegen mit zugeordneter Mail fragte die
  Seite nach ungesicherten Änderungen; nennt der Dateiname eine andere Position als die Zeichnung, ist das jetzt markiert.
  Mit A3 behoben: Zeichnung neben der Kalkulation, Zuweisen mit der Tastatur. Offen: MM05 schlägt das Verfahren nicht aus der Bezeichnung vor, die Anfrage schon.
  SM36 zeigt beim Auslesen immer „0 angenommen“: Die Vorschläge stehen nur bis zum Übernehmen auf der Seite und werden nicht gezählt.
- Übernehmen einer Teileliste: Vorartikel und Positionen liegen in zwei Modulen. Bricht der Server genau dazwischen ab, bleiben Vorartikel ohne Position; erneutes Übernehmen findet sie wieder.
- Lizenzhinweise (23.12.): `THIRD-PARTY-NOTICES.txt` enthält die Texte zu allem, was Host, Betriebswerkzeug, Auslesen und Oberfläche ausliefern; keine Lizenz steht der öffentlichen Auslieferung entgegen.
  Offen: Die beiden fremd gebauten Programme nennen ihre Bestandteile nicht. Bei PDFium folgt die Liste aus den Namen in der Linux-Datei und dem Quellstand; bei Tesseract für Windows sind GIFLIB, libwebp,
  liblzma, cpu_features und libspng aus dem Bauskript und dem Stand der Paketsammlung am Bautag erschlossen. Die portable Testversion legt PostgreSQL samt dessen Lizenzdateien selbst bei.
- Praxisrunde Welle 2 (23.12.), Vertrieb, Kalkulator, Administrator: Anruf eines neuen Interessenten (BP01, vier Felder nur mit der Tastatur), drei Zeichnungsteile in MM05 mit dem Kunden
  aus dem Vorschlag, „Kalkulieren“ am Artikel, Gleitleiste mit Staffel 10/50/200, Platte 23 aus 25 mm, Bolzen mit Verzinken je kg, Freigabe, Aufgabe und Staffelpreise beim Vertrieb,
  Wiederholanfrage mit Index B, neue Version mit Vergleich, Auftragssperre gesetzt und aufgehoben. Läuft ohne Zettel durch, alle Preise von Hand nachgerechnet.
  Gleich behoben: Nach „Kalkulieren“ und Sichern galt die Kalkulation als „nicht gesichert“, und beim Verlassen kam eine Rückfrage. Tab übernahm beim Kundennamen den ersten Teiltreffer
  statt des getippten Namens. Unerwartete Fehler kamen auf Englisch, fehlende Datenbankverbindungen als 500.
  Mit A2 behoben: MM05 nennt zur bekannten Zeichnung den vorhandenen Preis; „Dieses Teil ist schon kalkuliert“ bietet „Neue Version von …“ an; eine Sperre des Kunden steht an der Anfrage.
  Mit `partner` Paket 3 und KA12 behoben: Die Sperre steht unter dem gewählten Kunden, Preisfelder zeigen „1,10“. Offen: Wird ein Pflichtfeld nach „Nicht gesichert“ aus dem Artikel nachgefüllt, bleibt seine Fehlermeldung bis zum nächsten Sichern stehen.
- Praxisrunde Welle 1 (22.12.), Vertrieb und AV: Anfrage mit drei Zeichnungen in MM05 erfasst (50000007 bis 50000009), Zeichnung in MM05 angesehen, Halteplatte als Frästeil mit
  Detail kalkuliert (te 3,54 min, 18,32 € bei 50 Stk), Lieferantenangebot an der Kalkulation abgelegt, Gewicht ergänzt, Aufgabe nach gut zwei Sekunden im Zähler, daraus freigegeben,
  Aufgabe erledigt sich. Der Vertrieb sieht Preis und Zeichnung, das Angebot nicht. Gleich behoben: Wer in KA01 den Arbeitsplatz eintippte, bevor die Liste geladen war, bekam weder
  Bezeichnung noch Sätze und die falsche Meldung „Stammsatz geändert“. MM02 zeigte bei offenem Index die Dokumente des alten.
  Mit A2 behoben: Die Freigabe belegt das Gewicht laut Zeichnung vor. Offen: Am freigegebenen Index lädt die Karte
  den Vertrieb zum Ablegen ein, nimmt aber keine Zeichnung an. Die Zusammenfassung in MM05 nennt den Index in Arbeit nur im Hinweis, nicht bei den Angaben.
- Meister: Es gibt keine Rolle dafür, am nächsten kommt die Arbeitsvorbereitung (sieht Prüffristen als Aufgaben, Kapazität, Zeichnung). Sie darf aber zu viel (Artikel freigeben,
  Sätze sehen), und es fehlt, was der Meister braucht: Aufträge seiner Gruppe, Aufgaben an Werker geben, Verzögerung melden. Der Werker sieht die Zeichnung, aber keine Aufgaben.
  Rolle mit `fertigung`; Prüfaufgaben gehen bis dahin an die AV.
- Betrieb, Funde aus `dms` (22.12.): `pg_dump` mit `-Z zstd:3` sichert 50 MB in 2,4 s statt 6,7 s (`Postgres.SichernAsync`). Sicherungen vor Updates bleiben alle liegen und enthalten
  künftig alle Dokumente: Aufbewahrung (Betrieb Paket 2) wird dringlicher. Beim Update von Hand gehen Eingaben zwischen Beginn der Sicherung und Anhalten verloren, wenn es scheitert.
- Prüffrist ohne Prüfnachweis (Ergebnis, Prüfer): die Aufgabe erledigt sich allein mit dem neuen Datum. Kommt mit `instandhaltung`/`qualitaet`.
- Praxisrunde R2 (22.12.), Vertrieb und AV: zwei Teile erfasst, Tippfehler berichtigt, bekannte Zeichnung mit anderem Werkstoff, Freigabe, neuer Index; läuft durch.
  Eingaben: erstes Teil 49 Tasten, zweites 34, bekannte Zeichnung 41 und ein Klick je übernommenem Wert, Tippfehler 17 und ein Klick (vorher nicht möglich); AV: Freigabe
  6 Tasten und ein Klick, Index freigeben drei Klicks. Der Aufwand je neuem Teil war damit unverändert (33–57) und sank erst mit A2 und A5. Offen: Ein vertippter Index lässt
  sich nicht berichtigen, nur als neuer Index erfassen; Vorschlag und Übernehmen in MM05 haben keine eigene Taste.
- E2E `arbeitsplaetze.spec` „Arbeitsplatz anlegen und sichern“ einmal erst im zweiten Versuch grün: die Auswahl der Gruppe war nach dem Klick wieder zu. Prüfen, ob CR01 die offene
  Liste beim Nachladen schließt.
- E2E `ungesichert.spec` „Detaildialog, Zurück im Browser“: Rückfrage erschien einmal nicht (danach 12 von 12 grün). Ursache suchen – möglich, dass Eingaben beim Zurückgehen ohne Rückfrage verloren gehen.
- Praxisrunde N3 (22.12.), neu im Lager/Einkauf, ohne Vorwissen: Granulat PP-H grau im 25-kg-Sack, Rundstahl Ø 50 C45 in 3-m-Stangen und einen Faltkarton angelegt; läuft durch,
  ein zweiter Versuch bei Stange und Karton meldete die Dublette. Angemeldet als Kalkulator, weil eine Rolle **Lager/Einkauf** fehlt (gebraucht: Artikel und Werkstoffe sehen, anlegen, ändern,
  Chargen und Zeugnisse; ohne Kalkulationen und Kosten) – mit `lager`/`einkauf` mitliefern. Gleich behoben: Erklärung zu „REIN“ beim Werkstoff, Formel statt Hilfe am Feld Form, „Beide Mengen der Umrechnung“ am
  Sackinhalt, „Bezeichnung entsteht aus den Angaben“ auch bei Verpackung. Hängen geblieben, offen: Ausführung und Toleranz von Stangen (blank h9, gewalzt) haben kein Feld und
  stehen nur in der Bezeichnung, die Dublettenprüfung sieht sie nicht; „3 m“ als Länge wird abgewiesen statt umgerechnet; „Bündel“ und „Palette“ fehlen als Gebinde, anlegen geht nur in
  CUNI; für den Lieferanten gibt es kein Feld (bis `partner`); vier Einheiten auf einmal sind viel, auch wenn die Vorschläge passen.
- Praxisrunde N1/N2/A1 (22.12.), AV: Anfrage mit drei Zeichnungen in MM05 nur mit der Tastatur erfasst (50000007, 50000008; die dritte war die erste mit Index B in
  anderer Schreibweise und wurde erkannt), 50000007 mit Stückgewicht und Index B freigegeben, Platte 25 mm (30000006) und Granulat (10000006) angelegt; läuft durch.
  Gleich behoben: Sorte und Farbe waren bei Kunststoff Pflicht, ohne dass das Feld es zeigte. Mit N3 behoben: Sorte und Farbe stehen beim Werkstoff, Bezeichnungsvorschlag
  mit üblichem Namen und Sorte nach den Angaben, Stückgewicht oben, „fehlt“-Einträge springen zum Feld, Index und Artikel gibt ein Knopf frei. Offen: Bei einer bekannten Zeichnung verlangt MM05 trotzdem Bezeichnung und
  Verfahren – Treffer schon nach Kunde und Zeichnungsnummer zeigen (mit A2).
- Praxisrunde G2 (22.12.), Kalkulator: Führungsleiste PE-HMW, 40 Stk, fünf Arbeitsgänge, von der Startseite bis „angelegt“ nur mit der Tastatur; läuft durch.
  Gleich behoben: Strg+S nahm den Fokus aus der Tabelle; F2 klappte auf, führte aber nicht in die Nebenwerte. Offen: Die Demo hat keine Säge, „Zuschnitt“
  findet keinen Arbeitsplatz (Demodaten mit 5a/Sägen ergänzen).
- Praxisrunde G2 (22.12.), Vertrieb: Staffelpreis der Distanzbuchse über die Liste gefunden (Suche „buchse 20“, Enter), 250/1.000/2.500 Stk eingetippt, Preise sofort da.
  Sieht: Preise, Positionswert, Einmalkosten als Angebotswert, Zeiten und Arbeitsplätze; sieht nicht: Herstellkosten, Sätze, Zuschläge, Schema. Reibungen: Ausgabe der
  Staffelpreise fehlt (mit `angebot`); im Anzeigemodus steht der Fokus
  nirgends, der Weg zu „Staffelmengen“ sind viele Tabs; Preis nur je 100 Stk, der Stückpreis fehlt in der Staffel.
- GUI-Rahmen (G1, 22.12.): Die Gruppe in der Arbeitsplatz-Auswahl zeigt die Nummer („ZER“), nicht die Bezeichnung (Vertrag `ArbeitsplatzInfo`).
  Esc im Detaildialog der Kalkulation bricht ohne Rückfrage ab, auch wenn Elemente geändert sind.
- Praxisrunde AV nach R1 (22.12., Drehteil C45, 200 Stk mit Verzinken, Kalkulation mit Detail, Charge suchen, Fertigungslos aus der Stange): läuft ohne Kalkulator durch. Reibungen: Die Folgecharge schlägt den ganzen Rest vor, auch wenn das Los nur einen Teil braucht – Bedarf aus Stückzahl × Zuschnittlänge vorschlagen; Eltern-Charge in MSC1 ohne Suchhilfe (Artikel hat sie seit G1); die Kalkulation kennt keine Charge; in MSC1 stehen die Eltern-Chargen unter dem Falz, die Warnung zum Überverbrauch sieht man erst nach dem Scrollen.
- „Aktivieren“ in KS02 nimmt den gesicherten Entwurf, ungesicherte Zeilen gehen dabei verloren.
- AV-Testrunde (v2026.12.6, 21.12.), noch offen neben R1/G2: CR02 ohne Arbeitsraumdaten (max. Dreh-Ø, Drehlänge, Stangendurchlass) und ohne Liste zugeordneter Betriebsmittel; CM01 zählt freie Samstage als „Tage frei“; CF03 ohne Filter „fällig/überfällig“ und ohne Art „Spannmittel“, überfällig nicht gelb; MSC1 schlägt bei Stahl „Pressung“ vor; Kacheltexte und Rechtemeldung je Rolle verständlich.
- Rest aus dem Anmelde-Gutachten (21.12.): Restzeit einer Kontosperre in der Meldung; „Passwort anzeigen“ auch in der Ersteinrichtung; Dev-Favicon in `--warning`; `tw-input-short` bei der Charge (MM01/MM02 mit N3 erledigt); Version in Dev doppelt (Kopfleiste und Karte).
- Ereignisse: Oberfläche für die Totliste (Ansehen, erneut zustellen) fehlt; erster Nutzer von IBetriebskalender steht aus.
- Material: Datumsfelder zeigen in Tests mm/dd/yyyy (Locale fest auf de-DE setzen).
- Praxisrunde Kalkulator Demo 900 (21.12.): Schema aus STANDARD mit VtGK 9 % angelegt und aktiviert, Konsole damit 25,69 € (STANDARD 25,03 €) gesichert; Version 2 mit 12 % aktiviert → gesicherte Kalkulation bleibt bei Version 1 und 25,69 €, auch nach erneutem Sichern; Umstellen auf 2 ergibt 26,34 €. Reibungen: Protokoll der neuen Version zeigt „Angelegt“ ohne Herkunft („aus Version 1“). Ein Neuanlegen „Als Vorlage kopieren“ verlangt eine neue Kennung; dass „Neue Version“ der Weg für Satzänderungen ist, erklärt nur der Hinweis auf der Seite.
- Protokoll: zentrale Protokollseite (wie SM20) für Systemverwalter fehlt, nur API vorhanden.
- Detail (Flansch, 21.12.): In der 2. Aufspannung schlägt „Ø außen“ weiter den Ausgangs-Ø vor statt des fertig gedrehten Ø – Vorschlag aus vorheriger Aufspannung übernehmen.
- Detail: Außermittige Bohrungen auf der Drehmaschine werden ohne Prüfung auf angetriebene Werkzeuge gerechnet – Maschinenmerkmal „angetriebene Werkzeuge / C-Achse“ und Warnung.
- Detail: n-max-Hinweis am Element wiederholt denselben Satz für Schruppen und Schlichten – Schnitt nennen oder zusammenfassen; Skizzenbeschriftung „Ø außen“ wird abgeschnitten.
- Detail: Kurzbausteine und Kalibrierfaktor je Werkstoffgruppe fehlen noch.
- Schichtmodell (OP4A): „Tag auf weitere Tage kopieren“ fehlt (Mo–Fr gleich anlegen ist mühsam).
- Arbeitsplatz: Kapazitätsvorschau zeigt erst nach dem Sichern den neuen Stand (live rechnen).
- Betriebskalender: halbe Tage vorschlagen (z. B. 24./31.12. bis 12 Uhr; Landesfeiertage und 24./31.12. ganztägig erledigt).
- Kalkulationsliste: Filter nach Datum.
- Betriebsmittel (B2): Fristzustand und „einsetzbar“ rechnet der Server mit seinem heutigen Datum, die Energiekosten in CR02
  mit dem Datum des Browsers – bei falsch gehender Uhr eines Clients weichen beide ab (Stichtag zentral festlegen).
- Navigation (Bedienung als demo.av): beim Wechsel per Link (CR02 → OP4E) bleibt die Scrollposition der vorigen Seite
  stehen; die Betriebsmittelliste scrollt bei 1024 px Breite waagerecht (Spalte Prüfung/Wartung).
- Rechenkern (Bedienung als demo.kalkulator, Drehteil mit Verzinken je kg und Werkzeug, Staffel 1/50/500, 21.12.):
  Die Preiseinheit gilt für die ganze Staffel – bei Menge 1 und PE 100 steht „38.215,33 € je 100 Stk“; Preiseinheit
  je Staffelzeile bzw. je Angebotsposition (Paket 3/Angebot). Der PE-Vorschlag kommt nur unter 1 € – bei 3,13 € je
  Stück kostete PE 1 auf 500 Stk 1,49 € Rundung im Positionswert; Vorschlag besser nach Rundungsanteil. Umgelegte
  Programmierung belastet Staffel 1 voll (80 € auf ein Stück) – Hinweis in der Staffel oder Vorschlag „amortisieren“.
  Gleich behoben: Staffel zeigte die Herstellkosten der
  ganzen Staffelmenge statt je Stück; eine unvollständige Fremdzeile ließ die Live-Rechnung stumm (jetzt „Noch nicht
  rechenbar: …“).
- Abnahme Startseite und Befehlsfeld (30.12.). Behoben: Der nächste Benutzer am selben Gerät landete auf dem Beleg seines Vorgängers; nach entzogenem Recht blieben Funktion und „Nicht alle Zahlen geladen“ stehen;
  am Touchgerät rutschte die Seite nach dem Laden bis zu 28 px; im niedrigen Fenster verschwand der gewählte Vorschlag; am Touchgerät waren Namen im Verzeichnis abgeschnitten.
  - „Zuletzt bearbeitet“ kennt keine Kundenaufträge (VA02): Der Listenendpunkt braucht dafür `nummern` wie die anderen, dann `auftrag` in `ARTEN` und `namen` (`lib/zuletzt.ts`).
- Abnahme `fertigung` Paket 1 (29.12.), AV, Meister, Werkstatt, Vertrieb. Behoben: eigene Menge und eigener Termin der AV gingen mit jedem Ereignis des Kundenauftrags verloren; Freigabe trotz
  offener Kundenänderung; Mehrmenge nach „Fertig“ nicht meldbar; neuer Index löschte Rückmeldungen; von Hand Angelegtes wurde verdoppelt und vom Storno nicht erreicht; Mehrmenge nach dem Abschluss blieb liegen, Abschließen verwarf eine offene Kundenänderung; Arbeitsgänge am Tablet hochkant unlesbar. Offen:
  - SM01 nennt unter „Weitere Module“ noch „Werker-Terminal, noch nicht installiert“, obwohl CO11 rückmeldet; gemeint sind Ausweis und Terminalkopplung.
  - Teilt der Kunde eine freigegebene Menge (100 → 60 + 40), entsteht für die 40 ein neuer Auftrag. Lehnt die AV die 60 ab, sind 140 in Arbeit: Der Hinweis soll den neuen Auftrag nennen.
  - Start nach Schichtende und über Nacht vergessen: Die ganze Nacht zählt als Ist-Zeit, bis der Meister berichtigt. Vorschlag: Hinweis ab einer Grenze.
  - Neuer Index bei schon Gemeldetem: Der alte Arbeitsplan bleibt, ohne dass CO02 es sagt.
  - Der Werker sieht, wer den Auftrag angelegt und freigegeben hat.
  - Felder aus `IRueckmeldemaske` zeigt CO11 noch nicht; `ArbeitsgangInfo` nennt die Prüfpflichten noch nicht. Beides ergänzt das erste Modul, das sie braucht.

## Annahmen

- Start des Hosts unter Windows (01.01.2027): Darf er nicht in die Ereignisanzeige schreiben („Access is denied“), bricht der Start ab. Zweimal im Rauchtest auf dem GitHub-Läufer, beim Wiederholen grün. Zu prüfen: ohne Ereignisanzeige weiterstarten.
- Eigene Domain (01.01.2027): Fehlt die Zertifikatsdatei ganz, warnt nur `twerp-betrieb status`, nicht die Oberfläche. Update über `SPAM` mit Prod und Dev auf einer Maschine ist nur am Code geprüft, von Hand auch im Serverlauf.
- Welle 22, Qualität Stufe 1 (01.01.2027, Gründe in [Welle 22](welle22-qualitaet1.md)):
  - Ausschuss und Nacharbeit aus der Rückmeldung sind schon entschieden; eine Aufgabe entsteht nur, wo etwas zu entscheiden ist.
  - Eine Sonderfreigabe erteilt eine zweite Person. `OQM1` kann es einer allein erlauben, das steht dann am Entscheid.
  - Ist der Fertigungsauftrag abgeschlossen, wird der Entscheid nur vermerkt.
  - Keine Auswertung je Person; wer entschieden hat, steht nur am Entscheid selbst.
- Welle 21, Rückfragen (01.01.2027, Gründe in [Welle 21](welle21-vorgang.md)):
  - Gelesen heißt erledigt, außer ein zugesagter Termin wartet noch auf die Übernahme.
  - Ein gelieferter Auftrag gilt als abgeschlossen; offene Rückfragen daran schließen sich mit Grund.
  - Zugesagt werden nur Arbeitstage. Übernehmen füllt die Felder, gültig macht es ein Mensch.
- Testrunde (01.01.2027):
  - Ein Rest ist mindestens 10 mm lang und breit, außer die Charge ist selbst schmaler. Kürzere Zahlen sind getippte Meter.
  - Mehr Reststand, als eine neue Schneide hat, ist eine Rückfrage und kein Verbot: Ein Werkzeug kann länger halten als der Richtwert.
  - Vor dem Unterbrechen und bei einer Störung zeigt `CO11` ungemeldete Mengen, sendet sie aber nicht von selbst mit: Ob die Teile schon gut sind, weiß nur der Werker.
  - Überfällig ist ein Fertigungsauftrag ab dem Tag nach dem Endtermin, solange er weder fertig noch beendet ist. Die Zahl auf der Kachel von `CO05` sehen nur, wer freigeben darf: Die anderen können nichts daran tun.
  - Die Aufgabe „Fehlmenge entscheiden“ entsteht schon, wenn ein einzelner Arbeitsgang mit zu wenig fertig gemeldet ist: Spätere Arbeitsgänge ersetzen nichts. Erlaubt der Kunde eine Unterlieferung, zählt erst, was
    darunter liegt. Am Gerät steht immer die Tatsache („3 fehlen“), gerechnet gegen das, was der Arbeitsgang bekommen hat.
  - Einen Arbeitsplan übernimmt `CO02` nur von Fertigungsaufträgen desselben Artikels, die schon freigegeben waren und nicht abgebrochen sind. Das Material bleibt, wie es ist.
  - Die Rüstzeit endet nie von selbst mit der Rüstliste: Nach dem Abschließen wird oft noch eingefahren.
  - „Fräser“, „Bohrstange“ und andere Worte, die mehrere Klassen meinen können, rät das Einfügen nie. Eine Antwort gilt für alle Zeilen dieser Tabelle, gemerkt wird sie nicht.
- Welle 16 (29.12.):
  - `VA06` hat kein eigenes Recht: Die Arbeitsvorbereitung braucht sie täglich, Beträge schützt der Feldfilter.
  - Eine Aufgabe „Termin droht“ gibt es nur mit bekanntem Hindernis; sonst wäre sie bei jedem Auftrag dieselbe.
  - Ein Preis von Hand wird beim Wiederholen nicht übernommen, sondern mit dem damaligen Grund genannt. Der Bezug zum früheren Auftrag steht im Protokoll, bei mehreren der erste.
  - Der Vertrieb darf Angaben einer Anfrageposition auch ändern, wenn ein Kalkulator sie bearbeitet; die Kalkulation bleibt dem Bearbeiter vorbehalten.

- Welle 14 (28.12.):
  - „Bestellung entspricht“ ist kein eigener Klick, es steckt im „Bestätigen“ eines schriftlich bestellten Auftrags.
  - Bestätigt wird das zugeordnete Teil mit seiner Zeichnung und seinem Werkstoff. Ist es ein anderes als bestellt, steht das in der Auftragsbestätigung und lässt sich dort nicht entfernen, solange der Artikel zugeordnet ist.
  - Zeichnung, Werkstoff und Oberfläche der Bestellung lassen sich nicht übernehmen; das wäre ein anderes Teil. „C45“ und „1.0503“ sind derselbe Werkstoff.
  - Eine übernommene Zahlungs- oder Lieferbedingung braucht immer eine zweite Person, unabhängig vom Betrag. Beträge in fremder Währung messen sich nie an einer Grenze in Euro, auch im Angebot.
  - „Sonstiges“ und interne Gründe stehen nie in der Auftragsbestätigung. Wer keine Preise sieht, erfährt auch im Änderungsprotokoll nicht, dass über einen gestritten wird.
  - Teilbestellung gilt je Position: Bestellt der Kunde von einer Position weniger als angeboten, ist die Position bestellt. Nichts lässt sich zweimal bestellen; von zwei gleichzeitigen Bestellungen zum selben Rest gilt eine.
  - Nach dem Ablauf nimmt das Angebot den Rest nur noch mit einem Bestelldatum innerhalb der Gültigkeit an. „Wieder öffnen“ nimmt nur die letzte Bestellung zurück.
  - Teilbestellungen von vor dem Update behalten ihren abgesagten Rest. Eine einzelne Absage lässt sich zurücknehmen, solange das Angebot gilt.
  - Der Mengenhinweis nennt die kleinste angebotene Menge, die insgesamt weniger kostet (180 × 18,32 = 3.297,60 €, 200 × 15,50 = 3.100,00 €, also 197,60 €). Er ist intern und nur für Benutzer mit Recht auf Preise.
  - `tests/protokollfelder.json` nennt jedes protokollierte Feld aller Module; ein neues Feld ohne Klartext lässt `protokollfelder.test.ts` scheitern.
- Welle 13 (28.12.):
  - Das Bestelldatum bzw. der Eingang der Bestellung ist der Stichtag der Preise; der letzte Gültigkeitstag eines Angebots zählt mit.
  - „Bestätigen“ fragt nur zurück, wenn es Hinweise gibt, zum Beispiel eine fehlende Bestellung als PDF. Für Zuschnitte und Lagerartikel sagt es den Wunschtag zu, frühestens den frühesten möglichen Termin.
  - Wer einen Preis oder die Zahlungsbedingung eines Auftrags eingetragen hat, gibt ihn nicht frei, auch nicht als Administrator. In fremder Währung braucht jeder Preis von Hand ohne Vergleich eine zweite Person.
  - Die Arbeitsvorbereitung sieht am Auftrag weder Preise noch das PDF; im Angebot sieht sie Preise weiterhin.
  - Eine zweite telefonische Bestellung ohne Nummer mit denselben Positionen vom selben Tag ist ein Hinweis, kein Verbot.
  - Regeneratvorgabe des Kunden und fehlende Bestellung halten nicht an, sie warnen.
- Welle 12 (28.12.):
  - **Der Demo-Systemverwalter (`demo.system`) darf mandantenübergreifend nur ansehen.** Leitplanke S4 erlaubt bekannte Passwörter nur im Mandanten 900; ein echter Systemverwalter mit bekanntem Passwort erreichte
    alle Mandanten. Wer Mandanten anlegt oder Updates einspielt, braucht den Systemverwalter aus der Ersteinrichtung. Das gilt auch für andere Demobenutzer mit diesem Kennzeichen. Im Demomandanten ist er Administrator
    und damit ein zweiter Freigeber für Angebote.
  - Eine Kopie ist ein neues Geschäft, ohne Anfrage und Kundenreferenz; das Angebot mit den offenen Positionen behält beides. Eigene Kopf- und Fußtexte kommen nie mit, die Vorschau nennt sie.
  - Preise von Hand kommen nur mit Schalter und Recht mit. Wer das alte Angebot bearbeitet hat, zählt beim Vier-Augen-Prinzip mit, sonst ließe es sich durch Kopieren umgehen.
  - Ein altes offenes Angebot bleibt offen; die Vorschau sagt es, absagen muss es der Vertrieb.
  - Dieselbe Kalkulation ein zweites Mal für denselben Kunden oder an ihrer offenen Anfrage vorbei: Rückfrage, kein Verbot. In einem Angebot steht sie höchstens einmal.
  - Die neue Staffel einer Kalkulation ersetzt die Mengen im Angebot nur, wenn dort noch genau die alten stehen.
  - Kalkulierte Euro werden in einem Angebot mit anderer Währung nie übernommen. Wechselt ein Entwurf die Währung, weil er einem Kunden zugeordnet wird, fallen Nachlässe und Preise von Hand weg.
- Welle 11 (24.12.):
  - Suche: Kennungen werden getrennt, wo Buchstabe und Ziffer aneinanderstoßen oder schon ein Trennzeichen steht; höchstens neun Muster je Wort, alle über den Index. Reine Wörter und reine Zahlen ohne Trennzeichen bleiben, wie sie sind.
  - Belege: Fläche und Gewicht je Stück stehen mit zwei Stellen, wenn Angabe × Stückzahl die gedruckte Summe ergibt, sonst mit drei; je Meter bleiben es zwei. Ausgegebene Belege ändern sich nicht, ihr PDF liegt im Dokumentenspeicher.
  - Sitzungen: Welche Konten sich geändert haben, merkt sich der Host im Speicher; das genügt bei einem Host je Installation. Nach einem Neustart wird jede Sitzung einmal geprüft.
  - Detailkalkulation: Bei mehreren Aufspannungen oder 3+2 Achsen steht die Lage eines Elements nicht fest; dann zählt das größte Maß des Rohteils. Ohne „Rohteil L“ gibt es für die Drehlänge nur einen Hinweis ab
    15 × Ausgangs-Ø. Bei Baugruppen genügt ein passender Zuschnitt.
- Welle 9, Verschnittplan (24.12.): Besäumrand 15 mm je Seite, Klemmrand ohne Angabe an der Säge 150 mm. Aufgefüllt wird nur mit Lagerplatten in fertiger Dicke: gehobelt nach dem Hobeln, sonst pressblank. Sie zählen
  bei der Empfehlung zwischen den Formaten nicht mit. Haben mehrere Artikel dasselbe Format, gilt die kleinste Artikelnummer. Testdatenpakete ergänzen nur: Schon angelegte Formen und Sägen bleiben, wie sie sind.
- Welle 9, Angebot (24.12.): Zwischen zwei angebotenen Mengen gilt der Preis der erreichten Stufe, der Listenpreis nur unter der kleinsten und über der größten. Mehr als angeboten wird je Stück nie teurer; ohne Listenpreis
  bleibt der angebotene, mit Bestätigung. Je Angebotsnummer gilt eine Bestellung; sie lässt sich immer wieder öffnen, auch wenn es eine neuere Version gibt. Ein neuer Zuschnitt übernimmt Werkstoff, Sorte, Farbe, Dicke
  und Oberfläche, aber keine Toleranz, Kanten oder Regenerat-Vorgabe; eine Alternative übernimmt alles. Eine neue Vereinbarung gilt vor einer bestehenden erst nach Bestätigung.
- Welle 8, Angebot (24.12.):
  - Freigabe nötig bei Wert über 10.000 €, Nachlass über 5 %, freiem Preis ohne Vergleich über 500 € je Mengenzeile, Gültigkeit über 90 Tage, anderer Zahlungsbedingung und immer unter der Preisgrenze; genau an der
    Grenze ist frei. Es zählt der höchste mögliche Wert mit Alternativen und Wunschpositionen. Bis auf Preisgrenze und Zahlungsbedingung einstellbar in OVA2; im Demomandanten ist die Grenze für freie Preise aus.
  - Ab Werk gibt nur der Administrator frei, Vier-Augen gilt auch für ihn (abschaltbar). Jeder niedrigere Preis und jeder neue Grund hebt die Freigabe auf. Ein höherer Preis hebt sie nicht auf, solange der
    Angebotswert höchstens 10.000 € beträgt oder nicht über den freigegebenen Wert steigt; darüber verfällt sie. Eine neue Version beginnt ohne.
  - Nachfassen 7 Arbeitstage nach dem Versand und 3 vor dem Ablauf. „Abgelaufen“ ist nur eine Anzeige. Zwischen zwei Staffeln gilt der Preis der erreichten Stufe. Einmalkosten folgen ihrem Teil. Dieselbe Bestellung ein
    zweites Mal ändert nichts. Die Migration rechnet Termine offener Angebote in Kalendertagen (9 und 5), weil SQL den Betriebskalender nicht kennt.
  - Eine Auftragssperre hält die Bestellannahme nicht an, verlangt aber einen Grund; gesperrt ist erst der Auftrag. „Kein Regenerat“ am Kunden bleibt eine Warnung; gesperrt wird, was an der Position selbst verlangt ist.
  - Bestellt der Kunde eine andere Menge, gelten dieselbe Platte, die Preise vom Angebotsdatum und derselbe Nachlass in Prozent. Ein Preis von Hand gilt nur für die angebotene Menge.
- Welle 8, Materialpreise (24.12.): Der spätere Beginn löst den früheren ganz ab; endet er, lebt der alte nicht auf. Ist ein genauerer Preis abgelaufen, gilt der allgemeinere mit Hinweis. Umgerechnete Preise haben sechs
  Nachkommastellen. Der Stand eines Richtpreises wird bei der Übernahme zum „gültig ab“. Selbst angelegte Rollen bekommen `preise.einsatz.sehen` nicht von allein.
- Welle 8, Verschnittplan (24.12.): Empfohlen wird, was alles deckt, dann kleinster Abfall, kleinste Fläche, wenigste Schnitte. „Bestmöglich“ bezieht sich auf die Zahl der Platten. Pressblanke Platten zählen nicht als
  fertige Dicke. Fertigteile werden beidseitig gehobelt, Zuschnitte nicht; beides änderbar. Der Kilopreis im Verkauf enthält den Verschnitt, deshalb ändert der Plan dort keinen Preis; in der Kalkulation ersetzt er den Satz von
  Hand (Abfall ÷ Zuschnitte, verwertbare Reste zählen nicht).
- Welle 8, Pressen (24.12.): Sorte und Farbe ändern die Presszeit nicht. Zyklus = Heizen + Halten + Kühlen + Entnahme, die Vorbereitung läuft nebenher. Zeit je Platte = Zyklus ÷ Etagen. Alle Demowerte sind erfunden.
- Welle 8, Abrundung (24.12.): In der Suche zählt als Dicke die Endstärke, sonst das erste Maß; die Zahl im Werkstoffnamen nicht. Die Toleranz am Artikel geht vor der Staffel, die an der Position vor beiden. Das PDF einer
  Preisliste wird nicht abgelegt; abgelaufene, ersetzte und zurückgezogene Listen gibt es nicht als PDF.
- Welle 7, Angebot und Toleranzen (23.12.):
  - Alternativen und Wahlpositionen lösen keine Zuschläge aus und zählen wie Einmalkosten nicht zum Mindestauftragswert. Ein Staffelangebot hat keine Summe, Zuschläge stehen dann als Satz bei den Konditionen.
  - Ein geholter Listenpreis bleibt, bis jemand Ware oder Menge ändert oder „Preise neu holen“ klickt. Ohne Stammsatz gelten Standardpreise und kein Mindestauftragswert. Gerechnet wird mit den Preisen von heute.
  - Der Mindestauftragswert gilt auch für Angebote aus Zeichnungsteilen; vor dem Ausgeben eines alten Entwurfs nennt ein Hinweis die Änderung.
  - Jede Dickentoleranz, die von der Vorgabe abweicht, verlangt am gehobelten Zuschnitt die Wahl der Platte, auch eine gröbere; die übliche Platte ist eine gültige Wahl. Die Wahl bleibt bei weiteren Änderungen stehen.
  - Preisregel und Herkunft sehen nur Benutzer mit Recht auf Preislisten. Ohne Angabe druckt der Beleg „Kanten sägerau“.
- Welle 7, Belegangaben (23.12.): Fehlende Lieferzeit, Durchwahl, E-Mail und fehlendes Eigentum sind Hinweise und halten nicht an. Zuschnitte heißen überall Länge × Breite × Dicke. Kunden mit anderer Sprache als Deutsch
  bekommen englische Belege, vorhandene Angebote bleiben deutsch. Eine freie Position mit Zeichnungsnummer gilt als Fertigteil. Summe, Konditionen und Schlusstext bleiben bei der letzten Position. OMB1 steht seit Welle 18 im Verzeichnis der Startseite.
- Welle 7, Preise (23.12.): Eine Vereinbarung gilt erst ab ihrer kleinsten Menge und nur für ihren Zeichnungsindex; bei Überschneidung zählt der spätere Beginn, bei gleichem die jüngere. Vereinbaren darf der Vertrieb ohne
  Freigabe, weil ein Beleg dahintersteht; eine Preisrunde (VK15) braucht das Freigaberecht.
- Welle 7, Nachkalkulation (23.12.): Regeln im [Konzept](konzepte/anfragebearbeitung.md) Abschnitt 10. „Neue Preise anbieten“ entsteht auch, wenn der Kalkulator von sich aus nachgerechnet hat.
- Welle 7, Leitungsübersicht (23.12.): Das Recht `vorgang.leitung.sehen` hat ab Werk nur der Administrator. „Diese Woche“ heißt ab morgen bis Sonntag, die drei Zahlen überschneiden sich nicht. Der Systemverwalter findet
  „Eigenes Passwort“ im Benutzermenü und „Installierte Module“ auf der Seite Update, nicht mehr als Kachel; so passt die Startseite ohne Scrollen.
- Welle 7, Lagerplatten (23.12.): **Dichte des gemischten Materials 0,94 g/cm³ angenommen** (Mitte zwischen PE 1000 und PE 500, das Verhältnis ist nicht bekannt), ebenso die Dichte der Platten, die in `Demo/Lagerplatten.cs`
  mit `DichteAngenommen` gekennzeichnet sind. Neuware ist die Sorte REIN, auch farbig.
- Welle 7, Regenerat (23.12.): Gespeicherte Schlüsselwerte, Spalten und API-Felder heißen weiter `rezyklat`. Die Migration ändert nur „(Rezyklat)“ in Artikelbezeichnungen; Belege, gesicherte Entwürfe und Kalkulationen behalten
  ihre Bezeichnung. Das Wort in den LEITPLANKEN ändert nur der Nutzer.
- Angebote (23.12.): Alle fünf Fragen im [Konzept](konzepte/angebot.md) 14 sind nach Empfehlung entschieden. Noch nicht gebaut.
- `preise` Paket 1 und Mindestauftragswert (23.12.):
  - Es gilt die höchste freigegebene Version mit „gültig ab“ bis zum Stichtag. Ist sie abgelaufen, lebt eine ältere nicht wieder auf; nach einem Rückzug gilt die vorige wieder.
  - Listen gleichen Rangs: spätere Gültigkeit vor höherer Nummer; was der einen fehlt, liefert die nächste. Ein eigenes Blatt des Kunden geht immer vor dem seiner ersetzten Nummer, auch wenn dieses später beginnt.
  - Dickengrenzen zählen beidseitig mit, der engste Bereich gewinnt. Ein gehobelter Zuschnitt wird mit dem Gewicht der Platte vor dem Hobeln berechnet. Fremde Währung wird gemeldet, nicht umgerechnet.
  - Mindestauftragswert immer in Euro. Ein eigener Wert von genau 250 € bleibt ein eigener und folgt dem Standard nicht. Auffüllen und Belegzeile kommen mit `preise` Paket 2.
  - Den Stichtag übergibt der Aufrufer; dass der Bestelleingang zählt, setzt später `auftrag` um. `kalkulation` rundet bis `preise` Paket 4 selbst.
- Kalkulation Paket 4 (23.12.):
  - Teile gehen mit Herstellkosten ein, ohne Materialzuschlag; Verwaltung, Vertrieb, Gewinn und Skonto rechnet nur die oberste Baugruppe. Kaufteile sind Materialpositionen.
  - Rüsten zählt je Teil und Los der Baugruppe einmal, steckt ein Teil an mehreren Stellen, je Stelle. Separate Einmalkosten zählen je Teil einmal.
  - Teile mit freigeben: dieselben Rechte und Prüfungen wie einzeln; jedes Teil braucht Artikel und Index. Teile, die schon freigegeben sind, bleiben unberührt.
  - Ein verwendetes Teil lässt sich verwerfen, nicht löschen. Zeiten aus einem Kostenbaustein gelten als geschätzt.
- Belegdienst (23.12.):
  - Briefkopf und Texte pflegt ab Werk nur der Administrator (`druck.vorlage.aendern`). Ein neuer Mandant beginnt mit leerem Briefkopf.
  - Je Belegversion ein eigener Dateiname; derselbe Name mit anderem Inhalt wird abgelehnt. Der Text eines Kunden geht vor dem allgemeinen. Das Logo wird sofort gesichert, der übrige Briefkopf mit Strg+S.
  - **Fachkundig prüfen, vor dem ersten echten Beleg:** Pflichtangaben, Wortlaut der Texte, Aufbewahrungsfristen und ob die Ablage dafür genügt. OVT1 weist darauf hin.
- KA12 und A3 (23.12.):
  - Staffel: „ab Menge“ gilt einschließlich und für die ganze Menge des Loses. Dass eine größere Menge billiger wäre, sagt das System nicht.
  - Ein Lieferant je Kalkulation, gewählt bei der Losgröße; ist er bei anderen Mengen nicht der günstigste, steht das dabei.
  - Fehlte beim Vorschlag Gewicht oder Fläche, wird er wiederholt, sobald die Angabe da ist. Eine vollständige oder eigene Wahl ändert sich nie von selbst.
  - Zeiten aus einem Ähnlichteil zählen als geschätzt. Material kommt nur mit, wenn noch keines dasteht.
  - Sammeländerung: höchstens 200 Positionen; freigegebene und fremde bleiben stehen und werden genannt. „Nicht nötig“ zur Oberfläche gilt je Browser.
  - KA14 steht seit Welle 18 für jeden auf der Startseite, der Kalkulationen sieht.
- 11b Überführung (23.12.):
  - Einlesen (BP08) und Zuordnen (BP09) hat ab Werk nur der Administrator; beides ist in PFCG zuweisbar. Klären eines Konflikts verlangt `material.artikel.aendern`.
  - Bestandskunden legt der Import als Interessent an; „vollständige gleich aktiv anlegen“ ist ein bewusster Haken. Gleich ist dieselbe Buchungsnummer oder derselbe Name am selben Ort, alles Ähnliche ein Prüffall.
  - Die Rücknahme hebt nur die Zuordnung auf; ein beim Klären gesperrter Artikel bleibt gesperrt.
  - Ist der Partner einer Anfrage inzwischen als Stammsatz gesperrt, lassen sich keine weiteren Teile übernehmen; die Meldung nennt den Grund.
  - Strg+S in MM05 während des Auslesens: angelegt wird danach von selbst, außer ein vorbelegter Wert ist unsicher oder jemand schreibt weiter.
- A2 Anfragemappe (23.12.):
  - Rechte `kalkulation.anfrage.sehen` und `.aendern` (Konzept: anzeigen, pflegen); Vertrieb, Kalkulator und Arbeitsvorbereitung haben beide. „offen“ ist als Indexwert reserviert.
  - Die Kalkulation entsteht beim ersten Sichern der Position. Der Kunde steht fest, sobald Teile erfasst sind: Er gehört zum Schlüssel der Vorartikel.
  - Die Angebotsfrist meldet sich zwei Arbeitstage vorher; für neue Anfragen gibt es keine Aufgabe an die Kalkulation. `IAnfragemappe` und ein Ereignis „Anfrage kalkuliert“ kommen mit `angebot`.
- A5 Zeichnungen auslesen (23.12.):
  - Eine Zeichnung ohne Index wird nie von selbst „offen“; eine Taste genügt, ohne sie geht das Übernehmen nicht weiter. Bei einer eingefügten Liste ohne Index bleibt es beim Hinweis.
  - Der Eingang gehört dem, der hochlädt, auch der Administrator sieht ihn nicht. Drei Tage Frist, damit eine am Freitag begonnene Anfrage bis Montag hält.
  - Nummer und Index entscheiden, was ein Teil ist. Unsicher Gelesenes führt zwei Zeichnungen nie zusammen; ein STEP gehört zur Zeichnung mit gleichem Namen oder gleicher Nummer.
  - Was der Benutzer oder seine Liste eingetragen hat, ändert das Auslesen nicht; die Abweichung steht zur Wahl.
  - Gelernt wird beim Übernehmen, höchstens drei Sekunden je Datei; gelingt es nicht, gilt die Übernahme trotzdem. Schlüssel ist die Partnernummer, sonst der Name des Kunden.
- 8 Kalkulation Paket 3 (22.12.):
  - Zum Freigeben genügt ein Index in Arbeit; ein Vorartikel hat noch keinen freigegebenen. Der Kalkulator gibt Preise frei, nicht Zeichnungen.
  - Archivieren verhindert nur eine Version in Arbeit, Löschen jede Version. Freigegebene und abgelöste Versionen löscht niemand, auch nicht der Administrator.
  - Hinweis auf alte Materialpreise ab 90 Tagen, großer Abtrag ab 10 mm; beides fest im Programm (Abtrag pflegbar mit der Technologie Hobeln).
  - Zeit je Zuschnitt zählt die Zuschnitte der ersten Zuschnittposition. Aufgabe „Preis weitergeben“ verschwindet nach 30 Tagen von selbst.
  - `kalkulation.preisgrenze.sehen` haben Kalkulator und AV, der Vertrieb nicht.
- 11a Geschäftspartner (22.12.), auch Abweichungen vom Konzept; die fünf Punkte aus dessen Abschnitt 12 sind bestätigt:
  - Zusätzliche Rechte `partner.stamm.loeschen` (Löschen, Anonymisieren) und `partner.bedingung.aendern`, beide nur Administrator.
  - Steuerangaben, Buchungsnummern und Sperrgründe gehören zu den Konditionen; dass gesperrt ist, sieht jeder, der Partner sieht. Dokumente am Partner sieht nur, wer Konditionen sieht
    (Rahmenverträge nennen Preise); Packvorschriften für die AV brauchen später eine eigene Regel je Dokumentart. Telefon und E-Mail der Firma hängen am Feldrecht der Ansprechpartner.
  - Neue Kunden bekommen Zahlungs- und Lieferbedingung vorbelegt, Lieferanten nicht.
  - Eine Vorgabe gilt für den Kunden, eine Lieferadresse oder einen Artikel, nie für zwei davon. „Rezyklat erlaubt“ verlangt eine Quelle, Entfernen immer einen Grund. Fehlt die
    Lieferadresse und verlangt nur eine Adresse „kein Rezyklat“, ist das Ergebnis zulässig mit Hinweis.
  - Eine falsche Prüfziffer der USt-IdNr. wird abgelehnt (DE, AT, BE, DK, FI, IT, LU, PL; sonst nur der Aufbau).
  - Der Ablauf einer befristeten Sperre löst kein Ereignis aus. Eine Liefersperre erlaubt den Auftrag mit Warnung.
  - Aktive Partner werden nie gelöscht, auch ohne Belege. Anonymisieren gibt es erst an inaktiven Ansprechpartnern. Mindestrestlaufzeit („Kann“) ist nicht im Katalog.
  - Die Kundenfelder schlagen den **Kurznamen** vor: So heißen die Kunden in den vorhandenen Artikeln; der volle Firmenname ergäbe zur selben Zeichnung einen zweiten Artikel.
- Datenbankverbindungen (23.12.): Endpunkte mit zwei Verbindungen bekommen höchstens ein Drittel des Pools und warten bis zu 10 s, danach 503. Schreibende Anfragen wiederholt die
  Oberfläche nie selbst, auch wenn nichts gesichert wurde.
- 5b Fräsen (22.12.):
  - Schnittwerte, Fräserklassen, Neben- und Wechselzeiten sind Startwerte aus üblichen Bereichen, an keinem echten Teil geprüft. **Vor Angeboten mit ein paar nachkalkulierten Teilen
    abgleichen** (Kalibrierfaktor in CR02). Die Migration ersetzt nur Zeilen mit Herkunft „Richtwert“.
  - Alle Teile einer Aufspannung werden mit einem Werkzeug bearbeitet, bevor gewechselt wird; beide Aufspannungen haben gleich viele Teile.
  - Reicht die Leistung nicht, rechnet Fräsen mit kleinerem Vorschub weiter; Drehen warnt nur.
  - Werkstückwechsel: Vorgabe am Arbeitsplatz und Richtwert gelten je Zuschnitt, die Eingabe an der Aufspannung für alle Zuschnitte zusammen.
  - Innenkontur rechnet die Konturlänge statt der kürzeren Mittelpunktbahn, mehrere Umläufe außen alle mit der Bahn am Fertigmaß.
  - Die Vakuumplatte steht als L × B am Arbeitsplatz und zieht um, sobald Betriebsmittel Maße haben.
- 9 Dokumente (22.12.): siehe [Konzept](konzepte/dokumente.md), „Festlegungen“. Inhalte liegen in der Datenbank. Dokumente an der Kalkulation sieht nur, wer Kosten sieht (Hauptsitzung).
  Leitplanken F2, F3 und F14 können in „Absicherung“ jetzt Tests nennen (Änderung nur durch den Nutzer).
- 9a Aufgaben und Automatik (22.12.):
  - „Artikel freigeben“ entsteht nur, wenn einem Vorartikel **alles außer der Freigabe** vorliegt oder ein freigegebener Artikel einen Index in Arbeit hat; sonst erzeugte jede Anfrage
    eine Aufgabe. Mit `auftrag` enger fassen: erst, wenn ein Auftrag wartet.
  - Arbeitszeit 7 bis 15 Uhr ohne Pausen, je Mandant in SM36; Fristen nach Schichtmodell mit dem Werker-Terminal.
  - Ohne Rollen Meister, AV-Leitung, Vertriebsleitung und Geschäftsführung endet jede Eskalation beim Administrator. Sie fügt eine Rolle hinzu, die bisherige behält die Aufgabe.
  - Selbst erledigende Aufgaben lassen sich von Hand nur mit Begründung abschließen und kommen für denselben Anlass nicht wieder.
  - Neue Fristen gelten für neue Aufgaben; eine neue zuständige Rolle nimmt die offenen mit.
  - Die Herkunft steht im Benutzernamen `system (Automatik <Kennung>)`, nicht in eigener Spalte; nachrüsten geht ohne Datenverlust.
  - Anbindung über Vertrag statt Ereignis: ein Modul abonniert sein eigenes Ereignis nicht, und `vorgang` kennt kein höheres Modul.
- 7b Lange Listen (22.12.):
  - 100 Zeilen je Seite, höchstens 200 je Anfrage; blättern statt endlos nachladen, damit Seite und Adresse zusammenpassen und Drucken und Tastatur berechenbar bleiben.
  - Suche, Filter, Sortierung und Seite ersetzen den Verlaufseintrag: „Zurück“ führt aus der Liste heraus, nicht durch jeden Tastendruck.
  - Kleine Stämme (Arbeitsplätze, Werkstoffe, Betriebsmittel, Benutzer, Schemata, Einheiten) bleiben ungeteilt; Gründe stehen in `ListenendpunktTests`.
  - Sortieren nach einem verborgenen Feld ist verboten (403) statt still ignoriert: schon die Reihenfolge verriete die Preise.
  - `/api/system` bleibt unkomprimiert (Anmeldung, Sitzung, Benutzer; Angriff über die Länge komprimierter Antworten), alles andere nicht.
- 7a Update über die Oberfläche (22.12.):
  - Eigener Windows-Dienst statt Zeitgeber: er räumt nach einem Stromausfall vor den Hosts auf, meldet Fortschritt und Lebenszeichen.
  - Das Recht allein genügt nicht, der Benutzer muss Systemverwalter sein: ein Update betrifft alle Mandanten. Demobenutzer nie, ihre Passwörter sind bekannt.
  - Den Vorlauf zählt der Host; ohne Vorlauf sind es trotzdem 30 s, damit jeder offene Browser den Hinweis bekommt. Stand TW-ERP zum Termin still, verfällt
    das Update nach 5 Minuten, statt später zu überraschen.
  - Gesperrt wird die Oberfläche ab der Sicherung: spätere Eingaben gingen bei einem Rückfall verloren.
  - Der Betriebsdienst übernimmt eine Version für sich erst, wenn sie in Prod läuft (ohne Prod: in Dev).
  - Alle Releases sind bisher Vorabversionen; die Seite kennzeichnet sie, sperrt sie aber nicht für Prod (Konzept 4.3 kommt mit Paket 2).
- `einrichten` setzt seit 7a die Dateirechte der ganzen Installation (22.12.): Ordner unter `C:\` erben Änderungsrechte für jeden angemeldeten Benutzer, das betraf
  Programme, Datenbankdateien und Sicherungen. War die Wurzel offen, entfernt es außerdem unbenutzte Releases.
- Rückspielen leert vorher alle Schemas der Umgebungsrolle (22.12.): `pg_restore --clean` allein scheiterte, sobald die neue Version eine Tabelle angelegt hatte.

- R2 Fehler aus dem Praxisweg (22.12.):
  - Löschen geht in den ersten 24 Stunden, solange der Artikel nie zum Auftrag freigegeben, nicht erneut angefragt und nirgends verwendet ist. Das gilt auch für einen
    in MM01 angelegten Artikel, der dort gleich als freigegeben entsteht: ein Tippfehler soll keine Nummer für immer belegen. Danach nur Sperren oder Archivieren.
  - Abweichende Werte übernimmt, wer den Vorartikel berichtigen darf: der Erfasser, Kalkulation und Arbeitsvorbereitung. Andere im Vertrieb sehen sie nur.
    Gemeldet wird auch eine andere Bezeichnung; leere Angaben zählen nicht als Abweichung. Das Verfahren wechselt nur innerhalb der Artikelart (Nummernkreis).
  - Der Index lässt sich nicht berichtigen, ein anderer Stand ist ein neuer Index. Gesperrte Vorartikel berichtigt niemand, erst entsperren.
  - Zugeordnet wird ein Werkstoff nur, wenn die Angabe genau seine Nummer oder einen seiner Namen nennt; „C45 (1.0503)“ ist ein Vorschlag mit einem Klick. Ein
    Zustand (+QT, T6) zählt als Abweichung. Bei Baugruppen bleibt der Werkstoff freiwillig, der Text wird trotzdem gespeichert.
  - Ein gesperrter Werkstoff verhindert das Erfassen nicht mehr: der Text bleibt, zugeordnet wird er nicht.
  - Erfasser älterer Vorartikel kommt aus dem Änderungsprotokoll; ohne Eintrag berichtigen nur Kalkulation und Arbeitsvorbereitung.
- Automatisierung (Nutzer 22.12.2026): Regelbasierte Automatiken aus [automatisierung.md](konzepte/automatisierung.md) kommen mit dem Modul, das ihre
  Daten führt. **Lokale KI ist zurückgestellt** (Hardware fehlt); die Einträge, die sie brauchen, bleiben im Katalog, werden aber nicht
  eigens vorbereitet. Ist-Zeiten für Richtwerte nur je Arbeitsplatz und Arbeitsgang, ohne Personenbezug.
- 5a Detailkalkulation je Technologie (22.12.), auch Abweichungen vom Entwurf:
  - Bei genau einer Technologie am Arbeitsplatz steht sie nur im Titel; die Auswahlzeile erscheint erst bei mehreren, bei freier Wahl oder wenn das Detail nicht passt
    (der Entwurf zeigte alle, die unpassenden ausgegraut).
  - Drehen setzt den Bedienanteil des Arbeitsgangs nicht: 0,5 mit Stangenlader bliebe sonst nicht stehen und der Preis stiege beim Übernehmen.
  - Bestand: eine Gruppe bekommt die Technologie nur, wenn sie genau so heißt (z. B. „Drehen“); „Blech“ oder „Drehen CNC“ bleiben leer und zeigen „Technologie fehlt“.
  - „Sonstige“ (nur Zeitvorgabe) steht am Arbeitsplatz allein. Demo: Entgraten ist „Sonstige“, Fräsen 5-Achs kann auch Bohren.
  - Werkstoffgruppe und Schneidstoff sind Pflicht und bleiben leer, bis der Kalkulator wählt; rot werden sie erst, wenn ein Element sie braucht.
  - KA11 zeigt die Auswahl „Tabelle“ erst, wenn eine Technologie eigene Richtwerttabellen mitbringt (Drehen nutzt nur die Schnittwerte).
- N3 geführte Artikelanlage (22.12.), auch Abweichungen von Entwurf und Konzept:
  - Nach der Wahl zeigt der Schritt Werkstoff nur noch die gewählte Zeile, damit Sorte und Farbe gleich darunter stehen. Das Nummernfeld bei den Angaben entfällt (steht in der
    Vorschau). Kacheln im Raster 3 × 3 in der Größe der Startseite.
  - Bei Baugruppe, Handelsware und Hilfsstoff ist der Schritt Werkstoff freiwillig und bleibt sichtbar, mit dem Hinweis „einfach Weiter“; Pressplatte, Extrusionsprofil, Spritzgussteil,
    Granulat, Eigenmischung und Mahlgut bieten nur Kunststoffe an (Filter, keine Prüfung).
  - Sorten hängen am Werkstoff und ändern sich mit ihm (eine Version, ein Protokoll, Rechte wie Werkstoff ändern). Verwendete Sorten: Name fest, sperren statt löschen, und die Einordnung
    darf keinem Artikel widersprechen, der sie trägt.
  - Migration in allen Mandanten: jede Sorte, die ein Kunststoffartikel als Text trägt, wird Stammsatz; Neuware nur „REIN“, wenn alle Artikel damit Neuware sind. Artikel
    bleiben unverändert, auch ein als Neuware geführtes „Schwarz“; erst eine Änderung an Werkstoff, Sorte oder Kennzeichen wird geprüft.
  - Einordnung einer Kunststoffsorte (Regel des Nutzers): steht sie im Sortenstamm, gilt deren Kennzeichen; sonst ist REIN als eigenes Wort Neuware und alles andere Rezyklat.
    In MW02 ist der Haken „Neuware“ für „REIN“ vorbelegt und änderbar. MM01 legt keine Sorten an.
  - Ein zugekauftes Halbzeug oder Fertigteil aus Kunststoff ohne Sorte gilt weiter als Neuware (Sorte ist dort Kann); das Feld sagt es.
  - Dickentoleranz (± mm) und Kantenausführung gibt es laut Konzepttabelle nur am Standardzuschnitt, Vorgabe „sägerau“; für Platten kommt die Toleranz mit Plattenpressen.
  - Der Dublettenhinweis zählt gesperrte Artikel und Vorartikel mit, archivierte nicht; Profile unterscheidet zusätzlich das Metergewicht.
  - Vorartikel: Strg+S sichert zwischen, freigegeben wird erst im letzten Schritt; vorgewählt ist der jüngste Index in Arbeit, die Freigabe braucht dafür auch `material.index.freigeben`.
    Wer nicht freigeben darf, kommt aus MM05 weiter in den Artikel (MM02/MM03).
- N1/N2/A1 Nummernkreise, Artikelarten, Vorartikel (22.12.), auch Abweichungen von den Konzepten:
  - Umnummerierung nur im Demomandanten 900, einmalig beim ersten Start mit Demodaten und ohne Zurücksetzen: auch eigene Testartikel dort
    bekommen neue Nummern, die alte bleibt als Altnummer suchbar, das Protokoll nennt sie. In allen anderen Mandanten behält jeder Artikel
    seine Nummer. Dort setzt die Migration nur Art und Vorlage; „Teil“ wird Fertigteil ohne Vorlage und kann sie einmal nachtragen. Felder,
    die eine Vorlage heute verlangt und dem Bestand fehlen, dürfen beim Ändern weiter fehlen.
  - Ein Artikelkreis springt nicht hinter eine vorhandene Nummer in seinem Bereich, sondern überspringt belegte Nummern einzeln. Sonst
    würde eine handvergebene 59999999 den Kreis auf einen Schlag leeren. Aus demselben Grund zieht ein Import den Kreis nicht nach.
  - Das Import-Recht heißt `material.artikelnummer.vorgeben` (Leitplanke T11: drei Segmente). Es fehlt auch der Rolle Administrator
    (Merkmal `NurGezielt`) und wird über eine eigene Rolle vergeben.
  - Der Kreis der Kalkulationen bekommt keinen Bereich (Auftrag: bestehende Kreise laufen unverändert); in SNRO nachtragbar.
  - Erster Zeichnungsindex: ohne `material.index.freigeben` bleibt er „in Arbeit“. MM01 legt weiter freigegebene Artikel an; das Ereignis
    `ArtikelFreigegeben` entsteht nur beim Übergang aus dem Vorartikel.
  - Archivieren geht auch für freigegebene Artikel (Endpunkt), aber nur ohne Chargen und Belege; die Frist zählt ab der letzten Anfrage oder
    Änderung. MM05 öffnet, wer Vorartikel anlegen darf (Vertrieb, Kalkulator, AV); archivieren und die Frist ändern darf die AV.
  - Eine Charge darf dünner sein als die Nenndicke ihrer Platte (gehobelter Zuschnitt), nie dicker.
  - Nach N3 verschoben: Sortenstamm (die Regel „Sorte REIN = Neuware“ bleibt), Toleranz und Kantenausführung am Zuschnitt,
    Hersteller-Teilenummer. „Bestellter ≠ kalkulierter Index“ kommt mit Kalkulation Paket 3.
  - Der Knopf zum Aufheben einer Sperre heißt am Artikel „Entsperren“, weil „Freigeben“ jetzt die Freigabe des Vorartikels ist.

- G2 Kalkulationsseite (22.12.), auch Abweichungen vom Entwurf:
  - Nebeneinander stehen Arbeitsgänge und Schema erst ab 1.600 px Seitenbreite. Darunter (1280, 1500 px) nehmen die Arbeitsgänge die volle Breite, Schema und Staffel
    folgen darunter; der Preis bleibt im feststehenden Kopf sichtbar. Im Entwurf blieb es bei 1500 px nebeneinander, das war die Ursache des Überlaufs. Ohne Recht
    auf Kosten (schmalere Tabelle) steht die Staffel schon ab 1.000 px daneben.
  - Meldungen zum Sichern stehen auf dieser Seite im feststehenden Kopf statt über dem Formular: wer unten in der Tabelle sichert, sähe sie sonst nicht.
  - Tab läuft nur über Eingaben; Aufklappen, Detail und Entfernen haben Tasten (F2, F6, Strg+Entf) und bleiben mit Maus und Screenreader erreichbar. Pfeil ab
    öffnet im Feld Arbeitsplatz weiter die Auswahlliste (Baustein G1), Enter geht dort zur nächsten Zeile. Enter in der letzten Zeile führt zum Knopf „hinzufügen“.
  - Einfg fügt hinter der Zeile mit dem Fokus ein (Nummer dazwischen, „0015“), sonst am Ende. Entfernen fragt nur bei Zeilen mit Inhalt.
  - Beim Fremdarbeitsgang gelten Lieferzeit und Lieferant als sichtbare Nebenwerte, die Zeile klappt damit von selbst auf. Beträge unter „€“-Köpfen ohne €-Zeichen.
  - Die Kurzfassung des Rechenwegs („4 Arbeitsgänge · 55 min“, „4 Arbeitsgänge · 50 × 4,92 min“) bildet die Oberfläche aus dem Text des Rechenkerns; Rechenkern
    und Schnappschuss sind unverändert.
  - „Rüsten/Laufen teilen“ gilt für das ganze Schema. Geteilt rechnet gleich (Eigenschaftstest, Unterschied höchstens in der letzten Rechenstelle); stehen Teile in
    verschiedenen Zeilen, ist der Schalter gesperrt, weil Zusammenfassen das Schema ändern würde.
  - Stilllegen = Status „Abgelöst“ ohne Nachfolger, nur für aktive Schemata ohne Kalkulation und nicht für die Vorgabe (409 mit Grund); zurück über „Neue Version“.
  - Alte Protokolleinträge bleiben unverändert gespeichert; leere Felder neuer Kindzeilen blendet die Anzeige aus.

- G1 GUI-Rahmen (22.12.):
  - Kopfleiste: Ursache des toten Klicks ist UI5 selbst – die ShellBar meldet `onLogoClick` nur, wenn ein Bild im Logo-Platz liegt. Statt eines
    Ersatzbilds steht im Platz `startButton` ein eigener Link. Kein Tastenkürzel zur Startseite: Alt+Pos1 öffnet in Chrome, Edge und
    Firefox die Startseite des Browsers; es bleiben Tab (erstes Ziel), `/n` im Transaktionscode und die Pfadanzeige.
  - Pfadanzeige zeigt die Titel aus dem Manifest wörtlich („Artikel ändern MM02“ statt „Artikel MM02“ im Entwurf); dafür heißen MW02
    „Werkstoff ändern“, SU3 „Eigenes Profil“ und SCC4 „Mandanten“. Der Bereich ist der Modulname und kein Link (keine Bereichsseiten).
  - „Zuletzt bearbeitet“ = zuletzt geöffnete Objekte (auch nur angesehene), im Browser je Benutzer und Mandant als Art und Nummer. Die
    Bezeichnungen holt die Startseite aus den Listen des Servers: keine Tabelle, keine Migration, keine Bezeichnung bleibt nach dem Abmelden zurück,
    Rechte und Löschungen wirken sofort. Nachteil: je Browser eigene Liste, bei sehr großen Beständen besser ein eigener Endpunkt.
  - SM01 „Module“ ohne Recht (Version hilft jedem bei Rückfragen, die Daten kamen schon bisher mit `ich`); in der Startseite steht es nur bei dem, der Benutzer verwaltet.
  - Auswahlliste: Tab übernimmt den markierten Eintrag; ein unvollständig getippter Text verfällt beim Verlassen, bei Nummernfeldern bleibt er stehen
    und wird wie bisher am Feld gemeldet. Pos1/Ende springen bei offener Liste in der Liste, nicht im Text.
  - Löschen fragt jetzt überall, auch bei Schichtmodell, Gruppe, Kalendereintrag und Index in Arbeit (vorher sofort). Esc in MSC1/MSC2
    fragt nur bei Änderungen; die Leitplanke B4 bleibt unverändert.
  - Startfokus nicht auf der Startseite, nicht auf Touch, nicht in der Anzeige und nicht auf Felder unter dem Falz.

- R1 Funde der AV-Testrunde (22.12.):
  - Chargen: Das Konzept ließ Überbuchung bewusst zu (Kern-Datenmodell 4.2 Regel 4, „harte Prüfung mit dem Lager“); seit
    der Testrunde prüft schon die Charge, die Regel ist dort nachgeführt. „Nicht verwendet“ = Entstehung − Bezüge der
    Folgechargen in kg und in der Einheit der Charge; was ohne Folgecharge entnommen wurde, kennt erst `lager`. Bis 1 g
    über dem Rest gilt als Rundung und wird gekürzt. Vor R1 überbuchte Bezüge bleiben ohne Grund änderbar, solange sie
    nicht wachsen; ein eingetragener Grund lässt sich nicht löschen, solange die Charge überbucht ist. Eine schwerere
    Folgecharge ist nur ein Hinweis (Beschichtung, Einlegeteile), kein Verbot.
  - Suche: Leerzeichen zählen nirgends, ein Wort kann deshalb über eine Wortgrenze im selben Feld treffen („10c“ findet
    „Teil 10 C45“), nie über zwei Felder. „40 × 40“ bleibt ein Wort. Bei gleichem Kurznamen gewinnt der nicht gesperrte
    Werkstoff; gesichert wird immer die Nummer.
  - Zuschläge: Das Recht `kalkulation.zuschlaege.aendern` schützt die Satzübersteuerungen und bei gesicherten
    Kalkulationen den Wechsel von Schema oder Schemaversion (andere Zuschläge). Neue Kalkulationen dürfen jedes aktive
    Schema mit dessen freigegebenen Sätzen nehmen. Kopiert jemand ohne das Recht eine Kalkulation mit übersteuerten
    Sätzen, gelten die Schemasätze und eine Meldung nennt die Zeilen. Stundensätze am Arbeitsgang darf die AV
    übersteuern (Arbeitsgang, kein Zuschlag).
  - Rollen: Der Start gleicht nur mitgelieferte Rollen ab, eigene bleiben unberührt. Eigene Rollen, die Kalkulationen
    ändern dürfen (Kopien des Kalkulators), brauchen „Zuschläge und Gewinn ändern“ deshalb einmal von Hand (PFCG).
  - Ungesichert: verglichen wird mit dem geladenen Stand, zurückgeänderte Eingaben und reine Vorbelegungen (Vorlage,
    Vorschlagswerte) sind keine Änderung. Formulare sind gesperrt, bis der Satz geladen ist (frühe Eingaben überschrieb
    sonst die Antwort des Servers; Ursache eines zweiten Wacklers in SU01).

- Artikelanlage (21.12., Empfehlungen, nicht einzeln bestätigt): Kunden-Sachnummer ist bis `partner` ein Feld am Artikel; keine Unterkreise je Gruppe; beigestelltes Material über den Eigentümer am Bestand; Wechsel der Artikelart = neuer Artikel, alter gesperrt mit „ersetzt durch“. Demo-Umnummerierung einmalige Ausnahme von F13.
- Detailkalkulation je Technologie (21.12., Empfehlungen, nicht einzeln bestätigt): mehrere Technologien je Arbeitsplatz mit Haupttechnologie; Sägen und Plattenpressen vor Blech; Maschinen- und Personenzeit getrennt.
- Anfragebearbeitung (21.12.): Kunde am Vorartikel und an der Anfragemappe ist bis `partner` Freitext, Zuordnung zu Partnernummern einmalig über eine Zuordnungsliste. Zuschläge/Gewinn ändern, Löschen und Freigeben bleiben beim Kalkulator.
- Umgebungswahl (2f, 21.12.): Statt UI5 SegmentedButton zwei Segmente als Liste in einer `nav` „Umgebung“: die
  aktuelle Umgebung als markierter Text (`aria-current`), die andere als gewöhnlicher Link – eine Wahl ist ein
  Seitenwechsel, Tastatur und Screenreader verhalten sich wie bei jedem Link. Der Link führt auf die Startadresse der
  anderen Umgebung (deren Anmeldeseite) ohne Abfrage oder Anker, nichts wird mitgegeben. Eine ungültige
  `Umgebung:Partner:Adresse` verhindert den Start (wie eine unbekannte Kennung). `twerp-betrieb` überschreibt eine
  vorhandene Partnerangabe nie (Server mit HTTPS-Adressen von Hand). Der Host liest die Angabe nur beim Start: Dev
  wird nach dem Nachtragen neu gestartet, Prod aus einem Dev-Ablauf nie (Hinweis; Prod übernimmt beim nächsten
  Neustart bzw. Update). Bestehende Installationen bis 2026.12.2: das alte Werkzeug kennt den Partner nicht, also
  nach dem Update einmal das neue `einrichten --umgebung prod` (siehe BETRIEB.md). Mit eigenem Umgebungsnamen zeigt
  der Dev-Hinweis diesen statt „Entwicklung“.

- Anmeldeseite Variante A (2g, 21.12.), Abweichungen vom Entwurf: Der Hinweis „Entwicklung · Version …“ in der
  Kopfleiste bleibt (Vorgabe), in Dev steht die Version damit in Kopfleiste und Fußzeile der Karte. Das Badge zeigt
  sich bei jeder Umgebung prod/dev, auch ohne Partnerumgebung (Verwechslungsschutz), ohne Umgebung (Entwicklung am
  Arbeitsplatz) fehlt es. Der Fehlertext behält die Server-Meldung („… falsch, oder das Konto ist gesperrt bzw.
  deaktiviert.“, gleich für falschen Namen und falsches Passwort) und ergänzt Umgebung und „Passwort neu eingeben“;
  Restzeit einer Sperre bleibt offen (Backend unverändert). Mandant `maxlength` 10 statt 3 (Nummer bis 10 Zeichen).
  Hilfetext der Umgebungswahl „Jede Umgebung hat eigene Benutzer, Passwörter und Daten.“ (passt in eine Zeile).
  „Dunkle Darstellung“ bleibt an ihrer Stelle in der ShellBar (UI5-Inhaltsbereich), nicht ganz rechts. Offen aus dem
  Gutachten: „Anzeigen“ auch in der Ersteinrichtung, Dev-Favicon-Farbe aus `--warning`, `tw-input-short` in MM01/
  Charge (gleiche Breitenfrage wie beim Mandanten, jetzt per `Field short` lösbar).

- Betriebsmittel und Energie (Paket B2, 21.12.): Leistung ist eine eigene Dimension im Kern (W, kW; Produkt mit der Zeit
  über `Leistungsrechnung.Energie`, F7), sonst stünde die Einheitenrechnung im Modul. Der Arbeitsplatz eines
  Betriebsmittels ist als Nummer gespeichert (gleiches Schema, lesbares Protokoll), ein Arbeitsplatz mit zugeordneten
  Betriebsmitteln ist nicht löschbar (409). Nur eine feste Zuordnung statt einer Liste „passt auf“. Status verfügbar/
  in Wartung/extern/gesperrt/ausgemustert; Frist als ein Datum, „bald fällig“ 30 Tage vorher; Überfälliges
  bleibt einsetzbar mit Warnung (Prüfmittel nicht, sie liegen seit Welle 17 im Modul `pruefmittel`). Kunde bis `partner` als
  freier Text (z. B. „Demokunde 10001“), bei „Eigen“ geleert. Standmenge in Anzahl, Zeit oder Länge. Energiebedarf je
  Energieart eine Zeile mit einer Einheit; Betrieb leer = Anschlussleistung (vorsichtig), Bereitschaft leer = 0.
  Druckluft als kWh Verdichterleistung mit Preis je kWh (samt Verlusten). Energiepreise nutzen den Kernel-`Preis`
  (Betrag je Preismenge in kWh oder Wh); Rechte `stammdaten.sehen/aendern`, der Preis selbst Feldrecht `saetze.sehen`
  (Pflege ohne es → 403, damit niemand Preise blind überschreibt). Energieart eines Preises ist nach dem Anlegen fest.
  `ArbeitsplatzInfo.StundensatzEuro` bleibt Maschine + Lohn; die Kalkulation nutzt die Energie noch nicht (Auftrag).
  Keine eigene Kachel für OP4E (Link aus CR02, T-Code), damit das Launchpad nicht scrollt.
- Kern-Datenmodell nach `docs/konzepte/kern-datenmodell.md` (Fable, 21.12.): Mengen im Kern, neues Modul `material` (Werkstoff, Halbzeugform, Artikel-Minimum, Charge/Genealogie, Zeugnis), Betriebsmittel und Energie in Fertigungsplanung (seit 2d: `ressourcen`). Vom Nutzer bestätigt (21.12.): direkt rückgeführter Anguss zählt als Rezyklat; kg von Platten/Zuschnitten berechnet aus Maß und Dichte; Chargenpflicht Metall nur wenn gefordert (Schalter je Artikel).
- Benutzerverwaltung nach Konzept `docs/konzepte/benutzerverwaltung.md` (Fable, 21.12.): Cookie-Sitzung mit SameSite=Strict, CSRF-Schutz über Pflichtkopf `X-TW-Anfrage` + `Sec-Fetch-Site` statt Antiforgery-Token (gleichwertig für eine SPA im Firmennetz). Demobenutzer mit bekannten Passwörtern nur im Demomandanten; bei Serverinstallation Demobenutzer sperren bzw. Passwortwechsel erzwingen.
- Kapazität je Tag = Schichtstunden ohne Pausen × Plätze × Nutzungsgrad, kaufmännisch auf 2 Stellen; Wochen summieren die gerundeten Tage.
- Schicht über Mitternacht zählt zum Beginntag. Arbeitsplatznummer nach dem Anlegen nicht änderbar.
- Gruppen und Schichtmodelle pflegt die Transaktion OP4A, den Betriebskalender SCAL.
- Kalkulation → Fertigungsplanung nur über Contracts (fachlicher Schlüssel Arbeitsplatznummer, kein Fremdschlüssel).
  Stammsatz = Maschine + Lohn; „bestehender“ AG = gleiche AG-Nummer und gleicher Arbeitsplatz in der bisherigen
  Fassung. Gesperrte Plätze bleiben in bestehenden Kalkulationen gültig; Kopie („Als Vorlage“) prüft wie neu.
- Kalkulationsschema (Paket 2, 21.12.): Die Kalkulation speichert nur Übersteuerungen (`saetze`), die Herkunft
  „aus dem Schema/übersteuert“ folgt daraus; ein Satz gleich dem Schemasatz entfernt die Übersteuerung. Rüsten und
  Laufen bleiben als Gesamtkostenart neben ihren Teilen bestehen, damit STANDARD bitgleich zu Paket 1 rechnet.
  Entwürfe prüfen beim Sichern nur formal (Kennung, Längen, Zeilenzahl), fachlich erst beim Aktivieren; die Probe
  zeigt die Meldungen sofort. „Gültig ab“ setzt das Aktivieren (leer = heute) und ist Information, keine
  Stichtagsrechnung. Rollen Materialkosten/Selbstkosten sind optional. Festbeträge sind über `saetze` übersteuerbar
  (Wert = Betrag €). STANDARD 1 legt der Start bzw. der erste Zugriff je Mandant an (Startaufgabe wie M4, kein SQL über
  Schemas). Gesicherte Kalkulationen dürfen bei ihrer abgelösten Version bleiben; neue nur aktive Versionen; Vorlagen
  springen auf die aktive Version derselben Kennung. Ohne `details.sehen` fehlen Sätze, Schemabezug am Auftrag und
  Schnappschussdetails (Feldfilter „schema“); die Liste zeigt das Schema als `kalkulationsschema`.
- Rechenkern (Paket 1, 21.12.): Regelwerk 1 bleibt eingefroren (`Regelwerk1`) nur für Schnappschüsse und das Lesen
  von Altbestand ohne Schnappschuss; die Startaufgabe `AltbestandSchnappschuesse` schreibt sie einmalig (Schalter
  `Kalkulation:AltbestandBeimStart`, in Tests aus), die Version der Kalkulation bleibt dabei unverändert. Migrierte
  Arbeitsgänge tragen „Satz ungeteilt“ (ganzer Satz als Maschinensatz) bis „Nach Stamm aufteilen“. Einmalkosten nur
  als Betrag; Zuschlag auf separat ausgewiesene Einmalkosten neu 10 %, migriert 0 %. Vorgaben je Einmalkostenart in
  `Einmalkostenvorgaben` (Werkzeug/Vorrichtung separat, Programmierung/Erstmuster/Sonstiges umlegen). Energie-Stichtag
  ist das Anlagedatum der Kalkulation (bis Versionen). Mindestpreis je Los und Fremdarbeitsgang (A6). Die Liste zeigt
  Preis je PE, PE und Positionswert; ohne `details.sehen` fehlen HK, alle Sätze, Beträge der Einmalkosten und
  Fremdpreise, Arbeitsplatz und Bezeichnung bleiben sichtbar. MEK wird ohne feste Nachkommastellen gespeichert
  (Kleinteile 0,1227… € je Stück).
- Kalkulationsnummer: fortlaufend je Mandant ab 1; KA01 startet leer mit Standardzuschlägen 8/10/9/6/12/2 %.
- Chargen (Paket B1, 21.12.): Herkunft folgt aus der Stufe (Zukauf = Zugang, Mahlgut = Mahlgut, sonst Produktion);
  Status nur frei/gesperrt, gesperrt braucht einen Grund, die Sperre vererbt sich nicht (Nachfahren zeigen „gesperrte
  Vorfahren“). Neue Chargen nur für Artikel mit Schalter „Chargenpflichtig“; Chargennummer leer = Vorschlag JJ-NNNNNN.
  Masse von Hand nur, wenn Maß, Dichte und Umrechnung fehlen. Rezyklat-Kennzeichen bleibt am Artikel (derselbe
  Werkstoff gibt es als Neuware und als Rezyklat); Sorte mit „REIN“ muss Neuware sein. Zukauf eines Rezyklat-Artikels
  ohne Lieferantenangabe zählt 100 % (vorsichtig). „Kein Rezyklat“ sperrt auch eine Rezyklat-Sorte mit 0 % (Kennzeichen
  genügt). Mit Chargen sind Basiseinheit und Kennzeichen Neuware (bei Chargen mit Anteil) fest; Artikel mit Chargen
  nicht löschbar. Zeugnisse der Vorfahren erscheinen an jeder Charge (Recht `material.charge.sehen`). Der Abnehmer ist
  ein Parameter-record statt einer Schnittstelle (jede Schnittstelle in Contracts braucht eine Implementierung im
  Modul); `material.rezyklat.freigeben` kommt erst mit einem Endpunkt, der es braucht. Kachel nur „Chargen“ (MSC3);
  MB56 über Liste, Charge und T-Code, weil eine siebte Material-Kachel das Launchpad auf 1707 × 960 scrollen ließe.
- Plattform-Nachträge (2c, 21.12.): Nummernkreise heißen `<modul>.<objekt>`; eine Nummer wird in einer eigenen kurzen
  Anweisung vergeben, scheitert das spätere Speichern, bleibt eine Lücke („lückenarm“, nicht lückenlos – für
  Rechnungsnummern später eine Variante in der Belegtransaktion). Jahr = lokales Jahr des Servers. Der erste Zug je
  Mandant/Kreis/Jahr startet bei der höchsten vorhandenen Nummer (bestehende Nummern bleiben gültig); eine von Hand
  vergebene Chargennummer im Kreisformat zieht den Kreis nach, belegte Nummern überspringt die automatische Vergabe,
  bei Kalkulationen zieht ein Eindeutigkeitsfehler den Kreis auf den Bestand. Demodaten zurücksetzen löscht die
  Kreise des Mandanten. Mandantenfilter streng: Abfrage ohne Mandant wirft. Ereignisse: ein Zusteller je Datenbank
  genügt, `FOR UPDATE SKIP LOCKED` und Eingangsbuch machen mehrere Hosts dennoch sicher; zugestellte Zeilen werden
  nach 7 Tagen, Eingangszeilen nach 30 Tagen gelöscht; Behandler einer Zeile werden nacheinander je in eigenem Scope
  gerufen, ein Fehler lässt die ganze Zeile offen (erfolgreiche überspringen beim nächsten Versuch per Eingangsbuch).
  Erstes Ereignis ist die Indexfreigabe (Änderungsdienst F6), Abonnenten erst mit Auftrag/Arbeitsplan; ein
  Testbehandler nur in Tests. Schicht „Technologie“ referenziert niemand (nur Erweiterungspunkte); innerhalb einer
  Schicht nur Stammdaten und Abwicklung. Kalkulation = Vorgaben, Material und Fertigungsplanung = Stammdaten;
  `Nutzt` ordnet die Module (Fertigungsplanung vor Kalkulation – Migrationen, Demodaten, Liste „Installierte Module“).
  Feldrechte modulübergreifend über `[Feldrecht]` am Vertragsfeld (typbasiert) statt Namensvereinigung aller Module
  (Namenskollisionen, Datenverlust bei PUT); auch `ArbeitsgangAbgleich.StammsatzEuro` der Kalkulation trägt das
  Feldrecht der Fertigungsplanung. Betriebskalender = Montag bis Freitag ohne Kalendertage (Feiertag, Betriebsurlaub);
  Schichtmodelle bleiben je Arbeitsplatz. Vorgangstypen: alle Module leer.
- Umbenennung `fertigungsplanung` → `ressourcen` (2d, 21.12.): frühere Kennungen stehen im Manifest
  (`FruehereKennungen`) und dürfen nie wieder vergeben werden; der Umzug läuft beim Migrieren (Host-Start in Dev und
  `migrieren` über `twerp-betrieb`), ohne eigenen Befehl. Gibt es altes und neues Schema zugleich, bricht der Start ab
  statt zu raten. Die alten Migrationsdateien tragen jetzt das Schema `ressourcen` (nur der Name, Ids gleich); neue
  Installationen legen direkt `ressourcen` an. Rechte werden in allen Rollen umgeschrieben (mitgelieferte ohnehin aus
  dem Manifest), ohne Eintrag im Änderungsprotokoll (Start ist keine Benutzeränderung), mit Logzeile. Frühere
  Rollenänderungen in `benutzer.aenderung` bleiben wörtlich mit den alten Schlüsseln (Verlauf). Die Route heißt
  `/api/ressourcen` (keine Umleitung von `/api/fertigungsplanung`: nur die eigene Oberfläche nutzt die API;
  Direktlinks `#/t/<Code>` bleiben). Launchpad-Gruppe heißt „Ressourcen“ statt „Arbeitsvorbereitung“; die
  Leitplanke F13 nennt nur den umbenannten Test (`RessourcenDatenbankTests`), die Regel selbst ist unverändert.

- Welle 6, Firmendaten (23.12.): Sitz in Deutschland, danach werden Postleitzahl, USt-IdNr. und Register geprüft; andere Rechtsformen laufen unter „Sonstige“ (nur Name und Anschrift Pflicht). Vorsitz des Aufsichtsrats ist
  bei der AG Pflicht, bei der GmbH wahlweise. „Gutschrift“ ist die Korrektur einer eigenen Rechnung. Bank und AGB sind Empfehlungen; die Steuernummer steht nur ohne USt-IdNr. auf dem Beleg. Bedingte Fälle
  (innergemeinschaftlich, Kleinbetrag, Kleinunternehmer) entscheidet das Rechnungsmodul. Eine Entwicklungsumgebung ohne Kennung druckt Demobelege. Bei der W-IdNr. ist nur der Aufbau geprüft. Fehlende Kanten sind ein Hinweis.
- Welle 6, Preise (23.12.): Bei mehreren Sorten, Farben oder Oberflächen fragt die Auskunft, sie wählt nie selbst; gibt es dieselbe Platte als Neuware und Rezyklat, nimmt sie Neuware und sagt es. Zwischenstärken sind immer
  gehobelt; über 10 mm Abtrag Warnung, keine Sperre. Die Regel eines Kunden geht jeder allgemeinen vor, 0 heißt ausgenommen. Zuschläge nur in Euro, sonst Hinweis. Bei Warenwert 0 wird nicht aufgefüllt. Teuerungszuschlag
  nicht für kalkulierte Teile; Zuschnitt- und Hobelpauschale nur zu Preisen der Preisgruppe. Der Mengenhinweis steht vor Zuschlägen und Mindestauftragswert, entfällt, wenn der Vorteil dadurch verschwindet, und prüft bei
  „Pauschale“ nur den Beginn jeder Stufe (kann fehlen, ist aber nie falsch). Ob er erscheint, lässt ohne Konditionenrecht auf den Mindestauftragswert schließen; der Betrag bleibt verborgen.
- Welle 6, Angebot (23.12.): Ein Angebot entsteht nur aus einer Anfrage, ein zweites nur nach Rückfrage. Alle Mengen einer Position haben dieselbe Preiseinheit: die kleinste, bei der das Runden in jeder Zeile unter 0,05 % bleibt,
  nie größer als die größte Menge. Bei neuer Kalkulationsversion wirkt ein Nachlass in % auf den neuen Preis, ein Preis von Hand bleibt. Nicht kalkulierte Mengen bekommen keinen geschätzten Preis und halten das Ausgeben
  an. Nicht machbare Positionen stehen als Text, der Grund bleibt intern. Endbetrag nur mit Schalter im Steuerfall „Inland“. Stammsatzsperre hält an, Auftragssperre warnt. Ohne `druck` oder `dms` gibt es ein Angebot ohne PDF.
  Beim Werkstoff gilt der Text der Zeichnung, die Nummer kommt nur bei genauer Nennung dazu. Baugruppen brauchen keinen Werkstoff, freie Positionen ohne Zeichnung nichts.
- Welle 6, Artikeldubletten (23.12.): Vertauschte Länge und Breite ist nur wahrscheinlich gleich (Walz- oder Pressrichtung), ebenso andere Trennzeichen in der Hersteller-Teilenummer; eine abweichende eigene Dichte macht keinen
  anderen Artikel. Der Grund gilt für die gesehenen Treffer, bei einem neuen fragt der Server noch einmal. Alte Dubletten halten Änderungen an anderen Feldern nicht auf. Archivierte warnen nur; höchstens fünf Treffer je
  Artikel. MM07 ersetzt nur innerhalb der Artikelart und nie einen freigegebenen durch einen nicht freigegebenen. Mitgenommene Eingaben leben, solange die Seite offen ist.
- „Kein Rezyklat“ (23.12.): Der Hinweis erscheint nur bei Kunststoff. Am Beleg entfällt er, sobald der Artikel einen anderen Werkstoff aus dem Stamm hat, sonst bleibt er zur Vorsicht stehen; im Angebot steht er nur, wenn eine
  Position erkennbar aus Kunststoff ist. Die Prüfung von Charge und Artikel (F11) ist unverändert.

## Erledigt

- Linux-Server: eigene Domain auch mit Cloudflare (Release v2027.1.4). Für Anwender:
  - **Umstellen ging nicht:** Mit Cloudflare und einigen anderen DNS-Anbietern endete `twerp-betrieb zertifikat` mit „kennt den DNS-Anbieter nicht“. Jetzt geht es.
  - **Zu tun:** Dev und Prod aktualisieren, dann den Befehl wiederholen ([BETRIEB.md](BETRIEB.md#auf-einem-linux-server), Abschnitt 3b). Ohne eigene Domain ist nichts zu tun.
  - **Neu:** Das Programm dafür lädt der Server von github.com und prüft es. Die Maschine muss github.com also erreichen, wie für Updates.
- 2027-01-01 Release v2027.1.3. Zu tun ist nach dem Update nichts. Neu ist nur der folgende Abschnitt für Server mit eigener Domain.
- Linux-Server: öffentliches Zertifikat für die eigene Domain (Release v2027.1.3). Für Anwender:
  - **Wer eine Internet-Domain hat**, muss auf den Geräten kein Zertifikat mehr installieren. TW-ERP bleibt dabei nur im eigenen Netz erreichbar.
  - **Umstellen:** mit `twerp-betrieb zertifikat`, auch auf einem laufenden Server; Schritt für Schritt in [BETRIEB.md](BETRIEB.md#auf-einem-linux-server), Abschnitt 3b. Ohne Domain bleibt alles, wie es ist.
  - **Neuer Name:** Danach melden sich alle neu an, und Tablets mit Gerätekopplung koppeln Sie neu.
  - **Verlängert wird von selbst.** Klappt das nicht, warnt TW-ERP Systemverwalter in `SPAM` und mit einem Streifen, rund drei Wochen vor dem Ablauf.
  - **Volle Platte oder geschlossenes Fenster:** `twerp-betrieb` stellt jetzt auch dann den vorigen Stand her, bei Updates genauso wie beim Zertifikat.
- 2027-01-01 Release v2027.1.2. Die folgenden Abschnitte mit „Release v2027.1.2“ gehören dazu. Für Anwender, zuerst zu tun:
  - **Rollen vergeben (`SU01`, Administrator):** Neu sind „Qualität“ und „Werkzeugverwalter“. Eigenen Rollen geben Sie in `PFCG` die neuen Rechte; mitgelieferte haben sie schon.
  - **Material mit Chargenpflicht (Arbeitsvorbereitung):** in `MSC1` anlegen und bekleben, siehe „Material am Gerät“. Bei schon laufender Fertigung haben Sie dafür 90 Tage Zeit.
  - **Regeln ansehen:** `OQM1` (Qualität), `OWZ1` (Werkzeuge), `OPM1` (Prüfmittel) und `SM36` (Empfänger und Fristen). Alles ist vorbelegt.
  - Der Rest hat Zeit: Magazinplätze je Maschine in `WZ27`, laufende Rahmenverträge in `VA41`.
- Material am Gerät und Herkunft (Release v2027.1.2). Für Anwender:
  - **Was ist nach dem Update zu tun?**
    - **Material bekleben (Arbeitsvorbereitung):** Material mit Chargenpflicht braucht vor der ersten Stückmeldung eine Charge. Legen Sie vorhandenes in `MSC1` an und kleben Sie den Aufkleber an.
    - **Frist:** Gibt es schon Fertigungsaufträge, läuft 90 Tage ab dem Update alles weiter wie bisher. Bis wann, steht in `CO05` und `OCO1`. Dort lässt sich die Frist auch ändern.
    - **Etiketten:** 100 × 50 mm für die Aufkleber, für Sperrkarten am besten rote mit 100 × 150 mm.
  - **Material scannen (`CO11`):** Nach der Karte den Aufkleber am Material scannen. Falsches, gesperrtes oder zu kleines Material weist das Gerät mit Grund ab.
  - **Rest zurück:** Maß eintragen, Aufkleber drucken. Der Rest behält Schmelze und Zeugnis.
  - **Charge wechseln mitten im Auftrag:** Das Gerät fragt, wie viele Teile schon aus der alten sind. So stimmt die Herkunft für alle Teile.
  - **Rückverfolgung (`MB56`):** Zu jeder Charge steht da, in welchen Aufträgen sie steckt, und zu jedem Fertigungslos, woraus es besteht.
  - **Neue Zeichnung mitten im Auftrag:** Das Programm fragt, ob umgestellt wird. Danach gilt nur noch die neue Karte.
  - **Gesperrte Charge:** Sie hält jeden Auftrag an, in dem sie steckt. Dazu gibt es die Sperrkarte.
- Werkzeuge verwalten und rüsten (Release v2027.1.2). Für Anwender:
  - **Was ist nach dem Update zu tun?**
    - **Werkzeuge übernehmen (Werkzeugverwalter):** Legen Sie in `OWZ1` Schränke und Fächer an und fügen Sie dann in `WZ05` Ihre Tabelle mit „Tabelle einfügen“ ein. Ohne die Rolle sieht nur die Verwaltung, was nachzubestellen ist.
    - **Magazinplätze:** Tragen Sie in `WZ27` je Maschine ein, wie viele Plätze das Magazin hat.
  - **Bestand (`WZ05`, `WZ31`):** Entnehmen, zurückgeben, Bruch und Verschleiß melden, auch per Scan. Der Verbrauch steht am Auftrag. `WZ51` zeigt je Lieferant, was nachzubestellen ist.
  - **Komplettwerkzeuge und Werkzeuglisten (`WZ12`, `WZ22`):** Halter mit Schneide und Sollmaßen, und welche Werkzeuge ein Teil braucht.
  - **Rüsten (`WZ25`):** Karte scannen, und das Programm zeigt, welche Werkzeuge im Magazin fehlen oder für den Auftrag nicht mehr reichen.
- Welle 22, Qualität: Befunde und Reklamationen (Release v2027.1.2). Für Anwender:
  - **Was ist nach dem Update zu tun?**
    - **Rolle „Qualität“ vergeben (`SU01`, Administrator):** Wer sie hat, erteilt Sonderfreigaben und führt Reklamationen. Bis dahin landen diese Aufgaben erst nach Ablauf der Frist beim Administrator.
    - **Regeln ansehen (`OQM1`):** Antwortfrist, Prüfung der Wirkung und ob eine Person allein freigeben darf. In einem kleinen Betrieb schalten Sie das ein.
    - **Gründe für Ausschuss, Nacharbeit und Störung** pflegen Sie jetzt in `OQM1` statt in `OCO1`. Ihre eigenen sind noch da.
    - **Eigene Rollen:** Geben Sie ihnen in `PFCG` die neuen Rechte der Qualität. Mitgelieferte Rollen haben sie schon.
  - **Rückmelden (`CO11`) bleibt, wie es ist.** Aus Ausschuss und Nacharbeit entsteht von selbst ein Befund. Nur bei „Unklar“ bekommt der Meister eine Aufgabe.
  - **Befund melden (`QM01`):** Karte scannen, antippen, was nicht in Ordnung ist, „Melden“. Das geht auch ohne Auftrag, etwa für Teile im Lager.
  - **Entscheiden (`QM02`):** In Ordnung, Nacharbeit, Ausschuss oder Sonderfreigabe, auch für einen Teil der Stücke. Die Mengen im Fertigungsauftrag stimmen danach von selbst.
  - **Sperren:** Auftrag anhalten oder Charge sperren, mit Sperrkarte zum Ausdrucken. Freigeben geht an derselben Stelle.
  - **Reklamationen:** vom Kunden, an den Lieferanten oder im Haus, mit Maßnahmen, Fristen und 8D-Bericht als PDF. Das Programm erinnert an die Antwort und daran, ob eine Maßnahme gewirkt hat.
  - **Alles auf einen Blick (`QM05`):** Befunde, Reklamationen und Maßnahmen mit Suche und Filtern. Kunden und Kosten sieht nur, wer darf.
  - **Startseite:** „Geschäftspartner“ steht jetzt zusammen mit dem Material unter „Material und Partner“.
- Arbeitstag aller Rollen (Release v2027.1.2). Für Anwender:
  - **Fertigungsauftrag ändern (`CO02`), Material:** Zu jedem Material lässt sich jetzt der Artikel wählen. Werkstoff und Maße füllen sich selbst. Bisher hatte von Hand ergänztes Material keinen
    Artikel, und am Gerät wurde die richtige Charge abgewiesen. Fehlt der Artikel an einem laufenden Auftrag, tragen Sie ihn nach; danach genügt der Scan.
  - **Gegenvorschlag:** Er braucht einen anderen Tag als den gefragten. Ein schneller Klick schickt den Wunschtermin nicht mehr als Gegenvorschlag zurück.
  - **Auftrag (`VA02`):** Steht noch ein Terminvorschlag offen, nennt der Knopf den Tag, den er zusagt. Bei einem Gegenvorschlag steht für den Vertrieb da, was mit dem Kunden zu klären ist.
    „Noch nicht bestätigt“ nennt auch auf einer länger offenen Seite den heutigen Stand.
  - **Meine Aufgaben (`SBWP`):** Störungen stehen vorn, auch wenn der Auftrag erst später fertig sein muss. Ein Klick irgendwo in die Zeile klappt sie auf; an Rückfragen heißt der Knopf „Ansehen“.
  - **Startseite:** Prüfmittelbeauftragte finden „Prüfmittel ausgeben“ und „ans Labor“ unter „Häufig“.

- Welle 21, Rückfragen zwischen Abteilungen (Release v2027.1.2). Für Anwender:
  - **Was ist nach dem Update zu tun?**
    - **Nichts einzurichten.** Empfänger und Fristen sind vorbelegt und lassen sich in `SM36` ändern.
    - **Eigene Rollen (Administrator):** Geben Sie ihnen in `PFCG` die Rechte „Rückfragen sehen“ und „Rückfragen stellen“. Mitgelieferte Rollen haben sie schon.
  - **Fragen statt anrufen:** An Auftrag, Angebot, Kalkulation und Fertigungsauftrag gibt es die Karte „Rückfragen“, an der Anfrageposition den Befehl „Technische Klärung“. Typ antippen, schreiben, senden. Wer
    zuständig ist und bis wann, steht schon fest. Die Antwort kommt von selbst zu Ihnen zurück, unter „Meine Aufgaben“ (`SBWP`) und am Objekt.
  - **Termin vorziehen:** Der Vertrieb nennt den Wunschtermin, die Arbeitsvorbereitung antwortet mit einem Klick: zugesagt, Gegenvorschlag oder abgelehnt. Am Auftrag steht dann „Zugesagt zum …“ oder
    „Gegenvorschlag: …“; „Übernehmen“ trägt den Termin ein, Sie prüfen und bestätigen. Entscheiden kann nur, wer Termine zusagen darf, auch bei Vertretung.
  - **Frage aus der Werkstatt (`CO11`):** „Frage“ antippen, Stichwort antippen, fertig. Die Zeichnung hängt von selbst daran. Die Antwort steht beim nächsten Scan auf der Karte.
  - **Verzögerung melden:** Die Arbeitsvorbereitung sagt dem Vertrieb am Fertigungsauftrag Bescheid, mit dem neuen Termin.
  - **Aufgabe anlegen:** In `SBWP` oder am Objekt, für sich selbst, eine Person oder eine Rolle.
  - **Abwesenheit:** In `SBWP` Zeitraum und Vertreter eintragen. Ihre Aufgaben stehen dann auch dort; mehr Rechte bekommt der Vertreter dadurch nicht.

- Testrunde aller Rollen (Release v2027.1.2). Für Anwender:
  - **Rückmelden (`CO11`), Unterbrechen und Störung:** Haben Sie schon Stück eingetippt, steht jetzt da, was noch nicht gemeldet ist. Ein Druck auf „Als Teilmenge melden“ genügt. Bisher gingen diese Zahlen verloren.
  - **Rückmelden, Scannen:** Der Scan zählt auch direkt nach der Wahl des Arbeitsplatzes. Die Nummer mit Arbeitsgang, z. B. „4000001/0020“, lässt sich eintippen und öffnet genau diesen Arbeitsgang.
  - **Rest zurück:** „0,4“ statt „400“ nimmt das Programm nicht mehr an, sondern nennt die Länge in Millimetern.
  - **Kalibrieren (`PM11`):** Messwerte ab 1.000 lassen sich eintragen, etwa bei Maßstäben, Druck oder Drehmoment.
  - **Werkzeuge (`WZ25`, `WZ31`):** Länge und Radius mit Punkt statt Komma weist das Programm ab und zeigt die richtige Schreibweise. Ist mehr Rest eingetragen, als eine neue Schneide hat, fragt es nach.
  - **Überfällige Fertigungsaufträge:** Ist der Endtermin vorbei und der Auftrag nicht fertig, steht in `CO05` und im Arbeitsvorrat von `CO11` rot „überfällig“. In `CO05` zeigt ein Schalter nur diese, die Kachel
    auf der Startseite nennt Meister und Arbeitsvorbereitung die Zahl.
  - **Rückmelden, nächste Karte:** Scannen Sie die nächste Karte, bevor getippte Mengen gemeldet sind, steht dort, was liegen blieb. „Zurück zum Auftrag“ holt die Zahlen wieder ins Feld.
  - **Schnell hintereinander scannen:** Beim Rückmelden und in `PM11` ging manchmal das erste Zeichen des zweiten Codes verloren. Das ist behoben.
  - **Rückmelden, zu wenig gut:** Vor dem „Fertig“ steht neben der Gutmenge, wie viele fehlen. Danach bekommt die Arbeitsvorbereitung die Aufgabe „Fehlmenge entscheiden“: nachfertigen oder den Kunden fragen.
    Sie ist von selbst erledigt, wenn die Menge stimmt oder der Auftrag abgeschlossen ist.
  - **Arbeitsplan übernehmen (`CO02`):** Hat ein Fertigungsauftrag noch keinen Arbeitsplan, holen Sie ihn mit zwei Klicks aus dem letzten Auftrag desselben Teils. Mengen, Termine und Material bleiben unberührt.
  - **Rüsten (`WZ25`):** Der Knopf heißt jetzt „Liste abschließen“. Läuft die Rüstzeit noch, bietet das Programm gleich danach „Rüstzeit beenden“ an. Das Etikett für einen neu zusammengebauten Halter drucken
    Sie direkt beim Einsetzen.
  - **Werkzeugtabelle einfügen:** Übliche Worte wie „Wendeplatte“, „VHM-Bohrer“ oder „Spannfutter“ erkennt das Programm als Klasse. Bei „Fräser“ fragt es einmal nach. Meldungen nennen das Feld und den Wert.
  - **Prüfmittel (`PM01`, `PM02`, `OPM1`):** Maße und Messpunkte bitte mit Komma und ohne Tausenderpunkt eintippen. „25.001“ weist das Programm ab wie im Messprotokoll.
  - **Listen:** Während des Ladens stehen an den Schaltern keine Nullen mehr.

- Welle 19, Datum nach deutscher Uhr (Release v2027.1.2). Für Anwender:
  - **Arbeiten nach Mitternacht:** Was Sie zwischen 0 und 2 Uhr anlegen oder freigeben, trägt jetzt überall das Datum des neuen Tages. Bisher stand an einigen Stellen der Vortag,
    etwa bei Chargen, beim „gültig ab“ eines Zeichnungsindex und bei „läuft seit“.
  - **Kalkulationen:** Gesicherte Preise und Sätze ändern sich dadurch nicht.

- Welle 20, Prüfmittel ausgeben und ans Labor senden (Release v2027.1.2). Für Anwender:
  - **Was ist nach dem Update zu tun?**
    - **Nichts, wenn Sie beides nicht brauchen.** Prüfmittel lassen sich weiter ohne Ausgabe und ohne Sendung benutzen und kalibrieren.
    - **Labor eintragen:** Steht am Prüfmittel (`PM02`) das Labor, schlägt `PM31` die Sendung selbst vor. Die Anschrift tragen Sie einmal in der ersten Sendung ein.
    - **Eigene Rollen (Administrator):** Geben Sie ihnen in `PFCG` die Rechte „Prüfmittel ausgeben und zurücknehmen“ und „Prüfmittel ans Labor senden und zurückbuchen“. Mitgelieferte Rollen haben sie schon.
  - **Wer hat welches Messmittel (`PM21`)?** Etikett scannen, schon ist es ausgegeben, an Sie oder an den Namen, den Sie wählen. Noch einmal scannen, wenn es zurückkommt. Gesperrtes, Überfälliges und
    was außer Haus ist, weist das Programm ab und sagt, warum. War etwas damit, „Auffällig“ antippen: Dann ist es gesperrt.
  - **Ans Labor (`PM31`):** Das Programm stellt je Labor zusammen, was fällig ist. „Versenden und Begleitschein drucken“ bucht alles auf „außer Haus“. Kommt das Paket zurück, die Etiketten scannen.
  - **Zeugnisse:** Alle auf einmal hineinziehen. Steht die Nummer oder Seriennummer im Dateinamen, ist das Prüfmittel schon gewählt. Frei wird es erst, wenn Sie das Zeugnis angesehen und die Kalibrierung
    abgeschlossen haben; der Rücklauf allein genügt nicht.
  - **Paket überfällig oder etwas fehlt?** Ist der Rücktermin vorbei, bekommt die Arbeitsvorbereitung eine Aufgabe. „Kommt nicht zurück“ meldet ein Prüfmittel als verloren.
  - **Kosten:** Rechnungsbetrag eintragen, das Programm verteilt ihn auf die Prüfmittel. Unter „Kosten“ steht, was jedes Prüfmittel in zwölf Monaten und insgesamt gekostet hat.

- Welle 20, Rahmen und Abruf (Release v2027.1.2). Für Anwender:
  - **Rahmen (`VA41`, `VA42`, `VA43`):** Gesamtmenge, Preis und Laufzeit vereinbaren und danach abrufen. Vereinbart, abgerufen und übrig stehen immer dabei.
  - **Abruf:** „Abruf“ am Rahmen, Menge eintragen, bestätigen. Der Preis kommt aus dem Rahmen. Ist der Abruf größer als der Rest, zu klein oder zu spät, fragt das Programm nach dem Grund.
  - **Rahmen läuft aus:** 30 Tage vorher kommt eine Aufgabe; ein Klick verlängert und erzeugt die nächste Auftragsbestätigung.
  - **Neuer Auftrag:** Läuft für das Teil schon ein Rahmen, sagt es das Programm.
- Welle 19, Prüfmittel im Haus kalibrieren (Release v2027.1.2). Für Anwender:
  - **Was ist nach dem Update zu tun?**
    - **Messpunkte (Prüfmittelbeauftragter):** Prüfen Sie in `OPM1` je Typ die Messpunkte und wogegen gemessen wird; die mitgelieferten sind Richtwerte. Ihre vorhandenen Prüfmittel stehen in `PM05`
      unter „Angaben fehlen“, bis Sie am Prüfmittel „Messpunkte aus dem Typ übernehmen“ antippen.
    - **Normale:** Legen Sie Endmaßsatz und Einstellringe in `PM01` an, mit Zeugnis und Kalibrierdatum. Ohne gültiges Normal beginnt kein Messprotokoll.
  - **Kalibrieren am Tablet (`PM11`):** Prüfmittel scannen, Normal scannen, je Messpunkt den abgelesenen Wert eintippen. Abweichung und Urteil stehen sofort daneben. „Abschließen“ rechnet die nächste
    Fälligkeit und druckt auf Wunsch das Etikett. Überfällige und gesperrte Normale weist das Programm ab.
  - **Nicht bestanden?** Justieren, „Justiert“ antippen und noch einmal messen. Was Sie vorgefunden haben, bleibt im Nachweis stehen.
  - **Unterbrechen:** Jeder Wert ist gleich gesichert, auch wenn das WLAN kurz weg ist. Zum Weitermachen das Etikett wieder scannen, auch an einem anderen Tablet.
  - **Meister:** Sie messen und geben es zur Bewertung; abschließen kann der Prüfmittelbeauftragte. Durchgefallenes ist sofort gesperrt und wird erst mit dem Abschluss wieder frei.
  - **Verwerfen:** Ist ein Messpunkt nicht bestanden, fragt das Programm, ob das Prüfmittel gesperrt wird. Ohne Sperre geht es nur mit Grund, z. B. „falsch abgelesen“.
  - **„±“ neben dem Messwert** wechselt das Vorzeichen, wenn die Tastatur des Tablets kein Minus hat.
  - **Nachweis (`PM13`):** zeigt alle Messwerte, das Normal mit Zeugnis und die Temperatur. Abgeschlossenes ändert sich nicht mehr, auch wenn Sie später Grenzen oder Messpunkte ändern.
- Welle 18, Startseite (Release v2027.1.2). Für Anwender:
  - **Neue Startseite:** Oben steht unter „Heute“, was drängt und woran Sie zuletzt gearbeitet haben. Darunter unter „Häufig“ die Kacheln für Ihre tägliche Arbeit; „+“ legt gleich etwas Neues an. „Alle Funktionen“
    zeigt alles, was Sie öffnen dürfen, nach dem Ablauf im Betrieb geordnet.
  - **Einrichten:** Stammdaten und Einstellungen wie Schnittwerte, Nummernkreise oder Firmendaten stehen jetzt je Gruppe unter „Einrichten“. Einmal aufgeklappt, bleibt es offen.
  - **Nichts fehlt mehr:** Seiten, die bisher nur über ihr Kürzel zu finden waren, stehen im Verzeichnis, etwa Verschnittplan (`KA31`), Presszeiten (`OP4P`) und Zuschnittvorgaben (`OMB2`).
  - **Werkstatt:** „Rückmelden“ steht groß ganz oben.
  - **Feld in der Kopfleiste:** Es findet Funktionen jetzt auch nach ihrem Namen: „schn“ zeigt Schnittwerte und Verschnittplan. Mit ↓ wählen, Enter öffnet, Esc schließt. Kürzel, Nummern und Scans gehen wie bisher; unter der Liste steht, was Enter gerade tut.
  - **Ein Gerät, mehrere Benutzer:** Wer sich nach einem anderen anmeldet, beginnt auf der Startseite und nicht mehr auf dessen Beleg.

- 2026-12-29 Welle 17: Release v2027.1.1. Für Anwender:
  - **Was ist nach dem Update zu tun?**
    - **Rollen vergeben (`SU01`, Administrator):** Neu sind „Meister“ und „Prüfmittelbeauftragter“. Wer in der Werkstatt zurückmeldet, braucht „Werker“ oder „Meister“.
      Bis jemand „Prüfmittelbeauftragter“ ist, gehen Aufgaben zur Kalibrierung an die Arbeitsvorbereitung.
    - **Laufende Kundenaufträge (Arbeitsvorbereitung):** Neu bestätigte Kundenaufträge bekommen ihren Fertigungsauftrag von selbst. Ältere nicht, damit nichts doppelt gefertigt wird, was schon mit
      Papier läuft. Öffnen Sie einmal `CO05` und dort „Ohne Fertigungsauftrag“. Dort stehen sie, die dringendsten zuerst.
      - **Läuft schon mit Papier?** Ankreuzen und „Kein Fertigungsauftrag nötig“. Unter „Ausgeblendet“ steht, wer das wann entschieden hat; dort nehmen Sie es zurück. Erledigen Sie das bald: Ändert
        sich der Kundenauftrag vorher, legt das Programm den Fertigungsauftrag an.
      - **Noch nicht begonnen?** Ankreuzen und „Fertigungsaufträge anlegen“. Danach steht je Position die neue Nummer da oder der Grund, warum es nicht ging. Schon Geliefertes wird abgezogen.
      - **Freie Teile ohne Artikel** stehen unter einem eigenen Schalter, denn das Programm weiß nicht, ob Sie sie fertigen oder zukaufen. Zugekauftes ankreuzen und „Kein Fertigungsauftrag nötig“.
    - **Prüfmittel (`PM05`):** Ihre Prüfmittel sind aus den Betriebsmitteln umgezogen, mit Nummer, Status und Frist. Tragen Sie unter „Angaben fehlen“ Typ, Intervall und Seriennummer nach und
      prüfen Sie in `OPM1` die Richtwerte je Typ. Was vorher in Wartung war, steht jetzt auf „Gesperrt“.
  - **Fertigungsauftrag (`CO01` bis `CO05`):** Aus dem bestätigten Kundenauftrag entsteht je Teil und Teillieferung ein Fertigungsauftrag mit dem Arbeitsplan der Kalkulation. Sie prüfen ihn und geben
    ihn frei; dabei werden die Karten für die Werkstatt gedruckt. Für Lager und Muster legen Sie ihn von Hand an.
    Haben Sie zu einem Kundenauftrag schon selbst einen Teil angelegt, entsteht nur noch der Rest. Am Fertigungsauftrag steht, was schon gedeckt ist.
  - **Rückmelden (`CO11`):** Karte scannen, Start, Fertig. Ausschuss, Nacharbeit, Unterbrechung und Störung gehen mit einem Grund zum Antippen. Das geht auch am Handy und Tablet.
  - **Der Kunde ändert, während gefertigt wird:** Vor der Freigabe folgt der Fertigungsauftrag von selbst. Danach fragt er die Arbeitsvorbereitung. Übernimmt sie die Änderung, gelten die alten Karten
    nicht mehr, und das Gerät weist sie ab.
  - **Stand für den Vertrieb:** Am Kundenauftrag steht, wie viel schon gefertigt ist. Meldet die Arbeitsvorbereitung den Stand ohne eigenen Text, gilt, was die Werkstatt gemeldet hat.
  - **Abschließen:** Fehlen gute Teile oder sind welche in Nacharbeit, fragt das Programm vorher nach.
  - **Prüfmittel sperren und kalibrieren:** Jeder in der Werkstatt sperrt ein heruntergefallenes Messmittel mit zwei Klicks. Der Prüfmittelbeauftragte bekommt eine Aufgabe, trägt die Kalibrierung ein und
    druckt das neue Etikett. Liegt die Abweichung über der Grenze, lässt sich „bestanden“ nicht abschließen.
  - **Kleinigkeiten:** Auf schmalen Bildschirmen ragen Tabellen am Partner und in den Preisregeln nicht mehr aus der Karte. Suchfelder, AG-Nummern und Maße in den Skizzen sind ganz zu lesen.
  - **Nächtliche Sicherung (Linux-Server, `SPAM`):** Die Update-Seite zeigt, wann die letzte gute nächtliche Sicherung lief. Ist eine gescheitert oder ausgefallen, sehen Systemverwalter auf jeder
    Seite eine Warnung, und `SPAM` nennt den Befehl zum Nachholen. Unter Windows gibt es keine nächtliche Sicherung; dort ändert sich nichts.
  - **Zuschnitt mit Klemmrand:** Bei schmalen Teilen auf großen Platten nannte der Rechner vereinzelt etwas weniger Teile je Platte, als möglich sind; mit größerem Klemmrand konnten es sogar mehr sein.
    Jetzt sucht er bei jedem Klemmrand gleich gründlich.
  - **Ein Cent zu wenig:** Lag ein Betrag genau auf einem halben Cent und waren Mengen oder Minuten vorher geteilt worden, rundete das Programm manchmal ab statt auf (11 Platten zu je 10/7 kg, 19,25 € je
    100 kg: 3,02 € statt 3,03 €). Das betraf umgerechnete Mengen, Teuerungszuschläge und Fertigungskosten. Gesicherte Kalkulationen, Angebote und Aufträge bleiben, wie sie sind; neu gerechnet
    kann ein solcher Betrag um einen Cent steigen, bei gröberer Rundung um eine Stufe.
  - **Zurück im Browser:** Gingen Sie zurück, während eine Seite noch lud, konnten ungesicherte Eingaben ohne Rückfrage verloren gehen. Jetzt fragt das Programm auch dann.
  - **Linux-Server (Administrator):** TW-ERP lässt sich jetzt auch auf einem eigenen Linux-Server einrichten, mit Update über `SPAM`, nächtlicher Sicherung und Umzug von Windows. Schritt für Schritt steht
    es in `docs/BETRIEB.md`, „Auf einem Linux-Server“. Wer unter Windows bleibt, muss nichts tun.

- 2026-12-29 Korrektur: Release v2026.12.36. Für Anwender:
  - **Was ist nach dem Update zu tun?** Nichts einzustellen. Sehen Sie in `VA06` einmal unter „nur überfällig“ nach: Vor einem Wochenende oder Feiertag können dort jetzt Lieferungen stehen, die bisher fehlten.
  - **Überfällige Lieferungen (`VA06`):** War der nächste Tag frei, also jeden Freitag und vor Feiertagen, fehlten die Lieferungen vom Arbeitstag davor unter „nur überfällig“, im Rückstand und beim Kunden. Am
    Samstag und an Feiertagen war es ebenso. Jetzt stehen sie an jedem Tag dort.
  - **Aufgabe „Lieferung melden“:** War eine Lieferung am Donnerstag fällig, bekam die Arbeitsvorbereitung diese Aufgabe nicht; am Montag ging es gleich an den Betreuer. Jetzt wird am Freitag zuerst die
    Arbeitsvorbereitung gefragt.
  - Zugesagte Termine, Liefermeldungen und Belege waren nicht betroffen.
- 2026-12-29 Welle 16: Release v2026.12.35. Für Anwender:
  - **Was ist nach dem Update zu tun?** (Administrator)
    - **Wer gibt Preise frei?** Mindestens zwei Personen brauchen das Recht. Neu ist dafür die Rolle „Vertriebsleitung“; vergeben Sie sie in `SU01`. Arbeitet nur eine Person mit Preisen, stellen Sie die Grenze in `OVK1` auf 100 %.
    - **Bestehende Vereinbarungen** gelten weiter, auch wenn sie weit unter dem Standardpreis liegen. Sehen Sie sie in `VK19` einmal durch.
  - **Anfrage erfassen:** Es gibt nur noch eine Seite. Ziehen Sie Mail, PDF, Zeichnungen oder Tabelle hinein, fügen Sie Text mit Strg+V ein oder tippen Sie die Teile direkt in die Tabelle. Gesichert wird mit Strg+S.
  - **Mail und Brief lesen:** Kundenreferenz, Frist, Teile und Mengen werden vorgeschlagen, je Wert mit der Fundstelle. Wo „bitte prüfen“ steht, sehen Sie bitte nach; F7 springt dorthin. Was unklar ist, bleibt leer.
  - **Teile ohne Zeichnung** bekommen eine Ersatzkennung. Die Zeichnung reichen Sie später an derselben Position nach.
  - **Teil entfernen:** Ein Vorartikel, den sonst nichts braucht, geht mit. Seine Zeichnungen bleiben bei der Anfrage.
  - **Vereinbarte Preise:** Liegt ein Preis mehr als 5 % unter dem Standardpreis, gilt er erst, wenn eine zweite Person ihn freigibt. Bis dahin bleibt der bisherige.
  - **Versandtermine (`VA06`):** Alle bestätigten Lieferungen nach Versandtag, Überfälliges zuerst, mit Rückstand je Kunde. Wird ein Termin überschritten, bekommt der Zuständige eine Aufgabe.
  - **Noch einmal bestellen:** Aus einem früheren Auftrag entsteht ein neuer mit heutigem Preis und aktuellem Index. Was sich geändert hat, steht dabei.
  - **Kunde:** Am Partner sehen Sie nächste Lieferungen, offene Aufträge und Termintreue.
  - **Änderung nach der Bestätigung:** Vorgeschlagen wird nie mehr ein Termin vor dem frühesten möglichen. Nach jeder Änderung erinnert eine Aufgabe daran, die neue Auftragsbestätigung zu versenden.
  - **Wunschtermin am freien Tag:** Vorgeschlagen wird der letzte Arbeitstag davor, wenn er zu schaffen ist.
  - **Suche in `VA05`:** Sie durchsucht jetzt alle Aufträge, nicht nur die der Vorauswahl.
- 2026-12-28 Welle 15: Release v2026.12.34. Für Anwender:
  - **Was ist nach dem Update zu tun?**
    - **Offene Aufträge mit erteilter Freigabe (Vertrieb, Administrator):** Wird ein solcher Auftrag vor dem Bestätigen noch einmal gesichert, ist er neu freizugeben. Die Freigabe umfasst jetzt mehr Angaben.
    - **Auftragsbestätigung (Vertrieb):** Lassen Sie den Text über geänderten Bestätigungen und Ihre Regel zu Stornokosten fachkundig prüfen, bevor die erste echte hinausgeht.
  - **Bestätigten Auftrag ändern:** Mit „Ändern“ passen Sie Menge, Termin, Preis, Index oder Artikel an. Der Kunde bekommt eine neue Auftragsbestätigung, die jede Änderung mit altem und neuem Wert nennt.
  - **Stornieren:** Einzelne Positionen oder der ganze Auftrag. Bestätigen darf das der Administrator. Ist schon ein Teil geliefert, bleibt genau dieser Teil stehen.
  - **Teillieferungen:** Eine Position lässt sich auf mehrere Termine verteilen. Die Arbeitsvorbereitung meldet, was mit welchem Lieferschein hinausging.
  - **Anhalten:** Auftrag oder Position lassen sich mit Grund anhalten und wieder freigeben.
  - **Prüfliste:** Wird ein Artikel, ein Index oder ein Kunde gesperrt, zeigt `VA05` die betroffenen bestätigten Aufträge.
  - **Freigabe durch eine zweite Person:** Sie gilt für genau den Auftrag, der freigegeben wurde. Viele kleine Nachlässe zählen zusammen, ebenso der Nachlass aus dem Angebot, entfernte Einmalkosten und von Hand geänderte Bedingungen.
  - **Werkstoffe:** Das Programm unterscheidet jetzt PA6 und PA66 sowie Neuware und Regenerat, wenn Sie einen Artikel zuordnen.
  - **Sammelerfassung:** Teile lassen sich jetzt eintippen. Erst Strg+Enter oder der Knopf führt zur Vorschau. Sie sagt vorher, wie viele Positionen und neue Vorartikel entstehen. Einfügen mit Strg+V geht wie bisher.
- 2026-12-28 Welle 14: Release v2026.12.33. Für Anwender:
  - **Was ist nach dem Update zu tun?**
    - **Freigabegrenzen (`OVA1`, Administrator):** Ab welcher Abweichung eine zweite Person einen Preis freigibt, stellen Sie jetzt selbst ein. Eingestellt sind wie bisher 5 % und 500 €.
    - **Rechte (Administrator):** Haben Sie eine eigene Rolle für die Arbeitsvorbereitung angelegt, geben Sie ihr in `PFCG` das Recht, Aufträge zu klären.
    - **Auftragsbestätigung (Vertrieb):** Lassen Sie den Text zum neuen Block „Abweichungen von Ihrer Bestellung“ fachkundig prüfen, bevor die erste echte hinausgeht.
    - **Offene Aufträge mit nachträglich zugeordnetem Artikel (Vertrieb):** Prüfen Sie, ob der Artikel zum bestellten Teil passt. Bisher warnte das Programm nicht, wenn Zeichnung oder Werkstoff andere waren.
  - **Bestellung weicht ab:** Mit „≠“ an der Position tragen Sie ein, was anders bestellt ist, etwa Preis, Menge oder Index. Dann entscheiden Sie: übernehmen, unser Wert bleibt oder beim Kunden nachfragen. Bleibt unser Wert,
    steht die Abweichung gut sichtbar in der Auftragsbestätigung. Entspricht die Bestellung dem Angebot, ist nichts zusätzlich zu tun.
  - **Artikel zuordnen:** Zu einem neuen Teil schlägt das Programm passende Artikel vor. Ist ein Artikel nach Zeichnung oder Werkstoff ein anderes Teil, sehen Sie beide nebeneinander und müssen einen Grund angeben.
  - **Rückfragen und Aufgaben:** Die Arbeitsvorbereitung stellt dem Vertrieb Fragen direkt an der Position. Wer als Nächstes dran ist, bekommt eine Aufgabe.
  - **Wunschtermin nicht zu halten:** Vor dem Bestätigen nennt das Programm jede Position, die später kommt als gewünscht. Die Arbeitsvorbereitung kann dem Vertrieb schreiben, warum.
  - **Freigabe zurückgeben:** Wer einen Preis nicht freigibt, schickt den Auftrag mit einem Grund an den Vertrieb zurück.
  - **Kunde bestellt erst einen Teil:** Bei der Bestellung zum Angebot wählen Sie „Rest noch offen“. Der Rest bleibt im Nachfassen und lässt sich bestellen, solange das Angebot gilt. Zu jeder Bestellung gibt es einen eigenen
    Auftrag.
  - **Günstigere Menge:** Kostet eine größere angebotene Menge insgesamt weniger, sagt es das Programm bei der Bestellung und am Auftrag. Der Kunde sieht den Hinweis nicht.
  - **Suchen:** Aufträge und Angebote finden Sie jetzt auch nach Zeichnung, Bezeichnung und Sachnummer des Kunden. Gibt es Treffer unter erledigten Angeboten, sagt es die Liste.
  - **Termine in `VA05`:** Hat ein Auftrag mehrere Termine, zeigt die Liste den ersten und den letzten und mit einem Klick jeden einzelnen.
  - **Änderungsprotokoll:** Felder und Werte stehen dort in Klartext.
  - **Zeichnungen auslesen:** Eine sehr große Datei bricht das Auslesen jetzt mit einer Meldung ab, bevor der Speicher knapp wird.
- 2026-12-28 Welle 13: Release v2026.12.32. Für Anwender:
  - **Was ist nach dem Update zu tun?** (Administrator)
    - **Rechte:** Die mitgelieferten Rollen können gleich mit Aufträgen arbeiten. Haben Sie eigene Rollen angelegt, geben Sie ihnen in `PFCG` die Rechte des Bereichs „Auftrag“.
    - **Aufträge einstellen (`OVA1`):** Prüfen Sie die üblichen Lieferzeiten, wer Termine zusagt und ob die Auftragsbestätigung die Umsatzsteuer zeigt.
    - **Belegtexte (`OVT1`):** Lassen Sie die Texte der Auftragsbestätigung fachkundig prüfen, bevor die erste echte hinausgeht. Mitgeliefert sind nur Beispiele.
  - **Auftrag aus dem Angebot:** Hat der Kunde bestellt, legt „Auftrag anlegen“ am Angebot den Auftrag an. Mengen, Preise und Bestellnummer kommen mit.
  - **Auftrag ohne Angebot (`VA01`):** Kunde wählen, Bestellnummer, Artikel oder Zuschnitt und Menge eintragen. Das Programm sucht den Preis im gültigen Angebot oder in der Preisliste, nach dem Tag, an dem die Bestellung
    eingegangen ist.
  - **Bestellung am Telefon:** „Bestellt“ auf „am Telefon“ stellen und den Namen des Bestellers eintragen. Zuschnitte und Lagerartikel bestätigt der Vertrieb allein.
  - **Termine:** Das Programm schlägt den Versandtag vor und rechnet dabei nur mit Arbeitstagen. Die Arbeitsvorbereitung sagt die Vorschläge mit einem Klick zu oder trägt andere Tage ein. Auf ihrer Startseite steht an
    der Kachel „Aufträge“, wie viele auf einen Termin warten.
  - **Auftragsbestätigung:** „Bestätigen“ erzeugt das PDF, auf Deutsch oder Englisch, und legt es am Auftrag ab. Danach stehen Preise und Termine fest.
  - **Freigabe:** Liegt ein Preis mehr als 5 % unter dem Angebot oder der Preisliste, gibt eine zweite Person ihn frei. Das gilt auch für Preise von Hand über 500 €, zu denen es keinen Vergleich gibt.
  - **Doppelte Bestellung:** Gibt es die Bestellnummer des Kunden schon, fragt das Programm nach dem Grund. Bei einer Bestellung am Telefon weist es auf einen gleichen Auftrag vom selben Tag hin.
  - **Angebot in fremder Währung:** Muss eine zweite Person es wegen des Werts freigeben, steht der Betrag jetzt in der Währung des Angebots da, nicht mehr mit €.
  - **Überblick (`VA05`):** Die Liste zeigt die laufenden Aufträge und bei wem sie gerade liegen.
  - **Belegangaben (`OMB1`):** „aus Platte …“ und die eigene Artikelnummer sind jetzt zwei Angaben. „aus Platte …“ wird ab Werk nicht mehr gedruckt, die eigene Artikelnummer schon. Was Sie bisher eingestellt haben, gilt für
    beide weiter.
- 2026-12-28 Welle 12: Release v2026.12.31. Für Anwender:
  - **Bitte prüfen (Vertrieb):** Haben Sie Angebote in einer anderen Währung als Euro, etwa in CHF oder DKK, mit kalkulierten Preisen? Bisher standen die Euro-Beträge ohne Umrechnung darin: Aus 35,22 € wurden 35,22 DKK.
    Prüfen Sie auch Angebote, die schon beim Kunden sind; ausgegebene Angebote ändert das Programm nicht. Entwürfe mit solchen Preisen zeigen jetzt einen Hinweis und lassen sich erst ausgeben, wenn Sie den Preis in der
    Währung des Angebots eintragen. In neuen Angeboten bleibt er von Anfang an leer. Eine zweite Person gibt ihn frei.
  - **Angebot kopieren:** „Kopieren …“ übernimmt ein Angebot ganz oder nur ausgewählte Positionen, auch für einen anderen Kunden. Vorher sehen Sie, was mitkommt, und den alten Preis neben dem von heute. Das alte
    Angebot bleibt, wie es ist.
  - **Den Rest neu anbieten:** Hat der Kunde nur einen Teil bestellt oder abgesagt, legt „Offene Positionen in neues Angebot …“ einen Entwurf mit dem Rest an. Beide Angebote verweisen aufeinander.
  - **Kalkulation ohne Anfrage anbieten:** An der freigegebenen Kalkulation gibt es „Angebot erstellen“, im Angebot „Aus Kalkulation …“ und beim Anlegen das Feld „Kalkulation“. Mengen, Preise und Einmalkosten kommen mit.
    Steht die Kalkulation für den Kunden schon in einem Angebot, fragt das Programm nach.
  - **Listenpreis geändert:** Das Angebot weist jetzt auch darauf hin, wenn sich der Preis noch am selben Tag ändert.
  - **Anfrage anlegen (KA21):** Bei der Nummer eines gesperrten Kunden steht der Grund da, und die Nummer wird nicht mehr zum Namen eines neuen Kunden.
  - **Ablaufende Preislisten:** Die Aufgabe zu einer neuen Preisliste kommt jetzt sofort, nicht erst nach einigen Minuten.
  - **Doppelte Artikel (MM07):** Die Liste meldet keinen Serverfehler mehr, wenn gerade jemand einen Artikel löscht.
  - **Kleineres:** Große Preise im Angebot und lange Materialpreise in KA01 sind auch auf kleinen Bildschirmen ganz zu lesen. Zum Ausprobieren der Mandanten- und Updateseite gibt es im Demomandanten den Benutzer
    `demo.system`; er kann dort nur ansehen.
- 2026-12-24 Welle 11: Release v2026.12.30, nur Korrekturen (v2026.12.29 ist nicht als Paket erschienen: Ein Test hing noch vom Tempo des Baurechners ab). Für Anwender:
  - **Bitte prüfen (Administrator):** Haben Sie eigene Rollen angelegt, die Kalkulationen ansehen und frei rechnen, aber keine Kosten sehen? Zum freien Rechnen brauchen sie jetzt das Recht „Kalkulationsdetails sehen“
    (in PFCG: „Sätze, Zuschläge, Gewinn und Kosten sehen“). Die mitgelieferten Rollen sind nicht betroffen.
  - **Kosten bleiben verborgen:** Wer keine Kosten sehen darf, sieht Preise nur noch auf Cent gerundet und nur zu gesicherten Kalkulationen. Andere Mengen gehen weiter, vom Zehntel der kleinsten bis zum Zehnfachen der
    größten gesicherten Menge.
  - **Abmelden sofort:** Wird ein Benutzer deaktiviert oder bekommt er ein neues Passwort, ist er mit dem nächsten Klick abgemeldet. Alle anderen arbeiten weiter.
  - **Kunden suchen:** Die genaue Nummer steht immer oben. Gesperrte Kunden stehen mit Grund da und lassen sich nicht mehr versehentlich mit Enter wählen. „SG118“ findet auch SG-118 und SG 118.
  - **Angebot:** „Preise neu holen“ gibt es auch, wenn vorher kein Preis da war. Gewicht und Fläche je Stück passen jetzt zur Summe: 11,625 kg je Stück, bei 12 Stück 139,50 kg.
  - **Preisliste aus CSV:** Bei einer neuen Version fragt das Programm, ab wann sie gilt. Vor der Freigabe steht da, welche Version abgelöst wird und ob eine Lücke entsteht. Fehler nennen die Zeile der Datei; englische
    Überschriften und Zahlen gehen auch.
  - **Kalkulation:** Ein Bohrer mit 55 mm in einem Teil mit 50 mm wird abgelehnt. Normaler Überlauf beim Drehen, Bohren und Fräsen bleibt erlaubt. Passt das Material nicht zum Rohteil, warnt KA01. Gesicherte
    Kalkulationen bleiben, wie sie sind; erst wenn Sie die Zeiten einer alten Kalkulation neu übernehmen, kann die Meldung kommen.
  - **Kleineres:** Oben geht auch „/n ka31“ mit Leerzeichen. Wer nur ansehen darf, liest im Seitenkopf „anzeigen“. Eine falsche Adresse zeigt „Seite nicht gefunden“. Preislisten brauchen im PDF keine Anschrift mehr.
- 2026-12-24 Welle 10: Release v2026.12.28, nur Korrekturen (v2026.12.27 ist nicht als Paket erschienen: Zwei Tests hingen vom Tempo des Baurechners ab). Für Anwender:
  - **Bitte prüfen:** Verschnittpläne für Pressplatten aus v2026.12.26 konnten Schnitte enthalten, die länger sind, als die Säge kann. Rufen Sie solche Pläne in KA31 neu auf und drucken Sie das Blatt neu. Die Stückzahlen
    haben sich in unseren Beispielen nicht geändert.
  - **Verschnittplan (KA31):** Kein Schnitt ist mehr länger als die gewählte Säge. Lange Platten werden zuerst quer geteilt, dann wird jedes Stück besäumt. Der Anschlag misst immer das Stück, das abfällt, auch beim Besäumen:
    10 mm am Anschlag und 5 mm Fuge ergeben 15 mm Rand. Jede Zeile nennt das Stück mit seinen Maßen. Alle Warnungen stehen jetzt auch auf dem gedruckten Blatt.
  - **Kunde schnell eintippen:** Wer in VK33 die Kundennummer tippt und gleich weitergeht, bekommt sicher den Preis dieses Kunden. Gilt der Standardpreis, sagt das Programm es deutlich.
  - **Angebot:** Angefangene Zeilen gehen nicht mehr still verloren; beim Ausgeben steht da, was fehlt. Sagt der Kunde nur einen Teil ab, sehen Sie Angebotssumme und noch offenen Wert. Eine einzelne Absage lässt sich
    zurücknehmen.
  - **Bestellung:** Es zählt der Tag der Bestellung, nicht der Tag, an dem Sie sie erfassen. Einmalkosten stehen als eigene Zeile, damit der Bestellwert nachzurechnen ist. Fehlt ein Häkchen, steht die Meldung direkt daneben.
  - **Freigabe:** Ob ein Preis unter dem kalkulierten eine Freigabe braucht, zeigt sich beim Sichern, nicht schon beim Tippen.
  - **Kleineres:** KA01 erkennt Werkstoffe wie C45 oder S235JR beim Verlassen des Feldes. Das Feld oben findet auch Arbeitsplätze und Betriebsmittel. Eine Stückzahl wie 2,5 wird mit einer klaren Meldung abgelehnt; Mengen in
    kg und m² dürfen weiter Kommastellen haben.
- 2026-12-24 Fehler der Abnahme Welle 10: Brauchte ein Angebot schon aus einem anderen Grund eine Freigabe, stand „Freigabe nötig“ nur dann im Protokoll, wenn auch die Preisgrenze unterschritten war. So ließ sie sich
  ablesen. Jetzt steht der Eintrag bei jedem gesperrten Stand mit geändertem Preis.
- 2026-12-24 Welle 9: Release v2026.12.26. Für Anwender:
  - **Bitte selbst eintragen:** Vorhandene Pressformen und Sägen ändert das Update nicht. Tragen Sie in CF02 das Rohmaß und den Besäumrand Ihrer Pressformen ein und in CR02 den Klemmrand jeder Säge. Bis dahin rechnet der
    Verschnittplan mit 15 mm Besäumrand und 150 mm Klemmrand; beide Vorgaben stehen in OMB2.
  - **Verschnittplan (KA31) für Pressplatten:** Der Plan zieht den Besäumrand ab und lässt bei jedem Schnitt Platz für den Spanner der Säge. Freier Platz wird mit Lagerplatten gefüllt. Sie zählen nicht als Verschnitt, der
    Preis des Kunden bleibt gleich. Die Schnittfolge sagt, wann gedreht und gewendet wird.
  - **Drucken:** Preisliste und Verschnittplan kommen vollständig aufs Papier, mit Kopfzeile auf jeder Seite. Vorher fehlte alles, was nicht auf den Bildschirm passte.
  - **Bestellung:** Bestellt der Kunde mehr als angeboten, rechnet das Programm den Listenpreis der neuen Menge und zeigt beide Preise. Je Angebot gilt eine Bestellung; eine doppelte Bestellnummer fällt auf.
  - **Preise vereinbaren:** Gibt es schon eine Vereinbarung, stehen alter und neuer Preis nebeneinander. Wird es für den Kunden teurer, warnt das Programm.
  - **Angebot:** Eine Sondertoleranz wandert nicht mehr in den nächsten Zuschnitt. Lagerplatten zählen in Stück. Passt ein Zuschnitt auf keine Platte, hält das Programm vor dem Ausgeben an. Das PDF nennt die ersetzte
    Version und sagt, wie bestellt wird.
  - **Auswahlfelder:** Text, der zu keinem Eintrag passt, verschwindet nicht mehr still. Er bleibt stehen, und das Sichern wartet, bis er berichtigt oder mit Esc verworfen ist.
  - **Kleineres:** Neben jedem Preis steht, wofür er gilt („je 100 Stk“). KA22 zeigt auch die Änderungen der Positionen. OP4P nennt die schnellste Presse zuerst.
- 2026-12-24 Fehler der Abnahme Welle 9: (1) KA31 gab mit „Ins Angebot“ und „Druckansicht“ still den vorigen Werkstoff weiter, wenn im Feld nicht zugeordneter Text stand; ebenso hielten „Sichern und Vorschau“ (VA22),
  „Neu rechnen und sichern“ und „Freigeben“ nicht an. (2) „Ins Angebot“ sagt jetzt vorher, welcher Zuschnitt auf keine Lagerplatte passt. (3) VA22 zeigte bei 1280 px „1.0…“ statt „je 1.000“, und die Abweichung vom
  Listenpreis verschwand hinter dem Preisfeld.
- 2026-12-24 Welle 8: Release v2026.12.25. Für Anwender:
  - **Angebote freigeben:** Über 10.000 €, bei mehr als 5 % Nachlass oder unter der Preisgrenze braucht ein Angebot eine Freigabe. Der Knopf heißt dann „Freigabe anfordern“; wer freigeben darf, bekommt eine Aufgabe. Die
    Grenzen stehen in OVA2.
  - **Nachfassen:** Das Programm erinnert nach dem Versand und vor dem Ablauf. VA25 zeigt alle offenen Angebote nach Termin.
  - **Bestellung und Absage** erfassen Sie direkt im Angebot, ganz oder je Position. Bestellte Preise lassen sich gleich als Vereinbarung festhalten.
  - **Materialpreise (VK16):** Einkaufspreise je kg, m², m oder Stück, mit Gültigkeit und Verlauf. Die bisherigen Richtpreise übernehmen Sie einmal mit Vorschau; bis dahin rechnet alles wie zuvor.
  - **Verschnittplan (KA31):** Zuschnitte eingeben, das Programm vergleicht die Platten und zeichnet den Sägeplan. Aufruf auch aus Angebot, Preisauskunft und Kalkulation, dort mit Übernahme von Rohmaß und Verschnitt. Aus
    dem Plan entsteht mit „Ins Angebot“ ein Angebot; die Oberfläche schlägt das Programm vor, Sie bestätigen oder ändern sie.
  - **Pressen:** Pressen, Pressformen und Presszeiten (OP4P) pflegen. Das Programm sagt, welche Presse eine Platte kann und wie lange es dauert.
  - **Platten:** Ganze gehobelte Platten tragen ihre Dickentoleranz im Angebot. Die Artikelsuche versteht Maße („PE 1000 schwarz 20“). Preislisten gibt es als PDF.
  - **Neuware oder Regenerat:** Verlangen Sie Neuware, bietet das Programm nie Regenerat an. Passt keine Platte, nennt es den Grund und schlägt die passende vor; ein Klick übernimmt sie.
  - **Andere Bestellmenge:** Bestellt der Kunde weniger als angeboten, zeigt der Dialog Preis, Bestellwert und Mindermenge für genau diese Menge.
  - **Zum Testen:** SCC4 legt im Demo-Mandanten auch „Säge und Hobel“ und „Pressen“ an.
- 2026-12-24 Fehler der Abnahme Welle 8: (1) „Ins Angebot“ aus KA31 setzte „gehobelt“ still, obwohl es den Preis ändert; jetzt steht die Oberfläche mit Grund änderbar in der Rückfrage. (2) Beim Anlegen eines Testdatenpakets
  stand „Wird angelegt …“ an allen Paketen. (3) Das Tabelleneinlesen (KA21) hielt Zeichnungsnummern wie „E093YR00-1“ für Baustahl.
- 2026-12-24 Fehler der Rollenrunde Welle 8: (1) „Neuware“ verlangt, Regenerat angeboten: Sorte, Farbe, Oberfläche und „Neuware oder Regenerat“ binden jetzt, auch bei einem Preis von Hand. (2) Ein Materialpreis je Platte
  galt in der Kalkulation nicht; er wird jetzt auf kg umgerechnet. (3) Die Aufgabe zur Freigabe ging auch an den, der sie angefordert hatte. (4) Bestellung kleinerer Mengen ohne Preis und Bestellwert. (5) F3 verwarf
  den Verschnittplan ohne Frage, der Vergleich nannte nur Anteile. (6) Mehrere Meldungen waren unklar oder blieben stehen.
- 2026-12-23 Welle 7: Release v2026.12.24. Für Anwender:
  - **Angebot am Telefon:** Zuschnitt nach Maß und Lagerartikel direkt ins Angebot, auch ohne Anfrage und ohne angelegten Kunden. Preis, Zuschläge und Mindestauftragswert kommen von selbst. Alternativen, Positionen „auf
    Wunsch“, Nachlass je Position.
  - **Toleranzen** stehen am Maß. Bei anderer Dickentoleranz fragt das Programm, aus welcher Platte gehobelt wird, und nennt beide Preise.
  - **Belege** sagen mehr: Werkstoff, Ausführung, Maße, Gewicht, Lieferzeit, Zahlung, Ansprechpartner mit Durchwahl; auf Deutsch oder Englisch. Fehlt etwas Wichtiges, sagt es das Programm vor dem Ausgeben.
  - **Geänderte Mengen** einer Anfrage kommen als Aufgabe beim Kalkulator an; er übernimmt sie mit wenigen Klicks.
  - **Preise:** Vereinbarungen je Kunde (VK19), Preise gemeinsam ändern (VK15), Listen aus CSV einlesen, Druckansicht, Erinnerung vor dem Ablauf.
  - **Überblick:** Die Leitung sieht auf der Startseite, was überfällig ist, heute oder diese Woche fällig wird und bei wem. Eine Belegnummer im Befehlsfeld öffnet den Beleg. F1 zeigt Hilfe zu jeder Seite.
  - **„Regenerat“** statt „Rezyklat“; die Suche findet beides. Ausgegebene Belege bleiben, wie sie sind.
  - **Zum Testen:** In SCC4 legt „Lagerplatten anlegen“ 377 Platten im Demo-Mandanten an.
- 2026-12-23 Fehler der Abnahme Welle 7: (1) Der Knopf „Lagerplatten anlegen“ lag bei 1707 px unter der Nachbarkarte und war nicht zu klicken. (2) Der zweite Klick darauf brauchte 10 bis 19 s statt gut 1 s, weil jede Platte
  mit jeder verglichen wurde. (3) Wartende Klicks darauf belegten Verbindungen, die andere Anfragen brauchen. (4) VK33 verlangte die Farbe, das Feld war aber zugeklappt; bei mehreren Farben steht es jetzt neben der Sorte.
  (5) Die Startseite des Systemverwalters scrollte bis zu 73 px.
- 2027-01-01 Wackler `PruefmittelPages.test` „±“ wechselt das Vorzeichen: Fehler im Test. Er klickte, bevor die Karte auf die Messsitzung hörte; der Wert erscheint dann Millisekunden später und geht nicht verloren (nachgestellt).
- 2026-12-23 Wackler `belegangaben.spec` (409: Rechnen mit der eben abgelösten Version während des Sicherns, Fehler im Programm) und `angebot.spec` „Angebot /1“ (Fehler im Test, er las die Adresse vor dem Seitenwechsel): beide
  behoben, danach 36 von 36 und 45 von 45 ohne Wiederholung grün.
- 2026-12-24 Wackler `PreiseDatenbankTests` „Preise_im_Protokoll…“: Fehler im Test. Die gesuchten Ziffern „471“ eines Preises standen zufällig in den Mikrosekunden eines Zeitstempels; Zeitpunkte und Kennungen zählen nicht mehr mit.
- 2026-12-24 Wackler `LeseprozessTests` „Nach_der_Frist…“: Fehler im Test. Unter Volllast zählte er verspätete Zeitgeber und das Abfragen der Prozessliste mit. Jetzt läuft eine gleiche Uhr daneben, und der Prozess meldet
  sein Ende selbst; die Grenze ist unverändert.
- 2026-12-23 Fehler aus einer Testrunde zum ersten Arbeitstag; Release v2026.12.23. (1) KA21 und alle anderen Anlegen-Transaktionen öffnen immer leer, auch von einem geöffneten Satz und auf derselben
  Seite; vorher überschrieb Strg+S die zuletzt angelegte Anfrage. Damit lädt ein T-Code auch die schon offene Seite neu. (2) Der Punkt zählt in jedem Zahlenfeld, beim Einfügen und in der Teileliste nur noch
  als Tausendertrenner in echten Gruppen; „0.016“ wird am Feld gemeldet statt als 16 gelesen. (3) Die Kopie eines Ähnlichteils nimmt Werkstoff und Maße der eigenen Position; ein abweichender Werkstoff
  verlangt bei der Freigabe einen Grund. (4) VK33 warnt, wenn der Kunde kein Rezyklat will, und nennt die Neuware. (5) KA21 zeigt Anfragen mit gleicher Kundenreferenz. „Entgraten“ steht in KA22 bei
  1366 px in einer Zeile.
- 2026-12-23 Wackler `listen.spec` „MM03: Suche und Filter“: Fehler im Test. Er las die Zeilen nach „Zurück“, bevor die neu geladene Liste da war; jetzt wartet er darauf.
- 2026-12-23 Welle 6: Firmendaten, `preise` Paket 2, Verträge V, `angebot` Paket 1, Artikeldubletten; Release v2026.12.22.
- 2026-12-23 Auswahllisten verloren, was vor dem Laden der Werte getippt wurde (Ursache des Umwegs in den Oberflächentests von VK33): Der Text bleibt jetzt stehen und wird zugeordnet, sobald die Werte da sind.
- 2026-12-23 Wackler `aufgaben-startseite-light`: Gleich fällige Aufgaben standen in der Reihenfolge ihrer zufälligen Kennung. Jetzt entscheiden Aufgabe und Objekt.
- 2026-12-23 Entwicklungsdatenbank: Ein Host aus einem Worktree ohne eigenes Präfix hatte halbfertige Migrationen auf die gemeinsamen Schemas angewandt. Ohne Datenverlust angeglichen; Playwright und
  `npm run host` brechen dort jetzt vorher ab.
- 2026-12-23 Welle 5: Kalkulation Paket 4, `preise` Paket 1 mit Mindestauftragswert, Belegdienst (2e.12); Release v2026.12.21.
- 2026-12-23 Wackler `baugruppen.spec` „Baugruppe mit der Tastatur anlegen“: Fehler im Programm. Die Auswahl zeigte bei einer getippten Nummer die neuesten Treffer zuerst, Tab nahm dann die falsche Kalkulation.
- 2026-12-23 Welle 4: 2e.11 KA12 und A3 Schnellkalkulation, `partner` Paket 3 (2e.11b); Release v2026.12.20.
- 2026-12-23 Wackler `dokumente.spec` „Teil samt Zeichnung in einem Zug“: Fehler in der Oberfläche. Strg+S wurde während des Auslesens still verschluckt; beim ersten Auslesen nach dem Start dauert das länger.
- 2026-12-23 Änderungsprotokoll verglich je Sichern alle Sätze miteinander (quadratisch). Abhängige Zeilen findet es jetzt über den Schlüssel.
- 2026-12-23 Wackler `anmeldung.spec` „Ablauf der Sitzung“: Fehler in der Oberfläche. Lief beim Anmelden noch eine Anfrage der abgelaufenen Sitzung, kam deren 401 nach der Anmeldung an und warf den
  Benutzer gleich wieder hinaus. Solche Anfragen laufen jetzt mit der neuen Sitzung noch einmal (`api.test.ts`).
- 2026-12-23 Rot `vorartikel.spec` „Anfrage erfassen“: Fehler im Test. Er suchte den neuen Artikel auf der ersten Listenseite; dort fehlte er, sobald über 100 Artikel dalagen. Die Anfragetests ließen
  ihre Teile liegen, weil der Vertrieb sie nicht löschen darf. Jetzt räumt der Administrator auf, und der Test sucht nach seiner Kennung.
- 2026-12-23 Welle 3: 10 A2 Anfragemappe und A5 Zeichnungen auslesen; Release v2026.12.19.
- 2026-12-23 Welle 2: 8 Kalkulation Paket 3, 11a `partner` Pakete 1 und 2; Release v2026.12.18.
- 2026-12-23 `53300` („keine freien Verbindungen“) und der einmalige HTTP 500 einer Kalkulationsseite: der Auslöser war die Testumgebung (gemessen: ein Lauf der Datenbanktests 64, ein
  E2E-Lauf 12 von 97 Verbindungen; zwei Arbeitskopien mit Datenbanktests zugleich reichen). Beim Nachmessen fand sich ein Fehler im Programm: acht Endpunkte halten zwei Verbindungen; liefen so viele davon gleichzeitig, wie der Pool fasst, warteten alle
  aufeinander, bis jede Anfrage scheiterte. Jetzt begrenzt (am Endpunkt, beim Vorartikel im
  Dienst, weil andere Module ihn über den Vertrag rufen), in jedem Datenbanktest überwacht, Überlast als 503 in Klartext.
- 2026-12-22 Welle 1: 5b Fräsen und Bohren, 9 `dms`-Minimum, 9a `vorgang`-Kern und Automatik; Release v2026.12.17.
- 2026-12-22 Wackler `BetriebsdienstTests` „Festgehaltene_Datei…“: Fehler im Test. Er gab die festgehaltene Datei erst am Ende frei; las der Hintergrundaufruf sie gerade, scheiterte
  das Aufräumen des Ordners. Der Test wartet jetzt auf den Aufruf.
- 2026-12-22 `eae91ba` Paket 7b Listen seitenweise; Release v2026.12.16.
- 2026-12-22 `f003528` Paket 7a Update über die Oberfläche; Release v2026.12.15.
- 2026-12-22 `0c6dbc6` Paket R2 Fehler aus dem Praxisweg (2e.7). Release v2026.12.14.
- 2026-12-22 Wackler `artikelanlage.spec` „Nur Tastatur: Platte“: Fehler in MM01, nicht im Test. Die Überschrift stand schon, die Artikelarten kamen erst mit der Antwort des
  Servers; eine Ziffer dazwischen ging verloren. Jetzt werden Ziffer und Enter gemerkt und nach dem Laden ausgeführt (mit verzögerter Antwort nachgestellt; 20 von 20 grün).
- 2026-12-22 Datenbanktests ließen Schemas `t_…_material` zurück: `Einrichtung_ohne_Mandant…` räumte mit einer Handliste auf, in der `material` fehlte. Der Test
  arbeitet jetzt unterhalb des Fixture-Präfixes. In der Entwicklungsdatenbank liegen 110 alte, leere Schemas; Löschen nur nach Freigabe durch den Nutzer.
- 2026-12-22 `0671a25` Paket 5a Detailkalkulation je Technologie, Grundlage und Drehen (2e.6); Release v2026.12.13.
- 2026-12-22 `57ca5e1` Paket N3 geführte Artikelanlage (2e.5); Release v2026.12.12.
- 2026-12-22 Verbindungspool auf 60 begrenzt (Server erlaubt 100): unter Last warten Anfragen kurz, statt mit 53300 abgelehnt zu werden; gefunden durch den Nebenläufigkeitstest der Vorartikel.
- 2026-12-22 `3e3a269` Pakete N1+N2+A1 Nummernkreise, Artikelarten, Vorartikel (2e.4); Release v2026.12.11.
- 2026-12-22 `bebc1cd` Paket G2 Kalkulationsseite (2e.3); Release v2026.12.10.
- 2026-12-22 `75f9792` Paket G1 GUI-Rahmen (2e.2); Release v2026.12.9.
- 2026-12-22 `2e1de30` Paket R1 Funde der AV-Testrunde (2e.1); Release v2026.12.8.
- 2026-12-22 Sporadisch roter E2E „Direktlink“ (und „Anmelden, falsches Passwort“): Fehler im Server, nicht im Test. Stand nach einem Fehlversuch der Zähler nicht auf 0, setzte ihn jede richtige Anmeldung zurück; zwei gleichzeitige Anmeldungen desselben Benutzers stießen am Concurrency-Stempel zusammen und eine bekam 401. Gleichzeitige Fehlversuche zählten aus demselben Grund nicht alle (Kontosperre umgehbar). Jetzt Wiederholung mit frischem Stand; 120 von 120 Läufen ohne Retry grün.
- 2026-12-22 `e60c4ec` Kalkulation Paket 2 Schema als Daten (Backlog 4); Konzepte Artikelanlage, Anfragebearbeitung, Detailkalkulation je Technologie, Plattenbearbeitung; Release v2026.12.7.
- 2026-12-21 `ac4443d` Kalkulation Paket 1 Rechenkern (Backlog 3, Konzept kalkulation-ausbau.md); Release v2026.12.6.
- 2026-12-21 Sporadisch roter Kernel-Test `Preis_haengt_nicht_von_der_Einheit_der_Menge_ab`: Generator erzeugte Fälle über der Wertgrenze (Tonnen → mm²); Eigenschaft prüft jetzt, dass beide Wege die Grenze gleich melden.
- 2026-12-21 `f1252ed` Anmeldeseite nach Variante A (Entwurf und Gutachten 21.12.); Release v2026.12.5.
- 2026-12-21 `4ad60ca` Umgebungswahl Produktiv/Entwicklung bei der Anmeldung, dezentes Dev-Kennzeichen; Release v2026.12.4.
- 2026-12-21 `d6eb385` Kern-Datenmodell Paket B2: Betriebsmittel (CF01–CF03) und Energie (OP4E, CR02) in ressourcen.
- 2026-12-21 `21c61fe` Betrieb: einrichten scheiterte am ersten echten Lauf an einer psql-Abfrage (int || int); SQL jetzt gegen echtes PostgreSQL getestet; Release v2026.12.3.
- 2026-12-21 `d161ce5` fertigungsplanung → ressourcen, mit Umzug bestehender Installationen.
- 2026-12-21 `e8d17c5` Stufe 0 Plattform-Nachträge: Nummernkreise, Ereignisse mit Zusteller, erweitertes Manifest und Architekturtests, modulübergreifender Feldfilter, Erweiterungspunkte.
- 2026-12-21 `d11d14e` Kern-Datenmodell Paket B1: Chargen, Genealogie, Rezyklatanteil, Zeugnis, IRezyklatPruefung.
- 2026-12-21 Neues Repo: altes Repo heißt TW-ERP-alt (privat), neues privates TW-ERP mit bereinigter Historie, Tags und Releases (v2026.12.1 neu gebaut, Testversionen übertragen); CI und Release grün. Öffentlich schaltet der Nutzer.
- 2026-12-21 `14aceb9` Kern-Datenmodell Paket A: Mengen im Kernel, Modul Material (Werkstoff, Halbzeugform, Artikel), Artikelindex.
- 2026-12-21 `8121b41` Geschäftsunterlagen ins interne Repo ausgelagert, Historie bereinigt, README „Alle Rechte vorbehalten“ (Öffentlichschalten macht der Nutzer).
- 2026-12-21 `18e845c` Installation Paket 1: Prod/Dev getrennt, Umgebungsmarke, release.yml, twerp-betrieb, docs/BETRIEB.md.
- 2026-12-21 `bcc5670` Benutzerverwaltung Paket B: Oberfläche nach Recht, Feldfilter, Änderungsprotokoll, Mandantenverwaltung SCC4.
- 2026-12-21 `38ea925` Detailkalkulation Nacharbeit: Werkstoffgruppen P1–P4/N1–N3, Vorgaben je Arbeitsplatz, Schnittwertstand, Anzahl, Ausdrehen.
- 2026-12-21 `07d864b` Benutzerverwaltung Paket A: Anmeldung, Rollen je Mandant, Berechtigungen an jedem Endpunkt, SU01/PFCG, Demobenutzer.
- 2026-12-21 `e088778` Detailkalkulation Etappe 1: Drehen, Bohren/Gewinde, Planzeitbausteine, Schnittwerte KA11, Maschinendaten.
- 2026-12-21 `be99572` Kapazitätsübersicht CM01, Landesfeiertage, Schichtmodelle bearbeiten, gesperrte ausblenden.
- 2026-12-21 `272a27c` Kalkulation nutzt Arbeitsplätze; KA01/KA02/KA03, Direktlinks.
- 2026-12-21 `eb102bd` Arbeitsplatzstamm mit Kapazitäten (Modul Fertigungsplanung, CR01/CR02/OP4A/SCAL); Plan: Plantafel in Phase 2.
- 2026-12-21 `eb8d63c` Mutationsscore Kalkulation 98 % (31 neue Testmethoden).
- 2026-12-21 `c0beed1` Portable Testversion (ZIP mit PostgreSQL-Laufzeit), Release testversion-0.1.0-1.
- 2026-12-20 `5afbbe4` Projektgerüst: Kern, Kalkulation, Datenbank, Oberfläche, Prüfstufen, CI.
