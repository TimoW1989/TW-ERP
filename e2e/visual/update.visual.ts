import { expect, mitDatenbank, OHNE_DB, test } from '../fixtures'
import { UPDATEANSICHTEN } from '../update-dienst'

// Visuelle Regression der Update-Seite (SPAM) und des Hinweises an alle Benutzer in Hell und Dunkel; Betriebsdienst simuliert, feste Zeit.
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

for (const theme of ['light', 'dark'] as const) {
  for (const ansicht of UPDATEANSICHTEN) {
    test(`Update: ${ansicht.titel} ${theme}`, async ({ page }) => {
      await ansicht.open(page, theme)
      await page.evaluate(() => document.fonts.ready)
      await expect(page).toHaveScreenshot(`update-${ansicht.name}-${theme}.png`)
    })
  }
}
