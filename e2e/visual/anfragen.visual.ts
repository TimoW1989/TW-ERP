import { ANFRAGEANSICHTEN, bunteAnfrage, festeAnfragetexte, type Mappe } from '../anfrage-ansichten'
import { expect, mitDatenbank, OHNE_DB, test } from '../fixtures'
import { verdecke } from './verdecken'

// Visuelle Regression Anfragemappe (KA21–KA23) in Hell und Dunkel. Demomandant vorher und nachher zurückgesetzt; laufende Nummern und Tage stehen
// als feste Platzhalter gleicher Länge im Bild.
let mappe: Mappe | undefined
test.beforeAll(async ({ request }) => {
  if (!(await mitDatenbank(request))) return
  expect((await request.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
  mappe = await bunteAnfrage(request, '4711', { kunde: 'Demokunde 10001' })
})
test.afterAll(async ({ request }) => {
  if (await mitDatenbank(request)) expect((await request.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
})

for (const theme of ['light', 'dark'] as const) {
  for (const a of ANFRAGEANSICHTEN) {
    test(`${a.name} ${theme}`, async ({ page, request }) => {
      test.skip(!(await mitDatenbank(request)), OHNE_DB)
      await a.open(page, theme, async () => { if (!mappe) throw new Error('Mappe fehlt'); return mappe })
      await page.waitForLoadState('networkidle')
      await festeAnfragetexte(page)
      await page.mouse.move(0, 0)
      await verdecke(page, 'input[type=date]')
      await a.vorBild?.(page)
      await expect(page).toHaveScreenshot(`${a.datei}-${theme}.png`, { mask: [page.locator('#ka-artikel:visible')] })
    })
  }
}
