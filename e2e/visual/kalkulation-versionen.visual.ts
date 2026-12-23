import type { APIRequestContext, Page } from '@playwright/test'
import { expect, KA, materialpreis, mitDatenbank, OHNE_DB, test, vorartikelPerApi } from '../fixtures'

// Visuelle Regression Kalkulation Paket 3: Materialposition mit Zwischenstärke, freigegebene Version mit Vergleich, Wiederholteil, Richtpreise.
// Demomandant vorher und nachher zurückgesetzt (die Freigabe lässt sich nicht löschen); Tage stehen als TT.MM.JJJJ im Bild.
let artikel = ''
let nummer = 0
test.beforeAll(async ({ request }) => {
  if (!(await mitDatenbank(request))) return
  expect((await request.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
  await materialpreis(request, 'PE1000', 5)
  artikel = await vorartikelPerApi(request, 'VISUAL', { kunde: 'Demokunde 10001', zeichnungsnummer: 'GL-500', bezeichnung: 'Gleitleiste PE 1000 500 × 40 × 23' })
  const auftrag = {
    bezeichnung: 'Gleitleiste PE 1000 500 × 40 × 23', losgroesse: 50, staffelmengen: [10, 200], materialeinzelkostenJeStueck: 0, einmalkosten: [], saetze: [], teil: { artikel, index: 'A' },
    arbeitsgaenge: [
      { nummer: '0010', bezeichnung: 'Fräsen 5-Achs', ruestzeitMin: 30, stueckzeitMin: 8, maschinensatzEuro: 72, lohnsatzEuro: 38, arbeitsplatz: '2201', zeitbezug: 'JeZuschnitt' },
      { nummer: '0020', bezeichnung: 'Entgraten', ruestzeitMin: 5, stueckzeitMin: 0.5, maschinensatzEuro: 18, lohnsatzEuro: 40, arbeitsplatz: '3301' },
    ],
    materialpositionen: [{ bezeichnung: 'PE-UHMW (PE 1000)', werkstoff: 'PE1000', form: 'Platte', mass1: 25, laenge: 520, breite: 180, endstaerke: 23, teileJeZuschnitt: 4, einheit: 'KG', preisherkunft: 'Materialpreis' }],
  }
  const eins = await sende(request, 'post', KA, auftrag, 201)
  const frei = await sende(request, 'post', `${KA}/${eins.id}/freigeben`, { version: eins.version })
  const zwei = await sende(request, 'post', `${KA}/${eins.id}/neue-version`, { grund: 'Kunde nimmt 60 Stück', version: frei.version })
  const neu = await sende(request, 'put', `${KA}/${zwei.id}`, { version: zwei.version, auftrag: { ...auftrag, losgroesse: 60, staffelmengen: [10, 50, 200] } })
  await sende(request, 'post', `${KA}/${neu.id}/freigeben`, { version: neu.version })
  nummer = eins.nummer
})
test.afterAll(async ({ request }) => {
  if (await mitDatenbank(request)) expect((await request.post('/api/system/demo/zuruecksetzen')).status()).toBe(200)
})
test.beforeEach(async ({ request }) => { test.skip(!(await mitDatenbank(request)), OHNE_DB) })

async function sende(request: APIRequestContext, methode: 'post' | 'put', url: string, data: unknown, status?: number) {
  const r = await request[methode](url, { data })
  expect(status ? r.status() === status : r.ok(), `${url}: ${r.status()} ${await r.text()}`).toBe(true)
  return (await r.json()) as { id: string; nummer: number; version: number }
}

async function bild(page: Page, name: string, theme: string) {
  await page.waitForLoadState('networkidle')
  await page.evaluate(async () => {
    await document.fonts.ready
    const texte = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT)
    while (texte.nextNode()) if (texte.currentNode.nodeValue) texte.currentNode.nodeValue = texte.currentNode.nodeValue.replace(/\d\d\.\d\d\.\d{4}/g, 'TT.MM.JJJJ').replace(/\d\d\.\d\d\.\d\d, \d\d:\d\d/g, 'TT.MM.JJ, hh:mm')
  })
  await page.mouse.move(0, 0)
  await expect(page).toHaveScreenshot(`${name}-${theme}.png`, { mask: [page.locator('input[type=date]')] })
}

for (const theme of ['light', 'dark'] as const) {
  test.describe(theme, () => {
    test.beforeEach(async ({ page }) => { await page.addInitScript((t) => window.localStorage.setItem('tw-erp.theme', t), theme) })
    test('Freigegebene Version mit Material und Vergleich', async ({ page }) => {
      await page.setViewportSize({ width: 1707, height: 2100 })
      await page.goto(`/#/kalkulationen/${nummer}`)
      await expect(page.getByRole('table', { name: 'Staffelpreise im Vergleich' }).locator('tbody tr')).toHaveCount(4)
      // Die abweichende Endstärke klappt die Angaben zum Material von selbst auf.
      await expect(page.getByLabel('Bedarf, Material 1', { exact: true })).toContainText('gehobelt auf 23 mm')
      await bild(page, 'kalkulation-version', theme)
    })
    test('Wiederholteil', async ({ page }) => {
      await page.goto(`/#/kalkulation/artikel/${artikel}`)
      await expect(page.getByRole('region', { name: 'Dieses Teil ist schon kalkuliert' }).locator('tbody tr')).toHaveCount(4)
      await bild(page, 'kalkulation-wiederholteil', theme)
    })
    test('Richtpreise', async ({ page }) => {
      await page.goto('/#/richtpreise')
      await expect(page.getByRole('link', { name: 'Materialpreise öffnen' })).toBeVisible()
      await bild(page, 'kalkulation-richtpreise', theme)
    })
  })
}
