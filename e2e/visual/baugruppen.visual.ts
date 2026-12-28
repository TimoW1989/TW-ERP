import { BAUGRUPPENANSICHTEN } from '../baugruppen-ansichten'
import { expect, mitDatenbank, OHNE_DB, test } from '../fixtures'

// Visuelle Regression: Baugruppe, Suche nach einem Teil, Verwendung am Teil, Kostenbaustein; 1707 und 1280 px, hell und dunkel.
test.beforeAll(async ({ request }) => {
  if (await mitDatenbank(request)) expect((await request.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
})

for (const theme of ['light', 'dark'] as const)
  for (const breite of [1707, 1280])
    for (const a of BAUGRUPPENANSICHTEN) {
      test(`${a.name} ${breite} px ${theme}`, async ({ page, request }) => {
        test.skip(!(await mitDatenbank(request)), OHNE_DB)
        await page.setViewportSize({ width: breite, height: a.hoehe ?? 960 })
        await a.open(page, theme)
        expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth), 'waagerechter Überlauf').toBe(0)
        // „Gesichert <Tag>“ ist der Tag des Zurücksetzens.
        await page.evaluate(() => {
          const texte = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT)
          while (texte.nextNode()) if (texte.currentNode.nodeValue) texte.currentNode.nodeValue = texte.currentNode.nodeValue.replace(/\d\d\.\d\d\.\d{4}/g, 'TT.MM.JJJJ')
        })
        await expect(page).toHaveScreenshot(`${a.datei}-${breite}-${theme}.png`, { mask: [page.locator('.tw-objhead-sub'), page.locator('[data-geaendert]')] })
      })
    }
