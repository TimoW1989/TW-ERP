import type { APIRequestContext, Page } from '@playwright/test'
import { authDatei } from './anmeldung-zustand'
import { fuelleZuschnitt, VO } from './auftrag-ansichten'
import { bestaetige, expect, mitDatenbank, OHNE_DB, test } from './fixtures'

// Rahmen und Abruf als Vertrieb mit gezählten Eingaben und Klicks (Konzept Auftrag, Abschnitte 7 und 14, Beispiel 13). Bestätigte Aufträge bleiben als Nachweis stehen.
test.use({ rolle: 'vertrieb' })
test.beforeEach(async ({ request }) => { test.skip(!(await mitDatenbank(request)), OHNE_DB) })

const kennung = () => `VR${Date.now().toString(36).toUpperCase()}${Math.floor(Math.random() * 90 + 10)}`
const tag = (tage: number) => new Date(Date.now() + tage * 86_400_000).toISOString().slice(0, 10)
const deutsch = (iso: string) => iso.split('-').reverse().join('.')
const nummerAus = async (page: Page, pfad: string) => {
  await page.waitForURL(new RegExp(`${pfad}/3\\d{6}$`))
  return /(3\d{6})$/.exec(page.url())?.[1] ?? ''
}
interface Auftrag { nummer: string; version: number; netto: number; rahmen: { status: string; bis: string; verlaengern: string; positionen: { rest: number }[] } | null; positionen: { preis: number; menge: number }[]; bestaetigungen: unknown[] }
const lies = async (r: APIRequestContext, nummer: string) => (await (await r.get(`${VO}/${nummer}`)).json()) as Auftrag
/** Bestätigter Rahmen über 1.200 Zuschnitte zu 14,80 €, höchstens 850 davon schon abgerufen. */
async function bestaetigterRahmen(r: APIRequestContext, { abgerufen = 0, bis }: { abgerufen?: number; bis?: string } = {}): Promise<{ nummer: string; bestellnummer: string }> {
  const bestellnummer = kennung()
  const lege = async (daten: object) => {
    const antwort = await r.post(VO, { data: daten })
    expect(antwort.ok(), await antwort.text()).toBe(true)
    const a = (await antwort.json()) as Auftrag
    const b = await r.post(`${VO}/${a.nummer}/bestaetigen`, { data: { version: a.version, entspricht: true } })
    expect(b.ok(), await b.text()).toBe(true)
    return a.nummer
  }
  const nummer = await lege({
    art: 'Rahmen', partner: '100001', bestellnummer, laufzeitBis: bis,
    positionen: [{ art: 'Zuschnitt', werkstoff: 'PE1000', sorte: 'REIN', oberflaeche: 'Gehobelt', laengeMm: 300, breiteMm: 200, staerkeMm: 20, menge: 1200, einheit: 'STK', vonHand: true, preis: 14.8, preisgrund: 'Jahresmenge', mindestabruf: 100 }],
  })
  if (abgerufen > 0) await lege({ rahmen: nummer, rahmenposition: 10, abrufnummer: '1', positionen: [{ menge: abgerufen }] })
  return { nummer, bestellnummer }
}

test('Rahmen anlegen: Kunde, Bestellnummer, Zuschnitt und Gesamtmenge, dann ein Klick', async ({ page, request }) => {
  await page.goto('/#/rahmen-anlegen/100001')
  await expect(page.getByRole('heading', { level: 1, name: /^Neuer Rahmen · / })).toBeVisible()
  // Die Laufzeit ist mit einem Jahr vorbelegt.
  await expect(page.getByLabel(/^Laufzeit bis/)).not.toHaveValue('')
  await page.getByLabel('Bestellnummer').fill(kennung())
  await page.getByRole('button', { name: 'Zuschnitt', exact: true }).click()
  await fuelleZuschnitt(page, 'neue Position 2', '1000', '625', '1200')
  await page.getByLabel('Mindestabrufmenge, neue Position 2').fill('100')
  await page.getByRole('button', { name: /^Anlegen und bestätigen/ }).click()
  // Die Bestellung ist nicht angehängt; am Rahmen fragt das Programm wie bei jedem Auftrag danach.
  await bestaetige(page, /^Rahmen 3\d{6} bestätigen\?$/, 'Bestätigen')
  const nummer = await nummerAus(page, 'rahmen')
  await expect(page.getByText(`Rahmen ${nummer} angelegt und bestätigt.`)).toBeVisible()
  const a = await lies(request, nummer)
  expect(a.rahmen).toMatchObject({ status: 'Bestaetigt', positionen: [{ rest: 1200, mindestabruf: 100 }] })
  // Er steht in VA42 mit seinem Rest.
  await page.goto(`/#/rahmen?suche=${nummer}`)
  await expect(page.getByRole('row', { name: new RegExp(nummer) })).toContainText('noch 1.200 von 1.200')
})

test('Beispiel 13: Abruf 400 bei Rest 350 fragt nach dem Grund; vom Rahmen aus 3 Felder und 2 Klicks', async ({ page, request }) => {
  const { nummer } = await bestaetigterRahmen(request, { abgerufen: 850 })
  await page.goto(`/#/rahmen/${nummer}`)
  await expect(page.getByRole('table', { name: 'Rest je Ware' })).toContainText('350')
  const z = { felder: 0, klicks: 0 }
  await page.getByRole('link', { name: 'Abruf', exact: true }).click()
  z.klicks++
  // Die Schreibmarke steht schon in der Menge; Ware und Preis kommen aus dem Rahmen.
  await expect(page.getByLabel('Menge, Position 10')).toBeFocused()
  await page.keyboard.type('400')
  z.felder++
  await expect(page.getByLabel('Preis, Position 10')).toHaveCount(0)
  const grund = page.getByLabel(/^Grund für diesen Abruf/)
  await expect(grund).toBeVisible()
  // 1.200 − 850 = 350, 350 − 400 = −50, 400 × 14,80 = 5.920,00
  await expect(page.getByLabel('Rest im Rahmen')).toContainText('-50')
  await expect(page.locator('.tw-vk-preis strong')).toHaveText('5.920,00\u00a0€')
  await page.getByLabel('Abrufnummer').fill('2')
  z.felder++
  await grund.fill('Mit dem Einkauf besprochen')
  z.felder++
  await page.getByRole('button', { name: /^Anlegen und bestätigen/ }).click()
  z.klicks++
  const abruf = await nummerAus(page, 'auftraege')
  await expect(page.getByText(`Auftrag ${abruf} angelegt und bestätigt.`)).toBeVisible()
  expect(z).toEqual({ felder: 3, klicks: 2 })
  expect((await lies(request, abruf)).positionen).toMatchObject([{ menge: 400, preis: 14.8 }])
  await page.getByRole('link', { name: `Rahmen ${nummer}` }).first().click()
  await expect(page.getByRole('table', { name: 'Rest je Ware' })).toContainText('mehr abgerufen als vereinbart')
  await expect(page.getByRole('table', { name: 'Abrufe' })).toContainText('Grund: Mit dem Einkauf besprochen')
  expect((await lies(request, nummer)).rahmen).toMatchObject({ status: 'Ausgeschoepft', positionen: [{ rest: -50 }] })
})

test('„VA01 <Rahmennummer>“ im Kopffeld öffnet den Abruf; dieselbe Abrufnummer fällt auf, dieselbe Bestellnummer nicht', async ({ page, request }) => {
  const { nummer, bestellnummer } = await bestaetigterRahmen(request, { abgerufen: 200 })
  await page.goto('/#/')
  await page.getByRole('combobox', { name: 'Transaktionscode' }).fill(`VA01 ${nummer}`)
  await page.keyboard.press('Enter')
  await expect(page.getByLabel('Menge, Position 10')).toBeFocused()
  await expect(page.getByLabel('Bestellnummer')).toHaveValue(bestellnummer)
  await page.keyboard.type('300')
  await expect(page.getByLabel('Rest im Rahmen')).toContainText('700')
  await expect(page.getByText(/steht schon im Auftrag|ist schon der Abruf/)).toHaveCount(0)
  await page.getByLabel('Abrufnummer').fill('1')
  await expect(page.getByText(/ist schon der Abruf 1$/)).toBeVisible()
  await page.getByLabel('Abrufnummer').fill('2')
  await expect(page.getByText(/ist schon der Abruf/)).toHaveCount(0)
})

test('Rahmen läuft aus: ein Klick verlängert um ein Jahr', async ({ page, request }) => {
  const bis = tag(10)
  const { nummer } = await bestaetigterRahmen(request, { bis })
  const vorschlag = (await lies(request, nummer)).rahmen?.verlaengern ?? ''
  await page.goto(`/#/rahmen/${nummer}`)
  await expect(page.getByText(`Der Rahmen läuft am ${deutsch(bis)} aus.`)).toBeVisible()
  await expect(page.getByLabel(/^Verlängern bis/)).toHaveValue(vorschlag)
  await page.getByRole('button', { name: 'Verlängern' }).click()
  await expect(page.getByText(`Rahmen verlängert bis ${deutsch(vorschlag)}.`)).toBeVisible()
  await expect(page.getByRole('button', { name: 'Verlängern' })).toHaveCount(0)
  const a = await lies(request, nummer)
  expect(a.rahmen).toMatchObject({ bis: vorschlag, status: 'Bestaetigt' })
  expect(a.bestaetigungen).toHaveLength(2)
})

test('Vorzeitig beenden: die Menge auf das Abgerufene kürzen', async ({ page, request }) => {
  const { nummer } = await bestaetigterRahmen(request, { abgerufen: 850 })
  await page.goto(`/#/rahmen/${nummer}`)
  await page.getByRole('button', { name: 'Ändern', exact: true }).click()
  await page.getByLabel('Menge, Position 10').fill('850')
  await expect(page.getByRole('table', { name: 'Was sich ändert' })).toContainText('850')
  await page.getByRole('button', { name: 'Alten Preis behalten' }).click()
  await page.getByRole('button', { name: /^Änderung bestätigen/ }).click()
  await expect(page.getByText('Änderung bestätigt.')).toBeVisible()
  await expect(page.locator('.tw-objhead')).toContainText('ausgeschöpft')
})

test('Die Arbeitsvorbereitung sieht Rest und Abrufe, aber keine Preise und keinen Weg zum Abruf', async ({ page, browser, request }) => {
  const { nummer } = await bestaetigterRahmen(request, { abgerufen: 850 })
  await page.goto('/#/')
  const ctx = await browser.newContext({ storageState: authDatei('av'), locale: 'de-DE', timezoneId: 'Europe/Berlin', baseURL: new URL(page.url()).origin })
  try {
    const av = await ctx.newPage()
    await av.goto(`/#/rahmen/${nummer}`)
    await expect(av.getByRole('table', { name: 'Rest je Ware' })).toContainText('350')
    await expect(av.locator('main')).not.toContainText(/14,80|17\.760|€/)
    await expect(av.getByRole('link', { name: 'Abruf', exact: true })).toHaveCount(0)
    await expect(av.getByRole('button', { name: 'Verlängern' })).toHaveCount(0)
  } finally { await ctx.close() }
})

test('Vom Kunden aus: Der laufende Rahmen steht mit Rest da, ein Klick beginnt den Abruf', async ({ page, request }) => {
  const { nummer } = await bestaetigterRahmen(request)
  await page.goto('/#/auftrag-anlegen')
  await page.getByRole('searchbox').or(page.getByPlaceholder(/Rahmen, Kunde/)).first().fill(nummer)
  await page.getByRole('link', { name: `Abruf aus Rahmen ${nummer}, Position 10` }).click()
  await expect(page.getByRole('heading', { level: 1, name: new RegExp(`^Neuer Abruf aus Rahmen ${nummer}`) })).toBeVisible()
  await expect(page.getByLabel('Menge, Position 10')).toBeFocused()
})

test('Lange Bezeichnung und zwei Waren: Rest und „Abruf“ stehen bei 1280 px ohne Blättern da', async ({ page, request }) => {
  const bezeichnung = 'Führungsleiste mit besonders langer Bezeichnung für die Zuführung links, gehobelt, mit Fase an beiden Längsseiten'
  const ware = { art: 'Frei', bezeichnung, menge: 20, einheit: 'STK', vonHand: true, preis: 5, preisgrund: 'Jahresmenge' }
  const antwort = await request.post(VO, { data: { art: 'Rahmen', partner: '100001', bestellnummer: kennung(), positionen: [ware, { ...ware, menge: 30 }] } })
  expect(antwort.ok(), await antwort.text()).toBe(true)
  const a = (await antwort.json()) as Auftrag
  const fest = await request.post(`${VO}/${a.nummer}/bestaetigen`, { data: { version: a.version, entspricht: true } })
  expect(fest.ok(), await fest.text()).toBe(true)
  await page.setViewportSize({ width: 1280, height: 900 })
  await page.goto(`/#/rahmen/${a.nummer}`)
  const verdeckt = (name: string) => page.getByRole('link', { name }).evaluate((el) => { const t = el.closest('.tw-tabelle-region'); return t ? t.scrollWidth - t.clientWidth : -1 })
  expect(await verdeckt('Abruf aus Position 20')).toBe(0)
  await page.goto('/#/auftrag-anlegen')
  expect(await verdeckt(`Abruf aus Rahmen ${a.nummer}, Position 20`)).toBe(0)
})

test('Enter in der Menge sichert nichts, ein Doppelklick legt nur einen Abruf an und verlängert nur einmal', async ({ page, request }) => {
  const { nummer } = await bestaetigterRahmen(request, { bis: tag(10) })
  const abrufe = async () => ((await (await request.get(`${VO}/${nummer}`)).json()) as { rahmen: { abrufe: unknown[] } }).rahmen.abrufe.length
  await page.goto(`/#/abruf-anlegen/${nummer}`)
  await expect(page.getByLabel('Menge, Position 10')).toBeFocused()
  await page.keyboard.type('100')
  await page.keyboard.press('Enter')
  await expect(page.getByLabel('Rest im Rahmen')).toContainText('1.100')
  await page.waitForLoadState('networkidle')
  expect(await abrufe()).toBe(0)
  await page.getByRole('button', { name: /^Anlegen und bestätigen/ }).dblclick()
  await nummerAus(page, 'auftraege')
  await page.waitForLoadState('networkidle')
  expect(await abrufe()).toBe(1)
  await page.goto(`/#/rahmen/${nummer}`)
  await page.getByRole('button', { name: 'Verlängern' }).dblclick()
  await expect(page.getByText(/^Rahmen verlängert bis /)).toBeVisible()
  await page.waitForLoadState('networkidle')
  expect((await lies(request, nummer)).bestaetigungen).toHaveLength(2)
})
