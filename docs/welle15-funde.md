# Welle 15: Funde der Testrunde im Auftrag

Notizen zum Zweig `welle15/funde`. Die Regeln stehen im [Konzept Auftrag](konzepte/auftrag.md), Abschnitt 17, Punkte 24 bis 37.

## Bekannte Umgehungen

- Wer Preislisten pflegt und selbst freigibt, kann den Standardpreis senken. Der Auftrag sieht dann keinen Nachlass.
- Eine Vereinbarung, die ein Kollege anlegt, gilt als gefundener Preis. Das schließt erst die Freigabe in `VK19` ([Preise, 12a](konzepte/preise.md)).
- Ein Geschäft lässt sich auf mehrere Aufträge verteilen; die 500 € gelten je Auftrag.
- Wird statt der Übernahme aus dem Angebot ein freier Auftrag erfasst, fehlt der Bezug auf dessen Einmalkosten.

## Nach dem Update

- Freigaben an noch nicht bestätigten Aufträgen sind einmal neu zu erteilen: Der gemerkte Stand umfasst jetzt mehr Angaben.
- Titel und Wunschtermin bekommen offene Aufgaben mit dem nächsten Lauf ihrer Automatik.

## Beim Zusammenführen mit „Änderung, Storno, Teillieferung“

- Beide Zweige haben eine Migration im Schema `auftrag` (`Freigabevorgaben` hier). Die spätere danach neu erzeugen, damit der Snapshot beide enthält.
- `Freigaberegel.Gruende` und der gemerkte Stand haben neue Eingaben. Eine Änderung nach der Bestätigung muss dieselben Angaben mitgeben.
