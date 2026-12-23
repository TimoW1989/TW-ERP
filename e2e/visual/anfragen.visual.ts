import { ANFRAGEANSICHTEN, bunteAnfrage, type Mappe } from '../anfrage-ansichten'
import { expect, mitDatenbank, OHNE_DB, test } from '../fixtures'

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
      // Das Protokoll übersteht das Zurücksetzen und wächst mit jedem Lauf.
      await page.addStyleTag({ content: 'section:has(> header #card-aenderungen) { display: none }' })
      await page.evaluate(async () => {
        await document.fonts.ready
        const fest = (s: string) => s.replace(/\b1\d{6}\b/g, '1000001').replace(/\b5\d{7}\b/g, '50000099').replace(/\b\d{1,5}\/(?=\d\b)/g, 'NN/').replace(/\d\d\.\d\d\.20\d\d/g, 'TT.MM.JJJJ').replace(/\d\d\.\d\d\.\d\d, \d\d:\d\d/g, 'TT.MM.JJ, hh:mm')
        const titel = document.querySelector('h1')?.firstChild
        if (titel?.nodeValue) titel.nodeValue = titel.nodeValue.replace(/^\d{1,5}(?= )/, 'NN')
        const texte = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT)
        while (texte.nextNode()) if (texte.currentNode.nodeValue) texte.currentNode.nodeValue = fest(texte.currentNode.nodeValue)
      })
      await page.mouse.move(0, 0)
      await expect(page).toHaveScreenshot(`${a.datei}-${theme}.png`, { mask: [page.locator('input[type=date]'), page.locator('#ka-artikel:visible')] })
    })
  }
}
