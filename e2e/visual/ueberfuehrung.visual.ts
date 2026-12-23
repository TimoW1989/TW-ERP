import { expect, mitDatenbank, OHNE_DB, test } from '../fixtures'
import { UEBERFUEHRUNGSANSICHTEN } from '../ueberfuehrung-ansichten'

// Visuelle Regression Überführung in Hell und Dunkel; vorher Demomandant zurücksetzen, Zeitpunkte sind maskiert.
test.beforeAll(async ({ request }) => {
  if (await mitDatenbank(request)) expect((await request.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
})

for (const theme of ['light', 'dark'] as const) {
  for (const a of UEBERFUEHRUNGSANSICHTEN) {
    test(`Überführung ${a.name} ${theme}`, async ({ page, request }) => {
      test.skip(!(await mitDatenbank(request)), OHNE_DB)
      await a.open(page, theme)
      await page.waitForLoadState('networkidle')
      await page.evaluate(() => document.fonts.ready)
      await expect(page).toHaveScreenshot(`ueberfuehrung-${a.name}-${theme}.png`, { mask: [page.locator('[data-geaendert]'), page.locator('.tw-zu-seite .tw-caption')] })
    })
  }
}
