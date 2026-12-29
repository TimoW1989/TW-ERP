import { defineConfig, devices } from '@playwright/test'
import { authDatei } from './e2e/anmeldung-zustand'
import { BASE_URL, viewport, webServer } from './playwright.shared'

// Visuelle Regressionstests (`npm run test:visual`), getrennt von den E2E-Tests (*.visual.ts statt *.spec.ts).
// Baselines: e2e/visual/__screenshots__/<name>-<herkunft>.png, eingecheckt; „win32“ mit dem Browser unter Windows, „container“ mit dem aus tools/bilder.mjs.
const browser = process.env.TW_BILDER_BROWSER
const vorlagen = process.env.TW_BILDER_ORDNER || '{testDir}/__screenshots__'
export default defineConfig({
  testDir: 'e2e/visual',
  testMatch: '**/*.visual.ts',
  outputDir: 'test-results/visual',
  snapshotPathTemplate: `${vorlagen}/{arg}-${browser ? 'container' : '{platform}'}{ext}`,
  fullyParallel: false,
  workers: 1,
  retries: 0,
  timeout: 60_000,
  forbidOnly: !!process.env.CI,
  reporter: [['list']],
  webServer,
  globalSetup: './e2e/global-setup.ts',
  expect: {
    timeout: 10_000,
    toHaveScreenshot: { maxDiffPixels: 200, threshold: 0.2, animations: 'disabled', caret: 'hide', scale: 'css' },
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'], viewport } }],
  use: {
    // Der Host läuft hier, der Browser im Container; dessen Aufrufe an localhost kommen über die Verbindung zurück.
    ...(browser ? { connectOptions: { wsEndpoint: browser, exposeNetwork: '<loopback>' } } : {}),
    baseURL: BASE_URL,
    // Standard: angemeldet als Demo-Administrator (alle Kacheln); andere Rollen per test.use({ rolle }).
    storageState: authDatei('admin'),
    locale: 'de-DE',
    timezoneId: 'Europe/Berlin',
    trace: 'retain-on-failure',
    actionTimeout: 10_000,
  },
})
