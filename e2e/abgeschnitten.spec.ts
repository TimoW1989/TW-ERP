import type { Page } from '@playwright/test'
import { AUFTRAGSANSICHTEN } from './auftrag-ansichten'
import { DUBLETTENANSICHTEN } from './dubletten-ansichten'
import { demoWelle, expect, mitDatenbank, OHNE_DB, openDetail, openKalkulationBearbeiten, test } from './fixtures'
import { PARTNERANSICHTEN } from './partner-ansichten'
import { PREISANSICHTEN } from './preise-ansichten'

// Was bei 1280 px abgeschnitten war: Tabellen breiter als ihre Karte, Platzhalter der Suche, AG-Nummer und Maße der Skizze.
test.beforeEach(async ({ page, request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
  await page.setViewportSize({ width: 1280, height: 800 })
})
const oeffne = async (p: Page, ansichten: readonly { name: string; open: (p: Page, t: 'light' | 'dark') => Promise<unknown> }[], name: string) => {
  await ansichten.find((a) => a.name === name)?.open(p, 'light')
  await p.evaluate(() => document.fonts.ready)
}

for (const [wo, ansichten, name] of [['Gesperrter Partner', PARTNERANSICHTEN, 'gesperrt'], ['Kunde mit Aufträgen', AUFTRAGSANSICHTEN, 'kunde'], ['Preisregeln', PREISANSICHTEN, 'regeln']] as const) {
  test(`${wo}: jede Tabelle passt bei 1280 px in ihre Karte`, async ({ page }) => {
    await oeffne(page, ansichten, name)
    await expect(page.locator('.tw-tabelle-region table').first()).toBeVisible()
    const zuBreit = await page.locator('.tw-tabelle-region').evaluateAll((l) => l.filter((e) => e.scrollWidth > e.clientWidth).map((e) => `${e.querySelector('table')?.getAttribute('aria-labelledby') ?? ''}: ${e.scrollWidth} in ${e.clientWidth}`))
    expect(zuBreit).toEqual([])
  })
}

/** Der Platzhalter mit der Schrift des Feldes gemessen, gegen den Platz darin. */
const platzhalter = (page: Page, id: string) => page.locator(id).evaluate((e: HTMLInputElement) => {
  const s = getComputedStyle(e)
  const c = document.createElement('canvas').getContext('2d')
  if (!c) throw new Error('kein Zeichenkontext')
  c.font = `${s.fontWeight} ${s.fontSize} ${s.fontFamily}`
  return e.clientWidth - parseFloat(s.paddingLeft) - parseFloat(s.paddingRight) - c.measureText(e.placeholder).width
})
for (const [wo, weg, id] of [['Artikelliste', 'artikel', '#mm-suche'], ['Prüfmittelliste', 'pruefmittel', '#pm-suche'], ['Prüfmittelausgabe', 'pruefmittel-ausgabe', '#pa-suche'], ['Sendungen', 'sendungen', '#ps-suche'], ['Kosten der Kalibrierungen', 'pruefmittel-kosten', '#pk-suche'], ['Betriebsmittel', 'betriebsmittel', '#cf-suche'], ['Partner', 'partner', '#bp-suche'], ['Fertigungsaufträge', 'fertigungsauftraege', '#fa-suche'], ['Ohne Fertigungsauftrag', 'fertigungsauftraege?ansicht=ohne', '#fo-suche']] as const) {
  test(`${wo}: Platzhalter der Suche ist ganz zu lesen`, async ({ page }) => {
    await page.goto(`/#/${weg}`)
    await expect(page.locator(id)).toBeVisible()
    await page.evaluate(() => document.fonts.ready)
    expect(await platzhalter(page, id)).toBeGreaterThanOrEqual(0)
  })
}
test('Dubletten: Platzhalter der Suche ist ganz zu lesen', async ({ page }) => {
  await oeffne(page, DUBLETTENANSICHTEN, 'liste')
  expect(await platzhalter(page, '#du-suche')).toBeGreaterThanOrEqual(0)
})

test('Kalkulation: AG-Nummer mit Buchstabe und die Maße der Skizze sind ganz zu sehen', async ({ page, request }) => {
  await openKalkulationBearbeiten(page, await demoWelle(request))
  const dialog = await openDetail(page, '0010')
  await page.evaluate(() => document.fonts.ready)
  const draussen = await dialog.locator('svg.tw-sketch').first().evaluate((svg) => {
    const r = svg.getBoundingClientRect()
    return [...svg.querySelectorAll('text')].filter((t) => { const b = t.getBoundingClientRect(); return b.left < r.left || b.right > r.right }).map((t) => t.textContent)
  })
  expect(draussen).toEqual([])
  const nummer = page.locator('input[data-spalte="nr"]').first()
  await nummer.evaluate((e: HTMLInputElement) => { e.value = '0010C' })
  expect(await nummer.evaluate((e) => e.scrollWidth - e.clientWidth)).toBe(0)
})
