import { expect, openKalkulation, openLaunchpad, test } from '../fixtures'

// Visuelle Regression: Launchpad und Kalkulation in Hell und Dunkel (1707Ã—960).
for (const theme of ['light', 'dark'] as const) {
  test(`Launchpad ${theme}`, async ({ page }) => {
    await openLaunchpad(page, theme)
    await page.waitForLoadState('networkidle')
    await page.evaluate(() => document.fonts.ready)
    await expect(page).toHaveScreenshot(`launchpad-${theme}.png`)
  })
  test(`Kalkulation ${theme}`, async ({ page }) => {
    await openKalkulation(page, theme)
    await page.waitForLoadState('networkidle')
    await page.evaluate(() => document.fonts.ready)
    await expect(page).toHaveScreenshot(`kalkulation-${theme}.png`)
  })
}
