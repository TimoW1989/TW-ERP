import { demoKalkulation, demoWelle, expect, mitDatenbank, neuesFraesdetail, OHNE_DB, openKalkulation, openKalkulationBearbeiten, openDetail, openKalkulationen, test, KA_ALTE_ZUERST, listenzeilen, waehleMenue } from '../fixtures'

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
  // Bis 1.600 px stehen die Arbeitsgänge über die volle Breite, das Schema darunter; hier dazu Nebenwerte und Rechenweg aufgeklappt.
  test(`Kalkulation bearbeiten 1280 px, aufgeklappt ${theme}`, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    await page.setViewportSize({ width: 1280, height: 1600 })
    await openKalkulationBearbeiten(page, await demoKalkulation(request), theme)
    await expect(page.getByRole('table', { name: 'Staffelpreise' }).getByRole('row')).toHaveCount(6)
    await page.getByText('Weitere Angaben').click()
    await page.getByRole('button', { name: 'Nebenwerte 0020' }).click()
    await page.getByRole('row', { name: /^40 Rüstkosten/ }).getByText('Rechenweg').click()
    await page.mouse.move(0, 0)
    await page.waitForLoadState('networkidle')
    await page.evaluate(() => document.fonts.ready)
    await expect(page).toHaveScreenshot(`kalkulation-1280-${theme}.png`, { mask: [page.locator('.tw-objhead-sub')] })
  })
  test(`Schema anlegen 1280 px, Zeile aufgeklappt ${theme}`, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    await page.setViewportSize({ width: 1280, height: 960 })
    await page.addInitScript((t) => window.localStorage.setItem('tw-erp.theme', t), theme)
    await page.goto('/#/schema-anlegen')
    await expect(page.getByText('Schema ist gültig.')).toBeVisible()
    await page.getByRole('button', { name: 'Einzelheiten Zeile 40' }).click()
    await page.mouse.move(0, 0)
    await page.waitForLoadState('networkidle')
    await page.evaluate(() => document.fonts.ready)
    await expect(page).toHaveScreenshot(`schema-anlegen-1280-${theme}.png`)
  })
  test(`Kalkulation Distanzbuchse ${theme}`, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    const liste = await listenzeilen<{ nummer: number; bezeichnung: string }>(request, KA_ALTE_ZUERST)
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
  test(`Detailkalkulation Fräsen ${theme}`, async ({ page }) => {
    await openKalkulation(page, theme)
    const dialog = await neuesFraesdetail(page, '0010')
    await waehleMenue(dialog, 'Element hinzufügen', 'konturfraesen')
    // Umfang 560, Ø 12, ohne Maschine 0,5421 min; tn 3 · 2 s; Schraubstock 30 s → (0,5421 + 0,1 + 0,5) · 1,1 = 1,26
    await expect(dialog.getByRole('group', { name: 'te je Stück' })).toContainText('1,26')
    await page.waitForLoadState('networkidle')
    await page.evaluate(() => document.fonts.ready)
    await expect(dialog).toHaveScreenshot(`detailkalkulation-fraesen-${theme}.png`)
  })
  test(`Detailkalkulation: Technologie wählen ${theme}`, async ({ page }) => {
    await openKalkulation(page, theme)
    await page.getByRole('combobox', { name: 'Arbeitsplatz 0010' }).fill('')
    const dialog = await openDetail(page, '0010')
    await expect(dialog.getByRole('heading', { name: 'Technologie wählen' })).toBeVisible()
    await page.waitForLoadState('networkidle')
    await page.evaluate(() => document.fonts.ready)
    await expect(dialog).toHaveScreenshot(`detail-technologiewahl-${theme}.png`)
  })
}
