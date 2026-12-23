import { ANONYM, DEV_MIT_PARTNER, expect, openAnmeldung, openKalkulation, test } from '../fixtures'
import { openLeitung } from '../leitung-ansichten'

// Visuelle Regression: Launchpad und Kalkulation in Hell und Dunkel (1707Ã—960).
for (const theme of ['light', 'dark'] as const) {
  test(`Launchpad ${theme}`, async ({ page }) => {
    await openLeitung(page, theme)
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

test.describe('ohne Anmeldung', () => {
  test.use({ storageState: ANONYM, expectedConsoleErrors: [/status of 401/] })
  for (const theme of ['light', 'dark'] as const) {
    test(`Anmeldung ${theme}`, async ({ page }) => {
      await openAnmeldung(page, theme)
      await page.waitForLoadState('networkidle')
      await page.evaluate(() => document.fonts.ready)
      await expect(page).toHaveScreenshot(`anmeldung-${theme}.png`)
    })
    // Dev mit Partnerumgebung: Umgebungswahl Produktiv | Entwicklung (gewählt mit Haken), Badge, Kartenkante und Linie
    // in der Warnfarbe, Hinweis „Entwicklung · Version …“ in der Kopfleiste, Demohinweis in der Fußzeile.
    test(`Anmeldung Dev ${theme}`, async ({ page }) => {
      await openAnmeldung(page, theme, DEV_MIT_PARTNER)
      await expect(page.getByRole('navigation', { name: 'Umgebung' })).toBeVisible()
      await page.waitForLoadState('networkidle')
      await page.evaluate(() => document.fonts.ready)
      await expect(page).toHaveScreenshot(`anmeldung-dev-${theme}.png`)
    })
  }
})
