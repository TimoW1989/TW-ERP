# Welle 18: Startseite und Befehlsfeld

Die Startseite hatte bis zu 38 gleich große Kacheln. Neue Module passten nicht mehr hinein; fünf Regeln blendeten Kacheln aus, nur damit nichts scrollte. Jetzt hat sie drei Bereiche (Entwurf vom Nutzer freigegeben, Leitplanke B13 neu gefasst).

## Aufbau

| Bereich | Inhalt |
|---|---|
| **Heute** | Eine Fläche mit „Meine Aufgaben“, „Fristen im Betrieb“ (nur Leitung) und „Zuletzt bearbeitet“, je bis zu drei Zeilen; „Zuletzt bearbeitet“ zeigt in einer breiten Karte sechs Einträge in zwei Spalten. Der Platz steht schon beim Laden, darunter springt nichts, auch nicht am Touchgerät |
| **Häufig** | Höchstens acht Kacheln nach Rechten, mit Zahl (überfällig rot) und „+“ zum Anlegen. Was nicht in die Breite passt, fehlt hier und steht im Verzeichnis |
| **Alle Funktionen** | Verzeichnis nach Betriebsablauf: Kürzel, Name, Zahl, „+“. Stammdaten und Einstellungen liegen je Gruppe unter „Einrichten“, zugeklappt; der Browser merkt sich je Benutzer und Mandant, was offen ist |

In der Werkstatt (meldet zurück, plant aber nicht) stehen die Kacheln zuerst, „Rückmelden“ groß.

Einzige Quelle ist `web/src/lib/funktionen.ts`. Eine neue Seite mit T-Code trägt man dort ein; `funktionen.test.ts` meldet, wenn sie fehlt. Wer sie sieht, entscheidet `berechtigungFuer(route)`; einzige Ausnahme ist `SM01` (siehe Entscheidungen).

## Zahlen (gemessen am laufenden Host mit Demodaten)

Direkte Wege sind Kacheln (vorher) und Zeilen des Verzeichnisses (nachher: sofort sichtbar + unter „Einrichten“), „+“ nicht mitgezählt.

| Rolle | Kacheln vorher → nachher (1920 px) | direkte Wege vorher → nachher | Scrollen bei 1366 × 768 vorher → nachher |
|---|---|---|---|
| Administrator | 38 → 8 | 38 → 32 + 28 | 609 → 0 px |
| Kalkulation | 28 → 8 | 28 → 20 + 19 | 329 → 0 px |
| Vertrieb | 18 → 8 | 18 → 17 + 10 | 0 → 0 px |
| Arbeitsvorbereitung | 28 → 8 | 28 → 27 + 20 | 545 → 0 px |
| Meister | 14 → 5 | 14 → 15 + 10 | 0 → 0 px |
| Werker | 13 → 5 | 13 → 14 + 8 | 0 → 0 px |
| Nur lesen | 20 → 8 | 20 → 17 + 15 | 61 → 0 px |

Ab 1707 × 960 scrollt keine Rolle, auch nicht mit den höheren Zeilen am Touchgerät. Bei 1280 × 800 scrollt nur der Administrator (57 px), auf dem Telefon alle, aber erst unterhalb von „Heute“ und „Häufig“.

## Klicks ab Startseite

| Rolle | Weg | vorher | nachher |
|---|---|---|---|
| Kalkulation | Anfragen, Kalkulationen, Preisauskunft, Anfrage oder Kalkulation anlegen | 1 | 1 |
| | Verschnittplan (`KA31`) | nur Kürzel | 1 |
| | Schnittwerte, Preise Fremdleistungen, Schemata | 1 | 2, danach 1 (bleibt aufgeklappt) |
| Vertrieb | Angebote, Nachfassen, Aufträge, Versandtermine, Partner | 1 | 1 |
| | Angebot, Auftrag oder Partner anlegen | 2 | 1 |
| Arbeitsvorbereitung | Aufträge ohne Termin, Fertigungsaufträge, Kapazität, Vorartikel | 1 | 1 |
| | Werkzeuge, Prüfmittel, Rückmelden | 2 | 1 |
| | Fertigungsauftrag oder Betriebsmittel anlegen | 2 | 1 |
| | Betriebskalender, Schichtmodelle, Werkstoffe | 1 | 2, danach 1 |
| Werker | Rückmelden, Fertigungsaufträge, Werkzeuge, Prüfmittel, Betriebsmittel | 1 | 1 |
| Administrator | Benutzer, Rollen, Automatiken, Update | 1 | 1 |
| | Nummernkreise, Firmendaten, Belegvorlagen, Mandanten | 1 | 2, danach 1 |

## Entscheidungen

- **Sichtbar ist, was man öffnen darf.** Auch der Werker hat deshalb „Einrichten“, zugeklappt (im Entwurf ausgeblendet): Eine Ausnahme wäre die nächste Versteck-Regel.
- **`SM01` Module** steht nur bei Benutzern im Verzeichnis, die Benutzer verwalten dürfen, wie schon bisher auf der Kachel: Modulliste und Version braucht im Alltag niemand. Das Kürzel öffnet weiterhin jedem, die Version hilft bei Rückfragen.
- **Häufig** erkennt die Rolle an einem Recht, das nur sie hat, nicht am Namen; so geht es auch mit selbst gebauten Rollen. Reicht das nicht für acht Kacheln, füllt eine allgemeine Reihenfolge auf. Anpassen je Benutzer ist nicht gebaut, bis es jemand braucht.
- **Spalten** rechnet `aufSpalten` mit zugeklapptem „Einrichten“. CSS-Spalten hätten beim Aufklappen Gruppen in andere Spalten geschoben.
- **Zahlen** lädt jede Funktion einmal, Kachel und Zeile zeigen dieselbe. Kommt eine nicht, steht „Nicht alle Zahlen geladen“ mit „Erneut laden“ da; sonst läse sich das wie „nichts zu tun“. Dasselbe gilt je Spalte unter „Heute“. Eine Zahl, die das Recht nicht mehr hergibt, ist kein Ladefehler.
- **Rechte im Betrieb geändert:** Weist der Server eine Anfrage wegen fehlender Rechte ab, holt die Oberfläche die Rechte neu. Seiten, Zahlen und Vorschläge folgen ohne Neuladen, außer es gibt ungesicherte Eingaben. Ein neu vergebenes Recht erscheint erst beim Neuladen.
- **Benutzerwechsel am selben Gerät:** Der nächste Benutzer beginnt auf der Startseite, nicht auf dem Beleg seines Vorgängers. Meldet sich derselbe wieder an, ist er dort, wo er war. In einer anderen Firma bleiben nur Seiten ohne Nummer offen, denn dieselbe Nummer ist dort etwas anderes (`lib/tabstand.ts`).
- **Aus dem Katalog genommen** sind nur `CR02` ohne Nummer (fragt nur nach der Nummer; „Arbeitsplätze“ führt hin) und `EX` (Abmelden).
- **Eigenes Profil** fehlt ohne Datenbank (Gast): Dort gibt es kein Passwort zu ändern.

## Befehlsfeld

Das Feld in der Kopfleiste schlägt ab zwei Zeichen Funktionen vor, auch die zum Anlegen: zuerst, was so anfängt, dann was es im Namen trägt, dann Kürzel und Beschreibung; höchstens acht, nur Erlaubtes, mit der Suchregel aus `lib/suche.ts` („pruef“ findet „Prüfmittel“).

- **Kein Vorschlag ist vorgewählt.** Enter ohne Pfeiltaste geht den bisherigen Weg: Kürzel, Liste mit Suchwort, Nummer, Etikett. Ein Scanner schickt Zeichen und Enter in einem Zug und bleibt so nie an einem Vorschlag hängen, auch nicht, wenn der Mauszeiger zufällig darüber steht.
- ↓ und ↑ wählen, Enter öffnet, Esc schließt die Liste und lässt die Eingabe stehen. Nummern und `/n…` bekommen keine Vorschläge.
- **Die Fußzeile sagt vorher, was Enter tut**, je nach Eingabe: „Enter sucht „schn“ als Nummer“, „Enter öffnet VA05“. Bildschirmleser hören dasselbe. Beides kommt aus `lib/befehl.ts`, damit Ansage und Ausführung nicht auseinanderlaufen.
- Enter nach „schn“ sucht wie bisher eine Nummer. Findet sich keine, nennt die Meldung zusätzlich bis zu drei passende Funktionen als Link.

## Abweichungen vom Entwurf

- Im Entwurf war der erste Vorschlag vorgewählt; wegen der Scans jetzt nicht mehr. „schn“ und Öffnen kostet einen Pfeil mehr.
- „Heute“ ist so breit wie die anderen Bereiche; die Kacheln füllen ihre Reihe. Im Entwurf war „Heute“ bei 1366 px schmaler.
- Bei niedrigen Bildschirmen (bis 800 px Höhe, mit dem Finger bis 1000 px) sind die Abstände kleiner. Damit passt auch der Administrator bei 1366 × 768 (im Entwurf 27 px zu hoch).
- `PM13` Kalibrierungen, `SBWP` Meine Aufgaben und `SU3` Eigenes Profil fehlten im Entwurf und stehen jetzt im Verzeichnis.
- Auf dem Telefon zeigen „Meine Aufgaben“ und „Zuletzt bearbeitet“ zwei Zeilen und die Kacheln keinen Untertitel, damit „Häufig“ ohne Scrollen zu sehen ist.
- „Zuletzt bearbeitet“ zeigt in einer schmalen Karte drei Einträge wie im Entwurf, ab 440 px Kartenbreite sechs wie vor der Welle.
- Einige Untertitel sind an die Seiten angeglichen; wer nur ansehen darf, liest nichts vom Ändern.
