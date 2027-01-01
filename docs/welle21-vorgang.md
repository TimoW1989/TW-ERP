# Welle 21: Rückfragen und Entscheidungen zwischen Abteilungen

Ausbau des Moduls `vorgang` nach [Konzept Vorgangskommunikation](konzepte/vorgangskommunikation.md), kleinste nützliche Stufe.
**Ziel:** Was heute per Zuruf oder Zettel läuft, steht am Objekt, hat einen Zuständigen und eine Frist, und die Antwort kommt von selbst zurück.

## Abläufe und Klicks

| Ablauf | Schritte | Klicks |
|---|---|---|
| Fragen (Büro) | Am Objekt in der Karte „Rückfragen“ den Typ antippen, Text, „Senden“ | 2 und der Text |
| Fragen (Anfrageposition, KA22) | „Befehle“, „Technische Klärung …“, Text, Strg+Enter; mit der Maus ein Klick mehr auf „Senden“ | 2 und der Text |
| Fragen (Werkstatt, CO11) | „Frage“, Text wenn nötig, Stichwort antippen (sendet) | 2 |
| Übernehmen | „Ich kümmere mich“ | 1 |
| Antworten | Text, „Antworten“ | 1 und der Text |
| Entscheiden | Option antippen; Datum ist mit dem Wunsch vorbelegt | 1 |
| Nachfragen | Text, „Nachfragen“ | 1 und der Text |
| Antwort lesen | Aufgabe oder Objekt öffnen, fertig | 0 |
| Zugesagten Termin übernehmen | am Auftrag „Übernehmen“, prüfen, wie bisher zusagen oder ändern | 2 |
| Aufgabe von Hand | SBWP oder Objekt: „Aufgabe anlegen“, Text, „Anlegen“ | 2 und der Text |
| Abwesenheit | SBWP: „Abwesenheit“, Zeitraum und Vertreter, „Eintragen“ | 2 und die Angaben |

Die Klicks beim Fragen und Entscheiden zählt `e2e/rueckfragen.spec.ts`.

## Typen

Die Typen gehören den Modulen und stehen in deren Manifest (`Vorgangstyp` mit `Rueckfrage`). Rolle, Frist und Eskalation sind wie bei allen Aufgaben in SM36 änderbar.

| Typ | Am Objekt | Geht an | Frist | Antwort |
|---|---|---|---|---|
| Technische Klärung | Anfrageposition, Kalkulation | Arbeitsvorbereitung | 8 h | Text |
| Technische Klärung | Angebot | Kalkulator | 8 h | Text |
| Termin vorziehen (mit Wunschtermin) | Auftrag | Arbeitsvorbereitung | 4 h | zugesagt, Gegenvorschlag (beide mit Datum), abgelehnt |
| Kundenwunsch | Auftrag | Arbeitsvorbereitung | 8 h | geht, geht nicht |
| Rückfrage zur Zeichnung | Fertigungsauftrag | Vertrieb | 8 h | Text |
| Verzögerung melden (mit neuem Termin) | Fertigungsauftrag | Vertrieb | 4 h | Kunde ist informiert, Termin muss bleiben |
| Frage aus der Werkstatt | Fertigungsauftrag, CO11 | Arbeitsvorbereitung, Meister zur Kenntnis | 2 h | Text |

Empfänger ist immer eine Rolle; wer eine Person wählt, macht sie zuständig, ihre Rolle bleibt dahinter. So bleibt bei Urlaub und Krankheit nichts liegen.

**Nicht doppelt gebaut:** Rückfrage der Kalkulation an den Vertrieb (KA23) und Klärungspunkt vor der Bestätigung (VA02) haben schon einen vollständigen Rückweg und ändern den Stand ihres Belegs; sie bleiben.
Ebenso Abweichung zur Bestellung, Nachfassen, Störung, Halt und Änderungsantrag.

## Datenmodell

Schema `vorgang`, Migration `Rueckfragen`, nur neue Tabellen und Spalten:

- **`rueckfrage`**: Nummer (`RF-2027-0001`), Typ, Objektschlüssel, Text, Datum, Absender, Status, Option und Datum der Entscheidung, Beteiligte, Version. `eingabe` ist die Kennung des Browsers: doppelt gesendet zählt einmal.
- **`rueckfragebeitrag`**: Verlauf, nur anhängend: wer hat wann was geschrieben oder getan, mit derselben Sicherung gegen doppeltes Senden.
- **`rueckfragebeleg`**: Verweis auf Dokument und Version, keine Kopie (F2).
- **`vertretung`**: Person, Zeitraum, Vertreter.
- **`auftrag.terminvorschlag`** (Migrationen `Terminvorschlaege` und `TerminvorschlagHerkunft`): zugesagter Tag, ob es ein Gegenvorschlag ist, Stand, und der Änderungsantrag, in dem er steht.
- **`aufgabe`** bekommt `rueckfrage_id`, `persoenlich`, `bezug_modul`, `bezug_art`, `angelegt_von_id`.

Zuständig, Frist, Annehmen, Weitergeben, Zurückstellen und Eskalation führt weiter die Aufgabe; die Rückfrage wiederholt sie nicht. Zu einer Rückfrage gehören bis zu drei Aufgaben: beim Empfänger, beim Absender (Nachfrage
oder Antwort) und zur Kenntnis. Alles ändert sich in einer Transaktion.

**Status:** `Offen` → `Nachgefragt` → `Offen` … → `Beantwortet`; außerdem `Zurueckgezogen` und `Hinfaellig` (Objekt abgeschlossen, storniert oder gelöscht).

**Folgeaktion:** Entscheidungen veröffentlicht `vorgang` als `vorgang.rueckfrage.entschieden`. Das Modul Auftrag legt daraus einen Terminvorschlag an (`auftrag.terminvorschlag`). Gültig wird er erst durch einen Menschen mit Recht,
mit der Nummer der Rückfrage in Terminhistorie oder Änderungsgrund.

## Rechte

| Recht | Wer ab Werk |
|---|---|
| `vorgang.rueckfrage.sehen`, `vorgang.rueckfrage.stellen` (am Terminal) | Kalkulator, Arbeitsvorbereitung, Vertrieb, Vertriebsleitung, Meister, Werker |
| Antworten, entscheiden, übernehmen: `vorgang.aufgabe.bearbeiten` | wie bisher, nicht der Werker |
| „Termin vorziehen“ beantworten: dazu `auftrag.termin.zusagen` (Antwortrecht des Typs) | Arbeitsvorbereitung |
| Abwesenheit anderer eintragen: `vorgang.vertretung.pflegen` | Administrator |

Eine Rückfrage sieht nur, wer Absender, Empfänger, Beteiligter, deren Vertreter oder Leitung (`vorgang.alle.sehen`) ist **und** das Objekt sehen darf. Das gilt auch für Zeichen in Listen, Zähler und Einzelabruf; sonst 404.
Fragen aus der Werkstatt sieht außerdem die ganze Rolle des Fragenden, ohne etwas daran tun zu können: Die nächste Schicht braucht die Antwort.

## Entscheidungen

1. **Auf den Aufgaben aufgebaut statt daneben.** Frist nach Betriebskalender, Eskalation, Zähler und SBWP gibt es schon; ein zweiter Posteingang wäre die zweite Wahrheit.
2. **Zeichen in Listen mit einer Abfrage je Seite** (`/rueckfragen/offen` mit allen Nummern der Seite), nicht über die Listenendpunkte von vier Modulen. So bleiben die Module unabhängig, und die Rechte stehen an einer Stelle.
3. **Entscheiden mit einem Klick auf die Option.** Eine Auswahl mit „Sichern“ kostete einen Klick mehr; eine Ablehnung braucht einen Grund.
4. **Gelesen zählt nur für den Absender selbst.** Öffnet der Vertreter die Antwort, bleibt sie dem Abwesenden erhalten.
5. **Zugesagter Termin bleibt eine Aufgabe**, bis er am Auftrag übernommen oder verworfen ist; alle anderen Antworten sind mit dem Lesen erledigt.
6. **Meister zur Kenntnis:** eine Aufgabe ohne Eskalation, die mit dem Öffnen oder mit der Antwort verschwindet (Entscheidung des Inhabers, Konzept 8).
7. **Werker ohne SBWP:** Die Antwort steht auf der Auftragskarte in CO11, auch für die nächste Schicht.
8. **Abgeschlossene Objekte:** Der Fristenwächter fragt die besitzenden Module und schließt offene Rückfragen mit Grund; neue nimmt der Server dort nicht an.
9. **Vertreter erben keine Rechte.** Aufgaben an die Person erscheinen beim Vertreter nur, wenn er das Objekt selbst sehen darf; Vertretung wirkt nicht über zwei Ecken.
10. **Geliefert zählt als abgeschlossen.** An einem gelieferten Auftrag gibt es nichts mehr vorzuziehen; Reklamationen gehören zur Qualität.
11. **Als Anhang stehen nur Zeichnungen zur Wahl.** Belege des Auftrags enthalten Preise, und gefragt wird auch, wer keine sehen darf.
12. **Ein zugesagter Tag muss ein Arbeitstag sein.** Sonst scheiterte erst die Übernahme am Auftrag.
13. **Übernehmen füllt nur die Felder.** Vor der Bestätigung sind es die Zusagetermine, danach der Änderungsantrag. Ein Mensch prüft und sichert; erst damit gilt der Vorschlag als übernommen. Stimmt der Wunsch mit der
    Zusage überein, fragt der Antrag die Arbeitsvorbereitung nicht noch einmal. Bei mehreren Teillieferungen wählt der Mensch, welche gemeint ist.
    Übernommen ist der Vorschlag nur, wenn sein Tag wirklich gesichert ist; trägt jemand einen anderen ein, bleibt er offen.
14. **Anfrageposition im Fenster statt in einer Karte:** KA22 ist eine Tabelle; eine Karte je Zeile machte sie unlesbar.
15. **Die Frage aus der Werkstatt gibt es nur am Gerät.** Arbeitsgang und Zeichnung hängen von selbst daran; im Büro wäre sie ein Knopf zu viel.
16. **Bricht das Programm zwischen Übernahme und Rückmeldung ab,** bleibt die Aufgabe beim Fragenden offen; er schließt sie von Hand. Eine gemeinsame Transaktion über zwei Module gäbe es nur gegen die Leitplanken.

Aus der Abnahme:

17. **Entscheiden darf nur, wer die Folge verantwortet.** Weil die Zusage den Änderungsantrag ohne weitere Nachfrage trägt, verlangt der Typ dafür ein Recht (`Rueckfrageart.Antwortrecht`). Es gilt für den gewählten
    Empfänger, beim Weitergeben, für die Rolle in SM36, für die Eskalation und für Vertreter.
18. **Eine Zusage gilt für einen Antrag.** Ihre Nummer trägt keinen späteren. Verwirft jemand den Antrag, steht der Vorschlag wieder am Auftrag, denn die Arbeitsvorbereitung hat ihn nicht zurückgenommen.
19. **Ein Gegenvorschlag heißt am Auftrag auch so,** nicht „Zugesagt“.
20. **Nur Fragen, die am Objekt Sinn ergeben** (`IRueckfragenobjekt.UnpassendeAsync`): am Rahmen kein „Termin vorziehen“, Termine haben erst seine Abrufe; an Lageraufträgen ohne Kunden kein „Verzögerung melden“.
21. **Am abgeschlossenen Objekt** geht nur noch Zurückziehen. Auch eine beantwortete Rückfrage lässt sich dort nicht mehr mit einer Nachfrage öffnen, und eine verspätete Zusage wird kein Vorschlag.
22. **Der Meister, der selbst fragt,** bekommt keine Aufgabe „Zur Kenntnis“ zu seiner eigenen Frage.

## Nach dem Update

1. Nichts einzurichten: Typen, Fristen und Empfänger sind vorbelegt. Ändern lassen sie sich in SM36.
2. Selbst gebaute Rollen brauchen die Rechte „Rückfragen sehen“ und „Rückfragen stellen“ (PFCG). Die mitgelieferten haben sie schon.
3. Vor dem nächsten Urlaub: in SBWP unter „Abwesenheit“ den Vertreter eintragen.

## Offene Punkte mit Empfehlung

1. **Wer hat gefragt?** An einem Gerät mit gemeinsamer Anmeldung steht nur deren Name. Empfehlung: lösen, wenn Werker sich am Gerät ausweisen (Personalnummer oder Chip).
2. **RF-Nummer im Befehlsfeld** findet nichts; gesucht wird sie in SBWP. Empfehlung: mit dem nächsten Ausbau ergänzen, kleiner Aufwand.
3. **Vertreter ist selbst abwesend:** Die Aufgabe bleibt bei der Rolle dahinter sichtbar. Empfehlung: so lassen.
4. **Fristenübersicht der Leitung** zählt Rückfragen als Aufgaben mit, ohne eigene Auswertung je Typ. Empfehlung: erst nach einigen Wochen Nutzung entscheiden.
5. **Aufbewahrung** erledigter Aufgaben und Rückfragen ist nicht geregelt. Empfehlung: mit der Aufbewahrung im Betrieb festlegen.
6. **Nachfrage nach dem Schichtwechsel:** Mit eigener Anmeldung je Werker beantwortet sie nur, wer gefragt hat; die nächste Schicht liest mit. Empfehlung: zusammen mit Punkt 1 lösen.
7. **Aufgaben „Zur Kenntnis“** zeigen nach zwei Stunden eine überschrittene Frist. Empfehlung: beobachten; stört es den Meister, die Frist dort weglassen.
8. **Scan während einer angefangenen Frage** öffnet den nächsten Auftrag, der getippte Text ist weg (Zahlen bleiben dagegen liegen). Empfehlung: so lassen, meist genügt ein Stichwort.
9. **Nicht gebaut** nach Auftrag: E-Mail, Meldungen aufs Handy, Abos, Plantafel, Qualitätsvorgänge, Chat. Empfehlung: E-Mail erst mit `integration`, Qualitätsvorgänge mit `qualitaet` Stufe 1 auf diesem Unterbau.
