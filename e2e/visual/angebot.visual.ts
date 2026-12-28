import type { Page } from '@playwright/test'
import { ANGEBOTSANSICHTEN } from '../angebot-ansichten'
import { expect, mitDatenbank, OHNE_DB, test } from '../fixtures'

// Visuelle Regression Angebote in Hell und Dunkel, Bearbeiten und Anzeigen auch bei 1280 px; vorher Demomandant zurücksetzen. Alles mit dem Tagesdatum ist maskiert.
test.beforeAll(async ({ request }) => {
  if (await mitDatenbank(request)) expect((await request.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
})

/** Fester Tag: die Uhr im Browser und die Tage, die der Server aus dem Tag des Zurücksetzens rechnet; „gültig bis“ steht auch in den Texten des Angebots. */
async function festerTag(page: Page) {
  await page.clock.setFixedTime(new Date('2026-12-24T10:00:00'))
  await page.route(/\/api\/angebot\/angebote\/(nummer\/\d+|[0-9a-f-]{36})/, async (r) => {
    const antwort = await r.fetch()
    let text = await antwort.text()
    if (!antwort.headers()['content-type']?.includes('json')) return r.fulfill({ response: antwort })
    const a = JSON.parse(text) as { angebotsdatum?: string; gueltigBis?: string; anfragedatum?: string | null }
    // Auch der Tag der Anfrage: Er darf nicht nach dem festen Angebotsdatum liegen, sonst rechnet der Server nicht.
    for (const [ist, soll] of [[a.anfragedatum, '2026-12-21'], [a.gueltigBis, '2027-01-23'], [a.angebotsdatum, '2026-12-24']]) {
      if (ist && soll) text = text.replaceAll(ist, soll).replaceAll(ist.split('-').reverse().join('.'), soll.split('-').reverse().join('.'))
    }
    return r.fulfill({ response: antwort, body: text })
  })
}

const FAELLE = [
  ...(['light', 'dark'] as const).flatMap((theme) => ANGEBOTSANSICHTEN.map((a) => ({ a, theme, breite: 0, datei: `angebot-${a.name}-${theme}` }))),
  ...ANGEBOTSANSICHTEN.filter((a) => a.name !== 'anlegen').map((a) => ({ a, theme: 'light' as const, breite: 1280, datei: `angebot-${a.name}-1280` })),
]
for (const { a, theme, breite, datei } of FAELLE) {
  test(`Angebote ${datei}`, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    if (breite) await page.setViewportSize({ width: breite, height: 800 })
    if (a.name === 'toleranz') await festerTag(page)
    await a.open(page, theme)
    if (a.name === 'toleranz') await expect(page.getByLabel('Text nach den Positionen')).toHaveValue(/gültig bis 23\.01\.2027/)
    await page.waitForLoadState('networkidle')
    await page.evaluate(() => document.fonts.ready)
    await expect(page).toHaveScreenshot(`${datei}.png`, { mask: [page.locator('[data-geaendert]'), page.locator('[data-tag]'), page.locator('.tw-objhead-sub'), page.locator('input[type="date"]'), page.locator('#card-aenderungen')] })
  })
}
