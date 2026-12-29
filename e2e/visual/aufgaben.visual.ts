import type { Page } from '@playwright/test'
import { authDatei } from '../anmeldung-zustand'
import { expect, listenzeilen, mitDatenbank, OHNE_DB, openLaunchpad, test } from '../fixtures'

// Visuelle Regression der Aufgaben (Startseite, SBWP) und der Automatiken (SM36) in Hell und Dunkel. Demomandant vorher zurückgesetzt,
// die zwölf Demoaufgaben (sieben der Arbeitsvorbereitung, eine des Vertriebs, zwei zu Prüfmitteln, zwei zum Nachbestellen von Werkzeugen) legt der Wächter danach an; Zeitpunkte sind maskiert.
test.describe.configure({ mode: 'serial' })
test.beforeAll(async ({ playwright, baseURL }) => {
  // Zurücksetzen und „Alle Rollen“ darf nur der Administrator, die Bilder entstehen auch in anderen Rollen.
  const admin = await playwright.request.newContext({ baseURL, storageState: authDatei('admin'), extraHTTPHeaders: { 'X-TW-Anfrage': '1' } })
  if (await mitDatenbank(admin)) {
    expect((await admin.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
    await expect.poll(async () => (await listenzeilen(admin, '/api/vorgang/aufgaben?sicht=Alle')).length, { timeout: 20_000 }).toBe(12)
  }
  await admin.dispose()
})
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

const bild = async (page: Page, name: string, maske: string[]) => {
  await page.waitForLoadState('networkidle')
  await page.evaluate(() => document.fonts.ready)
  await expect(page).toHaveScreenshot(`${name}.png`, { mask: maske.map((m) => page.locator(m)) })
}

for (const theme of ['light', 'dark'] as const) {
  test.describe(`Arbeitsvorbereitung ${theme}`, () => {
    test.use({ rolle: 'av' })
    test('Startseite mit Aufgaben', async ({ page }) => {
      await openLaunchpad(page, theme)
      await expect(page.getByRole('navigation', { name: 'Meine Aufgaben' }).getByRole('link')).toHaveCount(4)
      // „heute“ und „morgen“ sind verschieden breit und schöben den Text daneben je nach Uhrzeit.
      await page.locator('.tw-vorrat .tw-zeile-vorn').evaluateAll((alle) => { for (const x of alle) x.textContent = 'morgen, 15:00' })
      await bild(page, `aufgaben-startseite-${theme}`, ['.tw-vorrat .tw-zeile-vorn'])
    })
    test('Meine Aufgaben mit Einzelheiten', async ({ page }) => {
      await openLaunchpad(page, theme)
      await page.goto('/#/aufgaben')
      await page.getByRole('button', { name: 'Mehr zu Aufgabe PM-00001' }).click()
      await page.getByRole('button', { name: 'Weitergeben' }).click()
      await expect(page.getByRole('table', { name: 'Verlauf' })).toBeVisible()
      await bild(page, `aufgaben-liste-${theme}`, ['td:first-child', 'td[data-tag]', '.tw-aufgabe-text', '.tw-aufgabe-detail p', 'td.tw-aufgabe'])
    })
  })
  test(`Automatiken ${theme}`, async ({ page }) => {
    // Das Änderungsprotokoll überdauert das Zurücksetzen und sähe jedes Mal anders aus.
    await page.route('**/api/vorgang/einstellungen/aenderungen', (r) => r.fulfill({ json: [] }))
    await openLaunchpad(page, theme)
    await page.goto('/#/automatiken')
    await expect(page.getByRole('textbox', { name: 'Frist Artikel freigeben' })).toHaveValue('16')
    await bild(page, `automatiken-${theme}`, ['form .tw-form-row:last-child .tw-muted'])
  })
}
