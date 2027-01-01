import type { APIRequestContext, Page } from '@playwright/test'
import { alsAdmin, bestaetige, expect, mitDatenbank, OHNE_DB, test } from './fixtures'

// Ausgabe und Rückgabe (PM21), Sendungen ans Labor (PM31), mit gezählten Klicks (Konzept Prüfmittel 5.3 und 5.4). Jeder Test legt seine Prüfmittel selbst an; sie bleiben stehen.
test.beforeEach(async ({ request }) => { test.skip(!(await mitDatenbank(request)), OHNE_DB) })
test.use({ viewport: { width: 1280, height: 800 } })

const P = '/api/pruefmittel'
const kennung = () => `VS${Date.now().toString(36).toUpperCase()}${Math.floor(Math.random() * 9000 + 1000)}`
interface Mittel { nummer: string; version: number; status: string; einsetzbar: boolean; hindernis: string | null; ausgegeben: { an: string } | null; vorgaenge: { nummer: string; sendung: string | null }[] }
const tag = (tageHer: number) => { const d = new Date(); d.setDate(d.getDate() - tageHer); return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}` }
const gut = async <T>(antwort: ReturnType<APIRequestContext['post']>) => { const r = await antwort; expect(r.ok(), await r.text()).toBe(true); return (await r.json()) as T }

/** Messuhr, die ans Labor geht; vor so vielen Tagen zuletzt kalibriert (Intervall ein Jahr). */
const messuhr = (tageHer: number, labor = 'Labor A') => alsAdmin(async (r) => {
  const seriennummer = kennung()
  const m = await gut<Mittel>(r.post(`${P}/pruefmittel`, { data: { version: 0, eigentum: 'Eigen', bezeichnung: 'Messuhr 10 mm', typ: 'MESSUHR', klasse: 'Ueberwacht', weg: 'Extern', labor, seriennummer, einheit: 'mm', messbereichVon: 0, messbereichBis: 10, fehlergrenzeFest: 0.02, intervallMonate: 12 } }))
  await gut(r.post(`${P}/pruefmittel/${m.nummer}/kalibrierungen`, { data: { version: m.version, art: 'Erstpruefung', weg: 'Extern', datum: tag(tageHer), pruefer: labor, zeugnisnummer: 'Z-1', vorgefunden: 'Bestanden', groessteAbweichung: 0.001, abschliessen: true } }))
  return { nummer: m.nummer, seriennummer }
})
const lies = (nummer: string) => alsAdmin(async (r) => (await (await r.get(`${P}/pruefmittel/${nummer}`)).json()) as Mittel)
const sende = (labor: string, nummern: string[]) => alsAdmin(async (r) => {
  const s = await gut<{ nummer: string; version: number }>(r.post(`${P}/sendungen`, { data: { labor, nummern } }))
  await gut(r.post(`${P}/sendungen/${s.nummer}/versenden`, { data: { version: s.version } }))
  return s.nummer
})

/** Die Ablehnung der Seite; daneben hält die Oberfläche leere Ansagebereiche. */
const abgelehnt = (page: Page) => page.locator('.tw-message-negative')
/** Zeile des Prüfmittels in Liste oder Sendung, nicht im Änderungsprotokoll. */
const position = (page: Page, nummer: string) => page.locator('table[aria-labelledby=card-ps-positionen], table[aria-labelledby=pk-liste]').getByRole('row').filter({ has: page.getByRole('link', { name: nummer, exact: true }) })

/** Ein Scanner tippt den Code dorthin, wo der Fokus steht, und schließt mit Enter. */
async function scanne(page: Page, nummer: string) { await page.keyboard.type(`PM${nummer}`); await page.keyboard.press('Enter') }
async function klickzaehler(page: Page) {
  await page.evaluate(() => { const w = window as unknown as { klicks?: number }; if (w.klicks === undefined) window.addEventListener('pointerdown', () => { w.klicks = (w.klicks ?? 0) + 1 }, true); w.klicks = 0 })
  return () => page.evaluate(() => (window as unknown as { klicks: number }).klicks)
}

test.describe('Werker an der Ausgabe', () => {
  test.use({ rolle: 'werker', viewport: { width: 800, height: 1280 }, expectedConsoleErrors: [/status of 409 .*\/api\/pruefmittel\/ausgaben/] })
  const bereit = async (page: Page) => { await page.goto('/#/pruefmittel-ausgabe'); await expect(page.locator('#pa-an')).toHaveValue('Demo Werker') }

  test('ausgeben und zurücknehmen: ein Scan, kein Klick', async ({ page }) => {
    const pm = (await messuhr(30)).nummer
    const anderes = (await messuhr(30)).nummer
    await bereit(page)
    const klicks = await klickzaehler(page)
    await scanne(page, pm)
    await expect(page.getByText(`${pm} hat jetzt Demo Werker.`)).toBeVisible()
    await expect(page.getByRole('button', { name: `Zurück: ${pm}` })).toBeVisible()
    expect((await lies(pm)).ausgegeben?.an).toBe('Demo Werker')
    await scanne(page, anderes)
    await expect(page.getByText(`${anderes} hat jetzt Demo Werker.`)).toBeVisible()
    await scanne(page, pm)
    await expect(page.getByText(`${pm} ist zurück.`)).toBeVisible()
    await expect(page.getByRole('button', { name: `Zurück: ${pm}` })).toHaveCount(0)
    expect(await klicks()).toBe(0)
    expect((await lies(pm)).ausgegeben).toBeNull()
    // Derselbe Code gleich noch einmal: erst fragen.
    await scanne(page, pm)
    await expect(page.getByText('Noch einmal ausgeben?')).toBeVisible()
    expect((await lies(pm)).ausgegeben).toBeNull()
  })

  test('auffällig zurück: zwei Klicks, dann gesperrt und nicht mehr auszugeben', async ({ page }) => {
    const pm = (await messuhr(30)).nummer
    await alsAdmin((r) => gut(r.post(`${P}/ausgaben`, { data: { pruefmittel: pm, an: 'Frühschicht' } })))
    await bereit(page)
    const klicks = await klickzaehler(page)
    await scanne(page, pm)
    await page.getByRole('button', { name: 'Auffällig' }).click()
    await page.getByRole('button', { name: 'Heruntergefallen' }).click()
    await expect(page.getByText(`${pm} ist gesperrt.`)).toBeVisible()
    expect(await klicks()).toBe(2)
    await scanne(page, pm)
    await expect(abgelehnt(page)).toContainText('Gesperrt: Heruntergefallen')
    await page.getByLabel('Auch zurückgegebene').check()
    await page.locator('#pa-suche').fill(pm)
    await expect(page.getByText('Auffällig zurück')).toBeVisible()
    await expect(page.locator('.tw-pm-ausgabe')).toHaveCount(1)
  })

  test('überfällig und außer Haus werden mit dem Grund abgewiesen', async ({ page }) => {
    const [alt, weg] = [(await messuhr(500)).nummer, (await messuhr(30)).nummer]
    await sende('Labor A', [weg])
    await bereit(page)
    await scanne(page, alt)
    await expect(abgelehnt(page)).toContainText(/Die Kalibrierung ist seit dem \d\d\.\d\d\.\d{4} überfällig\./)
    await scanne(page, weg)
    await expect(abgelehnt(page)).toContainText('Außer Haus.')
    expect((await lies(alt)).ausgegeben).toBeNull()
  })

  test('was ein anderer gerade bekommen hat, geht nicht noch einmal hinaus', async ({ page }) => {
    const pm = (await messuhr(30)).nummer
    await bereit(page)
    // Zwischen dem Nachsehen und dem Buchen ist das andere Gerät schneller.
    await page.route('**/api/pruefmittel/ausgaben', async (route) => {
      if (route.request().method() === 'POST') await alsAdmin((r) => gut(r.post(`${P}/ausgaben`, { data: { pruefmittel: pm, an: 'Spätschicht' } })))
      await route.continue()
    })
    await scanne(page, pm)
    await expect(abgelehnt(page)).toContainText(`${pm} hat Spätschicht.`)
    expect((await lies(pm)).ausgegeben?.an).toBe('Spätschicht')
  })
})

test.describe('Prüfmittelbeauftragter', () => {
  test.use({ rolle: 'pruefmittel', expectedConsoleErrors: [/status of 4(00|04|09) .*\/api\/pruefmittel\//] })

  test('vom Vorschlag bis „frei“: zwei Klicks zum Versand, ein Scan zurück, drei Klicks je Zeugnis', async ({ page, request }) => {
    const labor = `Labor ${kennung()}`
    const [a, b] = [await messuhr(400, labor), await messuhr(400, labor)]
    await page.goto('/#/sendungen')
    const zusammenstellen = page.getByRole('button', { name: `Sendung zusammenstellen: ${labor}` })
    await expect(zusammenstellen).toBeVisible()
    let klicks = await klickzaehler(page)
    await zusammenstellen.click()
    await expect(page.getByRole('link', { name: b.nummer, exact: true })).toBeVisible()
    const fenster = page.waitForEvent('popup')
    await page.getByRole('button', { name: 'Versenden und Begleitschein drucken' }).click()
    await fenster
    await expect(page.getByText(/^PS-\d{4}-\d{5} ist unterwegs\.$/)).toBeVisible()
    expect(await klicks()).toBe(2)
    expect(await lies(a.nummer)).toMatchObject({ status: 'AusserHaus', einsetzbar: false })
    const sendung = /PS-\d{4}-\d{5}/.exec(page.url())?.[0] ?? ''
    const pdf = await request.get(await page.getByRole('link', { name: 'Begleitschein drucken' }).getAttribute('href') ?? '')
    // Was darauf steht, prüft der Datenbanktest.
    expect((await pdf.body()).subarray(0, 5).toString()).toBe('%PDF-')

    // Rücklauf: von der Liste aus gescannt, die zugehörige Sendung geht auf.
    await page.goto('/#/sendungen')
    await expect(page.locator('#ps-code')).toBeFocused()
    klicks = await klickzaehler(page)
    await scanne(page, a.nummer)
    await expect(page.getByText(`${a.nummer} ist zurück.`)).toBeVisible()
    await expect(page.getByRole('heading', { level: 1, name: `Sendung ${sendung}` })).toBeVisible()
    await expect(page.locator('#ps-code')).toBeFocused()
    await scanne(page, b.nummer)
    await expect(page.getByText(`${b.nummer} ist zurück.`)).toBeVisible()
    expect(await klicks()).toBe(0)
    // Zurück allein macht nichts frei.
    expect(await lies(a.nummer)).toMatchObject({ status: 'Gesperrt', einsetzbar: false })

    const datei = (name: string) => ({ name, mimeType: 'application/pdf', buffer: Buffer.from('%PDF-1.4\n%%EOF') })
    await page.getByTestId('ps-zeugnis-dateien').setInputFiles([datei(`Zeugnis ${a.seriennummer}.pdf`), datei(`${b.nummer}.pdf`)])
    await expect(page.getByLabel('Gehört zu')).toHaveCount(2)
    klicks = await klickzaehler(page)
    await page.getByRole('button', { name: `Zeugnis ${a.seriennummer}.pdf prüfen und eintragen` }).click()
    await expect(page.getByRole('heading', { name: `Zeugnis für ${a.nummer} Messuhr 10 mm` })).toBeVisible()
    await page.locator('#kv-datum').fill(tag(0))
    await page.locator('#kv-zeugnisnummer').fill('LA-77')
    await page.locator('#kv-groessteAbweichung').fill('0,004')
    await page.getByRole('group', { name: /vorgefunden/ }).getByLabel('Bestanden', { exact: true }).check()
    await page.getByRole('button', { name: /^Bewerten und abschließen/ }).click()
    await expect(page.getByText(new RegExp(`^${a.nummer}: Kalibrierung KV-\\d{4}-\\d{5} abgeschlossen\\.$`))).toBeVisible()
    expect(await klicks()).toBe(3)
    const frei = await lies(a.nummer)
    expect(frei).toMatchObject({ status: 'Frei', einsetzbar: true })
    expect(frei.vorgaenge[0]?.sendung).toBe(sendung)
    expect((await lies(b.nummer)).status).toBe('Gesperrt')
    const zeile = position(page, a.nummer)
    await expect(zeile).toContainText('Bestanden')
    await expect(page.getByLabel('Gehört zu')).toHaveCount(1)
    await zeile.getByRole('link', { name: /^KV-/ }).click()
    // Das zweite Zeugnis liegt noch auf der Seite: erst nachfragen.
    await expect(page.getByRole('alertdialog')).toBeVisible()
  })

  test('Teilrücklauf, verloren und die Rechnung', async ({ page }) => {
    const labor = `Labor ${kennung()}`
    const [a, b, c] = [await messuhr(30, labor), await messuhr(30, labor), await messuhr(30, labor)]
    const sendung = await sende(labor, [a.nummer, b.nummer, c.nummer])
    await page.goto(`/#/sendungen/${sendung}`)
    await page.getByRole('button', { name: `${a.nummer} ist zurück` }).click()
    await expect(page.getByText(`${a.nummer} ist zurück.`)).toBeVisible()
    await page.getByRole('button', { name: `${b.nummer} kommt nicht zurück` }).click()
    await bestaetige(page, `${b.nummer} kommt nicht zurück?`, 'Kommt nicht zurück')
    // Die Taste trägt denselben Text wie der Stand; erst ohne sie ist gebucht.
    await expect(page.getByRole('button', { name: `${b.nummer} kommt nicht zurück` })).toHaveCount(0)
    await expect(position(page, b.nummer)).toContainText('Kommt nicht zurück')
    expect((await lies(b.nummer)).status).toBe('Verloren')
    // 100 € auf drei: 33,34 + 33,33 + 33,33.
    await page.getByLabel('Rechnung insgesamt').fill('100')
    await page.getByRole('button', { name: 'Kosten sichern' }).click()
    await expect(page.getByText('Kosten gesichert.')).toBeVisible()
    await expect(page.locator(`[id="pk-${a.nummer}"]`)).toHaveValue('33,34')
    await expect(page.locator(`[id="pk-${c.nummer}"]`)).toHaveValue('33,33')
    await page.goto('/#/sendungen')
    await page.locator('#ps-suche').fill(sendung)
    await expect(page.getByRole('row', { name: new RegExp(sendung) })).toContainText('3, davon 1 unterwegs')
    await page.getByRole('link', { name: 'Kosten', exact: true }).click()
    await page.locator('#pk-suche').fill(a.nummer)
    await expect(position(page, a.nummer)).toContainText('33,34')
  })

  test('Auswahl aus der Prüfmittelliste, weiteres dazugescannt, falsch Versendetes storniert', async ({ page }) => {
    const labor = `Labor ${kennung()}`
    const [a, b] = [await messuhr(30, labor), await messuhr(30, labor)]
    await page.goto(`/#/pruefmittel?suche=${a.nummer}`)
    await page.getByRole('checkbox', { name: `Prüfmittel ${a.nummer} auswählen` }).check()
    await page.getByRole('button', { name: 'Sendung anlegen' }).click()
    await expect(page.locator('#ps-labor')).toHaveValue(labor)
    await expect(page.locator('#ps-code')).toBeFocused()
    await scanne(page, b.nummer)
    await expect(page.getByText(`${b.nummer} ist in der Sendung.`)).toBeVisible()
    const fenster = page.waitForEvent('popup')
    await page.getByRole('button', { name: 'Versenden und Begleitschein drucken' }).click()
    await fenster
    await page.getByRole('button', { name: `${b.nummer} war nicht dabei` }).click()
    await page.getByLabel('Grund').fill('Lag noch im Schrank')
    await page.getByRole('alertdialog').getByRole('button', { name: 'Stornieren' }).click()
    await expect(position(page, b.nummer)).toContainText('Storniert')
    expect((await lies(a.nummer)).status).toBe('AusserHaus')
    expect(await lies(b.nummer)).toMatchObject({ status: 'Frei', einsetzbar: true })
  })

  test('PM02 sagt, wo es ist, und führt zur Sendung', async ({ page }) => {
    const labor = `Labor ${kennung()}`
    const a = await messuhr(30, labor)
    const sendung = await sende(labor, [a.nummer])
    await page.goto(`/#/pruefmittel/${a.nummer}`)
    await expect(page.getByText(`Beim Labor: ${labor}.`)).toBeVisible()
    await expect(page.getByRole('button', { name: 'Wieder da' })).toHaveCount(0)
    await page.getByRole('link', { name: 'Sendung öffnen' }).click()
    await expect(page.getByRole('heading', { level: 1, name: `Sendung ${sendung}` })).toBeVisible()
  })
})
