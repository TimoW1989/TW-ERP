import { expect, mitDatenbank, OHNE_DB, test } from '../fixtures'
import { PREISANSICHTEN } from '../preise-ansichten'

// Visuelle Regression Verkaufspreise in Hell und Dunkel, Liste und Eingabe auch bei 1280 px; vorher Demomandant zurücksetzen, Zeitpunkte sind maskiert.
test.beforeAll(async ({ request }) => {
  if (await mitDatenbank(request)) expect((await request.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
})

const FAELLE = [
  ...(['light', 'dark'] as const).flatMap((theme) => PREISANSICHTEN.map((a) => ({ a, theme, breite: 0, datei: `preise-${a.name}-${theme}` }))),
  ...PREISANSICHTEN.filter((a) => ['anlegen', 'anzeigen', 'auskunft', 'matrix', 'zuschnitt', 'mengenhinweis', 'regeln', 'vereinbarungen', 'sammelaenderung', 'einlesen', 'material', 'uebernahme'].includes(a.name)).map((a) => ({ a, theme: 'light' as const, breite: 1280, datei: `preise-${a.name}-1280` })),
]
for (const { a, theme, breite, datei } of FAELLE) {
  test(`Preise ${datei}`, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    if (breite) await page.setViewportSize({ width: breite, height: 800 })
    await a.open(page, theme)
    await page.waitForLoadState('networkidle')
    await page.evaluate(() => document.fonts.ready)
    await expect(page).toHaveScreenshot(`${datei}.png`, { mask: [page.locator('[data-geaendert]'), page.locator('.tw-objhead-sub'), page.locator('.tw-vk-absender'), page.locator('#card-aenderungen'), page.getByRole('table', { name: 'Materialpreise', exact: true }).locator('td:nth-child(4)'), page.getByRole('table', { name: 'Versionen' }).locator('td:last-child')] })
  })
}
