import { expect, mitDatenbank, OHNE_DB, test } from '../fixtures'
import { PARTNERANSICHTEN } from '../partner-ansichten'

// Visuelle Regression Geschäftspartner in Hell und Dunkel, Kunde und Bedingungen auch bei 1280 px; vorher Demomandant zurücksetzen, Zeitpunkte sind maskiert.
test.beforeAll(async ({ request }) => {
  if (await mitDatenbank(request)) expect((await request.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
})

const FAELLE = [
  ...(['light', 'dark'] as const).flatMap((theme) => PARTNERANSICHTEN.map((a) => ({ a, theme, breite: 0, name: `${a.name} ${theme}` }))),
  ...PARTNERANSICHTEN.filter((a) => ['gesperrt', 'bedingungen'].includes(a.name)).map((a) => ({ a, theme: 'light' as const, breite: 1280, name: `${a.name} 1280` })),
]
for (const { a, theme, breite, name } of FAELLE) {
  test(`Partner ${name}`, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    if (breite) await page.setViewportSize({ width: breite, height: 800 })
    await a.open(page, theme)
    await page.waitForLoadState('networkidle')
    await page.evaluate(() => document.fonts.ready)
    // Aufträge am Kunden: Tage und Jahre rechnen die Demodaten von heute aus. Platzhalter statt Maske, denn die läge auch über einem Dialog davor.
    await page.evaluate(() => {
      for (const e of document.querySelectorAll('ul[aria-label="Nächste Lieferungen"] [data-tag], ul[aria-label="Laufende Rahmen"] [data-tag], ul[aria-label="Noch nicht bestätigt"] .tw-caption, .tw-vo-umsatz dt')) {
        for (const t of e.childNodes) if (t.nodeValue) t.nodeValue = t.nodeValue.replace(/\d\d\.\d\d\.\d{4}/g, 'TT.MM.JJJJ').replace(/^Geliefert \d{4}$/, 'Geliefert JJJJ')
      }
      // Der Abruf der Demodaten ist seit 20 Tagen geliefert: Im Januar zählt er zum Vorjahr, danach zum laufenden Jahr.
      document.querySelectorAll('.tw-vo-umsatz dt + dd').forEach((e, i) => { if (i % 3 > 0) e.textContent = '0,00 €' })
    })
    await expect(page).toHaveScreenshot(`partner-${name.replace(' ', '-')}.png`, {
      mask: [page.locator('[data-geaendert]'), page.locator('.tw-objhead-sub'), page.locator('#card-aenderungen'), page.getByRole('list', { name: 'Sperren' }).locator('.tw-caption')],
    })
  })
}
