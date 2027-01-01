import type { Page } from '@playwright/test'
import { authDatei } from '../anmeldung-zustand'
import { expect, mitDatenbank, OHNE_DB, test } from '../fixtures'
import { RAHMENAUFTRAGSANSICHTEN } from '../rahmenauftrag-ansichten'

// Visuelle Regression Rahmen und Abruf in Hell und Dunkel, die Seiten mit Tabelle auch bei 1280 px; vorher Demomandant zurücksetzen.
test.beforeAll(async ({ request, playwright, baseURL }) => {
  if (!(await mitDatenbank(request))) return
  const admin = await playwright.request.newContext({ baseURL, storageState: authDatei('admin'), extraHTTPHeaders: { 'X-TW-Anfrage': '1' } })
  expect((await admin.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
  await admin.dispose()
})
const bild = async (page: Page, datei: string) => {
  await page.waitForLoadState('networkidle')
  await page.evaluate(() => document.fonts.ready)
  await expect(page).toHaveScreenshot(`${datei}.png`, { mask: [page.locator('#card-aenderungen')] })
}

for (const theme of ['light', 'dark'] as const) {
  for (const a of RAHMENAUFTRAGSANSICHTEN) {
    test(`Rahmenauftrag ${a.name} ${theme}`, async ({ page, request }) => {
      test.skip(!(await mitDatenbank(request)), OHNE_DB)
      await a.open(page, theme)
      await bild(page, `rahmenauftrag-${a.name}-${theme}`)
    })
  }
}
for (const a of RAHMENAUFTRAGSANSICHTEN.filter((x) => ['liste', 'auslaufend', 'anlegen', 'abruf'].includes(x.name))) {
  test(`Rahmenauftrag ${a.name} 1280`, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    await page.setViewportSize({ width: 1280, height: 800 })
    await a.open(page, 'light')
    await bild(page, `rahmenauftrag-${a.name}-1280`)
  })
}
test.describe('als Arbeitsvorbereitung', () => {
  test.use({ rolle: 'av' })
  test('Rahmenauftrag ohne Preise', async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    await RAHMENAUFTRAGSANSICHTEN.find((a) => a.name === 'rahmen')?.open(page, 'light')
    await expect(page.getByText('€')).toHaveCount(0)
    await bild(page, 'rahmenauftrag-rahmen-av-light')
  })
})
