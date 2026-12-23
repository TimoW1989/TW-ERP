# Welle 8: Preise, Paket 4 „Einsatzmaterial“

Stand 23.12.2026, Zweig `welle8/preise4`. Regeln: [Konzept](konzepte/preise.md), Endpunkte: `ENTWICKLUNG.md` „Verkaufspreise“, Tests: `TESTSTRATEGIE.md`.

## Was gebaut ist

- **Materialpreise (VK16):** Einkaufspreise je Werkstoff, wahlweise enger je Sorte, Form und Dicke, oder für einen Artikel; je kg, m², m, beim Artikel auch je Stück. Mit Gültigkeit, Verlauf und Löschschutz für
  Werkstoff und Artikel. „Neuer Preis“ löst den alten ab seinem Beginn ab, „Berichtigen“ ist für Tippfehler.
- **Übernahme aus KA13:** einmaliger Lauf mit Vorschau. Bis zur Bestätigung rechnet die Kalkulation mit den Altwerten weiter, danach mit denselben Preisen aus VK16. Zurücknehmen geht, solange dort nichts geändert
  ist. KA13 bleibt lesbar, aber gesperrt. Es gibt zu jeder Zeit genau eine Stelle, an der man pflegt.
- **Kalkulation:** fragt `IEinsatzpreisAuskunft` und zeigt an der Position Herkunft und Stichtag. Der Preis kommt in der Einheit, in der er gepflegt ist; beim Wechsel der Einheit wird umgerechnet.
- **Geändert:** Ein Entwurf behält seinen Preis und meldet „Materialpreis hat sich geändert“ mit altem und neuem Wert und einem Knopf zum Übernehmen. Freigegebene Versionen fragen nicht mehr.
- **Fehlt oder abgelaufen:** Ohne Preis lässt sich nicht rechnen, die Meldung nennt den Grund. Ein Entwurf mit Preis rechnet mit diesem weiter und sagt das; die Freigabe verlangt dann einen Grund.
- **Ohne Modul Preise** kommt der Preis von Hand (T4). Altwerte werden dann nicht still weiterverwendet.
- **Rundung:** Rechenkern und altes Regelwerk benutzen `Geldrundung` des Kerns.

## Wer was sieht

`preise.einsatz.sehen` haben Administrator, Kalkulator und Arbeitsvorbereitung, `preise.einsatz.aendern` Administrator und Kalkulator. Vertrieb, Werker und „Nur lesen“ sehen keinen Betrag, auch nicht über Preisauskunft,
Suche, Protokoll, Aufgaben, Fehlermeldungen oder eine Proberechnung. Rollen, die ein Betrieb selbst angelegt hat, bekommen das Recht nicht von allein.

## Von Hand gerechnet

Zuschnitt 520 × 180 × 20 mm, Dichte 0,93: 0,0936 m² und 1,74096 kg.

| Fall | Rechnung | Ergebnis |
|---|---|---|
| 186,00 €/m² in €/kg | 186 × 0,0936 / 1,74096 | 10,00 €/kg |
| 186,00 €/m² je Zuschnitt | 186 × 0,0936 | 17,4096 € |
| 5,00 €/kg je Zuschnitt | 5 × 1,74096 | 8,7048 € |
| 5,00 €/kg in €/m² | 5 × 0,02 × 930 | 93,00 €/m² |
| 850,00 € je 100 m, Abschnitt 140 mm | 8,50 × 0,14 | 1,19 € |
| 12,50 € je 100 Stk | 12,50 / 100 | 0,125 €/Stk |
| 1,00 € je 3 kg; 2,00 € je 3 kg | 0,3333…; 0,6666… | 0,333333; 0,666667 €/kg |
| 50 Teile, 4 je Zuschnitt, 186,00 €/m² | 13 × 17,4096 = 226,3248 | 226,32 € in jeder Einheit |
| 50 Teile, 4 je Zuschnitt, 5,00 €/kg | 13 × 8,7048 = 113,1624 | 113,16 € wie vor der Umstellung |

## Vergleich vorher und nachher

1. **Daten aus v2026.12.23:** Host dieser Version, Demomandant, ein geänderter Richtpreis, dazu Kalkulationen mit Richtpreis (Platte aus fünf Werkstoffen, Artikel, eine freigegeben) und mit Preis von Hand.
   Derselbe Bestand danach auf dem neuen Stand. Verglichen sind 14 Kalkulationen mit Auftrag, Ergebnis, Schnappschuss, Neuberechnung, Staffel (1, 10, 50, 333, 5.000 Stück) und neu geholten Preisen:
   85 Antworten, 15.500 Werte. Abweichungen nach der Migration, nach der Übernahme und nach der Rücknahme: **je 0**.
2. **Dauerhaft als Test:** `EinsatzpreiseDatenbankTests` „Uebernahme_aendert_keine_Kalkulation…“ vergleicht alle Demokalkulationen und je Werkstoff mit Richtpreis eine eigene, vorher und nachher bis zur letzten Stelle.
3. Je Modul eine Migration (`preise`: `Einsatzpreise`, `kalkulation`: `Materialpreisnachweis`), geprüft aus leerer Datenbank und von v2026.12.23 mit Daten.

## Annahmen

1. Einkaufspreise liegen in einer eigenen Tabelle mit eigenem Vertrag statt in `preisliste`; so kann keine Abfrage des Verkaufs sie versehentlich mitnehmen.
2. Der spätere Beginn löst den früheren ganz ab. Endet er, lebt der alte Preis nicht auf, sonst rechnete die Kalkulation unbemerkt mit einem alten Wert.
3. Ist ein genauerer Preis abgelaufen und ein allgemeinerer gültig, gilt der allgemeinere mit Hinweis.
4. Umgerechnete Preise haben sechs Nachkommastellen; auf Cent gerundet wird erst wie bisher in der Kalkulation.
5. Der Stand eines Richtpreises wird bei der Übernahme zum „gültig ab“, ohne Ende.
6. Demomandanten bekommen beim Zurücksetzen gleich Materialpreise und keine Altwerte.

## Offen

- Preise für Material eines bestimmten Kunden, Einlesen aus CSV und eine Aufgabe vor dem Ablauf eines Materialpreises.
- Wird derselbe Richtpreis im selben Augenblick in KA13 geändert und in VK16 übernommen, kann die Änderung nur in KA13 stehen. Sie ist dort sichtbar; betroffen ist allein der Moment der einmaligen Übernahme.
