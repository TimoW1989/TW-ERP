import { ANGEBOTSANSICHTEN } from '../angebot-ansichten'
import { expect, mitDatenbank, OHNE_DB, test } from '../fixtures'

// Visuelle Regression Angebote in Hell und Dunkel, Bearbeiten und Anzeigen auch bei 1280 px; vorher Demomandant zurücksetzen. Alles mit dem Tagesdatum ist maskiert.
test.beforeAll(async ({ request }) => {
  if (await mitDatenbank(request)) expect((await request.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
})

const FAELLE = [
  ...(['light', 'dark'] as const).flatMap((theme) => ANGEBOTSANSICHTEN.map((a) => ({ a, theme, breite: 0, datei: `angebot-${a.name}-${theme}` }))),
  ...ANGEBOTSANSICHTEN.filter((a) => a.name !== 'anlegen').map((a) => ({ a, theme: 'light' as const, breite: 1280, datei: `angebot-${a.name}-1280` })),
]
for (const { a, theme, breite, datei } of FAELLE) {
  test(`Angebote ${datei}`, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    if (breite) await page.setViewportSize({ width: breite, height: 800 })
    await a.open(page, theme)
    await page.waitForLoadState('networkidle')
    await page.evaluate(() => document.fonts.ready)
    await expect(page).toHaveScreenshot(`${datei}.png`, { mask: [page.locator('[data-geaendert]'), page.locator('[data-tag]'), page.locator('.tw-objhead-sub'), page.locator('input[type="date"]'), page.locator('#card-aenderungen')] })
  })
}
