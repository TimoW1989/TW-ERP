import type { Page } from '@playwright/test'
import { authDatei } from '../anmeldung-zustand'
import { expect, listenzeilen, mitDatenbank, OHNE_DB, openLaunchpad, test } from '../fixtures'

// Visuelle Regression der Aufgaben (Startseite, SBWP) und der Automatiken (SM36) in Hell und Dunkel. Demomandant vorher zurückgesetzt,
// siebzehn Demoaufgaben (sieben der Arbeitsvorbereitung, eine des Vertriebs, zwei zu Prüfmitteln, zwei zum Nachbestellen von Werkzeugen, fünf aus der Qualität) legt der Wächter danach an, drei gehören zu den zwei Demofragen; Zeitpunkte sind maskiert.
test.describe.configure({ mode: 'serial' })
test.beforeAll(async ({ playwright, baseURL }) => {
  // Zurücksetzen und „Alle Rollen“ darf nur der Administrator, die Bilder entstehen auch in anderen Rollen.
  const admin = await playwright.request.newContext({ baseURL, storageState: authDatei('admin'), extraHTTPHeaders: { 'X-TW-Anfrage': '1' } })
  if (await mitDatenbank(admin)) {
    expect((await admin.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
    await expect.poll(async () => (await listenzeilen(admin, '/api/vorgang/aufgaben?sicht=Alle')).length, { timeout: 20_000 }).toBe(20)
  }
  await admin.dispose()
})
test.beforeEach(async ({ page, request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
  // Fristen zählen in Arbeitszeit: Vor einem Feiertag liegen die Aufgaben anders zueinander als sonst. Fürs Bild gilt deshalb eine feste Reihenfolge;
  // dass die Liste nach Bedarf und Frist geordnet ist, prüfen die VorgangDatenbankTests.
  await page.route(/\/api\/vorgang\/aufgaben\?/, async (r) => {
    const url = new URL(r.request().url())
    const groesse = Number(url.searchParams.get('groesse') ?? 50)
    url.searchParams.set('groesse', '50')
    const antwort = await r.fetch({ url: url.toString() })
    const liste = (await antwort.json()) as { zeilen: { typ: string; schluessel: string }[] }
    const stelle = (z: { typ: string; schluessel: string }) => `${z.typ} ${z.schluessel}`
    const zeilen = liste.zeilen.sort((a, b) => (stelle(a) < stelle(b) ? -1 : 1)).slice(0, groesse)
    await r.fulfill({ response: antwort, json: { ...liste, zeilen } })
  })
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
      // Abgedeckt genügt nicht: Fristen und Texte sind je nach Tag und Uhrzeit verschieden breit und schöben die Spalten daneben.
      const fest = (stelle: string, text: string) => page.locator(stelle).evaluateAll((alle, neu) => { for (const x of alle) x.textContent = neu }, text)
      await fest('td:first-child, td[data-tag]', 'morgen, 15:00')
      await fest('.tw-aufgabe-text, .tw-aufgabe-detail p, table[aria-label="Verlauf"] td.tw-aufgabe', 'Text der Aufgabe')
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
