import type { Page } from '@playwright/test'
import { authDatei } from '../anmeldung-zustand'
import { PRUEFMITTELANSICHTEN } from '../pruefmittel-ansichten'
import { expect, mitDatenbank, OHNE_DB, test } from '../fixtures'

// Visuelle Regression Prüfmittel in Hell und Dunkel, dazu 1280 px und das Sperren auf dem Tablet hochkant; vorher Demomandant zurücksetzen.
// Zwei Ansichten zeigen abgelehnte Eingaben.
test.use({ expectedConsoleErrors: [/status of 400 .*\/api\/pruefmittel\//] })
test.beforeAll(async ({ request, playwright, baseURL }) => {
  if (!(await mitDatenbank(request))) return
  const admin = await playwright.request.newContext({ baseURL, storageState: authDatei('admin'), extraHTTPHeaders: { 'X-TW-Anfrage': '1' } })
  expect((await admin.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
  await admin.dispose()
})
// Die Fristen der Demodaten zählen ab heute, das Protokoll überdauert das Zurücksetzen.
const BEWEGLICH = '#card-aenderungen, [data-tag], .tw-objhead-figures, .tw-objbody .tw-message, input[type=date], #pm-ueber-bis-hint, #card-pm-meldungen .tw-caption, #card-pm-vorgaenge td'
const bild = async (page: Page, datei: string) => {
  await page.waitForLoadState('networkidle')
  await page.evaluate(() => document.fonts.ready)
  await expect(page).toHaveScreenshot(`${datei}.png`, { mask: [page.locator(BEWEGLICH)] })
}
const auf = (name: string, theme: 'light' | 'dark', datei: string, breite?: { width: number; height: number }) => {
  test(datei, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    if (breite) await page.setViewportSize(breite)
    await PRUEFMITTELANSICHTEN.find((a) => a.name === name)?.open(page, theme)
    await bild(page, datei)
  })
}
for (const { name } of PRUEFMITTELANSICHTEN) {
  auf(name, 'light', `pruefmittel-${name}-light`)
  auf(name, 'dark', `pruefmittel-${name}-dark`)
  auf(name, 'light', `pruefmittel-${name}-1280`, { width: 1280, height: 800 })
}
for (const name of ['sperren']) auf(name, 'light', `pruefmittel-${name}-hochkant`, { width: 800, height: 1280 })
