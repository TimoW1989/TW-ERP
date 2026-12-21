import { demoKalkulation, demoWelle, expect, KA, mitDatenbank, OHNE_DB, openKalkulationBearbeiten, openDetail, openKalkulationen, test } from '../fixtures'

// Visuelle Regression: Kalkulationsliste (KA03), Demo-Kalkulation bearbeiten (KA02) und Schema FGK-PROVISION (KS02) in Hell und Dunkel (1707×960).
// Vorher Demomandant zurücksetzen: danach gibt es genau die Demo-Kalkulationen Konsole, Welle und Distanzbuchse (alle Regelwerk 2).
// Änderungsdaten werden maskiert.
test.beforeAll(async ({ request }) => {
  if (await mitDatenbank(request)) expect((await request.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
})

for (const theme of ['light', 'dark'] as const) {
  test(`Kalkulationen ${theme}`, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    await openKalkulationen(page, theme)
    await page.waitForLoadState('networkidle')
    await page.evaluate(() => document.fonts.ready)
    await expect(page).toHaveScreenshot(`kalkulationen-${theme}.png`, { mask: [page.locator('[data-geaendert]')] })
  })
  test(`Kalkulation bearbeiten ${theme}`, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    await openKalkulationBearbeiten(page, await demoKalkulation(request), theme)
    await expect(page.getByRole('table', { name: 'Staffelpreise' }).getByRole('row')).toHaveCount(6)
    await page.waitForLoadState('networkidle')
    await page.evaluate(() => document.fonts.ready)
    await expect(page).toHaveScreenshot(`kalkulation-bearbeiten-${theme}.png`, { mask: [page.locator('.tw-objhead-sub')] })
  })
  test(`Kalkulation Distanzbuchse ${theme}`, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    const liste = (await (await request.get(KA)).json()) as { nummer: number; bezeichnung: string }[]
    await openKalkulationBearbeiten(page, liste.find((k) => k.bezeichnung.startsWith('Distanzbuchse'))?.nummer ?? 0, theme)
    await expect(page.getByRole('table', { name: 'Einmalkosten separat ausgewiesen' })).toBeVisible()
    await expect(page.getByRole('table', { name: 'Staffelpreise' }).getByRole('row')).toHaveCount(6)
    await page.waitForLoadState('networkidle')
    await page.evaluate(() => document.fonts.ready)
    await expect(page).toHaveScreenshot(`kalkulation-distanzbuchse-${theme}.png`, { mask: [page.locator('.tw-objhead-sub')] })
  })
  test(`Kalkulationsschema FGK-PROVISION ${theme}`, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    await page.addInitScript((t) => window.localStorage.setItem('tw-erp.theme', t), theme)
    await page.goto('/#/schemata')
    await page.getByRole('link', { name: 'FGK-PROVISION', exact: true }).click()
    await expect(page.getByText('Schema ist gültig.')).toBeVisible()
    await expect(page.getByRole('table', { name: 'Probe Kalkulationsschema' })).toBeVisible()
    await page.waitForLoadState('networkidle')
    await page.evaluate(() => document.fonts.ready)
    await expect(page).toHaveScreenshot(`schema-fgk-${theme}.png`, { mask: [page.locator('.tw-objhead-sub')] })
  })
  test(`Detailkalkulation ${theme}`, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    await openKalkulationBearbeiten(page, await demoWelle(request), theme)
    const dialog = await openDetail(page, '0010')
    await expect(dialog.getByRole('group', { name: 'te je Stück' })).toContainText('2,53')
    await page.waitForLoadState('networkidle')
    await page.evaluate(() => document.fonts.ready)
    await expect(page).toHaveScreenshot(`detailkalkulation-${theme}.png`)
  })
}
