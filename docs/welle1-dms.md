# Welle 1: Dokumente (`dms`-Minimum)

Stand 22.12.2026, Zweig `welle1/dms`, Backlog 2e Punkt 9. Nach der Welle wandern offene Punkte ins Backlog.

## Gebaut

Modul `dms` (Schicht Plattform, Schema `dms`): Dokumente mit Versionen an einem neutralen Objektbezug (Modul, Objektart, fachlicher
Schlüssel). Angebunden: Zeichnungsindex (`material` / `Artikelindex` / `<Artikelnummer>/<Index>`) in MM02, MM03 und MM05, Kalkulation
(`kalkulation` / `Kalkulation` / `<Nummer>`) in KA02.

- **Ablegen** durch Ziehen, Wählen und Strg+V, mehrere Dateien auf einmal; ein Fehler hält die übrigen nicht auf. In MM05 liegt die Zeichnung
  schon beim Erfassen bereit und wird mit dem Anlegen am Index abgelegt.
- **Version statt Überschreiben:** gleicher Name am Objekt oder auf das Dokument gezogen = neue Version, gleicher Inhalt = nichts.
- **Dokumentart** wird aus Endung und Name vorgeschlagen (Zeichnung, STEP, Zeugnis, E-Mail, Sonstiges) und ist änderbar.
- **Freigegebener oder gesperrter Index:** Zeichnung und STEP sind festgeschrieben. Eine fehlende erste Zeichnung darf nachgereicht werden; ersetzen,
  danebenlegen, umwidmen und entfernen nur mit `material.index.freigeben` **und** Grund, die alte Version bleibt.
- **Entfernen** ist ein Kennzeichen mit Grund (`dms.dokument.entfernen`); Inhalt und Versionen bleiben.
- **Verträge:** Auskunft `IDokumente`, Kommando `IDokumentablage` (Ablegen), Erweiterungspunkt `IDokumentobjekt` (das Fachmodul sagt, ob es das Objekt
  gibt und was der Benutzer daran darf).
- **Oberfläche:** Baustein `components/dokumente/Dokumentekarte.tsx`; KA02 hat im Kopf einen Sprung „Dokumente (n)“.

## Speicherort: Datenbank

Inhalte liegen in `dms.dateiblock` (Blöcke zu 256 KB), je Mandant und Prüfsumme (SHA-256) einmal.

| | Datenbank (gewählt) | Dateiablage unter `daten\` |
|---|---|---|
| Sicherung | im bestehenden `.dump` enthalten | eigener Weg nötig; ein `.dump` allein wäre unvollständig |
| Update | keine Änderung an `twerp-betrieb` | das Update führt noch das **alte** Werkzeug aus, es kennt den Ordner nicht |
| Rückfall | Verweise und Inhalte immer vom selben Stand | müssten getrennt zusammenpassen |
| Rechte | keine neuen; der Host schreibt nur in seine Datenbank | Dateien fremder Herkunft auf der Platte des Dienstes |
| Preis | Sicherung und Rückfall dauern länger, jede Sicherung enthält alle Dateien | Sicherung bliebe klein |

Gemessen auf dem Entwicklungsrechner mit 500 MB nicht komprimierbarer Daten: Sichern 43 s (Datei 570 MB), Zurückspielen 18 s, Inhalt danach gleich. 10.000
Zeichnungen zu 100 KB sind rund 1 GB, also etwa anderthalb Minuten je Sicherung. Werden es Dutzende GB, ist der Wechsel auf eine Dateiablage auf
`Dokumentablage` und `Dateiantwort` begrenzt; Verträge und Tabellen `dokument`/`dokumentversion` bleiben.

## Sicherheit

- **Empfang:** Größe (`Dokumente:MaxMegabyte`, Vorgabe 50) und Zahl je Objekt (`Dokumente:MaxJeObjekt`, 200) begrenzt, höchstens acht Empfänge zugleich, Abbruch
  nach 15 Minuten. Gelesen wird blockweise; der Speicherbedarf hängt nicht von der Dateigröße ab. Bricht etwas ab, bleibt nichts zurück.
- **JSON mit Base64-Blöcken** statt eines Datei-Uploads: so gilt Leitplanke T14 (CSRF-Kopf und nur JSON) ohne Ausnahme und ohne Eingriff in den Kern. Preis:
  ein Drittel mehr Übertragung im eigenen Netz.
- **Typ am Inhalt:** Erlaubnisliste PDF, PNG, JPEG, TIFF, STEP, DXF, DWG, EML, MSG, DOCX, XLSX, TXT, CSV; Endung und Dateianfang müssen passen. Kein HTML, SVG,
  ZIP, keine Makrodateien.
- **Auslieferung:** fester Inhaltstyp, `nosniff`, `Content-Disposition`, `Content-Security-Policy: default-src 'none'; sandbox; frame-ancestors 'self'`,
  `no-store`. Im Browser nur PDF, PNG und JPEG. PDF zeigt der Betrachter des Browsers unter dieser Richtlinie (mit Chromium und Edge geprüft); das Attribut `sandbox` am
  Rahmen selbst verträgt der Betrachter nicht.
- **Rechte** laufen immer über das Objekt, auch bei Aufrufen über die Id; ohne Recht, im fremden Mandanten und bei unbekannter Objektart kommt gleich 404.
- **Kein Virenscanner:** Erlaubte Dateien können trotzdem schädlich sein (präparierte PDF, Office-Datei). Der Schutz auf den Arbeitsplätzen bleibt nötig.

## Annahmen

1. Kalkulator und AV dürfen entfernen, der Vertrieb legt ab, Werker und „Nur lesen“ sehen. An der Kalkulation legt ab, wer sie ändern darf, der Vertrieb also nicht.
2. Wer die Kalkulation sieht, sieht alle ihre Dokumente. Ein Lieferantenangebot mit Einkaufspreisen ist damit auch für den Vertrieb sichtbar; Dokumente
   mit eigenem Feldrecht gibt es nicht.
3. Dokumente werden über ihre Id angesprochen, nicht über eine Nummer (Zielmodell: „Nummer, Version“). Ein Nummernkreis lohnt erst, wenn jemand Dokumente nach
   Nummer sucht.
4. Löscht jemand einen Index, Artikel oder eine Kalkulation, gelten die Dokumente als entfernt; der Inhalt bleibt in der Datenbank.
5. Der Demomandant startet ohne Dokumente; „Demodaten zurücksetzen“ löscht abgelegte samt Inhalt.
6. Kein Ereignis `DokumentAbgelegt`: es gibt noch keinen Abonnenten.

## Funde

- **Testrunde:** Der Vertrieb kommt aus MM05 immer in die Anzeige (MM03) und konnte dort zuerst nichts ablegen. Behoben: Wer Artikel nicht ändern darf, legt auch in der
  Anzeige ab. Nach der Freigabe in MM05 zeigte die Karte noch den alten Zustand; behoben.
- **Sicherung komprimiert langsam:** `pg_dump` läuft mit der Vorgabe. Mit `-Z zstd:3` dauerten 50 MB 2,4 s statt 6,7 s bei etwas kleinerer Datei. Vorschlag für
  `Postgres.SichernAsync`.
- **Sicherungen vor Updates bleiben alle liegen** und enthalten künftig jeweils alle Dokumente. Aufbewahrung (Betrieb Paket 2) wird damit dringlicher.
- **Update von Hand:** Zwischen Beginn der Sicherung und dem Anhalten des Hosts kann weitergearbeitet werden; scheitert das Update, fehlen diese Eingaben. Das Fenster wächst
  mit der Dauer der Sicherung. Über die Oberfläche sind die Seiten so lange gesperrt.

## Eingaben je Aufgabe (demo.vertrieb, demo.av)

Gezählt sind Felder, Klicks, Tasten und Ablegen.

| Aufgabe | Eingaben |
|---|---|
| Vorartikel mit Zeichnung, erstes Teil (mit Aufruf MM05) | 11 |
| zweites Teil desselben Kunden und Verfahrens | 6 |
| drittes Teil, anderer Kunde und anderes Verfahren | 9 |
| neue Fassung der Zeichnung als Version 2, aus MM05 heraus | 3 |
| AV: Zeichnung ansehen, Werkstoff und Gewicht ergänzen, Index und Artikel freigeben | 10 |
| Vertrieb legt danach eine andere Zeichnung ab | abgelehnt mit Hinweis auf neuen Index |

Die Zeichnung kostet je Teil genau eine Eingabe. Die vier bis fünf Felder daneben stehen alle im Schriftfeld; sie entfallen erst mit A5.

## Offen

- Auslesen von E-Mails und Zeichnungen (A2, A5), Volltextsuche, Vorschaubilder, Ansicht von TIFF, STEP und DXF.
- Hinweis „keine Zeichnung am Index“ in der Freigabeprüfung (`IDokumente` ist dafür da, noch ohne Nutzer).
- Zeichnungen am Artikel der Kalkulation anzeigen, sobald sie Artikel und Index kennt (Kalkulation Paket 3); Zeugnisdatei am Zeugnis (`material`).
- Verlauf eines Dokuments: Versionen und Gründe stehen an der Karte, das Änderungsprotokoll nur unter `…/{id}/aenderungen`.
- Entferntes endgültig löschen (Speicher, Aufbewahrungsfristen).
- Nach der Welle: `Objektbezug` liegt wortgleich auch im Paket `vorgang` (`Kernel/Objekte/Objektbezug.cs`); beim Zusammenführen dessen Datei nehmen.
- Leitplanken F2 und F3 können in der Spalte „Absicherung“ `DokumenteDatenbankTests` nennen (Änderung nur durch den Nutzer).
