# Konzept Lager (`lager`)

**Status: Entwurf, noch nicht freigegeben.** Stand 01.01.2027, nichts gebaut. Grundlage: Zielmodell in [ARCHITEKTUR](../ARCHITEKTUR.md) (Zeile `lager`, Schicht 4, Regeln R1–R8), [LEITPLANKEN](../LEITPLANKEN.md) B1, B2, B12–B14, F1, F5–F16, T1–T14, Q1, Q5, Q6, Konzepte [Fertigung](fertigung.md) (9), [Auftrag](auftrag.md) (9), [Verschnittplan](verschnittplan.md) (V4, 8), [Pressen](pressen.md) (P4), [Plattenbearbeitung](plattenbearbeitung.md), [Qualität](qualitaet.md) (6), [Werkzeuge](werkzeuge.md) (6), [Artikelanlage](artikelanlage.md) (2.3), [Kern-Datenmodell](kern-datenmodell.md) (4).

Was hier „Annahme“ heißt, hat der Nutzer nicht entschieden; es gilt als Vorschlag, bis er das Konzept freigibt. Fragen an ihn stehen in Abschnitt 16.

## 1 Ziel, Rollen, Ist-Stand

**Ziel:** Jeder sieht in Sekunden, **was da ist, wo es liegt, wem es gehört und ob man es nehmen darf**. Heute weiß TW-ERP, dass es eine Charge gibt, aber nicht, ob noch etwas davon im Regal liegt.

| Rolle | Aufgabe | Handgriff, der entfällt (B14) |
|---|---|---|
| Lager | Ware annehmen, einlagern, ausgeben, umlagern, zählen | Bestandsliste in einer Tabelle, Lagerplatz auf einem Zettel |
| Werker, Säge | Material finden, Rest zurücklegen | Suchen in der Halle; ab Paket 2 kein eigener Lagerschritt |
| Meister | Falsches berichtigen, Ware sperren | Zuruf, was nicht verwendet werden darf |
| Arbeitsvorbereitung (AV) | vor der Freigabe prüfen, ob Material da ist | Gang ins Lager |
| Vertrieb | am Telefon sagen, ob ein Lagerartikel da ist | Rückruf |
| Qualität | Teilmenge sperren und freigeben (ab Paket 4) | Sperrliste |

**Was es im Code schon gibt und woran angeknüpft wird:**

| Thema | Fundstelle | Bedeutung für `lager` |
|---|---|---|
| Artikel | `IArtikelAuskunft`, `ArtikelInfo` (`MaterialVertrag.cs`): `Umrechnung`, `Lagereinheit`, `Chargenpflichtig`, `Status`, `Gesperrt`, Indizes | Artikel, Einheiten und Chargenpflicht kommen von dort. Dienstleistungen (`ArtikelInfo.Art`) liegen nie im Lager; `Artikelarten` selbst ist `Domain` von `material` und von hier nicht erreichbar. Nur Status „Freigegeben“ |
| Charge | `ChargeEintrag`, `IChargenAuskunft`, `IChargen` (`ChargenFuehrung.cs`): `LageAsync`, `NummerAsync`, `AbgleichenAsync` | Menge und Masse **bei Entstehung**, ausdrücklich kein Bestand. Eigentümer fehlt |
| Chargensperre | `IChargensperre`, Ereignisse `ChargeGesperrt`, `ChargeFreigegeben` | gilt für die ganze Charge an allen Plätzen |
| Materialeinsatz | `Materialdienst`, `Losabgleich`, `Materialregel.Restabzug`, Tabelle `fertigung.materialeinsatz`, Ereignis `MaterialZugeordnet` | heißt bewusst „zugeordnet“, nicht „entnommen“ |
| Sperren der Qualität | `IBefundMelden`, `Befunddienst`, Ereignisse `SperreGesetzt`, `SperreAufgehoben` | sperrt Auftrag oder ganze Charge, keine Teilmenge im Regal |
| Lagerplätze | nur `werkzeuge.lagerort` mit `Werkzeugdienst`, `Buchungsregeln` | **Muster** für Buchen, Zurücknehmen und Sperren, keine gemeinsamen Daten |
| Scannen, Aufkleber | `Scancode` (Kern): `CH` Charge, `LF` Lagerfach ist vergeben, aber unbenutzt; `IAufkleberdruck`, `Materialaufkleber`, `IEtikettdruck`; `useScan.ts`, `Kamerascan.tsx` | `LF` wird der Lagerplatz. `Fachetikett` passt nicht: Sein Code nennt die Werkzeugkomponente, nicht das Fach |
| Lieferung | `LieferungEndpunkte.cs` in `auftrag` („Lieferung melden“) | bucht keinen Bestand |

## 2 Grundsätze

1. **Bestand entsteht nur aus Buchungen.** Niemand ändert eine Bestandszahl direkt. Die Bestandstabelle ist ein mitgeführter Saldo; sie muss sich jederzeit aus den Buchungen nachrechnen lassen.
2. **Buchungen sind unveränderlich.** Falsches nimmt ein Storno zurück: eine Gegenbuchung mit Verweis, höchstens eine je Beleg. Beide bleiben sichtbar, gelöscht wird nichts.
3. **Nie unter null.** Von Hand lässt sich nicht mehr entnehmen, als da ist. Für Folgebuchungen aus der Fertigung gilt Abschnitt 7.
4. **Ein Bestand ist durch sechs Merkmale bestimmt:** Artikel, Index, Charge, Lagerplatz, Eigentümer, Bestandsart. Unterscheidet sich eines, ist es eine eigene Zeile (F5).
5. **Charge nur, wenn nötig (F12):** Pflicht bei chargenpflichtigen Artikeln und bei Beistellung, sonst nicht möglich. `material` lehnt Chargen ohne Chargenpflicht heute ab (`ChargenEndpunkte.cs`); einzige neue Ausnahme ist eine Charge mit Eigentümer. Die Nummer vergibt das Programm.
6. **Eigentümer:** leer = eigene Ware, sonst die Partnernummer des Kunden. Kundeneigentum zählt nie als eigener Bestand, wird nie bewertet und nie für andere Kunden vorgeschlagen.
7. **Gesperrtes zählt als vorhanden, aber nicht als verfügbar.** Wer sperrt, sagt warum.
8. **Nichts doppelt erfassen (B14):** Was Fertigung, später Einkauf und Versand melden, bucht das Lager mit; kein zweiter Scan.
9. **Ein Artikel wird erst geführt, wenn sein Anfangsbestand erfasst ist.** Vorher steht „nicht geführt“ da, nie „0“. Erfasst wird Regal für Regal; bis jemand „Erfassung abgeschlossen“ wählt, zeigt `MMBE` „unvollständig“ und die Menge als „mindestens“.

**Verfügbar** = Bestandsart „frei“, Charge und ihre Vorfahren nicht gesperrt, Index nicht gesperrt; ab Paket 3 minus Reservierungen. Erwartete Zugänge stehen immer getrennt daneben.

## 3 Mengen und Einheiten

Die schwierigste Stelle des Moduls; bitte vor dem Bau ganz lesen.

- **Bestandseinheit:** mit Charge die Einheit der Charge, ohne Charge die Lagereinheit des Artikels bei der ersten Buchung. Sie steht an der Bestandszeile und wechselt dort nicht mehr.
- **Basismenge:** Jede Buchung und jede Bestandszeile führt zusätzlich die Menge in der Basiseinheit (meist kg). Ohne Charge rechnet sie `Umrechner.Umrechnen` mit `ArtikelInfo.Umrechnung`. Mit Charge und Basiseinheit einer Masse gilt `MasseKg ÷ Menge` der Charge; ein Reststück wiegt ja nicht so viel wie die ganze Platte.
- **Warum beides:** Platten zählt man in Stück, die Basiseinheit ist kg. Nur kg zu speichern hieße, dass aus 12 Platten nach einer Korrektur der Dichte 11,9 würden.
- **Abgang rechnet anteilig aus der Zeile:** `Basismenge der Entnahme = Basismenge der Zeile × Entnahme ÷ Menge der Zeile`, auf sechs Stellen gerundet. Die letzte Entnahme nimmt den ganzen Rest, damit keine Zeile mit 0 Stück und 0,001 kg stehen bleibt.
- **Eingabe** in jeder Einheit, die der Artikel umrechnen kann (3 Sack → 75 kg). Keine eigene Umrechnung im Modul (F7), nur `decimal` (F8), gespeichert als `numeric(18,6)`.
- **Ganze Stücke:** Von Hand gehen in Zähleinheiten nur ganze Mengen. Folgebuchungen aus der Fertigung dürfen einen Bruchteil ergeben; die Anzeige nennt ihn „1 angebrochen“.
- **Summen je Artikel** in Basiseinheit und Lagereinheit. Haben Zeilen eigene Maße, steht die Stückzahl je Maß da und wird nicht mit ganzen Platten zusammengezählt.

## 4 Datenmodell (Schema `lager`)

Alle Tabellen `IMandantEigen`; Stammtabellen `IVersioniert` und `[Protokolliert]`. Fremde Objekte nur als fachlicher Schlüssel (T5).

| Tabelle | Felder | Eindeutigkeit und Regeln |
|---|---|---|
| `lagerplatz` | `kuerzel`, `bezeichnung`, `bereich` (Text, z. B. „Halle 1“), `art` (Regal, Fläche, Wareneingang, Sperrplatz), `gesperrt`, `version` | eindeutig (Mandant, `kuerzel`), groß geschrieben, fest nach dem Anlegen. Muster `[A-Z0-9][A-Z0-9.-]{0,29}` mit mindestens einer Ziffer, sonst passt es nicht in den `Scancode`; kein „/“, weil das Kürzel in der Adresse steht |
| `lagerartikel` | `artikel`, `bestandseinheit`, `gefuehrt_seit`, `erfassung_abgeschlossen_am`, `standardplatz_id`, ab Paket 6 Mindest- und Wunschbestand | eindeutig (Mandant, `artikel`). Entsteht mit der ersten Buchung. **Ihre Zeilensperre ordnet alle Buchungen eines Artikels** |
| `bestand` | `artikel`, `artikel_index`, `charge`, `lagerplatz_id`, `eigentuemer`, `bestandsart` (Frei, Gesperrt; ab Paket 4 InPruefung), `menge`, `einheit`, `basismenge`, `basiseinheit`, `zugang_am` | eindeutig über Mandant und die sechs Merkmale mit `AreNullsDistinct(false)` (Muster `AuftragDbContext`), sonst entstünden bei leerer Charge zwei Zeilen. Prüfung `menge > 0`; leere Zeilen werden gelöscht. `zugang_am`: Tag des ersten Zugangs, beim Anfangsbestand mit Charge deren `EntstandenAm`; eine Umlagerung nimmt ihn mit, beim Zusammenlegen gilt der ältere |
| `beleg` | `nummer`, `schluessel`, `art`, `zeit`, `benutzer`, `grund`, `bemerkung`, `bezug_modul`, `bezug_objektart`, `bezug_schluessel`, `storno_zu_id` | eindeutig (Mandant, `nummer`), (Mandant, `schluessel`) und `storno_zu_id` (gefiltert auf nicht leer). Nur anfügen |
| `buchung` | `beleg_id`, `zeile`, `artikel`, `artikel_index`, `charge`, `eigentuemer`, `von_platz_id`, `von_bestandsart`, `nach_platz_id`, `nach_bestandsart`, `menge`, `einheit`, `basismenge`, `basiseinheit`, `gezaehlt`, `zugang_am` (der Quellzeile, damit ein Storno ihn wiederherstellt) | eindeutig (`beleg_id`, `zeile`). Nur anfügen. Ohne „von“ ein Zugang, ohne „nach“ ein Abgang, mit beiden eine Umbuchung. Menge 0 nur beim Zählen und beim Anfangsbestand |
| `aenderung`, `ausgang`, `eingang` | wie in jedem Modul | Änderungsprotokoll, Ausgangs- und Eingangsbuch |

`beleg` und `buchung` sind getrennt, obwohl Paket 1 fast nur einzeilige Belege kennt: Wareneingang, Lieferung und Inventur haben mehrere Zeilen, und eine Tabelle, die nur anfügt, baut man ungern um.

Indizes dazu: `bestand` nach (Mandant, `artikel`), (Mandant, `charge`), `lagerplatz_id`; `buchung` nach (Mandant, `artikel`), (Mandant, `charge`); `beleg` nach (Mandant, `zeit`) und nach dem Bezug.

**Nummernkreis** `lager.beleg`, Format `LB-{JJJJ}-{N:6}`, z. B. `LB-2027-000123`.

**Gleichzeitige Buchungen:**

1. Alles aus anderen Modulen vor der Transaktion lesen (Artikel, Charge), beim Storno auch den alten Beleg, damit eine Buchung nie zwei Verbindungen hält (Muster `Materialdienst.ZuordnenAsync`).
2. Transaktion beginnen und **immer in dieser Reihenfolge** sperren, sonst blockieren sich zwei Belege gegenseitig: zuerst alle beteiligten `lagerplatz`-Zeilen nach `kuerzel` mit `FOR SHARE`, dann `lagerartikel` nach Nummer (mit `INSERT … ON CONFLICT DO NOTHING` sichern, dann `FOR UPDATE`). Erst danach prüfen, ob der Platz gesperrt ist. Wer einen Platz sperrt oder löscht, nimmt seine Zeile mit `FOR UPDATE` und prüft dann, ob er leer ist; so kann keine Buchung dazwischenkommen.
3. `schluessel` prüfen: schon gebucht → dieselbe Antwort noch einmal; derselbe Schlüssel mit anderem Inhalt → 409.
4. Bestand lesen, Regel aus `Domain/` anwenden, Beleg, Buchungen, Bestand und Ereignis in einer Transaktion sichern.

Der Schlüssel entsteht am Gerät und bleibt beim erneuten Senden gleich. Eine Versionsnummer schickt das Gerät nicht mit: Eine Entnahme soll nicht scheitern, weil nebenan eine andere gebucht wurde.

## 5 Buchungsarten

Die Nummern sind die in ERP-Systemen verbreiteten Bewegungsarten, als Merkhilfe für Fachanwender in der Hilfe; gespeichert wird der Name.

| Art | Üblich | Wirkung | Pflichtangaben | Paket |
|---|---|---|---|---|
| Anfangsbestand | 561 | Zugang, setzt beim ersten Mal `gefuehrt_seit`; je Zeile einmal, bis die Erfassung abgeschlossen ist | Artikel, Platz, Menge (0 erlaubt) | 1 |
| Zugang ohne Bestellung | 501 | Zugang | Artikel, Platz, Menge; Herkunft (Lieferant oder Text) freiwillig | 1 |
| Entnahme | 201, 261 | Abgang | Platz, Menge, Zweck: Fertigungsauftrag, Verbrauch im Betrieb, Lieferung, Muster | 1 |
| Verschrottung | 551 | Abgang | Grund | 1 |
| Umlagerung | 311 | Platz zu Platz | Ziel, Menge | 1 |
| Sperren, Freigeben | 344, 343 | Bestandsart wechselt, Platz wahlweise mit | Grund | 1 |
| Zählung | 701, 702 | setzt die Zeile auf die gezählte Menge | gezählte Menge; Grund, sobald sie vom Bestand abweicht | 1, Listen in 5 |
| Storno | Gegenart | Gegenbuchung | Grund, außer bei eigenen Belegen vom selben Tag | 1 |
| Einsatz, Rest, Fertigzugang | 261, 531, 101 | aus der Fertigung | kommt mit der Meldung | 2 |
| Ausgleich | – | Zugang, wenn die Fertigung mehr einsetzt, als da ist (Abschnitt 7) | selbsttätig, mit Aufgabe | 2 |
| Auslieferung | 601 | Abgang zum Auftrag | kommt mit der Liefermeldung | 3 |
| Wareneingang zur Bestellung | 101 | Zugang, frei oder in Prüfung | aus `einkauf` | mit `einkauf` |

Regeln dazu:

- **Zählung ohne Abweichung wird trotzdem gebucht** (Menge 0, `gezaehlt` gefüllt). Im Modul `werkzeuge` fehlt diese Spur, das ist dort als Fund offen.
- **Zählung einer leeren Zeile:** Liegt Ware, wo laut System nichts ist, legt die Zählung die Zeile an (alle Merkmale nötig); gezählte 0 löscht sie. Solange die Erfassung läuft, ist eine neue Zeile ein Anfangsbestand; eine vorhandene wird immer gezählt.
- **Basismenge der Zählung:** im Verhältnis der Zeile, auch bei Mehrbestand (`Basismenge × gezählt ÷ Menge`); bei leerer Zeile wie ein Zugang (Abschnitt 3).
- **Storno nach einer Zählung:** Ist dieselbe Zeile seit der Buchung gezählt worden, gilt die Zählung; das Storno wird mit Begründung abgelehnt (Regel wie in [Welle 18](../welle18-werkzeuge.md)).
- **Storno der Zählung:** nur, solange sie die letzte Buchung der Zeile ist, sonst neu zählen. Eine zurückgenommene Zählung hält ältere Stornos nicht mehr auf.
- **Storno eines Zugangs oder einer Umlagerung: ganz oder gar nicht.** Liegt dort nicht mehr die volle Menge, wird es mit der noch vorhandenen Menge abgelehnt; dann hilft eine Zählung. Die Basismenge kommt aus dem Beleg; passt sie nicht mehr zur Zeile, gilt der anteilige Wert.
- **Zugang auf eine vorhandene Charge:** Bestand aller Plätze plus Zugang darf die Entstehungsmenge nicht übersteigen, sonst Ablehnung mit „neue Charge anlegen“. Anfangsbestand und Zählung buchen, was da ist, und geben nur einen Hinweis.
- **Gesperrter Artikel:** kein Zugang außer durch Storno, Abgang möglich. **Platz:** nur leer zu sperren, danach keine Buchung auf ihn, auch kein Storno; ein bebuchter lässt sich nicht löschen.
- **Gesperrte Ware** geht nur auf Verschrottung, Umlagerung, Freigabe oder Zählung, nie auf Entnahme.

## 6 Charge, Eigentümer, Sperre

**Zugang mit Charge.** Der Lagerist soll nicht erst `MSC1` öffnen. `MIGO` legt die Zukaufcharge beim Zugang mit an: Artikel, Menge, Lieferantencharge, Schmelze, Regeneratanteil laut Stammregel. Dafür bekommt `IChargen` das Kommando `ZugangAnlegenAsync` (Schlüssel, Artikel, Index, Menge, Herkunft, Eigentümer), idempotent über den Schlüssel: Er steht in der neuen Spalte `material.charge.zugangsschluessel`, eindeutig je Mandant (gefiltert auf nicht leer). Ablauf: erst Charge, dann Buchung. Bricht es dazwischen ab, liefert derselbe Schlüssel dieselbe Charge, und die Buchung folgt beim erneuten Senden. Eine vorhandene Charge wird gescannt oder gewählt.

**Eigentümer.** Er gehört an die **Charge** (`material.charge.eigentuemer`, Partnernummer), weil er mit dem Rest mitwandern muss. `material` prüft ihn über `IPartnerverzeichnis` (Kern). Ohne Modul Partner gibt es keine Beistellung. `lager` übernimmt ihn in Bestand und Buchung und lehnt Abweichendes ab. Ändern lässt er sich nur, solange die Charge weder gebucht noch eingesetzt ist. Der Name steht auf Aufkleber und Anzeige als „Eigentum Kunde: Kurzname“ (wie auf der Materialkarte). `fertigung` prüft ab Paket 2 beim Scan, ob die Charge dem Kunden des Auftrags gehört.

**Beistellung und eigene Ware gemischt (Annahme, rechtlich nicht geprüft):** Eine Charge hat genau einen Eigentümer. Reststücke erben ihn, Reste der Beistellung bleiben also beim Kunden. Ein Fertigungslos erbt ihn nie, auch nicht bei reiner Beistellung, sonst wechselte er mit jedem weiteren Einsatz: Die Teile stehen als Bestand der eigenen Firma da, sind dem Auftrag zugeordnet, tragen den Hinweis „enthält Beistellung von …“ und sind nur für diesen Kunden verfügbar. `LagenAsync` liefert dafür die Eigentümer der Vorfahren. Eine Folgecharge in `MSC1` erbt, wenn alle Vorgänger denselben Eigentümer haben, sonst gehört sie der eigenen Firma.

**Zwei Sperren, eine Anzeige:**

| Sperre | Führt | Reichweite |
|---|---|---|
| Charge gesperrt | `material` (`MSC2` oder Befund) | die ganze Charge an allen Plätzen und alles, was aus ihr besteht. `lager` bucht nichts um, sondern liest den Status |
| Menge gesperrt | `lager` (Bestandsart) | genau diese Menge an diesem Platz, auch ohne Charge |

`LageAsync` liefert gesperrte Vorfahren nur einzeln. Für Listen braucht `IChargen` eine Abfrage für viele Nummern auf einmal (`LagenAsync`), sonst entsteht je Zeile eine Abfrage.

## 7 Anschluss der Fertigung (Paket 2, hier schon festgelegt)

`lager` steht in der Kette **vor** `fertigung`. Es darf `MaterialZugeordnet` deshalb **nicht** abonnieren (R1, R3). `fertigung` ruft das Kommando `ILagerbuchung`, optional aufgelöst (T4), aus derselben Nacharbeit wie `Losabgleich`, **nach** dem Chargenabgleich. Scheitert es, bleibt die Meldung stehen, und der Hintergrundlauf holt es nach. Schlüssel ist die `Id` der Zeile in `fertigung.materialeinsatz`.

| Meldung der Fertigung | Buchung im Lager |
|---|---|
| Einsatz | Abgang der `MasseKg` von der Charge, bei Ware ohne Charge von der Zeile des Artikels |
| Rest zurück | Abgang `MasseKg − AbzugKg` von der Ausgangscharge, Zugang `MasseKg` auf die Restcharge. So stimmt der Lagerbestand mit dem überein, was `Materialdienst` „frei“ nennt |
| Storno | Storno des Belegs mit dem Schlüssel der zurückgenommenen Zeile |
| Gute Stück des letzten Arbeitsgangs, Auftrag fürs Lager | Zugang des Artikels mit Index und Fertigungslos |
| dasselbe zum Kundenauftrag | ab Paket 3, zusammen mit dem Abgang bei „Lieferung melden“ |

- **Immer über die Masse rechnen, nie über die Einheit der Materialposition:** Dort heißt „4 STK“ vier Zuschnitte, im Lager vier ganze Platten.
- **Von welchem Platz?** Liegt die Charge an einem Platz, von dort. An mehreren fragt das Gerät einmal. Im Hintergrundlauf gilt der Platz mit der größten Menge, und der Beleg sagt das.
- **Rest** landet auf dem zuletzt gescannten Platz, sonst auf dem Standardplatz. Ohne Charge ist er nur ein Bruchteil in der Zeile des Artikels; sein Maß kennt das Lager erst ab Paket 7.
- **Zu wenig im Bestand (Frage 1):** Die Meldung wird nicht abgewiesen. Das Lager bucht die fehlende Menge als „Ausgleich“ zu und die Entnahme ab; die Aufgabe „Bestand klären“ geht an die Rolle Lager. Der Bestand bleibt bei null statt darunter. Solange der Artikel „unvollständig“ ist, entsteht keine Aufgabe.
- **Übergang von Paket 1, nichts doppelt entnehmen:** Beim ersten Start von Paket 2 merkt sich jeder Mandant den Zeitpunkt. Ältere Zeilen in `materialeinsatz` werden nie nachgebucht. Hat ein laufender Auftrag Entnahmen von Hand (Zweck Fertigungsauftrag), werden neue Abgänge aus Einsatz und Rest zuerst darauf angerechnet, je Auftrag, Artikel und Charge in kg; nur was darüber hinausgeht, wird gebucht. Der Beleg hält die angerechnete Menge fest. Danach entfällt dieser Zweck in `MIGO`; er verweist auf `CO11`.
- **Nicht geführter Artikel:** keine Buchung, kein Ausgleich. Wird ein Auftrag fürs Lager fertig, kommt eine Aufgabe „Anfangsbestand erfassen“.
- **`MSC1` von Hand:** Ist der Artikel geführt, prüft eine Folgecharge gegen den Bestand und bucht ihn um. Damit erledigt sich der Backlog-Punkt „`MSC1` neben der Fertigung“.

## 8 Verträge und Ereignisse

| Art | Name | Inhalt | Paket |
|---|---|---|---|
| Auskunft | `IBestandAuskunft` | Bestand und Verfügbares je Artikel oder Charge, je Platz; „geführt ja/nein“; ab 6 Wunschbestand, ab 7 erwartete Zugänge. Keine Werte ohne Feldrecht | 1 |
| Kommando | `ILagerbuchung` | buchen und stornieren mit Schlüssel und `Objektbezug`; Ergebnis mit Befund und Klartext wie `Rueckmeldeergebnis` | 2 |
| Kommando | `IReservierung` | anlegen, ändern, lösen je `Objektbezug` | 3 |
| Kommando | `IBestandssperre` | Teilmenge sperren und freigeben mit Auslöser, Muster `IChargensperre` | 4 |

`lager` implementiert ab Paket 1 die Erweiterungspunkte `IArtikelverwendung`, `IIndexverwendung`, `IChargenverwendung` (`material`), `IEinheitenverwendung`, `INummernkreisBestand`, `INummernsuche`, `IObjektbezugAufloeser`, `IPartnerbezug`, `IDemodaten` (Kern). Damit lässt sich eine gelagerte Charge nicht löschen, und bei einem neuen Index nennt der Änderungsdienst den Bestand mit altem Index (F6).

**Ereignisse** (Namen ohne Unterstrich, der Kern erlaubt keinen): `lager.bestand.geaendert` (1), `lager.reservierung.fehlgeschlagen` (3), `lager.mindestbestand.unterschritten` (6), `lager.erwarteterzugang.geaendert` (7).

**Manifest:** Schicht `Abwicklung`; `DependsOn` `material`; `Nutzt` `druck`, ab Paket 2 `vorgang`. Kein Verweis auf `partner`: Name und Prüfung des Eigentümers liefert `IPartnerverzeichnis` aus dem Kern. Ab dann steht `lager` bei `fertigung` unter `Nutzt`.

| Nachbar | Was er vom Lager bekommt | Richtung |
|---|---|---|
| `fertigung` | Entnahme, Rest, Fertigzugang; „Material da?“ vor der Freigabe | ruft `ILagerbuchung`, `IBestandAuskunft` |
| `auftrag`, `angebot` | verfügbar, erwartet; Reservierung nach der Bestätigung; Abgang bei Lieferung | rufen Auskunft und Kommandos. `lager` abonniert **keine** Auftragsereignisse und implementiert `IAuftragsbindung` nicht |
| `qualitaet` | Teilmenge sperren, freigeben, verschrotten | ruft `IBestandssperre`, `ILagerbuchung` |
| `kalkulation` (Verschnittplan `KA31`) | Platten, Reste, Wunschbestand | steht **unter** `lager` und darf es nicht lesen. `kalkulation` definiert den Erweiterungspunkt `IPlattenbestand`, `lager` implementiert ihn |
| `werkzeuge`, `pruefmittel` | nichts | eigener Bestand bleibt dort (entschieden am 28.12.2026). Werkzeuge werden keine Artikel; kein gemeinsamer Lagerort |
| `einkauf` (später) | Wareneingang zur Bestellung, Bedarf aus Mindestbestand, erwarteter Zugang | ruft Kommandos, abonniert die Ereignisse |
| `versand` (später) | Kommissionieren aus Reservierungen, Abgang mit Lieferschein | ruft Kommandos; löst die Handmeldung in `auftrag` ab |
| `faktura` (später) | nichts direkt | rechnet nach Lieferung, nicht nach Bestand |

## 9 Transaktionen

Geprüft am 01.01.2027 gegen `web/src/lib/router.ts`, alle Manifeste und `docs/`: Die Codes sind frei. Vergeben sind im Umfeld `MB56`, `MSC1`–`MSC3`, `MM01`–`MM07`, `OMB1`, `OMB2`.

| Code | Seite | Recht | Paket |
|---|---|---|---|
| `MMBE` | Bestand: Suche nach Artikel, Maß, Charge, Platz, Eigentümer; je Artikel aufklappbar; Sprung zu `MIGO` und `MSC3` | `lager.bestand.sehen` | 1 |
| `MIGO` | Lagerbewegung buchen (Zugang, Entnahme, Umlagerung, Sperren, Zählen), auch am Tablet; `/nMIGO <Code>` öffnet mit dem Gescannten | `lager.bewegung.buchen` | 1 |
| `MB03` | Lagerbeleg anzeigen und zurücknehmen | `lager.bestand.sehen` | 1 |
| `MB51` | Lagerbelege: Verlauf nach Artikel, Charge, Platz, Zeitraum, Bezug | `lager.bestand.sehen` | 1 |
| `LS01`, `LS02`, `LS03` | Lagerplatz anlegen (auch als Reihe, z. B. `R1-01` bis `R1-12`), ändern, anzeigen; Etiketten | `lager.platz.aendern`, Anzeige `lager.bestand.sehen` | 1 |
| `MB21`, `MB22`, `MB23` | Reservierung anlegen, ändern, anzeigen | `lager.reservierung.aendern` | 3 |
| `MI01`, `MI04`, `MI07` | Inventur: Zählliste anlegen, Zählung erfassen, Abweichungen buchen | `lager.inventur.…` | 5 |
| `MD04` | Bestand, Reservierungen und erwartete Zugänge je Artikel über die Zeit | `lager.bestand.sehen` | 6 |
| `MB52` | Bestandsliste mit Wert | `lager.wert.sehen` | 8 |

Auf der Startseite stehen sie in der Gruppe „Material und Partner“ (`web/src/lib/funktionen.ts`).

## 10 Rechte

| Recht | Inhalt | Lager (neu) | Werker | Meister | AV | Vertrieb, Vertriebsleitung | Kalkulator, Qualität, Nur lesen |
|---|---|---|---|---|---|---|---|
| `lager.bestand.sehen` (AmTerminal) | Bestand, Plätze, Belege | x | x | x | x | x | x |
| `lager.bewegung.buchen` (AmTerminal) | Zugang, Entnahme, Umlagerung; eigene Belege vom selben Tag zurücknehmen | x | x | x | x | – | – |
| `lager.bestand.korrigieren` | Anfangsbestand und Abschluss der Erfassung, Zählung, Verschrottung, Sperren und Freigeben, fremde Belege stornieren | x | – | x | – | – | – |
| `lager.platz.aendern` | Lagerplätze pflegen | x | – | x | x | – | – |
| `lager.wert.sehen` (Feldrecht, erst Paket 8) | Werte | – | – | – | – | – | – |

- **Neue Systemrolle „Lager“** in `Systemrollen` (`Berechtigung.cs`) samt Demobenutzer `demo.lager`. Sie bekommt in den Manifesten von `material` (Artikel, Werkstoffe, Chargen und Zeugnisse sehen und anlegen) und `fertigung` (sehen) passende Rechte, keine Kalkulation und keine Kosten. Der Backlog nennt sie „Lager/Einkauf“; „Einkauf“ folgt als eigene Rolle mit `einkauf` (Annahme).
- `POST /belege` prüft das Recht je Buchungsart. Ein Zugang auf einen nicht geführten Artikel braucht nur `lager.bewegung.buchen` (Abschnitt 12).
- Wer einen Beleg gebucht hat, sieht man bei eigenen; bei fremden nur mit `lager.bestand.korrigieren` (S8).
- Rechte späterer Pakete kommen erst mit ihnen ins Manifest: Jeder Schlüssel muss benutzt sein (T11).

## 11 Bedienung und Scannen

**`MIGO` am Tablet** (große Ziele, B13): oben ein Scanfeld, darunter, was erkannt ist, dann sechs Tasten: Einlagern, Entnehmen, Umlagern, Sperren, Zählen, Zurücknehmen. Ohne Recht fehlen Tasten.

| Ablauf | Scans | Klicks | Zahlen |
|---|---|---|---|
| Umlagern (ganze Menge): Charge, neuer Platz | 2 | 1 | 0 |
| Entnehmen für einen Auftrag: Charge, Auftragskarte | 2 | 1 | 1 |
| Zugang Blech ohne Charge: Artikel, Platz | 2 | 1 | 1 |
| Bestand eines Platzes ansehen | 1 | 0 | 0 |

Das sind Zielwerte; der E2E-Test zählt sie nach wie in `fertigung.spec.ts`.

- **Codes:** `LF` + Kürzel = Lagerplatz, `CH` = Charge, `FA` = Auftragskarte. Neu in `Scancode.Arten`: `AR` + Artikelnummer, damit Bleche und Handelsware ohne Charge einen scannbaren Aufkleber haben. `Materialaufkleber.Code` ist dort heute leer. `useScan.ts` muss `LF`, `CH` und `AR` kennen.
- **Fremde Codes** (Prüfmittel, Halter) nennen, was sie sind, und buchen nichts. **Reihenfolge egal:** Platz zuerst oder Ware zuerst. Ein Scan allein bucht nie; erst die Taste bucht.
- **Mehrdeutig:** Liegt ein Artikel an mehreren Plätzen, stehen sie mit Menge zum Antippen da, der älteste Zugang zuerst (`bestand.zugang_am`).
- **Kein Netz:** keine Buchung auf Vorrat; „Noch einmal senden“ mit demselben Schlüssel wie in `CO11`.

**API** (`/api/lager`, ProblemDetails nach T14): `GET /bestand` (seitenweise), `GET /bestand/{artikel}`, `GET /scan?code=`, `POST /belege`, `GET /belege`, `GET /belege/{nummer}`, `POST /belege/{nummer}/storno`, `GET|POST /plaetze`, `GET|PUT|DELETE /plaetze/{kuerzel}`, `GET /plaetze/{kuerzel}/aenderungen`, `POST /plaetze/etiketten`, `POST /anfangsbestand/vorschau`, `POST /anfangsbestand`, `POST /artikel/{nummer}/erfassung-abschliessen`. Endpunkte, die eine Charge anlegen, tragen `.ZweiVerbindungen()`.

## 12 Anfangsbestand und Zugang ohne Einkauf

- **Zählen vor Ort:** Platz scannen, Ware scannen oder suchen, Menge eintippen, „Anfangsbestand“. Danach druckt ein Klick den Aufkleber. Weitere Plätze folgen, wann es passt.
- **„Erfassung abgeschlossen“** in `MMBE`, je Artikel oder für mehrere markierte. Danach gibt es für ihn keinen Anfangsbestand mehr; später Gefundenes ist eine Zählung.
- **Tabelle einfügen** im Büro: Artikel, Index, Charge, Platz, Menge, Einheit. Vorschau mit Fehlern je Zeile, höchstens 500 Zeilen, ganz oder gar nicht; Zahlen wie „1.250“ werden gemeldet, nicht geraten (Muster `Tabelleneinlesen` und `Einlesen` in `werkzeuge`).
- **Vorhandene Chargen:** Die Seite schlägt die „nicht verwendete“ Menge vor; gebucht wird, was gezählt ist. Eine Abweichung ist ein Hinweis, kein Hindernis.
- **Ein Platz genügt zum Start:** Ohne angelegte Plätze bietet `LS01` den Platz „HALLE-1“ an. Ohne Platz lässt sich nichts buchen.
- **Zugang eines noch nicht geführten Artikels** fragt einmal: „Lag davon schon etwas da?“ Gebucht wird in beiden Fällen. Bei Ja gilt der Artikel als „unvollständig“, und Lager oder Meister erfassen den Rest; bei Nein ist er ab jetzt vollständig geführt.

Bis `einkauf` da ist, bleibt „Zugang ohne Bestellung“ mit Lieferant und Lieferscheinnummer als Text der Wareneingang. Danach bleibt er für Muster und Rückgaben.

## 13 Paketschnitt

| Paket | Inhalt | Braucht | Aufwand (grob, unsicher) |
|---|---|---|---|
| **1 Bestand und Buchen** | Modul mit Tabellen aus Abschnitt 4, Plätze, Buchungsarten der Spalte „1“, Storno, Anfangsbestand einzeln und als Tabelle, `MMBE`, `MIGO`, `MB03`, `MB51`, `LS01`–`LS03`, Scannen, Platzetikett, Artikelaufkleber, Rolle Lager, `IBestandAuskunft`. In `material`: Eigentümer der Charge, `ZugangAnlegenAsync`, `LagenAsync`. In `druck`: Platzetikett | Freigabe, Fragen 2–4 | 1 Welle |
| **2 Fertigung** | Abschnitt 7: `ILagerbuchung`, Einsatz, Rest mit Platz, Zugang aus Aufträgen fürs Lager, Ausgleich mit Aufgabe, „Material da?“ an der Freigabe, Eigentümerprüfung, Übergang für laufende Aufträge | 1, Frage 1 | ½–1 Welle |
| **3 Reservierung und Auftrag** | Reservierung je Auftragsposition und Fertigungsauftrag, Regeneratsperre (F11, `IRezyklatPruefung`), „verfügbar“ in Angebot und Auftrag, Fertigteile zum Kundenauftrag, Abgang bei „Lieferung melden“ mit der Frage „aus dem Lager?“ | 2 | 1 Welle |
| **4 Sperrbestand und Prüfung** | `IBestandssperre` für `qualitaet`, Bestandsart „in Prüfung“, Sperrplatz, Befund zu Ware im Regal | 1 | ½ Welle |
| **5 Inventur** | Zähllisten je Platz oder Artikel, ohne Anzeige des Sollbestands, Nachzählung, Abweichungen gesammelt buchen, laufende Inventur | 1 | ½ Welle |
| **6 Bestandswarnung** | Mindest- und Wunschbestand je Lagerartikel, Aufgabe beim Unterschreiten, `MD04`, Bedarf für `einkauf` | 1, besser 3 | ½ Welle |
| **7 Reste, Verschnittplan, Einlagerung** | Reststücke nach Maß suchen, `IPlattenbestand` für `KA31` (Verschnittplan V4), Rest zuerst, Mahlgut aus Abfall; erwarteter Zugang und Einlagerungsauftrag für Platten aus der Pressung ([Verschnittplan](verschnittplan.md) 8); Restpostenliste | 2, 3, 6; `fertigung` Paket 4 für Pressung und Sägeplan | 1–1½ Wellen |
| **8 Bewertung** | Wert je Artikel, `MB52`, Abwertung alter Bestände, Stichtagsliste | `einkauf` (Einstandspreise), Frage 5 | ½–1 Welle |

**Reihenfolge** (verbindlich im [Backlog](../BACKLOG.md)): 1 → 2 → 3, dann `einkauf`, danach 4 (zusammen mit `qualitaet` Stufe 3), 6, 5, 7 (nach `fertigung` Paket 4), 8. Paket 2 soll **direkt** auf 1 folgen: Bis dahin muss eine Entnahme für die Fertigung in `MIGO` von Hand gebucht werden, zusätzlich zum Scan in `CO11`. Sinnvoll ist, diese Zeit zum Erfassen des Anfangsbestands zu nutzen.

**Schritte für Paket 1:**

1. `material`: Spalten `eigentuemer` und `zugangsschluessel` (eindeutig je Mandant), Vererbung an Reststücke, Chargenprüfung lässt Beistellung zu, `IChargen` erweitern, Migration, Tests.
2. `druck`: neuer Vertrag `Platzetikett` (Kürzel, Code `LF…`, Bezeichnung, Bereich) mit `PlatzetikettenAsync` in `IEtikettdruck`. Dann Projekte `TwErp.Lager`, `TwErp.Lager.Contracts`, `tests/TwErp.Lager.Tests` nach dem Muster `Werkzeuge`; eintragen in `TwErp.slnx`, `TwErp.Host.csproj`, `Program.cs` (`ModuleCatalog`).
3. `Domain/`: Bestandsschlüssel, Buchungsregeln, Mengenrechnung, rein und ohne Datenbank (T6).
4. `Persistenz/`: DbContext, Migration, Buchungsdienst, Endpunkte, Demodaten.
5. Oberfläche: `router.ts`, `funktionen.ts`, `hilfe.ts`, `nummern.ts`, `pfad.ts`, `protokoll.ts`, `App.tsx`; Seiten unter `web/src/pages`, Bausteine unter `web/src/components/lager`.
6. Doku im selben Commit (Q7), danach Testrunde als Lagerist im Demomandanten (B3).

## 14 Abnahme Paket 1

Werte von Hand gerechnet (Q5): Blech `20000004` (ohne Chargenpflicht) = 3000 × 1500 × 3 mm × 7,85 g/cm³ = 105,975 kg je Tafel. Rundstahl `20000001` Ø 40 mm: π/4 × 40² × 7,85 ÷ 1000 = 9,8646 kg/m. Ein Sack Granulat `10000001` = 25 kg. Granulat und Rundstahl sind chargenpflichtig. Wo nichts anderes steht, geht es um das Blech mit abgeschlossener Erfassung.

| Nr | Gegeben | Wenn | Dann |
|---|---|---|---|
| 1 | `20000004` ist nicht geführt | Anfangsbestand 12 Stk auf `R1-01` | `MMBE` zeigt 12 Stk, 1.271,7 kg, frei, „unvollständig“; `geführt seit` ist gesetzt; ein Beleg `LB-…` |
| 2 | Nr 1 | 5 Stk entnehmen | 7 Stk, 741,825 kg |
| 3 | 7 Stk | 8 Stk entnehmen | abgelehnt mit „Auf R1-01 liegen 7 Stk“ am Feld Menge, kein Beleg |
| 4 | 12 Stk | zwei Geräte entnehmen gleichzeitig je 8 | genau eine Buchung gelingt, es bleiben 4 |
| 5 | eine Entnahme ist gebucht, die Antwort ging verloren | dasselbe Gerät sendet mit demselben Schlüssel erneut | dieselbe Belegnummer, Bestand nur einmal gesunken |
| 6 | Granulat der Charge `26-000001` auf `R2-01` | Zugang 3 Sack mit neuer Lieferantencharge auf denselben Platz | neue Charge mit 75 kg als eigene Zeile, Summe des Artikels 75 kg höher |
| 7 | Charge `26-000013`, 29,5 m erfasst | 4 m entnehmen | 25,5 m; gerundet 291,006 → 251,547 kg |
| 8 | `20000001` ist chargenpflichtig | Zugang ohne Charge, aber mit Lieferantencharge und Schmelze | Charge ist angelegt, Aufkleber lässt sich drucken, Bestand trägt die Nummer; ohne diesen Weg und ohne Charge abgelehnt |
| 9 | 12 Stk auf `R1-01` | 4 nach `R1-02` umlagern | 8 und 4, Summe 12, **ein** Beleg |
| 10 | 12 Stk frei | 2 mit Grund sperren | 12 vorhanden, 10 verfügbar; Entnahme von 11 abgelehnt |
| 11 | Charge in `MSC2` gesperrt | in `MMBE` ansehen, dann entnehmen | Anzeige „gesperrt“ mit Grund, Entnahme abgelehnt; nach der Freigabe in `MSC2` geht es ohne Lagerbuchung wieder |
| 12 | Entnahme 5 von 12 | Storno | 12, beide Belege verweisen aufeinander, ein zweites Storno wird abgelehnt |
| 13 | 10 Stk, 3 entnommen, dann 5 gezählt | Storno der Entnahme | abgelehnt, Bestand bleibt 5 |
| 14 | 5 Stk auf `R1-01`, `R1-02` leer | 5 auf `R1-01` zählen; danach 2 auf `R1-02` | Beleg „gezählt, keine Abweichung“ ohne Grund; zweite Zählung verlangt einen Grund und legt 2 Stk, 211,95 kg an |
| 15 | Blech, beigestellt von Kunde A | Zugang mit Eigentümer A; dann Zugang mit Charge, aber ohne Eigentümer | Charge entsteht selbsttätig, eigene Zeile „Eigentum Kunde“, nicht in der Summe der eigenen Ware; der zweite Zugang wird abgelehnt |
| 16 | Zeichnungsteil mit Index A und B im Bestand | Liste und Entnahme | getrennte Zeilen; Zugang ohne Index abgelehnt |
| 17 | Vorartikel, Dienstleistung oder gesperrter Artikel | Zugang | abgelehnt mit Grund |
| 18 | Charge mit Bestand | in `MSC2` löschen oder Menge ändern | abgelehnt, Meldung nennt den Lagerbestand |
| 19 | Rolle Werker | `MIGO`, `LS02`, Zählen, Anfangsbestand | buchen ja, Plätze nur ansehen; Zählen und Anfangsbestand fehlen und geben am Server 403 |
| 20 | Tabelle mit 30 Zeilen, eine mit unbekanntem Platz | Vorschau, übernehmen | Zeile markiert, nichts gebucht; nach der Berichtigung alle 30 |
| 21 | Mandant 900 und ein zweiter | derselbe Platz, derselbe Artikel | kein Bestand des anderen sichtbar |
| 22 | beliebige Buchungen | Saldo nachrechnen | Summe der Buchungen = Bestand je Zeile, Menge und Basismenge |
| 23 | Nr 1 | Anfangsbestand 3 Stk auf `R1-02`, Erfassung abschließen, dann noch einer auf `R1-03` | 15 Stk, „unvollständig“ verschwindet; der letzte wird abgelehnt mit Hinweis auf die Zählung |
| 24 | leerer Platz `R1-04` | gleichzeitig sperren und 2 Stk einlagern | genau eines gelingt; nie Bestand auf gesperrtem Platz |
| 25 | neue Charge Granulat über 75 kg, 75 kg im Bestand | 25 kg auf dieselbe Charge zugehen lassen | abgelehnt mit „neue Charge anlegen“ |
| 26 | Zugang 10 Stk, 1 Stk entnommen | Storno des Zugangs | abgelehnt, „noch 9 Stk da“; nichts gebucht |

**Testliste:**

| Ebene | Inhalt |
|---|---|
| Fachlogik (`TwErp.Lager.Tests`) | jede Buchungsart gut und abgelehnt; Referenzwerte oben; Eigenschaftstests (FsCheck): nie unter null, Buchung + Storno = vorher, Umlagerung ändert keine Summe, letzte Entnahme lässt keine Basismenge übrig (100 kg auf 3 Stk: 33,333333 + 33,333334 + 33,333333) |
| Datenbank (`LagerDatenbankTests`) | Nr 4, 5, 12, 21, 22, 24; Eindeutigkeit mit leerer Charge; zwei Belege mit denselben zwei Artikeln in verschiedener Reihenfolge ohne Verklemmung; Protokoll; zwei Verbindungen |
| `material` | Eigentümer vererbt sich an den Rest, nicht an das Los; Charge ohne Chargenpflicht nur mit Eigentümer; `ZugangAnlegenAsync` zweimal, auch gleichzeitig = eine Charge; `LagenAsync` = `LageAsync` je Nummer |
| Host, Architektur | Endpunktschutz, CSRF, Manifest gegen Verweise und T-Codes, Migration passt zum Modell; Start ohne `lager` (T4) |
| Oberfläche | Vitest für Scan, Tasten je Recht, Tabellenvorschau; E2E Lagerist von Anfangsbestand bis Storno mit Klickzählung; axe und Bilder in Hell und Dunkel, 1280 px und 400 px |
| Last | `MMBE` mit 20.000 Bestandszeilen und 200.000 Buchungen unter 1 s |

Jedes Kriterium bekommt seine Zeile in [TESTSTRATEGIE](../TESTSTRATEGIE.md) (Q1).

## 15 Nicht-Ziele, Migration, Annahmen, Risiken

**Nicht-Ziele:** Werkzeug- und Prüfmittelbestand; Bestellung und Lieferantenpreise (`einkauf`); Lieferschein und Packstück (`versand`); Buchhaltungskonten; mehrere Werke; automatische Regale und Staplersteuerung; Lagerplatzoptimierung, Gefahrstoffverwaltung; selbsttätiges Bestellen.

**Migration:** neues Schema, kein Altbestand. Aus vorhandenen Chargen entsteht **kein** Bestand: „nicht verwendet“ ist eine Rechengröße, keine Zählung. `eigentuemer` und `zugangsschluessel` an `material.charge` kommen leer hinzu. Nach dem Update: Rolle „Lager“ vergeben, Plätze anlegen, Etiketten drucken, zählen. ENTWICKLUNG bekommt den Migrationsbefehl für `LagerDbContext`.

**Demodaten** (nur Mandant 900, T17): Plätze `R1-01` bis `R1-06`, `R2-01`, `WE-1`, `SPERR-1`; 12 Tafeln Blech `20000004` ohne Charge; Granulat `26-000001`; Zuschnitte `26-000006`; Rundstahl `26-000013`; die Zuschnitte `26-000008` als Beispiel für eine gesperrte Herkunft (aus `26-000005`); eine Beistellung; ein Storno. Chargenmengen höchstens, was nach Bezügen und `FertigungDemodaten` frei ist.

**Annahmen (selbst entschieden, widerrufbar):**

1. Lagerplätze sind eine flache Liste mit Bereich, kein Baum. Das Kürzel trägt die Ordnung.
2. Beistellung nur mit Charge. Die Nummer entsteht selbsttätig und steht auf dem Aufkleber, der ohnehin „Eigentum Kunde“ zeigen muss.
3. Entnahmevorschlag nach ältestem Zugang, nicht erzwungen. Gemischte Beistellung wie in Abschnitt 6.
4. Keine Buchung in die Vergangenheit; die Zeit setzt der Server. Was später auffällt, steht in der Bemerkung.
5. Kein Mindesthaltbarkeitsdatum in Paket 1 (betrifft Pulverlack; bei Bedarf Feld an der Charge). Der Werker sieht Bestände, aber keine Werte.

**Risiken:**

| Risiko | Gegenmaßnahme |
|---|---|
| Bestand stimmt nach Wochen nicht mehr, weil Entnahmen fehlen | Paket 2 direkt danach; laufende Zählung; Zahl der Ausgleiche und Zählabweichungen je Monat zeigen |
| Stück und kg laufen auseinander | beide Mengen je Zeile, anteiliger Abgang, Eigenschaftstest und Kriterium 22 |
| Zuschnitt zählt als ganze Platte | Umrechnung nur über die Masse (Abschnitt 7), eigener Test |
| Zyklus zwischen Modulen | `lager` kennt weder `fertigung` noch `auftrag`; `ModulgrenzenTests` prüfen es |
| Ein Artikel mit sehr vielen Buchungen wird zum Engpass | Sperre nur je Artikel und kurz; Fremdes vorher lesen; Lasttest |
| Doppelte Führung des Eigentümers | führend ist die Charge; `lager` lehnt Abweichendes ab |

**Widersprüche in den gelesenen Unterlagen und wie dieses Konzept sie löst:**

1. **Eigentümer:** Backlog (Fertigung Paket 2) will ihn an der Charge „vor `lager`“, [Artikelanlage](artikelanlage.md) und ARCHITEKTUR am Bestand. Hier: führend an der Charge, im Bestand mitgeführt.
2. **Richtung:** [Auftrag](auftrag.md) 9 lässt `lager` Auftragsereignisse abonnieren und `IAuftragsbindung` implementieren; der Kommentar an `MaterialZugeordnet` legt dasselbe für die Fertigung nahe. Nach ARCHITEKTUR steht `lager` davor und darf das nicht. Hier: Aufruf von oben.
3. **Verschnittplan:** Abschnitt 8 lässt `kalkulation` (Schicht 3) den Bestand aus Schicht 4 lesen. Hier: Erweiterungspunkt `IPlattenbestand`.
4. **Einheit:** [Kern-Datenmodell](kern-datenmodell.md) führt Bestand in der Basiseinheit. Hier: Bestandseinheit und Basismenge nebeneinander (Abschnitt 3).
5. **„Nutzt“ in ARCHITEKTUR:** Bei `lager` fehlen `druck` und `vorgang`, bei `auftrag` und `angebot` ab Paket 3 `lager`. Mit dem Bau nachziehen.

## 16 Offene Fragen an den Nutzer

**Wann die Antwort nötig ist:** Paket 1 beginnt erst nach der Freigabe dieses Konzepts und den Antworten auf die Fragen 2 bis 4. Frage 1 muss vor Paket 2 beantwortet sein, Frage 5 vor Paket 8. Gibt der Nutzer frei, ohne auf eine Frage einzugehen, gilt dort, was unter „Ohne Antwort“ steht.

1. **Ein Werker scannt Material, das laut System nicht mehr da ist. Soll das Programm ihn stoppen?**
   *Empfehlung: nein.* Das Material liegt sichtbar vor ihm, falsch ist die Zahl im System. Wer hier stoppt, erzieht zum Umgehen. Das Programm bucht weiter, gleicht die fehlende Menge offen aus und gibt dem Lager die Aufgabe „Bestand klären“. *Ohne Antwort:* wird in Paket 2 so gebaut; Gesperrtes bleibt immer gestoppt.
2. **Wie genau sollen Lagerplätze sein: jedes Fach, jedes Regalfeld oder nur „Halle 1“?**
   *Empfehlung: das Regalfeld, bei Platten und Stangen die Ablage.* Man findet die Ware sofort und muss trotzdem selten umbuchen. Jedes Fach einzeln bringt mehr Buchungen als Nutzen, nur die Halle hilft beim Suchen nicht. *Ohne Antwort:* Das Programm lässt jede Feinheit zu; Vorlage und Demodaten zeigen Regalfelder.
3. **Was soll mit Menge geführt werden: alles oder nur das Wichtige?**
   *Empfehlung: Rohmaterial, Platten, Reststücke, Fertigteile, Handelsware und Beistellung.* Schrauben, Putzlappen und ähnliches Kleinmaterial nicht: Jede Entnahme zu buchen kostet mehr als der Artikel. Dafür reicht später „bitte nachbestellen“ am Fach. *Ohne Antwort:* Geführt wird nur, wofür jemand einen Anfangsbestand oder Zugang bucht.
4. **Wer darf einen falschen Bestand berichtigen, und muss ein Zweiter zustimmen?**
   *Empfehlung: Lager und Meister allein, mit Grund, ohne zweite Zustimmung.* Eine Freigabe je Zählfehler hält nur auf; jede Korrektur bleibt mit Namen sichtbar. Für die Jahresinventur in Paket 5 gibt dagegen eine zweite Person die Abweichungen frei. *Ohne Antwort:* wird so gebaut.
5. **Soll das Lager auch den Wert in Euro zeigen, und nach welcher Regel?**
   *Empfehlung: ja, aber erst nach `einkauf`, mit gleitendem Durchschnittspreis.* Vorher fehlen echte Einstandspreise. Der Durchschnitt glättet Schwankungen bei Granulat und Stahl. Für Inventurwert und Abwertung sollte die Steuerberatung die Regel vorher bestätigen. *Ohne Antwort:* Pakete 1 bis 7 zeigen nur Mengen; Paket 8 beginnt nicht ohne Antwort.
