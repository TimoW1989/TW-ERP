import type { Page } from '@playwright/test'
import { expect, mitDatenbank, OHNE_DB, test } from '../fixtures'

// Visuelle Regression Material: CUNI, Werkstoffe, Artikelliste, Platte 100005 (Umrechnung) und Zeichnungsteil 100011
// in Hell und Dunkel. Vorher Demomandant zurücksetzen; Zeitstempel aus der Datenbank werden maskiert.
test.beforeAll(async ({ request }) => {
  if (await mitDatenbank(request)) expect((await request.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
})

const SEITEN: { name: string; hash: string; bereit: (p: Page) => ReturnType<Page['getByRole']>; maske?: string[] }[] = [
  { name: 'einheiten', hash: '/#/einheiten', bereit: (p) => p.getByRole('cell', { name: 'SACK', exact: true }) },
  { name: 'werkstoffe', hash: '/#/werkstoffe', bereit: (p) => p.getByRole('link', { name: '1.0503', exact: true }) },
  { name: 'artikelliste', hash: '/#/artikel', bereit: (p) => p.getByRole('link', { name: '100011', exact: true }) },
  { name: 'artikel-platte', hash: '/#/artikel/100005', bereit: (p) => p.getByRole('table', { name: 'Umrechnungstabelle' }).getByRole('row', { name: /^Stk · Lager/ }), maske: ['.tw-objhead-sub', '#card-aenderungen'] },
  { name: 'artikel-zeichnungsteil', hash: '/#/artikel/100011', bereit: (p) => p.getByRole('table', { name: 'Zeichnungsindizes' }).getByRole('row', { name: /^B aktuell/ }), maske: ['.tw-objhead-sub', '#card-aenderungen'] },
]

for (const theme of ['light', 'dark'] as const) {
  for (const s of SEITEN) {
    test(`Material ${s.name} ${theme}`, async ({ page, request }) => {
      test.skip(!(await mitDatenbank(request)), OHNE_DB)
      await page.addInitScript((t) => window.localStorage.setItem('tw-erp.theme', t), theme)
      await page.goto(s.hash)
      await expect(s.bereit(page)).toBeVisible()
      await page.waitForLoadState('networkidle')
      await page.evaluate(() => document.fonts.ready)
      await expect(page).toHaveScreenshot(`material-${s.name}-${theme}.png`, { mask: (s.maske ?? []).map((m) => page.locator(m)) })
    })
  }
  // Unterhalb des sichtbaren Bereichs: Zeichnung und Indizes des Zeichnungsteils als Ausschnitt.
  test(`Material zeichnungsindizes ${theme}`, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    await page.addInitScript((t) => window.localStorage.setItem('tw-erp.theme', t), theme)
    await page.goto('/#/artikel/100011')
    const karte = page.locator('.tw-card').filter({ has: page.locator('#card-mm-indizes') })
    await expect(page.getByRole('table', { name: 'Zeichnungsindizes' }).getByRole('row', { name: /^B aktuell/ })).toBeVisible()
    await page.waitForLoadState('networkidle')
    await page.evaluate(() => document.fonts.ready)
    await expect(karte).toHaveScreenshot(`material-zeichnungsindizes-${theme}.png`, {
      mask: [karte.locator('td:nth-child(3)')],
    })
  })
}
