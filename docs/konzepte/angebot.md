# Konzept Angebot (`angebot`)

Stand 24.12.2026. Fragen in Abschnitt 14 entschieden, Pakete D, V und 1 bis 3 gebaut (v2026.12.25), offen ist Paket 4. Grundlage: Zielmodell in [ARCHITEKTUR](../ARCHITEKTUR.md) (Zeile `angebot`, Schicht 4), Leitplanken B7, B14,
F1, F2, F5, F6, F11, F14, F16, T2, T4, T12, Q5, Backlog 2e.12 und „Aus der Nutzung“ (Ausgabe der Staffelpreise, Preiseinheit je Staffelzeile), Konzepte
[Anfragebearbeitung](anfragebearbeitung.md), [Kalkulation Ausbau](kalkulation-ausbau.md), [Partner](partner.md), [Preise](preise.md), [Dokumente](dokumente.md),
[Automatisierung](automatisierung.md) (Zeilen 3, 4, 5), [Vorgangskommunikation](vorgangskommunikation.md).

## 1 Ziel und Ist-Stand

Aus einer Anfrage mit freigegebenen Kalkulationen wird ein Angebot, ohne dass jemand etwas abtippt; Zuschnitte und Lagerartikel bietet der Vertrieb selbst an, ohne
Kalkulator. Das Angebot ist ein Beleg mit Versionen, einem PDF im `dms` und einem Ende: angenommen, abgesagt oder abgelaufen.

| Heute im Code | Folge für dieses Modul |
|---|---|
| Anfragemappe in `kalkulation` (KA21–KA23): Kunde mit Partnernummer, Kundenreferenz, Frist, Positionen mit Artikel, Index, Mengen, Lieferzeit, Kalkulation; Status Offen, Angeboten, Verloren, Abgelehnt mit festen Abschlussgründen | Die Mappe **ist** die Anfrage. Es entsteht keine zweite Anfrage in `angebot` (F15) |
| Staffelübersicht der Mappe mit CSV-Ausgabe | bleibt Arbeitsansicht; das Angebot ersetzt die CSV als Weg zum Kunden |
| Aufgabe „Anfrage anbieten“ an den Vertrieb (`kalkulation.anfrage.fertig`) | wird der Einstieg: Die Aufgabe öffnet das Angebot zur Anfrage |
| `IKalkulationAuskunft`: freigegebene Version mit Staffelpreisen, Einmalkosten; Kunde nur als Text, keine Lieferzeit, kein Zugriff auf die Mappe | Vertrag wird ergänzt (Abschnitt 3) |
| `IKundenAuskunft.PruefeAsync(Vorhaben.Angebot)`: Auftragssperre → Warnung, Stammsatzsperre → gesperrt | wird genutzt, nichts Neues |
| Kein PDF, kein Druckdienst, keine Textbausteine, keine Dokumentart „Angebot“ | eigener Belegdienst als Paket D (Abschnitt 8) |

**Handgriffe, die entfallen (B14):** Preise aus der Kalkulation in ein Schreibprogramm übertragen; Adresse, Ansprechpartner und Bedingungen heraussuchen; Zuschnitte
von Hand rechnen; Staffeltabelle bauen; PDF von Hand ablegen; Wiedervorlage im Kalender; nach der Absage den Grund in einer Liste nachtragen; beim Auftrag das
Angebot noch einmal abtippen.

## 2 Abgrenzung

- **Kalkuliert wird nicht hier.** Zeichnungsteile kommen mit Preis aus der freigegebenen Kalkulationsversion; das Angebot kennt keine Kosten. Preise für Platten,
  Zuschnitte und Lagerartikel kommen aus `preise`.
- **Anfrage:** bleibt die Mappe in `kalkulation`. Ein Angebot kann auch ohne Anfrage entstehen (Zuschnitt am Telefon). Abweichung vom Zielmodell, siehe Abschnitt 13.
- **Auftrag:** `auftrag` kommt später und liest das Angebot über `IAngebotAuskunft`. Bis dahin endet das Angebot mit „angenommen“ samt Bestellangaben.
- **E-Mail:** Es gibt keine Anbindung. Das System erzeugt und verwaltet den Beleg; den Versand bestätigt ein Mensch (Abschnitt 9). Später übernimmt `integration`.
- **Recht und Steuer:** Bindung und Gültigkeit eines Angebots, Pflichtangaben, Texte zu Geschäftsbedingungen, Eigentumsvorbehalt und Freibleibend-Klausel, Ausweis
  der Umsatzsteuer je Steuerfall und Aufbewahrungsfristen sind **fachkundig zu prüfen**. Das Konzept sieht dafür Felder und Texte vor und behauptet nichts dazu.
- **Nicht hier:** Chancen und Besuchsberichte (`crm`), Rahmenverträge und Abrufe (`auftrag`), Lieferterminzusage aus der Kapazität (`plantafel`; bis dahin die
  Lieferzeit aus Kalkulation oder Eingabe).

## 3 Datenmodell und Modulgrenzen

Schema `angebot`, mandanteneigen, protokolliert. Nummernkreis `angebot.angebot`; die Nummer bleibt über alle Versionen gleich („2000123/2“).

| Objekt | Inhalt |
|---|---|
| **Angebot** (eine Zeile je Version) | Nummer, Version, Status, Kunde (Partnernummer), Anfrage (Nummer der Mappe, optional), Kundenreferenz, Betreuer, Angebotsdatum, gültig bis, Sprache, Währung; **Abbild** von Anschrift, Ansprechpartner, Zahlungs- und Lieferbedingung mit Text, Steuerfall; Kopf- und Fußtext; Summen als Schnappschuss; Verweis auf das PDF; Freigabe (Gründe, von, am); Versand (Weg, Empfänger, von, am); Nachfassen am; Abschluss (Ergebnis, Grund, Text, Bestellnummer, Bestelldatum) |
| **Position** | Nummer in Zehnerschritten, Art, Artikel **und Index** (F5), Kunden-Sachnummer, Zeichnungsnummer, Bezeichnung, Positionstext, Lieferzeit, „Alternative zu Position“, „optional“, Abschluss je Position (angenommen mit Menge / abgesagt mit Grund) |
| **Mengenzeile** (1 bis 10 je Position) | Menge mit Einheit, Preis als `Preis` des Kerns mit **einer Preiseinheit für alle Mengen der Position**, Stückpreis, Positionswert; Ausgangspreis und Nachlass in %; **Herkunft** (Kalkulation Nummer/Version, Preisliste mit Version und Zeile, Vereinbarung, von Hand mit Grund) |
| **Zuschnittangaben** (an der Position) | Plattenartikel, Länge, Breite, Endstärke, Ausgangsdicke, Toleranz und Kante aus Katalog, Gewicht je Stück, Rechenweg als Stand von damals |
| **Einstellung** | Gültigkeit in Tagen, Nachfassfristen, Freigaberegeln, Absagegründe, Vorgabetexte je Sprache |

**Positionsarten:** Kalkulationsteil; Artikel aus der Preisliste; Zuschnitt nach Maß; Einmalkosten (Werkzeug, Vorrichtung – aus der Kalkulation, wenn dort separat
ausgewiesen); freie Position (eigenes Recht, Preis von Hand mit Grund); Zuschlagszeile (vom System aus `preise`); Textzeile.

**Status:** Entwurf → (Freigabe angefordert →) Freigegeben → Versendet → Angenommen | Teilweise angenommen | Abgesagt | Abgelaufen. Daneben Abgelöst (neue Version
versendet) und Verworfen. Ab „Freigegeben“ ist die Version unveränderlich (409); jede Änderung ist eine neue Version als Kopie, die alte bleibt lesbar mit ihrem PDF.

| Richtung | Vertrag | Inhalt |
|---|---|---|
| `angebot` bietet | A `IAngebotAuskunft` | Angebot mit Version, Positionen, Mengenzeilen, Preisherkunft, Abschluss; offene Angebote zu Kunde oder Artikel + Index |
| `angebot` bietet | Ereignisse `angebot.angebot.versendet`, `.angenommen`, `.abgesagt` | mit Anfrage, Kunde, Positionen (Artikel, Index, Kalkulation), ohne Preise |
| nutzt `kalkulation` | `IKalkulationAuskunft`, **neu** `IAnfragemappe` | Mappe lesen: Kopf, Positionen mit Artikel, Index, Mengen, Lieferzeit, Kalkulation und freigegebener Version, Positionsstatus. Ergänzung an `KalkulationInfo`: Partnernummer, Lieferzeit, Preisstand, Materialgewicht je Stück |
| nutzt `partner` | `IKundenAuskunft`, `IKundenRezyklatpruefung` | Vorbelegung, Sperrprüfung, Vorgaben. **Ergänzung:** Ansprechpartner „Vorgabe für Angebot“ und Belegtexte der Bedingungen fehlen heute im Vertrag |
| nutzt `preise` | `IPreisAuskunft`, `IPreisvereinbarung` | Preis mit Herkunft, Belegregeln, Vereinbarung nach Annahme |
| nutzt `material` | `IArtikelAuskunft`, `IHalbzeugrechner` | Artikel, Index, Status, Gewicht |
| nutzt Plattform | `dms` (`IDokumentablage`), `vorgang` (`IAufgaben`), `druck` (`IBelegdruck`, neu) | PDF ablegen, Aufgaben, Beleg erzeugen |
| implementiert | `IDokumentobjekt`, `IAufgabenquelle`, `IPartnerbezug`, `IArtikelverwendung`, `IIndexverwendung`, `IObjektbezugAufloeser`, `IPartnerblattAbschnitt` | Dokumente am Angebot, Nachfassen, Löschschutz, Indexänderung (F6), Kundenblatt „Angebote“ |

Alle fremden Verträge werden optional aufgelöst (T4): ohne `preise` gibt es Kalkulationsteile und freie Positionen, ohne `kalkulation` Zuschnitte und Artikel, ohne
`druck` kein PDF, aber einen vollständigen Beleg am Bildschirm.

**Die Mappe folgt dem Angebot:** `kalkulation` abonniert die drei Ereignisse und setzt den Status der Mappe (Angeboten, Verloren mit Grund) selbst. Von Hand bleibt er
nur setzbar, wenn `angebot` nicht installiert ist. Die Absagegründe sind derselbe Katalog wie die Abschlussgründe der Mappe (gleiche Schlüssel).

## 4 Ablauf mit Eingabeaufwand

| Schritt | Was das System tut | Eingabe (Ziel) |
|---|---|---|
| 1 Anlegen aus der Anfrage | Aufgabe „Anfrage anbieten“ oder Knopf in KA22 öffnet `VA21` mit der Anfrage. Kopf aus Mappe und Kundenstamm; je freigegebener Position eine Angebotsposition mit Artikel, Index, Kunden-Sachnummer, allen Staffelmengen und -preisen, Lieferzeit, separaten Einmalkosten. Nicht machbare Positionen als Textzeile „nicht angeboten“ (abwählbar). Noch offene Positionen werden genannt | 1 Klick, 0 Felder |
| 2 Prüfen und ergänzen | Warnungen oben: Auftragssperre, „fehlt noch“ am Kunden, Regenerat-Vorgabe, neuere Kalkulationsversion, Preisstand alt, Index nicht mehr aktuell | nur Abweichungen |
| 3 Zuschnitt dazu | Zeile mit Sorte oder Plattenartikel, Dicke, Länge, Breite, Menge; Gewicht, Preis, Herkunft und Mindermenge erscheinen beim Verlassen der Menge | 5 Felder, 0 Klicks je Zuschnitt |
| 4 Ausgeben | Freigaberegeln prüfen; PDF erzeugen, im `dms` ablegen, Vorschau zeigen | 1 Klick; mit Freigabe 1 Klick mehr und Warten auf den Freigeber |
| 5 Versenden | „Versendet“ mit Weg und Empfänger (vorbelegt); Nachfass-Aufgabe entsteht | 1 Klick |
| 6 Nachfassen | Aufgabe am Fälligkeitstag; Ergebnis als Notiz, neuer Termin | 1 Notiz, 1 Datum |
| 7 Abschließen | Angenommen (Mengen je Position wählen, Bestellnummer) oder abgesagt (Grund) | 2–4 Felder |

Ziel für die Testrunde: Anfrage mit sechs kalkulierten Teilen und drei Staffeln bis zum abgelegten PDF in **höchstens 5 Klicks und 0 Pflichtfeldern**; ein Angebot
über drei Zuschnitte am Telefon in **unter zwei Minuten**.

### Kopieren und offene Positionen (Welle 12)

- **Kopieren** (VA22, VA23, VA25) nimmt alle oder ausgewählte Positionen, auch für einen anderen Kunden. **Offene Positionen in neues Angebot** nimmt nach Teilabsage oder Teilbestellung den Rest; bei einer
  Teilmenge ist die nicht bestellte Menge nur ein Vorschlag. Beides zeigt erst, was mitkommt und was nicht, und legt dann einen Entwurf mit eigener Nummer an. Das alte Angebot bleibt unverändert, beide verweisen
  aufeinander.
- **Preise** gelten von heute, der alte steht mit Abweichung daneben. Nachlässe und Preise von Hand kommen nur auf Wunsch und mit `angebot.preis.aendern` mit und durchlaufen die Freigabegrenzen (Abschnitt 6); wer sie
  im alten Angebot gesetzt hat, zählt für das Vier-Augen-Prinzip mit. Ein fester Preis gilt nur bei gleicher Menge und Währung. Kalkulierte Preise kommen aus der geltenden Fassung; gibt es keine, kommt die Position
  ohne Preis und mit Meldung.
- **Anderer Kunde:** dessen Bedingungen, Sprache, Währung, Texte und Steuerfall; Sachnummern und vereinbarte Preise des alten Kunden bleiben weg. Eigene Kopf- und Fußtexte kommen nie mit und werden genannt.
- **Bezug:** Eine Kopie ist ein neues Geschäft ohne Anfrage und Kundenreferenz; das Rest-Angebot behält beides.
- **Andere Währung:** Kalkulationen rechnen in Euro, umgerechnet wird nicht. Kalkulierte Preise und Einmalkosten bleiben deshalb leer, auf jedem Weg ins Angebot. Die Preisgrenze lässt sich dann nicht vergleichen, also
  entscheidet immer eine zweite Person. Bekommt ein Entwurf durch einen anderen Kunden eine andere Währung, fallen Nachlässe und Preise von Hand weg.
  Entwürfe, in denen aus der Zeit bis v2026.12.30 noch die Euro-Zahl steht, nennen die Position als fehlend und lassen sich nicht ausgeben, bis ein eigener Preis dasteht. „Preise neu holen“ entfernt die Zahl.
  Ausgegebene Angebote bleiben, wie sie sind; ihre neue Version ist wieder beanstandet.
- **Sperren** wie beim Anlegen: Stammsatzsperre hält an, Auftragssperre, gesperrter Artikel und Index warnen.

### Freie Kalkulation (Welle 12)

- Drei Wege: „Angebot erstellen“ an der freigegebenen Kalkulation (KA02, KA03), „Aus Kalkulation …“ in VA22, Feld „Kalkulation“ in VA21. Übernommen werden alle Staffelmengen und Preise, separate Einmalkosten als
  eigene Position, Artikel, Index, Zeichnungsnummer, Bezeichnung und Lieferzeit.
- Angeboten wird nur Freigegebenes. Sonst nennt die Meldung, was fehlt. Freigeben verlangt schon einen Artikel oder Vorartikel; einen zweiten Weg dorthin gibt es im Angebot nicht.
- Steht dieselbe Kalkulation für den Kunden schon in einem laufenden Angebot oder gehört sie zu einer offenen Anfrage, fragt das Programm vor dem Anlegen zurück. In einem Angebot steht sie höchstens einmal.
- Eine neue Fassung meldet sich wie bei Positionen aus der Anfrage. Beim Übernehmen kommt auch die neue Staffel, solange niemand die Mengen im Angebot geändert hat.

## 5 Positionen im Einzelnen

- **Staffeln:** Jede Mengenzeile hat Menge, Preis je Preiseinheit, Stückpreis und Positionswert. Alle Mengen einer Position haben dieselbe Preiseinheit, damit
  die Preise vergleichbar sind (Fund aus der Nutzung: 11,56 je 1 neben 53,93 je 10 verwirrt). Vorgeschlagen wird die kleinste, bei der der Rundungsanteil in jeder Zeile klein bleibt,
  höchstens so groß wie die größte Menge. Von Hand gilt eine andere für die ganze Position; ein Preis von Hand bleibt dabei derselbe je Stück. Der Vertrieb kann Mengenzeilen weglassen oder hinzufügen; eine
  Menge, die nicht kalkuliert ist, bekommt keinen Preis, sondern den Knopf „Staffel nachkalkulieren lassen“ (Aufgabe an den Kalkulator).
- **Preis ändern:** Der Vertrieb gibt einen Nachlass in % oder einen Preis ein; Ausgangspreis und Abweichung bleiben sichtbar und gespeichert (B7). Der Nachlass wirkt
  auf den Preis je Preiseinheit, danach wird gerundet; der Positionswert ist immer gerundeter Preis × Menge ÷ Preiseinheit.
- **Zuschnitt durch den Vertrieb:** kein Artikel je Maß, sondern Position auf dem Plattenartikel. Preis nach Ausgangsdicke; bei Zwischenstärke wählt das System die
  nächstdickere Platte und zeigt den Hinweis aus dem Konzept Platten (Abtrag, beidseitig). Regenerat-Vorgabe des Kunden: Hinweis mit den betroffenen Positionen, wenn der
  Werkstoff Kunststoff ist; Metall enthält kein Regenerat (Sperre erst an Reservierung und Lieferung, F11).
- **Alternativen:** Eine Position kann „Alternative zu Position 20“ sein (anderer Werkstoff, andere Oberfläche, mit oder ohne Fremdleistung). Alternativen und
  optionale Positionen stehen im Beleg gekennzeichnet und zählen nicht in die Summe. Bei der Annahme wird je Gruppe genau eine gewählt.
- **Summe:** Hat jede zählende Position genau eine Mengenzeile, zeigt der Beleg Nettosumme, Zuschlagszeilen und – je nach Einstellung – Steuer und Endbetrag. Hat
  eine Position mehrere Mengenzeilen, entfällt die Summe („Staffelangebot“); Mindestauftragswert und Zuschläge stehen dann als Text aus den Regeln und werden beim
  Auftrag gerechnet.
- **Gültigkeit:** gültig bis = Angebotsdatum + Vorgabe (ab Werk 30 Tage, entschieden), änderbar. Läuft ein verwendetes Preisblatt früher ab, warnt die Seite. Nach
  Ablauf setzt das System den Status „Abgelaufen“ (selbsttätig, protokolliert, per „Verlängern“ als neue Version umkehrbar). Annahme nach Ablauf geht mit Warnung
  und Grund.
- **Neue Kalkulationsversion oder neuer Index:** Der Entwurf zeigt „neuere Version 3 verfügbar, Preis 18,32 → 18,90“ und übernimmt per Knopf. Versendete Angebote
  ändern sich nie; die Liste zur Indexänderung (F6) nennt sie mit der Entscheidung je Zeile.

## 6 Freigabegrenzen

Geprüft wird auf dem Server beim Ausgeben. Die Regeln sind Daten je Mandant, die Arten ein fester Katalog:

| Regel | Vorgabe (entschieden 23.12.2026) |
|---|---|
| Angebotswert über Grenze (bei Staffeln zählt je Position die größte Mengenzeile) | 10.000 € |
| Nachlass gegenüber Kalkulations- oder Listenpreis über Grenze; frei ist der Preis, den die Grenze auf Cent gerundet ergibt (21,94 − 5 % = 20,843 → 20,84) | 5 % |
| Preis unter der Preisgrenze der Kalkulation | immer |
| Preis von Hand ohne Quelle (freie Position) über Grenze | 500 € |
| Angebotswert oder Preis von Hand ohne Quelle in fremder Währung: ohne Kurs gilt keine Grenze in Euro | immer |
| Zahlungsbedingung weicht vom Kundenstamm ab | immer |
| Gültigkeit länger als Grenze | 90 Tage |

Trifft keine Regel, gibt der Bearbeiter selbst aus. Sonst geht das Angebot mit den Gründen als Aufgabe an die Rolle mit `angebot.angebot.freigeben`; freigeben oder
mit Text zurückgeben. Vier-Augen-Schalter: Freigeber ist nicht der Bearbeiter. Ein Angebot wird nie
selbsttätig freigegeben oder versendet (F16).

**Die Preisgrenze bleibt verborgen (Feldrecht `kalkulation.preisgrenze.sehen`), auch gegen Probieren:**

- Beim Tippen (`/rechnen`) prüft der Server für alle ohne das Recht so, als gäbe es sie nicht. Liegt ein Preis unter dem kalkulierten, steht nur da, dass sich die nötige Freigabe beim Sichern
  zeigt; der Satz hängt nicht an der Grenze. Die eigene Nachlassgrenze erscheint sofort.
- Am gesicherten Stand, beim Ausgeben und beim Anfordern heißt der Grund „Preisabweichung“, ohne Position und Betrag, und nur, wenn es keinen anderen gibt. Mit einem anderen Grund bleibt er weg.
- Jeder Versuch steht im Änderungsprotokoll: gesicherte Preise ohnehin, dazu „Freigabe nötig: …“ und „Ausgeben abgelehnt, Freigabe nötig: …“. „Freigabe nötig“ steht bei jedem gesperrten Stand mit
  geändertem Preis da, gleich aus welchem Grund; nur unter der Preisgrenze verriete der Eintrag sie.
- Wer freigeben darf, sieht alle Gründe; die Grenze in Euro nur mit dem Feldrecht.
- Geprüft und ohne Bezug zur Preisgrenze: Preisauskunft (`VK33`), Bestellung, Preisvereinbarung, Aufgaben und der Verschnittplan (`KA31`). Sie steht nur in der Kalkulation und in
  `Freigabedienst`.

**Eine erteilte Freigabe** fällt, sobald etwas schlechter wird: niedrigerer Preis, neue Menge mit abweichendem Preis, anderer Kunde, längere Gültigkeit, andere Zahlungsbedingung. Ein höherer
Preis stört sie nicht, solange der Angebotswert unter der Wertgrenze bleibt oder nicht über den freigegebenen Wert steigt. Beispiel: freigegeben zu 9.800 € wegen 7 % Nachlass, dann Preis erhöht auf
10.200 €: Die Freigabe verfällt, denn über 10.000 € hat noch niemand entschieden.

## 7 Partnersperre (entschieden 22.12.2026)

| Sperre | Angebot | später Auftrag |
|---|---|---|
| Auftragssperre | Anlegen, Ausgeben und „Angenommen“ erlaubt, jeweils mit Warnung samt Grund der Sperre; Vermerk im Protokoll | Anlegen und Freigeben gesperrt |
| Stammsatzsperre | neues Angebot gesperrt; bestehende lesbar, Abschluss möglich | gesperrt |
| Interessent | erlaubt; bei Annahme Vorschlag „zum Kunden machen“ mit „fehlt noch“ | braucht aktiven Kunden |

Die Prüfung läuft nur über `IKundenAuskunft.PruefeAsync`; `angebot` wertet keine Sperrfelder selbst aus.

**Andere Menge bestellt (24.12.2026):** Bestellt der Kunde von einem Zuschnitt oder einer Platte eine Menge, die nicht angeboten ist, ermittelt der Server den Listenpreis für diese Menge: dieselbe
Platte, Preise vom Angebotsdatum, derselbe Nachlass in Prozent. Weicht er ab, muss der Vertrieb den Preis bestätigen. Der Bestellwert unter dem Mindestauftragswert steht dabei. Fertigteile werden
weiter nachkalkuliert. Das gilt unter der kleinsten und über der größten angebotenen Menge; dazwischen bleibt der Preis der erreichten Stufe, denn so steht es im Beleg. Mehr zu bestellen macht das Stück nie teurer
als angeboten. Beispiel: angeboten 4 zu 18,97 €, bestellt 400 → 17,30 €, zusammen 6.920,00 €. Zählbare Einheiten nehmen überall nur ganze Zahlen an (`Einheiten.Genauigkeit`).

**Eine Bestellung je Angebot (24.12.2026):** Ist eine Version bestellt, nimmt keine andere eine Bestellung an; der Ausweg ist „Wieder öffnen“ an der bestellten Version. Gibt es eine neuere ausgegebene Version oder steht
dieselbe Bestellnummer des Kunden schon an einem anderen Angebot, verlangt die Annahme eine Bestätigung.

**Tag der Bestellung (24.12.2026):** Ob das Angebot noch galt und welcher Listenpreis zu vergleichen ist, entscheidet das Bestelldatum, nicht der Tag der Erfassung. Kam die Bestellung innerhalb der Frist
und wird sie erst danach erfasst, steht im Dialog nur ein Hinweis, kein Pflichtgrund. Ein Datum in der Zukunft oder vor dem Angebotsdatum wird abgelehnt.

**Einmalkosten im Bestelldialog:** Sie folgen ihrem Teil, lassen sich nicht einzeln abwählen und stehen als eigene Zeilen, damit der Bestellwert nachzurechnen ist.

**Bestehende Vereinbarung (24.12.2026):** „Preise vereinbaren“ zeigt die bestehende Vereinbarung und die neuen Preise je Menge nebeneinander und warnt, wenn es für den Kunden teurer wird. Eine Position, die etwas
verdrängt, ist nicht vorgewählt; ohne ihre Bestätigung lehnt auch der Server ab.

**Wer gibt frei (24.12.2026):** Wer mitgearbeitet oder die Freigabe angefordert hat, bekommt die Aufgabe nicht. Bleibt niemand übrig, sagt die Meldung: zweiten Freigeber in SU01 anlegen oder in OVA2
das Vier-Augen-Prinzip abschalten.

## 8 Texte und PDF-Beleg

- **Belegdienst (Paket D, neues Plattformmodul `druck`):** Gebaut am 23.12.2026 (PdfPig, siehe [ENTWICKLUNG](../ENTWICKLUNG.md#belegdruck)). `IBelegdruck` nimmt ein
  neutrales Belegmodell (Absender, Anschrift, Bezug, Kopftext, Positionstabelle mit Unterzeilen, Summenblock, Fußtext, Seitenfuß) und liefert ein PDF. Layout,
  Briefkopf mit Logo und Seitenfuß je Mandant; Sprache Deutsch und Englisch. Die Erzeugung läuft lokal ohne fremden Dienst (T15) mit einer Bibliothek, deren Lizenz
  zum Projekt passt (Auswahl im Paket, Eintrag in den Lizenzhinweisen). Auftragsbestätigung, Lieferschein und Rechnung nutzen später denselben Dienst.
- **Textbausteine** liegen im Belegdienst: Kennung, Belegart, Platz (Kopf, Fuß, Position), Sprache, Text mit Platzhaltern aus einem festen Katalog (Ansprechpartner,
  Kundenreferenz, gültig bis). Vorgabe je Belegart und optional je Kunde; im Angebot änderbar, gespeichert wird der fertige Text als Abbild.
- **Inhalt des Angebots:** Anschrift, Ansprechpartner, unsere und Kundenreferenz, Datum, gültig bis, je Position Artikel, **Zeichnungsnummer und Index**,
  Kunden-Sachnummer, Bezeichnung, Zuschnittmaße und Gewicht, Mengenzeilen mit Preis je Preiseinheit, Lieferzeit, Alternativen gekennzeichnet, Einmalkosten,
  Zuschläge, Bedingungen als Text. Nie im Beleg: Kosten, Zeiten, Arbeitsplätze, Rechenweg der Kalkulation.
- **Zuschnitt auf jedem Beleg:** Eine Zuschnittposition nennt immer Material (Werkstoff mit Sorte und Farbe, Neuware oder Regenerat), Maße (Endmaß Länge × Breite × Dicke, mit Dickentoleranz), Oberfläche
  („beidseitig gehobelt“ oder „pressblank“) und Kanten, dazu Stückzahl, Fläche und Gewicht je Stück. Bei einem Preis je m² steht die Stückzahl unter der Menge, damit der Kunde nachrechnen kann. Fehlt Material
  oder Oberfläche, gibt es keinen endgültigen Beleg. Die Zeilen liefert `IPositionsangaben` ([Belegangaben](belegangaben.md)), `angebot` füllt dazu `Mengenzeile.Stueck` und `JeStueck`; das gilt genauso für Auftragsbestätigung, Lieferschein und Rechnung.
- **Ablage (F2):** Das PDF wird beim Ausgeben erzeugt und mit neuer Dokumentart „Angebot“ am Objekt `angebot`/`Angebot`/`<Nummer>` abgelegt, je Angebotsversion ein
  Dokument. Die Angebotsversion speichert nur den Verweis und die Prüfsumme. Ein ausgegebenes PDF wird nie neu erzeugt, sondern nur angezeigt; die Vorschau eines
  Entwurfs trägt den Aufdruck „Entwurf“ und wird nicht abgelegt.
- **Welche Angaben ein Angebot enthalten muss und welche Texte verwendet werden, ist fachkundig zu prüfen**; Demotexte sind als Beispiel gekennzeichnet.
- **Vor dem Ausgeben (24.12.2026):** Ein Zuschnitt, der auf keine Platte passt, und pressblank mit engerer Toleranz als der üblichen sperren das Ausgeben mit Grund und Ausweg. Eine unvollständige Anschrift warnt.
  Der Beleg sagt, wie bestellt wird, nennt ab Version 2 die ersetzte Version mit Datum und druckt das hauseigene Sortenkürzel `REIN` nicht. Ausgegebene Belege bleiben, wie sie sind.

## 9 Versand, Nachfassen, Absage, Übergabe

- **Versand ohne E-Mail-Anbindung:** „PDF herunterladen“ und „E-Mail vorbereiten“ (öffnet das Mailprogramm des Arbeitsplatzes mit Empfänger, Betreff und Text; die
  Datei hängt der Mensch an). Danach „Versendet“ mit Weg (E-Mail, Post, Portal des Kunden, persönlich), Empfänger und Zeitpunkt. Erst damit gilt das Angebot als
  draußen und die Mappe als „Angeboten“. Ehrlich: Bis `integration` sendet, liegt der Versand außerhalb des Systems; die gesendete Nachricht kann als Dokument am
  Angebot abgelegt werden. Das Modell kennt den Weg bereits, die spätere Anbindung ändert nur, wer den Knopf drückt.
- **Nachfassen über Aufgaben:** `angebot` meldet als `IAufgabenquelle` je versendetem, offenem Angebot eine Aufgabe „Angebot nachfassen“ an den Betreuer, fällig
  nach der Nachfassfrist (ab Werk 7 Arbeitstage, je Angebot änderbar), eine zweite 3 Arbeitstage vor Ablauf. Der Aufgabentext nennt Kunde und Nummer, keine Preise.
  Die Notiz zum Gespräch steht im Verlauf am Angebot; „später noch einmal“ setzt den Termin neu. Die Aufgabe erledigt sich mit dem Abschluss von selbst.
  `VA25` zeigt alle offenen Angebote mit Alter, Fälligkeit und letzter Notiz.
- **Absage mit Grund:** Pflicht ist ein Grund aus dem Katalog (Preis, Liefertermin, Technik, anderer Anbieter, Bedarf entfallen, keine Rückmeldung, Sonstiges mit
  Text), je Angebot oder je Position; optional Text. Die Auswertung (Quote je Kunde, Grund, Technologie) folgt in Paket 4.
- **Teilabsage:** Die Angebotssumme bleibt, wie sie im Beleg steht. Daneben steht in `VA22`, der Liste und `VA25` der noch offene Wert: die größten Mengen der nicht abgesagten Positionen, ohne
  Zuschläge. Einmalkosten gehen mit ihrem Teil; ist die Hauptposition abgesagt, zählt die teuerste noch offene Alternative. Eine einzelne Absage lässt sich zurücknehmen, solange das Angebot offen ist.
- **Teilbestellung (Welle 14):** Der Rest ist „noch offen“ (ohne Grund) oder „abgesagt“ (mit Grund). Offen bleibt er im Nachfassen und lässt sich zu den Bedingungen des Angebots bestellen, solange es gilt; danach nur
  noch mit einem Bestelldatum innerhalb der Gültigkeit. Jede Bestellung steht für sich und bekommt einen eigenen Auftrag. Was bestellt ist, steht samt seinen Alternativen nicht noch einmal zur Wahl.
- **Günstigere Menge:** Kostet eine größere angebotene Menge insgesamt weniger, steht das bei der Annahme und am Auftrag als interner Hinweis, nie im Beleg; geändert wird nichts.
- **Wieder öffnen** nimmt die letzte Bestellung oder die Absage zurück. Es setzt den Nachfasstermin neu, ab heute mit der Frist nach dem Versand. Liegt ein Termin nach dem Ablauf, steht das als Hinweis da; verboten ist es nicht.
- **Annahme und Übergabe:** „Angenommen“ verlangt je Position die bestellte Mengenzeile (oder „nicht bestellt“), Bestellnummer und -datum; die Bestellung wird als
  Dokument abgelegt. Daraus folgen als Vorschläge: Preisvereinbarung in `preise`, Interessent → Kunde. Mit `auftrag` wird daraus „Auftrag anlegen“: `auftrag` liest
  über `IAngebotAuskunft` Positionen, Preise mit Herkunft und Kalkulationsversion und prüft Abweichungen der Bestellung; eine Menge zwischen zwei Staffeln bekommt den
  Preis der erreichten Stufe mit Hinweis. Das Angebot hält fest, welcher Auftrag daraus wurde (Schlüssel aus dem Ereignis des Auftrags, kein Verweis nach oben).

## 10 Oberfläche und Rechte

| T-Code | Seite |
|---|---|
| `VA21` / `VA22` / `VA23` | Angebot anlegen / ändern / anzeigen: Kopf als schmale Karte (Kunde über `Partnerwahl`, Marken für Sperre und Vorgaben), darunter die Positionstabelle mit aufklappbaren Mengenzeilen, rechts Summe, Freigabegründe und Status; Reiter Texte, Dokumente (`Dokumentekarte`), Verlauf (`Aenderungen`), Versionen mit Vergleich |
| `VA25` | Angebotsliste und Nachfassen: Filter Status, Betreuer, Kunde, fällig. Eine Suche nennt auch die Treffer in anderen Ständen |
| `OVA2` | Einstellungen: Gültigkeit, Fristen, Freigaberegeln, Absagegründe |
| `OVT1` (Modul `druck`) | Briefkopf, Textbausteine |

Tastatur wie in der Kalkulation: Einfg neue Position, F2 Mengenzeilen aufklappen, Strg+S sichern, Strg+Enter ausgeben, Esc verwerfen (B4). Die Preisherkunft ist
dieselbe Marke wie in `preise`. Seiten von `angebot` binden keine Seiten anderer Module ein; zur Kalkulation und zur Anfrage führen Sprünge. Büroseite auf 1707×960
ohne Seitenscrollen außerhalb der Positionstabelle (B13).

| Berechtigung | Inhalt | A | K | AV | V | VL | W | L |
|---|---|---|---|---|---|---|---|---|
| `angebot.angebot.sehen` | Angebote mit Preisen | x | x | x | x | x | – | – |
| `angebot.angebot.anlegen` / `.aendern` | Entwurf, neue Version, Kopie; Position aus Kalkulation zusätzlich mit `kalkulation.kalkulation.sehen` | x | – | – | x | x | – | – |
| `angebot.preis.aendern` | Nachlass, Preis von Hand, freie Position | x | – | – | x | x | – | – |
| `angebot.angebot.ausgeben` | PDF erzeugen, „Versendet“ | x | – | – | x | x | – | – |
| `angebot.angebot.freigeben` | Freigabe bei Grenzüberschreitung | x | – | – | – | x | – | – |
| `angebot.angebot.abschliessen` | angenommen, abgesagt, verlängern | x | – | – | x | x | – | – |
| `angebot.einstellung.aendern` | `OVA2` | x | – | – | – | – | – | – |
| `druck.vorlage.aendern` | Briefkopf und Textbausteine | x | – | – | – | – | – | – |

Ohne Änderungsrecht ist das Formular schreibgeschützt (B12). Das PDF im `dms` ist nur mit `angebot.angebot.sehen` sichtbar, weil es Preise enthält (wie die
Lieferantenangebote an der Kalkulation). Freigeben darf neben dem Administrator die Vertriebsleitung (VL). Sie sieht, dass die Preisgrenze unterschritten ist, nicht die Grenze selbst, weil diese die Kosten verrät.

## 11 Automatik nach Regeln (F16)

| Automatik | Stufe | Regel |
|---|---|---|
| Angebot aus der Anfrage mit allen freigegebenen Positionen | V | Mappe + Kundenstamm + Kalkulation |
| Preis, Gewicht, Mindermenge am Zuschnitt | V | `preise` |
| Preiseinheit je Position | V | kleinste Preiseinheit, bei der die Rundung in jeder Mengenzeile unter 0,05 % des Positionswerts bleibt |
| Texte, Gültigkeit, Ansprechpartner, Bedingungen | V | Vorgaben je Belegart und Kunde |
| Wiederholteil: letztes Angebot und vereinbarter Preis anbieten | P | Kunde + Artikel + Index |
| Freigabe anfordern | S (nur die Aufgabe) | Freigaberegeln |
| Nachfass-Aufgabe, Erledigung beim Abschluss | S | Fristen; je Mandant abschaltbar, rücknehmbar durch „zurückstellen“ |
| Status „Abgelaufen“ | S | gültig bis überschritten und nicht abgeschlossen; protokolliert |
| Mappe auf „Angeboten“ / „Verloren“ | S | Ereignisse; protokolliert in `kalkulation` |
| Entwürfe nach Preisänderung neu bewerten | P | Ereignis aus `preise`, Liste mit alt/neu |
| Preisvereinbarung und Kundenstatus nach Annahme | P | – |

Immer ein Mensch: Preis ändern, freigeben, ausgeben, „Versendet“, annehmen, absagen.

## 12 Richtigkeit: Rechenbeispiele und Tests (Q5)

Alle Werte erfunden. Rundung auf Cent kaufmännisch; gerechnet wird ungerundet (F8).

| Nr | Fall | Rechnung | Ergebnis |
|---|---|---|---|
| 1 | Kalkulationsteil, 50 Stück zu 18,32 € | 18,32 × 50 | 916,00 € |
| 2 | Kleinteil 3,1327 € ungerundet, 500 Stück, Preiseinheit 1 | 3,13 × 500 | 1.565,00 € |
| 3 | wie 2, Preiseinheit 100 | 313,27 × 500 ÷ 100 | 1.566,35 € (ungerundet 1.566,35 €; Preiseinheit 1 verliert 1,35 € = 0,09 %) |
| 4 | Nachlass 3 % auf Nr. 1 | 18,32 × 0,97 = 17,7704 → 17,77; × 50 | 888,50 € (nicht 916,00 × 0,97 = 888,52 €: der Beleg muss aus Preis × Menge nachrechenbar sein) |
| 5 | Freigabe: Preis 17,00 € statt 18,32 € | (18,32 − 17,00) ÷ 18,32 = 7,2 % > 5 % | Freigabe nötig |
| 6 | Summe ohne Staffel: Nr. 4, Zuschnitte 316,20 €, Werkzeug 450,00 € | 888,50 + 316,20 + 450,00 | 1.654,70 € netto |
| 7 | Alternative zu Nr. 4 mit 925,00 € | zählt nicht | Summe bleibt 1.654,70 € |
| 8 | Angebotswert für die Freigabe bei Staffel 50/200/500 mit 916,00 / 3.100,00 / 6.900,00 € | größte Mengenzeile | 6.900,00 € |
| 9 | Gültigkeit: Datum 12.01.2027, 30 Tage | 12.01. + 30 Tage | 11.02.2027; ab 12.02.2027 „Abgelaufen“ |
| 10 | Nachfassen: versendet Dienstag 12.01.2027, 7 Arbeitstage, Betriebskalender Mo–Fr | 13., 14., 15., 18., 19., 20., 21.01. | fällig 21.01.2027 |
| 11 | Bestellung 300 Stück bei Staffel 50/200/500 | erreichte Stufe 200 | Preis der Stufe 200, Hinweis „Menge zwischen zwei Staffeln“ |

**Tests:** Referenztest je Zeile mit Rechenweg im Kommentar. Eigenschaftstests: Summe = Summe der zählenden Positionswerte; Alternativen und optionale Positionen
ändern die Summe nie; Positionswert = gerundeter Preis × Menge ÷ Preiseinheit; Nachlass 0 % ändert nichts, Nachlass und Preis von Hand sind ineinander umrechenbar;
eine versendete Version ist nach jeder Folge von Änderungen an Kalkulation, Preisliste und Kundenstamm bytegleich lesbar; Statusfolge lässt nur erlaubte Übergänge
zu; Freigaberegeln sind monoton (höherer Wert oder Nachlass hebt keine Freigabepflicht auf). Datenbanktests: Version unveränderlich (409), Nummer bleibt über
Versionen, Mandantentrennung, Löschschutz für Kunde und Artikel, Ereignisse im Ausgangsbuch. Host-Tests: Endpunktschutz, Antwort ohne Kostenfelder für den Vertrieb,
Sperrmatrix aus Abschnitt 7, Betrieb ohne `preise`, ohne `kalkulation`, ohne `druck` (T4). PDF: Text des erzeugten Belegs wird ausgelesen und gegen die Werte des
Angebots geprüft (jede Position, jede Mengenzeile, Summe, Index), dazu ein Bildvergleich je Sprache; kein Kostenfeld im PDF. E2E: Weg aus Abschnitt 4 mit gezählten
Eingaben, Konflikt (B9), Tastatur, a11y und Visual in Hell und Dunkel. Testrunde als Vertrieb nach Paket 1 und 2, als Freigeber nach Paket 3.

## 13 Pakete, Widersprüche, Risiken

| Paket | Inhalt | Berührt | Welle, parallel zu |
|---|---|---|---|
| **D Belegdienst** | Modul `druck`: `IBelegdruck`, Briefkopf, Textbausteine, `OVT1`, Dokumentart „Angebot“ im `dms` | `druck` neu, `dms` | A, mit `preise` 1 und V |
| **V Verträge** | `IAnfragemappe`, Ergänzung `KalkulationInfo`; Ansprechpartner und Belegtexte in `IKundenAuskunft` (am besten mit `partner` Paket 4) | `kalkulation`, `partner` | A |
| **1 Kern** | Angebot aus der Anfrage, Kalkulationsteile, Einmalkosten, freie und Textpositionen, Mengenzeilen mit Preiseinheit, Nachlass, Versionen, Status, Sperrwarnung, PDF und Ablage, „Versendet“, `VA21`–`VA23`, Rechte, Demodaten | `angebot` neu | B, mit `preise` 2 |
| **2 Zuschnitt und Artikel** | Positionen aus `preise` (Zuschnitt, Lagerartikel), Zuschlagszeilen, Mindestauftragswert, Alternativen und optionale Positionen, Regenerat-Hinweis, Angebot ohne Anfrage | `angebot` | C, mit `preise` 3 |
| **3 Steuerung** | Freigaberegeln, Nachfassen und `VA25`, Ablauf, Absage mit Grund, Annahme mit Bestellangaben, Ereignisse, Mappe folgt dem Angebot, Preisvereinbarung, `IAngebotAuskunft` | `angebot`, `kalkulation` (Abonnent) | D, mit `partner` Kundenblatt |
| **4 Komfort** | Abschnitt im Kundenblatt, Wiederholteil, Neubewertung nach Preisänderung, Indexänderung (F6), Auswertung der Absagen, „E-Mail vorbereiten“, englischer Beleg | `angebot` | E, mit `preise` 4 |

**Stand 23.12.2026:** D und `preise` 1 sind gebaut (v2026.12.21). V und 1 sind gebaut (v2026.12.22). Bis Paket 3 sperren die Freigabegrenzen nichts, sie stehen nur als Hinweis am Angebot.

Reihenfolge: Welle A (D, V, `preise` 1) → B → C → D → E. Paket 1 ist ohne `preise` lauffähig; der kürzeste Weg zu einem ersten Angebot ist D + V + 1.

**Widersprüche und Lücken im Bestand**

1. ARCHITEKTUR (Zeile `angebot`) und Anfragebearbeitung (Abschnitt 4) sehen eine „kaufmännische Anfrage“ in `angebot` vor, die die Mappe anlegt. Gebaut ist die Mappe
   mit Kunde, Frist und Status in `kalkulation`. Dieses Konzept bleibt dabei; ARCHITEKTUR wird beim Bau von Paket 1 angepasst.
2. `IAnfragemappe` und das Ereignis `AnfragemappeKalkuliert` stehen im Zielmodell, fehlen im Code. `KalkulationInfo` nennt den Kunden nur als Text und kein „gültig
   bis“, das Kalkulation Ausbau 6.2 ankündigt.
3. Die Mappe kennt kein „gewonnen“; mit `angebot` kommt es über das Ereignis dazu.
4. Druck ist im Zielmodell ein „gemeinsamer Dienst“ ohne Modul und ohne Platz in der Reihenfolge; gebaut als Plattformmodul `druck`.
5. Das Feld `ImAngebotAusweisen` der Schemazeilen wird bisher nicht ausgewertet; Paket 1 nutzt es nur für separat ausgewiesene Einmalkosten und lässt den Rest unberührt.
6. F1 verlangt den Weg ohne Medienbruch; der Versand per Mailprogramm ist bis `integration` eine bewusste, benannte Lücke.

**Risiken**

| Risiko | Gegenmaßnahme |
|---|---|
| Vertrieb erkennt die Preisgrenze durch Probieren an der Freigabemeldung | Beim Tippen hängt keine Antwort an ihr, erst am gesicherten Stand steht „Preisabweichung“; jeder Versuch steht im Protokoll (Abschnitt 6) |
| PDF und Daten laufen auseinander | PDF nur beim Ausgeben, danach unveränderlich; Test liest das PDF gegen die Daten |
| „Versendet“ wird vergessen oder zu Unrecht gesetzt | Liste „ausgegeben, nicht versendet“ in `VA25`; Rücknahme mit Grund, solange nicht abgeschlossen |
| Staffelangebot ohne Summe verwirrt bei Mindermenge | Regeltext im Beleg, Rechnung am Auftrag; Beispiel in der Hilfe |
| Belegdienst wird größer als das Angebot | neutrales Belegmodell mit festem Aufbau, kein Formulareditor; ein Layout, zwei Sprachen |
| Zu viele Freigaben bremsen den Vertrieb | Grenzen als Daten, Auswertung „wie oft greift welche Regel“ in Paket 4 |
| Rechtlich oder steuerlich falsche Beleginhalte | Texte und Pflichtangaben vor dem ersten echten Angebot fachkundig prüfen; ab Werk nur gekennzeichnete Beispieltexte |
| Altes Angebot wird nach Preis- oder Indexänderung angenommen | Warnung bei Annahme (Ablauf, neuer Index, neuer Preisstand), Entscheidung mit Grund |

## 14 Fragen an den Nutzer

Alle fünf **entschieden am 23.12.2026** wie empfohlen; die Begründungen bleiben als Beleg stehen.

1. **Ab welchen Grenzen braucht ein Angebot eine Freigabe, und wer gibt frei?** **Entschieden am 23.12.2026: über 10.000 € Angebotswert, über 5 % Nachlass oder unter der Preisgrenze;
   frei gibt der Administrator, mit Vier-Augen.** *Empfehlung: Angebotswert über 10.000 € oder Nachlass über 5 %, außerdem jeder Preis
   unter der Preisgrenze; Freigabe zunächst durch den Administrator, später eine Rolle Vertriebsleitung, Vier-Augen eingeschaltet.* Ohne Grenzen geht jeder Preis ohne
   zweite Prüfung hinaus; mit zu engen Grenzen wartet der Vertrieb bei jedem Angebot. Die Werte sind später ohne Programmänderung verstellbar.
2. **Wie lange gilt ein Angebot in der Regel?** **Entschieden am 23.12.2026: 30 Tage, je Angebot änderbar.** *Empfehlung: 30 Tage, je Angebot änderbar, Hinweis, wenn ein Preisblatt früher abläuft.* Kürzer schützt bei
   schwankenden Materialpreisen besser, erzeugt aber mehr Verlängerungen; länger bindet an alte Preise (die rechtliche Bindung selbst ist fachkundig zu prüfen).
3. **Wann und wie oft wird nachgefasst?** **Entschieden am 23.12.2026: 7 Arbeitstage nach Versand, ein zweites Mal 3 Arbeitstage vor Ablauf.**
   *Empfehlung: 7 Arbeitstage nach Versand beim Betreuer des Kunden, ein zweites Mal 3 Arbeitstage vor Ablauf.* Ohne feste
   Frist bleibt Nachfassen Zufall; engere Fristen füllen die Aufgabenliste und werden weggeklickt.
4. **Darf der Vertrieb den kalkulierten Preis selbst ändern?** **Entschieden am 23.12.2026: ja, die Abweichung ist sichtbar und ab der Grenze freizugeben.** *Empfehlung: ja, mit Nachlass in % oder Preis, sichtbarer Abweichung und Freigabe ab der Grenze aus
   Frage 1.* Der Vertrieb bleibt verhandlungsfähig, und jede Abweichung ist belegt. Wenn nein, braucht jede Preisänderung eine neue Kalkulationsversion durch den
   Kalkulator – sauberer, aber langsamer und mit mehr Versionen.
5. **Zeigt ein Angebot Umsatzsteuer und Endbetrag oder nur Nettopreise?** **Entschieden am 23.12.2026: nur netto mit Hinweis zur Steuer.** *Empfehlung: nur netto mit dem Hinweistext zur Steuer, Endbetrag als Schalter je Mandant.*
   Das ist bei Staffelangeboten ohnehin die einzige klare Form. Mit Endbetrag muss der Steuerfall je Kunde vor dem ersten Angebot stimmen (fachkundig zu prüfen),
   und Staffelangebote bleiben trotzdem ohne Summe.
