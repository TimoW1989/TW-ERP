import { defineConfig, devices } from '@playwright/test'
import { authDatei } from './e2e/anmeldung-zustand'
import { BASE_URL, viewport, webServer } from './playwright.shared'

// Visuelle Regressionstests (`npm run test:visual`), getrennt von den E2E-Tests (*.visual.ts statt *.spec.ts).
// Baselines: e2e/visual/__screenshots__/<name>-<plattform>.png, erzeugt unter Windows (win32) und eingecheckt.
export default defineConfig({
  testDir: 'e2e/visual',
  testMatch: '**/*.visual.ts',
  outputDir: 'test-results/visual',
  snapshotPathTemplate: '{testDir}/__screenshots__/{arg}-{platform}{ext}',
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
    baseURL: BASE_URL,
    // Standard: angemeldet als Demo-Administrator (alle Kacheln); andere Rollen per test.use({ rolle }).
    storageState: authDatei('admin'),
    locale: 'de-DE',
    timezoneId: 'Europe/Berlin',
    trace: 'retain-on-failure',
    actionTimeout: 10_000,
  },
})
