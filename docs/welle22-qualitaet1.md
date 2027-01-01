# Welle 22: Qualität Stufe 1, Befund und Reklamation

Stand: 01.01.2027, in Arbeit. Maßgeblich: [Konzept Qualität](konzepte/qualitaet.md), Abschnitt 7, Stufe 1.

## Umfang

Neues Modul `qualitaet` (Schicht Abwicklung, hinter `plantafel`, vor `versand`).

- **Befund** aus der Rückmeldung (Ausschuss, Nacharbeit, „Unklar“), aus dem Störknopf, von Hand und aus einer Kundenmeldung; der Wareneingang ist nur eine Herkunft.
- **Entscheid** über die Menge in Klärung: in Ordnung, Nacharbeit, Ausschuss oder Sonderfreigabe mit Auflage; auch in Teilen.
- **Sperre:** Fertigungsauftrag anhalten, Charge sperren, beides wieder freigeben.
- **Reklamation** von Kunden, an Lieferanten und intern, mit 8D-Bericht als Beleg im `dms`.
- **Maßnahmen** mit Verantwortlichem, Frist und Wirksamkeitsprüfung, als Aufgaben in `vorgang`.
- **Fehlerkatalog** als eine Quelle für alle Gründe der Rückmeldung (Sperren statt Löschen).

Nicht enthalten (Stufe 2 und später): Prüfplan, Messwerte, Erstmuster, `IPruefstatus`, Bescheinigungen, Kennzahlen.

## Entscheidungen

| Nr | Entscheidung | Grund |
|---|---|---|
| E1 | Die Menge führt `fertigung`. Der Befund merkt sich nur, wie viele Stück er betrifft und was entschieden ist; gebucht wird mit `IFertigungshalt`, und jede Klärung, die jemand in `CO02` bucht, zieht den Befund über das Ereignis nach | F15, Konzept Q3 |
| E2 | Ausschuss und Nacharbeit ergeben einen schon erledigten Befund: Der Werker hat entschieden, niemand muss klicken. Nur „Unklar“ und der Störgrund „Teil oder Material nicht in Ordnung“ legen eine Aufgabe an | wenige Klicks, trotzdem alles in einer Liste |
| E3 | Ob ein Grund einen Befund anlegt, steht am Grund (`OQM1`). Ab Werk aus bei „Einrichtteil“ und bei allen Störgründen außer dem neuen | Einrichtteile und stehende Maschinen sind keine Fehler am Teil |
| E4 | `CO11` bleibt unverändert; der Störknopf bekommt seinen Befund über den neuen Störgrund aus dem Katalog | eine Quelle, keine zweite Maske |
| E5 | Der Katalog liegt in `qualitaet`. Was vorher in `OCO1` gepflegt war, liest er über einen kleinen Vertrag (`IGrundliste`) als Grundlage; eine eigene Zeile geht vor. Nichts wird kopiert, die Schlüssel bleiben | keine zwei Stände, kein Umzug beim Start |
| E6 | Sonderfreigabe: Wer sie beantragt, erteilt sie nicht selbst. `OQM1` kann „allein freigeben“ erlauben; das steht dann am Entscheid | Konzept Abschnitt 10, Frage 4 |
| E7 | Eine Kundenmeldung und eine Meldung an den Lieferanten legen Reklamation und Befund in einem Schritt an. Ein Befund ohne Außenwirkung bekommt auf Knopfdruck eine interne Reklamation | B14: einmal erfassen |
| E8 | Von den acht Schritten sind vier Felder (Team, Problem, Ursache, Abschluss). Sofortmaßnahme, Abstellmaßnahme und Vorbeugung sind die Maßnahmen selbst, die Wirksamkeit ihr Prüfergebnis | sonst stünde dasselbe zweimal da |
| E9 | Kunde und Lieferant hängen an einem eigenen Feldrecht `qualitaet.partner.sehen`, Kosten an `qualitaet.kosten.sehen`. Zum Lesen gibt es `qualitaet.befund.sehen`, das im Konzept fehlt; der Werker hat es nicht | B12; der Werker bleibt in `CO11` |
| E10 | Chargen sperrt `material` über den neuen Befehl `IChargensperre`. Eine Sperre von Hand bleibt, wenn der Befund freigibt | Konzept Abschnitt 11, Punkt 4 |
| E11 | Ist der Fertigungsauftrag abgeschlossen oder abgebrochen, wird der Entscheid nur vermerkt | dort lässt sich nichts mehr buchen |
| E12 | Keine Auswertung und keine Spalte je Person. Wer entschieden und freigegeben hat, steht am Entscheid, denn das ist der Nachweis | Konzept Abschnitt 9 |
