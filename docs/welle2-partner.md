# Welle 2: Geschäftspartner (`partner`), Pakete 1 und 2

Stand 22.12.2026, Zweig `welle2/partner`. Grundlage: [Konzept](konzepte/partner.md). Beim Zusammenführen ins Backlog übernehmen und löschen.

## Gebaut

- Modul `partner` mit Vertrag, Schema `partner` (Migration `Anfang`), BP01, BP02, BP03 und OBB8 (Zahlungs- und Lieferbedingungen).
- Ein Satz je Firma mit Rollen, Nummernkreis `partner.stamm` ab 100000 (in SNRO pflegbar), Interessent aus einem Namen, „fehlt noch“, Wechsel zum Kunden.
- Adressen, Ansprechpartner (mit Anonymisieren samt Protokoll), Steuerangaben mit lokaler Prüfung, Sperren mit Wirkung und Ereignis, Dublettenhinweis, Dokumente.
- Kundenvorgaben mit Geltung und Herkunft; „kein Rezyklat“ wirkt sofort über `IKundenRezyklatpruefung` in der Prüfung des Materials (BP02 und MSC3).
- Bausteine `Partnerwahl` (Serversuche, Schnellanlage) und `Dublettenhinweis`; Kern-Vertrag `IPartnerbezug` (nur Löschschutz genutzt, keine Implementierung).
- Drei Automatiken in SM36: Vorbelegen, Dublettenhinweis, Vorschlag Chargenpflicht.

## Entschieden

Die fünf Punkte aus Abschnitt 12 des Konzepts sind am 22.12.2026 nach Empfehlung bestätigt.

## Annahmen (beim Bauen getroffen)

- Zusätzliche Rechte gegenüber dem Konzept: `partner.stamm.loeschen` (Löschen, Anonymisieren) und `partner.bedingung.aendern`, beide nur Administrator. `partner.zuordnung.ausfuehren` kommt erst mit der Überführung.
- Steuerangaben, Buchungsnummern und Sperrgründe gehören zu den Konditionen. Dass gesperrt ist, sieht jeder, der Partner sieht, den Grund nur mit Konditionen.
- Dokumente am Partner sieht nur, wer Konditionen sieht (Rahmenverträge nennen Preise): AV, Werker und „Nur lesen“ also nicht. Packvorschriften für die AV brauchen später eine eigene Regel je Dokumentart.
- Zentrale Telefonnummer und allgemeine E-Mail der Firma hängen am Feldrecht der Ansprechpartner.
- Neue Kunden bekommen Zahlungs- und Lieferbedingung vorbelegt, Lieferanten nicht (Einkaufsbedingungen sind verhandelt).
- Eine Vorgabe gilt für den Kunden, eine Lieferadresse oder einen Artikel, nie für zwei davon. „Rezyklat erlaubt“ verlangt eine Quelle, Entfernen immer einen Grund.
- Nennt der Aufrufer keine Lieferadresse und verlangt nur eine Adresse „kein Rezyklat“, ist das Ergebnis zulässig mit Hinweis, nicht gesperrt.
- Falsche Prüfziffer der USt-IdNr. wird abgelehnt (nicht nur gewarnt). Prüfziffer für DE, AT, BE, DK, FI, IT, LU, PL; sonst nur der Aufbau.
- Ablauf einer befristeten Sperre löst kein Ereignis aus. Eine Liefersperre erlaubt den Auftrag mit Warnung.
- Aktive Partner werden nie gelöscht, auch ohne Belege. Anonymisieren steht in der Oberfläche erst an inaktiven Ansprechpartnern.
- Mindestrestlaufzeit (im Konzept „Kann“) ist nicht im Katalog.

## Testrunde als Vertrieb (`demo.vertrieb`)

| Aufgabe | Felder | Klicks | Tasten (Tab, Enter, Strg+S) |
|---|---|---|---|
| Interessent aus einem Telefonat anlegen (Name, PLZ und Ort, Telefon) | 3 | 1 | 3 |
| Später zum Kunden machen (Straße ergänzen, Status) | 1 | 2 | 1 |
| Rezyklat sperren | 0 | 1 | 0 |
| Wirkung an einer Charge prüfen | 1 | 1 | 1 |

Gleich behoben: Telefon der Firma stand nur unten im Formular (jetzt im Kopf), Spalte Telefon der Liste war leer, wenn nur Personen eine Nummer haben, Ergebnis der Prüfung sagte zweimal „Gesperrt“,
eine ganz getippte Nummer in der Partnerwahl galt nicht als Wahl.

## Funde und offen

- Treffer über Ansprechpartner oder E-Mail nennt die Liste nicht als Grund („demo“ findet „Muster Stahlhandel“ über die Person).
- Vorschlag „chargenpflichtig“ geht nur bei Vorgaben je Artikel; für alle Artikel eines Kunden fehlt bis Paket 3 die Partnernummer am Artikel.
- Die freie Probe `/api/material/rezyklat/pruefung` (Vorgabe als Parameter) gibt es weiter; Belegmodule müssen den Vertrag des Partners nutzen.
- Anonymisieren erreicht keine Sicherungen, abgelegten Dokumente und Protokolle anderer Module. Fristen und Rechtsgrundlage sind vor echten Daten fachkundig zu prüfen.
- Die Beschreibung der Rolle Vertrieb in PFCG (`Systemrollen.Beschreibung`) nennt Partner noch nicht.
- Bildvorlagen der Startseite, SNRO, SM36, Module und Charge ändern sich durch Kachelgruppe, Kreis, Automatiken und Prüffeld: am Wellenende erneuern.
- Gemessen mit 5.000 Partnern (Entwicklungsstand, ein Benutzer, Median): Liste und Suche rund 35 ms, Dublettenhinweis 47 ms, einzelner Partner 26 ms.
- Zwei Arbeitskopien mit Datenbanktests und E2E zugleich erreichen die Verbindungsgrenze von PostgreSQL (`53300`); einmal scheiterte deshalb eine Seite der Kalkulation mit 500, im zweiten Anlauf grün.
