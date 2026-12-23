import { expect, mitDatenbank, OHNE_DB, test } from '../fixtures'
import { openHilfe } from '../leitung-ansichten'

// Visuelle Regression der Hilfe (F1) in Hell und Dunkel; die Leitungsübersicht zeigt das Bild der Startseite (pages.visual.ts).
for (const theme of ['light', 'dark'] as const) {
  test(`Hilfe ${theme}`, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    await openHilfe(page, theme)
    await page.waitForLoadState('networkidle')
    await page.evaluate(() => document.fonts.ready)
    await expect(page.getByRole('dialog')).toHaveScreenshot(`hilfe-${theme}.png`)
  })
}
