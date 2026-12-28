# Welle 14: Abgleich und Klärung im Auftrag (Paket 2)

Notizen für Backlog und Freigabe. Regeln und Abweichungen vom Entwurf stehen im [Konzept](konzepte/auftrag.md), Abschnitt 17.

## Gebaut

- **Abgleich mit der Bestellung:** je Abweichung eine Zeile „laut Bestellung / bei uns“ mit Entscheidung, Grund, Person und Tag; Block in der Auftragsbestätigung, deutsch und englisch. „Bestellung entspricht“ steckt im Bestätigen.
- **Klärung je Position:** Rückfrage mit Antwort, Fremdleistung mit Tagen, Erstmuster, Beistellung, Regenerat gegen Kundenvorgabe.
- **Artikel zuordnen** mit Vorschlägen und Gegenüberstellung; ein anderes Teil nur mit Grund.
- **Aufgaben:** Auftrag klären, bestätigen, freigeben. Für einen Artikel, auf den ein Auftrag wartet, gibt es keine zweite Aufgabe zur Freigabe.
- **Freigabe:** Grenzen in OVA1, zurückgeben mit Grund, erneut vorlegen. Beträge in fremder Währung messen sich nie an einer Grenze in Euro, auch im Angebot.
- **Auftragsbestätigung:** „Versand am …“, „ab Werk“ nur bei passender Lieferbedingung, „Zeugnis 3.1“, Einleitungssatz, „einmalig“ nur einmal, Straße und Hausnummer bleiben zusammen.

## Funde aus der Testrunde auf v2026.12.32

| Fund | Lösung | Nachweis |
|---|---|---|
| S1 falscher Artikel ohne Warnung | Gegenüberstellung, Grund, Abweichung in der Auftragsbestätigung | vorher rot, `AuftragZuordnungDatenbankTests.cs` |
| S2 Auftrag fällt aus der Liste der Arbeitsvorbereitung | „wartet auf“ kennt alle offenen Punkte; gilt auch für vorhandene Aufträge | vorher rot, ebenda |
| S3 Zusage verschwindet beim Zuordnen | bleibt bei gleichem Teil, sonst sichtbar hinfällig mit neuer Aufgabe | vorher rot, ebenda |
| M1, M2 verfehlter Wunsch | Rückfrage vor dem Bestätigen, Abweichung in der Bestätigung; Hinweisfeld und „frühestens“ für die Arbeitsvorbereitung | `AuftragAbgleich.test.tsx` |
| M6 bis M8 und Kleines | Freigabeaufgabe und Zurückgeben, Texte der Bestätigung, Sprung zum Artikelfeld, Grund gehört zum Preis, Verweise, Hinweis am bestätigten Auftrag | `AuftragAbgleich.test.tsx`, `AbweichungTests` |

## Entscheidungen

- Bestätigt wird das zugeordnete Teil mit seiner Zeichnung und seinem Werkstoff. Was bestellt war, bleibt am Auftrag und steht im Abweichungsblock.
- Eine übernommene Zahlungs- oder Lieferbedingung braucht immer eine zweite Person, unabhängig vom Betrag.
- Zeichnung, Werkstoff und Oberfläche der Bestellung lassen sich nicht übernehmen; das wäre ein anderes Teil.
- „Sonstiges“ und interne Gründe stehen nie in der Auftragsbestätigung.
- „C45“ und „1.0503“ sind derselbe Werkstoff; verglichen wird mit Nummer, Name und Kurzname des Stamms.

## Zusammengeführt mit `welle14/funde`

- **Teilbestellung:** Der Abgleich liest die Bestellung, aus der der Auftrag entstand (`Angebotsbestellung`), nicht die erste. Ohne die Angabe fände die Rücknahme einer Menge den angenommenen Preis der zweiten Bestellung nicht.
- **„wartet auf“ in `VA05`:** Es gilt die Klärungslage (S2). Die SQL-Regel, die nur Termine kannte, ist entfallen; Suche und Terminspanne kommen aus `welle14/funde`.
- **Mengenhinweis:** steht im Stand des angenommenen Preises und kommt beim Zurücknehmen wieder mit. Er ist ein Preis und damit nur für den Vertrieb sichtbar.
- **Migrationen:** beide bleiben, erst `Abgleich`, dann `AuftragssucheUndTeilbestellung`; deren Modellabbild kennt jetzt beide Seiten.
- **Demodaten:** Auftrag 3000001 erzeugt jetzt eine Aufgabe „Auftrag klären“ an die Arbeitsvorbereitung; der Test zum Zurücksetzen erwartet sie.

## Offen

- Aufgabe „neuen Index bewerten“ an die Kalkulation und Aufgabe „Bestellung trotz Auftragssperre“.
- Die Bestellung wird nicht gelesen: Eine Abweichung, die niemand einträgt, bleibt unbemerkt.
- Begleittext und Wirkung von Abweichungen vor dem ersten echten Beleg **fachkundig prüfen**.
- Änderung und Storno nach der Bestätigung (Paket 3); bis dahin erklärt ein Hinweis am Auftrag den Weg.
