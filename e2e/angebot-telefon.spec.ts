import type { APIRequestContext, Locator, Page } from '@playwright/test'
import { anfrageLoeschen } from './anfrage-ansichten'
import { anfrageZumAnbieten, raeumeAngeboteWeg, VA } from './angebot-ansichten'
import { zuschnitt } from './preise-ansichten'
import { alsAdmin, bestaetige, euro, expect, mitDatenbank, OHNE_DB, test, waehle } from './fixtures'

// Angebot am Telefon und mit gemischten Positionen, als Vertrieb. Beträge von Hand aus den Demopreisen: PE 1000 REIN 20 mm 6,80 €/kg, 0,93 g/cm³.
test.use({ rolle: 'vertrieb' })
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

const summe = (page: Page) => page.locator('.tw-vk-preis strong')
/** Die Meldung kann vor dem Wechsel der Adresse stehen; deshalb erst auf die Adresse warten. */
const nummerAus = async (page: Page) => {
  await page.waitForURL(/angebote\/\d{7}/)
  return /angebote\/(\d{7})/.exec(page.url())?.[1] ?? ''
}
const zuschlag = (page: Page, text: string) => page.locator('.tw-va-zuschlaege > div').filter({ hasText: text }).locator('dd')

/** Erst die Seite verlassen: Sie rechnet kurz nach jeder Eingabe nach, und auf ein schon verworfenes Angebot käme 409. */
async function verwirf(page: Page, request: APIRequestContext, nummer: string) {
  if (!nummer) return
  await page.goto('about:blank')
  const a = (await (await request.get(`${VA}/nummer/${nummer}`)).json()) as { id: string; version: number; status: string }
  if (a.status === 'Entwurf') await request.post(`${VA}/${a.id}/verwerfen`, { data: { version: a.version, grund: 'Testende' } })
}

/** Zählt Eingaben und Klicks, wie sie jemand am Telefon macht; eine Auswahl aus einer Liste ist eine Eingabe. */
function zaehler(page: Page) {
  const z = { felder: 0, klicks: 0 }
  return {
    z,
    fuelle: async (feld: string | RegExp, wert: string) => { z.felder++; await page.getByLabel(feld).fill(wert) },
    nimm: async (feld: string | RegExp, wert: string) => { z.felder++; await waehle(page.getByRole('combobox', { name: feld }), wert) },
    klick: async (knopf: string | RegExp) => { z.klicks++; await page.getByRole('button', { name: knopf }).first().click() },
  }
}

test('VK33 → VA22: Zuschnitt am Telefon in acht Eingaben und vier Klicks bis zum PDF', async ({ page, request }) => {
  let nummer = ''
  try {
    await page.goto('/#/preisauskunft')
    const { z, fuelle, nimm, klick } = zaehler(page)
    await fuelle('Kunde', '100002')
    await page.getByRole('option', { name: /100002/ }).click()
    await klick('Zuschnitt nach Maß')
    await nimm(/^Werkstoff/, 'PE1000')
    await nimm('Sorte', 'REIN')
    await fuelle('Länge', '1000')
    await fuelle('Breite', '625')
    await fuelle('Stärke', '20')
    await nimm('Oberfläche', 'Gehobelt')
    await fuelle('Menge', '1')
    await klick('Ins Angebot')
    await expect(page.getByText(/^Angebot 2\d{6} angelegt\.$/)).toBeVisible()
    nummer = await nummerAus(page)
    // 1,0 × 0,625 × 0,02 m × 930 kg/m³ = 11,625 kg × 6,80 = 79,05; auf 150,00 fehlen 70,95.
    await expect(summe(page)).toHaveText(/^150,00\s€$/)
    await expect(zuschlag(page, 'Summe der Positionen')).toHaveText('79,05')
    await expect(zuschlag(page, 'Mindermengenzuschlag')).toHaveText('70,95')
    await expect(page.getByText(/^Preis: Preisliste 500000\/1/)).toBeVisible()
    await klick(/^Ausgeben/)
    z.klicks++
    await bestaetige(page, `Angebot ${nummer}/1 ausgeben?`, 'Ausgeben')
    await expect(page.getByText(`Angebot ${nummer}/1 ausgegeben.`)).toBeVisible()
    await expect(summe(page)).toHaveText(/^150,00\s€$/)
    expect(z).toEqual({ felder: 8, klicks: 4 })
  } finally { await verwirf(page, request, nummer) }
})

test('VK33 → VA22: andere Dickentoleranz verlangt die Wahl der Platte, beide Preise stehen da', async ({ page, request }) => {
  let nummer = ''
  try {
    await page.goto('/#/preisauskunft')
    await page.getByRole('button', { name: 'Zuschnitt nach Maß' }).click()
    await page.getByLabel('Kunde').fill('100002')
    await page.getByRole('option', { name: /100002/ }).click()
    await zuschnitt(page, 'PE1000', 'REIN', '1000', '625', '20', '1')
    await expect(page.getByText('1.000 × 625 (DIN ISO 2768-m) × 20 ± 0,2 mm')).toBeVisible()
    await page.getByText('Toleranz, Kanten, Platte vorgeben, mehrere Teile je Zuschnitt').click()
    await page.getByLabel('Dickentoleranz').fill('-0/+0,5')
    // 11,625 kg × 6,80 = 79,05 € aus der üblichen Platte; das Programm rät nicht, ob sie reicht.
    await expect(page.getByText('Andere Toleranz: Ausgangsdicke prüfen.')).toBeVisible()
    await expect(page.getByRole('button', { name: /^Platte 20 mm: 79,05\s€/ })).toHaveAttribute('aria-pressed', 'false')
    await page.getByRole('button', { name: 'Ins Angebot' }).click()
    nummer = await nummerAus(page)

    await page.getByRole('button', { name: /^Ausgeben/ }).first().click()
    await expect(page.getByText('Angebot noch nicht vollständig.')).toBeVisible()
    await expect(page.getByText(/Dicke der Platte \(andere Toleranz/).first()).toBeVisible()
    await page.getByRole('button', { name: 'Mehr Angaben, Position 10' }).click()
    await expect(page.getByLabel('Dickentoleranz (mm), Position 10')).toHaveValue('−0/+0,5')
    // 25 mm: 14,53125 kg × 6,80 = 98,8125 → 98,81 €. Das Endmaß bleibt 20 mm.
    await page.getByLabel('Dicke der Platte (mm), Position 10').fill('25')
    await expect(page.getByRole('button', { name: /^Platte 25 mm: 98,81\s€/ })).toHaveAttribute('aria-pressed', 'true')
    await expect(page.locator('.tw-va-zeilen')).toContainText('1000 × 625 (DIN ISO 2768-m) × 20 mm −0/+0,5')
    await page.getByRole('button', { name: /^Platte 20 mm: 79,05\s€/ }).click()
    await expect(page.getByRole('button', { name: /^Platte 20 mm/ })).toHaveAttribute('aria-pressed', 'true')
    await page.keyboard.press('Control+s')
    await expect(page.getByText(`Entwurf ${nummer}/1 gesichert.`)).toBeVisible()
    await expect(page.getByText(/Dicke der Platte \(andere Toleranz/)).toHaveCount(0)
  } finally { await verwirf(page, request, nummer) }
})

test('VA22: Dickentoleranz einer ganzen Platte ändern, der Beleg nennt sie', async ({ page, request }) => {
  const res = await request.post('/api/angebot/angebote', { data: { partner: '100002', positionen: [{ art: 'Artikel', artikel: '30000001', mengen: [{ menge: 1 }] }] } })
  expect(res.status(), await res.text()).toBe(201)
  const { nummer } = (await res.json()) as { nummer: string }
  try {
    await page.goto(`/#/angebote/${nummer}`)
    await page.getByRole('button', { name: 'Mehr Angaben, Position 10' }).click()
    const feld = page.getByLabel('Dickentoleranz (mm), Position 10')
    await expect(feld).toHaveAttribute('placeholder', /^(± 0,2|−0\/\+4)$/)
    await feld.fill('-0/+1')
    await expect(page.locator('.tw-va-zeilen')).toContainText('mm −0/+1')
    await page.keyboard.press('Control+s')
    await expect(page.getByText(`Entwurf ${nummer}/1 gesichert.`)).toBeVisible()
    await page.reload()
    await page.getByRole('button', { name: 'Mehr Angaben, Position 10' }).click()
    await expect(feld).toHaveValue('−0/+1')
  } finally { await verwirf(page, request, nummer) }
})

test('VA22: Lagerplatte bleibt in Stück; m² und zurück rechnet die Menge sichtbar um', async ({ page, request }) => {
  const res = await request.post('/api/angebot/angebote', { data: { partner: '100002', positionen: [{ art: 'Artikel', artikel: '30000002', mengen: [{ menge: 1 }] }] } })
  expect(res.status(), await res.text()).toBe(201)
  const { nummer } = (await res.json()) as { nummer: string }
  try {
    await page.goto(`/#/angebote/${nummer}`)
    await page.getByRole('button', { name: 'Lagerartikel' }).click()
    const neu = 'neue Position 2'
    const [menge, einheit] = [page.getByLabel(`Menge, ${neu}`), page.getByRole('combobox', { name: `Einheit, ${neu}` })]
    await page.getByRole('combobox', { name: `Artikel, ${neu}` }).fill('30000001')
    await page.getByRole('option', { name: /30000001/ }).click()
    await einheit.click()
    await expect(page.getByRole('option', { name: 'Platte', exact: true })).toHaveCount(0)
    await page.keyboard.press('Escape')
    await expect(einheit).toContainText('Stk')
    await expect(menge).toHaveValue('1')
    // 3,05 m × 1,25 m = 3,8125 m² je Platte.
    await waehle(einheit, 'M2')
    await expect(menge).toHaveValue('3,8125')
    await expect(page.getByText('1 Stk = 3,8125 m²')).toBeVisible()
    await waehle(einheit, 'STK')
    await expect(menge).toHaveValue('1')
  } finally { await verwirf(page, request, nummer) }
})

test('VA23 bei 1280 px: Eine lange Bezeichnung bricht um und läuft nicht in die Menge', async ({ page, request }) => {
  const bezeichnung = 'Führungsleiste mit Nut und Bohrungen für die Zuführung der Verpackungsanlage, Ausführung links'
  const res = await request.post('/api/angebot/angebote', { data: { partner: '100002', positionen: [{ art: 'Frei', bezeichnung, preisgrund: 'Schätzung', mengen: [{ menge: 1, einheit: 'STK', preis: 10 }] }] } })
  expect(res.status(), await res.text()).toBe(201)
  const { nummer } = (await res.json()) as { nummer: string }
  try {
    await page.setViewportSize({ width: 1280, height: 800 })
    await page.goto(`/#/angebote-anzeigen/${nummer}`)
    const zelle = page.getByRole('cell', { name: bezeichnung })
    await expect(zelle).toBeVisible()
    expect(await zelle.evaluate((e) => e.scrollWidth - e.clientWidth)).toBeLessThanOrEqual(0)
  } finally { await verwirf(page, request, nummer) }
})

test('Preis je 1.000 ist bei 1280 px ganz zu lesen (VA22), die Abweichung verschwindet nicht hinter dem Nachbarfeld', async ({ page, request }) => {
  const res = await request.post('/api/angebot/angebote', { data: { partner: '100001', positionen: [{ art: 'Artikel', artikel: '30000002', preisgrund: 'Schätzung', mengen: [{ menge: 1000, einheit: 'STK', preiseinheit: 1000, preis: 200000 }] }] } })
  expect(res.status(), await res.text()).toBe(201)
  const { nummer } = (await res.json()) as { nummer: string }
  const ueberstand = (l: Locator) => l.evaluate((e) => e.scrollWidth - e.clientWidth)
  try {
    await page.setViewportSize({ width: 1280, height: 800 })
    await page.goto(`/#/angebote/${nummer}`)
    const je = page.getByRole('combobox', { name: /^Preis je, Position 10/ })
    await expect(je).toHaveText('1.000')
    expect(await ueberstand(je)).toBeLessThanOrEqual(0)
    const abweichung = page.getByRole('cell').filter({ hasText: /% Aufschlag/ })
    await expect(abweichung).toBeVisible()
    expect(await ueberstand(abweichung)).toBeLessThanOrEqual(0)
  } finally { await verwirf(page, request, nummer) }
})

test('VA22: Preise bis 999.999,99 € sind bei 1280 px im Feld ganz zu lesen', async ({ page, request }) => {
  const res = await request.post('/api/angebot/angebote', { data: { partner: '100001', positionen: [{ art: 'Artikel', artikel: '30000002', preisgrund: 'Schätzung', mengen: [{ menge: 1, einheit: 'STK', preiseinheit: 1, preis: 987654.32 }] }] } })
  expect(res.status(), await res.text()).toBe(201)
  const { nummer } = (await res.json()) as { nummer: string }
  try {
    await page.setViewportSize({ width: 1280, height: 800 })
    await page.goto(`/#/angebote/${nummer}`)
    const preis = page.getByLabel('Preis, Position 10')
    await expect(preis).toHaveValue('987.654,32')
    expect(await preis.evaluate((e) => e.scrollWidth - e.clientWidth)).toBeLessThanOrEqual(0)
    const wert = page.getByRole('cell').filter({ hasText: /^987\.654,32$/ })
    expect(await wert.evaluate((e) => e.scrollWidth - e.clientWidth)).toBeLessThanOrEqual(0)
  } finally { await verwirf(page, request, nummer) }
})

test('VK33: ohne Kunden fragt der Knopf nur nach dem Namen; VA22 ordnet den Stammsatz zu und holt dessen Preise', async ({ page, request }) => {
  let nummer = ''
  try {
    await page.goto('/#/preisauskunft')
    await page.getByRole('combobox', { name: /^Artikel/ }).fill('40000001')
    await page.keyboard.press('Tab')
    await page.getByLabel('Menge').fill('10')
    await page.getByRole('button', { name: 'Ins Angebot' }).click()
    await page.getByRole('alertdialog').getByLabel('Kunde').fill('Anrufer GmbH')
    await page.keyboard.press('Enter')
    await expect(page.getByRole('heading', { name: /Anrufer GmbH$/ })).toBeVisible()
    nummer = await nummerAus(page)
    await expect(summe(page)).toHaveText(/^145,00\s€$/)
    await page.getByLabel('Kunde zuordnen').fill('100002')
    await page.getByRole('option', { name: /100002/ }).click()
    await expect(page.getByText(/^Kunde .* zugeordnet/)).toBeVisible()
    // 10 × 14,50 = 145,00, auf 150,00 aufgefüllt.
    await expect(summe(page)).toHaveText(/^150,00\s€$/)
    await expect(page.getByLabel('Kunde zuordnen')).toHaveCount(0)
  } finally { await verwirf(page, request, nummer) }
})

test('VA21 → VA22: ohne Anfrage, Mengenhinweis mit einem Klick, ein Nachlass für alle Mengen', async ({ page, request }) => {
  let nummer = ''
  try {
    await page.goto('/#/angebot-anlegen')
    await page.getByLabel('Kunde', { exact: true }).fill('100002')
    await page.getByRole('option', { name: /100002/ }).click()
    await page.getByRole('button', { name: 'Ohne Anfrage anlegen' }).click()
    await expect(page.getByText(/^Angebot 2\d{6} angelegt\.$/)).toBeVisible()
    nummer = await nummerAus(page)
    await page.getByRole('button', { name: 'Zuschnitt', exact: true }).click()
    const neu = 'neue Position 1'
    await expect(page.getByLabel(`Menge, ${neu}`)).toBeFocused()
    await page.keyboard.type('35')
    await waehle(page.getByRole('combobox', { name: `Werkstoff, ${neu}` }), 'PE1000')
    await waehle(page.getByRole('combobox', { name: `Sorte, ${neu}` }), 'REIN')
    await page.getByLabel(`Länge (mm), ${neu}`).fill('500')
    // Unfertig: noch keine Rechnung, aber auch keine Schelte.
    await expect(page.getByText(/^Noch nicht gerechnet/)).toHaveCount(0)
    await page.getByLabel(`Breite (mm), ${neu}`).fill('300')
    await page.getByLabel(`Dicke (mm), ${neu}`).fill('20')
    await waehle(page.getByRole('combobox', { name: `Oberfläche, ${neu}` }), 'Gehobelt')
    // 2,79 kg: 35 × 18,97 = 663,95; ab 100 kg 36 × 17,30 = 622,80.
    await expect(summe(page)).toHaveText(/^663,95\s€$/)
    await expect(page.getByText('36 statt 35 Stk kosten insgesamt 41,15 EUR weniger.')).toBeVisible()
    await page.getByRole('button', { name: `36 Stk übernehmen, ${neu}` }).click()
    await expect(summe(page)).toHaveText(/^622,80\s€$/)
    await expect(page.getByText(/kosten insgesamt/)).toHaveCount(0)

    await page.getByRole('button', { name: 'Menge hinzufügen' }).click()
    await page.keyboard.type('72')
    // 72 × 17,30 = 1.245,60; mit 5 % sind es 16,44 (16,435) je Stück: 591,84 und 1.183,68. Eine Zeile bleibt für sich änderbar.
    await expect(page.locator('.tw-va-zeilen')).toContainText('1.245,60')
    await page.getByLabel(`Nachlass in Prozent für alle Mengen, ${neu}`).fill('5')
    await expect(page.locator('.tw-va-zeilen')).toContainText('591,84')
    await expect(page.locator('.tw-va-zeilen')).toContainText('1.183,68')
    await page.getByLabel(`Nachlass in Prozent, ${neu}, Menge 2`).fill('10')
    await expect(page.getByLabel(`Nachlass in Prozent für alle Mengen, ${neu}`)).toHaveValue('')
    // Sofort sichern, die Antwort kommt spät: Währenddessen darf nichts mit der alten Version gerechnet werden (sonst 409 in der Konsole).
    await page.route(`**${VA}/*`, async (route) => {
      if (route.request().method() !== 'PUT') return route.fallback()
      const antwort = await route.fetch()
      await new Promise((r) => setTimeout(r, 1500))
      await route.fulfill({ response: antwort })
    })
    await page.keyboard.press('Control+s')
    await expect(page.getByText(`Entwurf ${nummer}/1 gesichert.`)).toBeVisible()
    await expect(page.getByLabel('Nachlass in Prozent, Position 10, Menge 2')).toHaveValue('10')
  } finally { await verwirf(page, request, nummer) }
})

test('VA22: Zeichnungsteil, Zuschnitt und Alternative; Bildschirm, Server und PDF nennen dieselbe Summe', async ({ page, request }) => {
  const m = await alsAdmin((admin) => anfrageZumAnbieten(admin, `VT${Date.now().toString(36).toUpperCase()}`, 1))
  try {
    await page.goto(`/#/anfragen/${m.nummer}`)
    await page.getByRole('button', { name: 'Angebot anlegen' }).click()
    await expect(page.getByText(/^Angebot 2\d{6} angelegt\.$/)).toBeVisible()
    const nummer = await nummerAus(page)
    await expect(page.getByLabel(/^Bezeichnung, Position/)).toHaveCount(2)
    const teil = (await page.locator('.tw-va-zeilen td:nth-child(9) strong').allTextContents()).reduce((s, x) => s + euro(x), 0)

    await page.getByRole('button', { name: 'Zuschnitt', exact: true }).click()
    const neu = 'neue Position 3'
    await page.keyboard.type('4')
    await waehle(page.getByRole('combobox', { name: `Werkstoff, ${neu}` }), 'PE1000')
    await waehle(page.getByRole('combobox', { name: `Sorte, ${neu}` }), 'REIN')
    for (const [feld, wert] of [['Länge (mm)', '1000'], ['Breite (mm)', '625'], ['Dicke (mm)', '20'], ['Länge, Breite ± (mm)', '2']] as const) await page.getByLabel(`${feld}, ${neu}`).fill(wert)
    await waehle(page.getByRole('combobox', { name: `Oberfläche, ${neu}` }), 'Gehobelt')
    await page.getByRole('button', { name: `Alternative anlegen zu ${neu}` }).click()
    await waehle(page.getByRole('combobox', { name: 'Oberfläche, neue Position 4' }), 'Pressblank')
    // Kundenpreis 6,50 €/kg: 11,625 × 6,50 = 75,56; 4 Stück 302,24. Die Alternative zählt nicht.
    await expect(page.locator('.tw-va-zeilen')).toContainText('(302,24)')
    const soll = Math.round((teil + 302.24) * 100) / 100
    await expect.poll(async () => euro(await summe(page).textContent() ?? '')).toBe(soll)
    await page.keyboard.press('Control+s')
    await expect(page.getByText(`Entwurf ${nummer}/1 gesichert.`)).toBeVisible()
    await expect(page.getByText(/^Alternative zu Position 30/)).toBeVisible()
    expect(euro(await summe(page).textContent() ?? '')).toBe(soll)
    const a = (await (await request.get(`${VA}/nummer/${nummer}`)).json()) as { id: string; summe: { netto: number } }
    expect(a.summe.netto).toBe(soll)
    expect((await (await request.get(`${VA}/${a.id}/vorschau`)).body()).subarray(0, 5).toString()).toBe('%PDF-')
  } finally {
    await alsAdmin(async (admin) => { await raeumeAngeboteWeg(admin, m.nummer); await anfrageLoeschen(admin, m.nummer) })
  }
})
