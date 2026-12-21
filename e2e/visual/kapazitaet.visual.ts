import { expect, mitDatenbank, OHNE_DB, test } from '../fixtures'

// Visuelle Regression: Kapazitätsübersicht (CM01, alle Gruppen aufgeklappt) und Betriebskalender mit Bayern-Vorschlag
// in Hell und Dunkel (1707×960). Demomandant vorher zurückgesetzt, Datum fest auf Mi, 24.03.2027.
test.beforeAll(async ({ request }) => {
  if (await mitDatenbank(request)) expect((await request.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
})

for (const theme of ['light', 'dark'] as const) {
  test(`Kapazitätsübersicht ${theme}`, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    await page.clock.setFixedTime(new Date('2027-03-24T10:00:00'))
    await page.addInitScript((t) => window.localStorage.setItem('tw-erp.theme', t), theme)
    await page.goto('/#/kapazitaet')
    await page.getByRole('button', { name: 'Alle aufklappen' }).click()
    await expect(page.getByRole('link', { name: '4101' })).toBeVisible()
    await page.waitForLoadState('networkidle')
    await page.evaluate(() => document.fonts.ready)
    await expect(page).toHaveScreenshot(`kapazitaet-${theme}.png`)
  })
  test(`Betriebskalender Bayern ${theme}`, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    await page.clock.setFixedTime(new Date('2027-03-24T10:00:00'))
    await page.addInitScript((t) => {
      window.localStorage.setItem('tw-erp.theme', t)
      window.localStorage.setItem('tw-erp.feiertagsvorschlag', JSON.stringify({ bundesland: 'BY', heiligabendSilvester: true }))
    }, theme)
    await page.goto('/#/betriebskalender')
    await expect(page.getByRole('table', { name: 'Vorschlag Feiertage 2027' }).locator('tbody tr')).toHaveCount(15)
    await page.waitForLoadState('networkidle')
    await page.evaluate(() => document.fonts.ready)
    await expect(page).toHaveScreenshot(`betriebskalender-${theme}.png`)
  })
}
