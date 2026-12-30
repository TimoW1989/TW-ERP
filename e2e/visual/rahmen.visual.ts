import { demoKalkulation, expect, mitDatenbank, OHNE_DB, openKalkulationBearbeiten, openLaunchpad, test } from '../fixtures'
import { stelleFristen } from '../leitung-ansichten'

// Visuelle Regression des GUI-Rahmens in Hell und Dunkel: „Zuletzt bearbeitet“, offene Auswahlliste, Rückfrage mit Eingabe,
// Module (SM01), dazu die Artikelliste und die offene Auswahlliste bei 1280 px. Demomandant vorher zurückgesetzt.
test.beforeAll(async ({ request }) => {
  if (await mitDatenbank(request)) expect((await request.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
})
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

for (const theme of ['light', 'dark'] as const) {
  const bild = async (page: import('@playwright/test').Page, name: string, maske: string[] = []) => {
    await page.waitForLoadState('networkidle')
    await page.evaluate(() => document.fonts.ready)
    await expect(page).toHaveScreenshot(`rahmen-${name}-${theme}.png`, { mask: maske.map((m) => page.locator(m)) })
  }

  test(`Startseite mit „Zuletzt bearbeitet“ ${theme}`, async ({ page }) => {
    // Was „diese Woche“ fällig ist, hängt vom Wochentag ab.
    await stelleFristen(page)
    await openLaunchpad(page, theme)
    for (const nr of ['30000001', '50000001']) {
      await page.goto(`/#/artikel/${nr}`)
      await expect(page.locator('h1')).toContainText(nr)
    }
    await page.goto('/#/')
    await expect(page.getByRole('navigation', { name: 'Zuletzt bearbeitet' }).getByRole('link')).toHaveCount(2)
    await bild(page, 'zuletzt')
  })

  test(`Vorschläge im Befehlsfeld ${theme}`, async ({ page }) => {
    await stelleFristen(page)
    await openLaunchpad(page, theme)
    await page.getByRole('combobox', { name: 'Transaktionscode' }).fill('schn')
    await page.keyboard.press('ArrowDown')
    await expect(page.getByRole('option', { selected: true })).toBeVisible()
    await page.waitForLoadState('networkidle')
    await page.evaluate(() => document.fonts.ready)
    await expect(page.locator('.tw-vorschlag')).toHaveScreenshot(`rahmen-befehlsfeld-${theme}.png`)
  })

  for (const breite of [1707, 1280]) {
    test(`Auswahlliste Arbeitsplatz offen ${breite} px ${theme}`, async ({ page, request }) => {
      await page.setViewportSize({ width: breite, height: 960 })
      await openKalkulationBearbeiten(page, await demoKalkulation(request), theme)
      await expect(page.getByRole('table', { name: 'Staffelpreise' }).getByRole('row')).toHaveCount(6)
      await page.getByRole('combobox', { name: 'Arbeitsplatz 0010' }).click()
      await expect(page.getByRole('option', { name: /^2101/ })).toBeVisible()
      await bild(page, `auswahlliste-${breite}`, ['.tw-objhead-sub'])
    })
  }

  test(`Artikelliste 1280 px mit Werkstofffilter ${theme}`, async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 800 })
    await openLaunchpad(page, theme)
    await page.goto('/#/artikel')
    await expect(page.getByText('23 von 23 Artikeln')).toBeVisible()
    await page.getByRole('combobox', { name: 'Werkstoff' }).click()
    await expect(page.getByRole('option', { name: /^1\.0503/ })).toBeVisible()
    await bild(page, 'artikelliste-1280')
  })

  test(`Rückfrage mit Sperrgrund ${theme}`, async ({ page }) => {
    await openLaunchpad(page, theme)
    await page.goto('/#/artikel/50000001')
    await page.getByRole('button', { name: 'Index A sperren' }).click()
    const frage = page.getByRole('alertdialog', { name: 'Index A sperren?' })
    await frage.getByRole('button', { name: 'Sperren' }).click()
    await expect(frage.getByRole('alert')).toBeVisible()
    await expect(frage).toHaveScreenshot(`rahmen-rueckfrage-${theme}.png`)
  })

  test(`Module (SM01) ${theme}`, async ({ page }) => {
    // Versionsnummer fest, sonst wechselt das Bild mit jedem Release.
    await page.route('**/api/system', (r) => r.fulfill({ json: { produkt: 'TW-ERP', version: '2026.12.1', anmeldung: 'normal', einrichtungNoetig: false } }))
    // Sonst meldete der Update-Hinweis die echte Version des Hosts als neue.
    await page.route('**/api/system/update/hinweis', (r) => r.fulfill({ json: { jetzt: new Date().toISOString(), version: '2026.12.1', lauf: null } }))
    await openLaunchpad(page, theme)
    await page.goto('/#/module')
    await expect(page.getByRole('table', { name: 'Installierte Module' })).toBeVisible()
    await bild(page, 'module')
  })
}
