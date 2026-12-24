import type { Page } from '@playwright/test'
import { expect, mitDatenbank, OHNE_DB, test, waehleVorlage, weiter } from './fixtures'

// Gemeinsame Suchlogik der Listen (lib/suche): Wörter einzeln, Ø, ×/x, Komma/Punkt und Leerzeichen egal.
const LISTEN: { name: string; hash: string; faelle: [string, string][]; nichts: string }[] = [
  { name: 'MM03', hash: '/#/artikel', faelle: [['rundstahl 40', '20000001'], ['Ø40', '20000001'], ['rund c45', '20000001'], ['60.3x5', '20000003'], ['1.0503 rund', '20000001']], nichts: 'rundstahl 41' },
  { name: 'CR01', hash: '/#/arbeitsplaetze', faelle: [['cnc drehen', '2101'], ['laser3030', '3101']], nichts: 'cnc bohren' },
  { name: 'CF03', hash: '/#/betriebsmittel-anzeigen', faelle: [['10001 DEMOKUNDE', 'BM-00006']], nichts: 'demokunde 99' },
  { name: 'MSC3', hash: '/#/charge-anzeigen', faelle: [['1.0503', '26-000013'], ['rund c45', '26-000013'], ['Ø40 s-26', '26-000013']], nichts: '1.0503 platte' },
]

async function suche(page: Page, text: string) {
  await page.getByRole('searchbox', { name: 'Suche' }).fill(text)
}

for (const l of LISTEN) {
  test(`${l.name}: Wörter einzeln`, async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    await page.goto(l.hash)
    for (const [text, nummer] of l.faelle) {
      await suche(page, text)
      await expect(page.getByRole('link', { name: nummer, exact: true })).toBeVisible()
    }
    await suche(page, l.nichts)
    await expect(page.locator('tbody a')).toHaveCount(0)
  })
}

test('MM03: ein Maß in der Suche stellt genau diese Dicke nach vorn, bis jemand selbst sortiert', async ({ page, request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
  await page.goto('/#/artikel')
  await suche(page, '20 mm')
  await expect(page.locator('tbody tr').first()).toContainText('20')
  const erste = await page.locator('tbody a').first().textContent()
  const { zeilen } = (await (await request.get(`/api/material/artikel?nummer=${erste}`)).json()) as { zeilen: { mass1: number }[] }
  expect(zeilen[0]?.mass1).toBe(20)
})

test('KA03: Wörter einzeln und Nummer', async ({ page, request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
  await page.goto('/#/kalkulationen')
  const liste = page.getByRole('table', { name: 'Kalkulationsliste' })
  await expect(liste.getByRole('row', { name: /Welle Ø40/ }).first()).toBeVisible()
  await suche(page, '40 welle')
  await expect(liste.getByRole('row', { name: /Welle Ø40/ }).first()).toBeVisible()
  await expect(liste.getByRole('row', { name: /Konsole 3 mm/ })).toHaveCount(0)
  await suche(page, 'mm 3 konsole')
  await expect(liste.getByRole('row', { name: /Konsole 3 mm/ }).first()).toBeVisible()
})

test.describe('Werkstoff über Kurznamen', () => {
  test.use({ rolle: 'av' })

  test('MM01: „C45“ zeigt 1.0503, unbekannter Name mit Hinweis', async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    await page.goto('/#/artikel-anlegen')
    await waehleVorlage(page, 'Fertigteil', 'drehteil')
    await weiter(page, 'Werkstoff')
    const feld = page.getByRole('searchbox', { name: 'Werkstoff suchen' })
    const zeilen = page.getByRole('table', { name: 'Werkstoff' }).locator('tbody tr')
    await feld.fill('c45')
    await expect(zeilen).toHaveCount(1)
    await expect(zeilen).toContainText('1.0503')
    await feld.fill('gibt es nicht')
    await expect(zeilen).toContainText('Kein Werkstoff passt zur Suche.')
    await feld.fill('PE 1000')
    await expect(zeilen).toContainText('PE1000')
  })
})
