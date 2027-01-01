# Architektur TW-ERP

IST-Stand 24.12.2026, abgeleitet aus dem Code (`src/`, `tests/TwErp.ArchitectureTests`). Regeln dazu:
[LEITPLANKEN.md](LEITPLANKEN.md) (Technik T1–T19), Einzelheiten zu Modulgrenzen und Migrationen:
[ENTWICKLUNG.md](ENTWICKLUNG.md#modulgrenzen-und-contracts). Bei jeder Änderung an Modulen, Schemas oder Verträgen
wird diese Karte im selben Commit nachgezogen.

## Bauform

Modularer Monolith: **ein** Host-Prozess (ASP.NET Core, .NET 10) mit der gebauten Oberfläche (React, Vite →
`src/Host/TwErp.Host/wwwroot`) und **einer** PostgreSQL-Datenbank mit einem Schema je Modul. Fachmodule
implementieren `IModule` und werden im Host über den `ModuleCatalog` geladen (sortiert nach `DependsOn` und `Nutzt`,
Prüfung von Berechtigungen, Ereignissen, Nummernkreisen und T-Codes beim Start). Das `ModuleManifest` nennt Schicht,
genutzte Module, veröffentlichte und abonnierte Ereignisse, Vorgangstypen, Nummernkreise, T-Codes und frühere Kennungen (Umbenennung eines Moduls). Daneben steht das eigenständige Betriebswerkzeug `twerp-betrieb`.

## Bausteine

| Baustein | Projekt | Schema / Tabellen | Bietet an | Nutzt |
|---|---|---|---|---|
| Kern (technisch, persistenzfrei) | `src/Kernel/TwErp.Kernel` | – | `IModule`, `ModuleManifest`, `ModuleCatalog`, `Schicht`/`Schichtregel`, `[Erweiterungspunkt]`, `Transaktionscode`, `Vorgangstyp`; `Objektbezug` mit Erweiterungspunkt `IObjektbezugAufloeser` (Bezeichnung und Transaktion, nur was der Benutzer sehen darf); Automatiken (`AutomatikDefinition` im Manifest, `IAutomatiken`, `IVorschlaege`, Erweiterungspunkt `IAutomatikbeobachter`); `IBenutzerverzeichnis`; Nummern (`INummernkreise`, `NummernkreisDefinition` mit optionalem Bereich, `Nummernbereiche`, `Nummernformat`, Erweiterungspunkt `INummernkreisBestand`); Ereignisse (`IEreignis`, `[Ereignis]`, `IEreignisbehandler<T>`, `Ereigniskontext`); Erweiterungspunkt `IBetriebskalender`; Mengen (`Einheiten`, `Menge`, `Umrechner`, `Preis`, `Artikelumrechnung`, `IZaehleinheiten`, `IEinheitenverwendung`); Sicherheit (`Berechtigung`, `Systemrollen`, `Kernberechtigungen`, `Berechtigungskatalog`, Endpunktschutz `.Berechtigung/.Anonym/.NurAngemeldet`, `Feldfilter`, `[Feldrecht]`); Listen (`Listenanfrage`, `Listenseite<T>`, `Listensortierung<T>`, `.Seitenweise<T>()`: Grenzen, Feldrecht beim Sortieren); Mandant (`Mandant`, `IMandantKontext`, `IMandantVerzeichnis`, `Systemkontext` für Hintergrundarbeit); Umbenennung (`ModuleManifest.FruehereKennungen`, `ModuleCatalog.Umgeschrieben`); Persistenzschnittstellen (`DatenbankOptionen`, `IModulDatenbank`, `IDemodaten`); `UmgebungOptionen` | – |
| Kernpersistenz | `src/Kernel/TwErp.Kernel.Data` | `kern`: `mandant`, `installation` (Umgebungsmarke), `mengeneinheit`, `nummernkreis`, `automatik`, `vorschlag`, `updatelauf`, `updateeinstellung`, `aenderung`, `ausgang`, `eingang` | `ModulDbContext` (eigenes Schema, eigene Migrationshistorie, snake_case, strenger Mandantenfilter für `IMandantEigen` – ohne Mandant Ausnahme, Änderungsprotokoll und Ausgangsbuch `Veroeffentlichen` in derselben Transaktion), `Nummernkreisdienst` (`INummernkreise`: Bereich, Stand, Warnschwelle je Mandant), `Nummernkreispflege` (SNRO, API `/api/system/nummernkreise`), `Ereigniszusteller` (Hintergrunddienst, `Ereignisbehandler<T,TDb>` mit Eingangsbuch), Attribute `[Protokolliert]`, `[ProtokollTeil]`, `[NichtProtokolliert]`, `[OhneWert]`, `[Feldberechtigung]`; `DemoMandant` (Mandant 900); `Installation` (Umgebungsmarke, Gesundheit); `Schemaumzug` (früheres Schema eines umbenannten Moduls vor den Migrationen per `ALTER SCHEMA … RENAME` übernehmen, samt Historie und Protokoll); Schemapräfix für Tests; Listen (`SeiteAsync`) und Suche (`Suchfilter`, `Suchspalte`: berechnete Spalte mit Trigramm-Index, Erweiterung `pg_trgm` im Schema `public`); API `/api/system/mengeneinheiten`; Automatiken (SM36, API `/api/system/automatiken`: Schalter je Mandant, Vorschlagsspeicher; Protokollzeilen nennen die Automatik); Update über die Oberfläche (`Updatesteuerung`, Hintergrunddienst `Updatewaechter`, API `/api/system/update`) | Kern, `TwErp.Betrieb.Vertrag` |
| Benutzerverwaltung (im Kern) | `src/Kernel/TwErp.Kernel.Data/Benutzer` | `benutzer`: `benutzer`, `benutzer_mandant`, `rolle`, `rolle_berechtigung`, `benutzer_rolle`, `benutzer_login`, `benutzer_claim`, `benutzer_token`, `anmeldeereignis`, `einstellung`, `schluessel`, `aenderung`, `ausgang`, `eingang` | Anmeldung (ASP.NET Core Identity, Cookie), Berechtigungsprüfung, Demobenutzer, Ersteinrichtung, Rechte umbenannter Module beim Start umschreiben; API `/api/system` (Anmeldung, `benutzer`, `rollen`, `mandantenverwaltung`, `protokoll`, `anmeldeprotokoll`) | Kern |
| Modul Vorgang | `src/Modules/Vorgang/TwErp.Vorgang` | `vorgang`: `aufgabe`, `verlauf`, `rueckfrage`, `rueckfragebeitrag`, `rueckfragebeleg`, `vertretung`, `einstellung`, `typeinstellung`, `eskalation`, `waechterlauf`, `aenderung`, `ausgang`, `eingang` | Schicht Plattform; API `/api/vorgang` (Aufgaben, Rückfragen, Vertretungen, Zähler, Einstellungen); `Fristenwaechter` als Hintergrunddienst (Abgleich der Automatiken, Eskalation; je Mandant eine Sperre in der Datenbank, auch bei mehreren Host-Instanzen); Fristen in Arbeitszeit; implementiert `IAufgaben`, `IAufgabenanstoss`, `IAutomatikbeobachter` (Kern); kennt kein Fachmodul | Kern, eigene Contracts, `IBetriebskalender` (optional) |
| Vertrag Vorgang | `src/Modules/Vorgang/TwErp.Vorgang.Contracts` | – | Kommando `IAufgaben` (`Aufgabenauftrag`, `Aufgabeninfo`, `Aufgabenstatus`), `IAufgabenanstoss`; Erweiterungspunkte `IAufgabenquelle` (`Aufgabensoll`) und `IRueckfragenobjekt`; Kommandos `IRueckfragen`, `IDemofragen`; Ereignis `RueckfrageEntschieden` | `TwErp.Kernel` |
| Modul Dokumente | `src/Modules/Dms/TwErp.Dms` | `dms`: `dokument`, `dokumentversion`, `datei`, `dateiblock` (Inhalt), `schriftfeldvorlage`, `schriftfeldbestaetigung`, `aenderung`, `ausgang`, `eingang` | Schicht Plattform; API `/api/dms`; Dokumente mit Versionen an einem `Objektbezug`, Inhalt je Mandant und Prüfsumme einmal; Eingang für Dateien ohne Objekt (`Eingangsputz` räumt stündlich); liest Zeichnungen über den Leseprozess (Automatik `dms.zeichnung.auslesen`); implementiert `IDokumente`, `IDokumentablage`, `IDokumenteingang`, `IZeichnungsauslesung`; Rechte über `IDokumentobjekt` ([Konzept](konzepte/dokumente.md)) | Kern, eigener Vertrag |
| Leseprozess | `src/Auslesen/TwErp.Auslesen` | – | `twerp-auslesen`: eigenes Programm neben dem Host, liest je Aufruf eine fremde Datei (PDF, Bild, STEP, E-Mail) eingesperrt, ohne Netz und ohne Schreibzugriff; kein Modul, teilt mit `dms` nur `Rohformat.cs` | PDFium, Tesseract (nativ) |
| Vertrag Dokumente | `src/Modules/Dms/TwErp.Dms.Contracts` | – | `IDokumente` (Auskunft), `IDokumentablage`, `IDokumenteingang` (Kommandos), `IZeichnungsauslesung` (`Ausleseergebnis`, `Feldergebnis`, `Fundstelle`), `IMailauslesung` (`Schriftstueck`: Mail oder Brief als Zeilen und Tabellen), Erweiterungspunkt `IDokumentobjekt`, `Dokumentverweis`, `DokumentInfo`, `Dokumentart` | `TwErp.Kernel` |
| Modul Belegdruck | `src/Modules/Druck/TwErp.Druck` | `druck`: `firma`, `vertretung`, `bankverbindung`, `briefkopf`, `logo`, `textbaustein`, `aenderung`, `ausgang`, `eingang` | Schicht Plattform; API `/api/druck`; erzeugt aus einem neutralen Belegmodell ein PDF (Briefkopf, Übertrag, wiederholter Kopf, Seitenfuß; Deutsch und Englisch, Schriften eingebettet), pflegt Firmendaten und Bankverbindungen (OX02), Briefkopf mit Logo und Textbausteine (OVT1) je Mandant, prüft Pflichtangaben je Belegart, kennzeichnet Demobelege, Muster-Beleg; implementiert `IBelegdruck`, `IBelegtexte`, `IPartnerbezug` (Kern). Legt nichts ab: Das Ablegen über `IDokumentablage` macht das Fachmodul | Kern, eigener Vertrag; PdfPig |
| Vertrag Belegdruck | `src/Modules/Druck/TwErp.Druck.Contracts` | – | `IBelegdruck` (`Beleg`, `Belegposition`, `Mengenzeile`, `Summenzeile`, `Pflichtangabe`, `Druckergebnis` mit `FehlendeAngabe`), `IBelegtexte` (`Belegtext`, `Belegtextwerte`), `Belegart`, `Textplatz` | `TwErp.Kernel` |
| Modul Material | `src/Modules/Material/TwErp.Material` | `material`: `werkstoff`, `sorte`, `artikel`, `artikel_index`, `artikel_einheit`, `charge`, `chargenbezug`, `zeugnis`, `zeugnis_charge`, `belegangabe`, `zuschnittvorgabe`, `einstellung`, `aenderung`, `ausgang`, `eingang` | Schicht Stammdaten; API `/api/material`; Nummernkreise `material.charge` (`{JJ}-{N:6}`) und je Artikelart `material.artikel.<art>` (1xxxxxxx … 9xxxxxxx); veröffentlicht `material.artikelindex.freigegeben`, `.gesperrt`, `.nachgereicht`, `material.artikel.freigegeben`, `material.charge.gesperrt` und `.freigegeben`; Kommandos `IVorartikel`, `IChargen`; Erweiterungspunkte `IArtikelverwendung`, `IChargenverwendung`; implementiert `IEinheitenverwendung`, `INummernkreisBestand` (Kern), `IWerkstoffAuskunft`, `IArtikelAuskunft`, `IChargenAuskunft`, `IRezyklatPruefung`, `IObjektbezugAufloeser`, `IDokumentobjekt` (Zeichnungsindex), `IAufgabenquelle` (Automatik `material.freigabe.melden`) | Kern, eigene Contracts, `TwErp.Dms.Contracts`, `TwErp.Vorgang.Contracts` (Manifest `Nutzt`) |
| Vertrag Material | `src/Modules/Material/TwErp.Material.Contracts` | – | `IWerkstoffAuskunft`, `IArtikelAuskunft`, `IChargenAuskunft`, `IRezyklatPruefung`, `IPositionsangaben` (`Positionsanfrage`, `Positionsangaben`, `Artikelangabe`), `IVerschnittrechner` (`Verschnittauftrag`, `Verschnittergebnis`, `Plattenplan`), `IZuschnittvorgaben`, `IChargen` (Chargen, die ein Beleg führt: `Losvorgabe`, `Reststueck`, `Chargenlage`), `IChargenverwendung`, `IVorartikel` (`Vorartikelauftrag`, `Vorartikelergebnis`, `Vorartikelabweichung`, `Werkstoffvorschlag`), `IArtikelverwendung`, `WerkstoffInfo`, `ArtikelInfo` (mit Status), `ChargeInfo`, `Chargenknoten`, `ZeugnisInfo`, `Abnehmer`/`Rezyklatvorgabe`, `Rezyklatbefund`, `Zerspanungsgruppe` (Kennungen der Schnittwerttabelle); Ereignisse `ArtikelindexFreigegeben`, `ArtikelFreigegeben` | `TwErp.Kernel` |
| Modul Ressourcen | `src/Modules/Ressourcen/TwErp.Ressourcen` | `ressourcen`: `arbeitsplatzgruppe`, `schichtmodell`, `arbeitsplatz` (mit Energiebedarf als jsonb), `kalendertag`, `betriebsmittel`, `energiepreis`, `presszeit`, `aenderung`, `ausgang`, `eingang` | Schicht Stammdaten; API `/api/ressourcen` (Arbeitsplätze, Gruppen, Schichtmodelle, Kalender, Feiertage, Kapazität, Betriebsmittel, Energiepreise, Energie je Arbeitsplatz, Presszeiten mit Auskunft „Welche Presse kann das?“); Nummernkreis `ressourcen.betriebsmittel` (`BM-NNNNN`, implementiert `INummernkreisBestand`); implementiert `IArbeitsplatzAuskunft`, `IBetriebsmittelAuskunft`, `IEnergieAuskunft` und `IBetriebskalender` (Kern: Mo–Fr ohne Kalendertage); fragt vor dem Löschen eines Arbeitsplatzes alle `IArbeitsplatzverwendung`; Kapazitätsabgleich `CM01` vorerst hier (zieht mit `plantafel` um); `IObjektbezugAufloeser`, `IAufgabenquelle` (Automatik `ressourcen.pruefung.erinnern`); bis v2026.12.1 Kennung `fertigungsplanung` (Manifest `FruehereKennungen`, Umzug beim Migrieren) | Kern, eigene Contracts, `TwErp.Vorgang.Contracts`, `TwErp.Material.Contracts` (Manifest `Nutzt`) |
| Vertrag Ressourcen | `src/Modules/Ressourcen/TwErp.Ressourcen.Contracts` | – | `IArbeitsplatzAuskunft`, `ArbeitsplatzInfo` (`StundensatzEuro`, `MaschinenstundensatzEuro`, `LohnstundensatzEuro` mit `[Feldrecht]`, `EnergieGetrennt`, `Technologien`), `Technologie` (fester Katalog), `Zeitvorgaben`, Erweiterungspunkt `IArbeitsplatzverwendung`, `IBetriebsmittelAuskunft` (`BetriebsmittelInfo` mit Eigentum, Frist, Einsetzbarkeit), `IEnergieAuskunft` (`EnergiepreisInfo`, `EnergieInfo` mit Energiekosten je Stunde unter `[Feldrecht]`), `RessourcenFeldrechte` | `TwErp.Kernel` |
| Modul Prüfmittel | `src/Modules/Pruefmittel/TwErp.Pruefmittel` | `pruefmittel`: `pruefmittel`, `kalibriervorgang`, `messwert`, `verwendetes_normal`, `meldung`, `ausleihe`, `sendung`, `sendungsposition`, `pruefmitteltyp`, `einstellung`, `aenderung`, `ausgang`, `eingang` | Schicht Stammdaten; API `/api/pruefmittel`; Nummernkreise `PM-NNNNN`, `KV-JJJJ-NNNNN` und `PS-JJJJ-NNNNN`; Status und Fälligkeit rechnet die Domäne aus dem ganzen Verlauf (`Lebenslauf`), das Urteil je Messpunkt `Bewertung`; übernimmt beim Start die Prüfmittel aus `ressourcen`; „außer Haus“ folgt aus der Sendungsposition; Etikett und Begleitschein über `druck`, Zeugnis im `dms`; `IAufgabenquelle`, `INummernsuche`, `IDokumentobjekt`, `IArbeitsplatzverwendung` | Verträge Ressourcen, Dokumente, Belegdruck, Vorgang |
| Vertrag Prüfmittel | `src/Modules/Pruefmittel/TwErp.Pruefmittel.Contracts` | – | `IPruefmittelAuskunft` (einsetzbar am Stichtag), `IPruefmittelsperre` (Sperren als Befehl); Ereignisse `PruefmittelGesperrt`, `PruefmittelFreigegeben`, `KalibrierungAbgeschlossen`; `PruefmittelFeldrechte` | `TwErp.Kernel` |
| Modul Werkzeuge | `src/Modules/Werkzeuge/TwErp.Werkzeuge` | `werkzeuge`: `werkzeugklasse`, `komponente`, `merkmal`, `lagerort`, `bestand`, `buchung`, `komplettwerkzeug`, `stuecklistenzeile`, `passende_maschine`, `schnittwert`, `werkzeugliste`, `werkzeuglistenversion`, `werkzeuglistenzeile`, `exemplar`, `exemplarteil`, `exemplarbewegung`, `magazin`, `einstellung`, `aenderung`, `ausgang`, `eingang` | Schicht Stammdaten; API `/api/werkzeuge`; Netto-Rüstliste wird bei jedem Aufruf gerechnet, nicht gespeichert; Nummernkreise `WK-NNNNNN`, `T-NNNNN` mit Bereich je Klasse, `WL-NNNNN`; Buchungen nur anhängend und je Schlüssel einmal; Automatiken `werkzeuge.bestand.erinnern`, `werkzeuge.bruch.erinnern` | Verträge Material, Ressourcen, Partner, Dokumente, Belegdruck, Vorgang, alle optional |
| Vertrag Werkzeuge | `src/Modules/Werkzeuge/TwErp.Werkzeuge.Contracts` | – | `IWerkzeugAuskunft` (Stamm, Werkzeugliste, Rüstbedarf), Erweiterungspunkte `IWerkzeuglistenverwendung` und `IRuestauftraege` (beide implementiert von `fertigung`); Ereignisse `MeldebestandUnterschritten`, `WerkzeuglisteFreigegeben`, `ExemplarVerschlissen`; Feldrecht für Preise | `TwErp.Kernel` |
| Modul Partner | `src/Modules/Partner/TwErp.Partner` | `partner`: `partner`, `rolle`, `adresse`, `ansprechpartner`, `sperre`, `vorgabe`, `bedingung`, `zuordnungslauf`, `zuordnungszeile`, `importlauf`, `importzuordnung`, `einstellung`, `aenderung`, `ausgang`, `eingang` | Schicht Stammdaten; API `/api/partner`; Mindestauftragswert am Kunden, sonst Standard des Mandanten (`einstellung`); ein Satz je Firma mit Rollen, Nummernkreis `partner.stamm` (`{N:6}`, 100000–999999); Feldrechte `partner.ansprechpartner.sehen`, `partner.konditionen.sehen`; Automatiken Vorbelegen, Dublettenhinweis, Vorschlag Chargenpflicht; Dokumente am Partner (`IDokumentobjekt`), `IObjektbezugAufloeser` | Verträge Material (`IRezyklatPruefung`, `IChargenAuskunft`, `IArtikelAuskunft`) und Dokumente, beide optional |
| Vertrag Partner | `src/Modules/Partner/TwErp.Partner.Contracts` | – | `IKundenAuskunft` (Kunde mit wirksamem `Mindestauftragswert` samt Herkunft, Suche, Kunde zu einem Absender, Wirkung der Sperren, wirksame Vorgaben), `ILieferantenAuskunft`, `IKundenRezyklatpruefung`; Ereignisse `KundeGesperrt`, `KundeEntsperrt`, `VorgabeGeaendert`; `PartnerFeldrechte` | `TwErp.Kernel` |
| Modul Preise | `src/Modules/Preise/TwErp.Preise` | `preise`: `preisliste` (eine Zeile je Version), `preiszeile` (Staffel als jsonb), `vereinbarung`, `sammellauf`, `einlesezuordnung`, `regel` (Zuschläge), `einsatzpreis` und `einsatzuebernahme` (Einkauf, VK16), `einstellung`, `aenderung`, `ausgang`, `eingang` | Schicht über den Stammdaten; API `/api/preise` (Listen, Freigabe, Auskunft, Vereinbarungen, Sammeländerung, Einlesen, Einstellungen); Nummernkreis `preise.liste`; implementiert `IPreisAuskunft` und den Löschschutz für Partner und Artikel; Preisfindung, Zuschnitt und Belegregeln sind reine Domäne (`Preisfindung`, `Zuschnittregeln`, `Belegrechnung`), rundet mit `Geldrundung` des Kerns | Verträge Material und Partner |
| Vertrag Preise | `src/Modules/Preise/TwErp.Preise.Contracts` | – | `IPreisAuskunft.PreisAsync` (Preis, Herkunft, Hinweise, Rechenweg; beim Zuschnitt die Ware für den Beleg; ohne Treffer der Grund, nie 0), `BelegregelnAsync` (Zuschläge, Mindermenge, interner Mengenhinweis); `IPreisvereinbarung` (Preis aus einem Beleg vorschlagen, anlegen, nachlesen); `IEinsatzpreisAuskunft` (Materialpreis für die Kalkulation, getrennt vom Verkauf), Erweiterungspunkt `IEinsatzpreisVorlaeufer` (bisherige Preise zur Übernahme); Ereignis `PreislisteGueltig` | `TwErp.Kernel` |
| Modul Angebot | `src/Modules/Angebot/TwErp.Angebot`, `.Contracts` | `angebot`: `angebot` (eine Zeile je Version), `position`, `mengenzeile`, `nachfassung`, `einstellung`, `aenderung`, `ausgang`, `eingang` | Schicht Abwicklung; API `/api/angebot`; Nummernkreis `angebot.angebot`; legt aus der Anfragemappe an, rechnet nur Nachlass, Positionswert und Summe (`Preisrechnung`, `Summenregel`), schreibt beim Ausgeben PDF und Version fest; Löschschutz für Partner, Artikel und Zähleinheit; hält keine Kosten. Freigabe, Nachfassen, Annahme und Absage; Vertrag `IAngebotAnnahme` | Verträge Kalkulation, Partner, Material, Belegdruck und Dokumente, alle optional |
| Modul Auftrag | `src/Modules/Auftrag/TwErp.Auftrag`, `.Contracts` | `auftrag`: `auftrag`, `position`, `einteilung`, `terminhistorie`, `bestaetigung`, `einstellung`, `abweichung`, `klaerungspunkt`, `aenderungsantrag`, `liefermeldung`, `pruefzeile`; `aenderung`, `ausgang`, `eingang` | Schicht Abwicklung; API `/api/auftrag`; Nummernkreis `auftrag.auftrag`; Kundenauftrag aus dem angenommenen Angebot oder ohne, Preis zum Bestelleingang (`Preisfindung`), Freigabe bei Abweichung (`Freigaberegel`), Termin aus Lieferzeit und Betriebskalender mit Zusage (`Terminregel`), Abgleich mit der Bestellung (`Abgleichregel`), Klärung je Position, Artikel zuordnen mit Vergleich (`Artikelvergleich`), Auftragsbestätigung als PDF; danach unveränderlich. Veröffentlicht `auftrag.auftrag.angelegt` und `.freigegeben`, ohne Preise; Löschschutz für Partner, Artikel, Index und Zähleinheit; hält „Wieder öffnen“ des Angebots an | Verträge Angebot, Preise, Partner, Material, Belegdruck und Dokumente, alle optional |
| Modul Fertigung | `src/Modules/Fertigung/TwErp.Fertigung` | `fertigung`: `fertigungsauftrag`, `arbeitsgang`, `pruefpflicht`, `materialposition`, `halt`, `karte`, `rueckmeldung`, `rueckmeldung_zeile`, `materialeinsatz`, `grund`, `einstellung`, `ohne_auftrag`; `aenderung`, `ausgang`, `eingang` | Schicht Abwicklung; API `/api/fertigung`; Nummernkreis `fertigung.fertigungsauftrag`; entsteht aus dem freigegebenen Kundenauftrag (Ereignis) oder von Hand, hält Arbeitsplan und Material als Momentaufnahme; Karte 100 × 150 mm mit QR-Code; Rückmeldung nur anfügend mit Meldeschlüssel und Stand, Korrektur als Gegenbuchung (`Rueckmelderegel`); Kundenänderung nach der Freigabe entscheidet die Arbeitsvorbereitung; ohne Kosten und Preise; Material je Charge zugeordnet (`Materialdienst`, nur anfügend), Fertigungslos und Reststücke über `IChargen` (`Losabgleich`), Halt bei gesperrter Charge oder gesperrtem Index (`Sperrabgleich`); implementiert `IAuftragsbindung`, `IChargenverwendung`, `IIndexverwendung` und den Löschschutz für Partner, Artikel, Index und Arbeitsplatz | Verträge Auftrag, Kalkulation, Ressourcen, Material, Dokumente und Druck |
| Vertrag Fertigung | `src/Modules/Fertigung/TwErp.Fertigung.Contracts` | – | `IFertigungsauftragAuskunft`, `IRueckmeldung`, `IFertigungshalt` (Halt und Klärung als Befehl), Erweiterungspunkte `IRueckmeldemaske` und `IRueckmeldesperre`; Ereignisse mit vollem Inhalt; `FertigungFeldrechte` | `TwErp.Kernel` |
| Modul Qualität | `src/Modules/Qualitaet/TwErp.Qualitaet` | `qualitaet`: `befund`, `entscheid`, `reklamation`, `massnahme`, `fehlerart`, `einstellung`, `aenderung`, `ausgang`, `eingang` | Schicht Abwicklung ([Welle 22](welle22-qualitaet1.md)); API `/api/qualitaet`; Nummernkreise `QB-JJJJ-NNNNN` und `QR-JJJJ-NNNNN`; Befunde entstehen aus den Ereignissen der Rückmeldung oder von Hand. Die Menge in Klärung führt `fertigung`, die Chargensperre `material`; hier stehen Entscheid, Reklamation und Maßnahmen. Sperrkarte und 8D-Bericht über `druck`, der Bericht im `dms`; `IAufgabenquelle`, `IRueckfragenobjekt`, `INummernsuche`, `IDokumentobjekt`, `IPartnerbezug`, `IChargenverwendung`, `IGrundkatalog` | Verträge Fertigung, Auftrag, Material, Partner, Dokumente, Belegdruck, Vorgang (alle außer Fertigung wahlfrei) |
| Vertrag Qualität | `src/Modules/Qualitaet/TwErp.Qualitaet.Contracts` | – | `IBefundMelden` (Befund als Befehl, idempotent über den Schlüssel); Ereignisse `BefundGemeldet`, `SperreGesetzt`, `SperreAufgehoben`, `ReklamationAbgeschlossen`; `QualitaetFeldrechte` | `TwErp.Kernel` |
| Modul Kalkulation | `src/Modules/Kalkulation/TwErp.Kalkulation` | `kalkulation`: `kalkulation` (eine Zeile je Version), `arbeitsgang`, `materialposition`, `einmalkosten`, `unterteil`, `materialrichtpreis`, `fremdleistungsart`, `fremdleistungspreis`, `fremdleistungsstaffel`, `arbeitsgangfolge`, `arbeitsgangfolgezeile`, `schema`, `schemazeile`, `schnittwert`, `richtwert`, `bausteinvorlage`, `aenderung`, `ausgang`, `eingang` | Schicht Vorgaben; API `/api/kalkulation` (Zuschlagskalkulation mit Schema als Daten je Mandant, gespeicherte Kalkulationen, Detailkalkulation, Schnittwerte); Nummernkreis `kalkulation.kalkulation`; Detailkalkulation mit einem Baustein je Technologie (Erweiterungspunkt `IDetailtechnologie`, vorerst im Modul; Drehen eingebaut) aus Kopffeldern, Elementen (`IBearbeitungselement`), Regeln und Richtwerttabellen; Baugruppen aus übernommenen Ständen anderer Kalkulationen; Kostenbausteine (Erweiterungspunkt `IKostenbaustein`: Pulverbeschichtung); implementiert `INummernkreisBestand` (Kern) und `IArbeitsplatzverwendung` (Ressourcen); veröffentlicht `kalkulation.kalkulation.freigegeben`, implementiert `IKalkulationAuskunft`, `IArtikelverwendung`, `IIndexverwendung` (Material), `IAufgabenquelle`, `IDokumentobjekt` | Kern, eigener Vertrag, Verträge Ressourcen, Material, Vorgang und Dokumente (Manifest `Nutzt`, optional per `GetService`) |
| Vertrag Kalkulation | `src/Modules/Kalkulation/TwErp.Kalkulation.Contracts` | – | `IKalkulationAuskunft` (`KalkulationInfo`, `KalkulierteStaffel`, `KalkulierteEinmalkosten`; nur freigegebene und abgelöste Versionen); Ereignis `KalkulationFreigegeben` | `TwErp.Kernel` |
| Host | `src/Host/TwErp.Host` | – | Webhost: Pipeline (Weiterleitung, Fehler, statische Oberfläche, Rate-Limit, Anmeldung, CSRF, Autorisierung, Feldfilter), `/api/system`, `/health`, Demodaten zurücksetzen; Ereigniszusteller als Hintergrunddienst; Befehle `--version`, `migrieren [--marke-setzen] --konfig`; Windows-Dienst bzw. systemd | Kern, Kernpersistenz, alle Fachmodule |
| Betriebswerkzeug | `src/Betrieb/TwErp.Betrieb` (`twerp-betrieb`) | – (eigener PostgreSQL-Cluster je Umgebung) | `einrichten`, `status`, `aktualisieren`, `zurueck`, `sichern` je `--umgebung prod\|dev`; Freigaberegel „erst Dev, dann Prod“; Release-Quelle GitHub oder Ordner; `dienst` = Betriebsdienst `TwErp-Betrieb` (SYSTEM, nur Windows): führt Update-Aufträge des Hosts aus, räumt unterbrochene Updates auf | `TwErp.Betrieb.Vertrag` (startet den Host als Prozess) |
| Vertrag Betrieb | `src/Betrieb/TwErp.Betrieb.Vertrag` | – (Dateien unter `betrieb/`) | Auftrag des Hosts (`Updateauftrag`, `Auftragsformat`), Zustand des Betriebsdienstes (`Betriebszustand`), `Versionsnummer` | – (ohne Abhängigkeiten) |
| Oberfläche | `web/` | – | Seiten unter `web/src/pages`, T-Codes und Rechte je Route in `web/src/lib/router.ts` | API des Hosts |

Jedes Fachmodul und die Kernpersistenz implementieren `IDemodaten` (Demomandant 900).

Vertragsarten: **Auskunft/Kommando** (Schnittstelle im Vertrag, implementiert im eigenen Modul), **Ereignis**
(versiegelter record mit `[Ereignis("<modul>.<objekt>.<geschehen>", Version)]` im Vertrag des Veröffentlichers,
gespeichert im Ausgangsbuch des eigenen Schemas, zugestellt an `IEreignisbehandler<T>` im Systemkontext des Mandanten),
**Erweiterungspunkt** (`[Erweiterungspunkt]`: Schnittstelle im Kern oder in einem unteren Vertrag, Implementierungen
in höheren Modulen). Feldrechte gelten modulübergreifend: `[Feldrecht("<modul>.<feld>.sehen")]` an einer Eigenschaft
eines Vertrags-records lässt sie unter jeder Route weg, wenn dem Benutzer das Recht fehlt.

### Wer nutzt wessen Vertrag

| Nutzer | Vertrag / Schnittstelle | Anbieter | Zweck |
|---|---|---|---|
| Kalkulation | `IArbeitsplatzAuskunft` | Ressourcen | Stundensatz, Maschinendaten und Zeitvorgaben je Arbeitsplatznummer; Grenzen der Plattensäge (`Saegedaten`) und Span beim Hobeln; Etagen und Dickenbereich der Pressen (`Pressdaten`) |
| Kalkulation (Verschnittplan KA31) | `IBetriebsmittelAuskunft` | Ressourcen | Pressformate der gepflegten Pressformen als Vorschlag |
| Ressourcen (Presszeiten OP4P) | `IWerkstoffAuskunft`, `IZuschnittvorgaben` | Material | Werkstoff der Zeile, Hobelzugabe für die Rohdicke; ohne das Modul gilt die Mindestzugabe 2 mm |
| Material (Löschen Werkstoff) | `IWerkstoffverwendung` (Erweiterungspunkt) | Ressourcen | Werkstoff in Presszeiten verwendet → 409 |
| Ressourcen (Löschen Arbeitsplatz) | `IArbeitsplatzverwendung` (Erweiterungspunkt) | Kalkulation | Arbeitsplatz in Kalkulationen verwendet → 409, sperren statt löschen |
| Kern (Nummernkreise) | `INummernkreisBestand` (Erweiterungspunkt) | Material, Kalkulation | Startwert eines Kreises aus vorhandenen Nummern |
| Vorgang | `IBetriebskalender` (Erweiterungspunkt, höchstens eine Implementierung) | Ressourcen | Arbeitstage für Fristen; ohne Implementierung Montag bis Freitag |
| Vorgang | `IAufgabenquelle`, `IObjektbezugAufloeser` (Erweiterungspunkte) | Material, Ressourcen | welche Aufgaben offen sein sollen; Bezeichnung, Link und Rechte am Objekt |
| Vorgang (Rückfragen) | `IRueckfragenobjekt` (Erweiterungspunkt) | Kalkulation, Angebot, Auftrag, Fertigung | welche Objekte abgeschlossen sind, welche Typen nicht passen, welche Zeichnungen sich anhängen lassen; Typen stehen im Manifest (`Vorgangstyp.Rueckfrage`) |
| Qualität | `IFertigungshalt`, `IFertigungsauftragAuskunft`, Ereignisse der Rückmeldung | Fertigung | Befund aus Ausschuss, Nacharbeit, „Unklar“ und Störung; Entscheid bucht die Menge in Klärung, Auftrag anhalten und weiterlaufen lassen |
| Fertigung | `IGrundkatalog` (Erweiterungspunkt, höchstens eine Implementierung) | Qualität | Gründe der Rückmeldung; ohne das Modul gelten die eigenen aus `OCO1`. Umgekehrt liest der Katalog diese über `IGrundliste` als Grundlage |
| Qualität | `IChargensperre` | Material | Charge mit Verweis auf den Befund sperren und freigeben; eine Sperre von Hand bleibt |
| Auftrag | Ereignis `vorgang.rueckfrage.entschieden`, `IRueckfragen` | Vorgang | zugesagten Termin als Vorschlag am Auftrag zeigen; übernommen oder verworfen zurückmelden |
| Kern (Befehlsfeld) | `INummernsuche` (Erweiterungspunkt) | Kalkulation, Material, Partner, Angebot, Auftrag | Belege zu einer Nummer, je Anbieter mit eigenem Leserecht |
| Kern (Testdaten ergänzen) | `IDemozusatz` (Erweiterungspunkt) | Material, Ressourcen | Zusatzpakete (Lagerplatten, Säge und Hobel, Pressen) für den Demo-Mandanten auf Knopfdruck, nie in Prod |
| Vorgang (Leitungsübersicht) | `IFristenuebersicht` (Erweiterungspunkt) | Vorgang, Kalkulation, Angebot | überfällig, heute, diese Woche und bei wem |
| Material, Ressourcen | `IAufgabenanstoss` | Vorgang | nach dem Sichern den Abgleich ihrer Automatik anstoßen |
| Partner | `IRezyklatPruefung`, `IChargenAuskunft`, `IArtikelAuskunft`, `IWerkstoffAuskunft` | Material | wirksame Kundenvorgabe „kein Regenerat“ an Charge und Artikel prüfen; Artikel einer Vorgabe; Hinweis nur bei Kunststoff |
| Partner (Löschen, BP09) | `IPartnerbezug` (Erweiterungspunkt im Kern) | Material, Ressourcen, Kalkulation | Partner in Belegen verwendet → 409; Kunden- und Lieferantennamen melden, zuordnen, zurücknehmen, Konflikte nennen |
| Material, Ressourcen, Kalkulation | `IPartnerverzeichnis` (Erweiterungspunkt im Kern, höchstens eine Implementierung) | Partner | Partnernummer am Beleg prüfen, Kurzname dazu; Regel in `Partnerangabe` |
| Preise | `IArtikelAuskunft` (mit Sorte, Farbe, Nenndicke), `IWerkstoffAuskunft`, `IHalbzeugrechner` | Material | Artikel einer Preisgruppe zuordnen, Platte zu einem Zuschnitt suchen (`PlattenAsync`), Gewicht je Einheit |
| Angebot | `IKundenAuskunft` | Partner | Anschrift, Ansprechpartner („Vorgabe für Angebot“), Bedingungen mit Belegtext, Steuerfall; Sperre (Warnung oder gesperrt) |
| Angebot | `IAnfragemappe`, `IKalkulationAuskunft` | Kalkulation | Anfrage mit Stand je Position; freigegebene Staffelpreise (auch ungerundet) und separate Einmalkosten, nur mit dem Recht des Benutzers |
| Angebot | `IAnfrageabschluss` | Kalkulation | Anfrage folgt dem Angebot: „Angeboten“ nach dem Versand, „Verloren“ nach der Absage |
| Angebot | `IPreisvereinbarung` | Preise | bestellte Preise nach Bestätigung als Vereinbarung anlegen |
| Auftrag | `IAngebotAuskunft` | Angebot | angenommenes Angebot als Vorlage des Auftrags; Preis eines gültigen Angebots zu Kunde, Artikel, Index, Menge und Eingang, mit derselben Regel für Staffel und Mehrmenge wie die Annahme |
| Angebot („Wieder öffnen“) | `IAngebotsbindung` (Erweiterungspunkt) | Auftrag | Zu diesem Angebot gibt es einen Auftrag → 409 |
| Auftrag | `IKundenAuskunft`, `IPositionsangaben`, `IArtikelAuskunft`, `IBelegdruck`, `IBelegtexte`, `IDokumentablage` | Partner, Material, Belegdruck, Dokumente | wie beim Angebot, dazu Auftrags-, Liefer- und Stammsatzsperre und Freigabe von Artikel und Index |
| – (noch kein Abonnent; später Fertigung) | Ereignisse `auftrag.auftrag.angelegt`, `.freigegeben`, `.geaendert`, `.storniert`, `.abgeschlossen` | Auftrag | Auftrag ist angelegt, mit der ersten Auftragsbestätigung für die Fertigung frei, danach bestätigt geändert oder angehalten, storniert, ganz geliefert |
| – (noch kein Nutzer) | `IAngebotAnnahme`, Ereignisse `angebot.angebot.*` | Angebot | Bestellung zu einem Angebot annehmen: Positionen, Menge, Preis der Staffel, Warnungen |
| Angebot | `IBelegdruck`, `IBelegtexte`, `IDokumentablage` | Belegdruck, Dokumente | PDF aus dem Belegmodell, Kopf- und Fußtext, unveränderliche Ablage |
| Angebot | `IPositionsangaben`, `IArtikelAuskunft`, `IWerkstoffAuskunft`, `IZaehleinheiten` | Material | Zeilen und Fehlendes je Position, gesperrter Artikel, neuerer Index, Werkstoff und Oberfläche als Stand von damals, Einheiten freier Positionen |
| Partner, Material, Kern (Löschen) | `IPartnerbezug`, `IArtikelverwendung`, `IEinheitenverwendung` (Erweiterungspunkte) | Angebot, Auftrag | Kunde, Artikel oder Einheit steht in einem Angebot oder Auftrag → 409 |
| – (noch kein weiterer Nutzer; Versand, Einkauf) | `IKundenAuskunft`, `ILieferantenAuskunft`, `IKundenRezyklatpruefung` | Partner | Beleg vorbelegen, Sperren und Vorgaben beachten |
| Partner, Material (Löschen) | `IPartnerbezug`, `IArtikelverwendung`, `IWerkstoffverwendung` (Erweiterungspunkte) | Preise | Kunde, Artikel oder Werkstoff (Preisgruppe) steht in einer Preisliste → 409 |
| Preise | `IKundenAuskunft` | Partner | Kunde eines Preisblatts, Mindestauftragswert, Nachfolger ersetzter Sätze und deren frühere Nummern |
| Angebot, Auftrag | `IPreisAuskunft` | Preise | Preis zu Kunde, Artikel oder Zuschnitt, Menge und Stichtag; Zuschläge, Mindestauftragswert und Mengenvorteile des ganzen Belegs |
| Kalkulation (Anfragemappe) | `IAufgaben` | Vorgang | Aufgabe zu einem Objekt idempotent anlegen, erledigen, kommentieren (Antwort auf eine Rückfrage), offene lesen |
| – (noch kein Nutzer) | `IVorschlaege` | Kern | Vorschlag speichern, annehmen, ändern, ablehnen |
| Kalkulation (Pressformate); später Plantafel, Instandhaltung | `IBetriebsmittelAuskunft` | Ressourcen | Betriebsmittel je Nummer, Art oder Arbeitsplatz mit Eigentum, Frist und Einsetzbarkeit |
| – (noch kein Nutzer; später Kalkulation) | `IEnergieAuskunft` | Ressourcen | Energiepreis je Energieart am Stichtag, Energiekosten je Stunde in Betrieb und Bereitschaft je Arbeitsplatz |
| – (noch kein Abonnent) | Ereignis `material.artikelindex.freigegeben` | Material | Änderungsdienst: offene Vorgänge mit älterem Index prüfen |
| Auftrag | Ereignis `material.artikel.freigegeben` | Material | Vorartikel ist freigegeben: Aufgaben der wartenden Aufträge neu bestimmen |
| Auftrag | `IVorartikel` (Freigabe vorbereiten) | Material | bekannte Werte und fehlenden Index an den Artikel geben, auf dessen Freigabe ein Auftrag wartet |
| Kalkulation (Anfragemappe) | `IVorartikel` | Material | Vorartikel idempotent anlegen oder finden (Kunde + Zeichnung), auch eine ganze Liste ganz oder gar nicht; bekannte Zeichnungen nachschlagen; offenen Index nachreichen; meldet Sperre mit Grund, Abweichungen und Werkstoffvorschläge |
| Kalkulation (Anfragemappe) | Ereignis `material.artikelindex.nachgereicht` | Material | der nachgereichte Index ersetzt „offen“ in Positionen und Kalkulationen in Arbeit |
| Kalkulation (Anfragemappe) | `IKundenAuskunft` | Partner | Kunde aus dem Stamm mit Hinweis auf eine Sperre; Vorschlag aus Mailadresse oder Firmenname |
| Kalkulation (Anfragemappe) | `IMailauslesung` | Dokumente | Zeilen, Tabellen und Anhänge einer Mail oder eines Briefs; fehlt sie, bleibt die Datei Unterlage |
| Kalkulation (Anfragemappe) | `IDokumenteingang` | Dokumente | hochgeladene Zeichnungen nach dem Übernehmen an den Artikelindex legen und die Lage des Schriftfelds je Kunde merken |
| Material (Index nachreichen) | `IDokumentablage.UmhaengenAsync` | Dokumente | Dokumente vom Bezug „offen“ auf den nachgereichten Index |
| Dokumente | `IDokumentobjekt` (Erweiterungspunkt) | Material (Artikelindex), Kalkulation, Partner | gibt es das Objekt, was darf der Benutzer daran, ist die Zeichnung festgeschrieben |
| Material, Kalkulation (Löschen) | `IDokumentablage` | Dokumente | Dokumente gelöschter Objekte gelten als entfernt |
| Material (Archivieren, Löschen, Berichtigen) | `IArtikelverwendung` (Erweiterungspunkt) | Kalkulation | offene Vorgänge verhindern das Archivieren; jeder Beleg verhindert das Löschen (409 nennt ihn) und beendet das Berichtigen durch den Erfasser |
| Material (Zeichnungsindex) | `IIndexverwendung` (Erweiterungspunkt) | Kalkulation | Versionen in Arbeit und freigegebene mit ihrem Index: Liste „offene Vorgänge mit älterem Index“ (Vorstufe F6) |
| Kalkulation | `IArtikelAuskunft`, `IWerkstoffAuskunft`, `IHalbzeugrechner` | Material | Teil mit Index, Einsatzmaterial, Dichte und Zerspanungsgruppe; Zuschnittgewicht aus Maß und Dichte |
| Kalkulation (Verschnittplan KA31) | `IVerschnittrechner`, `IZuschnittvorgaben` | Material | Plan je Plattenformat, Schnittfuge, Mindestrest und Zugaben; ohne das Modul 409 mit Grund |
| Kalkulation | `IEinsatzpreisAuskunft` | Preise | Materialpreis mit Herkunft und Stichtag; ohne das Modul Preis von Hand (T4) |
| Preise (Übernahme VK16) | `IEinsatzpreisVorlaeufer` (Erweiterungspunkt) | Kalkulation | bisherige Richtpreise aus KA13 |
| Kalkulation | `IAufgabenquelle`, `IAufgabenanstoss` | Vorgang | Aufgabe an den Vertrieb nach der Freigabe |
| Angebot (später Technik; Ereignis noch ohne Nutzer) | `IKalkulationAuskunft`, Ereignis `kalkulation.kalkulation.freigegeben` | Kalkulation | freigegebene Version: Artikel und Index, Partnernummer, Staffelpreise, separate Einmalkosten, Lieferzeit, Preisstand, Einsatzgewicht; Kosten und Preisgrenze unter Feldrecht |
| Kern (`/api/system/mengeneinheiten`) | `IEinheitenverwendung` | Material | eigene Zähleinheit in Verwendung → nicht löschbar |
| – (noch kein Fachmodul) | `IChargenAuskunft`, `IRezyklatPruefung` | Material | vorbereitet für Kunde/Auftrag/Versand (Regeneratsperre je Abnehmer), Lager und Qualität |
| Host-Tests | `Zerspanungsgruppe.Alle` | Material | muss zur Schnittwerttabelle der Kalkulation passen |

### Transaktionscodes je Baustein

| Baustein | T-Codes |
|---|---|
| Kern / System | `SU01` Benutzer, `SU3` eigenes Passwort, `PFCG` Rollen, `SCC4` Mandanten, `CUNI` Mengeneinheiten, `SNRO` Nummernkreise, `SM36` Automatiken, `SPAM` Update |
| Vorgang | `SBWP` Meine Aufgaben |
| Belegdruck | `OX02` Firmendaten, `OVT1` Briefkopf und Textbausteine |
| Material | `MW01`/`MW02` Werkstoff, `MM01`/`MM02`/`MM03` Artikel, `MM05` Vorartikel, `OMB1` Belegangaben, `MSC1`/`MSC2`/`MSC3` Charge, `MB56` Verwendungsnachweis |
| Partner | `BP01` anlegen, `BP02` ändern, `BP03` anzeigen, `OBB8` Zahlungs- und Lieferbedingungen, Standard des Mindestauftragswerts |
| Preise | `VK11` Preisliste anlegen, `VK12` ändern, `VK13` anzeigen, `VK16` Materialpreise (Einkauf), `VK33` Preisauskunft, `OVK1` Preisregeln und Zuschläge |
| Angebot | `VA21` Angebot anlegen (Anfrage wählen), `VA22` ändern, `VA23` anzeigen, `VA25` nachfassen, `OVA2` einstellen |
| Auftrag | `VA01` Auftrag anlegen (aus dem Angebot oder für einen Kunden), `VA02` ändern, Termine zusagen, bestätigen, `VA03` anzeigen, `VA05` offene Aufträge, `VA41` Rahmen anlegen, `VA42` ändern und abrufen, `VA43` anzeigen, `OVA1` einstellen |
| Ressourcen | `CR01`/`CR02` Arbeitsplätze, `OP4A` Gruppen und Schichtmodelle, `SCAL` Betriebskalender, `CM01` Kapazitätsübersicht, `CF01`/`CF02`/`CF03` Betriebsmittel anlegen/ändern/anzeigen, `OP4E` Energiepreise, `OP4P` Presszeiten |
| Prüfmittel | `PM01` anlegen, `PM02` ändern, sperren, kalibrieren, `PM03` anzeigen, `PM05` Prüfmittel und Fälligkeit, `PM11` kalibrieren (Messprotokoll), `PM13` Kalibrierung anzeigen, `PM21` ausgeben und zurücknehmen, `PM31` ans Labor senden, Rücklauf und Kosten, `OPM1` einstellen |
| Qualität | `QM01` Befund oder Reklamation erfassen, `QM02` bearbeiten, `QM03` anzeigen, `QM05` Befunde, Reklamationen, Maßnahmen, `OQM1` Fristen, Freigabe und Fehlerkatalog |
| Kalkulation | `KA01` anlegen, `KA02` ändern, `KA03` anzeigen (beide über die Kalkulationsliste), `KA21` Anfrage anlegen, `KA22` bearbeiten, `KA23` anzeigen, `KA11` Schnittwerte, `KA12` Preise Fremdleistungen, `KA13` Richtpreise Material (Altwerte), `KA14` Arbeitsgangfolgen |

### Architekturtests

`tests/TwErp.ArchitectureTests`: Module und Verträge findet `Modullandschaft` selbst (Ordner `src/Modules`, keine
Handlisten; der Host muss alle installieren). `PlattformTests` (Manifest `DependsOn`/`Nutzt` = tatsächlich referenzierte
Verträge, Schichtregel, zyklenfrei, Ereignisse im Vertrag des Veröffentlichers und im Manifest, Behandler = `Abonniert`,
Erweiterungspunkte nur von höheren Modulen implementiert, Kernschnittstellen mit Modulimplementierung sind
Erweiterungspunkte, Vertragsfelder mit Feldnamen des Besitzers tragen `[Feldrecht]`, kein „Max + 1“ im Code, jeder
Nummernkreis hat einen Bestand, T-Codes und Rechte gleich in Manifest und `router.ts`, Katalogprüfungen),
`ModulgrenzenTests` (Fachmodul nur Kern + Contracts, Contracts persistenzfrei, Vertragsschnittstellen im eigenen Modul
implementiert oder Erweiterungspunkt, Material kennt nur die Plattform, Kern kennt kein Fachmodul, `Domain/` persistenzfrei, Mengen ohne
`double`, Schema und Migrationshistorie je DbContext, Migrationen passen zum Modell, eindeutige Kennungen),
`EndpunktschutzTests` (Schutzart je Endpunkt, Schlüssel im Katalog und im Modul der Route, Rollentabelle, keine
Testköpfe im Produktivcode), `ModuleCatalogTests` (Abhängigkeiten, Kreise, Doppelte, frühere Kennungen).

## Diagramm

```mermaid
flowchart LR
  subgraph Betrieb
    BT["twerp-betrieb<br/>einrichten · aktualisieren · zurueck · sichern"]
    BD["Betriebsdienst TwErp-Betrieb<br/>Update-Aufträge, Startwächter"]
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
    VOR["Vorgang"]
    VORC(["Vorgang.Contracts"])
    MAT["Material"]
    MATC(["Material.Contracts"])
    RES["Ressourcen"]
    RESC(["Ressourcen.Contracts"])
    KAL["Kalkulation"]
    KALC(["Kalkulation.Contracts"])
    PAR["Partner"]
    PARC(["Partner.Contracts"])
    PRE["Preise"]
    PREC(["Preise.Contracts"])
    ANG["Angebot"]
    ANGC(["Angebot.Contracts"])
    AUF["Auftrag"]
    AUFC(["Auftrag.Contracts"])
    DMS["Dokumente"]
    DMSC(["Dms.Contracts"])
    DRU["Belegdruck"]
    DRUC(["Druck.Contracts"])
  end
  subgraph DB["PostgreSQL (je Umgebung)"]
    S1[("kern")]
    S2[("benutzer")]
    S6[("vorgang")]
    S3[("material")]
    S4[("ressourcen")]
    S5[("kalkulation")]
    S7[("partner")]
    S8[("dms")]
    S9[("druck")]
    S10[("preise")]
    S11[("angebot")]
    S12[("auftrag")]
  end

  BT -. startet / migriert .-> Host
  Host --> K & KD & VOR & DMS & DRU & MAT & RES & PAR & PRE & KAL & ANG & AUF
  VOR --> K & KD & VORC
  MAT --> VORC
  RES --> VORC & MATC
  KD --> K
  MAT --> K & KD & MATC
  MATC --> K
  RES --> K & KD & RESC
  KAL --> K & KD
  KAL -- IArbeitsplatzAuskunft --> RESC
  KAL --> KALC & MATC & VORC & DMSC
  PAR --> K & KD & PARC & MATC & DMSC
  PRE --> K & KD & PREC & MATC & PARC
  ANG --> K & KD & ANGC & KALC & PARC & MATC & DRUC & DMSC
  AUF --> K & KD & AUFC & ANGC & PREC & PARC & MATC & DRUC & DMSC
  DMS --> K & KD & DMSC
  DRU --> K & KD & DRUC
  MAT --> DMSC
  MAT -. implementiert IEinheitenverwendung .-> K
  KD --- S1 & S2
  VOR --- S6
  MAT --- S3
  RES --- S4
  KAL --- S5
  PAR --- S7
  DMS --- S8
  DRU --- S9
  PRE --- S10
  ANG --- S11
  AUF --- S12
```

## Geplant

Nur Namen, Einzelheiten in den Konzepten und im Backlog; Schema und Vertrag erst mit dem Konzept des Moduls.

- **dms** (Minimum gebaut) – Ausbau: Dokumente am Vorgang, Volltextsuche.
- **vorgang** (Kern, Rückfragen und Vertretung gebaut, [Welle 21](welle21-vorgang.md)) – offen: E-Mail und Abos ([Konzept](konzepte/vorgangskommunikation.md)).
- **partner** (Pakete 1 bis 3 gebaut) – Kundenblatt, Lieferantenbewertung ([Konzept](konzepte/partner.md)).
- **preise** (Pakete 1 bis 4 gebaut) – offen: Freigabe vereinbarter Preise (VK19), kundenbezogene Preise für Einsatzmaterial, Einlesen aus CSV für VK16 ([Konzept](konzepte/preise.md)).
- **angebot** (Paket 1 bis 3 gebaut) – offen ist Paket 4 ([Konzept](konzepte/angebot.md)).
- **auftrag** (Pakete 1 bis 5 gebaut) – offen sind Auftragsbestand und Auftragseingang für die Leitung ([Konzept](konzepte/auftrag.md)). Der Lieferschein gehört zu `versand`.
- **pruefmittel** (Stufe 1 gebaut) – offen sind interne Kalibrierung mit Messpunkten, Ausgabe und Versand, Rückwirkung ([Konzept](konzepte/pruefmittel.md)).
- **fertigung** – Fertigungsaufträge und Rückmeldung (eigenes Modul, Zielmodell).
- **plantafel** – Belegung der Arbeitsplätze nach Bereichen; übernimmt dann den Kapazitätsabgleich `CM01` aus `ressourcen`.
- **Chargen, Zeugnisse, Regeneratprüfung** – Ausbau des Moduls Material ([Konzept](konzepte/kern-datenmodell.md), Paket B).
- **werkzeuge** (Stufen 1 und 2 gebaut) – offen sind gerechnete Standzeit, Nachschleifen, Einsatz und Werkzeugkosten je Auftrag ([Konzept](konzepte/werkzeuge.md)).
- **werker-terminal** – Rückmeldung, Zeichnungen und Prüfpläne an der Maschine, Anmeldung per PIN/Ausweis.
- **qualitaet** (Stufe 1 gebaut, [Welle 22](welle22-qualitaet1.md)) – offen sind Prüfplan und Messwerte, Wareneingang und Zeugnis, Schweißen, Kennzahlen ([Konzept](konzepte/qualitaet.md)).
- **einkauf, lager/versand, faktura, personal** – spätere Phasen laut Backlog.

## Zielmodell (entschieden 21.12.2026)

Der Ist-Stand oben wird schrittweise in dieses Zielmodell überführt. Module starten klein und wachsen in Ausbaustufen (Kern, Ausbau, Komfort).

Neutrale Fassung des Zielmodells (Module, Verträge, Regeln). Vorgesehen zur Übernahme in `docs/ARCHITEKTUR.md` als
Abschnitt „Zielmodell“. Der Ist-Stand steht dort im Abschnitt „Bausteine“; was hier steht, ist Ziel, nicht gebaut.
Bezug: [LEITPLANKEN.md](LEITPLANKEN.md) (T1–T19, F1–F14).

### 1 Bauform

Modularer Monolith: ein Host, eine Datenbank mit einem Schema je Modul. Module sprechen nur über den Kern und über
öffentliche Verträge (`*.Contracts`) miteinander, zwischen Modulen gelten fachliche Schlüssel statt Fremdschlüssel.
Maschinen werden über einen getrennten Adapterdienst angebunden, Fremdsysteme über ein Integrationsmodul.

### 2 Schichten

| Schicht | Module | Darf referenzieren |
|---|---|---|
| 0 Kern | Module, Mengen, Sicherheit, Mandant, Persistenzbasis, Änderungsprotokoll, Nummernkreise, Ausgangsbuch für Ereignisse, Objektbezug, Kalender-Schnittstelle | nichts |
| 1 Plattform | `system`, `dms`, `druck`, `vorgang`, `integration` | Kern |
| 2 Stammdaten | `material`, `ressourcen`, `pruefmittel`, `partner`, `werkzeuge`, `preise`, `personal` | Kern, Plattform; untereinander gerichtet |
| 3 Vorgaben | `kalkulation`, `technik`, `maschinendaten` | 0–2 |
| 4 Abwicklung | `lager`, `einkauf`, `angebot`, `auftrag`, `fertigung`, `instandhaltung`, `plantafel`, `qualitaet`, `versand`, `faktura` | 0–3 und Module, die in dieser Reihenfolge davor stehen |
| 4T Technologie-Bausteine | `zerspanung`, `blech`, `halbzeug`, `spritzguss`, `beschichtung` | 0–4; werden selbst von niemandem referenziert |
| 5 Sichten | `terminal`, `monitor`, `crm`, `portal` | 0–4 |

```mermaid
flowchart TB
  subgraph S5["5 Sichten"]
    TERM[terminal] ; MON[monitor] ; CRM[crm] ; PORT[portal]
  end
  subgraph S4T["4T Technologie-Bausteine"]
    ZER[zerspanung] ; BLE[blech] ; HAL[halbzeug] ; SPR[spritzguss] ; BES[beschichtung]
  end
  subgraph S4["4 Abwicklung (Reihenfolge = Kette)"]
    LAG[lager] --> EIN[einkauf] --> ANG[angebot] --> AUF[auftrag] --> FER[fertigung]
    FER --> INS[instandhaltung] --> PLA[plantafel] --> QUA[qualitaet] --> VER[versand] --> FAK[faktura]
  end
  subgraph S3["3 Vorgaben"]
    KAL[kalkulation] ; TEC[technik] ; MDE[maschinendaten]
  end
  subgraph S2["2 Stammdaten"]
    MAT[material] ; RES[ressourcen] ; PAR[partner] ; PRE[preise] ; PER[personal]
  end
  subgraph S1["1 Plattform"]
    SYS[system] ; DMS[dms] ; VOR[vorgang] ; INT[integration]
  end
  K["0 Kern"]
  AD(["Adapterdienst (eigener Prozess)"])
  EXT(["Fremdsysteme: Buchhaltung, E-Rechnung, Zeiterfassung, E-Mail"])

  S5 --> S4
  S4T -. Erweiterungspunkte .-> S4
  S4T -. Erweiterungspunkte .-> S3
  S4 --> S3 --> S2 --> S1 --> K
  AD -- Maschinenereignisse --> MDE
  INT --- EXT
```

In Schicht 4 zeigt der Pfeil die Kette; referenziert wird entgegen dem Pfeil (das hintere Modul kennt den Vertrag des
vorderen).

### 3 Module

Vertragsarten: **A** Auskunft (nur lesend), **K** Kommando (idempotent), **E** Erweiterungspunkt (andere Module
implementieren). Kern, `dms` (Dokumentverweise) und `vorgang` (Vorgänge anlegen) nutzt jedes Modul ab Schicht 2;
sie stehen nicht in der Spalte „Nutzt“.

| Modul | Verantwortung | Eigene Daten | Bietet | Nutzt | Ereignisse |
|---|---|---|---|---|---|
| `system` | Anmeldung, Benutzer, Rollen, Mandanten, Protokollsicht, Pflege der Nummernkreise | Benutzer, Rollen, Mandant | Kern-Schnittstellen | – | `BenutzerGesperrt` |
| `dms` | Dokumente mit Versionen am Objekt, Zeichnungsfreigabe je Index, Volltextsuche | Dokument, Version, Verknüpfung | A `IDokumente`, K `Ablegen`, E `IDokumentart` | – | `DokumentAbgelegt`, `DokumentFreigegeben` |
| `druck` | Belege als PDF, Firmendaten, Briefkopf und Textbausteine je Mandant | Firmendaten, Bankverbindung, Briefkopf, Logo, Textbaustein | A `IBelegdruck`, `IBelegtexte` | – | – |
| `vorgang` | Anliegen, Fristen, Eskalation, Posteingang | Vorgang, Verlauf, Typ-Einstellungen | K `IAufgaben`, `IRueckfragen`; E `IAufgabenquelle`, `IRueckfragenobjekt`, `IObjektbezugAufloeser` (Kern) | Kern `IBetriebskalender` | `RueckfrageEntschieden`; später `FristUeberschritten` |
| `integration` | Schnittstellenkatalog, Übertragungsprotokoll, Import/Export, Dateiübergaben, E-Mail-Ausgang, Gerätezugänge | Schnittstelle, Übertragung, Gerätezugang | K `IUebertragung`; E `IImportformat`, `IExportformat` | – | `UebertragungFehlgeschlagen` |
| `material` | Werkstoff, Artikel mit Index und Status (Vorartikel, freigegeben, archiviert), Dublettenprüfung je Kunde und Zeichnung, Chargenstamm mit Herkunft, Zeugnis, Regeneratregel, Änderungsdienst für Indizes | Werkstoff, Artikel, Index, Charge, Zeugnis | A `IWerkstoffAuskunft`, `IArtikelAuskunft`, `IChargenAuskunft`, `IRezyklatPruefung`; K `IChargen`, `IVorartikel`; E `IIndexverwendung` | – | `ArtikelFreigegeben`, `ArtikelindexFreigegeben`, `ArtikelindexGesperrt`, `ChargeGesperrt` |
| `ressourcen` | Arbeitsplatz, Gruppe, Schichtmodell, Betriebskalender, Kapazitätsangebot, Betriebsmittel, Pressformen, Presszeiten, Energie | Arbeitsplatz, Presszeit, Kalender, Betriebsmittel, Zählerjournal, Energiepreis | A `IArbeitsplatzAuskunft`, `IBetriebsmittelAuskunft`, `IKapazitaetsangebot`; K `IZaehlerbuchung`; implementiert `IBetriebskalender` | – | `BetriebsmittelWartungFaellig`, `ArbeitsplatzGesperrt` |
| `pruefmittel` | Mess- und Prüfmittel: Stamm, Kalibrierplan und Kalibriervorgang, Meldung und Sperre, Fälligkeit, Ausgabe, Sendung ans Labor | Prüfmittel, Prüfmitteltyp, Kalibriervorgang, Ausgabe, Sendung | A `IPruefmittelAuskunft`; K `IPruefmittelsperre`; später E `IPruefmittelverwendung` | `ressourcen`, `dms`, `druck`, `vorgang` | `PruefmittelGesperrt`, `PruefmittelFreigegeben`, `KalibrierungAbgeschlossen` |
| `werkzeuge` | Zerspanwerkzeuge: Klasse, Komponente, Komplettwerkzeug, Werkzeugliste je Programm, Bestand mit Buchungen, Bestellvorschlag, Halter, Magazin, Rüstliste | Komponente, Komplettwerkzeug, Werkzeugliste, Werkzeugbestand, Exemplar (Halter), Magazinbelegung | A `IWerkzeugAuskunft`; E `IWerkzeuglistenverwendung`, `IRuestauftraege`; später K `IWerkzeugeinsatz` | `material`, `ressourcen`, `partner`, `dms`, `druck`, `vorgang` | `MeldebestandUnterschritten`, `WerkzeuglisteFreigegeben`, `ExemplarVerschlissen` |
| `partner` | Geschäftspartner mit Rollen (Kunde, Lieferant, Fremdbearbeiter, Spediteur), Ansprechpartner, Bedingungen, Vorgaben des Kunden | Partner, Rolle, Ansprechpartner, Vorgabe | A `IKundenAuskunft`, `ILieferantenAuskunft`, `IKundenRezyklatpruefung` | `material` | `KundeGesperrt`, `KundeEntsperrt`, `VorgabeGeaendert` |
| `preise` | Preisfindung im Verkauf: Preislisten mit Gültigkeit, kundenbezogene Preise mit Vorrang, Mengenregeln, Rechenweg | Preisliste, Preiszeile, Regel | A `IPreisAuskunft` (Preis, Herkunft, Rechenweg) | `material`, `partner` | `PreislisteGueltig` |
| `personal` | Mitarbeiter, Qualifikationen, Unterweisungen, importierte Zeitbuchungen | Mitarbeiter, Qualifikation, Zeitbuchung | A `IMitarbeiterAuskunft`, `IQualifikation` | `integration` | `QualifikationLaeuftAb` |
| `kalkulation` | Vor- und Nachkalkulation, Schema je Mandant, Staffel, Technologiedaten, Anfragemappe (Sammelerfassung, Positionsstatus, Bearbeiter, Arbeitsgangfolgen) | Kalkulation, Arbeitsgang, Schema, Anfragemappe, Arbeitsgangfolge | A `IKalkulationAuskunft`, `IAnfragemappe`; E `IBearbeitungselement`, `IKostenbaustein` | `ressourcen`, `material`, `preise`, `partner` | `KalkulationFreigegeben`, `AnfragemappeKalkuliert` |
| `technik` | Stückliste, Stammarbeitsplan, Rezeptur, Programm-Zuordnung je Artikel und Index | Stückliste, Arbeitsplan, Rezeptur | A `IFertigungsunterlagen`; E `IArbeitsgangart` | `material`, `ressourcen`, `kalkulation` | `ArbeitsplanFreigegeben` |
| `maschinendaten` | Eingang der Maschinenereignisse, Verdichtung zu Zustand, Stückzahl, Störung; Anbindungsstamm | Anbindung, Zustandsfenster, Zählerstand | K `IMaschinenereignisEingang`; A `IMaschinenzustand` | `ressourcen` | `MaschinenzustandGewechselt`, `StueckzahlGemeldet`, `StoerungGemeldet` |
| `lager` | Bestand je Artikel, Index, Charge, Platz und Eigentümer; Buchung, Reservierung, Inventur, Reststücke | Bestand, Buchung, Reservierung, Platz | A `IBestandAuskunft`; K `ILagerbuchung`; implementiert `IIndexverwendung` | `material` | `BestandGeaendert`, `ReservierungFehlgeschlagen`, `MindestbestandUnterschritten` |
| `einkauf` | Bedarf, Anfrage, Bestellung, Wareneingang, Fremdbearbeitung, Einkaufskonditionen | Bestellung, Position, Fremdauftrag, Kondition | A `IBestellAuskunft`; K `IBedarfMelden` | `material`, `partner`, `lager` | `BestellungAusgeloest`, `WareneingangGebucht`, `LieferterminVerschoben`, `FremdbearbeitungZurueck` |
| `angebot` | Angebot mit Positionen und Versionen, Ausgabe, Nachfassen. Die Anfrage ist die Anfragemappe von `kalkulation`; eine zweite gibt es nicht, das Angebot verweist auf ihre Nummer | Angebot, Position, Version | K `IAngebotAnnahme`; A `IAngebotAuskunft` (beide gebaut) | `partner`, `material`, `preise`, `kalkulation` | `AngebotVersendet`, `AngebotAngenommen`, `AngebotAbgesagt`, `AngebotGeoeffnet` |
| `auftrag` | Kundenauftrag mit Artikel und Index je Position, Bestätigung, Termin, Änderung, Abschluss | Auftrag, Position, Terminhistorie | A `IAuftragAuskunft`; K `ILiefertermin` | `angebot`, `partner`, `material`, `preise` | `AuftragAngelegt`, `AuftragFreigegeben`, `AuftragGeaendert`, `AuftragStorniert`, `AuftragAbgeschlossen` |
| `fertigung` | Fertigungsauftrag, Auftragsarbeitsplan, Materialeinsatz, Rückmeldung, Laufkarte mit Code | Fertigungsauftrag, Arbeitsgang, Rückmeldung | A `IFertigungsauftragAuskunft`; K `IRueckmeldung`; E `IRueckmeldemaske`, `ILosergaenzung` | `auftrag`, `technik`, `ressourcen`, `material`, `lager`, `maschinendaten` | `FertigungsauftragFreigegeben`, `ArbeitsgangGemeldet`, `AusschussGemeldet`, `FertigungsauftragFertig` |
| `instandhaltung` | Wartungspläne, Prüffristen, Störungsbehebung, Ersatzteile | Plan, Auftrag, Fristobjekt | A `ISperrfenster` | `ressourcen`, `maschinendaten`, `lager` | `SperrfensterGeaendert`, `PruefungFaellig` |
| `plantafel` | Terminierung und Belegung von Arbeitsplatz und Betriebsmittel, Reihenfolge, Planungsbereiche | Belegung, Planstand | A `ITerminAuskunft`; E `IPlanungsregel` | `fertigung`, `ressourcen`, `instandhaltung`, `auftrag` | `TerminGeaendert`, `TerminGefaehrdet` |
| `qualitaet` | Befund, Entscheid, Sperre, Reklamation, Maßnahme, Fehlerkatalog (gebaut); Prüfplan, Prüfauftrag, Ergebnis, Erstmuster, Intervallprüfungen, Schweißnachweise | Befund, Reklamation, Prüfplan, Prüfauftrag, Ergebnis | K `IBefundMelden`; A `IPruefstatus`; E `IPruefmerkmalart` | `fertigung`, `einkauf`, `lager`, `material`, `personal`, `ressourcen` | `BefundGemeldet`, `SperreGesetzt`, `SperreAufgehoben`, `ReklamationAbgeschlossen`; später `PruefungBestanden`, `PruefungNichtBestanden`, `ErstmusterFreigegeben` |
| `versand` | Lieferung, Kommissionierung, Lieferschein, Packstücke, Touren | Lieferung, Packstück, Tour | A `ILieferAuskunft` | `auftrag`, `lager`, `material`, `partner`, `qualitaet` | `LieferungVersandbereit`, `LieferscheinGebucht` |
| `faktura` | Rechnung, Gutschrift, E-Rechnung, Buchungsexport | Rechnung, Position, Exportlauf | A `IRechnungAuskunft` | `versand`, `auftrag`, `partner`, `integration` | `RechnungGebucht` |
| Technologie-Bausteine | Bearbeitungselemente, Kostenbausteine, Arbeitsgangarten, Rückmeldemasken, Planungsregeln und Losdaten je Technologie | technologiespezifische Losdaten, Technologietabellen | implementieren die Erweiterungspunkte | `kalkulation`, `technik`, `fertigung`, `plantafel`, `qualitaet`, Stammdaten | Losmeldungen der Technologie |
| `terminal` | Werker-Oberfläche, Geräteanmeldung, Laufkarte, Zeichnung, Störmeldung | Gerät, Anmeldemerkmal | – | `fertigung`, `qualitaet`, `personal` | – |
| `monitor` | Statusmonitore, Kennzahlen, Schichtbericht | Lesemodelle | – | Ereignisse und Auskünfte aller Module | – |
| `crm` | Aktivitäten, Chancen, Telefon-Zuordnung | Aktivität, Chance | – | `partner`, `angebot`, `integration` | – |

#### Wo die Kernobjekte wohnen

| Objekt | Besitzer |
|---|---|
| Artikel und Index, Werkstoff, Chargenstamm, Zeugnis | `material` (Zeichnungsdatei in `dms`, Bestand in `lager`) |
| Geschäftspartner (Kunde, Lieferant) | `partner` |
| Anfrage mit Positionen (Kalkulationsvorrat) | `kalkulation` (die Mappe ist die einzige Anfrage; das Angebot dazu in `angebot`, Vorartikel in `material`) |
| Verkaufspreise und Preislisten | `preise` (Einkaufskonditionen in `einkauf`, Sätze in `ressourcen`, Zuschläge in `kalkulation`) |
| Arbeitsplatz/Maschine, Kalender, Betriebsmittel (Werkzeug, Form, Vorrichtung, Prüfmittel) | `ressourcen` (Wartung in `instandhaltung`, Anbindung in `maschinendaten`) |
| **Mess- und Prüfmittel** mit Kalibrierplan, Kalibriervorgang, Zeugnis, Ausgabe, Rückwirkungsprüfung | heute `ressourcen` (Art des Betriebsmittels, nur Frist und Sperre); **entschieden, noch nicht gebaut:** eigenes Modul `pruefmittel` in Schicht 2 ([Konzept](konzepte/pruefmittel.md)) |
| **Zerspanwerkzeuge** (Komponente, Komplettwerkzeug, Werkzeugliste, Werkzeugbestand, Magazinbelegung) | Modul `werkzeuge` in Schicht 2 (Stufen 1 und 2 gebaut), Werkzeugbestand dort und nicht in `lager`; benannte Sonder- und Formwerkzeuge bleiben Betriebsmittel in `ressourcen` ([Konzept](konzepte/werkzeuge.md)) |
| Stückliste, Stammarbeitsplan, Rezeptur | `technik` |
| Fertigungsauftrag und Rückmeldung | `fertigung` (Belegung und Termin in `plantafel`) |
| Bestand, Reservierung | `lager` |

### 4 Querschnitt

| Thema | Regel |
|---|---|
| Mandant | aus der Sitzung, automatischer Filter; Hintergrundarbeit läuft in einem Systemkontext, dessen Mandant aus dem Ereignis stammt und nie leer ist |
| Rechte und Feldfilter | Rechte im Manifest; Feldrechte gelten auch für Felder, die über einen Vertrag in ein anderes Modul gelangen |
| Änderungsprotokoll | je Schema in derselben Transaktion; Folgeänderungen tragen den Auslöser (Vorgang, Ereignis) |
| Mengen | Werttypen und Umrechnung im Kern, nur `decimal` |
| Artikel und Index | gemeinsamer Werttyp `Artikelbezug`; der Änderungsdienst fragt über `IIndexverwendung` alle Module nach offenen Belegen und Beständen; Zeichnungsteile haben ab der Anfrage einen Artikel (Vorartikel), nur freigegebene Artikel dürfen in Lager, Einkauf und Fertigung |
| Platten und Zuschnitte | Nenndicke am Artikel; Rohdicke, Ausgangsdicke und Endstärke getrennt; Zuschnitt und Zwischenstärke sind Positionen auf dem Plattenartikel ([Konzept](konzepte/plattenbearbeitung.md)) |
| Vorgänge | Typen im Manifest des besitzenden Moduls; der Vorgangsdienst ändert keine fremden Daten, er veröffentlicht die Entscheidung |
| Dokumente | Module speichern nur `Dokumentverweis` (Nummer, Version); Ablage am `Objektbezug` |
| Nummernkreise | Kern-Dienst, Kreise im Manifest, je Mandant eindeutig und lückenlos |
| Ereignisse | Ausgangsbuch je Schema in der Fachtransaktion, Zusteller im Host, Eingangsbuch für Idempotenz; Ereignisse sind versionierte Records in den Verträgen des veröffentlichenden Moduls |
| Betriebskalender | Kern-Schnittstelle `IBetriebskalender`, implementiert von `ressourcen` |
| Objektbezug und Belegfluss | Werttyp `Objektbezug(modul, objektart, schluessel)`; Auflöser je Modul; Vorgänger und Nachfolger eines Belegs als gemeinsame Sicht |
| Druck, Listen, Import | je ein gemeinsamer Dienst bzw. eine gemeinsame Komponente |

#### Mess- und Prüfmittel

Prüfmittel sind eine eigene, sichtbare Sache und kein Anhängsel der Betriebsmittel: Wer misst, muss wissen, ob das
Messmittel kalibriert ist, und nach einem Befund muss feststehen, welche Aufträge damit geprüft wurden.
**Gebaut** sind Stamm, Fristen, Sperre und Etikett ([Welle 17](welle17-pruefmittel.md)), das Messprotokoll ([Welle 19](welle19-pruefmittel2.md)) sowie
Ausgabe und Sendung ans Labor ([Welle 20](welle20-pruefmittel3.md)).
Das [Konzept](konzepte/pruefmittel.md) legt fest (**entschieden am 28.12.2026**; die Rückwirkung folgt mit Stufe 4):

| Punkt | Vorschlag |
|---|---|
| Modul | `pruefmittel` in Schicht 2 neben `ressourcen`; besitzt Prüfmittel, Typ, Kalibrierplan, Kalibriervorgang mit Messpunkten, Ausgabe, Meldung, Sendung an das Labor, Rückwirkungsprüfung |
| Verträge | A `IPruefmittelAuskunft` (einsetzbar am Stichtag), K `IPruefmittelsperre`, E `IPruefmittelverwendung` (implementiert von `fertigung` und `qualitaet`, Muster wie `IIndexverwendung`) |
| Ereignisse | `pruefmittel.pruefmittel.gesperrt`, `.freigegeben`, `pruefmittel.kalibrierung.abgeschlossen`, `pruefmittel.rueckwirkung.entschieden` |
| Geänderte Grenzen | Art „Prüfmittel“ verlässt das Betriebsmittel in `ressourcen`; „Kalibrierung“ verlässt `instandhaltung` (Prüffristen prüfpflichtiger Arbeitsmittel bleiben dort); `qualitaet` nutzt `pruefmittel` für die Prüfmittel am Messwert |
| T-Codes | `PM01`–`PM03`, `PM05`, `PM11`, `PM13`, `PM21`, `PM31`, `PM41`, `OPM1` |

#### Zerspanwerkzeuge

**Gebaut** sind die Stufe 1: Klassen, Komponente, Komplettwerkzeug, Werkzeugliste, Bestand, Bestellvorschlag ([Welle 18](welle18-werkzeuge.md)), und die Stufe 2: gekennzeichnete Halter, Magazin, Netto-Rüstliste, Verbrauch mit Auftragsbezug ([Welle 19](welle19-werkzeuge2.md)).
Fräser, Bohrer, Wendeplatten und Halter sind Verbrauchsgut in Menge mit Zusammenbau, Liste je Programm und
Bewegungen; das passt weder zum Betriebsmittel (ein benanntes Stück mit Frist) noch zum Artikel (Index, Charge,
Kundenbeleg). CAM und Voreinstellgerät bleiben eigenständig; übernommen werden deren Ergebnisse als Datei.
TW-ERP schreibt nie selbst in eine Steuerung. Das [Konzept](konzepte/werkzeuge.md) schlägt vor:

| Punkt | Vorschlag |
|---|---|
| Modul | `werkzeuge` in Schicht 2 hinter `material`, `ressourcen`, `partner`; besitzt Klasse, Komponente, Komplettwerkzeug (Typ und Exemplar), Werkzeugliste, Werkzeugbestand mit Buchungen, Magazinbelegung, Schleifsendung |
| Verträge | A `IWerkzeugAuskunft` (Stamm, Werkzeugliste, Rüstbedarf brutto und netto, Kostensatz und gebuchte Werkzeugkosten unter Feldrecht), K `IWerkzeugeinsatz` (Aufrufer `fertigung` nach der Rückmeldung), E `IWerkzeuglistenverwendung` (implementiert von `fertigung`, später `technik`), E `IRuestauftraege` (Arbeitsgänge je Karte und Maschine, implementiert von `fertigung`) |
| Ereignisse | `werkzeuge.meldebestand.unterschritten`, `werkzeuge.werkzeugliste.freigegeben`, `werkzeuge.exemplar.verschlissen` |
| Geänderte Grenzen | Art „Werkzeug“ am Betriebsmittel meint nur noch benannte Sonder- und Formwerkzeuge; `lager` führt keinen Werkzeugbestand; `einkauf` übernimmt Bestellvorschläge als Bedarf; `kalkulation` kann Typnummer, werkzeugeigene Schnittwerte und einen optionalen Kostenbaustein „Werkzeugverbrauch“ nutzen |
| Vorkehrungen ohne das Modul | `fertigung`: Programmname und Werkzeugliste am Arbeitsgang, Rüsten und Fertigen getrennt gemeldet, eine Stelle für Folgebuchungen nach der Rückmeldung; `kalkulation`: optionaler Schlüssel am Feld „Werkzeug“ |
| T-Codes | `WZ01`–`WZ03`, `WZ05`, `WZ11`–`WZ13`, `WZ21`–`WZ23`, `WZ25`, `WZ27`, `WZ31`, `WZ41`, `WZ51`, `OWZ1` |

#### Maschinen

Ein Adapterdienst läuft als eigener Prozess, puffert lokal und liefert Maschinenereignisse an `maschinendaten`
(Maschine, Zeitstempel, Art, Wert, Quelle, Idempotenzschlüssel). Eine manuelle Rückmeldung erzeugt dasselbe Ereignis
mit Quelle „Mensch“. Ausbau in Stufen: (1) Code auf der Laufkarte und manuelle Meldung, (2) Dateiübergabe für
Programme und Schachtel- bzw. Zuschnittergebnisse, (3) offene Maschinenstandards mit Branchenprofilen, nur lesend,
(4) Nachrichtenprotokolle und Signale für ältere Maschinen und Zähler.

#### Fremdsysteme

Alle Wege laufen über `integration` mit Schnittstellenkatalog und Übertragungsprotokoll: Buchungsexport und
E-Rechnung (`faktura`), Zeitbuchungs-Import (`personal`), E-Mail-Ausgang, Datei-Import und -Export. Kein Modul ruft
zur Laufzeit einen fremden Dienst außerhalb des eigenen Netzes auf.

### 5 Abhängigkeitsregeln

| Nr | Regel |
|---|---|
| R1 | Jedes Modul hat genau eine Schicht. Referenziert werden nur Verträge tieferer Schichten; in Schicht 4 zusätzlich Module, die in der festgelegten Reihenfolge davor stehen. |
| R2 | Der Graph aller Vertragsreferenzen ist zyklenfrei, auch über optional aufgelöste Verträge. |
| R3 | Nach oben wird nur über Ereignisse (oben abonniert unten) oder Erweiterungspunkte (unten definiert, oben implementiert) gesprochen. |
| R4 | Stammdatenmodule kennen keine Belege. „In Verwendung?“ beantworten Belegmodule über einen Erweiterungspunkt. |
| R5 | Belege speichern fachliche Schlüssel und den Stand der übernommenen Stammwerte; Abweichungen werden angezeigt, nicht still übernommen. |
| R6 | Technologie-Bausteine werden von keinem Modul referenziert; ohne Baustein läuft die Kette mit freien Arbeitsgängen. |
| R7 | Änderungen in einem fremden Modul nur über dessen Kommando-Vertrag (idempotent, eigene Transaktion) oder ein Ereignis; kein SQL auf fremde Schemas. |
| R8 | Auskünfte sind nebenwirkungsfrei und liefern Records mit fachlichen Schlüsseln; sensible Felder sind gekennzeichnet. |
| R9 | Sichten halten nur Einstellungen und Lesemodelle. |
| R10 | Adapterdienst und Fremdsysteme sprechen nur mit `maschinendaten` bzw. `integration`. |

#### Vertragsarten

| Art | Kennzeichen | Implementiert von |
|---|---|---|
| Auskunft | `I…Auskunft`, nur lesend | Besitzer |
| Kommando | Schnittstelle mit Verb, Idempotenzschlüssel | Besitzer |
| Erweiterungspunkt | Attribut `[Erweiterungspunkt]` | beliebig viele höhere Module |
| Ereignis | versionierter Record mit Mandant und Zeit | veröffentlicht vom Besitzer |

#### Manifest und Architekturtests

Das Manifest nennt zusätzlich: Schicht, optional genutzte Verträge, Vorgangstypen, Ereignisse, Nummernkreise,
Transaktionscodes.

| Test | Prüft |
|---|---|
| Module automatisch finden | jedes Modul nimmt an den Grenztests teil, ohne Handliste |
| Manifest = Wirklichkeit | angegebene Abhängigkeiten entsprechen den referenzierten Verträgen |
| Schichten und Zyklen | R1, R2 |
| Vertragsarten | jede Schnittstelle ist Auskunft/Kommando (im Besitzer implementiert) oder Erweiterungspunkt; Ereignisse versioniert und serialisierbar |
| Kein fremdes Schema | Migrationen und SQL eines Moduls nennen nur das eigene Schema |
| Nummernkreise | jede fachliche Nummer kommt aus einem Kreis des Manifests |
| Feldrechte in Verträgen | sensible Felder erscheinen in Antworten nutzender Module nur mit Recht |
| Teilinstallation | der Host startet mit jedem Modul allein samt Pflichtabhängigkeiten |
| Transaktionscodes | eindeutig über alle Module |
| Hintergrund ohne Mandant | Zugriff mit leerem Mandanten scheitert |
| Oberfläche | Seiten eines Moduls importieren keine Seiten anderer Module |

### 6 Ausbaustufen

| Stufe | Inhalt |
|---|---|
| 0 Plattform | Manifest und Architekturtests erweitern, Nummernkreise, Objektbezug, Ausgangsbuch mit Zusteller, Kalender-Schnittstelle, Feldfilter über Vertragsgrenzen, Oberfläche in Modulordnern |
| Kern | `kalkulation` (Rechenkern, Schema, Kopf) → `partner` → `preise` → `dms` (Minimum) → `vorgang` (Kern) → `angebot` → `technik` → `auftrag` → `lager` → `einkauf` → `fertigung` → `plantafel` → `versand` (Lieferschein) |
| Ausbau | Technologie-Bausteine der Halbzeugherstellung und Blechbearbeitung, `terminal`, Änderungsdienst, `qualitaet`, `monitor`, `faktura`, Nachkalkulation, Beschichtung, `instandhaltung` |
| Komfort | weitere Technologie-Bausteine, `maschinendaten` mit Adapterdienst, `personal`, Tourenplanung, `crm`, `portal` |
