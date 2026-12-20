# Teststrategie TW-ERP

**Regel: Jedes Akzeptanzkriterium braucht einen Test.** Ein Kriterium gilt erst als erfüllt, wenn ein Test es prüft (Unit, E2E, a11y oder Visual) und dieser Test grün ist.

Alle Befehle an der Wurzel `D:\TW-ERP`. `dotnet` kommt aus dem PATH. Die Skriptnamen sind ein Vertrag: die CI ruft sie so auf.

| Stufe | Befehl | Was | Wann |
| --- | --- | --- | --- |
| Typprüfung | `npm run typecheck` | `tsc --noEmit` für `web/`, `e2e/` und die Konfigurationen | jede Änderung, CI |
| Lint | `npm run lint` | ESLint (typescript-eslint, react-hooks, `--max-warnings 0`), danach `tools/lint-design.mjs`: keine festen Farben, Abstände/Radien/Schriftgrößen nur über Tokens oder 0, nur bekannte Tokens (CSS in `web/src/styles`, `style`-Attribute in TSX; `tokens.css` ausgenommen) | jede Änderung, CI |
| Kontrast | `npm run contrast` | WCAG-Kontrast aller Text-Flächen-Paare aus `design/tokens.json` in Hell und Dunkel (Text 4,5:1, Feldrand und Fokus 3:1); Exit 1 bei Verstoß | Änderung an Tokens, CI |
| Unit | `npm test` | Vitest: `web/src/**/*.test.ts(x)` (jsdom per Kopfzeile) und `tools/**/*.test.mjs`; TZ Europe/Berlin; Eigenschaftstests mit fast-check | jede Änderung, CI |
| Abdeckung | `npm run coverage` | Vitest mit v8, Bericht in `coverage/`, keine Schwellen | bei Bedarf |
| Mutation | `npm run test:mutation` | Stryker auf `web/src/lib/**`, Bericht in `reports/mutation/` | vor Freigaben, bei Änderungen an `lib/` |
| Build | `npm run build` | Tokens erzeugen, Vite baut nach `src/Host/TwErp.Host/wwwroot` | vor E2E/Visual |
| E2E + a11y | `npm run test:e2e` (`test:e2e:nobuild` ohne Build) | Playwright/Chromium gegen den echten .NET-Host (startet selbst, lokal wird ein laufender Host auf 5080 wiederverwendet), 1707×960, 4 Worker, 1 Retry; jeder Test scheitert bei Konsolen- oder Seitenfehlern. `e2e/a11y.spec.ts`: axe auf Launchpad und Kalkulation in Hell und Dunkel, critical/serious scheitern | jede Änderung an Oberfläche oder API, CI |
| Visual | `npm run test:visual` (`test:visual:update` erneuert Baselines) | `toHaveScreenshot` (maxDiffPixels 200, threshold 0.2) für Launchpad und Kalkulation in Hell und Dunkel; Baselines `e2e/visual/__screenshots__/*-win32.png`, unter Windows erzeugt und eingecheckt | Änderung am Aussehen; nach gewollter Änderung `:update` und Bilder prüfen |
| Gesamt | `npm run test:all` | einmal bauen, dann `dotnet test TwErp.slnx`, E2E und Visual; Zusammenfassung mit Testzahlen | vor dem Einchecken größerer Änderungen |

Einmalig nach `npm ci`: `npx playwright install chromium`.

## Akzeptanzkriterien der ersten Oberfläche und ihre Tests

| Kriterium | Test |
| --- | --- |
| Launchpad zeigt Mandant und DEMO-Kennzeichen | `e2e/app.spec.ts` „lädt mit Mandant und DEMO-Kennzeichen“ |
| Kachel KA01 öffnet die Kalkulation | „Kachel öffnet die Kalkulation“ |
| `/nKA01` im Transaktionscode-Feld | „Transaktionscode /nKA01 …“, `router.test.ts` |
| Losgröße 50 → 25,03 €, 1 → höherer Preis, 0 → Meldung des Servers | `e2e/app.spec.ts` (Kalkulation), `api.test.ts` |
| Zahlen deutsch (1.234,56 €) | `format.test.ts` (inkl. fast-check) |
| Kalkulationsschema mit Rechenweg, Zwischensummen, Ergebnis | `CalcSchema.test.tsx` |
| Hell/Dunkel umschaltbar und gemerkt | „Theme-Umschalter …“, `theme.test.ts` |
| Kein Seitenscrollen bei 1707×960 auf dem Launchpad | „kein Seitenscrollen bei 1707×960“ |
| Barrierefreiheit, Kontrast | `e2e/a11y.spec.ts`, `npm run contrast` |
| Nur Tokens im eigenen CSS | `npm run lint` (`tools/lint-design.test.mjs`) |
