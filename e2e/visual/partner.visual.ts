import { expect, mitDatenbank, OHNE_DB, test } from '../fixtures'
import { PARTNERANSICHTEN } from '../partner-ansichten'

// Visuelle Regression Geschäftspartner in Hell und Dunkel; vorher Demomandant zurücksetzen, Zeitpunkte sind maskiert.
test.beforeAll(async ({ request }) => {
  if (await mitDatenbank(request)) expect((await request.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
})

for (const theme of ['light', 'dark'] as const) {
  for (const a of PARTNERANSICHTEN) {
    test(`Partner ${a.name} ${theme}`, async ({ page, request }) => {
      test.skip(!(await mitDatenbank(request)), OHNE_DB)
      await a.open(page, theme)
      await page.waitForLoadState('networkidle')
      await page.evaluate(() => document.fonts.ready)
      await expect(page).toHaveScreenshot(`partner-${a.name}-${theme}.png`, {
        mask: [page.locator('[data-geaendert]'), page.locator('.tw-objhead-sub'), page.locator('#card-aenderungen'), page.getByRole('list', { name: 'Sperren' }).locator('.tw-caption')],
      })
    })
  }
}
