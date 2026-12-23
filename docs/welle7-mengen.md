# Welle 7, Paket „Mengen“: Vertrieb ändert, Kalkulator rechnet nach

Stand 23.12.2026, Zweig `welle7/mengen` ab v2026.12.23. Ändert der Vertrieb an einer kalkulierten oder freigegebenen Position Angaben, die den Preis
bestimmen, erfährt es der Kalkulator, und die nächste Fassung rechnet mit den neuen Angaben. Die freigegebene Fassung bleibt dabei unverändert gültig.

## Weg

| Wer | Was | Klicks |
|---|---|---|
| Vertrieb (KA22) | Angaben an der Position oder Mengen im Kopf ändern, Sichern. Das System fragt „Nachkalkulieren lassen?“ mit Bearbeiter und Frist | 1 (Enter) |
| Kalkulator | Aufgabe „Nachkalkulieren“ öffnet die Position; oben stehen Angaben und Preise bisher und neu nebeneinander | 1 |
| Kalkulator | Nur Mengen neu und nichts zu prüfen: „Übernehmen und freigeben …“, dann „Freigeben“ | 2 |
| Kalkulator | Sonst: „Neue Fassung anlegen“, die genannten Punkte prüfen, „Freigeben“, bestätigen | 3 |
| Vertrieb | Aufgabe „Neue Preise anbieten“; die Position zeigt den neuen Preis und „Neue Fassung … ist frei.“ | – |

„Später“ ändert nichts: Die Position trägt dann den Hinweis „noch nicht nachkalkuliert“, der Befehl steht im Menü der Position.

## Regeln

- **Was zählt:** Mengen, Zeichnungsindex, Werkstoff, Oberfläche, Beistellung. Bezeichnung, Bemerkung, Termine, Gewicht und Kunden-Sachnummer lösen nichts aus, eine
  andere Schreibweise (Leerzeichen, Groß/klein) auch nicht. Eine Menge ist nur neu, wenn es zu ihr noch keinen Preis gibt; eine weggelassene oder zur Hauptmenge
  gewordene Menge braucht keine neue Fassung.
- **Verglichen** wird mit der `Rechengrundlage`, die beim Kalkulieren an der Position festgehalten wird. Positionen aus der Zeit davor haben keine: Bei ihnen werden
  zunächst nur Mengen und Index verglichen; vor der nächsten Änderung wird die Grundlage nachgetragen, danach zählt alles.
- **Vorschlag:** der bisherige Bearbeiter, sonst der Kalkulator der Anfrage; Frist zwei Arbeitstage, höchstens die Angebotsfrist.
- **Stand** steht an der Position (`Nachkalkulationsstand`): Angefragt → Begonnen → Freigegeben. Begonnen ist, sobald eine Fassung mit den neuen Angaben gesichert ist, auch
  über „Neue Version“ in KA02. Wird sie verworfen, ist die Nachkalkulation wieder angefragt.
- **Rücknahme** durch den Vertrieb nur im Stand Angefragt; sie stellt die kalkulierten Angaben wieder her. Ändert er selbst alles zurück, erledigt sich die Nachkalkulation.
- **Neue Fassung:** Alles wird übernommen, dazu die neuen Angaben. Den Werkstoff ersetzt das System nur in einem einzelnen Zuschnitt und nur, wenn der Stamm ihn kennt; sonst steht unter
  „Zu prüfen“, was fehlt. Eine neue Oberfläche ist immer zu prüfen, ebenso Mengen außerhalb der kalkulierten Spanne (Verfahren und Vorrichtung
  können andere sein). War die Position nur kalkuliert und nie freigegeben, wird ihre Version geändert statt eine neue angelegt; ihr alter Preis ist danach nicht mehr zu sehen.
- **Gleichzeitig:** Beide Rollen ändern dieselbe Zeile mit Versionsprüfung. Wer mit altem Stand kommt, bekommt 409 mit Klartext und „Neu laden“. Ändert der Vertrieb während der
  Nachkalkulation weiter, warnt die Freigabe und verlangt einen Grund oder die nochmalige Übernahme.
- **Kosten:** Mappe, Aufgaben und Verträge enthalten nur Preise bzw. gar keine Beträge. Der Vergleich verlangt `kalkulation.kalkulation.aendern`.

## Unbekannter Werkstoff

Kennt der Stamm den Werkstofftext nicht und hat auch der Artikel keinen, verlangt die Freigabe eine Bestätigung („Werkstoff der Anfrage konnte nicht geprüft werden“). Der Dialog
führt zum Artikel; ist der Werkstoff dort zugeordnet, prüft die Freigabe wieder selbst. Die Bestätigung steht im Protokoll. Ohne Materialpositionen gibt es nichts zu vergleichen.

## Schnittstelle

| Methode | Pfad unter `/api/kalkulation/anfragen/{id}` | Recht |
|---|---|---|
| POST | `/nachkalkulation` `{ positionen: [{ id, version }], bearbeiter?, bis? }` → Mappe | `kalkulation.anfrage.aendern` |
| POST | `/nachkalkulation/ruecknahme` `{ positionen }` → Mappe | `kalkulation.anfrage.aendern` |
| GET | `/positionen/{pid}/nachkalkulation` → bisher gegen neu; 204 ohne Unterschied | `kalkulation.kalkulation.aendern` |
| POST | `/positionen/{pid}/nachkalkulation/uebernehmen` `{ version, kalkulation, kalkulationsversion }` → 201 neue Fassung, 200 geänderte Version in Arbeit | `kalkulation.kalkulation.aendern` |

`PUT …/positionen/{pid}` nimmt zusätzlich `index` und `beigestellt` (fehlt = bleibt). `POST /api/kalkulation/{id}/freigeben` nimmt `bestaetigt`.

Automatiken: `kalkulation.anfrage.nachkalkulation` (Kalkulator) und `kalkulation.anfrage.fassung` (Vertrieb), beide in SM36 abschaltbar.

## Nahtstelle für `angebot`

Das Modul `angebot` ist nicht geändert. Seine bisherige Prüfung bleibt richtig: Während einer Nachkalkulation ist die Position `Offen` bzw. `InArbeit`, also nicht neu anbietbar.
Neu im Vertrag `TwErp.Kalkulation.Contracts`:

| Feld | Bedeutung | Vorschlag für `angebot` |
|---|---|---|
| `Mappenposition.Nachkalkulation` | `Keine`, `Noetig`, `Angefragt`, `Begonnen`, `Freigegeben` | `Noetig`: Warnung „neuere Angaben, noch nicht nachkalkuliert“; `Angefragt`/`Begonnen`: „neuere Mengen angefragt“ statt „noch nicht begonnen“ |
| `Mappenposition.GeaenderteAngaben`, `NachkalkulationBis` | Klartext ohne Preise, Frist | im Hinweis nennen |
| `Mappenposition.FreigegebeneVersion` | bleibt bis zur neuen Freigabe die bisherige | mit `LesenAsync(nummer, version)` weiter lesbar |
| `KalkulationInfo.NeuereMengen` | angefragte Mengen ohne Preis in dieser Version | „neuere Mengen angefragt: 80 Stk“ |
| `KalkulationInfo.NeueFassung` | geltende Version, wenn die gelesene abgelöst ist | „neue Fassung liegt vor“, neue Angebotsversion anbieten |
| `Mappenposition.Beigestellt` | Material vom Kunden | Positionsangabe im Beleg |

## Migration

`20261223170503_Nachkalkulation`: neun Spalten und ein Index an `kalkulation.anfrageposition`, nichts wird umgeschrieben.

## Annahmen

- Zwei Arbeitstage Frist; eine Einstellung dafür gibt es nicht.
- Die Aufgabe „Neue Preise anbieten“ entsteht auch, wenn der Kalkulator von sich aus nachgerechnet hat.
- Ist die Position schon angeboten, läuft der Weg erst nach „Wieder öffnen“ der Anfrage.
