# Welle 5: Belegdienst (Paket D)

Stand 23.12.2026, Zweig `welle5/druck`. Beim Zusammenführen ins Backlog bzw. Konzept übernehmen und löschen.

## Gebaut

- **Plattformmodul `druck`** mit Vertrag `TwErp.Druck.Contracts`: `IBelegdruck` (neutrales Belegmodell → PDF) und `IBelegtexte` (passende Textbausteine mit gefüllten Platzhaltern).
- **OVT1 „Briefkopf und Textbausteine“:** Firma, Absenderzeile, Kopfzeilen, Seitenfuß Deutsch und Englisch, Logo, Textbausteine je Platz, Sprache und wahlweise Kunde, Muster-Beleg (kurz, mehrseitig, Staffel) in der Seite.
- **Dokumentart „Angebot“ in `dms`:** ausgegebener Beleg, nur vom System abgelegt, für jeden unveränderlich, bleibt auch nach dem Löschen des Objekts.
- **Nicht gebaut:** Modul `angebot`. Den Weg Drucken → Ablegen prüft ein Datenbanktest mit einem Testobjekt.

## PDF-Bibliothek

**PdfPig 0.1.16, Apache-2.0** (nuget.org, Lizenz im Paket und in `LICENSE` am Tag `v0.1.16` geprüft am 23.12.2026). Rein verwaltet, keine Folgepakete, keine nativen Teile, letzte Änderung im Quellstand
21.12.2026, keine bekannten Schwachstellen (`dotnet list package --vulnerable`). PdfPig setzt keine Tabellen; Umbruch, Übertrag und Kopf macht das Modul selbst.

| Geprüft | Ergebnis |
|---|---|
| PDFsharp/MigraDoc | seit 6.5.0 AGPL-3.0 oder kommerziell; die letzte MIT-Fassung 6.2.4 wird nicht mehr gepflegt |
| QuestPDF | Paket nennt eine eigene Lizenz, keinen freizügigen SPDX-Ausdruck; deshalb nicht weiter geprüft (Lizenztext nicht gelesen) |
| SkiaSharp 4.159.0 | MIT, bringt aber große native Bibliotheken je Betriebssystem mit |

Enthaltene Daten von PdfPig (Glyphenlisten, Schriftmaße, CMaps, Farbprofil) stehen einzeln in `tools/lizenzquellen.mjs`. Die Belegschrift IBM Plex Sans (OFL-1.1) war schon dabei; sie ist verlustfrei aus WOFF ausgepackt.

## Messwerte (Entwicklungsrechner, Release)

| Fall | Zeit | Speicher |
|---|---|---|
| 200 Positionen, 14 Seiten, 48 KB | 135 ms einschließlich Zurücklesen | 40 MB angefordert |
| 10 solche Belege gleichzeitig | 543 ms zusammen | Spitze 36 MB über Ruhe |

## Migrationen

`druck` `Initial` (neues Schema: `briefkopf`, `logo`, `textbaustein`). Sonst keine; die Dokumentart steht in `dms` als Text.

## Gemeinsame Dateien

- `.gitattributes`, `Directory.Packages.props`, `TwErp.slnx`, `TwErp.Host.csproj`, `Program.cs`, `THIRD-PARTY-NOTICES.txt`, `tools/lizenzen.mjs` (Vermerk aus einer HTML-Seite), `tools/lizenzquellen.mjs`.
- `dms`: `DokumentVertrag.cs`, `Ablageregeln.cs`, `DmsModule.cs`, `DokumentEndpunkte.cs`, `Dokumentablage.cs`.
- Oberfläche: `App.tsx`, `lib/router.ts`, `lib/protokoll.ts` (Feldnamen je Seite), `lib/dokumente.ts`, `Dokumentekarte.tsx`, `LaunchpadPage.tsx`, `styles/app.css` (am Ende).
- Tests: `EndpunktschutzTests`, `ListenendpunktTests`, `AblageregelnTests`, `DmsHostTests`, `e2e/a11y.spec.ts`, `e2e/rahmen.spec.ts`.

## Annahmen

1. **Pflegen darf ab Werk nur der Administrator** (`druck.vorlage.aendern`); auch das Muster. In PFCG anders verteilbar.
2. **Kein Vorschlag für Firmenangaben:** Ein neuer Mandant hat einen leeren Briefkopf. Demodaten sind als erfunden gekennzeichnet.
3. **Ein Beleg je Version** heißt je Version ein eigener Dateiname; derselbe Name mit anderem Inhalt wird abgelehnt.
4. **Text für einen Kunden geht vor** den allgemeinen; dessen Vorgabe verdrängt die allgemeine.
5. **Logo** wird sofort gesichert, der übrige Briefkopf mit Strg+S.

## Fachkundig prüfen

Pflichtangaben auf Belegen, Wortlaut der Texte (Gültigkeit, Freibleibend), Aufbewahrungsfristen und ob die Ablage dafür genügt. Das Programm behauptet dazu nichts; OVT1 weist darauf hin.

## Funde

- Die Beispieltexte im Änderungsprotokoll brauchen eigene Feldnamen je Seite: „Vorgabe“ hieß überall „Vorgabe für neue Kalkulationen“, auch bei den Zahlungsbedingungen (OBB8, dort unverändert).

## Offen

- **Linux nur gebaut** (`linux-x64` beim Erzeugen der Lizenzhinweise), nicht gelaufen; das prüft die CI mit `TwErp.Druck.Tests`.
- Kein PDF/A und keine Auszeichnung für Vorleseprogramme.
- Bei JPEG prüft der Server Aufbau und Maße; die Bilddaten selbst liest erst der Betrachter. PNG wird ganz gelesen und neu geschrieben.
- Das PDF im Rahmen von OVT1 zeigt der Testbrowser nicht; in Edge von Hand angesehen.
