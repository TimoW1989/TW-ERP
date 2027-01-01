# Konzept Mess- und Prüfmittel (`pruefmittel`)

Stand 01.01.2027. **Die Stufen 1 bis 3 sind gebaut** ([Welle 17](../welle17-pruefmittel.md), [Welle 19](../welle19-pruefmittel2.md) und [Welle 20](../welle20-pruefmittel3.md), dort auch die Entscheidungen beim Bau), die Stufen 4 und 5 sind Konzept. Grundlage: [ARCHITEKTUR](../ARCHITEKTUR.md) (Zeilen `ressourcen`, `instandhaltung`, `qualitaet`, `terminal`), Leitplanken B1, B6, B13, B14, F1, F2, F8, F12–F16, T1–T13, Q5, Konzepte [Kern-Datenmodell](kern-datenmodell.md) (5), [Fertigungsauftrag](fertigung.md) (5, 7, 8, 9), [Automatisierung](automatisierung.md) (Zeile 6), [Dokumente](dokumente.md), [Benutzerverwaltung](benutzerverwaltung.md) und der Code von `ressourcen` und `vorgang`.

Die Recherche zu Normen und Recht ist eine technische Einordnung, **keine Rechtsberatung**. Normtexte sind kostenpflichtig und wurden nur über Sekundärquellen gelesen. Jede Aussage trägt ihre Sicherheit (gesichert / wahrscheinlich / unsicher). Vor einer Zertifizierung mit der Zertifizierungsstelle abstimmen.

**Ausgangslage vor Stufe 1:** Ein Prüfmittel war eine Art des Betriebsmittels in `ressourcen` (`CF01`–`CF03`): Status, Standort als Text, ein Datum „fällig am“. 30 Tage vorher entsteht eine Aufgabe für die Arbeitsvorbereitung; ein überfälliges Prüfmittel gilt als nicht einsetzbar. Es fehlen Messbereich, Seriennummer, Kalibrierergebnis, Zeugnis, Ausgabe, Normale und jede Antwort auf „was wurde damit gemessen?“.

**Handgriffe, die entfallen (B14):** Liste mit Terminen führen; Zeugnisse abheften und suchen; Begleitzettel für das Labor schreiben; Messprotokoll von Hand rechnen und bewerten; nach einem Befund Aufträge aus Laufkarten heraussuchen; nachfragen, wer welche Messschraube hat.

## 1 Begriffe auf einen Blick

| Begriff | Bedeutung |
|---|---|
| **Prüfmittel** | Oberbegriff für alles, womit geprüft wird: anzeigende **Messmittel** (Messschieber, Waage), **Lehren** (gut / schlecht, ohne Zahl), **Normale** und Hilfsmittel |
| **Normal** | Verkörpertes Maß mit bekanntem Wert, gegen das verglichen wird (Endmaß, Einstellring, Prüfgewicht). Bezugsnormal = bestes im Haus, nur zum Kalibrieren; Gebrauchsnormal = für den Alltag |
| **Kalibrieren** | Abweichung der Anzeige gegen ein Normal feststellen und dokumentieren. Verändert nichts |
| **Justieren** | Einstellen, damit die Abweichung kleiner wird. Danach erneut kalibrieren |
| **Prüfen / Verifizieren** | Feststellen, ob eine Forderung erfüllt ist: liegt die Abweichung innerhalb der Fehlergrenze? Ergebnis ist ein Urteil |
| **Eichen** | Gesetzlich geregelte Prüfung durch Behörde oder staatlich anerkannte Stelle. Nur für Messgeräte im geschäftlichen oder amtlichen Verkehr |
| **Fehlergrenze** | Größte erlaubte Abweichung des Prüfmittels (aus Norm, Herstellerangabe oder eigener Festlegung) |
| **Rückführbarkeit** | Lückenlose Kette von Kalibrierungen vom eigenen Prüfmittel bis zum nationalen Normal, jede mit Messunsicherheit |
| **Messunsicherheit** | Bereich, in dem der wahre Wert mit angegebener Wahrscheinlichkeit liegt |
| **Entscheidungsregel** | Festlegung, wie die Messunsicherheit in das Urteil „bestanden“ eingeht |
| **Prüfmittelüberwachung** | Die laufende Tätigkeit: Fristen, Kalibrieren, Sperren, Nachweise |
| **Prüfmittelfähigkeit** | Nachweis mit Statistik, dass ein Messverfahren für eine bestimmte Toleranz taugt (Messsystemanalyse, MSA) |
| **Prüfpflichtige Arbeitsmittel** | Etwas anderes: Kran, Leiter, Regal, Elektrogerät müssen selbst geprüft werden. Das bleibt bei `instandhaltung` |

**Wie heißt solche Software?** Prüfmittelmanagement, Prüfmittelverwaltung oder Prüfmittelüberwachung (kurz PMM, PMV, PMÜ), englisch „gauge management“ oder „calibration management“. Sie ist ein Standardbaustein von **CAQ**-Systemen (rechnergestützte Qualitätssicherung) und wird auch einzeln angeboten (gesichert: Softwareverzeichnis, Anbieterseiten). Üblicher Umfang: Stammdaten mit Historie, Kalibrierplanung mit Terminüberwachung und Benachrichtigung, Prüfpläne nach der Richtlinienreihe für geometrische Prüfmittel, Messwerterfassung mit Bewertung, Zeugnisablage, Ausgabe und Standort, Abwicklung mit dem Labor, Etiketten, Intervallanpassung nach Einsatz, bei großen Systemen Fähigkeitsuntersuchungen.

## 2 Was Normen und Recht verlangen

| Thema | Befund | Sicherheit, Quellenart | Folge |
|---|---|---|---|
| ISO 9001, 7.1.5 | Geeignete Mittel bereitstellen und geeignet halten. Wo Rückführbarkeit gefordert ist: in festgelegten Abständen oder vor Gebrauch gegen rückführbare Normale kalibrieren oder verifizieren, Status erkennbar machen, vor Verstellen und Beschädigung schützen, Nachweise aufbewahren. Wird ein Mittel als ungeeignet erkannt: prüfen, ob frühere Messergebnisse betroffen sind, und handeln | wahrscheinlich (Sekundärquellen, Wortlaut nicht eingesehen) | Abschnitte 4 bis 7 |
| Intervall | Keine Norm nennt eine Zahl; der Betrieb legt fest und begründet. Verlängern nur mit Auswertung der Ergebnisse, nie allein aus Kostengründen | wahrscheinlich (Fachaufsatz, Kalibrierdienste) | Intervall je Prüfmittel, Vorschlag aus dem Verlauf |
| ISO 10012 | Norm für Messmanagementsysteme, 2026 neu gefasst; ergänzt ISO 9001, ersetzt die Labornorm nicht. Für einen Kleinbetrieb Nachschlagewerk, keine Pflicht | wahrscheinlich (Normenverzeichnis) | kein eigener Umfang |
| ISO/IEC 17025, Akkreditierung | Norm für Kalibrierlabore. Ein akkreditiertes Labor (in Deutschland durch die DAkkS) weist Rückführung und Messunsicherheit unter Aufsicht nach. Eine **Werkskalibrierung** behauptet die Rückführung ohne diese Aufsicht; ob sie als Nachweis genügt, beantworten Anbieter gegensätzlich, es entscheidet der Kunde oder Auditor | gesichert für den Unterschied; Praxisregel „Normale akkreditiert, Gebrauchsmittel dagegen im Haus“ wahrscheinlich | Weg je Prüfmittel wählbar; an jedem Vorgang steht die Art des Nachweises |
| VDI/VDE/DGQ 2618 | Richtlinienreihe mit Prüfanweisungen je Bauart (Messschieber, Messschrauben, Messuhren, Lehren). Übliche Vorlage für die interne Kalibrierung | gesichert (Herausgeber, Softwareverzeichnis) | Vorlagen je Typ verweisen auf das Blatt; kein Text daraus im System |
| Entscheidungsregel | Wer Konformität bescheinigt, muss die Regel nennen. Üblich: einfache Akzeptanz (Abweichung ≤ Grenze) oder Schutzband (Grenze minus Messunsicherheit); dazwischen ist das Urteil nicht eindeutig | wahrscheinlich (Richtlinie einer Akkreditierungsstelle, Institut der Unfallversicherung) | Regel je Mandant und Plan, Abschnitt 6.2 |
| MSA, VDA 5 | Gefordert im Automobilbereich (IATF 16949), nicht in ISO 9001. Lohnt erst bei Kundenforderung oder Serienmerkmalen mit enger Toleranz | wahrscheinlich für die Forderung; „ab wann“ ist Einschätzung (unsicher) | bewusst weggelassen |
| Eichpflicht Waagen | Eichpflichtig ist die Waage, deren Messwert die Abrechnung bestimmt, auch die Kontrollwägung, von der die Annahme einer Lieferung abhängt. Regelfrist zwei Jahre. Verantwortlich ist der Verwender | gesichert (Mess- und Eichgesetz, Mess- und Eichverordnung § 34, Merkblatt einer Landesbehörde) | Kennzeichen „geeicht bis“ |
| Waage nur im Betrieb | Einwiegen, Zählen, Prozesskontrolle ohne Preisbezug sind nicht eichpflichtig | wahrscheinlich (Systematik des Gesetzes; nicht ausdrücklich belegt, bei der Eichbehörde erfragen) | Kalibrieren genügt. F9 hilft: Gewicht wird gerechnet, nicht gewogen |

Fundstellen der Anbieterseiten liegen im internen Projektordner (S5, S10).

## 3 Welche Prüfmittel der Betrieb braucht

Intervalle sind **Richtwerte** ohne Normgrundlage (unsicher; Erfahrungswerte, B6: im System als Richtwert gekennzeichnet und übersteuerbar). „Extern“ heißt Labor, „intern“ heißt im Haus gegen eigene, extern kalibrierte Normale.

| Prüfmittel | Bereich | Üblicher Weg | Richtwert | Vor Einsatz prüfen |
|---|---|---|---|---|
| Messschieber, Tiefenmaß | alle | intern gegen Endmaße | 12 Monate | Messflächen sauber, Null, Lichtspalt |
| Bügelmessschraube | Drehen, Fräsen | intern gegen Endmaße | 12 | Null bzw. Einstellmaß |
| Innenmessgerät (Dreipunkt, Innenfeinmess) | Drehen, Fräsen | intern gegen Einstellring | 12 | vor jeder Messreihe am Ring einstellen |
| Messuhr, Fühlhebel | Drehen, Fräsen, Hobel | extern oder intern mit Prüfgerät | 12 | Leichtgang, Wiederholung |
| Gewinde- und Grenzlehren | Drehen, Fräsen | extern; bei kleinen Größen oft Ersatz billiger | 12–24 oder nach Einsätzen | Sauberkeit, Beschädigung, Verschleiß |
| Endmaße, Einstellringe, Einstellmaße (Normale) | Messraum | extern, akkreditiert | 24–48 | Sichtprüfung, Temperatur |
| Höhenmessgerät | Messraum, Fräsen | extern, oft vor Ort | 12 | Einmessen am Einstellnormal |
| Koordinatenmessgerät | Messraum | extern vor Ort durch Fachdienst | 12 | Zwischenprüfung mit Prüfkörper (wöchentlich), Taster einmessen |
| Rauheitsmessgerät | Zerspanung | extern; Raunormal extern | 12 | Messung am Raunormal |
| Härteprüfgerät (Metall; Shore für Kunststoff) | Wareneingang, Kunststoff | extern | 12 | Vergleichsplatte bzw. Prüfblock |
| Schichtdickenmessgerät | Pulver | extern; Folien sind Normale | 12 | Null auf dem unbeschichteten Grundwerkstoff, Kontrolle mit Folie |
| Glanzmessgerät | Pulver | Kalibrierstandard extern oder ersetzen | 12 | Abgleich am Standard |
| Schweißnahtlehre, Radien- und Fühlerlehre, Winkel | Schweißen, Blech | intern, Sicht- und Vergleichsprüfung | 24 oder Hilfsmittel | Beschädigung |
| Waage (Einwiegen, Zählen) | Pressen, Spritzguss, Pulver, Versand | intern mit Prüfgewichten; Gewichte extern (24–48) | 12 | Libelle, Null, Kontrollgewicht |
| Temperatur an Presse und Ofen (Fühler, Regler), Messfahrt im Ofen | Pressen, Pulver | Vergleich mit extern kalibriertem Referenzthermometer | 12; Messfahrt 6 | Plausibilität der Anzeige |
| Druckanzeige der Presse | Pressen | extern oder Vergleich | 12–24 | – |
| Drehmomentschlüssel | Montage, Spannmittel | extern | 12 oder 5.000 Auslösungen (wahrscheinlich, Norm für Drehmomentwerkzeuge) | nach Lagerung einige Male auslösen |
| Dickenmessung Kunststoff (Messschraube mit Tellern, Ultraschall) | Platten, Hobel, Säge | intern gegen Endmaße oder Stufenkeil | 12 | Null; Teil auf Raumtemperatur |
| Maßband, Stahlmaßstab | alle | keine | Hilfsmittel | lesbar, unbeschädigt |

Drei Klassen steuern den Aufwand: **Normal** (nur zum Kalibrieren, nie in der Halle), **überwachtes Prüfmittel** (Frist, Sperre), **Hilfsmittel** (ohne Frist, gekennzeichnet „nicht für Abnahme“). Fest verbaute Messketten (Presse, Ofen) sind Prüfmittel mit Standort Arbeitsplatz.

## 4 Datenmodell

Schema `pruefmittel`, alle Tabellen mandanteneigen und protokolliert, Maße und Abweichungen `decimal` mit Einheit (F7, F8).

| Objekt | Inhalt |
|---|---|
| **Prüfmitteltyp** (Vorlage, `OPM1`) | Bezeichnung, Messgröße, Klasse, Vorgabe für Weg, Intervall, Fehlergrenze, Messpunkte, Text „vor Einsatz prüfen“, Verweis auf das Richtlinienblatt. Mitgelieferte Typen sind Richtwerte (B6) |
| **Prüfmittel** | Nummer (`PM-NNNNN`, unveränderlich), Bezeichnung, Typ, Klasse, Hersteller und Modell (Text), Seriennummer, Messbereich von–bis mit Einheit, Auflösung, Fehlergrenze (fest oder `a + b · L`), Status (ungeprüft, frei, gesperrt mit Grund, außer Haus, verloren, ausgemustert), fester Standort (Lagerort oder Arbeitsplatznummer), Eigentum (eigen, Kunde, Mitarbeiter), Anschaffung (Datum, Wert unter Feldrecht), Einschränkung (z. B. „nur 0–100 mm“), Kennzeichnungsart, Dokumentverweise. Abgeleitet: fällig am, Fristzustand, einsetzbar, wer es gerade hat |
| **Kalibrierplan** (am Prüfmittel, aus dem Typ vorbelegt) | Weg (extern akkreditiert, extern Werk, intern, nur Zwischenprüfung, keine), Intervall in Monaten, wahlweise Zähler, Vorlauf, Entscheidungsregel, Messpunkte (Soll, Grenze), geforderte Normale, Umgebungsvorgabe, Labor (Partnernummer) |
| **Kalibriervorgang** (`KV-JJJJ-NNNNN`) | Art (Erstprüfung, Regel, außerplanmäßig, Zwischenprüfung), Weg, Datum, Prüfer oder Labor mit Zeugnisnummer und Art des Nachweises, Umgebung (Temperatur, Feuchte), verwendete Normale mit deren Zeugnis, Messunsicherheit, **Messpunkte** (Soll, Ist vorgefunden, Ist hinterlassen, Abweichung, Grenze, Auslastung in %, Urteil), Gesamturteil **vorgefunden** und **hinterlassen**, Maßnahme (frei, justiert, eingeschränkt, repariert, ausgemustert), Kosten (Feldrecht), Zeugnis als Dokumentverweis (F2), nächste Fälligkeit. Nach dem Abschluss unveränderlich; Korrektur nur durch Storno mit Grund |
| **Ausgabe** (Journal) | Prüfmittel, an Person oder Arbeitsplatz, von, bis, Zustand bei Rückgabe |
| **Meldung** | Sturz, Beschädigung, Auffälligkeit, Verlust: Zeit, wer, Text, Foto (DMS); sperrt |
| **Sendung** (`PS-JJJJ-NNNNN`) | Labor, Positionen (Prüfmittel, gewünschte Leistung), Status, Versand- und Rücktermin, Kosten |
| **Rückwirkungsprüfung** (`RP-JJJJ-NNNNN`) | Auslöser, Zeitraum, größte Abweichung, Treffer als Stand von damals, Entscheidung je Treffer und gesamt, wer, wann |

Der **Verlauf** eines Prüfmittels ist die zeitliche Sicht auf Vorgänge, Ausgaben, Meldungen, Sendungen und das Änderungsprotokoll; keine eigene Tabelle. Ein Satz (Endmaßsatz, Lehrensatz) ist ein Prüfmittel mit Messpunkten je Stück.

## 5 Abläufe

Werkerseiten folgen B13 (große Ziele, Hauptweg nur mit Scanner). Ein Scan zählt nicht als Klick.

**5.1 Neuanschaffung (`PM01`).** Typ wählen → Messbereich, Auflösung, Fehlergrenze, Plan sind vorbelegt; Seriennummer tippen; mitgeliefertes Zeugnis hineinziehen → **Sichern** druckt das Etikett. Status „ungeprüft“, bis eine Erstprüfung abgeschlossen ist: Zeugnis des Herstellers bewerten (extern) oder Eingangskalibrierung (intern). 3 Klicks plus Seriennummer.

**5.2 Interne Kalibrierung am Tablet (`PM11`).**
1. Prüfmittel scannen → Messprotokoll mit den Messpunkten des Plans, Hinweis zur Vorbereitung (reinigen, temperieren).
2. Normale scannen. Ein gesperrtes oder überfälliges Normal wird abgewiesen; das Zeugnis des Normals steht damit am Vorgang (Rückführung).
3. Temperatur eintippen; außerhalb der Vorgabe warnt die Seite.
4. Je Messpunkt das Ist eintippen (Ziffernblock, Eingabetaste springt weiter). Abweichung, Auslastung und Urteil erscheinen sofort.
5. Bei „nicht bestanden“: **Justiert** → zweite Spalte „hinterlassen“ wird gemessen. Die Werte „vorgefunden“ bleiben. Gibt ein Meister Durchgefallenes zur Bewertung, ist das Prüfmittel gesperrt, bis der Prüfmittelbeauftragte die Kalibrierung als bestanden abschließt oder storniert. Wer Durchgefallenes verwirft, entscheidet, ob es gesperrt wird: Vorgabe ja, sonst mit Grund.
6. **Abschließen** → Gesamturteil, nächste Fälligkeit, Etikett. Bei „vorgefunden nicht bestanden“ entsteht die Rückwirkungsprüfung (Abschnitt 6).

Zwei Klicks plus je Messpunkt eine Zahl. Das Protokoll ist der Nachweis, kein Papier.

**5.3 Externer Versand (`PM31`).**
1. Fälligkeitsliste (`PM05`) nach Labor filtern, Zeilen ankreuzen → **Sendung anlegen**. Vorschlag: alles, was bis zum Rücktermin fällig wird.
2. **Begleitschein drucken** (F1: außer Haus erlaubt): Nummer, Bezeichnung, Seriennummer, gewünschte Leistung (akkreditiert oder Werk, mit oder ohne Justage, Messpunkte), Code. **Versendet** setzt die Positionen auf „außer Haus“.
3. Rücklauf: Prüfmittel scannen → Position „zurück“. Zeugnis hineinziehen; das DMS liest Zeugnis- und Seriennummer aus und ordnet zu, sonst wählt der Mensch (Stufe „vorschlagen und bestätigen“, F16).
4. **Ergebnis bewerten:** Urteil vorgefunden und hinterlassen, größte Abweichung, Messunsicherheit, nächste Fälligkeit (vorbelegt). Die Bewertung ist Pflicht: Ein Zeugnis ohne Blick auf die Werte ist kein Nachweis.
5. Kosten je Sendung, verteilt auf die Positionen. Bis `einkauf` gebaut ist, ohne Bestellung.

Bleibt der Rücklauf aus, entsteht eine Aufgabe. Ersatzbedarf sieht man vorher: Die Sendung zeigt, welche Arbeitsplätze ohne Prüfmittel bleiben.

**5.4 Ausgabe und Rückgabe (`PM21`).** Ausweis oder Arbeitsplatz scannen, Prüfmittel scannen → ausgegeben, 0 Klicks. Abgewiesen wird: gesperrt, überfällig, ungeprüft, Normal. Rückgabe: scannen → **In Ordnung** oder **Auffällig** (legt eine Meldung an). Fest zugeordnete Prüfmittel (Standort = Arbeitsplatz) brauchen keine Ausgabe.

**5.5 Sturz, Beschädigung, Verlust.** Jeder darf melden: Prüfmittel scannen → **Sperren** → Grund antippen (heruntergefallen, beschädigt, Anzeige unplausibel, verloren). Status „gesperrt“, Aufgabe an den Prüfmittelbeauftragten, Zeitpunkt begrenzt später den Zeitraum der Rückwirkung. Aufheben nur nach einer außerplanmäßigen Kalibrierung. „Verloren“ sperrt und fragt nach vier Wochen: ausmustern?

**5.6 Intervall aus dem Verlauf.** Nach jedem Abschluss rechnet das System einen Vorschlag (Abschnitt 6.3) und zeigt ihn mit Begründung; der Beauftragte bestätigt oder verwirft. Nie selbsttätig (F16).

**5.7 Frist.** Die Aufgabe „Kalibrierung veranlassen“ entsteht im Vorlauf über den Fristenwächter und erledigt sich mit dem Abschluss. Überfällig heißt nicht einsetzbar.

## 6 Bewertung und „nicht bestanden“

### 6.1 Was `fertigung` und `qualitaet` festhalten

Der Werker soll keinen zusätzlichen Klick haben. Deshalb drei Genauigkeiten, die nacheinander entstehen:

| Stufe der Zuordnung | Woher | Aufwand am Gerät | Treffer heißt |
|---|---|---|---|
| **möglich** | Das Prüfmittel war im Zeitraum an Arbeitsplatz oder Person ausgegeben, und dort wurde ein Arbeitsgang gemeldet | keiner: Arbeitsplatz, Person und Zeit stehen in der Rückmeldung, die Ausgabe im Journal | Auftrag lief über diesen Platz |
| **wahrscheinlich** | Zusätzlich verlangt der Arbeitsgang eine Prüfung (Selbstprüfung, Erstteil) mit einem Prüfmittel dieses Typs | keiner; der Typ steht im Arbeitsplan | dort wurde mit so einem Mittel geprüft |
| **sicher** | Am Messwert oder an der Prüfung steht die Nummer des Prüfmittels | ein Scan je Prüfung, oder nichts, wenn das Messmittel den Wert per Funk mit seiner Kennung liefert | genau diese Messwerte |

`fertigung` muss dafür nichts Neues speichern; `qualitaet` speichert später die Prüfmittelnummer je Messwert. Beide beantworten die Frage über den Erweiterungspunkt `IPruefmittelverwendung` (wie `IIndexverwendung` beim Zeichnungsindex): Eingabe sind Prüfmittel, Typ und die Abschnitte „von–bis bei Arbeitsplatz oder Person“, Antwort je Treffer Auftrag, Arbeitsgang, Artikel und Index, Zeit, Stufe und, falls vorhanden, Merkmal mit Toleranz und Messwert.

### 6.2 Rückwirkungsprüfung (`PM41`)

1. **Auslöser:** Gesamturteil „vorgefunden nicht bestanden“ oder eine Meldung mit späterem Befund. Das Prüfmittel ist gesperrt.
2. **Zeitraum:** vom letzten Vorgang mit „vorgefunden bestanden“ (oder vom gemeldeten Sturz) bis zur Sperre. Ohne früheren Vorgang ab der Anschaffung.
3. **Treffer holen** über den Erweiterungspunkt und als Stand von damals einfrieren (R5). Stufe und Abweichung stehen an jeder Zeile.
4. **Vorbewertung:** Liegt ein Messwert vor, rechnet das System den berichtigten Wert (Anzeige minus Abweichung) gegen die Toleranz und schlägt „unkritisch“ oder „betroffen“ vor. Ohne Messwert bleibt die Zeile offen.
5. **Entscheidung je Zeile:** unkritisch (mit Begründung), nachmessen (Ware noch im Haus), Kunde informieren, sperren. Sammelentscheidung für markierte Zeilen. Folgeschritte laufen als Vorgang am Auftrag (F14).
6. **Abschluss** mit Gesamtbegründung durch eine Person mit eigenem Recht. Erst dann darf das Prüfmittel wieder frei werden. Der Vorgang bleibt als Nachweis; eine leere Trefferliste ist ebenfalls ein Ergebnis.

### 6.3 Rechenregeln (Q5: jede mit handgerechnetem Referenzwert)

- Abweichung `A = Ist − Soll`. Fehlergrenze `G` fest oder `G = a + b · L`. Auslastung `|A| / G`.
- **Einfache Akzeptanz** (Vorgabe): bestanden, wenn `|A| ≤ G`; die Grenze selbst zählt als bestanden. Voraussetzung: Messunsicherheit der Kalibrierung `U ≤ G / 3`, sonst Hinweis „Normal zu ungenau“.
- **Schutzband** (wählbar): bestanden, wenn `|A| ≤ G − U`; nicht bestanden, wenn `|A| > G`; dazwischen „nicht eindeutig“, das als nicht bestanden gilt, bis der Beauftragte mit Begründung anders entscheidet.
- Gesamturteil = schlechtestes Urteil der Messpunkte, getrennt für vorgefunden und hinterlassen.
- Fälligkeit = Kalibrierdatum + Intervall in Monaten, auf das Monatsende gelegt (Frage 3).
- Intervallvorschlag: drei Vorgänge in Folge mit Auslastung vorgefunden ≤ 50 % → Intervall × 1,5; ein Vorgang über 80 % → nicht verlängern; nicht bestanden oder Meldung → halbieren. Grenzen je Typ (z. B. 3 bis 24 Monate).

| Nr | Fall | Rechnung | Ergebnis |
|---|---|---|---|
| 1 | Messschieber, G = 0,03 mm, U = 0,01 mm, Endmaß 100,00, Ist 100,03 | A = +0,03; Auslastung 100 % | einfache Akzeptanz: bestanden mit Hinweis „Grenze erreicht“. Schutzband: 0,03 > 0,02 → nicht eindeutig. Ist 100,04 → in beiden Regeln nicht bestanden |
| 2 | Messschraube 25–50, G = 0,004 mm; vorgefunden 25,001 / 40,003 / 50,005 bei Soll 25 / 40 / 50; nach Justage 24,999 / 40,001 / 50,002 | Auslastung 25 % / 75 % / 125 %; danach 25 % / 25 % / 50 % | vorgefunden **nicht bestanden**, hinterlassen bestanden → frei erst nach Rückwirkungsprüfung mit Abweichung +0,005 |
| 3 | Rückwirkung zu Fall 2: Welle Ø 50 h7 (49,975 bis 50,000) | berichtigt = Anzeige − 0,005. Anzeige 49,990 → 49,985; Anzeige 49,978 → 49,973 | erster Wert unkritisch, zweiter **betroffen** (unter 49,975). Schwelle: jede Anzeige unter 49,980 |
| 4 | Dezimalrechnung: Soll 1,00, Ist 1,03, G = 0,03 | A = 0,03 genau | bestanden. Mit Gleitkommazahlen käme 0,030000000000000027 heraus und der Fall fiele fälschlich durch (F8) |
| 5 | Grenze mit Längenanteil: G = 0,02 + 0,00005 · L, L = 300 mm | G = 0,035 | A = 0,03 bestanden, A = 0,04 nicht bestanden |
| 6 | Fälligkeit: kalibriert 15.01.2027, 12 Monate, Vorlauf 30 Tage | 15.01.2028 → Monatsende 31.01.2028 | bald fällig ab 01.01.2028, überfällig ab 01.02.2028. 29.02.2028 + 12 Monate → 28.02.2029 |
| 7 | Intervall 12 Monate, Auslastungen 30 %, 40 %, 25 % | alle ≤ 50 % | Vorschlag 18 Monate; mit einem Wert 85 % kein Vorschlag |

## 7 Kennzeichnung

- **Fest am Prüfmittel:** Nummer im Klartext und 2D-Code. Dauerhaft durch Lasergravur (eigener Laser) oder Polyesteretikett; die Nummer ändert sich nie.
- **Termin:** kleines Etikett „nächste Kalibrierung MM/JJ“, gedruckt beim Abschluss auf dem vorhandenen Etikettendrucker. Wegen der Monatsende-Regel stimmt der Aufdruck genau mit dem System überein. Gesperrt: rotes Etikett „gesperrt“. Hilfsmittel: „nicht für Abnahme“.
- **Zu klein oder ungeeignet** (Lehrdorn, Endmaß, Messeinsatz, ölige Messflächen): Nummer graviert oder als Anhänger, Code und Termin auf Etui, Kassette oder Fach. Der Scan des Etuis gilt; ein Satz ist ein Prüfmittel.
- **Wahrheit ist das System:** Der Scan zeigt den Status in Ampelfarbe und groß. Das Etikett hilft dem Blick, ersetzt die Prüfung beim Ausgeben nicht.
- **F1:** Der Wortlaut erlaubt gedruckte Kennzeichnung von „Material und Ware“. Etiketten an Prüfmitteln tragen nur Angaben aus dem System, sind aber nicht genannt. **Vorschlag an den Inhaber:** F1 um „Betriebs- und Prüfmittel“ ergänzen. Bis dahin gilt dieser Abschnitt als begründete Auslegung.
- Ob ein Auditor den Status nur per Scan gelten lässt, ist nicht belegt (unsicher); das Terminetikett vermeidet die Frage.

## 8 Architektur

### 8.1 Alternativen

| Lösung | Dafür | Dagegen |
|---|---|---|
| A: Ausbau in `ressourcen` | nichts umziehen; Auskunft vorhanden | Stammdatenmodul bekäme Vorgänge mit Messwerten, Sendungen und Entscheidungen (R4 dem Sinn nach); das Betriebsmittel müsste Felder tragen, die für Formen und Gehänge sinnlos sind; Prüfmittel bleiben eine Art unter sechs und fallen nicht auf |
| B: in `instandhaltung` (heute dort „Kalibrierung“) | Fristen und Pläne an einem Ort | steht in der Kette hinter `fertigung`, also kann `fertigung` beim Scan nicht fragen, ob ein Prüfmittel einsetzbar ist; spät in der Baureihenfolge; Wartung einer Maschine und Kalibrierung mit Messwerten und Rückwirkung sind verschiedene Fachlichkeit |
| C: in `qualitaet` | so schneiden es CAQ-Systeme | kommt als Letztes und ist groß; Prüfmittel braucht man ab dem ersten Messschieber; gleiche Kettenfrage wie B |
| **D: eigenes Modul `pruefmittel`** | klein, früh baubar, klar sichtbar (eigene Kachelgruppe, T-Codes, Rechte), eine führende Stelle (F15) | ein Modul mehr; Umzug der vorhandenen Prüfmittel |

### 8.2 Empfehlung: D, in Schicht 2

**Entschieden am 28.12.2026 (Stufen 1 bis 3 gebaut):** neues Modul `pruefmittel` in Schicht 2 neben `ressourcen`. Es besitzt Prüfmittel, Typ, Plan, Kalibriervorgang, Ausgabe, Meldung, Sendung und Rückwirkungsprüfung. Eigene Nachweise in einem Stammdatenmodul gibt es bereits (Charge und Zeugnis in `material`). Belege anderer Module kennt es nicht; „wo verwendet?“ beantworten `fertigung` und `qualitaet` über den Erweiterungspunkt (R3, R4). Damit kann jedes Modul darüber fragen, ob ein Prüfmittel einsetzbar ist. Folgen für das Zielmodell: Die Art „Prüfmittel“ verlässt das Betriebsmittel; in `instandhaltung` entfällt „Kalibrierung“, Prüffristen prüfpflichtiger Arbeitsmittel bleiben dort; `qualitaet` nutzt `pruefmittel` statt eigener Prüfmitteldaten.

| Teil | Inhalt |
|---|---|
| Nutzt | `ressourcen` (Arbeitsplatz als Standort), `partner` (Labor), später `personal`; `dms`, `druck`, `vorgang`; alles optional außer Kern (T4) |
| Auskunft | `IPruefmittelAuskunft`: lesen nach Nummer, je Arbeitsplatz, je Person; einsetzbar am Stichtag mit Grund; Messbereich, Auflösung, Fehlergrenze für die spätere Eignungsprüfung |
| Kommando | `IPruefmittelsperre`: sperren mit Grund und Bezug, idempotent (für Störknopf und Prüfauftrag) |
| Erweiterungspunkt | `IPruefmittelverwendung`, implementiert von `fertigung` und `qualitaet` |
| Ereignisse | `pruefmittel.pruefmittel.gesperrt`, `.freigegeben`, `pruefmittel.kalibrierung.abgeschlossen` (mit Urteil vorgefunden), `pruefmittel.rueckwirkung.entschieden` |
| Vorgangstypen | `pruefmittel.kalibrierung.faellig`, `pruefmittel.sendung.ueberfaellig`, `pruefmittel.meldung.pruefen`, `pruefmittel.rueckwirkung.entscheiden` |
| Nummernkreise | Prüfmittel, Kalibriervorgang, Sendung, Rückwirkungsprüfung |
| T-Codes | `PM01`/`PM02`/`PM03` Prüfmittel, `PM05` Liste und Fälligkeit, `PM11` kalibrieren, `PM13` Vorgang anzeigen, `PM21` Ausgabe und Rückgabe, `PM31` Sendung, `PM41` Rückwirkungsprüfung, `OPM1` Typen und Einstellungen |

| Recht | Inhalt | Werker | Meister | AV | Prüfmittelbeauftragter |
|---|---|---|---|---|---|
| `pruefmittel.pruefmittel.sehen` (AmTerminal) | Stamm, Status, Verlauf | x | x | x | x |
| `pruefmittel.pruefmittel.anlegen` / `.aendern` | `PM01`, `PM02`, Plan, Intervall | | | x | x |
| `pruefmittel.pruefmittel.sperren` (AmTerminal) | Meldung und Sperre | x | x | x | x |
| `pruefmittel.pruefmittel.freigeben` | Sperre aufheben | | | | x |
| `pruefmittel.ausgabe.buchen` (AmTerminal) | Ausgabe, Rückgabe | x | x | x | x |
| `pruefmittel.kalibrierung.erfassen` / `.abschliessen` | Messprotokoll / Urteil und Bewertung des Zeugnisses | | erfassen | erfassen | x |
| `pruefmittel.sendung.bearbeiten` | `PM31` | | | x | x |
| `pruefmittel.rueckwirkung.entscheiden` | `PM41` | | | | x |
| `pruefmittel.kosten.sehen` (Feldrecht) | Anschaffungswert, Kalibrierkosten | | | x | x |
| `pruefmittel.einstellung.aendern` | `OPM1` | | | | x |

„Prüfmittelbeauftragter“ ist eine neue mitgelieferte Rolle; im Kleinbetrieb trägt sie der Inhaber oder die Arbeitsvorbereitung zusätzlich. Wer kalibriert, darf sein eigenes Protokoll abschließen; die Rückwirkung entscheidet nie der Verursacher der Meldung allein (Vier-Augen-Regel als Einstellung, Vorgabe aus).

### 8.3 Umzug der vorhandenen Betriebsmittel

1. Release N: `pruefmittel` liest über `IBetriebsmittelAuskunft` alle Betriebsmittel der Art Prüfmittel und legt sie mit **derselben Nummer** an (F13; `BM-…` bleibt, neue heißen `PM-…`), Status, Standort, Eigentum und Frist übernommen, Klasse „überwacht“, ohne Typ und Messbereich. Idempotent, als Schritt beim Start. Kein SQL auf das fremde Schema (R7).
2. `ressourcen` nimmt die Art in `CF01` nicht mehr an, blendet übernommene Zeilen aus und verweist auf `PM03`. Die Erinnerung „Prüfung veranlassen“ gilt nur noch für Werkzeuge und Formen; offene Aufgaben zu Prüfmitteln erledigt der Fristenwächter, die neuen entstehen in `pruefmittel`.
3. Release N+1: `ressourcen` löscht die übernommenen Zeilen mit eigener Migration. Der Enum-Wert bleibt im Vertrag als veraltet stehen.
4. Fehlende Angaben zeigt `PM05` als Arbeitsliste „Stamm unvollständig“.

Da der Betrieb noch nicht läuft, betrifft der Umzug praktisch nur Demodaten.

## 9 Stufen, Aufwand, Einordnung

Aufwand als grobe Schätzung in Wellen (eine Welle = ein zusammenhängender Arbeitsblock mit Tests; unsicher).

| Stufe | Inhalt | Aufwand | Braucht |
|---|---|---|---|
| **1 Sichtbar und fristsicher** | Modul, Stamm mit Typ, Messbereich, Seriennummer, Klasse; Plan mit Weg und Intervall; Kalibriervorgang **nur als Kopf** (Datum, Weg, Urteil vorgefunden und hinterlassen, größte Abweichung, Zeugnis im DMS); Meldung und Sperre; Fälligkeitsliste, Aufgabe; Umzug; Etikett; `PM01`–`PM05`, `PM13`, `OPM1` | 1 Welle | `dms`, `vorgang`, `druck` (gebaut) |
| **2 Interne Kalibrierung** (gebaut) | Messpunkte, Normale mit Rückführung, Bewertung nach Regel, Messprotokoll am Tablet (`PM11`) | 1 Welle | Stufe 1 |
| **3 Ausgabe und Versand** (gebaut) | Ausgabe und Rückgabe per Scan (`PM21`), Sendung mit Begleitschein, Rücklauf, Kosten (`PM31`) | 1 Welle | Stufe 1; Scanner und Etikettendruck aus `fertigung` Paket 1–2 |
| **4 Rückwirkung** | `IPruefmittelverwendung`, `PM41`, Intervallvorschlag | ½ Welle, dazu ein kleiner Baustein in `fertigung` | `fertigung` Paket 1, besser Paket 5 |
| **5 Mit `qualitaet`** | Prüfmittel am Messwert, Eignungshinweis (Auflösung höchstens ein Zehntel der Toleranz), Messmittel mit Funk | mit `qualitaet` | `qualitaet` |

**Bewusst weggelassen** (Aufwand nur, wo Kunde oder Norm es verlangen, im Sinn von F12): Messsystemanalyse und Prüfprozesseignung, eigene Messunsicherheitsbilanzen (U wird eingetragen, nicht berechnet), statistische Auswertung, Verschleißzähler für Lehren, elektronische Unterschrift, Datenaustausch mit dem Labor, Kalibrierung fremder Prüfmittel als Dienstleistung. Die Klasse „Hilfsmittel“ ist der Schalter, der Überwachung dort ausspart, wo sie nichts bringt.

**Einordnung:** `auftrag` Paket 4 und Anfragemodul → `fertigung` Paket 1 → **`pruefmittel` Stufe 1** → `werkzeuge` Stufe 1 → `fertigung` Paket 2 → `werkzeuge` Stufe 2 → **`pruefmittel` Stufen 2 und 3** → `auftrag` Paket 5 → Ausbau `vorgang` → `qualitaet` Stufe 1 → `lager` → `einkauf` → übrige `fertigung` (Pakete 3 bis 5), damit **`pruefmittel` Stufe 4** (maßgeblich: [BACKLOG](../BACKLOG.md), „Jetzt, Danach, Später“). Begründung: Der Fertigungsauftrag ist die entschiedene Priorität und liefert Scanner, Etikett und Rolle Meister, die hier mitgenutzt werden. Stufe 1 hängt an nichts davon und berührt nur `ressourcen`; sie kann als eigener Zweig neben `fertigung` laufen. Sie sollte fertig sein, bevor die ersten Messmittel gekauft werden: Erfassen beim Kauf kostet eine Minute, Nacherfassen einer vollen Schublade einen Tag.

| Wer | Braucht |
|---|---|
| Kleinbetrieb ohne Zertifikat | keine allgemeine Pflicht außer dem Eichrecht und Zusagen an Kunden. Sinnvoll: Stufe 1 (Liste, Frist, Sperre, Zeugnis), Stufe 3 für Ordnung. Nutzen: keine Reklamation wegen eines verstellten Messschiebers |
| Mit ISO 9001 | zusätzlich nachweisbare Rückführung, erkennbarer Status, dokumentierte Bewertung und die Rückwirkungsprüfung: Stufen 2 und 4 |
| Automobil, Stahlbau mit Ausführungsklasse, Kundenforderung | Fähigkeitsnachweise bzw. besondere Nachweise; erst bei Bedarf |

## 10 Risiken und Prüffälle

| Risiko | Gegenmaßnahme |
|---|---|
| Fertigung steht wegen einer abgelaufenen Frist | 30 Tage Vorlauf mit Aufgabe und Eskalation; Sendung zeigt Ersatzbedarf; Übersteuern nur nach Frage 4 |
| Ausgabe wird nicht gebucht, die Zuordnung „möglich“ ist wertlos | feste Zuordnung zum Arbeitsplatz als Regelfall; Ausgabe nur für den Messraum |
| Rückwirkung liefert Hunderte Zeilen „möglich“ | Stufen sichtbar, Filter, Sammelentscheidung; mit `qualitaet` wird es genau |
| Zeugnis wird abgelegt, aber nie gelesen | Bewertung ist Pflichtschritt mit größter Abweichung |
| Richtwerte wirken wie Vorschrift | Kennzeichnung als Richtwert (B6), Herkunft sichtbar |
| Normforderung falsch eingeschätzt | Regel und Weg sind Einstellungen; Abschnitt 2 vor einem Audit abgleichen |
| Etikett löst sich in Öl | Gravur für die Nummer; Etikett nur für den Termin |

**Prüffälle** (zusätzlich zu den Rechenbeispielen 1 bis 7 als Referenztests und Eigenschaftstests: Urteil ändert sich nie bei Vorzeichenwechsel von A; größeres `|A|` wird nie besser):
- Überfälliges, gesperrtes, ungeprüftes Prüfmittel und Normal → Ausgabe abgewiesen mit Grund in Klartext.
- Überfälliges Normal in `PM11` → abgewiesen; Vorgang ohne Normal nicht abschließbar.
- Abschluss „vorgefunden nicht bestanden“ → Sperre bleibt, Rückwirkungsprüfung entsteht genau einmal (idempotent).
- Zeitraum der Rückwirkung endet an der Sperre und beginnt am letzten guten Vorgang bzw. am gemeldeten Sturz.
- Ohne `fertigung` installiert (T4): Rückwirkungsprüfung mit leerer Liste und Hinweis.
- Abgeschlossener Vorgang nicht änderbar; Storno mit Grund, Fälligkeit rechnet zurück.
- Umzug zweimal gestartet → keine Doppelten; Nummer unverändert.
- Werker sieht keine Kosten (generischer Feldrechtstest); Mandantentrennung; Konflikt bei gleichzeitiger Änderung (B9).
- Etikett trägt nur Felder aus dem System (F1).

## 11 Fragen an den Inhaber

**Entschieden am 28.12.2026: alle sechs nach Empfehlung; Leitplanke F1 ist um Etiketten an Betriebs- und Prüfmitteln ergänzt.**

1. **Eigenes Modul `pruefmittel` statt Ausbau der Betriebsmittel?** Empfehlung: ja (Abschnitt 8). Nur so fallen Prüfmittel auf, und `fertigung` kann sie beim Scan prüfen; der Umzug ist jetzt noch billig.
2. **Was wird im Haus kalibriert?** Empfehlung: Normale (Endmaßsatz, Einstellringe, Prüfgewichte, Referenzthermometer) extern und akkreditiert; Handmessmittel und Waagen im Haus dagegen; Koordinatenmessgerät, Lehren, Härte, Rauheit, Drehmoment extern. Das spart Kosten und Ausfallzeit und hält die Rückführung sauber.
3. **Fälligkeit taggenau oder zum Monatsende?** Empfehlung: Monatsende. Das Etikett „MM/JJ“ stimmt dann genau, und Sendungen lassen sich monatsweise bündeln.
4. **Überfällig: hart gesperrt oder übersteuerbar?** Empfehlung: gesperrt wie heute, übersteuerbar durch Meister oder Beauftragten mit Grund und höchstens 14 Tage; die Übersteuerung steht im Verlauf und zählt in der Rückwirkung als Risiko. Ohne Ventil wird die Regel in der Halle umgangen.
5. **Eigene Messmittel der Mitarbeiter und Hilfsmittel ohne Überwachung?** Empfehlung: Hilfsmittel zulassen, gekennzeichnet „nicht für Abnahme“; private Messmittel nur, wenn sie aufgenommen und überwacht sind.
6. **Sind ISO 9001, Kunden aus dem Automobilbereich oder Abrechnung nach Gewicht absehbar?** Empfehlung: so bauen, dass ISO 9001 erfüllbar ist (Stufen 1 bis 4), Fähigkeitsnachweise weglassen, nie nach gewogenem Gewicht abrechnen (F9), dann braucht es keine geeichte Waage.

**Vorschläge zu den Leitplanken** (nicht umgesetzt): F1 um Kennzeichnung von Betriebs- und Prüfmitteln ergänzen; neue Regel „Geprüft wird nur mit einem Prüfmittel, das das System als einsetzbar zeigt; überwacht wird nur, was für eine Abnahme benutzt wird“.
