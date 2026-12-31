import { defineConfig, devices } from '@playwright/test'
import { authDatei } from './e2e/anmeldung-zustand'
import { BASE_URL, viewport, webServer } from './playwright.shared'

// Wie lange auf etwas gewartet wird, bevor es als ausgeblieben gilt. Langsame Läufer bekommen mehr (mac.yml), geprüft wird dasselbe.
const frist = Number(process.env.TW_E2E_FRIST) || 10_000

// E2E gegen den echten .NET-Host mit gebauter Oberfläche. `npm run test:e2e` baut vorher,
// `npm run test:e2e:nobuild` testet den vorhandenen Stand in wwwroot.
export default defineConfig({
  testDir: 'e2e',
  testMatch: '**/*.spec.ts',
  outputDir: 'test-results/e2e',
  fullyParallel: true,
  workers: Number(process.env.TW_E2E_WORKERS) || 4,
  retries: 1,
  timeout: 6 * frist,
  expect: { timeout: frist },
  forbidOnly: !!process.env.CI,
  reporter: [['list']],
  webServer,
  globalSetup: './e2e/global-setup.ts',
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'], viewport } }],
  use: {
    baseURL: BASE_URL,
    // Standard: angemeldet als Demo-Administrator (alle Kacheln); andere Rollen per test.use({ rolle }).
    storageState: authDatei('admin'),
    locale: 'de-DE',
    timezoneId: 'Europe/Berlin',
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
    actionTimeout: frist,
  },
})
