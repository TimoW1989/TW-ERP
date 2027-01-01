# TW-ERP

ERP für Lohn- und Blechfertigung (Drehen, Fräsen, Schweißen, Lasern, Kanten) mit starker Kalkulation, klassischer
ERP-Bedienung mit Transaktionscodes (T-Codes) und Einzelplatz- wie Serverbetrieb. Modularer Monolith: .NET-Host mit Fachmodulen, React-Oberfläche, PostgreSQL.

**Vor jeder Arbeit lies** `docs/LEITPLANKEN.md`, `docs/ENTWICKLUNG.md` (Abschnitt „Vorgehen je Modul“) und
`docs/ARCHITEKTUR.md`; Arbeitsliste: `docs/BACKLOG.md`, Testzuordnung: `docs/TESTSTRATEGIE.md`.

## Prüfstufen (an der Wurzel)

```powershell
dotnet format TwErp.slnx --verify-no-changes
dotnet build TwErp.slnx -c Release          # 0 Warnungen
dotnet test TwErp.slnx
npm run typecheck; npm run lint; npm run contrast; npm test
npm run test:all                             # Build, .NET-Tests, E2E, Visual
powershell -ExecutionPolicy Bypass -File tools-dotnet/freigabe.ps1
```

## Regeln

- Keine Geschäftsinhalte, Firmennamen (Kunden, Lieferanten, Hersteller, frühere Arbeitgeber) und keine
  Heimnetzdaten (Hosts, IPs, Domain, E-Mail-Adressen) ins Repo; das gehört ins private Repo `TW-ERP-intern`.
- Keine Secrets: Passwörter, Verbindungsdaten und Tokens nur in User Secrets oder lokaler Konfiguration, nie im Log.
- Nie `--no-verify`; Hooks und Prüfstufen werden nicht übersprungen.
- Arbeiten mehrere Agenten gleichzeitig, committet und pusht nur der leitende. Ob ohne Rückfrage gepusht werden darf, legt der Nutzer fest (interne Übergabe); `main` nimmt nur geprüfte Commits an.
- Zeilenenden und Zeichensatz nach `.gitattributes` und `.editorconfig` (Regel LF, `*.ps1` CRLF).
