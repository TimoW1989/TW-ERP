import { ABSCHLUSSANSICHTEN } from '../angebot-abschluss-ansichten'
import { expect, mitDatenbank, OHNE_DB, test } from '../fixtures'

// Visuelle Regression Freigabe, Nachfassen, Bestellung und Absage in Hell und Dunkel; vorher Demomandant zurücksetzen.
test.beforeAll(async ({ request }) => {
  if (await mitDatenbank(request)) expect((await request.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
})

for (const theme of ['light', 'dark'] as const) {
  for (const a of ABSCHLUSSANSICHTEN) {
    test(`Angebotsabschluss ${a.name} ${theme}`, async ({ page, request }) => {
      test.skip(!(await mitDatenbank(request)), OHNE_DB)
      await a.open(page, theme)
      await page.waitForLoadState('networkidle')
      await page.evaluate(() => document.fonts.ready)
      await expect(page).toHaveScreenshot(`angebot-abschluss-${a.name}-${theme}.png`, { mask: [page.locator('.tw-objhead-sub'), page.locator('input[type="date"]'), page.locator('#card-va-versionen'), page.locator('#card-aenderungen')] })
    })
  }
}
