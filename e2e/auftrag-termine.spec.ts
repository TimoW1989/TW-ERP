import type { Page } from '@playwright/test'
import { authDatei, type Rollenname } from './anmeldung-zustand'
import { VO } from './auftrag-ansichten'
import { expect, mitDatenbank, OHNE_DB, tcodeFeld, test } from './fixtures'

// Versandtermine (VA06), Aufträge am Kunden und Wiederholteil mit gezählten Klicks (Konzept Auftrag, Abschnitt 11). Bestätigte Aufträge bleiben stehen.
test.use({ rolle: 'vertrieb' })
test.beforeEach(async ({ request }) => { test.skip(!(await mitDatenbank(request)), OHNE_DB) })

const kennung = () => `VT${Date.now().toString(36).toUpperCase()}${Math.floor(Math.random() * 90 + 10)}`
/** Bestätigter Auftrag über einen Zuschnitt, 4 × 75,56 = 302,24 €. */
async function bestaetigt(page: Page, bestellnummer: string): Promise<string> {
  const zuschnitt = { art: 'Zuschnitt', werkstoff: 'PE1000', sorte: 'REIN', oberflaeche: 'Gehobelt', laengeMm: 1000, breiteMm: 625, staerkeMm: 20, menge: 4, einheit: 'STK' }
  const a = (await (await page.request.post(VO, { headers: { 'X-TW-Anfrage': '1' }, data: { partner: '100001', bestellnummer, positionen: [zuschnitt] } })).json()) as { nummer: string; version: number }
  const r = await page.request.post(`${VO}/${a.nummer}/bestaetigen`, { headers: { 'X-TW-Anfrage': '1' }, data: { version: a.version, entspricht: true } })
  expect(r.ok(), await r.text()).toBe(true)
  return a.nummer
}

test('Wiederholteil: am alten Auftrag 2 Felder und 2 Klicks, ohne Bestell-PDF eine Nachfrage; der Preis ist von heute', async ({ page }) => {
  const alt = await bestaetigt(page, kennung())
  await page.goto(`/#/auftraege/${alt}`)
  await page.getByRole('link', { name: 'Noch einmal bestellen' }).click()
  await expect(page.getByText(new RegExp(`^Aus Auftrag ${alt} vom .* übernommen\\.$`))).toBeVisible()
  await expect(page.getByText('Preis, Index und Werkstoff sind wie damals.')).toBeVisible()
  await expect(page.locator('.tw-vk-preis strong')).toHaveText(/^302,24\s€$/)
  await page.getByLabel(/^Bestellnummer/).fill(kennung())
  await page.getByLabel('Menge, neue Position 1', { exact: true }).fill('6')
  await expect(page.locator('.tw-vk-preis strong')).toHaveText(/^453,36\s€$/)
  await page.getByRole('button', { name: /^Anlegen und bestätigen/ }).click()
  // Wie bei jeder schriftlichen Bestellung: Ohne abgelegte Bestellung fragt die Bestätigung nach.
  const frage = page.getByRole('alertdialog', { name: /^Auftrag 3\d{6} bestätigen\?$/ })
  await expect(frage.getByText('Die Bestellung des Kunden liegt noch nicht am Auftrag.')).toBeVisible()
  await frage.getByRole('button', { name: 'Bestätigen', exact: true }).click()
  await page.waitForURL(/auftraege\/3\d{6}$/)
  await expect(page.getByText(/^Auftrag 3\d{6} angelegt und bestätigt\.$/)).toBeVisible()
  expect(page.url()).not.toContain(alt)
  await expect(page.getByText(`Mit Positionen aus Auftrag ${alt}.`)).toBeVisible()
})

test('VA01: „Zuletzt bestellt“ füllt die leere Zeile mit einem Klick', async ({ page }) => {
  await bestaetigt(page, kennung())
  await page.goto('/#/auftrag-anlegen/100001')
  await page.getByRole('button', { name: 'PE1000 REIN 1000 × 625 × 20 mm übernehmen' }).click()
  await expect(page.getByLabel('Menge, neue Position 1', { exact: true })).toHaveValue('4')
  await expect(page.getByLabel('Menge, neue Position 2', { exact: true })).toHaveCount(0)
  await expect(page.locator('.tw-vk-preis strong')).toHaveText(/^302,24\s€$/)
})

test('VA06: Die Arbeitsvorbereitung meldet aus der Zeile die Lieferung, 1 Feld und 2 Klicks; Beträge sieht sie nicht', async ({ page, browser }) => {
  const bestellnummer = kennung()
  const nummer = await bestaetigt(page, bestellnummer)
  const als = async (rolle: Rollenname, tun: (p: Page) => Promise<void>) => {
    const ctx = await browser.newContext({ storageState: authDatei(rolle), locale: 'de-DE', timezoneId: 'Europe/Berlin', baseURL: new URL(page.url()).origin })
    try { await tun(await ctx.newPage()) } finally { await ctx.close() }
  }
  await page.goto('/')
  await als('av', async (av) => {
    await av.goto('/')
    await tcodeFeld(av).fill(`VA06 ${nummer}`)
    await av.keyboard.press('Enter')
    await expect(av.getByRole('heading', { level: 1, name: 'Versandtermine' })).toBeVisible()
    await expect(av.getByRole('cell', { name: '4 Stk' })).toBeVisible()
    await expect(av.getByText('€')).toHaveCount(0)
    await av.getByRole('link', { name: `Lieferung melden zu Auftrag ${nummer}, Position 10` }).click()
    await expect(av.getByLabel('Lieferschein')).toBeFocused()
    await av.keyboard.type(`LS-${bestellnummer}`)
    await av.getByRole('form', { name: 'Lieferung melden' }).getByRole('button', { name: 'Lieferung melden' }).click()
    await expect(av.getByText('Lieferung gemeldet.')).toBeVisible()
    await av.goto(`/#/versandtermine?suche=${nummer}&zeitraum=Alle`)
    await expect(av.getByText('Keine Lieferung passt zu Suche und Filter.')).toBeVisible()
  })
  // Am Kunden steht der Umsatz für den Vertrieb.
  await page.goto('/#/partner-anzeigen/100001')
  const karte = page.getByRole('region', { name: 'Aufträge' })
  await expect(karte.getByText(`Geliefert ${new Date().getFullYear()}`, { exact: true })).toBeVisible()
  await als('av', async (av) => {
    await av.goto('/#/partner-anzeigen/100001')
    const ohne = av.getByRole('region', { name: 'Aufträge' })
    await expect(ohne.getByRole('link', { name: 'Laufende Aufträge' })).toBeVisible()
    await expect(ohne.getByText('€')).toHaveCount(0)
  })
})
