import { expect, mitDatenbank, OHNE_DB, test } from '../fixtures'
import { VERSCHNITTANSICHTEN } from '../verschnitt-ansichten'

// Visuelle Regression Verschnittplan (KA31) und Zuschnittvorgaben (OMB2) in Hell und Dunkel; vorher Demomandant zurücksetzen.
test.beforeAll(async ({ request }) => {
  if (await mitDatenbank(request)) expect((await request.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
})

for (const theme of ['light', 'dark'] as const) {
  for (const a of VERSCHNITTANSICHTEN) {
    test(`Verschnitt ${a.name} ${theme}`, async ({ page, request }) => {
      test.skip(!(await mitDatenbank(request)), OHNE_DB)
      await a.open(page, theme)
      await page.waitForLoadState('networkidle')
      await page.evaluate(() => document.fonts.ready)
      await expect(page).toHaveScreenshot(`verschnitt-${a.name}-${theme}.png`, { mask: [page.locator('#card-aenderungen'), page.getByText(/^Stand \d/)] })
    })
  }
}
