import type { Page } from '@playwright/test'
import { expect, mitDatenbank, OHNE_DB, test, waehle } from './fixtures'
import { pdfSeiten } from './pdftext'
import { eigenesFormat, lagerplattenwahl, oeffneVerschnittplan, zeile } from './verschnitt-ansichten'

// Druckansichten auf Papier: Am Bildschirm scrollt der Inhalt in fester Höhe, gedruckt werden muss alles, was in der Ansicht steht.
test.beforeEach(async ({ request }) => { test.skip(!(await mitDatenbank(request)), OHNE_DB) })

const ohneLeerraum = (t: string) => t.replace(/\s/g, '')
const drucke = async (p: Page) => {
  const seiten = pdfSeiten(await p.pdf({ format: 'A4', margin: { top: '12mm', bottom: '12mm', left: '12mm', right: '12mm' } }))
  // Der ganze Inhalt der Ansicht steht auf Papier, keine Seite ist leer oder fast leer.
  for (const s of seiten.slice(0, -1)) expect(s.length).toBeGreaterThan(150)
  expect(seiten.at(-1)?.length ?? 0).toBeGreaterThan(20)
  return seiten
}
/** Jede Zeile jeder Tabelle steht ganz auf einer Seite. */
const pruefeZeilen = async (p: Page, seiten: string[]) => {
  const zeilen = await p.getByRole('article').locator('tbody tr').evaluateAll((alle) => alle.map((z) => (z as HTMLElement).innerText))
  for (const z of zeilen) expect(seiten.some((s) => s.includes(ohneLeerraum(z))), `Zeile fehlt oder ist zerschnitten: ${z}`).toBe(true)
  return zeilen.length
}

test('Preisliste mit 140 Zeilen: jede Zeile steht im Druck, der Tabellenkopf auf jeder Seite', async ({ page }) => {
  await page.route('**/api/preise/listen/nummer/500000?**', async (r) => {
    const liste = (await (await r.fetch()).json()) as { zeilen: Record<string, unknown>[] }
    const zeilen = Array.from({ length: 140 }, (_, i) => ({ ...liste.zeilen[0], id: `z${i}`, nr: i + 1, artikel: `DRUCK-${String(i + 1).padStart(3, '0')}`, artikelBezeichnung: 'Demoteil' }))
    await r.fulfill({ json: { ...liste, zeilen } })
  })
  await page.goto('/#/preislisten-druck/500000/1')
  await expect(page.getByRole('cell', { name: /^DRUCK-140/ })).toBeAttached()
  const seiten = await drucke(page)
  expect(seiten.length).toBeGreaterThan(2)
  expect(await pruefeZeilen(page, seiten)).toBe(140)
  for (const s of seiten.filter((x) => x.includes('DRUCK-'))) expect(s).toContain('MaterialoderArtikel')
  expect(seiten.at(-1)).toContain('MaßgeblichistderTag')
  expect(seiten.join('')).not.toContain('ZurückzurListe')
})

test('Verschnittplan mit langer Schnittfolge: jeder Schnitt steht im Druck, der Tabellenkopf auf jeder Seite', async ({ page }) => {
  await oeffneVerschnittplan(page)
  await page.locator('#vs-dicke').fill('20')
  await zeile(page, 1, '205', '105', '150')
  await eigenesFormat(page, 1, '3050', '1250')
  await page.getByRole('button', { name: 'Plan zeigen: 3.050 × 1.250' }).click()
  await page.getByRole('button', { name: 'Druckansicht' }).click()
  await expect(page.getByRole('article')).toContainText('Schnittfolge')
  const seiten = await drucke(page)
  expect(seiten.length).toBeGreaterThan(1)
  expect(await pruefeZeilen(page, seiten)).toBeGreaterThan(40)
  // Seiten, die mitten in der Schnittfolge beginnen, wiederholen deren Kopf.
  for (const s of seiten.slice(1)) expect(s).toContain('Anschlagmm')
})

test('Pressplatten mit Spanner, Lagerplatten und mehreren Aufteilungen: Flächen, Lagerliste, jede Zeichnung und jede Schnittfolge stehen vollständig im Druck', async ({ page }) => {
  await oeffneVerschnittplan(page)
  await waehle(page.locator('#vs-werkstoff'), 'PE1000')
  await page.locator('#vs-dicke').fill('20')
  await page.getByRole('checkbox', { name: 'Beide Seiten hobeln' }).check()
  await lagerplattenwahl(page)
  await zeile(page, 1, '1000', '500', '28')
  await page.getByRole('button', { name: 'Zeile hinzufügen' }).click()
  await zeile(page, 2, '410', '220', '20')
  await eigenesFormat(page, 1, '6140', '2080')
  await page.getByLabel('Pressplatte, Format 1').check()
  await page.locator('#vs-klemmrand').fill('120')
  await page.getByRole('button', { name: 'Plan zeigen: 6.140 × 2.080' }).click()
  await expect(page.getByRole('table', { name: 'Fürs Lager mitgefertigt' })).toBeVisible()
  await expect(page.locator('[aria-busy="true"]')).toHaveCount(0)
  await page.getByRole('button', { name: 'Druckansicht' }).click()
  const blatt = page.getByRole('article')
  await expect(blatt).toContainText('Fürs Lager mitgefertigt')
  const aufteilungen = await blatt.getByRole('img', { name: /^Platte [A-Z]+,/ }).count()
  expect(aufteilungen).toBeGreaterThan(1)

  const seiten = await drucke(page)
  const alles = seiten.join('')
  expect(seiten.length).toBeGreaterThan(2)
  expect(await pruefeZeilen(page, seiten)).toBeGreaterThan(40)
  for (const t of ['Klemmrand', 'Fläche,', 'Besäumrand', 'FürsLagermitgefertigt', 'ImSpannermm', 'Spanner120mm,gestricheltgezeichnet']) expect(alles).toContain(t)
  for (const name of await blatt.getByRole('heading', { name: /^Platte [A-Z]+: / }).allInnerTexts()) {
    // Überschrift und Zeichnung derselben Aufteilung stehen zusammen: Die Seite nennt auch das Rohmaß am Rand der Zeichnung.
    const seite = seiten.find((s) => s.includes(ohneLeerraum(name)))
    expect(seite, name).toBeDefined()
    expect(seite).toContain('6.140')
    expect(seite).toContain('Spanner,Stufe1')
  }
  // Seiten, die mitten in einer Schnittfolge beginnen, wiederholen deren Kopf.
  for (const s of seiten.filter((x) => /Streifen\d/.test(x))) expect(s).toContain('ImSpannermm')
})
