import type { Page } from '@playwright/test'
import { authDatei } from '../anmeldung-zustand'
import { FERTIGUNGSANSICHTEN } from '../fertigung-ansichten'
import { expect, mitDatenbank, OHNE_DB, test } from '../fixtures'

// Visuelle Regression Fertigung in Hell und Dunkel, dazu 1280 px und das Rückmelden auf dem Tablet hochkant; vorher Demomandant zurücksetzen.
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
const auf = (name: string, theme: 'light' | 'dark', datei: string, breite?: { width: number; height: number }) => {
  test(datei, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    if (breite) await page.setViewportSize(breite)
    await FERTIGUNGSANSICHTEN.find((a) => a.name === name)?.open(page, theme)
    await bild(page, datei)
  })
}
for (const { name } of FERTIGUNGSANSICHTEN) {
  auf(name, 'light', `fertigung-${name}-light`)
  auf(name, 'dark', `fertigung-${name}-dark`)
  auf(name, 'light', `fertigung-${name}-1280`, { width: 1280, height: 800 })
}
for (const name of ['vorrat', 'melden', 'liegen', 'fehlen', 'abweichung', 'material', 'rest', 'charge']) auf(name, 'light', `fertigung-${name}-hochkant`, { width: 800, height: 1280 })
