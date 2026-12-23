import type { APIRequestContext, Page } from '@playwright/test'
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
/** Entwürfe löschen, Freigegebenes zurückziehen. */
async function raeumeWeg(request: APIRequestContext, kundennummer: string) {
  const { zeilen } = (await (await request.get(`${L}?kunde=${kundennummer}`)).json()) as { zeilen: { id: string; stand: string }[] }
  for (const z of zeilen) {
    const { version } = (await (await request.get(`${L}/${z.id}`)).json()) as { version: number }
    if (z.stand === 'Entwurf') await request.delete(`${L}/${z.id}?version=${version}`)
    else await request.post(`${L}/${z.id}/zurueckziehen`, { data: { version, grund: 'Testende' } })
  }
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

    // Freigeben sichert offene Eingaben mit.
    await page.getByLabel('Preis, Zeile 1').fill('6,40')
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
    await expect(preis(page)).toHaveText(/^6,40\s€$/)
    await expect(page.getByRole('link', { name: `Kundenblatt ${nummer}/1, Zeile 1` })).toBeVisible()
    await page.getByLabel('Stichtag').fill(inTagen(30))
    await expect(preis(page)).toHaveText(/^6,60\s€$/)
    await expect(page.getByText('Kundenpreis', { exact: true })).toBeVisible()
  } finally {
    await raeumeWeg(request, k.nummer)
  }
})

test('VK12: Freigeben eines schon abgelaufenen Zeitraums weist darauf hin', async ({ page, request }) => {
  const k = await kunde(request)
  try {
    const res = await request.post(L, { data: { bezeichnung: 'E2E', kunde: k.nummer, gueltigAb: inTagen(-60), gueltigBis: inTagen(-1), zeilen: [{ artikel: '40000001', basis: 'STK', staffel: [{ abMenge: 0, preis: 5 }] }] } })
    const { nummer } = (await res.json()) as { nummer: string }
    await page.goto(`/#/preislisten/${nummer}`)
    await page.getByRole('button', { name: 'Freigeben' }).click()
    await expect(page.getByRole('alertdialog')).toContainText('Der Zeitraum ist schon vorbei: Heute gilt sie nicht.')
    await page.keyboard.press('Escape')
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

  test('VK33: Preis ohne Klick mit Rechenweg; Vertrieb legt an, gibt aber nicht frei', async ({ page, request }) => {
    await page.goto('/#/preisauskunft')
    await expect(page.locator('#pa-kunde')).toBeFocused()
    await waehleKunde(page, '100002')
    await frage(page, '30000001', '99')
    // Demo: Kundenblatt abgelaufen, also Standard 6,80 × 99 = 673,20; ab 100 kg 6,20 = 620,00.
    await expect(preis(page)).toHaveText(/^6,80\s€$/)
    await expect(page.getByText(/abgelaufen; es gilt der Standardpreis\./)).toBeVisible()
    await expect(page.getByText('Ab 100 kg günstiger: 620,00 € statt 673,20 €.')).toBeVisible()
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
