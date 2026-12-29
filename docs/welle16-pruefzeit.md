# Welle 16: kürzere Prüfläufe

Notizen zum Zweig `welle16/pruefzeit`. Wie geprüft wird, steht in der [Teststrategie](TESTSTRATEGIE.md#prüfung-in-teilen) und in [Entwicklung](ENTWICKLUNG.md).

## Datenbanktests: wo die Zeit bleibt

Rund sechzig Testhosts starten nacheinander und nebeneinander in einem Prozess. Vom Prozessor gingen 283 von 394 Sekunden ins Übersetzen von Code, kaum etwas in die Migrationen.
Zwölf Klassen mit 107 Tests, derselbe Rechner, je Lauf nur eine Änderung:

| Änderung | Dauer |
|---|---|
| Ausgangsstand | 135 s |
| Schemas aus einer Vorlage kopieren statt migrieren | 111 s |
| Speicherbereinigung in vier Bereichen (`gcServer`) | 106 s |
| ohne Optimieren (`JITMinOpts`) | 93 s |
| beides zusammen (**übernommen**) | 70 s |

Verworfen:

- **Vorlage:** zusammen mit den Laufzeiteinstellungen kein Gewinn mehr (454 s gegen 437 s im ganzen Lauf). Außerdem veränderte die Kopie Zeilenumbrüche. Die Klassen gehen deshalb
  weiter alle den echten Weg über die Migrationen.
- **`synchronous_commit=off`:** kein messbarer Unterschied (104 s gegen 105 s).

Der ganze Lauf der Datenbanktests, allein auf demselben Rechner: vorher 12 min 25 s (607 Tests), danach 7 min 1 s (631 Tests).

## Bildvergleich

Bleibt ein Lauf mit einem Worker am Arbeitsplatz. Zwei Hälften mit eigenem Host waren vorbereitet, dass sie dieselben Ergebnisse liefern, ist aber nicht belegt; deshalb nicht übernommen.

## Speicher

Der Testprozess wächst weiterhin auf über 5 GB. Zwei Annahmen sind geprüft:

- EF Core hält Modelle beendeter Hosts nicht fest. Ein Aufräumer dafür änderte nichts und ist wieder draußen.
- Fest bleibt das Gerüst jedes Hosts: Die Ratenbegrenzung von ASP.NET Core legt je Host einen Zeitgeber an und beendet ihn nie (`System.Threading.RateLimiting`). Im Betrieb gibt es einen
  Host je Prozess, dort ist das ohne Belang. Von außen ist es nicht mit wenig Aufwand zu lösen; wie viel davon auf das Gerüst entfällt, ist nicht gemessen.

Auf GitHub verteilt sich der Lauf auf vier Prozesse mit je einem Viertel der Tests.

## Läufer von GitHub

Stand der offiziellen Seiten, Dezember 2026: Für öffentliche Repositories sind die Standardläufer kostenlos und nicht begrenzt, mit 4 Kernen und 16 GB
([Läufer](https://docs.github.com/en/actions/reference/runners/github-hosted-runners)). Im freien Konto laufen höchstens 20 Aufträge nebeneinander, jeder höchstens 6 Stunden
([Grenzen](https://docs.github.com/en/actions/reference/limits)). Die Prüfung braucht zwölf.

## Push-Hook

Eingebaut am 29.12.2026, vom Inhaber freigegeben: Prüfzweige werden vor dem Push nur gebaut. `main` und Tags laufen nur noch mit den
Windows-Tests, wenn genau dieser Commit auf GitHub schon grün war, sonst voll. Entscheidung und Tests: `tools/push-umfang.mjs`.
