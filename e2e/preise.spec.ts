import type { APIRequestContext, Page } from '@playwright/test'
import { authDatei } from './anmeldung-zustand'
import { BEISPIELDATEI, zuschnitt } from './preise-ansichten'
import { bestaetige, expect, mitDatenbank, OHNE_DB, tcodeFeld, test, waehle } from './fixtures'

// Verkaufspreise (VK11–VK13, VK33). Jeder Test legt einen eigenen Kunden an; so ändert kein Kundenblatt die Preise anderer Tests. Freigegebenes lässt
// sich nicht löschen und wird am Ende zurückgezogen.
const L = '/api/preise/listen'

test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

const eigen = () => Array.from({ length: 10 }, () => String.fromCharCode(97 + Math.floor(Math.random() * 26))).join('')
const inTagen = (n: number) => { const d = new Date(); d.setDate(d.getDate() + n); return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}` }
const nummerAus = (page: Page) => /preislisten\/(\d{6})/.exec(page.url())?.[1] ?? ''
async function kunde(request: APIRequestContext) {
  const res = await request.post('/api/partner', { data: { name: `Preis ${eigen()} GmbH` } })
  expect(res.status(), await res.text()).toBe(201)
  return (await res.json()) as { nummer: string; kurzname: string }
}
/** Entwürfe löschen, Freigegebenes und Vereinbartes zurückziehen. */
async function raeumeWeg(request: APIRequestContext, kundennummer: string) {
  const { zeilen } = (await (await request.get(`${L}?kunde=${kundennummer}`)).json()) as { zeilen: { id: string; stand: string }[] }
  for (const z of zeilen) {
    const { version } = (await (await request.get(`${L}/${z.id}`)).json()) as { version: number }
    if (z.stand === 'Entwurf') await request.delete(`${L}/${z.id}?version=${version}`)
    else await request.post(`${L}/${z.id}/zurueckziehen`, { data: { version, grund: 'Testende' } })
  }
  const vereinbart = (await (await request.get(`/api/preise/vereinbarungen?kunde=${kundennummer}`)).json()) as { zeilen: { id: string; version: number }[] }
  for (const v of vereinbart.zeilen) await request.post(`/api/preise/vereinbarungen/${v.id}/beenden`, { data: { version: v.version, grund: 'Testende' } })
}
async function waehleKunde(page: Page, nummer: string) {
  await page.getByLabel('Kunde').fill(nummer)
  await page.getByRole('option', { name: new RegExp(nummer) }).click()
}
async function frage(page: Page, artikel: string, menge: string, einheit = 'KG') {
  await page.getByRole('combobox', { name: /^Artikel/ }).fill(artikel)
  await page.keyboard.press('Tab')
  await waehle(page.getByLabel('Einheit'), einheit)
  await page.getByLabel('Menge').fill(menge)
}
const preis = (page: Page) => page.locator('.tw-vk-preis strong')

test('VK11 bis VK33: Kundenblatt anlegen, freigeben, neue Version nachziehen, beide Preise finden', async ({ page, request }) => {
  const k = await kunde(request)
  try {
    await page.goto('/#/')
    await tcodeFeld(page).fill('/nVK11')
    await tcodeFeld(page).press('Enter')
    await expect(page.locator('#vk-kunde')).toBeFocused()
    await waehleKunde(page, k.nummer)
    await page.getByRole('button', { name: 'Preisgruppe hinzufügen' }).click()
    // Ab hier nur Tastatur: Werkstoff, Sorte, Form, Dicke, Preis.
    await expect(page.getByLabel('Werkstoff, Zeile 1')).toBeFocused()
    await page.keyboard.type('PE1000')
    await page.keyboard.press('Tab')
    await waehle(page.getByRole('combobox', { name: 'Sorte, Zeile 1' }), 'REIN')
    await page.getByLabel('Dicke von, Zeile 1').fill('20')
    await page.getByLabel('Dicke bis, Zeile 1').fill('30')
    await page.getByLabel('Preis, Zeile 1').fill('6,50')
    // Enter in der letzten Zeile: neue Zeile, Werkstoff und Sorte übernommen, Fokus auf der Dicke.
    await page.keyboard.press('Enter')
    await expect(page.getByLabel('Dicke von, Zeile 2')).toBeFocused()
    await expect(page.getByLabel('Werkstoff, Zeile 2')).toHaveValue('PE1000')
    await page.keyboard.press('Control+s')
    await expect(page.getByText(/^Preisliste 5\d{5} angelegt\.$/)).toBeVisible()
    const nummer = nummerAus(page)
    // Die unberührte zweite Zeile zählt nicht.
    await expect(page.getByLabel('Preis, Zeile 1')).toHaveValue('6,50')
    await expect(page.getByLabel('Preis, Zeile 2')).toHaveCount(0)

    // Als PDF gibt es, was gesichert ist; hier im Demomandanten als Demobeleg.
    const pdf = await request.get((await page.getByRole('link', { name: 'PDF', exact: true }).getAttribute('href')) ?? '')
    expect([pdf.status(), pdf.headers()['content-type'], pdf.headers()['content-disposition']]).toEqual([200, 'application/pdf', expect.stringContaining('DEMOBELEG_Preisliste')])

    // Freigeben sichert offene Eingaben mit.
    await page.getByLabel('Preis, Zeile 1').fill('6,48')
    await expect(page.getByRole('link', { name: 'PDF', exact: true })).toHaveCount(0)
    await page.getByRole('button', { name: 'Freigeben' }).click()
    await bestaetige(page, `Preisliste ${nummer}/1 freigeben?`, 'Freigeben')
    await expect(page.getByText(`Preisliste ${nummer}/1 freigegeben.`)).toBeVisible()
    await expect(page.getByText(/^Preisliste 5\d{5} angelegt\.$/)).toHaveCount(0)
    await expect(page.getByLabel('Preis, Zeile 1')).toHaveCount(0)

    await page.getByRole('button', { name: 'Neue Version' }).click()
    await expect(page).toHaveURL(new RegExp(`${nummer}/2$`))
    await page.getByLabel('Gültig ab').fill(inTagen(30))
    await page.getByLabel('Preis, Zeile 1').fill('6,60')
    await page.getByRole('button', { name: 'Freigeben' }).click()
    await expect(page.getByRole('alertdialog')).toContainText('löst dann Version 1 ab')
    await bestaetige(page, `Preisliste ${nummer}/2 freigeben?`, 'Freigeben')
    await expect(page.locator('.tw-objhead-titlerow')).toContainText('gilt ab später')

    await page.goto('/#/preisauskunft')
    await waehleKunde(page, k.nummer)
    await frage(page, '30000001', '10')
    await expect(preis(page)).toHaveText(/^6,48\s€$/)
    await expect(page.getByRole('link', { name: `Kundenblatt ${nummer}/1, Zeile 1` })).toBeVisible()
    await page.getByLabel('Stichtag').fill(inTagen(30))
    await expect(preis(page)).toHaveText(/^6,60\s€$/)
    await expect(page.getByText('Kundenpreis', { exact: true })).toBeVisible()
  } finally {
    await raeumeWeg(request, k.nummer)
  }
})

test('Matrix und Regeln: Blatt mit der Tastatur füllen, einfügen, Staffel mit F2; Zuschlag des Kunden wirkt in der Auskunft', async ({ page, playwright, baseURL, request }) => {
  const k = await kunde(request)
  let regel: string | null = null
  try {
    await page.goto('/#/preisliste-anlegen')
    await waehleKunde(page, k.nummer)
    await page.getByRole('button', { name: 'Matrix' }).click()
    for (const [von, bis] of [['1', '19,9'], ['20', '30']] as const) {
      await page.getByLabel('Neue Dicke von mm').fill(von)
      await page.getByLabel('Neue Dicke bis mm').fill(bis)
      await page.getByLabel('Neue Dicke bis mm').press('Enter')
    }
    for (const sorte of ['REIN', 'Schwarz']) {
      await page.getByRole('button', { name: 'Material hinzufügen' }).click()
      await expect(page.getByLabel('Werkstoff des neuen Materials')).toBeFocused()
      await page.keyboard.type('PE1000')
      await page.keyboard.press('Tab')
      await waehle(page.getByRole('combobox', { name: 'Sorte des neuen Materials' }), sorte)
      await page.getByRole('button', { name: 'Übernehmen' }).click()
    }
    const erste = page.getByRole('textbox', { name: 'PE1000 REIN, 1–19,9 mm' })
    await erste.focus()
    await erste.evaluate((feld) => { const daten = new DataTransfer(); daten.setData('text/plain', '7,00\t6,00\r\n5,00\t4,00'); feld.dispatchEvent(new ClipboardEvent('paste', { clipboardData: daten, bubbles: true, cancelable: true })) })
    await page.keyboard.press('ArrowRight')
    const rein = page.getByRole('textbox', { name: 'PE1000 REIN, 20–30 mm', exact: true })
    await expect(rein).toBeFocused()
    await expect(rein).toHaveValue('6,00')
    await page.keyboard.press('F2')
    await page.getByRole('button', { name: 'Stufe hinzufügen' }).click()
    await page.keyboard.type('100')
    await page.getByLabel('Preis Stufe 2, PE1000 REIN').fill('5,50')
    await page.getByLabel('Mindestpreis je Position, PE1000 REIN').fill('90')
    await page.keyboard.press('Control+s')
    await expect(page.getByText(/^Preisliste 5\d{5} angelegt\.$/)).toBeVisible()
    await page.getByRole('button', { name: 'Matrix' }).click()
    await expect(page.getByText('2 Stufen, mind. 90,00')).toBeVisible()
    // 6,00 € liegt weit unter dem Standardpreis von 6,80 €: Wer das Blatt angelegt hat, gibt es nicht frei.
    await expect(page.getByRole('button', { name: 'Freigeben' })).toBeDisabled()
    await expect(page.getByText(/% unter dem Standardpreis \(und .*weitere/)).toBeVisible()
    const leitung = await playwright.request.newContext({ baseURL, storageState: authDatei('vertriebsleitung'), extraHTTPHeaders: { 'X-TW-Anfrage': '1' } })
    const blatt = (await (await leitung.get(`${L}/nummer/${nummerAus(page)}`)).json()) as { id: string; version: number }
    expect((await leitung.post(`${L}/${blatt.id}/freigeben`, { data: { version: blatt.version } })).status()).toBe(200)
    await leitung.dispose()

    // Zuschlag nur für diesen Kunden, damit andere Tests ihn nicht sehen.
    await page.goto('/#/preisregeln')
    await page.getByRole('button', { name: 'Zuschlag hinzufügen' }).click()
    const dialog = page.getByRole('dialog')
    await dialog.getByLabel('Wert').fill('0,35')
    await dialog.getByLabel('Kunde').fill(k.nummer)
    await page.getByRole('option', { name: new RegExp(k.nummer) }).click()
    await dialog.getByRole('button', { name: 'Sichern' }).click()
    await expect(page.getByText('Materialteuerungszuschlag gesichert.')).toBeVisible()
    regel = ((await (await request.get('/api/preise/regeln')).json()) as { id: string; kunde: string | null }[]).find((r) => r.kunde === k.nummer)?.id ?? null

    // 1.000 × 500 × 20: 9,3 kg × 6,00 = 55,80 € → Mindestpreis 90 €; Zuschlag 9,3 × 0,35 = 3,255 → 3,26 €; 250 − 90 = 160 €. Summe 253,26 €.
    await page.goto('/#/preisauskunft')
    await page.getByRole('button', { name: 'Zuschnitt nach Maß' }).click()
    await waehleKunde(page, k.nummer)
    await zuschnitt(page, 'PE1000', 'REIN', '1000', '500', '20', '1')
    await expect(preis(page)).toHaveText(/^55,80\s€$/)
    await expect(page.getByText('Mindestpreis je Position: 90,00 € statt 55,80 €.')).toBeVisible()
    const beleg = page.getByRole('table', { name: 'Als einzelner Auftrag' })
    await expect(beleg.getByRole('row', { name: /^Materialteuerungszuschlag/ })).toContainText('3,26')
    await expect(beleg.getByRole('row', { name: /^Mindermengenzuschlag/ })).toContainText('160,00')
    await expect(beleg.getByRole('row', { name: /^Summe netto/ })).toContainText('253,26')
  } finally {
    if (regel) await request.delete(`/api/preise/regeln/${regel}?version=1`)
    await raeumeWeg(request, k.nummer)
  }
})

test('VK12: Freigeben eines schon abgelaufenen Zeitraums weist darauf hin', async ({ page, request }) => {
  const k = await kunde(request)
  try {
    const res = await request.post(L, { data: { bezeichnung: 'E2E', kunde: k.nummer, gueltigAb: inTagen(-60), gueltigBis: inTagen(-1), zeilen: [{ artikel: '40000001', basis: 'STK', staffel: [{ abMenge: 0, preis: 15.5 }] }] } })
    const { nummer } = (await res.json()) as { nummer: string }
    await page.goto(`/#/preislisten/${nummer}`)
    await page.getByRole('button', { name: 'Freigeben' }).click()
    await expect(page.getByRole('alertdialog')).toContainText('Der Zeitraum ist schon vorbei: Heute gilt sie nicht.')
    await page.keyboard.press('Escape')
  } finally {
    await raeumeWeg(request, k.nummer)
  }
})

test('VK15: zwei Listen um 4 % anheben, Vorschau, zurücknehmen, noch einmal, freigeben', async ({ page, request }) => {
  const k = await kunde(request)
  try {
    const nummern: string[] = []
    for (const preis of [6.8, 6.5]) {
      const res = await request.post(L, { data: { bezeichnung: `Runde ${preis}`, kunde: k.nummer, gueltigAb: inTagen(-10), zeilen: [{ werkstoff: 'PE1000', sorte: 'REIN', form: 'Platte', dickeVon: 20, dickeBis: 30, basis: 'KG', staffel: [{ abMenge: 0, preis }] }] } })
      const l = (await res.json()) as { id: string; nummer: string; version: number }
      expect((await request.post(`${L}/${l.id}/freigeben`, { data: { version: l.version } })).status()).toBe(200)
      nummern.push(l.nummer)
    }
    await page.goto('/#/')
    await tcodeFeld(page).fill('VK15')
    await tcodeFeld(page).press('Enter')
    await page.getByRole('searchbox', { name: 'Suchen' }).fill(k.nummer)
    const vorschau = async () => {
      await page.getByRole('checkbox', { name: 'Alle angezeigten wählen' }).check()
      await page.getByLabel('Wert').fill('4')
      await page.getByLabel('Gültig ab').fill(inTagen(5))
      await page.getByLabel('Wert').press('Enter')
      // Beide Listen stehen gleich aufgeklappt da. 6,80 × 1,04 = 7,072 → 7,07.
      const zeile = page.getByRole('table', { name: `Preise alt und neu, ${nummern[0]}` }).getByRole('row').nth(1)
      await expect(zeile).toContainText('6,80')
      await expect(zeile).toContainText('7,07')
    }
    await vorschau()
    // Ein geänderter Wert braucht eine neue Vorschau.
    await page.getByLabel('Wert').fill('5')
    await expect(page.getByRole('button', { name: '2 Entwürfe anlegen' })).toHaveCount(0)
    await vorschau()
    await page.getByRole('button', { name: '2 Entwürfe anlegen' }).click()
    await expect(page.getByText('2 Entwürfe angelegt.')).toBeVisible()
    await expect(page.getByText('Entwurf 2 ist offen, erst freigeben oder löschen')).toHaveCount(2)
    await page.getByRole('button', { name: /^Zurücknehmen/ }).first().click()
    await bestaetige(page, '2 Entwürfe löschen?', 'Zurücknehmen')
    await expect(page.getByText('Sammeländerung zurückgenommen.')).toBeVisible()
    await vorschau()
    await page.getByRole('button', { name: '2 Entwürfe anlegen' }).click()
    await page.getByRole('button', { name: /^Freigeben/ }).first().click()
    await bestaetige(page, '2 Entwürfe freigeben?', 'Freigeben')
    await expect(page.getByText('2 Listen freigegeben.')).toBeVisible()
    const preisAm = async (tag: string) => ((await (await request.post('/api/preise/auskunft', { data: { artikel: '30000001', kunde: k.nummer, menge: 1, einheit: 'KG', stichtag: tag } })).json()) as { preis: { betrag: number } }).preis.betrag
    // Bei gleichem Beginn gewinnt die jüngere Liste: 6,50 × 1,04 = 6,76.
    expect([await preisAm(inTagen(4)), await preisAm(inTagen(5))]).toEqual([6.5, 6.76])
  } finally {
    await raeumeWeg(request, k.nummer)
  }
})

test.describe('mit abgelehnter Eingabe', () => {
  test.use({ expectedConsoleErrors: [/400|409/] })

  test('VK11: Fehler stehen an der Zeile, der Fokus auch; gleichzeitige Änderung führt zu „Neu laden“', async ({ page, request }) => {
    const k = await kunde(request)
    try {
      await page.goto('/#/preisliste-anlegen')
      await waehleKunde(page, k.nummer)
      await page.getByRole('button', { name: 'Artikel hinzufügen' }).click()
      await page.getByRole('combobox', { name: 'Artikel, Zeile 1' }).fill('99999999')
      await page.getByLabel('Preis, Zeile 1').fill('5')
      await page.keyboard.press('Control+s')
      await expect(page.getByText('Den Artikel 99999999 gibt es nicht oder er ist archiviert.', { exact: true })).toBeVisible()
      await expect(page.getByRole('combobox', { name: 'Artikel, Zeile 1' })).toBeFocused()
      await page.getByRole('combobox', { name: 'Artikel, Zeile 1' }).fill('40000001')
      await page.keyboard.press('Control+s')
      await expect(page.getByText(/^Preisliste 5\d{5} angelegt\.$/)).toBeVisible()

      const l = (await (await request.get(`${L}/nummer/${nummerAus(page)}`)).json()) as { id: string }
      expect((await request.put(`${L}/${l.id}`, { data: { ...l, bezeichnung: 'Von anderer Stelle' } })).status()).toBe(200)
      await page.getByLabel('Preis, Zeile 1').fill('6')
      await page.keyboard.press('Control+s')
      await page.getByRole('button', { name: 'Neu laden' }).click()
      await expect(page.getByLabel('Bezeichnung')).toHaveValue('Von anderer Stelle')
    } finally {
      await raeumeWeg(request, k.nummer)
    }
  })
})

test.describe('als Vertrieb', () => {
  test.use({ rolle: 'vertrieb' })

  test('VK19: Preis aus einer Bestellung vereinbaren, in der Auskunft finden, am Kunden sehen, beenden', async ({ page, request }) => {
    const k = await kunde(request)
    try {
      await page.goto('/#/')
      await tcodeFeld(page).fill('VK19')
      await tcodeFeld(page).press('Enter')
      await page.getByRole('button', { name: 'Vereinbarung anlegen' }).click()
      const d = page.getByRole('dialog')
      await d.getByLabel('Kunde').fill(k.nummer)
      await page.getByRole('option', { name: new RegExp(k.nummer) }).click()
      await d.getByLabel('Artikel').fill('30000001')
      await page.keyboard.press('Tab')
      await waehle(d.getByLabel('Einheit'), 'KG')
      await d.getByLabel('Preis Stufe 1').fill('6,50')
      await d.getByLabel('Nummer').fill('4711')
      // Beginn in der Vergangenheit wird vor dem Anlegen genannt.
      await d.getByLabel('Gültig ab').fill(inTagen(-3))
      await d.getByRole('button', { name: 'Anlegen' }).click()
      await expect(page.getByRole('alertdialog')).toContainText('auch für Bestellungen, die seitdem eingegangen sind')
      await bestaetige(page, 'Trotzdem anlegen?', 'Anlegen')
      await expect(page.getByText(/^Vereinbarung V-\d{6} angelegt\.$/)).toBeVisible()

      await page.goto('/#/preisauskunft')
      await waehleKunde(page, k.nummer)
      await frage(page, '30000001', '10')
      await expect(preis(page)).toHaveText(/^6,50\s€$/)
      await expect(page.getByText('Vereinbarter Preis', { exact: true }).first()).toBeVisible()
      await page.getByRole('link', { name: /^Vereinbarung V-\d{6} aus Bestellung 4711/ }).click()
      await expect(page.getByRole('heading', { name: /^Vereinbarter Preis V-/ })).toBeVisible()

      await page.goto(`/#/partner-anzeigen/${k.nummer}`)
      await expect(page.getByRole('region', { name: 'Preise' })).toContainText('Bestellung 4711')
      await page.goto('/#/partner-anzeigen/100003')
      await expect(page.getByRole('region', { name: 'Preise' })).not.toContainText('4711')

      await page.goto(`/#/partner-anzeigen/${k.nummer}`)
      await page.getByRole('region', { name: 'Preise' }).getByRole('link', { name: /^30000001/ }).click()
      await page.getByRole('button', { name: 'Beenden' }).click()
      await page.getByRole('dialog').getByLabel('Grund').fill('Neue Preisrunde')
      await page.getByRole('dialog').getByRole('button', { name: 'Beenden' }).click()
      await expect(page.getByText(/^V-\d{6} endet am /)).toBeVisible()
    } finally {
      await raeumeWeg(request, k.nummer)
    }
  })

  test('VK19: Weit unter dem Standardpreis wartet der Preis, die Vertriebsleitung gibt zurück und dann frei', async ({ page, browser, request, baseURL }) => {
    const k = await kunde(request)
    const kontext = await browser.newContext({ storageState: authDatei('vertriebsleitung'), locale: 'de-DE', baseURL })
    try {
      await page.goto('/#/vereinbarungen')
      await page.getByRole('button', { name: 'Vereinbarung anlegen' }).click()
      const d = page.getByRole('dialog')
      await d.getByLabel('Kunde').fill(k.nummer)
      await page.getByRole('option', { name: new RegExp(k.nummer) }).click()
      await d.getByLabel('Artikel').fill('30000001')
      await page.keyboard.press('Tab')
      await waehle(d.getByLabel('Einheit'), 'KG')
      // Standard 6,80 €/kg: 6,46 wäre frei, 6,45 nicht.
      await d.getByLabel('Preis Stufe 1').fill('6,45')
      await d.getByLabel('Nummer').fill('4712')
      await d.getByRole('button', { name: 'Anlegen' }).click()
      await expect(page.getByRole('alertdialog')).toContainText('zweite Person')
      await bestaetige(page, 'Zur Freigabe vorlegen?', 'Vorlegen')
      const nummer = /V-\d{6}/.exec((await page.getByText(/^Vereinbarung V-\d{6} angelegt\.$/).textContent()) ?? '')?.[0] ?? ''
      const auskunft = async (erwartet: RegExp) => {
        await page.goto('/#/')
        await page.goto('/#/preisauskunft')
        await waehleKunde(page, k.nummer)
        await frage(page, '30000001', '10')
        await expect(preis(page)).toHaveText(erwartet)
      }
      await auskunft(/^6,80\s€$/)
      await expect(page.getByText(new RegExp(`${nummer}.* wartet auf die Freigabe`)).first()).toBeVisible()
      await page.goto(`/#/vereinbarungen/${nummer}`)
      await expect(page.getByRole('heading', { name: 'Zur Entscheidung' })).toBeVisible()
      await expect(page.getByRole('button', { name: 'Freigeben' })).toHaveCount(0)

      const leitung = await kontext.newPage()
      await leitung.goto(`/#/vereinbarungen/${nummer}`)
      await expect(leitung.getByRole('table', { name: /^Vergleich mit dem Standardpreis/ })).toContainText(/6,80\s€.*6,45\s€.*5,2\s% darunter/)
      await leitung.getByRole('button', { name: 'Zurückgeben …' }).click()
      await leitung.getByLabel('Was muss sich ändern?').fill('Bitte 6,40 mit Jahresmenge')
      await leitung.getByRole('button', { name: 'Zurückgeben', exact: true }).click()
      await expect(leitung.getByText(`${nummer} zurückgegeben.`)).toBeVisible()

      await page.reload()
      await expect(page.getByText('Bitte 6,40 mit Jahresmenge').first()).toBeVisible()
      await page.getByRole('button', { name: 'Ändern …' }).click()
      await page.getByRole('dialog').getByLabel('Preis Stufe 1').fill('6,40')
      await page.getByRole('dialog').getByRole('button', { name: 'Sichern' }).click()
      await bestaetige(page, 'Zur Freigabe vorlegen?', 'Vorlegen')
      await expect(page.getByText(`${nummer} geändert.`)).toBeVisible()

      await leitung.reload()
      await leitung.getByRole('button', { name: 'Freigeben' }).click()
      await expect(leitung.getByText(`${nummer} freigegeben.`)).toBeVisible()
      await expect(leitung.getByRole('button', { name: 'Freigeben' })).toHaveCount(0)
      await auskunft(/^6,40\s€$/)
    } finally {
      await kontext.close()
      await raeumeWeg(request, k.nummer)
    }
  })

  test('CSV einlesen: Punkt klären, Fehlerzeile auslassen, Entwurf mit Original; Preise ändern darf der Vertrieb nicht', async ({ page, request }) => {
    const k = await kunde(request)
    try {
      await page.goto('/#/preislisten')
      await expect(page.getByRole('button', { name: 'Preise ändern' })).toHaveCount(0)
      await page.getByRole('button', { name: 'Aus CSV einlesen' }).click()
      await page.getByTestId('ve-datei').setInputFiles({ name: 'preise.csv', mimeType: 'text/csv', buffer: Buffer.from(BEISPIELDATEI) })
      const anlegen = page.getByRole('button', { name: /^Entwurf mit/ })
      await expect(anlegen).toBeDisabled()
      await page.getByRole('radio', { name: /^Tausenderpunkt/ }).check()
      await page.getByRole('checkbox', { name: 'Zeile mit Fehler auslassen' }).check()
      await waehleKunde(page, k.nummer)
      await expect(page.getByText('ab 1.250 kg')).toBeVisible()
      await anlegen.click()
      await expect(page.getByText(/^Entwurf 5\d{5}\/1 mit 2 Zeilen angelegt\.$/)).toBeVisible()
      await expect(page.getByText('preise.csv')).toBeVisible()

      await page.goto('/#/preise-aendern')
      await expect(page.getByText('preise.liste.freigeben')).toBeVisible()
    } finally {
      await raeumeWeg(request, k.nummer)
    }
  })

  test('VK33: fünf Zuschnitte nacheinander, darunter eine Zwischenstärke; Regeln nur zum Lesen', async ({ page }) => {
    await page.goto('/#/preisauskunft')
    await page.getByRole('button', { name: 'Zuschnitt nach Maß' }).click()
    await waehleKunde(page, '100001')
    await zuschnitt(page, 'PE1000', 'REIN', '1000', '500', '20', '4')
    // Kundenblatt 6,50 €/kg: 9,3 kg × 6,50 = 60,45 €; × 4 = 241,80 €, 8,20 € bis 250 €.
    await expect(preis(page)).toHaveText(/^60,45\s€$/)
    await expect(page.getByRole('row', { name: /^Mindermengenzuschlag/ })).toContainText('8,20')
    await expect(page.getByText('PE1000 REIN natur, Neuware, 1.000 × 500 (DIN ISO 2768-m) × 20 ± 0,2 mm, gehobelt')).toBeVisible()
    // 20 mm gibt es auch pressblank, ein eigener Artikel: ohne Angabe wird gefragt.
    const oberflaeche = page.getByRole('combobox', { name: 'Oberfläche' })
    await waehle(oberflaeche, '')
    await expect(page.getByText('Die Oberfläche angeben: gehobelt oder pressblank.')).toBeVisible()
    await waehle(oberflaeche, 'Pressblank')
    await expect(page.getByText('PE1000 REIN natur, Neuware, 1.000 × 500 (DIN ISO 2768-m) × 20 −0/+4 mm, pressblank')).toBeVisible()
    await waehle(oberflaeche, 'Gehobelt')
    // Zwischenstärke: gleicher Preis, der Aufwand steht daneben.
    await page.getByLabel('Stärke').fill('18')
    await expect(page.getByText(/18 mm entstehen aus 20 mm: 2 mm Abtrag, zusammen auf beiden Seiten, an 4 Zuschnitten/)).toBeVisible()
    await expect(preis(page)).toHaveText(/^60,45\s€$/)
    // 60 × 40 × 2 = 4.800 cm³ × 0,93 = 4,464 kg × 6,50 = 29,016 → 29,02 €; × 10 = 290,20 €: über dem Mindestauftragswert.
    await zuschnitt(page, 'PE1000', 'REIN', '600', '400', '20', '10')
    await expect(preis(page)).toHaveText(/^29,02\s€$/)
    await expect(page.getByRole('table', { name: 'Als einzelner Auftrag' })).toHaveCount(0)
    // 25 mm fehlen im Stamm: Dicke vorgeben, vier Teile je Zuschnitt. 3,4875 kg × 6,50 = 22,66875 → 22,67 €; 13 Zuschnitte = 294,71 €.
    await zuschnitt(page, 'PE1000', 'REIN', '500', '300', '25', '50')
    await expect(page.getByText(/Die Dicke der Platte vorgeben/)).toBeVisible()
    await page.getByText('Toleranz, Kanten, Platte vorgeben, mehrere Teile je Zuschnitt').click()
    await page.getByLabel('Dicke der Platte').fill('25')
    await page.getByLabel('Teile je Zuschnitt').fill('4')
    await expect(preis(page)).toHaveText(/^22,67\s€$/)
    await expect(page.getByText(/13 Zuschnitte für 50 Teile, 2 Plätze bleiben frei/)).toBeVisible()
    // 9,5 kg × 3,60 = 34,20 €; der Kunde ist vom Zuschlag ausgenommen: nur 250 − 68,40 = 181,60 €.
    await page.getByLabel('Dicke der Platte').fill('')
    await page.getByLabel('Teile je Zuschnitt').fill('')
    await zuschnitt(page, 'PE500', 'Schwarz-Bunt', '1000', '500', '20', '2')
    await expect(preis(page)).toHaveText(/^34,20\s€$/)
    await expect(page.getByRole('row', { name: /^Mindermengenzuschlag/ })).toContainText('181,60')
    await expect(page.getByText('Materialteuerungszuschlag')).toHaveCount(0)

    await page.goto('/#/preisregeln')
    await expect(page.getByText('kein Zuschlag')).toBeVisible()
    await expect(page.getByRole('button', { name: 'Zuschlag hinzufügen' })).toHaveCount(0)
  })

  test('VK33: Kunde ohne Regenerat sieht Warnung und passende Neuware über dem Preis, ein anderer Kunde nicht', async ({ page }) => {
    await page.goto('/#/preisauskunft')
    await waehleKunde(page, '100001')
    await frage(page, '30000002', '10')
    const warnung = page.getByText(/enthält aber Regenerat/)
    await expect(warnung).toHaveCount(1)
    await expect(preis(page)).toBeVisible()
    await frage(page, '30000001', '10')
    await expect(preis(page)).toHaveText(/^6,50\s€$/)
    await expect(warnung).toHaveCount(0)
    await frage(page, '30000003', '10')
    await expect(warnung).toContainText('Passende Neuware: 30000001')
  })

  test('VK33: 34 Stück kosten weniger als 33, ein Klick übernimmt die Menge', async ({ page }) => {
    await page.goto('/#/preisauskunft')
    await page.getByRole('button', { name: 'Zuschnitt nach Maß' }).click()
    await waehleKunde(page, '100002')
    // 2,976 kg × 6,80 = 20,24 €; × 33 = 667,92 €. Ab 100 kg 6,20: 18,45 € × 34 = 627,30 €.
    await zuschnitt(page, 'PE1000', 'REIN', '400', '400', '20', '33')
    await expect(page.getByText('Position: 667,92 €')).toBeVisible()
    await expect(page.getByText('627,30 €, also 40,62 € gespart, vor Zuschlägen. Nur intern.')).toBeVisible()
    await page.getByRole('button', { name: /^34\sStk übernehmen$/ }).click()
    await expect(page.getByText('Position: 627,30 €')).toBeVisible()
    await expect(page.getByLabel('Menge')).toHaveValue('34')
    await expect(page.getByRole('button', { name: /übernehmen$/ })).toHaveCount(0)
  })

  test('VK33: Preis ohne Klick mit Rechenweg; Vertrieb legt an, gibt aber nicht frei', async ({ page, request }) => {
    await page.goto('/#/preisauskunft')
    await expect(page.locator('#pa-kunde')).toBeFocused()
    await waehleKunde(page, '100002')
    await frage(page, '30000001', '99')
    // Demo: Kundenblatt abgelaufen, also Standard 6,80 × 99 = 673,20; ab 100 kg 6,20 = 620,00.
    await expect(preis(page)).toHaveText(/^6,80\s€$/)
    await expect(page.getByText(/abgelaufen; es gilt der Standardpreis\./)).toBeVisible()
    await expect(page.getByText('620,00 €, also 53,20 € gespart, vor Zuschlägen. Nur intern.')).toBeVisible()
    await page.getByText('Rechenweg').click()
    await expect(page.getByRole('row', { name: /^Positionswert/ })).toContainText('6,80 € × 99 kg')

    const k = await kunde(request)
    const res = await request.post(L, { data: { bezeichnung: 'E2E', kunde: k.nummer, gueltigAb: '2027-01-01', zeilen: [{ artikel: '40000001', basis: 'STK', staffel: [{ abMenge: 0, preis: 5 }] }] } })
    const l = (await res.json()) as { nummer: string }
    try {
      await page.goto(`/#/preislisten/${l.nummer}`)
      await expect(page.getByRole('button', { name: /^Sichern/ })).toBeVisible()
      await expect(page.getByRole('button', { name: 'Freigeben' })).toHaveCount(0)
      await page.getByRole('button', { name: 'Löschen' }).click()
      await bestaetige(page, `Entwurf ${l.nummer}/1 löschen?`)
      await expect(page.getByText(`Entwurf ${l.nummer}/1 gelöscht.`)).toBeVisible()
    } finally {
      await raeumeWeg(request, k.nummer)
    }
  })
})

test.describe('als Werker', () => {
  test.use({ rolle: 'werker' })

  test('Preise bleiben verborgen', async ({ page }) => {
    await page.goto('/#/')
    await expect(page.getByRole('heading', { level: 1, name: 'Startseite' })).toBeVisible()
    await expect(page.getByRole('link', { name: /Preisauskunft/ })).toHaveCount(0)
    await page.goto('/#/preisauskunft')
    await expect(page.getByText(/VK33/).first()).toBeVisible()
    await expect(page.locator('#pa-artikel')).toHaveCount(0)
  })
})

test('VK11 bei 1280 px: „1.000 Stk“ ist in der Spalte „je“ ganz zu lesen', async ({ page, request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
  await page.setViewportSize({ width: 1280, height: 800 })
  await page.goto('/#/preisliste-anlegen')
  await page.getByRole('button', { name: 'Artikel hinzufügen' }).click()
  const basis = page.getByRole('combobox', { name: 'Preis je, Zeile 1' })
  if (!(await page.getByLabel(/^Preismenge/).isVisible())) await page.getByRole('button', { name: /^Mehr/ }).click()
  await page.getByLabel(/^Preismenge/).fill('1000')
  await waehle(basis, 'STK')
  await expect(basis).toHaveText(/^1\.?000\sStk$/)
  expect(await basis.evaluate((e) => e.scrollWidth - e.clientWidth)).toBeLessThanOrEqual(0)
})
