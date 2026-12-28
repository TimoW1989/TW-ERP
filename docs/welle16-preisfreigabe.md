# Welle 16: Freigabe vereinbarter Preise und Rolle „Vertriebsleitung“

Notizen zum Bau; die Regeln stehen in [preise.md 12a](konzepte/preise.md).

## Stand (angehalten am 28.12.2026)

- **Fertig:** Vergleich und Regeln, Modell und Migration, Dienst, Endpunkte, Aufgaben, Listenregel, Verträge zu `angebot` und `auftrag`, Rolle und Demobenutzer, Oberfläche (VK19, OVK1, Preisliste, Angebot), Konzepte.
- **Gelaufen:** Domain-, Architektur- und Host-Tests; Webtests im vollen Lauf bis auf zwei Fälle grün, diese danach gezielt; Datenbanktests zu Preisen, Aufträgen, Angeboten, Benutzern, Listen: 190 von 192.
- **Offen:** Die zwei roten Datenbanktests sind berichtigt, der Lauf danach wurde angehalten: `AngebotDatenbankTests` „Freigabe_sperrt…“ und „Eine_spaeter_freigegebene_Liste…“ noch einmal laufen lassen.
- **Noch nie gelaufen:** E2E `preise.spec.ts` (neuer Fall „VK19: Weit unter dem Standardpreis…“, geänderter Fall VK19), a11y und Bilder der Ansicht „freigabe“ (Bildvorlagen fehlen); der volle Datenbank- und E2E-Lauf.
- **Danach:** Durchspielen als Vertrieb, Vertriebsleitung und Administrator bei 1280 px und Dunkel; Welle 15 auf Nachricht einmischen und der Rolle `auftrag.auftrag.stornieren` geben.
- **Nächster Schritt:** die zwei Datenbanktests, dann `preise.spec.ts` und a11y „Preise:“ (Port 5083, Schema `w16p_`).

## Entscheidungen

1. **Stand an der Vereinbarung** (`Vereinbarungsfreigabe`): Bestand, Frei, OhneStandardpreis, ImBeleg, Wartet, Erteilt, Zurueckgegeben. Nur Wartet und Zurueckgegeben gelten nicht. Was vor dieser Welle angelegt ist, steht auf Bestand und gilt.
2. **Vergleich je Stufe** mit dem Standardpreis bei genau ihrer Ab-Menge, in Einheit und Preismenge der Vereinbarung, gerundet und mit dem Zuschlag im Preis wie in der Auskunft. Ein Mindestpreis zählt nicht.
   Andere Währung oder nicht umrechenbare Einheit: zweite Person. Beginnt der Preis in der Vergangenheit, zählt auch der Standard von heute, und zwar der höhere; gibt es am künftigen ersten Tag keinen, der von heute.
3. **Geltendes bleibt fest.** Ein anderer Preis ist eine neue Vereinbarung, die durch dieselbe Prüfung läuft; die alte gilt, bis die neue gilt. Ändern lassen sich nur wartende und zurückgegebene; jede Änderung prüft neu, und
   wer geändert hat, entscheidet nicht mit.
4. **Entscheiden** darf, wer `preise.liste.freigeben` hat und sie weder angelegt noch geändert hat, auch unter Administratoren und unabhängig vom Schalter in OVK1. Die Version verhindert, dass jemand etwas anderes freigibt, als er gesehen hat.
5. **Angebot:** Hat eine zweite Person das Angebot freigegeben, braucht die unveränderte Vereinbarung daraus keine eigene Freigabe (`ImBelegFreigegebenVon`). Wer am Angebot mitgearbeitet hat, zählt nicht als zweite Person.
6. **Auftrag und Änderung:** Die Übergangsregel aus Welle 15 greift nur noch, wenn es keinen Standardpreis zum Vergleichen gab (`Vereinbarungsvergleich.Geprueft`). Das fließt in den `Preisfall` ein; `Freigaberegel.Gruende` und die Prüfsumme
   bleiben für Auftrag und Änderung dieselben.
7. **Preislisten:** Der Schalter „nicht der Ersteller“ bleibt. Neu und unabhängig davon: Wer eine Version angelegt oder zuletzt geändert hat, gibt sie nicht selbst frei, wenn eine Zeile weiter als die Grenze unter dem Standardpreis liegt.
   Ein Kundenblatt misst sich am Standard, eine Standardliste am höchsten Standard der letzten zwölf Monate, damit kleine Senkungen zusammenzählen. Gilt auch für VK15 und das Einlesen aus Dateien; anders kommen Preise nicht aus Dateien.
8. **Aufgaben** gehen einzeln an alle, die dürfen, sobald einer davon nicht Administrator ist; bei der Rolle Administrator sähe die Vertriebsleitung sie nicht. Das gilt nun auch für Angebote, Aufträge und Änderungen. Storno-Aufgaben gehen an alle mit `auftrag.auftrag.stornieren`.
9. **Vertriebsleitung** gibt Angebote, Aufträge, Listen und Vereinbarungen frei und bestätigt Stornos. Sie sieht keine Kosten und keine Preisgrenze und ändert keine Regeln. Heißt eine eigene Rolle einer Installation schon so, bleibt sie unverändert, und die mitgelieferte entfällt dort.

## Verbleibende Umgehungen

- Bestand gilt nach Vorgabe des Inhabers als freigegeben, auch wenn er weit unter dem Standard liegt.
- Wer Regeln ändern darf (Administrator), kann die Grenze in OVK1 heben; das steht im Änderungsprotokoll.
- Wer freigeben darf, kann eine Standardliste allein zurückziehen; danach gibt es für ihre Artikel keinen Vergleich mehr.
- Preislisten kennen nur Ersteller und letzten Bearbeiter. Wer dazwischen geändert hat, darf freigeben; der letzte Bearbeiter hat den Stand dann aber gesehen.
- Ohne Standardpreis gibt es weder an der Vereinbarung noch am Kundenblatt einen Vergleich; im Auftrag bleibt es bei der Regel für Preise ohne Vergleich.
- Ein Betrieb mit nur einer Person, die freigeben darf, kann eigene Preise unter der Grenze nicht freigeben. Er stellt die Grenze in OVK1 auf 100 %.
