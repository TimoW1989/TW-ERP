# Konzept Geschäftspartner (`partner`)

Stand 22.12.2026. Entscheidungen bestätigt (Abschnitt 12); Pakete 1 bis 3 gebaut, 4 und 5 offen. Grundlage: Zielmodell in [ARCHITEKTUR](../ARCHITEKTUR.md) (Zeile `partner`), Leitplanken B14, F10–F16, S8, S12,
Backlog 2e.12 und 10, Konzepte [Anfragebearbeitung](anfragebearbeitung.md), [Automatisierung](automatisierung.md) (Zeilen 9, 31),
[Kern-Datenmodell](kern-datenmodell.md), [Dokumente](dokumente.md), [Benutzerverwaltung](benutzerverwaltung.md).

## 1 Ziel und Ist-Stand

Ein Stammsatz je Firma, mit dem alle Belege arbeiten. Heute gibt es keinen Kunden und keinen Lieferanten, nur Freitext:

| Stelle | Feld heute | Folge |
|---|---|---|
| Artikel und Vorartikel (`material`) | `Kunde` (Text, daraus `KundeSchluessel`), `KundenSachnummer` | Dublettenschlüssel Kunde + Zeichnungsnummer hängt an der Schreibweise |
| Betriebsmittel (`ressourcen`) | `Kunde`, `Kundenkennzeichnung` | Kundeneigentum nicht auswertbar |
| Bestand und Charge (`material`) | `eigentuemer` (Text) | wie oben |
| Kalkulationskopf und Anfragemappe (`kalkulation`, Paket 3 und A2) | Kunde (Text) | „alles zu diesem Kunden“ nur über Textsuche |
| Fremdarbeitsgang, Fremdleistungspreis (`kalkulation`) | Lieferant (Text) | kein Bezug zum Einkauf |
| Regeneratprüfung (`material`) | `IRezyklatPruefung` erwartet einen `Abnehmer` mit Vorgabe vom Aufrufer | Regel ist fertig, die Vorgabe hat keinen Speicherort |

**Handgriffe, die entfallen (B14):** Kunde in jedem Beleg neu tippen; Adresse, Ansprechpartner und Bedingungen aus alten Belegen heraussuchen; beim
Kollegen fragen, ob der Kunde Regenerat oder ein Zeugnis verlangt; vor dem Telefonat fünf Listen öffnen; Interessent später noch einmal als Kunde anlegen.

## 2 Geschäftspartner und Rollen

- **Ein Stammsatz je Firma, Rollen als Zusatz:** Kunde, Lieferant, Fremdbearbeiter, Spediteur. Eine Firma, die liefert und kauft, hat einen Satz mit zwei
  Rollen. Name, Adressen, Ansprechpartner, Steuerangaben und Sprache gehören zum Partner; Bedingungen, Sperren und Status gehören zur Rolle.
- **Nummernkreis:** ein Kreis `partner` je Mandant, sechsstellig ab 100000, immer vom System, nach dem Anlegen unveränderlich (F13). Die Rolle steckt nicht in
  der Nummer, weil sie sich ändert. Debitoren- und Kreditorennummer für den Buchungsexport sind eigene Felder an der Rolle (frei, eindeutig je Mandant).
- **Kopf:** Name (zwei Zeilen), Kurzname für Listen, Land, Sprache der Belege (Vorgabe aus dem Land, änderbar), Währung, Betreuer (Benutzer), Bemerkung.
- **Adressen:** Arten Haupt-, Rechnungs-, Liefer- und Abholadresse; mehrere Lieferadressen mit eigener Bezeichnung, je Art eine Vorgabe. Fehlt die
  Rechnungsadresse, gilt die Hauptadresse. An der Lieferadresse: Anlieferzeiten, Hinweis für den Fahrer, abweichender Empfängername. Rechnungsversand:
  E-Mail-Adresse für Rechnungen und Kennung für die elektronische Rechnung (z. B. Leitweg-ID). Adressen werden nicht gelöscht, sondern auf „nicht mehr
  verwenden“ gesetzt; Belege speichern später die Adresse als Abbild, damit alte Belege ihren Stand behalten.
- **Ansprechpartner:** Name, Aufgabe aus einem Katalog (Einkauf, Technik, Qualität, Buchhaltung, Disposition, Geschäftsführung; mehrere möglich), Telefon,
  Mobil, E-Mail, Sprache, Zuordnung zu einer Adresse, Kennzeichen „Vorgabe für Angebot / Auftragsbestätigung / Rechnung / Reklamation“. So wählt ein Beleg
  den richtigen Empfänger selbst. Ausgeschiedene werden „inaktiv“ und bleiben an alten Belegen lesbar.
- **Zahlungsbedingungen:** Katalog je Mandant (Schlüssel, Tage netto, Skonto in % und Tagen, Text je Sprache); am Kunden für den Verkauf, am Lieferanten für
  den Einkauf. **Lieferbedingungen:** Katalog (Klausel + Ort, Text je Sprache), dazu Versandart und Regelspediteur (Partner mit Rolle Spediteur).
- **Steuerangaben:** USt-IdNr., Steuernummer, Steuerfall (Inland, EU mit USt-IdNr., Drittland) als Vorschlag aus Land und USt-IdNr., änderbar mit Protokoll.
- **Je Rolle zusätzlich:** Kunde: **Mindestauftragswert (netto)**. Gespeichert wird nur ein abweichender Wert; ohne ihn gilt der
  Standard des Mandanten (ab Werk 250 €, gepflegt in `OBB8`), 0 heißt keiner. `IKundenAuskunft` liefert den wirksamen Wert samt Herkunft. Wie eine Mindermenge
  berechnet wird und das Preisblatt gehören nach `preise`. Lieferant: unsere Kundennummer dort,
  Mindestbestellwert, Regel-Lieferzeit, Nachweise mit Ablaufdatum (z. B. Zertifikat des Qualitätsmanagements; Datei im `dms`, Aufgabe vor Ablauf).
  Fremdbearbeiter: angebotene Verfahren (z. B. Verzinken, Härten, Beschichten), Regel-Durchlaufzeit; Preise bleiben in `kalkulation` (KA12) und später
  `einkauf`. Spediteur: Versandarten, Abholzeiten; Touren gehören später zu `versand`.
- **Führung (F15):** `partner` führt Firma, Rollen, Adressen, Ansprechpartner, Bedingungen, Vorgaben und Sperren. Kunden-Sachnummer und Zeichnung führt
  `material`, Preise `preise`, Einkaufskonditionen je Artikel `einkauf`.

## 3 Kundenvorgaben, die anderswo wirken

Eine Vorgabe ist eine Zeile mit Art, Wert, Geltung, Gültig-ab, Grund/Quelle (z. B. Verweis auf ein Dokument) und Benutzer. **Geltung:** Kunde → Lieferadresse
→ Kunde + Artikel; die engere Zeile gewinnt. Die Auskunft liefert die wirksame Vorgabe **mit Herkunft** („vom Kunden“, „für diese Lieferadresse“).

| Vorgabe | Wert | Wirkt in | Zeitpunkt | Stufe (F16) |
|---|---|---|---|---|
| Regenerat gesperrt | ja/nein (Grenze 0 %, F11) | `material` über `IRezyklatPruefung`; Aufrufer `angebot`, `auftrag`, `lager`, `fertigung`, `versand` | Position erfassen (Hinweis), Reservierung, Zuschnitt, Kommissionierung, Lieferschein (Sperre; Ausnahme nur mit `material.rezyklat.freigeben` und Grund) | Sperre, nicht abschaltbar |
| Zeugnispflicht | Art (z. B. 3.1), je Lieferung oder je Charge | `material` (Vorschlag „chargenpflichtig“ am Artikel dieses Kunden, F12), `einkauf` (Zeugnis mitbestellen), `versand` (Zeugnis liegt bei, sonst Warnung) | Artikelanlage, Bestellung, Lieferschein | vorschlagen, am Lieferschein Warnung |
| Verpackung und Kennzeichnung | Katalogwert + Text (Ladungsträger, Höchstgewicht, Etiketteninhalt) | `kalkulation` (Hinweis, Kostenbaustein vorschlagen), `versand` (Packanweisung, Etikett) | Kalkulation, Kommissionierung | vorbelegen |
| Über-/Unterlieferung, Teillieferung | % je Richtung, ja/nein | `auftrag`, `fertigung` (Losgröße), `versand` | Auftragsposition, Rückmeldung, Lieferung bilden | vorbelegen, Warnung |
| Erstmuster vor Serie | ja/nein, Umfang | `qualitaet`, `fertigung` | erster Auftrag je Artikel und Index | Vorgang anlegen |
| Mindestrestlaufzeit | Tage | `lager`, `versand` – nur für Artikel mit Verfalldatum | Kommissionierung | Sperre mit Freigabe; **Kann**, erst wenn es solche Artikel gibt |
| Begleitpapiere | Liste (Prüfprotokoll, Messbericht, Konformitätserklärung) | `versand`, `dms` | Lieferschein | Liste „fehlt“ |

Regeln: Die Arten sind ein fester Katalog im Code (jede hat einen Prüfpunkt), keine frei erfundenen Vorgaben ohne Wirkung; Freitext nur als Zusatz. Eine
Änderung löst `VorgabeGeaendert` aus und nennt die offenen Belege (ab `auftrag`), über die je Zeile entschieden wird. Solange ein Zielmodul fehlt, zeigt das
Kundenblatt die Vorgabe als Hinweis – das wird ehrlich als „wirkt noch nicht automatisch“ gekennzeichnet.

## 4 Lebenslauf

- **Interessent → Kunde ohne Doppelerfassung:** Die Rolle Kunde hat den Status *Interessent* oder *aktiv*. Ein Interessent braucht nur den Namen (inline
  aus der Anfrage anlegbar) und bekommt sofort seine endgültige Nummer. Für den Wechsel auf *aktiv* prüft das System eine Liste „fehlt noch“
  (Rechnungsadresse, Zahlungs- und Lieferbedingung, Steuerangaben); der Wechsel wird beim ersten Auftrag vorgeschlagen. Nichts wird neu erfasst, alle
  Anfragen und Kalkulationen hängen schon an der Nummer. Für Lieferanten gilt dasselbe (*angefragt* / *aktiv*).
- **Sperren:** je Rolle, immer mit Grund aus Katalog + Text, Datum, Benutzer, optional befristet; eigenes Recht; Ereignis `KundeGesperrt`.

| Sperre | Wirkung (im jeweiligen Modul, über die Auskunft) |
|---|---|
| Auftragssperre (Kunde) | Angebot bleibt möglich mit Warnung; Auftrag anlegen und freigeben gesperrt |
| Liefersperre (Kunde) | Fertigung läuft weiter; Lieferschein gesperrt, Vorgang an den Vertrieb |
| Bestellsperre (Lieferant, Fremdbearbeiter) | keine neue Bestellung; offene Bestellungen bleiben, Wareneingang möglich |
| Stammsatz gesperrt | nicht mehr wählbar, in der Suche nur mit Filter; bestehende Belege lesbar; optional `ersetzt_durch` |

  Aufheben braucht dasselbe Recht und einen Grund. Gelöscht wird nur ein nie verwendeter Satz (sonst 409, F13).
- **Dublettenerkennung:** beim Anlegen und Ändern während der Eingabe (Stufe „vorschlagen“). Sicherer Treffer: gleiche USt-IdNr. Wahrscheinlicher Treffer:
  normalisierter Name (Großschrift, ohne Rechtsformzusatz, Satzzeichen, Leerzeichen; ä = ae) + PLZ, gleiche E-Mail-Domäne, gleiche Telefonnummer
  (normalisiert). Treffer zeigen „gibt es schon: 10023, Rolle Lieferant – Rolle Kunde ergänzen?“. Trotzdem anlegen geht bewusst mit einem Klick, außer bei
  gleicher USt-IdNr. (dort mit Grund). **Zusammenführen:** der Verlierer wird gesperrt mit `ersetzt_durch`; Belege werden nicht umgeschrieben, die
  Auskunft löst den Verweis auf.
- **Reihenfolge der Treffer:** genaue Nummer, Nummernanfang, Name, Ort, sonstige Felder, Telefon. Ein Treffer nur über das Telefon ist ein Vorschlag und wird nie mit Enter oder Tab übernommen. Gesperrte stehen mit Grund (Feldrecht) in der Auswahl, sind aber nicht wählbar.
- **Suche:** ein Feld über Nummer, Name, Kurzname, Ort, PLZ, USt-IdNr., Ansprechpartner (nur mit Recht), Telefon, E-Mail-Domäne, Debitoren-/Kreditorennummer;
  tolerant gegen Groß-/Kleinschrift, Umlaute und Rechtsform; Filter Rolle, Status, Betreuer; Gesperrte nur auf Wunsch. Dieselbe Suche steckt im Baustein
  **Partnerwahl** für alle Belege (Tippen, Treffer, Eingabe; „neu als Interessent“ ohne Seitenwechsel).

## 5 Überführung der Freitext-Kunden

Grundsatz: **nichts wird still geändert.** Die Zuordnungsliste (`BP09`) sammelt alle unterschiedlichen Freitexte aus den Stellen in Abschnitt 1, je Zeile mit
Rolle, Fundstellen und Anzahl („Demokunde 10001 – 14 Artikel, 3 Betriebsmittel, 22 Kalkulationen“).

1. Je Zeile ein Vorschlag (ähnlichster Partner nach der Dublettenregel) und eine Entscheidung: **zuordnen**, **neu anlegen** (als Interessent bzw.
   angefragter Lieferant) oder **offen lassen**. Mehrere Schreibweisen lassen sich auf einen Partner legen.
2. Vor dem Ausführen eine Vorschau: betroffene Objekte und **Konflikte**. Wichtigster Konflikt: zwei Schreibweisen desselben Kunden haben dieselbe
   normalisierte Zeichnungsnummer – nach der Zuordnung wären das zwei Artikel mit gleichem Dublettenschlüssel. Solche Zeilen werden nicht ausgeführt, sondern
   zum Klären gezeigt (einen Artikel sperren mit „ersetzt durch“, wie in der Anfragebearbeitung).
3. Ausführen schreibt die Partnernummer als fachlichen Schlüssel in ein eigenes Feld; der alte Text bleibt erhalten und steht im Änderungsprotokoll. Jeder
   Lauf ist protokolliert und rücknehmbar.
4. Nicht zugeordnete Texte bleiben gültig und sind am Objekt als „nicht zugeordnet“ markiert; die Liste zeigt den Rest, bis er null ist. Neue Eingaben
   laufen ab dann nur noch über die Partnerwahl.

Technik: Die besitzenden Module melden ihre Fundstellen und ordnen selbst zu, über einen neutralen Vertrag `IPartnerbezug` im Kern (Freitexte mit Anzahl,
Zuordnen, Zurücknehmen, „wird verwendet“ für den Löschschutz). So entsteht keine neue Abhängigkeit zwischen Stammdatenmodulen (Ergänzung zum Zielmodell).

## 6 Kundenblatt (`BP05`)

Eine Seite für den Vertrieb vor dem Telefonat, nur Anzeige und Sprünge. Oben: Name, Nummer, Status, Sperren und wirksame Vorgaben als Marken, Betreuer,
Hauptansprechpartner mit Telefon und E-Mail. Darunter Abschnitte; jeder kommt vom besitzenden Modul über den Erweiterungspunkt `IPartnerblattAbschnitt`
(Titel, Anzahl, höchstens zehn Zeilen, Sprung in die volle Liste) und erscheint nur mit dem Recht dieses Moduls.

| Abschnitt | Quelle | ab |
|---|---|---|
| Stamm, Adressen, Ansprechpartner, Vorgaben | `partner` | Paket 1/2 |
| Dokumente (Rahmenvertrag, Lieferbedingungen des Kunden, Nachweise) | `dms`, Objekt `partner` / `Partner` / `<Nummer>` | Paket 4 |
| Aufgaben und Rückfragen | `vorgang` am Partner und an seinen Objekten | Paket 4 |
| Teile (Artikel, Vorartikel, Index, zuletzt kalkuliert) und Eigentum des Kunden bei uns (Betriebsmittel, beigestelltes Material) | `material`, `ressourcen` | Paket 4 |
| Offene Anfragen (Frist, Fortschritt), letzte Kalkulationen (Preis nur mit Recht) | `kalkulation` | Paket 4 (nach A2) |
| Preise und Preisblätter, Angebote mit Nachfassen, Aufträge und Termine, Lieferungen, Reklamationen, offene Posten | `preise`, `angebot`, `auftrag`, `versand`, `qualitaet`, `faktura` | jeweils mit dem Modul |

Für Lieferanten dieselbe Seite mit anderen Abschnitten (Bestellungen, Fremdaufträge, Nachweise, Termintreue), sobald `einkauf` steht.

## 7 Rechte, Feldrechte, Datenschutz

| Berechtigung | Inhalt | A | K | AV | V | W | L |
|---|---|---|---|---|---|---|---|
| `partner.stamm.sehen` | Name, Nummer, Rollen, Adressen, Sprache, Sperren, Vorgaben | x | x | x | x | x | x |
| `partner.stamm.anlegen` / `.aendern` | Stammsatz, Adressen, Ansprechpartner | x | – | – | x | – | – |
| `partner.ansprechpartner.sehen` (Feldbündel) | Personen mit Kontaktdaten | x | x | x | x | – | – |
| `partner.konditionen.sehen` (Feldbündel) | Zahlungs- und Lieferbedingung, Skonto, Mindestauftragswert, Debitoren-/Kreditorennummer, Bank | x | x | – | x | – | – |
| `partner.vorgabe.aendern` | Kundenvorgaben | x | – | – | x | – | – |
| `partner.sperre.setzen` | Sperren setzen und aufheben | x | – | – | – | – | – |
| `partner.zuordnung.ausfuehren` | Zuordnungsliste, Zusammenführen | x | – | – | – | – | – |
| `partner.import.ausfuehren` | Partner aus einer Datei einlesen (`BP08`) | x | – | – | – | – | – |

Den Mindestauftragswert am Kunden ändert, wer den Stamm ändern und Konditionen sehen darf (ab Werk Vertrieb und Administrator); den Standard ändert
`partner.bedingung.aendern` (ab Werk Administrator). Der Import (`BP08`) nimmt ihn als Spalte an; leer heißt Standard.

Feldbündel laufen über den vorhandenen Feldfilter (Felder fehlen im JSON, generischer Test). Verkaufs- und Einkaufskonditionen werden getrennt, sobald
`einkauf` eine eigene Rolle bringt. Änderungen stehen im Änderungsprotokoll; Kontaktdaten dort nur mit dem Feldrecht (sonst gezählt).

**Datenschutz – zu prüfen, keine Rechtsauskunft (S8):** Ansprechpartner sind personenbezogen. Vorgesehen: nur geschäftliche Kontaktdaten und die Aufgabe,
kein Geburtsdatum, keine privaten Angaben, Bemerkung zur Person mit Hinweistext; Zweck „Geschäftsanbahnung und Abwicklung“ am Mandanten hinterlegt;
„inaktiv“ sperrt die Verwendung in neuen Belegen; **Löschen** = Anonymisieren (Name und Kontakt weg, Verweis bleibt), sobald keine Aufbewahrungsfrist
entgegensteht; **Auskunft** = Auszug aller gespeicherten Angaben und Fundstellen zu einer Person; Vorschlag zur Löschung nach einstellbarer Zeit ohne
Kontakt. Fristen, Rechtsgrundlage und der Umgang mit Namen in alten Belegen und Dokumenten sind fachkundig zu prüfen, bevor echte Daten erfasst werden.
Kontaktdaten gehen an keine KI und keinen fremden Dienst (S12).

## 8 Verträge

`partner` bietet (Vertragsprojekt `Partner.Contracts`): A `IKundenAuskunft` (Kunde, Status, Sperren, Adressen, Bedingungen, Sprache, Steuerfall;
`Vorgaben(kunde, lieferadresse?, artikel?)` mit Herkunft; `Suche`), A `IKundenRezyklatpruefung` (baut den `Abnehmer` und fragt `IRezyklatPruefung`; der Vertrag selbst darf `material` nicht kennen), A `ILieferantenAuskunft`
(Lieferant, Rollen, Verfahren, Bedingungen, Bestellsperre), E `IPartnerblattAbschnitt`; Ereignisse `KundeGesperrt`, `KundeEntsperrt`, `VorgabeGeaendert`,
`PartnerZusammengefuehrt`. Alle Bezüge laufen über die Partnernummer (T5); die Auskunft löst `ersetzt_durch` auf.

| Modul | bekommt von `partner` | liefert an `partner` |
|---|---|---|
| `material` | nichts direkt (Richtung: `partner` nutzt `material`). Die Oberfläche wählt den Kunden über die Partnerwahl; `partner` baut den `Abnehmer` für die Regeneratprüfung | Fundstellen über `IPartnerbezug`; Artikel je Kunde für das Kundenblatt |
| `kalkulation` | Kunde im Kopf und in der Anfragemappe als Nummer; Vorgaben als Hinweis (Regenerat, Zeugnis, Verpackung); Fremdbearbeiter am Fremdarbeitsgang und in KA12; Vorschlag des Schemas je Kunde | Abschnitte „Anfragen“, „Kalkulationen“; `IPartnerbezug` |
| `preise` | Kunde als Schlüssel für Kundenpreise und Preisblätter, Währung, Sprache | Abschnitt „Preise“; Sperre macht Preise nicht ungültig |
| `angebot` | Adresse, Ansprechpartner „Vorgabe für Angebot“, Bedingungen, Sprache, Steuerfall vorbelegt; Auftragssperre als Warnung; Regenerat-Hinweis je Position | Abschnitt „Angebote“; Wechsel Interessent → aktiv vorschlagen |
| `einkauf` | Lieferant und Fremdbearbeiter, Bedingungen, Bestellsperre, Regel-Lieferzeit, Zeugnispflicht des Kunden für die Bestellung | Abschnitt „Bestellungen“, Termintreue |

## 9 Automatiken, ehrlich nach Nutzen

V = vorbelegen, P = vorschlagen und bestätigen, S = selbsttätig. Jede ist je Mandant abschaltbar (`SM36`).

| Automatik | Stufe | Nutzen | Aufwand | Bemerkung |
|---|---|---|---|---|
| Kundendaten in jeden Beleg vorbelegen (Adresse, Ansprechpartner nach Aufgabe, Bedingungen, Sprache, Vorgaben) | V | **hoch** – der eigentliche Grund für das Modul | klein | wirkt erst mit `angebot`; vorher nur in Kopf und Mappe |
| Dublettenhinweis beim Tippen | P | hoch | klein | Paket 1 |
| Interessent inline anlegen, „fehlt noch“-Liste | V/P | hoch | klein | Paket 1 |
| Steuerfall und Belegsprache aus Land und USt-IdNr.; Form und Prüfziffer der USt-IdNr. lokal | V | mittel – fängt Tippfehler | klein | Paket 1, ohne Außenzugriff |
| USt-IdNr. online bestätigen lassen | P, **nur auf Knopfdruck** | mittel – Pflicht eher bei EU-Lieferungen | mittel | Außenzugriff: Vorgabe aus, je Mandant einschaltbar; übertragen werden nur die eigene und die geprüfte Nummer; Ergebnis mit Datum als Nachweis. Über `integration`, fällt der Dienst aus, bleibt alles benutzbar |
| Kunde aus der Absender-Domäne einer abgelegten E-Mail vorschlagen | P | mittel | klein | braucht E-Mails im `dms` (A2) |
| Adresse und Ansprechpartner aus der E-Mail-Signatur | P | **gering bis mittel** – Signaturen sind uneinheitlich, Fehlerquote hoch; spart Tippen nur bei Neukunden | mittel | spät, regelbasiert, immer Feld für Feld bestätigen; ohne KI |
| Ort aus PLZ; Kreditauskunft, Registerabgleich | – | gering | Datenbestand pflegen bzw. Außenzugriff | nicht geplant |

## 10 Pakete

| Paket | Inhalt | Voraussetzung | Tests |
|---|---|---|---|
| **1 Kern** (klein) | Partner mit Rollen und Status, Nummernkreis, Adressen, Ansprechpartner, Kataloge Zahlungs-/Lieferbedingung, Steuerangaben mit lokaler Prüfung, Sperren (speichern, Auskunft, Ereignis), Dublettenhinweis, Suche, Partnerwahl, `BP01`/`BP02`/`BP03`, Rechte und Feldbündel, `IKundenAuskunft`/`ILieferantenAuskunft` in Grundform, erfundene Demodaten | keine; berührt kein anderes Modul | Datenbanktests (Nummer unveränderlich, 409 bei Verwendung, Mandantentrennung), Eigenschaftstests der Normalisierung (idempotent, Schreibweisen fallen zusammen) und der USt-Prüfziffer, generischer Feldfiltertest, E2E Anlegen/Dublette/Sperre je Rolle, Kontrast, Visual |
| **2 Vorgaben** | Vorgaben mit Geltung und Herkunft, `Abnehmer` für die Regeneratprüfung, `VorgabeGeaendert`, Vorschlag „chargenpflichtig“ | Paket 1 | Eigenschaftstest „engere Geltung gewinnt“; Regenerat: gesperrter Kunde + Charge mit Anteil > 0 → unzulässig, auch über Lieferadresse und Artikel |
| **3 Überführung** | `IPartnerbezug`, Zuordnungsliste `BP09` mit Vorschau, Konflikten, Rücknahme; Felder in `material`, `ressourcen`, `kalkulation` auf Nummer + Alttext; Import aus CSV | Paket 1; Kalkulation Paket 3 und A2 zusammengeführt | Lauf und Rücknahme ergeben den Ausgangsstand; Konfliktzeile wird nicht ausgeführt; nicht Zugeordnetes bleibt unverändert; Migrationstest mit Demostamm |
| **4 Kundenblatt** | `BP05`, `IPartnerblattAbschnitt`, Abschnitte aus `partner`, `dms`, `vorgang`, `material`, `ressourcen`, `kalkulation` | Paket 3 | Abschnitt fehlt ohne Recht des Moduls; Preise nur mit Feldrecht; Ladezeit mit 5.000 Partnern und 50.000 Artikeln |
| **5 Komfort** | Zusammenführen, Auskunft und Anonymisieren für Ansprechpartner, Online-Prüfung USt-IdNr., E-Mail-Domäne, Signatur, Nachweise der Lieferanten | Paket 4, `integration` | je Automatik: abgeschaltet = keine Wirkung, kein Außenzugriff ohne Schalter |

Nach Paket 1 und 4 eine Testrunde als Vertrieb mit gemessenem Eingabeaufwand (B14): Neukunde aus einer Anfrage anlegen, Bestandskunden finden, „was läuft
bei Kunde X“ beantworten. **Parallel zu Kalkulation Paket 3:** Paket 1 und 2 fassen `kalkulation` nicht an. Paket 3 der Kalkulation führt den Kunden im
Kopf weiter als Text, am besten mit demselben normalisierten Schlüssel wie am Artikel; das Feld für die Partnernummer bringt erst die Überführung.

## 11 Risiken

| Risiko | Gegenmaßnahme |
|---|---|
| Der Stamm wächst zum Formular mit 60 Feldern, der Vertrieb pflegt ihn nicht | Pflicht ist nur der Name; alles Weitere über „fehlt noch“ erst, wenn ein Beleg es braucht; Rollenfelder nur bei vorhandener Rolle sichtbar |
| Überführung erzeugt Artikel-Dubletten oder ordnet falsch zu | Vorschau mit Konflikten, je Zeile eine menschliche Entscheidung, Alttext bleibt, Rücknahme |
| Vorgaben ohne Wirkung wiegen in falscher Sicherheit | fester Katalog mit Prüfpunkt; Kennzeichnung „wirkt noch nicht automatisch“, bis das Zielmodul prüft |
| Regenerat-Sperre wird über einen Weg umgangen (andere Lieferadresse, Kundenartikel) | Geltung in einer Funktion, Eigenschaftstest über alle Kombinationen; Prüfung an allen vier Punkten aus F11 |
| Personenbezogene Daten ohne geklärte Fristen | Abschnitt 7 vor dem Echtbetrieb prüfen; Demodaten erfunden (S6) |
| Zu scharfe Dublettenprüfung blockiert (Konzern mit mehreren Werken) | Hinweis statt Verbot; nur gleiche USt-IdNr. verlangt einen Grund |

## 12 Entscheidungen

**Entschieden 22.12.2026: nach Empfehlung** (alle fünf Punkte, vom Nutzer bestätigt).

1. **Ein Nummernkreis für alle Partner oder getrennte Kreise für Kunden und Lieferanten?** Empfehlung: einer (sechsstellig ab 100000), weil ein Stammsatz
   mehrere Rollen haben kann; Debitoren- und Kreditorennummer als eigene Felder für die Buchhaltung.
2. **Wie scharf wirkt die Auftragssperre?** Empfehlung: Angebot mit Warnung erlaubt, Auftrag gesperrt, laufende Fertigung unberührt; die Liefersperre ist
   eine eigene, bewusste Stufe. So bleibt der Vertrieb im Gespräch, ohne dass Ware hinausgeht.
3. **Wer sieht Konditionen und Ansprechpartner?** Empfehlung wie Tabelle in Abschnitt 7: Vertrieb und Kalkulator sehen beides, AV sieht Ansprechpartner
   ohne Konditionen, Werker und „Nur lesen“ nur Firma und Vorgaben. Sperren setzt zunächst nur der Administrator, bis es eine Rolle Buchhaltung gibt.
4. **Darf die USt-IdNr. online geprüft werden (Außenzugriff)?** Empfehlung: ja, aber erst in Paket 5, Vorgabe ausgeschaltet, nur auf Knopfdruck; bis dahin
   genügt die lokale Prüfung.
5. **Gibt es einen vorhandenen Kunden- und Lieferantenbestand zum Einlesen?** Empfehlung: CSV-Import in Paket 3 zusammen mit der Zuordnungsliste (erst
   einlesen, dann zuordnen); bis dahin von Hand oder inline aus der Anfrage. Liegt früh eine große Liste vor, den Import in Paket 1 vorziehen.
