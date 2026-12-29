# Welle 17: Mess- und Prüfmittel (Modul `pruefmittel`, Stufe 1)

Grundlage: `docs/konzepte/pruefmittel.md` (Abschnitt 9, Stufe 1). Nicht gebaut sind die Stufen 2 bis 5: Messpunkte und Normale am Vorgang, Ausgabe und Sendung, Rückwirkungsprüfung, Prüfmittel am Messwert.

## Tabellen (Schema `pruefmittel`)

| Tabelle | Inhalt |
|---|---|
| `pruefmittel` | Stamm mit Typ, Klasse, Messbereich, Fehlergrenze, Plan (Weg, Intervall, Labor), Ort, Eigentum; dazu der errechnete Stand: Status, fällig am, Übersteuerung |
| `kalibriervorgang` | nur der Kopf: Anlass, Weg, Datum, Prüfer oder Labor, Zeugnisnummer, Urteil vorgefunden und hinterlassen, größte Abweichung, erlaubte Abweichung von damals, Aussage zu den Teilen, Kosten; Zeugnis im DMS |
| `meldung` | Sturz, Beschädigung, unplausibel, Verlust, Sonstiges; offen, bis eine Kalibrierung oder Freigabe sie erledigt |
| `pruefmitteltyp` | nur vom Betrieb gepflegte Typen; mitgelieferte stehen im Code und sind Richtwerte |
| `einstellung` | Vorlauf und höchste Tage zum Übersteuern |

Messpunkte (Stufe 2) hängen später am Vorgang, Ausgabe und Sendung (Stufe 3) am Prüfmittel, jeweils als neue Tabelle.

## Verträge

`IPruefmittelAuskunft` (einsetzbar am Stichtag, mit Grund), `IPruefmittelsperre` (Sperren als Befehl, je Bezug einmal). Ereignisse: `pruefmittel.pruefmittel.gesperrt`, `.freigegeben`, `pruefmittel.kalibrierung.abgeschlossen`. `IPruefmittelverwendung` und `pruefmittel.rueckwirkung.entschieden` kommen mit Stufe 4.

Neu bei `ressourcen`: `IBetriebsmitteluebergabe`. Darüber gehen die vorhandenen Prüfmittel an das neue Modul.

## Umzug aus den Betriebsmitteln

- Läuft bei jedem Start je Mandant: erst anlegen, dann in `ressourcen` als übergeben kennzeichnen. Bricht ein Start dazwischen ab, macht der nächste weiter; doppelt entsteht nichts.
- Die Nummer bleibt (`BM-…`). Die alte Zeile bleibt stehen und hält ihre Nummer besetzt; in CF03 und den Aufgaben erscheint sie nicht mehr. Gelöscht wird frühestens im Release danach.
- Verfügbar mit Frist → frei, ohne Frist → ungeprüft; in Wartung oder gesperrt → gesperrt; extern → außer Haus; ausgemustert bleibt. Die Frist wird unverändert übernommen, nicht auf das Monatsende gerechnet.
- Was die Betriebsmittel nicht kannten (Typ, Intervall, Seriennummer), fehlt; PM05 zeigt es unter „Angaben fehlen“.
- CF01 nimmt keine Prüfmittel mehr an und verweist auf PM01; eine alte Nummer in CF02/CF03 führt zu PM03.

## Entscheidungen

| Punkt | Entscheidung |
|---|---|
| Fällig | Datum der Kalibrierung plus Intervall, dann Monatsende; am letzten Tag des Monats ist es noch einsetzbar |
| Stand | wird nach jedem Vorgang, Storno und jeder Meldung aus dem ganzen Verlauf gerechnet, nie fortgeschrieben; so stimmt er auch nach einem Storno |
| Intervall geändert | kürzer wirkt sofort, länger erst mit der nächsten Kalibrierung |
| Zwischenprüfung | verschiebt die Frist nur beim Weg „nur Zwischenprüfung“ |
| Übersteuern | nur bei abgelaufener Frist, durch Meister oder Prüfmittelbeauftragten, mit Grund; die Tage zählen ab dem ersten Übersteuern derselben Frist, mehrmaliges verlängert also nicht über 14 Tage, auch nicht über ein geändertes Intervall oder eine eingetragene und stornierte Kalibrierung. Gezählt werden Kalendertage ohne den ersten: am 03.03. übersteuert, längstens bis zum 17.03. OPM1 kann weniger erlauben, nicht mehr |
| Freigeben ohne Kalibrierung | nur Hilfsmittel. Wird es später wieder überwacht, zählt die Meldung wieder, bis es kalibriert ist. „Nicht bestanden“ sperrt ein Hilfsmittel nicht: Durchgefallen ist gerade der Grund, warum es eines ist. Verlorenes, Zurückgekehrtes und Ausgemustertes ist danach gesperrt, bis es kalibriert ist |
| Sperren | ohne Versionsprüfung: Eine Meldung aus der Werkstatt darf nie an einem Konflikt scheitern |
| Vorgefunden nicht bestanden | verlangt einen Satz zu den Teilen, die seit der letzten guten Kalibrierung geprüft worden sind (außer Erstprüfung); die geführte Prüfung kommt mit Stufe 4 |
| Meldung und Kalibrierung am selben Tag | Die Kalibrierung erledigt die Meldung nur, wenn sie danach eingetragen ist; wann sie bewertet wird, zählt nicht. Wer erst mittags einträgt, was er vor dem Sturz gemessen hat, muss das selbst wissen |
| Erstprüfung | nur, solange keine Frist läuft; sonst entfiele mit ihr der Satz zu den Teilen |
| „Nur Zwischenprüfung“ am Vorgang | nur, wenn der Plan des Prüfmittels es so vorsieht, denn dieser Weg verschiebt die Frist |
| Normale | nie „für Abnahme“ einsetzbar, nur zum Kalibrieren |
| Seriennummer | gleicher Typ, Hersteller und Seriennummer gibt es nur einmal |
| Klasse ändern | nur wer Prüfmittel freigeben darf; sonst ließe sich die Überwachung nebenbei abschalten |
| Wer erfasst, wer bewertet | Meister und Arbeitsvorbereitung halten eine Kalibrierung fest, der Prüfmittelbeauftragte schließt ab |
| Aufgaben | „Kalibrierung veranlassen“ geht an die Arbeitsvorbereitung wie bisher bei den Betriebsmitteln, weil nach dem Update noch niemand die neue Rolle hat; Meldungen und „Kalibrierung bewerten“ gehen an den Prüfmittelbeauftragten, sonst eskalieren sie an den Administrator |
| Etikett | schwarz auf weiß; Monat und Jahr, bei einer übernommenen Frist mitten im Monat der volle Tag; „GESPERRT“ und „UNGEPRÜFT“ groß statt der Frist, bei Hilfsmitteln „nicht für Abnahme“ |
| Startseite | Kachel „Prüfmittel“ für alle außer Arbeitsvorbereitung und Verwaltung; bei ihnen ist die Reihe voll, sie kommen über den Knopf in der Betriebsmittelliste oder PM05 dorthin |

## Klicks (gezählt in `e2e/pruefmittel.spec.ts`)

| Ablauf | Klicks | Felder |
|---|---|---|
| Anlegen mit Etikett | 3 | Seriennummer |
| Kalibrierung eintragen und abschließen | 3 | größte Abweichung, bei der ersten auch der Prüfer |
| Gescanntes sperren | 2 | 0 |

## Nach dem Update

1. Rolle „Prüfmittelbeauftragter“ vergeben (PFCG, SU01).
2. In PM05 unter „Angaben fehlen“ Typ, Intervall und Seriennummer nachtragen.
3. In OPM1 die Richtwerte je Typ prüfen.

## Offene Punkte mit Empfehlung

1. Alte Zeilen in `ressourcen.betriebsmittel` löschen. Empfehlung: im übernächsten Release, wenn der Umzug überall gelaufen ist.
2. „Prüfmitteltyp“ am Arbeitsgang ist in `fertigung` noch freier Text. Empfehlung: mit Stufe 3 auf den Typkatalog umstellen, zusammen mit der Ausgabe.
3. Farbige Etiketten nach Jahr. Empfehlung: nicht bauen; Monat und Jahr stehen groß darauf, und Thermodrucker drucken einfarbig.
