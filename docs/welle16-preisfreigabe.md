# Welle 16: Freigabe vereinbarter Preise und Rolle „Vertriebsleitung“

Notizen zum Bau; die Regeln stehen in [preise.md 12a](konzepte/preise.md).

## Stand

- **Fertig:** Vergleich und Regeln (Domain), Modell und Migration, Dienst und Endpunkte, Aufgaben, Listenregel, Verträge zu `angebot` und `auftrag`, Rolle und Demobenutzer, Domain- und Architekturtests.
- **Fertig, Datenbankläufe stehen aus:** Oberfläche (VK19, OVK1, Preisliste, Angebot) mit Webtests, Host-Tests, Datenbanktests geschrieben.
- **Offen:** Datenbanktests laufen lassen, E2E, a11y und Bilder (geschrieben, nicht gelaufen), Durchspielen in drei Rollen, Welle 15 einmischen (Storno-Recht für die Rolle).
- **Nächster Schritt:** Datenbanktests, sobald die Sperre frei ist.

## Entscheidungen

1. **Stand an der Vereinbarung** (`Vereinbarungsfreigabe`): Bestand, Frei, OhneStandardpreis, ImBeleg, Wartet, Erteilt, Zurueckgegeben. Nur Wartet und Zurueckgegeben gelten nicht. Was vor dieser Welle angelegt ist, steht auf Bestand und gilt.
2. **Vergleich je Stufe** mit dem Standardpreis bei genau ihrer Ab-Menge, in Einheit und Preismenge der Vereinbarung, gerundet und mit dem Zuschlag im Preis wie in der Auskunft. Ein Mindestpreis zählt nicht.
   Andere Währung oder nicht umrechenbare Einheit: zweite Person. Beginnt der Preis in der Vergangenheit, zählt auch der Standard von heute, und zwar der höhere; gibt es am künftigen ersten Tag keinen, der von heute.
3. **Geltendes bleibt fest.** Ein anderer Preis ist eine neue Vereinbarung, die durch dieselbe Prüfung läuft; die alte gilt, bis die neue gilt. Ändern lassen sich nur wartende und zurückgegebene; jede Änderung prüft neu, und
   wer geändert hat, entscheidet nicht mit.
4. **Entscheiden** darf, wer `preise.liste.freigeben` hat und sie weder angelegt noch geändert hat, auch unter Administratoren und unabhängig vom Schalter in OVK1. Die Version verhindert, dass jemand etwas anderes freigibt, als er gesehen hat.
5. **Angebot:** Hat eine zweite Person das Angebot freigegeben, braucht die unveränderte Vereinbarung daraus keine eigene Freigabe (`ImBelegFreigegebenVon`). Wer am Angebot mitgearbeitet hat, zählt nicht als zweite Person.
6. **Auftrag:** Die Übergangsregel aus Welle 15 greift nur noch, wenn es keinen Standardpreis zum Vergleichen gab (`Vereinbarungsvergleich.Geprueft`).
7. **Preislisten:** Der Schalter „nicht der Ersteller“ bleibt. Neu und unabhängig davon: Wer eine Version angelegt oder zuletzt geändert hat, gibt sie nicht selbst frei, wenn eine Zeile weiter als die Grenze unter dem Standardpreis liegt.
   Ein Kundenblatt misst sich am Standard, eine Standardliste am höchsten Standard der letzten zwölf Monate, damit kleine Senkungen zusammenzählen. Gilt auch für VK15 und das Einlesen aus Dateien; anders kommen Preise nicht aus Dateien.
8. **Aufgaben** gehen einzeln an alle, die dürfen, sobald einer davon nicht Administrator ist; bei der Rolle Administrator sähe die Vertriebsleitung sie nicht. Das gilt nun auch für Angebote und Aufträge.
9. **Vertriebsleitung** sieht keine Kosten und keine Preisgrenze und ändert keine Regeln. Heißt eine eigene Rolle einer Installation schon so, bleibt sie unverändert, und die mitgelieferte entfällt dort.

## Verbleibende Umgehungen

- Bestand gilt nach Vorgabe des Inhabers als freigegeben, auch wenn er weit unter dem Standard liegt.
- Wer Regeln ändern darf (Administrator), kann die Grenze in OVK1 heben; das steht im Änderungsprotokoll.
- Wer freigeben darf, kann eine Standardliste allein zurückziehen; danach gibt es für ihre Artikel keinen Vergleich mehr.
