# Konzept Automatisierung: was das System den Mitarbeitern abnimmt

Stand 22.12.2026, Entwurf zur Prüfung. Grundlage: Leitplanken B14 (Routine abnehmen), F15 (eine Quelle), F16 (Stufen),
S12 (KI als Helfer), dazu B7, F1, F14. Ergänzt [Anfragebearbeitung](anfragebearbeitung.md),
[Vorgangskommunikation](vorgangskommunikation.md), [Kalkulation – Ausbau](kalkulation-ausbau.md) und die Reihenfolge 2e
im [Backlog](../BACKLOG.md). Zeitangaben sind **Schätzungen (S)**, keine Messwerte. Rechtliches ist nur benannt und
**zu prüfen**.

Stufen nach F16: **V** = vorbelegen, **P** = vorschlagen und bestätigen, **S** = selbsttätig mit Protokoll und Rücknahme.

## 1 Handgriffe je Rolle

Der größte Hebel ist nicht eine einzelne Automatik, sondern dass jede Angabe genau einmal entsteht und in jeden
Folgebeleg mitgeht (F15). Erst danach lohnen Regeln, zuletzt KI.

| Rolle | Wiederkehrende Handgriffe (Anfrage → Rechnung) | Das System übernimmt |
|---|---|---|
| **Vertrieb** | Anfrage aus Mail und Anhängen abtippen; Teil suchen („hatten wir das schon?“); Kunde, Konditionen, Adressen eintragen; Preise beim Kalkulator erfragen; Zuschnitte von Hand rechnen; Angebot schreiben; nachfassen; Bestellung gegen Angebot vergleichen; Auftragsbestätigung schreiben; Termin in der Fertigung erfragen; Status für den Kunden erfragen | Positionen aus Dateien und Zeichnung (1, 18, 19), Wiederholteil mit letztem Preis (1), Kundendaten (9), Zuschnittpreis sofort (4), Belege aus dem Vorbeleg (3), Wiedervorlage (5), Abweichungsliste (8), Terminvorschlag (20), Status auf einer Seite (11) |
| Kalkulation | Stammwerte in die Kalkulation übertragen; ähnliche Teile suchen; Materialpreise nachschlagen; Staffeln einzeln rechnen; Ist-Zeiten nachhalten | Übernahme aus dem Artikel (2), Vorlage aus ähnlichem Teil (15), Preisstand mit Hinweis (16), Staffeln (gebaut), Nachkalkulation je Auftrag (25, 26) |
| Arbeitsvorbereitung | Arbeitsplan aus der Kalkulation abschreiben; Fertigungsauftrag, Laufkarte, Materialbedarf anlegen; Indexänderungen nachverfolgen | Arbeitsplan aus Kalkulation (10), Auftrag mit Papieren und Reservierung (12), Liste betroffener Vorgänge (24) |
| Einkauf, Lager | Bedarf zusammenzählen; Bestellungen schreiben; Fremdbearbeitung mit Lieferschein; Wareneingang, Charge und Zeugnis erfassen; Reststücke suchen | Bestellvorschlag (13), Fremdauftrag aus Arbeitsgang (17), Wareneingang gegen Bestellung (14), Restvorschlag (teils gebaut) |
| Meister, Fertigung | Zeiten und Mengen eintippen; Reihenfolge abstimmen; Störungen melden; Schichtübergabe | Rückmeldung per Scan oder Maschinensignal (21), Meldung als Vorgang (7), Schichtbericht (29) |
| Qualität | Prüfaufträge anlegen; Prüfmittel- und Nachweisfristen überwachen; Reklamation zusammentragen | Prüfauftrag aus Prüfplan (22), Fristen als Aufgabe (6), Reklamation mit Bezug vorbelegt (28) |
| Versand | Lieferschein, Etikett, Zeugnisse zusammensuchen; Sperren prüfen | Papiere aus Auftrag und Charge, Sperrprüfung (23) |
| Buchhaltung | Rechnung aus Lieferschein abtippen; Export; offene Posten nachhalten | Rechnungsvorschlag aus Lieferung (27), Buchungsexport und Erinnerungsvorschlag (30) |
| Verwaltung | Dubletten, unvollständige Stammsätze, Benutzer und Vertretungen | Dublettenhinweis, Liste „fehlt“, Archivvorschlag (gebaut), Rollenvorlagen (31) |

## 2 Katalog

Sortiert nach Nutzen zu Aufwand. Paket nach Reihenfolge 2e (z. B. 2e.8 = Kalkulation Paket 3). KI: – = nur Regeln,
o = KI möglich, aber nicht nötig, **x** = ohne KI/OCR nicht sinnvoll.

| Nr | Automatik | Rolle | Ohne sie | Stufe | Auslöser, Datenquelle | Modul, Paket | Nutzen | Aufwand | Risiko | KI |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | Wiederholteil erkennen: letzte Kalkulation, Preis und Staffeln anbieten | Vertrieb, Kalkulation | suchen, neu kalkulieren | P | Kunde + Zeichnungsnummer + Index (Dublettenschlüssel vorhanden) | `material`, `kalkulation`; 2e.8, 2e.10 | hoch: häufigster Fall, Minuten statt halbe Stunde je Position (S) | klein | alter Preisstand; Stand zeigen (B7) | – |
| 2 | Stammwerte in die Kalkulation übernehmen (Werkstoff, Gruppe, Gewicht, Oberfläche m²) | Kalkulation | doppelt eingeben | V | Artikel und Index | 2e.8 | hoch: jede Kalkulation | klein | gering | – |
| 3 | Folgebeleg aus Vorbeleg (Anfrage → Angebot → Auftrag → Fertigungsauftrag → Lieferung → Rechnung) | alle | abtippen | V | Vorbeleg, Bezug bleibt gespeichert | je Modul; 2e.12 | hoch: Kern von F15 | mittel, Bauprinzip | Fehler wandern mit; Abweichung zeigen | – |
| 4 | Zuschnitt sofort anbieten: Maße → Gewicht, Preis, Mindermenge | Vertrieb | Rechnen von Hand, Rückfrage | V; Angebot P | Maße, Dichte (gebaut), Preisblatt | 2e.11 (A3), `preise`, `angebot` | hoch: Massengeschäft, unter einer Minute je Position (S) | mittel | falsches Preisblatt; Herkunft zeigen | – |
| 5 | Angebot nachfassen, Ablauf der Gültigkeit | Vertrieb | Kalender, Gedächtnis | S (Aufgabe); Text P | Frist am Angebot | `vorgang`, `angebot`; 2e.12 | hoch: verlorene Angebote | klein nach `vorgang` | Aufgabenflut; bündeln | o |
| 6 | Fristenwächter: Abgabefrist, offene Rückfrage, Prüfmittel, Wartung, Nachweise | alle | Listen nebenher | S (Aufgabe); Sperre P | Datum am Objekt, Betriebskalender | `vorgang`-Kern; Quellen A2, `ressourcen`, `instandhaltung`, `qualitaet` | hoch: ersetzt Nebenlisten | klein bis mittel | falsche Stammfristen | – |
| 7 | Arbeitsvorrat je Person und Rolle | alle | Zuruf, Mail | S | Vorgänge, Fristen, „fehlt“-Listen | `vorgang`-Kern | hoch: eine Liste statt Suchen | mittel | – | – |
| 8 | Auftrag aus Bestellung mit Abweichungsprüfung (Preis, Menge, Termin, Index) | Vertrieb | Zeile für Zeile vergleichen | P | Bestellung gegen Angebot | `auftrag`; 2e.12 | hoch: teure Fehlerquelle | mittel | Bestelltext frei; Auslesen getrennt (19) | o |
| 9 | Kundendaten vorbelegen (Konditionen, Adressen, Ansprechpartner, Zeugnispflicht, Regenerat-Sperre) | Vertrieb | je Beleg neu | V | Kundenstamm | `partner`; 2e.12 | hoch | klein | gering | – |
| 10 | Arbeitsplan aus freigegebener Kalkulation | AV | abschreiben | V | Arbeitsgänge, Zeiten | `technik`; 2e.12 | hoch | mittel | Kalkulation gröber als Plan | – |
| 11 | Statusauskunft: Auftrag mit Fortschritt, Fremdbearbeitung, Versand auf einer Seite | Vertrieb | Meister fragen | S (Anzeige); Meldung an Kunden P | Rückmeldungen, Bestellungen, Lieferung | `auftrag`, `fertigung`, `monitor` | hoch: entlastet zwei Rollen | mittel | Status nur so gut wie die Rückmeldung | – |
| 12 | Fertigungsauftrag, Laufkarte, Reservierung bei Auftragsfreigabe | AV | drei Erfassungen | P | Auftrag, Arbeitsplan | `fertigung`, `lager` | hoch | mittel | Losgröße; bestätigen | – |
| 13 | Bedarf und Bestellvorschlag (Auftragsbedarf, Meldebestand, Halbzeuglängen, Plattenformate) | Einkauf | zusammenzählen | P | Aufträge, Bestand, Konditionen | `lager`, `einkauf` | hoch | mittel bis groß | Bestand muss stimmen | – |
| 14 | Wareneingang gegen Bestellung, Charge und Zeugnis zuordnen | Lager | abtippen | V | Bestellung; Zeugnis als Datei | `einkauf`, `lager`, `material` | mittel bis hoch | mittel | Zeugnis auslesen unsicher | o |
| 15 | Kalkulationsvorlage aus ähnlichem Teil oder Teilefamilie | Kalkulation | neu aufbauen | P | Verfahren, Werkstoff, Maße | 2e.11 (A3) | mittel bis hoch | mittel | „ähnlich“ ist nicht gleich | o |
| 16 | Preisstand: Hinweis bei altem Materialpreis, Neuberechnung offener Angebote vorschlagen | Kalkulation | merkt niemand | P | Stand am Richtpreis | 2e.8, `preise` | mittel: Marge | klein | – | – |
| 17 | Fremdbearbeitung: Bestellung und Beistell-Lieferschein aus dem Arbeitsgang | Einkauf, Versand | zwei Belege von Hand | P | Arbeitsgang, Preise KA12 | `einkauf`; 2e.11, 2e.12 | mittel | mittel | – | – |
| 18 | Zeichnung auslesen (Nummer, Index, Benennung, Werkstoff, Gewicht) | Vertrieb | Schriftfeld abtippen | P | PDF-Text, OCR, STEP | A5; 2e.10 | hoch bei vielen Neuteilen | groß | Lesefehler; immer bestätigen | **x** |
| 19 | Anfrage aus E-Mail: erst Mail mit Anhängen ablegen → Positionen je Datei, später Postfach | Vertrieb | abtippen, Dateien sortieren | P | abgelegte Mail; später Postfach | A2, `dms`; Postfach `integration` | hoch | klein (Ablage), groß (Postfach, Inhalt) | Zuordnung falsch; Postfach und Datenschutz zu prüfen | **x** für Inhalt |
| 20 | Terminvorschlag | Vertrieb, AV | Meister fragen | P | erst Lieferzeit je Technologie + Beschaffungszeit, später Belegung | A2 (Eingabe), `plantafel` | hoch, aber erst mit Belegung verlässlich | klein (grob), groß (Belegung) | Scheingenauigkeit; Zusage bleibt beim Menschen | – |
| 21 | Rückmeldung per Scan oder Maschinensignal | Werker | eintippen, Zettel | V bis S | Laufkarte, Maschinenereignis | `terminal`, `maschinendaten` | hoch: Grundlage für 11, 25 | groß | Signal ≠ Gutteil | – |
| 22 | Prüfauftrag aus Prüfplan bei Auftragsstart und Wareneingang | Qualität | anlegen | S | Prüfplan, Ereignis | `qualitaet` | mittel | mittel | – | – |
| 23 | Versandpapiere: Lieferschein, Etikett, Zeugnis aus Chargen; Prüfung von Sperren | Versand | zusammensuchen | V; Sperrprüfung S | Auftrag, Charge, F11 | `versand` | hoch: täglich | mittel | falsches Zeugnis; Chargenbezug zwingend | – |
| 24 | Indexänderung: betroffene offene Vorgänge und Bestände auflisten (F6) | AV | suchen | S (Liste); Entscheidung P | `IIndexverwendung` | Änderungsdienst | mittel, selten, teuer bei Fehlern | mittel | – | – |
| 25 | Nachkalkulation je Auftrag: Ist gegen Plan | Kalkulation | Auswertung von Hand | S | Rückmeldungen | `fertigung`, `kalkulation` | hoch auf Dauer | mittel | Ist-Daten lückenhaft | – |
| 26 | Korrekturvorschlag für Richtwerte aus Ist-Zeiten | Kalkulation | Bauchgefühl | P | verdichtete Ist-Zeiten je Arbeitsplatz und Arbeitsgang | `kalkulation` | hoch, erst ab genug Aufträgen | mittel | wenige Fälle, Ausreißer; Leistungsdaten zu prüfen | o |
| 27 | Rechnungsvorschlag aus Lieferung, auch gesammelt | Buchhaltung | abtippen | P; Buchen Mensch | Lieferschein, Auftragspreis | `faktura` | hoch | mittel | Teillieferung, Preisänderung; Formvorgaben E-Rechnung zu prüfen | – |
| 28 | Reklamation mit Auftrag, Charge, Prüfergebnis vorbelegt | Qualität | zusammentragen | V | Bezug am Vorgang | `qualitaet`, `vorgang` | mittel | klein | – | – |
| 29 | Tages- und Schichtbericht | Meister | Übergabe mündlich | S | Vorgänge, Rückmeldungen | `monitor` | mittel | klein | – | o |
| 30 | Buchungsexport, Erinnerungsvorschlag für offene Posten | Buchhaltung | Export, Liste | P | Rechnungen, Zahlungseingang | `faktura`, `integration` | mittel | mittel | führendes System festlegen (F15) | – |
| 31 | Stammdatenpflege: Dubletten, „fehlt“, Archivvorschlag, Rollenvorlagen, Vertretung | Verwaltung | Durchsicht | P | Stamm, Nutzung | teils gebaut; `system` | mittel | klein | – | – |
| 32 | Machbarkeit: Teil gegen Arbeitsraum und Pressformat prüfen | Kalkulation, AV | Erfahrung | V (Hinweis) | Arbeitsraumdaten | 2e.6 (5b–5d) | mittel | klein | Daten unvollständig | – |
| 33 | Textentwurf für Rückfrage, Nachfassen, Verzugsmeldung | Vertrieb | schreiben | P | Vorgang, Beleg | nach `integration` | niedrig bis mittel: Bausteine reichen meist | klein mit KI | Ton, falsche Zusagen | **x** |
| 34 | Fragen an die Daten in freier Sprache | alle | Liste filtern | P | Leserechte des Benutzers | spät | niedrig: Listen und Suche decken es | groß | falsche Antworten | **x** |

## 3 Was nicht automatisiert wird

1. **Bindendes nach außen** (Angebot, Auftragsbestätigung, Bestellung, Rechnung, Terminzusage): Das System bereitet vor,
   ein Mensch gibt ab (F16). Grund: Haftung und Kundenbeziehung.
2. **Preisentscheidung und Nachlass:** Rechenkern rechnet, Mensch entscheidet. Kein selbsttätiger Preis unter der Preisgrenze.
3. **Freigaben:** Artikel, Zeichnungsindex, Kalkulation, Erstmuster, Sonderfreigabe, Regenerat-Ausnahme, Prüfentscheid.
4. **Reklamationsantwort und Verzugsmeldung an den Kunden:** höchstens Entwurf. Der Ton gehört dem Vertrieb.
5. **Richtwerte selbsttätig ändern:** nur Vorschlag mit Fallzahl und Streuung; bei dünner Datenlage kein Vorschlag.
6. **Feinplanung ohne belastbare Rückmeldungen:** Solange Ist-Daten fehlen, nur grobe Lieferzeit; sonst entsteht Scheingenauigkeit.
7. **Toleranzen, Passungen, Schweißnahtangaben aus der Zeichnung:** nur als Hinweis, nie als Rechengrundlage.
8. **Auswertung der Leistung einzelner Mitarbeiter:** nicht vorgesehen; Ist-Zeiten werden verdichtet (zu prüfen).

## 4 Was die Architektur jetzt braucht

Im Code nachgesehen (Kern, drei Fachmodule), Stand 22.12.2026.

| Baustein | Vorhanden | Fehlt |
|---|---|---|
| Ereignisse | Ausgangs- und Eingangsbuch je Schema, Zusteller als Hintergrunddienst mit Wiederholung und Totliste, Systemkontext je Mandant mit Zweck, Auslöser am Ereignis | – |
| Zeitgesteuerte Regeln | Betriebskalender im Kern; Fristenwächter nur als Absicht im Kommentar | Wächter, der fällige Fristen als Ereignis oder Aufgabe meldet; Regel im besitzenden Modul |
| Aufgabenliste | `Vorgangstyp` im Manifest (noch leer); Arbeitsliste nur in der Vorartikel-Erfassung | Modul `vorgang` mit Posteingang, Quelle „automatisch“ und Schlüssel gegen Doppelte |
| Herkunft am Protokoll | Benutzer oder „system (Zweck)“ als Name | eigenes Feld Herkunft (Benutzer, Regel, Import, KI) mit Regelkennung und auslösendem Ereignis; Anzeige „vom System“ |
| Abschalten je Mandant | einzelne Vorgaben je Mandant | Automatiken im Manifest deklariert (Kennung, Stufe, Vorgabe) und ein Schalter je Mandant; kein allgemeiner Einstellungsspeicher gefunden |
| Vorschlagsspeicher | Vorschläge werden gerechnet, nicht gespeichert | Vorschlag mit Quelle, Wert, Sicherheit, Entscheidung (angenommen, geändert, abgelehnt) und Endwert; Grundlage für Lernen und für die Messung |
| Rücknahme | Änderungsprotokoll, Version, „Stand von damals“ | je selbsttätiger Automatik eine Gegenaktion; Test je Automatik (F16) |
| Dokumente, Postweg | – | `dms`-Minimum (2e.9), E-Mail-Ablage, später `integration` |
| KI-Schnittstelle | – | siehe unten |

**KI-Schnittstelle (S12), als Vertrag im Kern, Umsetzung austauschbar:** feste **Aufgabenarten** (Felder aus Dokument
lesen, Text zuordnen, Text entwerfen, Ähnliches finden) statt freier Aufrufe; jede Aufgabe läuft mit den **Rechten des
Benutzers** und erhält nur die nötigen Felder (**Datenminimierung**, keine Preise oder Personendaten ohne Bedarf); das
Ergebnis ist ein **Vorschlag** im Vorschlagsspeicher mit Kennzeichen „KI“, wird gegen Stamm und Regeln **geprüft** (Werkstoff
bekannt, Gewicht plausibel gegen Maß und Dichte) und nie ungeprüft gesichert; Zahlen rechnet der Rechenkern. Ausführung
getrennt vom Host mit Zeit- und Speichergrenze; fällt sie aus, bleibt jede Seite bedienbar. Modell und **Hardware bleiben
offen**; der Vertrag nennt nur Aufgabe, Eingabe, Ergebnis und Sicherheit.

**Jetzt günstig, später teuer:** Herkunftsfeld am Protokoll, Automatik-Katalog im Manifest mit Schalter, Vorschlagsspeicher
und Fristenwächter. Alle vier sind klein, solange drei Module bestehen, und müssten sonst in jedem neuen Modul nachgerüstet
werden.

## 5 Regeln oder KI

- **Nur Regeln (24 von 34):** 1–4, 6, 7, 9–13, 16, 17, 20–25, 27, 28, 30–32. Das ist der Großteil des Nutzens und braucht keine KI.
- **KI möglich, nicht nötig (6):** 5 und 29 (Text), 8 und 14 (Bestellung, Zeugnis auslesen), 15 (Ähnlichkeit), 26 (Regel mit
  Statistik genügt). Erst ohne KI bauen.
- **Ohne KI/OCR nicht sinnvoll (4):** 18 Zeichnung, 19 Mailinhalt, 33 Textentwurf, 34 freie Fragen.
  Echten Wert hat davon vor allem 18, danach 19 und 8. 33 und 34 sind Komfort.

## 6 Vorschlag: die ersten fünf

| Rang | Automatik | Einordnung in 2e | Warum zuerst |
|---|---|---|---|
| 1 | Wiederholteil und Stammübernahme (1, 2, 16) | 2e.8 Kalkulation Paket 3 | kleinster Aufwand, wirkt bei jeder Position; Schlüssel und Staffeln sind gebaut |
| 2 | Arbeitsvorrat und Fristenwächter (6, 7) als kleiner Kern | vor 2e.10, damit A2 Fristen nicht selbst baut | Grundlage für Nachfassen, Prüffristen, Eskalation; verhindert Nebenlisten |
| 3 | Anfrage aus Dateien: Mail ablegen, Zeichnung auslesen (19 Ablage, 18) | 2e.9, 2e.10 (A2, A5) | größter Eingabeblock des Vertriebs bei Neuteilen |
| 4 | Zuschnitt sofort anbieten und Schnellkalkulation (4, 15) | 2e.11, mit `preise` und `angebot` | Massengeschäft ohne Umweg über die Kalkulation |
| 5 | Belegkette mit Abweichungsprüfung und Nachfassen (3, 5, 8, 9) | 2e.12 `partner` → `angebot` → `auftrag` | hier entfällt das meiste Abtippen und die teuerste Fehlerquelle |

Früh vormerken, spät ernten: Rückmeldung (21) und Nachkalkulation (25, 26) hängen an `fertigung`, entscheiden aber, ob
Termin- und Richtwertvorschläge je verlässlich werden.

**Messbare Ziele** (Zielwerte sind Schätzungen). Ausgangswerte aus dem Praxisweg vom 22.12.2026, sieben Teile, gezählte
Eingaben ohne Minuten: Vorartikel 57 Tastendrücke für das erste, 33 bis 56 für jedes weitere Teil; Kalkulation 12 bis 24
Felder je Teil, mit Dreh-Detail rund 42; gleiche Kalkulation für einen neuen Index 1 Feld. Staffeln und Preise wurden je Teil
neu getippt bzw. abgeschrieben. Minuten und die übrigen Rollen zählt die nächste Testrunde.

| Rolle | Kennzahl | Ziel |
|---|---|---|
| Vertrieb | Eingaben je Anfrageposition | Wiederholteil ≤ 3 (Teil, Menge, Termin); Neuteil mit Zeichnung ≤ 5 Bestätigungen; Zuschnitt ≤ 4 |
| Kalkulation | doppelt eingegebene Stammwerte; Eingaben bis zum Preis beim Wiederholteil | 0; 0 |
| AV | von Hand geänderte Zeilen im Arbeitsplan aus Kalkulation | nur Abweichungen, Kopf 0 |
| Einkauf, Lager | Anteil unverändert übernommener Bestellvorschläge | ≥ 80 % |
| Meister, Fertigung | Berührungen je Rückmeldung | ≤ 2 |
| Qualität | überfällige Fristen ohne Aufgabe | 0 |
| Versand | Schritte bis zu vollständigen Papieren | 1 Bestätigung |
| Buchhaltung | Eingaben je Rechnung aus Lieferung im Regelfall | 0 |
| Verwaltung | Stammsätze mit „fehlt“ älter als 30 Tage | 0 |

## 7 Fragen an den Nutzer

**Entschieden 22.12.2026:** nach Empfehlung; was über Regeln geht, wird eingeplant. KI ist zurückgestellt, bis Hardware da ist.

1. **Kleinen `vorgang`-Kern (Aufgabenliste, Fristenwächter) vor die Anfragemappe ziehen?** Empfehlung: ja, nur diesen Kern.
   Sonst baut A2 eigene Fristen, die später umgebaut werden.
2. **Was darf vom Start an selbsttätig laufen?** Empfehlung: nur Internes (Aufgaben, Erinnerungen, Listen, Zusammenstellen von
   Papieren, Sperrprüfungen). Nichts nach außen; je Mandant später lockerbar.
3. **E-Mail: Ablage per Ziehen oder gleich Postfach?** Empfehlung: mit A2 nur Ablage, Postfach erst mit `integration`, dann ein
   gemeinsames Anfragepostfach statt persönlicher Postfächer (Datenschutz zu prüfen).
4. **Ist-Zeiten für Richtwerte: mit oder ohne Personenbezug?** Empfehlung: verdichtet je Arbeitsplatz und Arbeitsgang, ohne
   Person; Vorschlag erst ab einer Mindestzahl von Aufträgen. Rechtliche Seite (Leistungsdaten) vorab prüfen.
