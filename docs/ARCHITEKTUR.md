# Architektur TW-ERP

IST-Stand 21.12.2026, abgeleitet aus dem Code (`src/`, `tests/TwErp.ArchitectureTests`). Regeln dazu:
[LEITPLANKEN.md](LEITPLANKEN.md) (Technik T1–T19), Einzelheiten zu Modulgrenzen und Migrationen:
[ENTWICKLUNG.md](ENTWICKLUNG.md#modulgrenzen-und-contracts). Bei jeder Änderung an Modulen, Schemas oder Verträgen
wird diese Karte im selben Commit nachgezogen.

## Bauform

Modularer Monolith: **ein** Host-Prozess (ASP.NET Core, .NET 10) mit der gebauten Oberfläche (React, Vite →
`src/Host/TwErp.Host/wwwroot`) und **einer** PostgreSQL-Datenbank mit einem Schema je Modul. Fachmodule
implementieren `IModule` und werden im Host über den `ModuleCatalog` geladen (sortiert nach `DependsOn`, Prüfung
der Berechtigungen beim Start). Daneben steht das eigenständige Betriebswerkzeug `twerp-betrieb`.

## Bausteine

| Baustein | Projekt | Schema / Tabellen | Bietet an | Nutzt |
|---|---|---|---|---|
| Kern (technisch, persistenzfrei) | `src/Kernel/TwErp.Kernel` | – | `IModule`, `ModuleManifest`, `ModuleCatalog`; Mengen (`Einheiten`, `Menge`, `Umrechner`, `Preis`, `Artikelumrechnung`, `IZaehleinheiten`, `IEinheitenverwendung`); Sicherheit (`Berechtigung`, `Systemrollen`, `Kernberechtigungen`, `Berechtigungskatalog`, Endpunktschutz `.Berechtigung/.Anonym/.NurAngemeldet`, `Feldfilter`); Mandant (`Mandant`, `IMandantKontext`, `IMandantVerzeichnis`); Persistenzschnittstellen (`DatenbankOptionen`, `IModulDatenbank`, `IDemodaten`); `UmgebungOptionen` | – |
| Kernpersistenz | `src/Kernel/TwErp.Kernel.Data` | `kern`: `mandant`, `installation` (Umgebungsmarke), `mengeneinheit`, `aenderung` | `ModulDbContext` (eigenes Schema, eigene Migrationshistorie, snake_case, Mandantenfilter für `IMandantEigen`, Änderungsprotokoll in derselben Transaktion), Attribute `[Protokolliert]`, `[ProtokollTeil]`, `[NichtProtokolliert]`, `[OhneWert]`, `[Feldberechtigung]`; `DemoMandant` (Mandant 900); `Installation` (Umgebungsmarke, Gesundheit); Schemapräfix für Tests; API `/api/system/mengeneinheiten` | Kern |
| Benutzerverwaltung (im Kern) | `src/Kernel/TwErp.Kernel.Data/Benutzer` | `benutzer`: `benutzer`, `benutzer_mandant`, `rolle`, `rolle_berechtigung`, `benutzer_rolle`, `benutzer_login`, `benutzer_claim`, `benutzer_token`, `anmeldeereignis`, `einstellung`, `schluessel`, `aenderung` | Anmeldung (ASP.NET Core Identity, Cookie), Berechtigungsprüfung, Demobenutzer, Ersteinrichtung; API `/api/system` (Anmeldung, `benutzer`, `rollen`, `mandantenverwaltung`, `protokoll`, `anmeldeprotokoll`) | Kern |
| Modul Material | `src/Modules/Material/TwErp.Material` | `material`: `werkstoff`, `artikel`, `artikel_index`, `artikel_einheit`, `charge`, `chargenbezug`, `zeugnis`, `zeugnis_charge`, `aenderung` | API `/api/material`; implementiert `IEinheitenverwendung` (Kern), `IWerkstoffAuskunft`, `IArtikelAuskunft`, `IChargenAuskunft`, `IRezyklatPruefung` | Kern, eigene Contracts |
| Vertrag Material | `src/Modules/Material/TwErp.Material.Contracts` | – | `IWerkstoffAuskunft`, `IArtikelAuskunft`, `IChargenAuskunft`, `IRezyklatPruefung`, `WerkstoffInfo`, `ArtikelInfo`, `ChargeInfo`, `Chargenknoten`, `ZeugnisInfo`, `Abnehmer`/`Rezyklatvorgabe`, `Rezyklatbefund`, `Zerspanungsgruppe` (Kennungen der Schnittwerttabelle) | `TwErp.Kernel` |
| Modul Fertigungsplanung | `src/Modules/Fertigungsplanung/TwErp.Fertigungsplanung` | `fertigungsplanung`: `arbeitsplatzgruppe`, `schichtmodell`, `arbeitsplatz`, `kalendertag`, `aenderung` | API `/api/fertigungsplanung` (Arbeitsplätze, Gruppen, Schichtmodelle, Kalender, Feiertage, Kapazität); implementiert `IArbeitsplatzAuskunft` | Kern, eigene Contracts |
| Vertrag Fertigungsplanung | `src/Modules/Fertigungsplanung/TwErp.Fertigungsplanung.Contracts` | – | `IArbeitsplatzAuskunft`, `ArbeitsplatzInfo`, `Zeitvorgaben` | – (keine Referenz) |
| Modul Kalkulation | `src/Modules/Kalkulation/TwErp.Kalkulation` | `kalkulation`: `kalkulation`, `arbeitsgang`, `schnittwert`, `bausteinvorlage`, `fremdleistung`, `aenderung` | API `/api/kalkulation` (Zuschlagskalkulation, gespeicherte Kalkulationen, Detailkalkulation, Schnittwerte); Elementtypen der Detailkalkulation als Plug-ins (`IBearbeitungselement`); kein eigener Vertrag | Kern, `TwErp.Fertigungsplanung.Contracts` (optional per `GetService`) |
| Host | `src/Host/TwErp.Host` | – | Webhost: Pipeline (Weiterleitung, Fehler, statische Oberfläche, Rate-Limit, Anmeldung, CSRF, Autorisierung, Feldfilter), `/api/system`, `/health`, Demodaten zurücksetzen; Befehle `--version`, `migrieren [--marke-setzen] --konfig`; Windows-Dienst bzw. systemd | Kern, Kernpersistenz, alle Fachmodule |
| Betriebswerkzeug | `src/Betrieb/TwErp.Betrieb` (`twerp-betrieb`) | – (eigener PostgreSQL-Cluster je Umgebung) | `einrichten`, `status`, `aktualisieren`, `zurueck`, `sichern` je `--umgebung prod\|dev`; Freigaberegel „erst Dev, dann Prod“; Release-Quelle GitHub oder Ordner | – (keine Projektreferenz, startet den Host als Prozess) |
| Oberfläche | `web/` | – | Seiten unter `web/src/pages`, T-Codes und Rechte je Route in `web/src/lib/router.ts` | API des Hosts |

Jedes Fachmodul und die Kernpersistenz implementieren `IDemodaten` (Demomandant 900).

### Wer nutzt wessen Vertrag

| Nutzer | Vertrag / Schnittstelle | Anbieter | Zweck |
|---|---|---|---|
| Kalkulation | `IArbeitsplatzAuskunft` | Fertigungsplanung | Stundensatz, Maschinendaten und Zeitvorgaben je Arbeitsplatznummer |
| Kern (`/api/system/mengeneinheiten`) | `IEinheitenverwendung` | Material | eigene Zähleinheit in Verwendung → nicht löschbar |
| – (noch kein Fachmodul) | `IWerkstoffAuskunft`, `IArtikelAuskunft`, `IChargenAuskunft`, `IRezyklatPruefung` | Material | vorbereitet für Kalkulation (strukturierte Materialposition), Kunde/Auftrag/Versand (Rezyklatsperre je Abnehmer), Lager und Qualität |
| Host-Tests | `Zerspanungsgruppe.Alle` | Material | muss zur Schnittwerttabelle der Kalkulation passen |

### Transaktionscodes je Baustein

| Baustein | T-Codes |
|---|---|
| Kern / System | `SU01` Benutzer, `SU3` eigenes Passwort, `PFCG` Rollen, `SCC4` Mandanten, `CUNI` Mengeneinheiten |
| Material | `MW01`/`MW02` Werkstoff, `MM01`/`MM02`/`MM03` Artikel, `MSC1`/`MSC2`/`MSC3` Charge, `MB56` Verwendungsnachweis |
| Fertigungsplanung | `CR01`/`CR02` Arbeitsplätze, `OP4A` Gruppen und Schichtmodelle, `SCAL` Betriebskalender, `CM01` Kapazitätsübersicht |
| Kalkulation | `KA01` anlegen, `KA02` ändern, `KA03` anzeigen (beide über die Kalkulationsliste), `KA11` Schnittwerte |

### Architekturtests

`tests/TwErp.ArchitectureTests`: `ModulgrenzenTests` (Fachmodul nur Kern + Contracts, Contracts persistenzfrei und
implementiert, Material kennt kein Fachmodul, Kern kennt kein Fachmodul, `Domain/` persistenzfrei, Mengen ohne
`double`, Schema und Migrationshistorie je DbContext, Migrationen passen zum Modell, eindeutige Kennungen),
`EndpunktschutzTests` (Schutzart je Endpunkt, Schlüssel im Katalog und im Modul der Route, Rollentabelle, keine
Testköpfe im Produktivcode), `ModuleCatalogTests` (Abhängigkeiten, Kreise, Doppelte).

## Diagramm

```mermaid
flowchart LR
  subgraph Betrieb
    BT["twerp-betrieb<br/>einrichten · aktualisieren · zurueck · sichern"]
  end
  subgraph Host["TwErp.Host"]
    WEB["Oberfläche (wwwroot)"]
    SYS["/api/system, /health"]
  end
  subgraph Kern["Kern"]
    K["TwErp.Kernel<br/>Module · Mengen · Sicherheit · Mandant"]
    KD["TwErp.Kernel.Data<br/>ModulDbContext · Protokoll · Benutzer"]
  end
  subgraph Module["Fachmodule"]
    MAT["Material"]
    MATC(["Material.Contracts"])
    FP["Fertigungsplanung"]
    FPC(["Fertigungsplanung.Contracts"])
    KAL["Kalkulation"]
  end
  subgraph DB["PostgreSQL (je Umgebung)"]
    S1[("kern")]
    S2[("benutzer")]
    S3[("material")]
    S4[("fertigungsplanung")]
    S5[("kalkulation")]
  end

  BT -. startet / migriert .-> Host
  Host --> K & KD & MAT & FP & KAL
  KD --> K
  MAT --> K & KD & MATC
  MATC --> K
  FP --> K & KD & FPC
  KAL --> K & KD
  KAL -- IArbeitsplatzAuskunft --> FPC
  MAT -. implementiert IEinheitenverwendung .-> K
  KD --- S1 & S2
  MAT --- S3
  FP --- S4
  KAL --- S5
```

## Geplant

Nur Namen, Einzelheiten in den Konzepten und im Backlog; Schema und Vertrag erst mit dem Konzept des Moduls.

- **dms** – Dokumente mit Version am Vorgang, Zeichnungen mit Index am Artikel, Volltextsuche.
- **vorgang** – Anliegen, Rückfragen und Entscheidungen am Objekt mit Posteingang und Verlauf ([Konzept](konzepte/vorgangskommunikation.md)).
- **kunden / angebot** – Kunden, Ansprechpartner, Nachfassen und Angebote inklusive Zuschnittpositionen und Preisblättern.
- **auftrag** – Kundenauftrag bis Lieferschein, speichert Artikel + Index.
- **plantafel** – Belegung der Arbeitsplätze nach Bereichen, in der Fertigungsplanung (Kapazität dort).
- **Chargen, Zeugnisse, Rezyklatprüfung** – Ausbau des Moduls Material ([Konzept](konzepte/kern-datenmodell.md), Paket B).
- **Betriebsmittel, Energie** – Ausbau der Fertigungsplanung (Paket B).
- **werker-terminal** – Rückmeldung, Zeichnungen und Prüfpläne an der Maschine, Anmeldung per PIN/Ausweis.
- **einkauf, lager/versand, qualität, faktura, personal** – spätere Phasen laut Backlog.
