import { BELEGANGABENANSICHTEN } from '../belegangaben-ansichten'
import { BELEGVORLAGENANSICHTEN } from '../belegvorlagen-ansichten'
import { expect, mitDatenbank, OHNE_DB, test } from '../fixtures'

// Visuelle Regression Belegvorlagen (OVT1) und Belegangaben (OMB1) in Hell und Dunkel; vorher Demomandant zurücksetzen. Das PDF selbst prüfen die Tests des Moduls,
// hier ist sein Rahmen maskiert (nicht jeder Testbrowser zeigt PDF an).
test.beforeAll(async ({ request }) => {
  if (await mitDatenbank(request)) expect((await request.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
})

for (const theme of ['light', 'dark'] as const) {
  for (const a of BELEGVORLAGENANSICHTEN) {
    test(`Belegvorlagen ${a.name} ${theme}`, async ({ page, request }) => {
      test.skip(!(await mitDatenbank(request)), OHNE_DB)
      await a.open(page, theme)
      await page.waitForLoadState('networkidle')
      await page.evaluate(() => document.fonts.ready)
      await expect(page).toHaveScreenshot(`belegvorlagen-${a.name}-${theme}.png`, { mask: [page.locator('.tw-bv-rahmen')] })
    })
  }
  for (const a of BELEGANGABENANSICHTEN) {
    test(`Belegangaben ${a.name} ${theme}`, async ({ page, request }) => {
      test.skip(!(await mitDatenbank(request)), OHNE_DB)
      await a.open(page, theme)
      await page.waitForLoadState('networkidle')
      await page.evaluate(() => document.fonts.ready)
      await expect(page).toHaveScreenshot(`belegangaben-${a.name}-${theme}.png`, { mask: [page.locator('#card-aenderungen')] })
    })
  }
}
