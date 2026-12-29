import { pruefeArbeitskopie, pruefePraefix } from './tools/datenbank.mjs'

// Gemeinsamer Teil von playwright.config.ts und playwright.visual.config.ts: der .NET-Host als webServer.
// Erwartet die gebaute Oberfläche in src/Host/TwErp.Host/wwwroot (npm run build). dotnet kommt aus dem PATH.
// Port über TW_E2E_PORT änderbar, falls 5080 belegt ist (z. B. durch eine laufende Testversion).
// Mehrere Arbeitskopien gleichzeitig (docs/ENTWICKLUNG.md „Mehrere Arbeitskopien“): je Kopie eigener Port und mit TW_E2E_SCHEMA ein
// eigenes Schemapräfix, also eigene Demodaten, Benutzer und Sitzungen.
export const BASE_URL = `http://localhost:${process.env.TW_E2E_PORT || '5080'}`
const schema = process.env.TW_E2E_SCHEMA || ''
pruefeArbeitskopie()
if (schema) {
  pruefePraefix(schema)
  // Ein laufender Host auf demselben Port wird wiederverwendet; auf 5080 wäre es der einer anderen Arbeitskopie mit deren Daten.
  if (!process.env.TW_E2E_PORT) throw new Error('TW_E2E_SCHEMA braucht einen eigenen Port: TW_E2E_PORT setzen (z. B. 5082).')
}

export const webServer = {
  // TW_E2E_GEBAUT=1: Der Host ist schon gebaut (tools/bilder.mjs startet zwei zugleich, die sich beim Bauen in die Quere kämen).
  command: `dotnet run --project src/Host/TwErp.Host --no-launch-profile${process.env.TW_E2E_GEBAUT === '1' ? ' --no-build' : ''}`,
  url: `${BASE_URL}/health`,
  reuseExistingServer: !process.env.CI,
  timeout: 180_000,
  stdout: 'ignore' as const,
  stderr: 'pipe' as const,
  env: {
    ASPNETCORE_URLS: BASE_URL,
    ASPNETCORE_ENVIRONMENT: 'Development',
    DOTNET_CLI_TELEMETRY_OPTOUT: '1',
    // Viele Anmeldungen je Lauf (global-setup, anmeldung.spec): Ratenbegrenzung aus.
    Anmeldung__AnmeldungenJeMinute: '0',
    // Mehrere Arbeitskopien teilen sich einen Datenbankserver mit 100 Verbindungen.
    Datenbank__Poolgrenze: '25',
    ...(schema ? { Datenbank__SchemaPraefix: schema } : {}),
  },
}

export const viewport = { width: 1707, height: 960 }
