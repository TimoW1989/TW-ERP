# Backlog

Arbeitsliste für die selbstständige Entwicklung. Oben steht, was als Nächstes kommt.
Jeder Punkt gilt erst als erledigt, wenn die Prüfstufen grün sind (`npm run test:all`,
`tools-dotnet/freigabe.ps1`), committet und gepusht ist. Erledigtes wandert mit Datum
und Commit nach unten.

Regeln:
- **Nutzerwünsche:** Jeder neue Wunsch oder jede Entscheidung des Nutzers kommt sofort in
  das interne Wunschregister (Register mit Status); dort wird nichts gestrichen.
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

1. **Detailkalkulation Etappe 1 (Drehen, Bohren/Gewinde, Planzeitbausteine)** – läuft. Danach
   Nacharbeit laut Gutachten: Werkstückwechsel/Spannen als Pflichtteil, Ebene Aufspannung,
   feinere Werkstoffgruppen, Arbeitsplatzart, Kurzbausteine.
   *Zwischenstand 21.12.2026 (Domain/Backend fertig, Oberfläche folgt):* Rechenkern persistenzfrei
   in `Kalkulation/Domain/Detail` mit 14 Elementtypen als Plug-ins (`IBearbeitungselement`, DI-Katalog;
   Fräsen kommt als weitere Klassen dazu). Gutachten eingearbeitet: **Aufspannung** als Ebene
   (Elemente je Aufspannung, eigener Rüstanteil), **Werkstückwechsel je Aufspannung Pflicht**
   (leer = Fehler, 0 s = Warnung, 2. Aufspannung = Umspannen), **Plandrehen/Abstechen mit n max
   abschnittsweise** (Grenz-Ø, Referenzfall Ø30: 0,0151 statt 0,0125 min). Schnittwerttabelle je
   Mandant mit Herkunft je Zeile (208 Richtwerte für ISO P–H und Kunststoff KW/KT, „Richtwert, firmenspezifisch anpassen“, eigene
   Werte = „Firma“; Spalten fz, z, ae für Fräsen), Maschinendaten am Arbeitsplatz (n max, kW,
   Werkzeugwechsel) über den Vertrag, Detail als jsonb am Arbeitsgang mit Kennzeichen
   „übersteuert“, Bausteinbibliothek, Demo „Welle Ø40×120 C45“ (tr 50, te 2,53 min).
   API: `detail/stamm`, `detail/berechnen`, `{id}/arbeitsgaenge/{nr}/detail`, `schnittwerte`,
   `detail/vorlagen`. Offen danach: gespeicherte Rechnung „Stand von damals“ (Gutachten),
   Drehzahlwarnung je Detail zusammenfassen, Ausdrehen und „Anzahl“ an jedem Typ.
2. **Benutzerverwaltung** (Nutzer 21.12.2026: vorgezogen). Paket A: Anmeldung (ASP.NET Core
   Identity, Cookie, Passwort-Hash), Benutzer, Rollen, Berechtigungen je Modul und Aktion (jedes
   Modul meldet seine Berechtigungen im Manifest an), Prüfung serverseitig an jedem Endpunkt
   (Architekturtest: kein Endpunkt ohne Berechtigung), Mandant aus der Anmeldung statt Header,
   Verwaltung (Benutzer/Rollen), mitgelieferte Rollen Administrator, Kalkulator,
   Arbeitsvorbereitung, Vertrieb, Werker, Nur lesen; Demobenutzer je Rolle. Paket B: Oberfläche
   nach Berechtigung (Kacheln/Knöpfe/T-Codes), sensible Felder (Stundensätze, Zuschläge, Gewinn),
   Werker-Anmeldung per PIN/Ausweis an registrierten Terminal-Geräten, Änderungsprotokoll.
   Später optional: Windows-/AD-Anmeldung. Einheitliche T-Codes (CR01 = anlegen wie SAP).
2b. **Kern-Datenmodell** (Querschnitt): Mengeneinheiten
   mit Umrechnung (Stk, kg, m, m², Dicke × Dichte), Chargen (mehrstufig), Betriebsmittel als zweite
   Ressource neben der Maschine (Werkzeug/Form, Pressform, Gehänge, Peripherie), Kostenart Energie.
   Früh, weil späteres Nachrüsten jede Tabelle trifft.
3. **Rechenkern berichtigen:** intern ungerundet rechnen, erst im Ergebnis runden; Preiseinheit
   (je 1/100/1000 Stk) für Kleinteile; getrennte Sätze Maschine/Lohn und Rüsten/Laufen;
   Einmalkosten (Programmierung, Vorrichtung, Werkzeug) wahlweise separat ausweisen statt
   umlegen; Mindestpreis/Mindermenge bei Fremdleistung; Fremdleistung nach Gewicht (Verzinken extern, €/kg
   mit Mindestpreis); Kalkulationsbaustein Pulverbeschichtung (m², Schichtdicke, Pulverpreis,
   Auftragswirkungsgrad, Farbwechsel). Referenzwerte neu festlegen.
4. **Kalkulationsschema als Daten je Mandant** (Zeilen, Basen, Sätze konfigurierbar) und
   Ergebnis-Schnappschuss beim Sichern.
5. **Datenmodell Kalkulationskopf:** Kunde, Anfrage, Zeichnungsnummer/Index, Status und
   Versionen, Staffelmengen am Kopf, Baugruppenbaum (mehrstufig), Fremdleistung als Arbeitsgang.
6. **Detailkalkulation Fräsen** (Nutzerwunsch: noch Phase 1).
7. **Bedienung wie ein Werkzeug:** Raster mit Tastatur (Pfeile, Enter, Einfg/Entf), Undo,
   Rückfrage bei ungesicherten Änderungen, fixierter Kopf mit Ergebnis, Druckansicht/PDF.
8. **Material strukturiert:** Werkstoffstamm (Dichte, Preis/kg, Werkstoffgruppe), Halbzeuge
   (Stange, Blech, Rohr), Rohteilberechnung mit Zugabe/Verschnitt; Blech: Tafel, Verschnitt.
9. **Generische Liste** (Sortierung, Filter, Spaltenauswahl, Layouts speichern, Export CSV/Excel)
   und **Ähnlichkeitssuche** für Kalkulationen.
10. **Kunden und Angebot:** Kunde, Ansprechpartner, Angebot mit Positionen aus Kalkulationen und
    Staffel, Angebots-PDF, Nachfasstermin; Import (Kunden, Arbeitsplätze, Material per CSV/Excel).
11. **Designsystem-Nachträge:** fehlende Tokens, Brand Book „Einheit in Zellen“ klären,
    „Klassische Ansicht“ und Kacheln „Noch nicht installiert“ streichen.
12. **Technologiedaten Laser/Kanten als Kurzbausteine**, DXF-Schnittlänge für Laserteile.
13. **Auftrag und Arbeitsplan**, **Terminierung und Plantafel** (Nutzer 21.12.: bleibt Phase 2),
    Lieferschein, **Serverinstallation und Update**: TW-ERP als Windows-Dienst (Host + PostgreSQL)
    auf einem Server im Firmennetz, Zugriff aller Arbeitsplätze per Browser; HTTPS im LAN
    (eigenes Zertifikat), Einzelplatz = dieselbe Installation auf einem PC; Werker-Tablets im
    Kiosk-Modus (Android: Kiosk-Browser/MDM, iPad: geführter Zugriff, Windows: zugewiesener
    Zugriff) mit Anmeldung per PIN/Ausweis; Update per Installer/Migration-Bundle.
14. **Faktura als eigenes Paket** (Nutzer 21.12.: aus dem MVP herausgelöst): Rechnung,
    XRechnung/ZUGFeRD, DATEV-Export – dann vollständig. Bis dahin Übergabe an vorhandene Faktura
    (Export der Auftrags-/Lieferdaten).

Rahmen: TW-ERP ist ein ERP für Lohnfertigung (Metall und Kunststoff); fachliche Hintergründe im internen Repo.

## Vom Nutzer gewünscht

- **Detailkalkulation von Arbeitsgängen** (wie HSI Kalk): Im Arbeitsgang eine Detailkalkulation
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

- Arbeitsplatz: Kapazitätsvorschau zeigt erst nach dem Sichern den neuen Stand (live rechnen).
- Betriebskalender: Landesfeiertage je Bundesland, 24./31.12. und halbe Tage vorschlagen.
- Schichtmodelle bearbeiten (bisher nur anlegen/löschen; API kann PUT).
- Arbeitsplatzliste: gesperrte ausblenden/filtern.
- Kapazität je Arbeitsplatzgruppe und Woche als Übersicht (Vorstufe Plantafel).
- Kalkulation: Arbeitsplatz löschen prüft nicht, ob Kalkulationen ihn nutzen (nur Hinweis „nicht im Stamm“);
  Verwendungsnachweis über einen Vertrag der Kalkulation.
- Kalkulation: Arbeitsgänge per Drag & Drop umsortieren; Spaltenbreiten der AG-Tabelle (Bezeichnung breiter).
- Kalkulation: ungesicherte Änderungen beim Verlassen (F3, Kachel) nicht abgefragt.
- Kalkulationsliste: Filter nach Datum/Status, Spalte Kunde/Anfrage (mit Vertrieb, Punkt 8).

## Annahmen

- Benutzerverwaltung nach Konzept `docs/konzepte/benutzerverwaltung.md` (Fable, 21.12.): Cookie-Sitzung mit SameSite=Strict, CSRF-Schutz über Pflichtkopf `X-TW-Anfrage` + `Sec-Fetch-Site` statt Antiforgery-Token (gleichwertig für eine SPA im Firmennetz). Demobenutzer mit bekannten Passwörtern nur im Demomandanten; bei Serverinstallation Demobenutzer sperren bzw. Passwortwechsel erzwingen.
- Kapazität je Tag = Schichtstunden ohne Pausen × Plätze × Nutzungsgrad, kaufmännisch auf 2 Stellen; Wochen summieren die gerundeten Tage.
- Schicht über Mitternacht zählt zum Beginntag. Arbeitsplatznummer nach dem Anlegen nicht änderbar.
- Gruppen und Schichtmodelle pflegt die Transaktion OP4A, den Betriebskalender SCAL.
- Kalkulation → Fertigungsplanung nur über Contracts (fachlicher Schlüssel Arbeitsplatznummer, kein Fremdschlüssel).
  Stammsatz = Maschine + Lohn; „bestehender“ AG = gleiche AG-Nummer und gleicher Arbeitsplatz in der bisherigen
  Fassung. Gesperrte Plätze bleiben in bestehenden Kalkulationen gültig; Kopie („Als Vorlage“) prüft wie neu.
- Kalkulationsnummer: fortlaufend je Mandant ab 1; KA01 startet leer mit Standardzuschlägen 8/10/9/6/12/2 %.

## Erledigt

- 2026-12-21 `eb102bd` Arbeitsplatzstamm mit Kapazitäten (Modul Fertigungsplanung, CR01/CR02/OP4A/SCAL); Plan: Plantafel in Phase 2.
- 2026-12-21 `eb8d63c` Mutationsscore Kalkulation 98 % (31 neue Testmethoden).
- 2026-12-21 `c0beed1` Portable Testversion (ZIP mit PostgreSQL-Laufzeit), Release testversion-0.1.0-1.
- 2026-12-20 `5afbbe4` Projektgerüst: Kern, Kalkulation, Datenbank, Oberfläche, Prüfstufen, CI.
