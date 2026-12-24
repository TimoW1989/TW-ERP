import { expect, mitDatenbank, OHNE_DB, test } from '../fixtures'
import { PRESSENANSICHTEN } from '../pressen-ansichten'

// Visuelle Regression Presszeiten (OP4P) in Hell und Dunkel; die Daten sind vorgegeben (pressen-ansichten).
for (const theme of ['light', 'dark'] as const) {
  for (const a of PRESSENANSICHTEN) {
    test(`Pressen ${a.name} ${theme}`, async ({ page, request }) => {
      test.skip(!(await mitDatenbank(request)), OHNE_DB)
      await a.open(page, theme)
      await page.waitForLoadState('networkidle')
      await page.evaluate(() => document.fonts.ready)
      await expect(page).toHaveScreenshot(`pressen-${a.name}-${theme}.png`)
    })
  }
}
