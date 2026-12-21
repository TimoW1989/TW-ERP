import { expect, mitDatenbank, OHNE_DB, openArbeitsplaetze, openArbeitsplatz, test } from '../fixtures'

// Visuelle Regression: Arbeitsplatzliste und Arbeitsplatz 3101 in Hell und Dunkel (1707×960).
// Vorher Demomandant zurücksetzen (E2E-Läufe hinterlassen sonst evtl. Daten), Datum fest auf Mi, 24.03.2027.
test.beforeAll(async ({ request }) => {
  if (await mitDatenbank(request)) expect((await request.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
})

for (const theme of ['light', 'dark'] as const) {
  test(`Arbeitsplätze ${theme}`, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    await openArbeitsplaetze(page, theme)
    await page.waitForLoadState('networkidle')
    await page.evaluate(() => document.fonts.ready)
    await expect(page).toHaveScreenshot(`arbeitsplaetze-${theme}.png`)
  })
  test(`Arbeitsplatz 3101 ${theme}`, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    await page.clock.setFixedTime(new Date('2027-03-24T10:00:00'))
    await openArbeitsplatz(page, '3101', theme)
    await page.waitForLoadState('networkidle')
    await page.evaluate(() => document.fonts.ready)
    // Änderungsdatum kommt aus der Datenbank (Zeitpunkt des Demo-Zurücksetzens) und wird maskiert.
    await expect(page).toHaveScreenshot(`arbeitsplatz-${theme}.png`, { mask: [page.locator('.tw-objhead-sub')] })
  })
}
