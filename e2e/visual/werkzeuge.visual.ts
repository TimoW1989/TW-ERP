import type { Page } from '@playwright/test'
import { authDatei } from '../anmeldung-zustand'
import { WERKZEUGANSICHTEN } from '../werkzeuge-ansichten'
import { expect, mitDatenbank, OHNE_DB, test } from '../fixtures'

// Visuelle Regression Werkzeuge in Hell und Dunkel, dazu 1280 px, Entnehmen auf dem Tablet hochkant und auf dem schmalen Gerät; vorher Demomandant zurücksetzen.
// Eine Ansicht zeigt abgelehnte Eingaben.
test.use({ expectedConsoleErrors: [/status of 400 .*\/api\/werkzeuge\//] })
test.beforeAll(async ({ request, playwright, baseURL }) => {
  if (!(await mitDatenbank(request))) return
  const admin = await playwright.request.newContext({ baseURL, storageState: authDatei('admin'), extraHTTPHeaders: { 'X-TW-Anfrage': '1' } })
  expect((await admin.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
  await admin.dispose()
})
// Zeitpunkte wandern mit dem Tag: Sie bekommen festen Text statt einer Maske, die auch über Dialogen läge. Einzige Stelle dafür.
const BEWEGLICH = '[data-tag], [aria-labelledby=card-aenderungen] .tw-card-body, [aria-labelledby=card-wz-buchungen] .tw-caption:last-child, [aria-labelledby=card-wl-versionen] .tw-caption'
const verdecke = (page: Page) => page.locator(BEWEGLICH).evaluateAll((alle) => { for (const e of alle) e.textContent = 'TT.MM.JJ, HH:MM' })
const bild = async (page: Page, datei: string) => {
  await page.waitForLoadState('networkidle')
  await page.evaluate(() => document.fonts.ready)
  await verdecke(page)
  await expect(page).toHaveScreenshot(`${datei}.png`)
}
const auf = (name: string, theme: 'light' | 'dark', datei: string, breite?: { width: number; height: number }) => {
  test(datei, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    if (breite) await page.setViewportSize(breite)
    await WERKZEUGANSICHTEN.find((a) => a.name === name)?.open(page, theme)
    await bild(page, datei)
  })
}
for (const { name } of WERKZEUGANSICHTEN) {
  auf(name, 'light', `werkzeuge-${name}-light`)
  auf(name, 'dark', `werkzeuge-${name}-dark`)
  auf(name, 'light', `werkzeuge-${name}-1280`, { width: 1280, height: 800 })
}
for (const name of ['anzeigen', 'entnehmen']) {
  auf(name, 'light', `werkzeuge-${name}-hochkant`, { width: 800, height: 1280 })
  auf(name, 'light', `werkzeuge-${name}-schmal`, { width: 400, height: 800 })
}
