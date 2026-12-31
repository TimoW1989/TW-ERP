import type { Page } from '@playwright/test'
import { authDatei } from '../anmeldung-zustand'
import { expect, mitDatenbank, OHNE_DB, test } from '../fixtures'
import { RUESTANSICHTEN } from '../ruesten-ansichten'
import { verdecke } from './verdecken'

// Visuelle Regression Rüsten, Magazin und Werkzeugausgabe (WZ25, WZ27, WZ31): Tablet hochkant in Hell und Dunkel, dazu Maschinen-PC und schmales Gerät; vorher Demomandant zurücksetzen.
test.beforeAll(async ({ request, playwright, baseURL }) => {
  if (!(await mitDatenbank(request))) return
  const admin = await playwright.request.newContext({ baseURL, storageState: authDatei('admin'), extraHTTPHeaders: { 'X-TW-Anfrage': '1' } })
  expect((await admin.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
  await admin.dispose()
})
const bild = async (page: Page, datei: string) => {
  await page.waitForLoadState('networkidle')
  await page.evaluate(() => document.fonts.ready)
  // Zeitpunkte wandern mit dem Tag.
  await verdecke(page, '[data-tag]')
  await expect(page).toHaveScreenshot(`${datei}.png`)
}
const auf = (name: string, theme: 'light' | 'dark', datei: string, breite: { width: number; height: number }) => {
  test(datei, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    await page.setViewportSize(breite)
    await RUESTANSICHTEN.find((a) => a.name === name)?.open(page, theme)
    await bild(page, datei)
  })
}
for (const { name } of RUESTANSICHTEN) {
  auf(name, 'light', `ruesten-${name}-hochkant`, { width: 800, height: 1280 })
  auf(name, 'dark', `ruesten-${name}-dunkel`, { width: 800, height: 1280 })
}
for (const name of ['liste', 'magazin', 'halter']) {
  auf(name, 'light', `ruesten-${name}-1280`, { width: 1280, height: 800 })
  auf(name, 'light', `ruesten-${name}-schmal`, { width: 400, height: 800 })
}
