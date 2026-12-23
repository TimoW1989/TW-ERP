# Welle 6: Firmendaten und Pflichtangaben

Arbeitsnotiz zum Zusammenführen; Technik steht in [ENTWICKLUNG](ENTWICKLUNG.md) „Belegdruck“.

## Stand

- `OX02` Firmendaten je Mandant: Rechtsform steuert Pflichtfelder und den Block der Komplementärin, Prüfliste je Belegart mit Sprung ins Feld, Bankverbindungen mit eigenem Recht
  `druck.bankverbindung.aendern` (ab Werk nur Administrator). Eine geänderte Bank steht alt und neu in der Rückfrage, 30 Tage oben auf der Seite und im Änderungsprotokoll.
- Seitenfuß entsteht aus den Feldern, deutsch und englisch. `OVT1` behält Logo, Zeilen neben dem Logo, eigene Absenderzeile und einen freien Zusatz.
- Ohne Pflichtangaben gibt es keinen endgültigen Beleg; Entwurf und Muster gehen. Demobelege sind gekennzeichnet.
- Migration `druck` `20261223083722_Firmendaten`: Firma kommt aus dem Briefkopf in die Felder, der frühere freie Seitenfuß in den Zusatz (eine Spalte je Zeile). `OVT1` meldet ihn, bis jemand ihn geprüft oder
  geändert hat. Der Rückweg stellt Name und Fuß wieder her, nicht die neuen Felder.

## Rechtlicher Rahmen der Prüfliste

Technische Umsetzung, fachkundig zu prüfen: § 35a GmbHG (GmbH, UG), § 80 AktG, § 37a HGB (e. K.), §§ 125, 177a HGB (OHG, KG, GmbH & Co. KG), § 14 Abs. 4 UStG und § 31 Abs. 5 UStDV (Rechnung, Korrektur).

## Annahmen

- Sitz in Deutschland: Postleitzahl, USt-IdNr. und Register werden so geprüft. Andere Rechtsformen laufen unter „Sonstige“, dort sind nur Name und Anschrift Pflicht.
- Bei der AG ist der Vorsitz des Aufsichtsrats Pflicht, bei der GmbH wahlweise mit Hinweis im Feld: Ob es einen Aufsichtsrat gibt, weiß das Programm nicht.
- „Gutschrift“ meint die Korrektur einer eigenen Rechnung, nicht die Abrechnung durch den Empfänger.
- Bank und AGB sind Empfehlungen, keine Pflicht. Die Steuernummer steht nur auf dem Beleg, wenn es keine USt-IdNr. gibt.
- Bedingte Fälle (innergemeinschaftliche Lieferung, Kleinbetrag, Kleinunternehmer) entscheidet das Modul, das die Rechnung baut.
- Eine Entwicklungsumgebung ohne Kennung zählt als unbekannt und druckt Demobelege.
- Für die W-IdNr. ist nur der Aufbau geprüft.

## PDF/A-3 mit eingebetteter Datei (Voraussetzung für ZUGFeRD)

Mit PdfPig 0.1.16 möglich, aber nicht fertig enthalten: Die Bibliothek schreibt PDF/A-3b (Kennung in den XMP-Metadaten, Farbprofil) und nimmt eigene XMP-Metadaten an. Eine Datei einbetten kann sie nicht; in der
Probe hat ein eigener Nachtrag am Ende der Datei `factur-x.xml` mit `/AFRelationship`, `/AF` und `/Names` ergänzt. PdfPig, MuPDF und pypdf lesen Seite und Anhang.
Offen: Prüfung mit einem PDF/A-Prüfprogramm (veraPDF war nicht vorhanden) und die XMP-Erweiterung für ZUGFeRD. Gebaut ist davon nichts.

## Nacharbeit: Zuschnitt auf dem Beleg

- Der Vertrag kennt jetzt `Belegposition.Zuschnitt` und `Mengenzeile.Stueck`, beide wahlweise; vorhandene Aufrufer bleiben gültig. Das Muster zeigt denselben Zuschnitt gehobelt und als Alternative pressblank.
- Das einseitige Muster hat dafür keine Distanzhülse mehr (Preis je 100 Stück steht im langen und im Staffelmuster).
- Einleitung „Wir bieten Ihnen an:“ statt „freibleibend“, das widersprach „gültig bis“. Unveränderte Demotexte werden beim Start ersetzt, geänderte nie.
- Fehlende Kanten sind ein Hinweis, weil sie im Artikelstamm leer sein dürfen. Toleranzen und Preise im Muster sind erfunden.
- Englisch **bitte fachlich prüfen**: „planed on both sides“ (beidseitig gehobelt), „as pressed, not planed“ (pressblank), „as sawn“ (sägerau), „chamfered“ (gefast), „recycled“ (Rezyklat), „virgin“ (Neuware),
  „cut-to-size sheet“ (Zuschnitt aus Platte). Die Sorte „REIN“ bleibt unübersetzt.

## Funde

- Modul `angebot` muss bei Zuschnitten `Zuschnitt` und `Stueck` füllen; ohne `Zuschnitt` kann der Belegdienst eine Zuschnittposition nicht erkennen und lehnt nichts ab.
- Modul `angebot` soll `Druckergebnis.Dateiname` und `Demobeleg` übernehmen und `Fehlend` als Links zeigen.
- Die Prüfziffer der deutschen USt-IdNr. gibt es zweimal (`partner`, `druck`); gehört in den Kern.
- `ListenendpunktTests` ist auf dem Ausgangsstand dieses Zweigs wegen `/api/kalkulation/{id}/freigabevorschau` rot; auf `main` steht der Eintrag schon.
- Textbausteine lassen sich in der Oberfläche weiter nur für Angebote anlegen; der Server nimmt alle Belegarten.
