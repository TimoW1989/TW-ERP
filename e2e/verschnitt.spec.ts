import { alsAdmin, expect, mitDatenbank, OHNE_DB, test, waehle } from './fixtures'
import { eigenesFormat, oeffneVerschnittplan, oeffneZuschnittvorgaben, zeile } from './verschnitt-ansichten'

// Verschnittplan (KA31) und Zuschnittvorgaben (OMB2) im echten Host.
test.beforeEach(async ({ request }) => { test.skip(!(await mitDatenbank(request)), OHNE_DB) })

test.describe('KA31 als Vertrieb', () => {
  test.use({ rolle: 'vertrieb' })

  test('Zuschnitt aus Lagerplatten: T-Code, Vergleich, Plan mit Schnittfolge und Druckansicht', async ({ page }) => {
    const werkstoff = await alsAdmin(async (admin) => {
      const stamm = (await (await admin.get('/api/kalkulation/verschnitt/stamm')).json()) as { werkstoffe: { nummer: string }[] }
      for (const w of stamm.werkstoffe) {
        const platten = (await (await admin.get(`/api/kalkulation/verschnitt/platten?werkstoff=${encodeURIComponent(w.nummer)}`)).json()) as { dickeMm: number; laengeMm: number }[]
        if (platten.some((p) => p.dickeMm === 20 && p.laengeMm === 3050)) return w.nummer
      }
      return ''
    })
    expect(werkstoff).not.toBe('')
    await page.goto('/#/t/KA31')
    await expect(page).toHaveURL(/#\/(t\/KA31|verschnittplan)$/)
    await waehle(page.locator('#vs-werkstoff'), werkstoff)
    await page.locator('#vs-dicke').fill('20')
    await zeile(page, 1, '505', '305', '22')
    const vergleich = page.getByRole('table', { name: 'Formate im Vergleich' })
    const reihe = vergleich.getByRole('row').filter({ hasText: '3.050 × 1.250' })
    await expect(reihe).toContainText('88,9')
    await reihe.getByRole('button', { name: /^Plan .* zeigen$/ }).click()
    await expect(page.getByText('Bestmöglich: Eine Platte genügt.')).toBeVisible()
    await expect(page.getByText(/Höchstens 22 Stück je Platte; alle längs 20/)).toBeVisible()
    await expect(page.getByRole('img', { name: /^Platte A, 3\.050 × 1\.250 mm: 22 Zuschnitte/ })).toBeVisible()
    await page.getByText(/^Schnittfolge: \d+ Schnitte je Platte$/).click()
    await expect(page.getByRole('table', { name: 'Schnittfolge Platte A' }).getByRole('row').nth(1)).toContainText('Platte')
    // Der Vertrieb sieht keine Preise und Sätze, weil der Plan keine kennt.
    await expect(page.locator('.tw-objpage')).not.toContainText('€')

    await page.getByRole('button', { name: 'Druckansicht' }).click()
    await expect(page.getByRole('article')).toContainText('1 × Platte 3.050 × 1.250 × 20 mm')
    await expect(page.getByRole('table', { name: 'Schnittfolge Platte A' })).toBeVisible()
    await page.getByRole('button', { name: 'Zurück zur Eingabe' }).click()
    await expect(page.locator('#vs-dicke')).toHaveValue('20')
  })

  test('Die Vorgaben (OMB2) bleiben zu', async ({ page }) => {
    await page.goto('/#/zuschnittvorgaben')
    await expect(page.getByText(/Berechtigung/).first()).toBeVisible()
    await expect(page.locator('#zv-fugeMm')).toHaveCount(0)
  })
})

test('Fertigteil: Rohmaß aus Aufmaß und Teilen je Zuschnitt, eigene Formate mit begrenzter Anzahl', async ({ page }) => {
  await oeffneVerschnittplan(page)
  await page.getByRole('button', { name: 'Fertigteile' }).click()
  await expect(page.getByRole('checkbox', { name: 'Beide Seiten hobeln' })).toBeChecked()
  await page.locator('#vs-dicke').fill('20')
  await zeile(page, 1, '100', '60', '25')
  await eigenesFormat(page, 1, '1000', '700', '1')
  await expect(page.locator('#vs-aufmass-msg')).toContainText('fehlt')
  await page.locator('#vs-aufmass').fill('5')
  await expect(page.getByText('Zeile 1: 110 × 70 mm, 25 Stück')).toBeVisible()
  await expect(page.getByText(/Plattendicke 22 mm/)).toBeVisible()
  await page.getByLabel('Teile je Zuschnitt, Zeile 1').fill('4')
  await expect(page.locator('#vs-abstand-msg')).toContainText('fehlt')
  await page.locator('#vs-abstand').fill('10')
  await expect(page.getByText(/Zeile 1: .* mm, 7 Stück mit je .* Teilen, 3 Teile über/)).toBeVisible()
  await page.getByLabel('Menge, Zeile 1', { exact: true }).fill('4000')
  await expect(page.getByText(/Es fehlen [\d.]+ Zuschnitte/)).toBeVisible()
})

test('Andere Fuge kostet Stück: Warnung am Plan; falsche Eingabe steht am Feld', async ({ page }) => {
  await oeffneVerschnittplan(page)
  await page.locator('#vs-dicke').fill('20')
  await zeile(page, 1, '200', '200', '50')
  await eigenesFormat(page, 1, '2050', '1020')
  await expect(page.getByText('Mit 7 mm statt 5 mm Fuge: 36 statt 50 Stück je Platte, 2 statt 1 Platten.')).toBeVisible()
  await expect(page.getByText(/Passt nur ganz genau/)).toBeVisible()
  await page.locator('#vs-fuge').fill('4.5')
  await expect(page.locator('#vs-fuge-msg')).toHaveText('Bitte Komma verwenden: 4,5.')
})

test.describe('OMB2', () => {
  test.describe.configure({ mode: 'serial' })
  test.use({ expectedConsoleErrors: [/status of 400/] })

  test('Vorgaben ändern, Feldfehler, Verlauf; danach wieder wie vorher', async ({ page, request }) => {
    const vorher = (await (await request.get('/api/material/zuschnittvorgaben')).json()) as { vorgaben: Record<string, unknown> }
    try {
      await oeffneZuschnittvorgaben(page)
      await page.locator('#zv-restLangMm').fill('100')
      await page.getByRole('button', { name: /^Sichern/ }).click()
      await expect(page.locator('#zv-restLangMm-msg')).toContainText('nicht kürzer')
      await page.locator('#zv-restLangMm').fill('600')
      await page.keyboard.press('Control+s')
      await expect(page.getByText('Zuschnittvorgaben gesichert.')).toBeVisible()
      await expect(page.locator('#zv-restLangMm')).toHaveValue('600')
      await page.reload()
      await expect(page.locator('#zv-restLangMm')).toHaveValue('600')
    } finally {
      const stand = (await (await request.get('/api/material/zuschnittvorgaben')).json()) as { version: number }
      expect((await request.put('/api/material/zuschnittvorgaben', { data: { ...vorher.vorgaben, version: stand.version } })).status()).toBe(200)
    }
  })
})
