import type { Page } from '@playwright/test'
import { authDatei } from '../anmeldung-zustand'
import { expect, listenzeilen, mitDatenbank, OHNE_DB, test } from '../fixtures'
import { RUECKFRAGENANSICHTEN } from '../rueckfragen-ansichten'

// Visuelle Regression der Rückfragen in Hell und Dunkel, dazu 1366 px am Schreibtisch und das Tablet hochkant in der Werkstatt. Vorher Demomandant zurücksetzen; danach stehen die zwei Demofragen offen da.
test.beforeAll(async ({ playwright, baseURL }) => {
  const admin = await playwright.request.newContext({ baseURL, storageState: authDatei('admin'), extraHTTPHeaders: { 'X-TW-Anfrage': '1' } })
  if (await mitDatenbank(admin)) {
    expect((await admin.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
    await expect.poll(async () => (await listenzeilen<{ rueckfrage?: string }>(admin, '/api/vorgang/aufgaben?sicht=Alle')).filter((a) => a.rueckfrage).length, { timeout: 20_000 }).toBe(3)
  }
  await admin.dispose()
})
const bild = async (page: Page, datei: string) => {
  await page.waitForLoadState('networkidle')
  await page.evaluate(() => document.fonts.ready)
  // Das Änderungsprotokoll überdauert das Zurücksetzen.
  await page.addStyleTag({ content: 'section:has(> header #card-aenderungen) { display: none }' })
  await expect(page).toHaveScreenshot(`${datei}.png`)
}
for (const { name, rolle, geraet, open } of RUECKFRAGENANSICHTEN) {
  test.describe(name, () => {
    test.use({ rolle })
    const auf = (theme: 'light' | 'dark', zusatz: string, groesse?: { width: number; height: number }) => test(`rueckfragen-${name}-${zusatz}`, async ({ page, request }) => {
      test.skip(!(await mitDatenbank(request)), OHNE_DB)
      if (groesse) await page.setViewportSize(groesse)
      await open(page, theme)
      await bild(page, `rueckfragen-${name}-${zusatz}`)
    })
    auf('light', 'light')
    auf('dark', 'dark')
    if (geraet) auf('light', 'hochkant', { width: 800, height: 1280 })
    else auf('light', '1366', { width: 1366, height: 768 })
  })
}
