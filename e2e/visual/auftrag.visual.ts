import type { Page } from '@playwright/test'
import { authDatei } from '../anmeldung-zustand'
import { AUFTRAGSANSICHTEN, oeffneVersandtermine } from '../auftrag-ansichten'
import { expect, mitDatenbank, OHNE_DB, test } from '../fixtures'

// Visuelle Regression Aufträge in Hell und Dunkel, die Seiten mit Tabelle auch bei 1280 px; vorher Demomandant zurücksetzen.
// Als Verwaltung: Nach einem Fehlschlag läuft das auch vor den Bildern der Arbeitsvorbereitung noch einmal.
test.beforeAll(async ({ request, playwright, baseURL }) => {
  if (!(await mitDatenbank(request))) return
  const admin = await playwright.request.newContext({ baseURL, storageState: authDatei('admin'), extraHTTPHeaders: { 'X-TW-Anfrage': '1' } })
  expect((await admin.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
  await admin.dispose()
})
const bild = async (page: Page, datei: string) => {
  await page.waitForLoadState('networkidle')
  await page.evaluate(() => document.fonts.ready)
  await expect(page).toHaveScreenshot(`${datei}.png`, { mask: [page.locator('#card-aenderungen'), page.locator('.tw-vo-zuletzt .tw-caption')] })
}

for (const theme of ['light', 'dark'] as const) {
  for (const a of AUFTRAGSANSICHTEN) {
    test(`Aufträge ${a.name} ${theme}`, async ({ page, request }) => {
      test.skip(!(await mitDatenbank(request)), OHNE_DB)
      await a.open(page, theme)
      await bild(page, `auftrag-${a.name}-${theme}`)
    })
  }
}
for (const a of AUFTRAGSANSICHTEN.filter((x) => ['liste', 'neu', 'termine', 'fehler', 'abgleich', 'zuordnen', 'aendern', 'teilgeliefert', 'versandtermine', 'wiederholen', 'kunde'].includes(x.name))) {
  test(`Aufträge ${a.name} 1280`, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    await page.setViewportSize({ width: 1280, height: 800 })
    await a.open(page, 'light')
    await bild(page, `auftrag-${a.name}-1280`)
  })
}
test.describe('als Arbeitsvorbereitung', () => {
  test.use({ rolle: 'av' })
  test('Aufträge Termine ohne Preise', async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    await AUFTRAGSANSICHTEN.find((a) => a.name === 'termine')?.open(page, 'light')
    await expect(page.getByText('Preis EUR')).toHaveCount(0)
    await bild(page, 'auftrag-termine-av-light')
  })
  test('Aufträge Versandtermine ohne Preise', async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    await oeffneVersandtermine(page, 'dark', false)
    await expect(page.getByText('€')).toHaveCount(0)
    await page.setViewportSize({ width: 1280, height: 800 })
    await bild(page, 'auftrag-versandtermine-av-dark')
  })
  test('Aufträge Antrag ohne Preise', async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    await AUFTRAGSANSICHTEN.find((a) => a.name === 'antrag')?.open(page, 'light')
    await expect(page.getByRole('button', { name: 'Stand und Termine melden' })).toBeVisible()
    await bild(page, 'auftrag-antrag-av-light')
  })
})
