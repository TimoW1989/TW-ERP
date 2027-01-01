# Welle 22: Qualität Stufe 1, Befund und Reklamation

Stand: 01.01.2027, gebaut. Maßgeblich: [Konzept Qualität](konzepte/qualitaet.md), Abschnitt 7, Stufe 1.

## Umfang

Neues Modul `qualitaet` (Schicht Abwicklung, hinter `plantafel`, vor `versand`).

- **Befund** aus der Rückmeldung (Ausschuss, Nacharbeit, „Unklar“), aus dem Störknopf, von Hand und aus einer Kundenmeldung; der Wareneingang ist nur eine Herkunft.
- **Entscheid** über die Menge in Klärung: in Ordnung, Nacharbeit, Ausschuss oder Sonderfreigabe mit Auflage; auch in Teilen.
- **Sperre:** Fertigungsauftrag anhalten, Charge sperren, beides wieder freigeben.
- **Reklamation** von Kunden, an Lieferanten und intern, mit 8D-Bericht als Beleg im `dms`.
- **Maßnahmen** mit Verantwortlichem, Frist und Wirksamkeitsprüfung, als Aufgaben in `vorgang`.
- **Fehlerkatalog** als eine Quelle für alle Gründe der Rückmeldung (Sperren statt Löschen).

Nicht enthalten (Stufe 2 und später): Prüfplan, Messwerte, Erstmuster, `IPruefstatus`, Bescheinigungen, Kennzahlen.

## Abläufe und Klicks

| Ablauf | Schritte | Klicks |
|---|---|---|
| Ausschuss oder Nacharbeit melden (CO11) | wie bisher; der Befund entsteht von selbst und ist schon entschieden | 0 mehr |
| Befund am Gerät melden (QM01) | Karte scannen, Grund antippen, „Melden“ | 2 |
| Entscheiden: in Ordnung | „In Ordnung“ | 1 |
| Entscheiden: Ausschuss oder Nacharbeit | Entscheid, dann Grund antippen | 2 |
| Sonderfreigabe beantragen | „Sonderfreigabe“, ein Satz, „Freigabe beantragen“ | 2 und der Satz |
| Sonderfreigabe erteilen | in der Aufgabe auf den Befund, „Freigeben“ | 1 am Befund |
| Reklamation vom Kunden erfassen (QM01) | „Kunde beanstandet“, Kunde, Grund, „Reklamation anlegen“ | höchstens 5 mit Auswahl des Kunden |
| Aus dem Befund reklamieren | „Reklamieren“, Richtung, Firma, „Anlegen“ | 3 und die Firma |
| Maßnahme erledigen | „Erledigt“ | 1 |
| 8D-Bericht | „8D-Bericht ausgeben“ | 1 |

Die Klicks am Gerät, beim Entscheiden und beim Erfassen zählt `e2e/qualitaet.spec.ts`.

## Rechte

| Recht | Wer ab Werk |
|---|---|
| `qualitaet.befund.sehen` | Meister, Arbeitsvorbereitung, Vertrieb, Vertriebsleitung, Nur lesen |
| `qualitaet.befund.melden` | Werker, Meister, Arbeitsvorbereitung, Vertrieb, Vertriebsleitung |
| `qualitaet.befund.entscheiden` | Meister |
| `qualitaet.sonderfreigabe.erteilen`, `qualitaet.einstellung.aendern` | nur Qualität |
| `qualitaet.reklamation.bearbeiten` | Vertrieb, Vertriebsleitung |
| `qualitaet.bericht.ausgeben`, Feldrecht `qualitaet.partner.sehen` | Arbeitsvorbereitung, Vertrieb, Vertriebsleitung |
| Feldrecht `qualitaet.kosten.sehen` | nur Qualität |

Die neue Rolle „Qualität“ und der Administrator haben alle. Ohne `partner.sehen` fehlen Name, Bericht und Schriftwechsel, ohne `kosten.sehen` die Kosten; der Server lässt beides weg.

## Aufgaben

| Aufgabe | An | Erledigt sich mit |
|---|---|---|
| Befund entscheiden | Meister | dem letzten Entscheid |
| Sonderfreigabe prüfen | Qualität | Freigeben oder Ablehnen |
| Reklamation bearbeiten | Qualität, fällig zur Antwortfrist | dem Abschluss |
| Maßnahme erledigen | der verantwortlichen Person | „Erledigt“ oder „Entfällt“ |
| Wirksamkeit prüfen | Qualität, ab dem eingetragenen Tag | dem Ergebnis |

Dazu die Rückfrage „Nimmt der Kunde das ab?“ vom Befund an den Vertrieb. Rolle, Frist und Eskalation stehen in `SM36`.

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
| E8 | Von den acht Schritten sind drei Felder der Reklamation (Team, Ursache, Abschluss). Das Problem ist die Beschreibung am Befund; Teil, Index, Charge und Menge stehen nur dort. Sofortmaßnahme, Abstellmaßnahme und Vorbeugung sind die Maßnahmen selbst, die Wirksamkeit ihr Prüfergebnis | sonst stünde dasselbe zweimal da |
| E9 | Kunde und Lieferant hängen an einem eigenen Feldrecht `qualitaet.partner.sehen`, Kosten an `qualitaet.kosten.sehen`. Zum Lesen gibt es `qualitaet.befund.sehen`, das im Konzept fehlt. Der Werker darf melden (`qualitaet.befund.melden`), aber nicht die Liste sehen | B12; wer etwas findet, meldet es, entscheiden ist Sache des Meisters |
| E10 | Chargen sperrt `material` über den neuen Befehl `IChargensperre`. Eine Sperre von Hand bleibt, wenn der Befund freigibt | Konzept Abschnitt 11, Punkt 4 |
| E11 | Ist der Fertigungsauftrag abgeschlossen oder abgebrochen, wird der Entscheid nur vermerkt | dort lässt sich nichts mehr buchen |
| E12 | Keine Auswertung und keine Spalte je Person. Wer entschieden und freigegeben hat, steht am Entscheid, denn das ist der Nachweis | Konzept Abschnitt 9 |
| E13 | Kunde und Lieferant kommen aus dem Partnerstamm. Freitext geht nur, wenn es das Modul `partner` nicht gibt | F15 |
| E14 | `QM01` bietet keine Gründe an, die keinen Befund anlegen (ab Werk „Einrichtteil“) | sonst meldete jemand, was nirgends ankommt |
| E15 | Der 8D-Bericht ist ein Beleg mit Version im `dms`, nennt nie Kosten und entsteht nur auf Deutsch | Nachweis; Sprachen folgen nach Bedarf |
| E16 | „Abschließen“ sagt, was fehlt, statt zu raten: offene Maßnahmen und gesperrte Teile müssen vorher weg | sonst bleibt Ware gesperrt liegen |
| E17 | Startseite: „Geschäftspartner“ steht jetzt mit in „Material und Partner“; `QM05`, `QM01` und `OQM1` stehen in „Fertigung und Kapazität“ | B13: sonst passt das Verzeichnis bei 1366 × 768 und 1707 × 960 nicht ohne Scrollen |
| E18 | Mehrere Befunde sperren eine Charge gemeinsam: Frei ist sie erst, wenn der letzte sie freigibt. An der Charge steht der älteste | sonst gäbe einer frei, was ein anderer noch hält |
| E19 | Was ein Befund gesperrt hat, lässt sich in `MSC2` weder freigeben noch mit anderem Grund überschreiben; die Meldung nennt den Befund. Ist `qualitaet` nicht installiert, gilt die Sperre wie eine von Hand | sonst wäre die Sperre mit dem Recht am Chargenstamm zu umgehen |
| E20 | Ein Storno nimmt auch offene Anträge mit zurück und lässt den Auftrag weiterlaufen. Die Charge bleibt gesperrt, bis jemand sie am Befund freigibt, auch an einem zurückgenommenen | aus der Charge kann mehr entstanden sein |
| E21 | Kommt ein Storno oder eine Klärung vor der Meldung an, zu der sie gehört, wartet das Ereignis etwa eine halbe Minute auf sie. Danach gilt: Die Meldung ist älter als das Modul und hat keinen Befund | die Zustellung überholt sich nach einem Ausfall |
| E22 | Scheitert die Buchung einer Freigabe, steht der Antrag wieder da. Scheitert ein Entscheid ohne Antrag, ist er weg | niemand muss zweimal beantragen |
| E23 | „Wieder öffnen“ einer Reklamation öffnet auch ihre Befunde, die nur mit ihr erledigt waren, und verwirft „berechtigt“ | sonst wäre über die Teile nie entschieden worden |
| E24 | Zurückgenommene Befunde stehen nicht im 8D-Bericht | die Meldung war ein Versehen |

## Nach dem Update

1. **Rolle „Qualität“ vergeben** (`SU01`). Bis dahin entscheidet der Meister; Aufgaben zu Sonderfreigaben, Reklamationen und Wirkung kommen erst nach Ablauf der Frist beim Administrator an.
2. **`OQM1` ansehen:** Antwortfrist (14 Tage), Wirkung prüfen nach (30 Tage) und ob eine Person allein freigeben darf. Im Kleinstbetrieb einschalten.
3. **Gründe** stehen nicht mehr in `OCO1`, sondern im Fehlerkatalog in `OQM1`. Eigene Gründe sind noch da.
4. **Eigene Rollen** brauchen die neuen Rechte (`PFCG`). Die mitgelieferten haben sie schon.

## Offene Punkte mit Empfehlung

1. **Foto gleich beim Melden:** Der Werker kann keines anhängen, weil er die Befundseite nicht sieht. Empfehlung: Knopf „Foto“ nach dem Melden, mit dem Werker-Terminal.
2. **Auflage einer Sonderfreigabe auf dem Lieferschein:** Es gibt noch kein `versand`. Empfehlung: dort aus dem Entscheid übernehmen.
3. **Wareneingang:** nur als Herkunft vorgesehen. Empfehlung: mit `lager` und Stufe 3.
4. **Anschrift des Lieferanten im 8D-Bericht:** Es steht nur der Name da, weil der Vertrag `partner` keine Anschrift für Lieferanten liefert. Empfehlung: mit `einkauf` ergänzen.
5. **Alte Mengen in Klärung:** Was vor dem Update als „Unklar“ gemeldet war, hat keinen Befund. Empfehlung: in `CO02` klären wie bisher; es sind wenige.
6. **Text zur Störung** steht nur am Fertigungsauftrag, nicht im Befund. Empfehlung: nach einigen Wochen Nutzung entscheiden.
7. **Kein Verweis auf Befunde im Fertigungsauftrag:** `QM05` findet sie über die Auftragsnummer. Empfehlung: Karte in `CO02` mit dem nächsten Paket der Fertigung.
8. **8D-Bericht auf Englisch:** erst, wenn ein Kunde ihn verlangt.
9. **Storno einer Störung vor der Störung selbst:** Überholt es sie nach einem Ausfall, bleibt ein offener Befund ohne Stück. Empfehlung: von Hand mit „In Ordnung“ schließen; es betrifft nur Minuten nach einem Ausfall.
