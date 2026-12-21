import { defineConfig, devices } from '@playwright/test'
import { authDatei } from './e2e/anmeldung-zustand'
import { BASE_URL, viewport, webServer } from './playwright.shared'

// E2E gegen den echten .NET-Host mit gebauter Oberfläche. `npm run test:e2e` baut vorher,
// `npm run test:e2e:nobuild` testet den vorhandenen Stand in wwwroot.
export default defineConfig({
  testDir: 'e2e',
  testMatch: '**/*.spec.ts',
  outputDir: 'test-results/e2e',
  fullyParallel: true,
  workers: Number(process.env.TW_E2E_WORKERS) || 4,
  retries: 1,
  timeout: 60_000,
  expect: { timeout: 10_000 },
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
    actionTimeout: 10_000,
  },
})
