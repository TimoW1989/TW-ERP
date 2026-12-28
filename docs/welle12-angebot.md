# Welle 12 Angebot: Notizen

Zum Einarbeiten in `BACKLOG.md` und die Neuigkeiten; danach kann die Datei weg.

## Neuigkeiten für Anwender

- **Angebot kopieren:** In VA22, VA23 und VA25 „Kopieren …“, ganz oder nur ausgewählte Positionen, auch für einen anderen Kunden. Das Programm zeigt vorher, was mitkommt, und stellt den alten Preis neben den von heute.
- **Offene Positionen übernehmen:** Nach einer Teilabsage oder Teilbestellung legt „Offene Positionen in neues Angebot …“ den Rest als neuen Entwurf an. Beide Angebote verweisen aufeinander.
- **Kalkulation ohne Anfrage anbieten:** An der freigegebenen Kalkulation „Angebot erstellen“, in VA22 „Aus Kalkulation …“, in VA21 das Feld „Kalkulation“. Mengen, Preise und Einmalkosten kommen mit.
- Ändert sich ein Listenpreis am selben Tag, weist das Angebot darauf hin.
- KA21 nennt bei der Nummer eines gesperrten Kunden den Grund und legt die Anfrage nicht mehr mit der Nummer als Namen an.
- Preise bis 999.999,99 € (VA22) und Materialpreise mit sechs Nachkommastellen (KA01) sind auch bei 1280 px ganz zu lesen.
- Testdaten: neuer Demobenutzer `demo.system` zum Ansehen von SCC4 und SPAM.

## Entscheidungen

- **Kopie ohne Anfragebezug und Kundenreferenz,** weil sie ein neues Geschäft ist; das Rest-Angebot behält beides.
- **Eigene Kopf- und Fußtexte** kommen nie mit, sie passen selten zum neuen Anlass. Die Vorschau nennt sie.
- **Preise von Hand** nur mit Schalter und Recht; die Bearbeiter der Vorlage zählen fürs Vier-Augen-Prinzip mit, sonst ließe es sich durch Kopieren umgehen.
- **Ein altes offenes Angebot bleibt offen.** Die Vorschau sagt es; schließen muss es der Vertrieb.
- **Angebot erstellen:** ein Klick, wenn der Kunde im Stamm steht und keinen Entwurf hat. Ist er nur ein Name oder gibt es Entwürfe, fragt ein Dialog nach Kunde und Ziel.
- **Dieselbe Kalkulation ein zweites Mal** für denselben Kunden oder an ihrer offenen Anfrage vorbei: Rückfrage, kein Verbot. In einem Angebot steht sie höchstens einmal.
- **Neue Staffel der Kalkulation** ersetzt die Mengen im Angebot nur, wenn dort noch genau die alten stehen.
- **Annahme am Tag des Holens** meldet einen inzwischen geänderten Listenpreis weiterhin nicht: Es gilt der angebotene Preis.
- **Demo-Systemverwalter nur zum Ansehen.** Leitplanke S4 erlaubt bekannte Passwörter nur im Mandanten 900; ein echter Systemverwalter mit bekanntem Passwort erreichte auf einer Dev-Installation alle Mandanten. Für Tests, die
  Mandanten anlegen, bleibt der Systemverwalter aus der Ersteinrichtung. Als Nebenwirkung gilt das auch für Demobenutzer, denen jemand das Kennzeichen von Hand gegeben hat.
  Er hat im Demomandanten die Rolle Administrator und ist dort damit ein zweiter Freigeber für Angebote.

## Offen

- „Kopieren …“ steht in der Liste VA25, nicht in der Liste VA22; dort über das geöffnete Angebot.
- Der Kalkulator darf keine Angebote anlegen und sieht „Angebot erstellen“ deshalb nicht.
- Bei einem Kunden ohne Stammsatz bietet „Angebot erstellen“ dessen Entwürfe erst an, wenn ein Stammkunde gewählt ist.
- Bildvorlagen der Angebotsseiten weichen wegen der neuen Knöpfe, Felder und Spaltenbreiten ab und sind nicht erneuert.
- Die Bildtests „toleranz“ rechneten ab dem 28.12. nicht mehr, weil der feste Tag nur für das Angebotsdatum galt; behoben.
