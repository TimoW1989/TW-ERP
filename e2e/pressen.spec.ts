import AxeBuilder from '@axe-core/playwright'
import type { APIRequestContext } from '@playwright/test'
import { alsAdmin, bestaetige, expect, FP, mitDatenbank, OHNE_DB, openArbeitsplatz, test, waehle } from './fixtures'
import { oeffneVerschnittplan } from './verschnitt-ansichten'
import { oeffnePresszeiten } from './pressen-ansichten'

// Pressen P1 im echten Host: Beispielpressen aus SCC4, Presse in CR02, Pressform in CF01, Presszeiten und Auskunft in OP4P, Formate in KA31.
// Die Pressen gehören nicht zum Grundbestand und verschwinden danach wieder.
test.describe.configure({ mode: 'serial' })
const PRESSEN = ['5101', '5201', '5301']
const JSONLISTE = async <T>(r: APIRequestContext, url: string) => (await (await r.get(url)).json()) as T

async function aufraeumen(r: APIRequestContext) {
  for (const z of (await JSONLISTE<{ zeilen: { id: string; version: number }[] }>(r, `${FP}/presszeiten`)).zeilen) await r.delete(`${FP}/presszeiten/${z.id}?version=${z.version}`)
  for (const b of await JSONLISTE<{ id: string }[]>(r, `${FP}/betriebsmittel?art=Pressform`)) await r.delete(`${FP}/betriebsmittel/${b.id}`)
  for (const a of await JSONLISTE<{ id: string; nummer: string }[]>(r, `${FP}/arbeitsplaetze`)) if (PRESSEN.includes(a.nummer)) await r.delete(`${FP}/arbeitsplaetze/${a.id}`)
}

test.beforeAll(async ({ request }) => {
  if (!(await mitDatenbank(request))) return
  await alsAdmin(async (r) => {
    await aufraeumen(r)
    expect((await r.post('/api/system/demo/zusatz/pressen')).status()).toBe(200)
  })
})
test.afterAll(async ({ request }) => { if (await mitDatenbank(request)) await alsAdmin(aufraeumen) })
test.beforeEach(async ({ request }) => { test.skip(!(await mitDatenbank(request)), OHNE_DB) })

test('OP4P: genau 100 mm auf allen Pressen, 100,1 mm nur auf der 4×2, mit Grund', async ({ page }) => {
  await oeffnePresszeiten(page)
  await waehle(page.locator('#pw-werkstoff'), 'PE1000')
  await page.locator('#pw-dicke').fill('98')
  await page.getByRole('checkbox', { name: /^Gehobelt/ }).check()
  await page.getByRole('button', { name: 'Pressen prüfen' }).click()
  const ergebnis = page.getByRole('table', { name: 'Ergebnis je Presse' })
  await expect(page.getByText(/^Rohdicke mindestens 100 mm/)).toBeVisible()
  await expect(ergebnis.getByText('Geeignet')).toHaveCount(3)

  await page.locator('#pw-dicke').fill('98,1')
  // Die alte Antwort gilt nicht mehr und verschwindet sofort.
  await expect(ergebnis).toHaveCount(0)
  await page.getByRole('button', { name: 'Pressen prüfen' }).click()
  await expect(page.getByText(/^Rohdicke mindestens 100,1 mm/)).toBeVisible()
  await expect(ergebnis.getByText('Geeignet')).toHaveCount(1)
  await expect(ergebnis.getByRole('row').filter({ hasText: '5301' })).toContainText('Geeignet')
  await expect(ergebnis.getByRole('row').filter({ hasText: '5101' })).toContainText('100 mm')

  // Format: 6 m passen nicht auf die 4×2, 20 mm pressblank dauern 60 min, zwei Etagen also 30 min je Platte.
  await page.locator('#pw-dicke').fill('20')
  await page.getByRole('checkbox', { name: /^Gehobelt/ }).uncheck()
  await page.locator('#pw-laenge').fill('6.000')
  await page.locator('#pw-breite').fill('2.000')
  await page.getByRole('button', { name: 'Pressen prüfen' }).click()
  await expect(ergebnis.getByText('Geeignet')).toHaveCount(2)
  await expect(ergebnis.getByRole('row').filter({ hasText: '5201' })).toContainText(/60\s*min.*2.*30\s*min/)
  await expect(ergebnis.getByRole('row').filter({ hasText: '5301' })).toContainText('Geht nicht')
})

test.describe('Eingabefehler', () => {
  test.use({ expectedConsoleErrors: [/status of 400/] })
  test('OP4P: Überschneidung steht am Feld, Lücke steht unter der Tabelle, neue Zeile rechnet den Zyklus', async ({ page }) => {
    await oeffnePresszeiten(page)
    await expect(page.getByText('Beispiel, kein Richtwert').first()).toBeVisible()
    await waehle(page.locator('#op4p-werkstoff'), 'PE1000')
    await waehle(page.locator('#op4p-presse'), '5301')
    for (const [feld, wert] of [['dickeVonMm', '150'], ['dickeBisMm', '210'], ['vorbereitungMin', '15'], ['heizenMin', '22'], ['haltenMin', '11'], ['kuehlenMin', '33'], ['entnahmeMin', '15']] as const) await page.locator(`#op4p-${feld}`).fill(wert)
    await page.locator('#op4p-bemerkung').fill('Beispiel E2E')
    await page.getByRole('button', { name: 'Sichern' }).click()
    await expect(page.locator('#op4p-dickeVonMm-msg')).toContainText('100,1')
    await page.locator('#op4p-dickeVonMm').fill('205')
    await page.getByRole('button', { name: 'Sichern' }).click()
    await expect(page.getByText(/PE1000, 205 bis 210 mm, Presse 5301 gesichert/)).toBeVisible()
    const neu = page.getByRole('row').filter({ hasText: '205 bis 210 mm' })
    await expect(neu).toContainText(/81\s*min/)
    await neu.getByRole('button', { name: /löschen$/ }).click()
    await bestaetige(page, /löschen\?$/)
    await expect(neu).toHaveCount(0)

    await page.getByRole('button', { name: 'PE1000, 50,1 bis 100 mm, alle Pressen ändern' }).click()
    await expect(page.locator('#op4p-dickeVonMm')).toBeFocused()
    await page.locator('#op4p-dickeVonMm').fill('60')
    await page.getByRole('button', { name: 'Sichern' }).click()
    await expect(page.getByText(/PE1000 auf 5101 .*: 50,1 bis 59,9 mm/)).toBeVisible()
  })
})

test('CR02 zeigt Etagen, Dicke und Pressform; CF01 legt eine zweite Form an, KA31 bietet beide Formate an', async ({ page }) => {
  await openArbeitsplatz(page, '5301')
  await expect(page.locator('#ap-pressEtagen')).toHaveValue('1')
  await expect(page.locator('#ap-pressDickeBisMm')).toHaveValue('200')
  await expect(page.getByRole('link', { name: /Pressform 4 × 2 \(Beispiel\), 4\.140 × 2\.080 mm/ })).toBeVisible()
  // Die Karte „Presse“ gibt es nur mit einer Presse, also nicht in a11y.spec.
  expect((await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze()).violations.filter((v) => v.impact === 'serious' || v.impact === 'critical').map((v) => v.id)).toEqual([])

  await page.goto('/#/betriebsmittel-anlegen')
  await page.getByLabel('Bezeichnung').fill('Pressform E2E')
  await expect(page.locator('#cf-formatLaengeMm')).toHaveCount(0)
  await waehle(page.locator('#cf-art'), 'Pressform')
  await page.locator('#cf-formatLaengeMm').fill('3.100')
  await page.locator('#cf-formatBreiteMm').fill('1.050')
  await waehle(page.getByLabel('Arbeitsplatz'), '5301')
  await page.keyboard.press('Control+s')
  await expect(page).toHaveURL(/#\/betriebsmittel\/BM-\d+$/)
  await expect(page.locator('#cf-formatLaengeMm')).toHaveValue('3.100')

  await oeffneVerschnittplan(page)
  await page.getByText('Pressplatte, eigenes Format, Säge, Fuge, Plattendicke').click()
  await page.locator('#vs-pressformat').click()
  await expect(page.getByRole('option', { name: /^3\.100 × 1\.050 mm/ })).toBeVisible()
  await page.getByRole('option', { name: /^12\.250 × 2\.080 mm/ }).click()
  await expect(page.getByLabel('Länge, Format 1', { exact: true })).toHaveValue('12.250')
  await expect(page.getByLabel('Breite, Format 1', { exact: true })).toHaveValue('2.080')
  await expect(page.getByLabel('Besäumrand, Format 1')).toHaveValue('15')
  await expect(page.getByLabel('Pressplatte, Format 1')).toBeChecked()
  await page.locator('#vs-dicke').fill('120')
  await page.getByLabel('Länge, Zeile 1', { exact: true }).fill('505')
  await page.getByLabel('Breite, Zeile 1', { exact: true }).fill('305')
  await page.getByLabel('Menge, Zeile 1', { exact: true }).fill('10')
  await expect(page.getByText('Zu diesem Format passt die Dicke nicht.')).toBeVisible()
  await page.locator('#vs-dicke').fill('100')
  await expect(page.getByText('Zu diesem Format passt die Dicke nicht.')).toHaveCount(0)
})

test.describe('Werker', () => {
  test.use({ rolle: 'werker' })
  test('sieht Zeiten und Auskunft, ändert aber nichts', async ({ page, request }) => {
    await oeffnePresszeiten(page)
    await expect(page.getByRole('table', { name: 'Gepflegte Zeiten' })).toContainText('PE1000')
    await expect(page.getByRole('button', { name: 'Pressen prüfen' })).toBeVisible()
    await expect(page.getByRole('button', { name: 'Sichern' })).toHaveCount(0)
    expect((await request.post(`${FP}/presszeiten`, { data: {} })).status()).toBe(403)
  })
})
