import type { Browser, Page } from '@playwright/test'
import { authDatei, type Rollenname } from './anmeldung-zustand'
import { VO } from './auftrag-ansichten'
import { bestaetige, expect, mitDatenbank, OHNE_DB, test, waehleMenue } from './fixtures'

// Änderung, Storno und Teillieferung nach der Bestätigung mit gezählten Eingaben und Klicks (Konzept Auftrag, Abschnitt 11). Bestätigte Aufträge bleiben stehen.
test.use({ rolle: 'vertrieb' })
test.beforeEach(async ({ request }) => { test.skip(!(await mitDatenbank(request)), OHNE_DB) })

const kennung = () => `VA${Date.now().toString(36).toUpperCase()}${Math.floor(Math.random() * 90 + 10)}`
const zuschnitt = (menge: number, laengeMm = 1000) => ({ art: 'Zuschnitt', werkstoff: 'PE1000', sorte: 'REIN', oberflaeche: 'Gehobelt', laengeMm, breiteMm: 625, staerkeMm: 20, menge, einheit: 'STK' })
/** Bestätigter Auftrag des Vertriebs über Zuschnitte; die sagt er selbst zu. */
async function bestaetigt(page: Page, ...positionen: object[]): Promise<string> {
  const a = (await (await page.request.post(VO, { headers: { 'X-TW-Anfrage': '1' }, data: { partner: '100001', bestellnummer: kennung(), positionen } })).json()) as { nummer: string; version: number }
  const r = await page.request.post(`${VO}/${a.nummer}/bestaetigen`, { headers: { 'X-TW-Anfrage': '1' }, data: { version: a.version, entspricht: true } })
  expect(r.ok(), await r.text()).toBe(true)
  await page.goto(`/#/auftraege/${a.nummer}`)
  await expect(page.getByRole('button', { name: 'Ändern' })).toBeVisible()
  return a.nummer
}
async function als<T>(rolle: Rollenname, browser: Browser, page: Page, tun: (p: Page) => Promise<T>): Promise<T> {
  const ctx = await browser.newContext({ storageState: authDatei(rolle), locale: 'de-DE', timezoneId: 'Europe/Berlin', baseURL: new URL(page.url()).origin })
  try { return await tun(await ctx.newPage()) } finally { await ctx.close() }
}
const knopf = (page: Page, name: string | RegExp) => page.getByRole('button', { name }).first()

test('Kunde ruft an: andere Menge, der Vertrieb bestätigt allein (1 Feld, 3 Klicks)', async ({ page }) => {
  const nummer = await bestaetigt(page, zuschnitt(4))
  await knopf(page, 'Ändern').click()
  await page.getByLabel('Menge, Position 10').fill('6')
  // 6 × 75,56 = 453,36 statt 4 × 75,56 = 302,24
  const vergleich = page.getByRole('table', { name: 'Was sich ändert' })
  await expect(vergleich).toContainText('302,24')
  await expect(vergleich).toContainText('453,36')
  await knopf(page, /^Änderung bestätigen/).click()
  await expect(page.getByText('Änderung bestätigt.')).toBeVisible()
  await expect(page.getByText(/^Version 1 vom/)).toBeVisible()
  await expect(page.getByText(/^Version 2 vom/)).toBeVisible()
  await knopf(page, /^Versendet$/).click()
  await expect(page.getByText(`Auftragsbestätigung ${nummer} als versendet gemeldet.`)).toBeVisible()
  const a = (await (await page.request.get(`${VO}/${nummer}`)).json()) as { netto: number; bestaetigungen: { beleg: { dokument: string; version: number } }[] }
  expect(a.netto).toBe(453.36)
  for (const b of a.bestaetigungen) expect((await page.request.get(`/api/dms/dokumente/${b.beleg.dokument}/versionen/${b.beleg.version}/inhalt`)).headers()['content-type']).toContain('pdf')
})

test('Kunde storniert eine Position: Vertrieb 4 Klicks, Arbeitsvorbereitung 1, Verwaltung 2', async ({ page, browser }) => {
  const nummer = await bestaetigt(page, zuschnitt(4), zuschnitt(8, 500))
  await knopf(page, 'Ändern').click()
  await waehleMenue(page, 'Stornieren, Position 20', 'BedarfEntfallen')
  await expect(page.getByText('Wird storniert: Bedarf entfallen')).toBeVisible()
  await expect(page.getByRole('table', { name: 'Was sich ändert' })).toBeVisible()
  await knopf(page, /^Änderung vorlegen/).click()
  await expect(page.getByText('Änderung gesichert.')).toBeVisible()
  await als('av', browser, page, async (av) => {
    await av.goto(`/#/auftraege/${nummer}`)
    await expect(av.locator('main')).not.toContainText(/75,56|302,24|604,48|EUR/)
    await knopf(av, 'Stand melden').click()
    await expect(av.getByText('Stand und Termine gemeldet.')).toBeVisible()
  })
  await page.reload()
  await expect(page.getByText(/Stand der Fertigung: Noch nicht begonnen/)).toBeVisible()
  await expect(page.getByRole('button', { name: 'Änderung bestätigen' })).toHaveCount(0)
  await als('admin', browser, page, async (chef) => {
    await chef.goto(`/#/auftraege/${nummer}`)
    await knopf(chef, 'Änderung bestätigen').click()
    await bestaetige(chef, 'Storno bestätigen?', 'Stornieren')
    await expect(chef.getByText('Änderung bestätigt.')).toBeVisible()
    await expect(chef.getByText('Storniert: Bedarf entfallen')).toBeVisible()
  })
})

test.describe('Teillieferung', () => {
  test.use({ expectedConsoleErrors: [/status of 400 .*aenderung\/rechnen/] })
  test('Teilmenge geht vorab raus: 2 Felder, 2 Klicks; Geliefertes ist nicht mehr änderbar, die Rücknahme bleibt sichtbar', async ({ page, browser }) => {
    const nummer = await bestaetigt(page, zuschnitt(5))
    await expect(page.getByRole('button', { name: 'Lieferung melden' })).toHaveCount(0)
    await als('av', browser, page, async (av) => {
      await av.goto(`/#/auftraege/${nummer}`)
      await knopf(av, 'Lieferung melden').click()
      await expect(av.getByLabel('Lieferschein')).toBeFocused()
      await av.keyboard.type('LS-4711')
      await expect(av.getByLabel('Gelieferte Menge, Position 10')).toHaveValue('5')
      await av.getByLabel('Gelieferte Menge, Position 10').fill('2')
      await av.getByRole('form', { name: 'Lieferung melden' }).getByRole('button', { name: 'Lieferung melden' }).click()
      await expect(av.getByText('Lieferung gemeldet.')).toBeVisible()
      // Nur der Stand im Kopf: Dieselben Worte stehen auch im Protokoll, das etwas später nachlädt.
      await expect(av.locator('.tw-badge').filter({ hasText: 'teilweise geliefert' })).toBeVisible()
      await expect(av.getByText(/2\sStk geliefert, 3 offen/)).toBeVisible()
      await page.reload()
      await knopf(page, 'Ändern').click()
      await page.getByLabel('Menge, Position 10').fill('1')
      await expect(page.locator('.tw-msg-error').filter({ hasText: 'Geliefert sind schon 2; weniger geht nicht.' }).first()).toBeVisible()
      await expect(page.getByRole('button', { name: /^Änderung bestätigen/ })).toHaveCount(0)
      await page.keyboard.press('Escape')
      await bestaetige(page, 'Eingaben verwerfen?', 'Verwerfen')
      await knopf(av, 'Lieferung LS-4711, Position 10 zurücknehmen').click()
      await av.getByLabel(/^Grund/).fill('Falscher Schein')
      await av.getByRole('button', { name: 'Zurücknehmen', exact: true }).click()
      await expect(av.getByText('Lieferung zurückgenommen.')).toBeVisible()
      await expect(av.getByText(/zurückgenommen: Falscher Schein/)).toBeVisible()
    })
  })
})

test.describe('Halt', () => {
  test.use({ rolle: 'admin' })
  test('Mit Grund angehalten, liefern geht erst nach dem Aufheben', async ({ page }) => {
    await bestaetigt(page, zuschnitt(3))
    await knopf(page, 'Anhalten …').click()
    await page.getByLabel(/^Grund/).fill('Zeichnung in Klärung')
    await page.getByRole('button', { name: 'Anhalten', exact: true }).click()
    await expect(page.getByText('Der Auftrag steht auf Halt.')).toBeVisible()
    await expect(page.getByRole('button', { name: 'Lieferung melden' })).toHaveCount(0)
    await knopf(page, 'Halt aufheben').click()
    await expect(page.getByRole('button', { name: 'Lieferung melden' })).toBeVisible()
  })
})

test.describe('Zwei Personen', () => {
  test.use({ expectedConsoleErrors: [/409/] })
  test('Wer zuletzt kommt, überschreibt nichts', async ({ page, browser }) => {
    const nummer = await bestaetigt(page, zuschnitt(4))
    await knopf(page, 'Ändern').click()
    await page.getByLabel('Menge, Position 10').fill('6')
    await expect(knopf(page, /^Änderung bestätigen/)).toBeVisible()
    await als('admin', browser, page, async (zweite) => {
      await zweite.goto(`/#/auftraege/${nummer}`)
      await knopf(zweite, 'Ändern').click()
      await zweite.getByLabel('Menge, Position 10').fill('9')
      await knopf(zweite, /^Änderung bestätigen/).click()
      await expect(zweite.getByText('Änderung bestätigt.')).toBeVisible()
    })
    await knopf(page, /^Änderung bestätigen/).click()
    await page.getByRole('button', { name: 'Neu laden' }).click()
    await expect(page.getByText(/^Version 2 vom/)).toBeVisible()
    await knopf(page, 'Ändern').click()
    await expect(page.getByLabel('Menge, Position 10')).toHaveValue('9')
  })
})
