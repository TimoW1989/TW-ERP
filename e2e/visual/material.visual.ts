import type { Page } from '@playwright/test'
import { expect, mitDatenbank, OHNE_DB, test, waehleVorlage } from '../fixtures'

// Visuelle Regression Material: CUNI, Werkstoffe, Artikelliste, Platte 30000001 (Umrechnung), Zuschnitt, Vorartikel, MM01, MM05, SNRO und Zeichnungsteil 50000001
// in Hell und Dunkel. Vorher Demomandant zurücksetzen; Zeitstempel aus der Datenbank werden maskiert.
test.beforeAll(async ({ request }) => {
  if (await mitDatenbank(request)) expect((await request.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
})

const vorbereiten: Record<string, (p: Page) => Promise<void>> = {
  'artikel-anlegen': (p) => waehleVorlage(p, 'Eigenhalbzeug', 'pressplatte'),
  'vorartikel-erfassen': (p) => p.getByRole('button', { name: /^Vorartikel erfassen/ }).click(),
  nummernkreise: (p) => p.getByRole('button', { name: 'Artikel Fertigteil ändern' }).click(),
}
const SEITEN: { name: string; hash: string; bereit: (p: Page) => ReturnType<Page['getByRole']>; maske?: string[] }[] = [
  { name: 'einheiten', hash: '/#/einheiten', bereit: (p) => p.getByRole('cell', { name: 'SACK', exact: true }) },
  { name: 'werkstoffe', hash: '/#/werkstoffe', bereit: (p) => p.getByRole('link', { name: '1.0503', exact: true }) },
  { name: 'artikelliste', hash: '/#/artikel', bereit: (p) => p.getByRole('link', { name: '50000001', exact: true }) },
  { name: 'artikel-platte', hash: '/#/artikel/30000001', bereit: (p) => p.getByRole('table', { name: 'Umrechnungstabelle' }).getByRole('row', { name: /^Stk · Lager/ }), maske: ['.tw-objhead-sub', '#card-aenderungen'] },
  { name: 'artikel-anlegen', hash: '/#/artikel-anlegen', bereit: (p) => p.getByRole('combobox', { name: 'Artikelart' }) },
  { name: 'artikel-zuschnitt', hash: '/#/artikel/40000002', bereit: (p) => p.getByRole('table', { name: 'Umrechnungstabelle' }).getByRole('row', { name: /^kg/ }), maske: ['.tw-objhead-sub', '#card-aenderungen'] },
  { name: 'vorartikel', hash: '/#/artikel/50000004', bereit: (p) => p.getByRole('list', { name: 'Zur Freigabe fehlt' }), maske: ['.tw-objhead-sub', '#card-aenderungen'] },
  { name: 'vorartikel-erfassen', hash: '/#/vorartikel', bereit: (p) => p.getByRole('link', { name: '50000004', exact: true }), maske: ['td:nth-child(8)'] },
  { name: 'nummernkreise', hash: '/#/nummernkreise', bereit: (p) => p.getByRole('row', { name: /^Artikel Rohstoff/ }) },
  { name: 'artikel-zeichnungsteil', hash: '/#/artikel/50000001', bereit: (p) => p.getByRole('table', { name: 'Zeichnungsindizes' }).getByRole('row', { name: /^B aktuell/ }), maske: ['.tw-objhead-sub', '#card-aenderungen'] },
]

for (const theme of ['light', 'dark'] as const) {
  for (const s of SEITEN) {
    test(`Material ${s.name} ${theme}`, async ({ page, request }) => {
      test.skip(!(await mitDatenbank(request)), OHNE_DB)
      await page.addInitScript((t) => window.localStorage.setItem('tw-erp.theme', t), theme)
      await page.goto(s.hash)
      await expect(s.bereit(page)).toBeVisible()
      await vorbereiten[s.name]?.(page)
      await page.waitForLoadState('networkidle')
      await page.evaluate(() => document.fonts.ready)
      await expect(page).toHaveScreenshot(`material-${s.name}-${theme}.png`, { mask: (s.maske ?? []).map((m) => page.locator(m)) })
    })
  }
  // Unterhalb des sichtbaren Bereichs: Zeichnung und Indizes des Zeichnungsteils als Ausschnitt.
  test(`Material zeichnungsindizes ${theme}`, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    await page.addInitScript((t) => window.localStorage.setItem('tw-erp.theme', t), theme)
    await page.goto('/#/artikel/50000001')
    const karte = page.locator('.tw-card').filter({ has: page.locator('#card-mm-indizes') })
    await expect(page.getByRole('table', { name: 'Zeichnungsindizes' }).getByRole('row', { name: /^B aktuell/ })).toBeVisible()
    await page.waitForLoadState('networkidle')
    await page.evaluate(() => document.fonts.ready)
    await expect(karte).toHaveScreenshot(`material-zeichnungsindizes-${theme}.png`, {
      mask: [karte.locator('td:nth-child(3)')],
    })
  })
}
