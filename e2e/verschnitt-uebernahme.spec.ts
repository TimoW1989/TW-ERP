import type { Page } from '@playwright/test'
import { VA } from './angebot-ansichten'
import { zuschnitt } from './preise-ansichten'
import { expect, mitDatenbank, OHNE_DB, test, waehle } from './fixtures'
import { eigenesFormat, lagerplattenwahl, plattenkalkulation, rohmassFinden, zeile } from './verschnitt-ansichten'

// Verschnittplan (KA31) aus Angebot, Preisauskunft und Kalkulation, ohne Abtippen. Beträge von Hand: PE1000 0,93 g/cm³, REIN 20 mm 6,80 €/kg (Demopreis).
test.beforeEach(async ({ request }) => { test.skip(!(await mitDatenbank(request)), OHNE_DB) })
const plantitel = (page: Page) => page.getByRole('heading', { level: 1, name: 'Verschnittplan' })
const summe = (page: Page) => page.locator('.tw-vk-preis strong')

test.describe('Vertrieb', () => {
  test.use({ rolle: 'vertrieb' })

  test('VA22 → KA31: ein Klick, getrennt nach Dicke; Summe und ungesicherte Eingaben bleiben', async ({ page, request }) => {
    const stueck = (platte: number | null, menge: number) => ({ art: 'Zuschnitt', werkstoff: 'PE1000', sorte: 'REIN', oberflaeche: 'Gehobelt', laengeMm: 505, breiteMm: 305, staerkeMm: 20, ausgangsdickeMm: platte, mengen: [{ menge }] })
    const r = await request.post(VA, { data: { partner: '100002', positionen: [stueck(null, 12), stueck(25, 5)] } })
    expect(r.status(), await r.text()).toBe(201)
    const a = (await r.json()) as { id: string; nummer: number; version: number }
    try {
      await page.goto(`/#/angebote/${a.nummer}`)
      await expect(summe(page)).toHaveText(/\d,\d\d\s€$/)
      await expect(page.locator('.tw-va-zeilen')).not.toHaveAttribute('aria-busy', 'true')
      const vorher = (await summe(page).textContent()) ?? ''
      const menge20 = page.getByLabel('Menge, Position 20').first()
      await menge20.fill('6')
      await expect(summe(page)).not.toHaveText(vorher)
      await expect(page.locator('.tw-va-zeilen')).not.toHaveAttribute('aria-busy', 'true')
      const mitSechs = (await summe(page).textContent()) ?? ''

      const knopf = page.getByRole('button', { name: 'Verschnittplan zeigen' })
      await knopf.click()
      await expect(plantitel(page)).toBeFocused()
      await expect(page.getByLabel('Länge, Zeile 1', { exact: true })).toHaveValue('505')
      await expect(page.getByLabel('Menge, Zeile 1', { exact: true })).toHaveValue('12')
      await expect(page.locator('#vs-dicke')).toHaveValue('20')
      await expect(page.getByText('Zeile 1 = Position 10.')).toBeVisible()
      await page.getByRole('button', { name: 'PE1000 REIN gehobelt 20 mm aus 25 mm' }).click()
      await expect(page.locator('#vs-plattendicke')).toHaveValue('25')
      await expect(page.getByLabel('Menge, Zeile 1', { exact: true })).toHaveValue('6')
      await expect(page.getByRole('button', { name: 'Übernehmen' })).toHaveCount(0)
      await expect(page.locator('.tw-objpage:visible')).not.toContainText('€')

      await page.keyboard.press('F3')
      await expect(plantitel(page)).toHaveCount(0)
      await expect(knopf).toBeFocused()
      await expect(menge20).toHaveValue('6')
      await expect(summe(page)).toHaveText(mitSechs)
      // Gesichert ist nichts: Der Plan hat das Angebot nicht angefasst.
      const jetzt = (await (await request.get(`${VA}/${a.id}`)).json()) as { version: number }
      expect(jetzt.version).toBe(a.version)
      await menge20.fill('5')
      await expect(summe(page)).toHaveText(vorher)
    } finally { await request.post(`${VA}/${a.id}/verwerfen`, { data: { version: a.version, grund: 'Testende' } }) }
  })

  test('VK33 → KA31 und zurück', async ({ page }) => {
    await page.goto('/#/preisauskunft')
    await page.getByRole('button', { name: 'Zuschnitt nach Maß' }).click()
    await zuschnitt(page, 'PE1000', 'REIN', '1000', '625', '20', '3')
    await page.getByRole('button', { name: 'Verschnittplan zeigen' }).click()
    await expect(page.getByLabel('Länge, Zeile 1', { exact: true })).toHaveValue('1.000')
    await expect(page.getByLabel('Menge, Zeile 1', { exact: true })).toHaveValue('3')
    await page.getByRole('button', { name: /^Zurück zur Preisauskunft/ }).click()
    await expect(page.getByLabel('Länge')).toHaveValue(/^1\.?000$/)
  })

  test('KA31 → neues Angebot: ein Klick und der Name, Preis aus der Preisfindung', async ({ page, request }) => {
    let nummer = ''
    try {
      await page.goto('/#/verschnittplan')
      await waehle(page.locator('#vs-werkstoff'), 'PE1000')
      await waehle(page.locator('#vs-sorte'), 'REIN')
      await page.locator('#vs-dicke').fill('20')
      await zeile(page, 1, '1000', '625', '4')
      await page.getByRole('button', { name: 'Ins Angebot' }).click()
      await page.getByRole('textbox', { name: 'Kunde' }).fill('Anrufer GmbH')
      // Die Oberfläche ändert den Preis: Sie steht vor dem Anlegen da und lässt sich ändern.
      await waehle(page.getByRole('alertdialog').getByRole('combobox', { name: 'Oberfläche' }), 'Gehobelt')
      await page.getByRole('button', { name: 'Angebot anlegen' }).click()
      await page.waitForURL(/angebote\/\d{7}/)
      nummer = /angebote\/(\d{7})/.exec(page.url())?.[1] ?? ''
      // 1,0 × 0,625 × 0,02 m × 930 kg/m³ = 11,625 kg × 4 = 46,5 kg × 6,80 = 316,20; der Verschnitt steckt im Kilopreis.
      await expect(page.locator('.tw-va-zeilen')).toContainText('316,20')
      await page.getByRole('button', { name: 'Mehr Angaben, Position 10' }).click()
      await expect(page.getByRole('combobox', { name: 'Oberfläche, Position 10' })).toContainText('gehobelt')
    } finally {
      if (nummer) {
        const a = (await (await request.get(`${VA}/nummer/${nummer}`)).json()) as { id: string; version: number }
        await request.post(`${VA}/${a.id}/verwerfen`, { data: { version: a.version, grund: 'Testende' } })
      }
    }
  })
})

test('KA01 → KA31 → KA01: zwei Klicks, Rohmaß und Verschnitt mit Herkunft, nichts doppelt, zurücknehmbar', async ({ page }) => {
  const feld = (name: string) => page.getByRole('textbox', { name: `${name}, Material 1` })
  const bedarf = page.getByLabel('Bedarf, Material 1', { exact: true })
  await plattenkalkulation(page)
  // 0,505 × 0,305 × 20 × 0,93 = 2,864865 kg × 12 = 34,37838 kg, mit 10 % von Hand 37,816 kg.
  await expect(bedarf).toContainText('37,816 kg')

  await rohmassFinden(page)
  await expect(page.getByLabel('Länge, Zeile 1', { exact: true })).toHaveValue('495')
  await expect(page.getByLabel('Breite, Zeile 1', { exact: true })).toHaveValue('295')
  await expect(page.getByLabel('Menge, Zeile 1', { exact: true })).toHaveValue('12')
  await expect(page.locator('#vs-dicke')).toHaveValue('18')
  await expect(page.getByText(/^Übernommen werden Rohmaß 505 × 305 × 20 mm, Endstärke 18 mm, ein Teil je Zuschnitt und 2,65 % Verschnitt\.$/)).toBeVisible()
  // Strg+S gehört der Kalkulation darunter und tut hier nichts.
  await page.keyboard.press('Control+s')
  await page.getByRole('button', { name: 'Übernehmen' }).click()

  await expect(page.getByText('Rohmaß aus dem Verschnittplan übernommen.')).toBeVisible()
  await expect(page.getByText('Verschnitt 10 % ist durch 2,65 % ersetzt.')).toBeVisible()
  // 34,37838 × 1,0265 = 35,289 kg; mit doppeltem Zuschlag wären es 38,727 kg.
  await expect(bedarf).toContainText('35,289 kg')
  await expect(bedarf).toContainText(/Rohmaß und Verschnitt aus Verschnittplan \d\d\.\d\d\.\d{4}: 12 Zuschnitte aus einer Platte 2\.050 × 1\.020 mm/)
  await expect(feld('Preis')).toHaveValue('5,00')
  await expect(page.getByRole('textbox', { name: 'Bezeichnung', exact: true })).toHaveValue('Halteplatte 495 × 295 × 18')

  await page.getByRole('textbox', { name: 'Losgröße' }).fill('24')
  await expect(bedarf).toContainText('Der Plan galt für 12 Teile, jetzt sind es 24')
  await page.getByRole('textbox', { name: 'Losgröße' }).fill('12')
  await page.getByRole('button', { name: 'Zurücknehmen' }).click()
  await expect(feld('Verschnitt in Prozent')).toHaveValue('10')
  await expect(bedarf).toContainText('37,816 kg')
  await expect(bedarf).not.toContainText('Verschnittplan')
})

test('Pressformat und Übernahme zusammen: Format der Pressform wählen, Warnung zur Dicke, Rohmaß geht in die Kalkulation', async ({ page }) => {
  await page.route('**/api/kalkulation/verschnitt/stamm', async (r) => {
    const stamm = (await (await r.fetch()).json()) as object
    const form = (nr: string, laengeMm: number, dickeVonMm: number) => ({ form: nr, bezeichnung: nr, laengeMm, breiteMm: 2080, presse: `Presse ${nr}`, dickeVonMm, dickeBisMm: 200, besaeumrandMm: 15 })
    await r.fulfill({ json: { ...stamm, pressformate: [form('P1', 4140, 10), form('P2', 6140, 30)] } })
  })
  await plattenkalkulation(page)
  await page.getByRole('button', { name: 'Rohmaß finden für Material 1' }).click()
  await page.locator('#vs-aufmass').fill('5')
  await page.getByText('Pressplatte, eigenes Format, Säge, Fuge, Plattendicke').click()
  await waehle(page.locator('#vs-pressformat'), 'P2')
  await expect(page.getByText('Zu diesem Format passt die Dicke nicht.')).toBeVisible()
  await waehle(page.locator('#vs-pressformat'), 'P1')
  await page.getByRole('button', { name: 'Format 1 entfernen' }).click()
  await expect(page.getByText('Zu diesem Format passt die Dicke nicht.')).toBeHidden()
  await page.getByRole('button', { name: 'Plan zeigen: 4.140 × 2.080' }).click()
  await page.getByRole('button', { name: 'Übernehmen' }).click()
  await expect(page.getByText('Rohmaß aus dem Verschnittplan übernommen.')).toBeVisible()
  await expect(page.getByLabel('Bedarf, Material 1', { exact: true })).toContainText('12 Zuschnitte aus einer Platte 4.140 × 2.080 mm')
})

test('Pressformat → Zuschnitte → mit Lagerplatten auffüllen → drucken → übernehmen', async ({ page }) => {
  await plattenkalkulation(page)
  await page.getByRole('button', { name: 'Rohmaß finden für Material 1' }).click()
  await page.locator('#vs-aufmass').fill('5')
  // Aufgefüllt wird mit gehobelten 20-mm-Lagerplatten, gepresst in 22 mm.
  await page.locator('#vs-dicke').fill('20')
  await lagerplattenwahl(page)
  await eigenesFormat(page, 1, '6140', '2080')
  await page.locator('#vs-plattendicke').fill('22')
  await page.getByLabel('Pressplatte, Format 1').check()
  await expect(page.getByLabel('Mit Lagerplatten auffüllen')).toBeChecked()
  await page.getByRole('button', { name: 'Plan zeigen: 6.140 × 2.080' }).click()
  // 6.140 − 2 × 15 und 2.080 − 2 × 15.
  await expect(page.getByText('Rohmaß 6.140 × 2.080 mm, nutzbar 6.110 × 2.050 mm (Besäumrand 15 mm je Seite).')).toBeVisible()
  const lager = page.getByRole('table', { name: 'Fürs Lager mitgefertigt' })
  await expect(lager.getByRole('row').nth(1)).toContainText(/kg|\d/)
  await expect(page.getByRole('table', { name: 'Fläche, eine Pressplatte' }).getByRole('row', { name: /^Lagerplatten/ })).not.toContainText(' 0,000')

  await page.getByRole('button', { name: 'Druckansicht' }).click()
  const blatt = page.getByRole('article')
  await expect(blatt).toContainText('Säge: keine gewählt')
  await expect(blatt).toContainText('Klemmrand 150 mm (Vorgabe aus OMB2)')
  await expect(blatt.getByRole('table', { name: 'Fürs Lager mitgefertigt' })).toBeVisible()
  await expect(blatt.getByText('Auch beim Besäumen: 10 mm am Anschlag + 5 mm Fuge = 15 mm Rand.').first()).toBeVisible()
  await expect(blatt.getByRole('columnheader', { name: 'Bleibt im Spanner mm' }).first()).toBeVisible()
  await page.getByRole('button', { name: 'Zurück zur Eingabe' }).click()

  await page.getByRole('button', { name: 'Übernehmen' }).click()
  const bedarf = page.getByLabel('Bedarf, Material 1', { exact: true })
  await expect(bedarf).toContainText(/12 Zuschnitte aus einer Platte 6\.140 × 2\.080 mm, dazu \d+ Lagerplatten? fürs Lager/)
})

test('Übernommenes sichern, von Hand ändern: Die Herkunft fällt weg', async ({ page, request }) => {
  let nummer = 0
  const bedarf = page.getByLabel('Bedarf, Material 1', { exact: true })
  try {
    await plattenkalkulation(page)
    await rohmassFinden(page)
    await page.getByRole('button', { name: 'Übernehmen' }).click()
    await expect(bedarf).toContainText('35,289 kg')
    await page.keyboard.press('Control+s')
    await page.waitForURL(/kalkulation(en)?\/\d+/)
    nummer = Number(/kalkulation(?:en)?\/(\d+)/.exec(page.url())?.[1])
    await page.reload()
    await expect(bedarf).toContainText('Rohmaß und Verschnitt aus Verschnittplan')
    await page.getByRole('textbox', { name: 'Verschnitt in Prozent, Material 1' }).fill('4')
    await expect(bedarf).not.toContainText('Verschnittplan')
  } finally {
    if (nummer) {
      const { zeilen } = (await (await request.get(`/api/kalkulation?nummer=${nummer}`)).json()) as { zeilen: { id: string }[] }
      if (zeilen[0]) await request.delete(`/api/kalkulation/${zeilen[0].id}`)
    }
  }
})
