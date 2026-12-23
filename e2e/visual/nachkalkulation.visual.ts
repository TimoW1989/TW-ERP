import { festeAnfragetexte, NACHKALKULATIONSANSICHTEN, nachkalkulationsanfrage, type Mappe } from '../anfrage-ansichten'
import { expect, mitDatenbank, OHNE_DB, test } from '../fixtures'

// Visuelle Regression Nachkalkulation in Hell und Dunkel, eigene Mappe: So bleiben die Bilder der Anfragemappe, wie sie sind.
let mappe: Mappe | undefined
test.beforeAll(async ({ request }) => {
  if (!(await mitDatenbank(request))) return
  expect((await request.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
  mappe = await nachkalkulationsanfrage(request, '4712', { kunde: 'Demokunde 10001' })
})
test.afterAll(async ({ request }) => {
  if (await mitDatenbank(request)) expect((await request.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
})

for (const theme of ['light', 'dark'] as const) {
  for (const a of NACHKALKULATIONSANSICHTEN) {
    test(`${a.name} ${theme}`, async ({ page, request }) => {
      test.skip(!(await mitDatenbank(request)), OHNE_DB)
      await a.open(page, theme, async () => { if (!mappe) throw new Error('Mappe fehlt'); return mappe })
      await page.waitForLoadState('networkidle')
      await festeAnfragetexte(page)
      // Die Aufgaben legt der Wächter Sekunden später an; ihre Zahl in der Kopfleiste wäre Zufall.
      await page.addStyleTag({ content: 'a.tw-shell-btn[href="#/aufgaben"] { display: none }' })
      await page.mouse.move(0, 0)
      await expect(page).toHaveScreenshot(`${a.datei}-${theme}.png`, { mask: [page.locator('input[type=date]'), page.locator('#ka-artikel:visible')] })
    })
  }
}
