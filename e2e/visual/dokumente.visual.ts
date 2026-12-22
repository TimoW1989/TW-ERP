import { DOKUMENTANSICHTEN } from '../dokumente-ansichten'
import { expect, mitDatenbank, OHNE_DB, test } from '../fixtures'

// Visuelle Regression der Karte „Dokumente“ und der Ansicht in Hell und Dunkel, als Ausschnitt mit festen Antworten.
for (const theme of ['light', 'dark'] as const) {
  for (const a of DOKUMENTANSICHTEN) {
    test(`Dokumente ${a.name} ${theme}`, async ({ page, request }) => {
      test.skip(!(await mitDatenbank(request)), OHNE_DB)
      await a.open(page, theme)
      await page.waitForLoadState('networkidle')
      await page.evaluate(() => document.fonts.ready)
      await page.mouse.move(0, 0)
      await expect(a.bild(page)).toHaveScreenshot(`dokumente-${a.name}-${theme}.png`)
    })
  }
}
