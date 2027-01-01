import type { Page } from '@playwright/test'
import { alsAdmin, expect, funktion, mitDatenbank, OHNE_DB, test } from './fixtures'

// Interne Kalibrierung am Tablet (PM11), mit gezählten Klicks (Konzept Prüfmittel 5.2). Jeder Test legt Prüfmittel und Normal selbst an; sie bleiben stehen.
test.beforeEach(async ({ request }) => { test.skip(!(await mitDatenbank(request)), OHNE_DB) })
test.use({ viewport: { width: 800, height: 1280 } })

const P = '/api/pruefmittel'
const kennung = () => `MP${Date.now().toString(36).toUpperCase()}${Math.floor(Math.random() * 90 + 10)}`
interface Vorgang { nummer: string; status: string; stornogrund: string | null; vorgefunden: string; hinterlassen: string }
interface Mittel { nummer: string; version: number; status: string; einsetzbar: boolean; faelligAm: string | null; hindernis: string | null; vorgaenge: Vorgang[] }
const tag = (tageHer: number) => { const d = new Date(); d.setDate(d.getDate() - tageHer); return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}` }

const anlegen = (daten: object, kalibriertAm: string | null) => alsAdmin(async (r) => {
  const res = await r.post(`${P}/pruefmittel`, { data: { eigentum: 'Eigen', einheit: 'mm', messbereichVon: 0, messbereichBis: 100, intervallMonate: 12, version: 0, ...daten } })
  expect(res.ok(), await res.text()).toBe(true)
  const m = (await res.json()) as Mittel
  if (kalibriertAm === null) return m.nummer
  const k = await r.post(`${P}/pruefmittel/${m.nummer}/kalibrierungen`, { data: { version: m.version, art: 'Erstpruefung', weg: 'Extern', datum: kalibriertAm, pruefer: 'Labor A', zeugnisnummer: 'Z-1', vorgefunden: 'Bestanden', groessteAbweichung: 0.0001, abschliessen: true } })
  expect(k.ok(), await k.text()).toBe(true)
  return m.nummer
})
/** Bügelmessschraube mit drei Messpunkten, Grenze 0,004 mm. */
const schraube = () => anlegen({ bezeichnung: 'Bügelmessschraube 0–25 mm', typ: 'BUEGELMESSSCHRAUBE', klasse: 'Ueberwacht', seriennummer: kennung(), weg: 'Intern', messbereichBis: 25, aufloesung: 0.001, fehlergrenzeFest: 0.004,
  plan: { regel: 'Einfach', unsicherheit: 0.001, temperaturVon: 18, temperaturBis: 22, feuchteBis: null, normale: ['ENDMASS'], punkte: [0, 10.3, 25].map((soll) => ({ soll, grenze: null, text: null })) } }, tag(200))
const normal = (tageHer = 100) => anlegen({ bezeichnung: 'Endmaßsatz', typ: 'ENDMASS', klasse: 'Normal', seriennummer: kennung(), weg: 'Extern', fehlergrenzeFest: 0.0002 }, tag(tageHer))
const lies = (nummer: string) => alsAdmin(async (r) => (await (await r.get(`${P}/pruefmittel/${nummer}`)).json()) as Mittel)

/** Ein Scanner tippt den Code dorthin, wo der Fokus steht, und schließt mit Enter. */
async function scanne(page: Page, nummer: string) { await page.keyboard.type(`PM${nummer}`); await page.keyboard.press('Enter') }
async function klickzaehler(page: Page) {
  await page.evaluate(() => { const w = window as unknown as { klicks?: number }; if (w.klicks === undefined) window.addEventListener('pointerdown', () => { w.klicks = (w.klicks ?? 0) + 1 }, true); w.klicks = 0 })
  return () => page.evaluate(() => (window as unknown as { klicks: number }).klicks)
}
const feld = (page: Page, name: string) => page.locator(`#mp-${name}`)
const zeile = (page: Page, nr: number) => page.getByRole('list', { name: 'Messpunkte' }).getByRole('listitem').nth(nr - 1)
const gesichert = (page: Page) => expect(page.getByText('alles gesichert')).toBeVisible()
/** Prüfmittel geöffnet und das Normal gescannt. */
async function begonnen(page: Page, pm: string, n: string) {
  await page.goto(`/#/messprotokoll/${pm}`)
  await expect(page.getByRole('heading', { name: 'Dann das Normal scannen' })).toBeVisible()
  await scanne(page, n)
  await expect(feld(page, 'temperatur')).toBeFocused()
}
async function tippe(page: Page, ...werte: string[]) { for (const w of werte) { await page.keyboard.type(w); await page.keyboard.press('Enter') } }

test.describe('Prüfmittelbeauftragter', () => {
  test.use({ rolle: 'pruefmittel', expectedConsoleErrors: [/status of 4(00|09) .*\/api\/pruefmittel\/|ERR_FAILED/] })

  test('scannen, messen, abschließen: zwei Klicks und je Messpunkt eine Zahl', async ({ page, request }) => {
    const [pm, n] = [await schraube(), await normal()]
    await page.goto(`/#/pruefmittel/${pm}`)
    const kalibrieren = page.getByRole('link', { name: 'Kalibrieren', exact: true })
    await expect(kalibrieren).toBeVisible()
    const klicks = await klickzaehler(page)
    await kalibrieren.click()
    await expect(page.getByText(/Reinigen und auf Beschädigungen ansehen\..*18 bis 22 °C/)).toBeVisible()
    await scanne(page, n)
    await expect(feld(page, 'temperatur')).toBeFocused()
    await tippe(page, '20,5', '0', '10,302')
    // 10,302 − 10,3 = +0,002; 0,002 von 0,004 sind 50 %.
    await expect(zeile(page, 2)).toContainText('Bestanden')
    await expect(zeile(page, 2)).toContainText('+0,002')
    await expect(zeile(page, 2)).toContainText('50 % der Grenze')
    await expect(feld(page, 'vorgefunden3')).toBeFocused()
    // Genau auf der Grenze ist bestanden: 25,004 − 25 = 0,004.
    await tippe(page, '25,004')
    await expect(zeile(page, 3)).toContainText('100 % der Grenze')
    const abschliessen = page.getByRole('button', { name: 'Abschließen' })
    await expect(abschliessen).toBeFocused()
    await abschliessen.click()
    await expect(page.getByText('Bestanden.', { exact: true })).toBeVisible()
    expect(await klicks()).toBe(2)
    await expect(page.locator('#mp-code')).toBeFocused()
    const adresse = await page.getByRole('link', { name: 'Etikett drucken' }).getAttribute('href')
    expect((await (await request.get(adresse ?? '')).body()).subarray(0, 4).toString()).toBe('%PDF')
    expect(await lies(pm)).toMatchObject({ status: 'Frei', einsetzbar: true })

    await page.getByRole('link', { name: 'Nachweis ansehen' }).click()
    const karte = page.getByRole('region', { name: 'Messwerte' })
    await expect(karte.getByRole('row')).toHaveCount(4)
    await expect(karte.getByRole('row').nth(3)).toContainText('25,004')
    await expect(page.getByRole('link', { name: n, exact: true })).toBeVisible()
  })

  test('durchgefallen, justiert, neu gemessen: beide Spalten bleiben stehen, die Teile sind beurteilt', async ({ page }) => {
    const [pm, n] = [await schraube(), await normal()]
    await begonnen(page, pm, n)
    // 0,0041 über der Grenze 0,004.
    await tippe(page, '20', '0', '10,3', '25,0041')
    await expect(zeile(page, 3)).toContainText('Nicht bestanden')
    await expect(page.getByRole('button', { name: 'Abschließen' })).not.toBeFocused()
    await page.getByRole('button', { name: 'Justiert', exact: true }).click()
    await expect(feld(page, 'hinterlassen1')).toBeFocused()
    await expect(zeile(page, 3)).toContainText('Vorgefunden 25,0041')
    await tippe(page, '0', '10,3', '25,001')
    await expect(zeile(page, 3)).toContainText('+0,001')
    await page.getByRole('button', { name: 'Abschließen' }).click()
    await expect(page.locator('#mp-rueckwirkung')).toHaveAttribute('aria-invalid', 'true')
    await page.locator('#mp-rueckwirkung').fill('Zwei Teile nachgemessen, in Ordnung')
    await page.getByRole('button', { name: 'Abschließen' }).click()
    await expect(page.getByText('Bestanden nach dem Justieren.')).toBeVisible()
    const m = await lies(pm)
    expect(m).toMatchObject({ status: 'Frei', einsetzbar: true })
    expect(m.vorgaenge[0]).toMatchObject({ status: 'Abgeschlossen', vorgefunden: 'NichtBestanden', hinterlassen: 'Bestanden' })
  })

  test('überfälliges Normal wird abgewiesen, ein Punkt statt Komma auch', async ({ page }) => {
    const [pm, alt, n] = [await schraube(), await normal(800), await normal()]
    await page.goto(`/#/messprotokoll/${pm}`)
    await expect(page.getByRole('heading', { name: 'Dann das Normal scannen' })).toBeVisible()
    await scanne(page, alt)
    await expect(page.getByText(`${alt} geht hier nicht.`)).toBeVisible()
    await expect(page.getByRole('link', { name: `${alt} kalibrieren` })).toBeVisible()
    await expect(page.getByRole('list', { name: 'Messpunkte' })).toHaveCount(0)
    await scanne(page, n)
    await expect(feld(page, 'temperatur')).toBeFocused()
    await tippe(page, '20', '0.001', '10,3')
    await expect(zeile(page, 1)).toContainText('Bitte Komma verwenden: 0,001.')
    await expect(zeile(page, 2)).toContainText('Bestanden')
    await expect(feld(page, 'vorgefunden1')).toHaveValue('0.001')
  })

  test('Messwerte ab 1000: kein Tausenderpunkt im Feld, das Urteil kommt', async ({ page }) => {
    const pm = await anlegen({ bezeichnung: 'Stahlmaßstab 0–2000 mm', typ: 'BUEGELMESSSCHRAUBE', klasse: 'Ueberwacht', seriennummer: kennung(), weg: 'Intern', messbereichBis: 2000, aufloesung: 0.1, fehlergrenzeFest: 0.5,
      plan: { regel: 'Einfach', unsicherheit: 0.1, temperaturVon: 18, temperaturBis: 22, feuchteBis: null, normale: ['ENDMASS'], punkte: [1000, 1314].map((soll) => ({ soll, grenze: null, text: null })) } }, tag(200))
    await begonnen(page, pm, await normal())
    await tippe(page, '20', '1000', '1314,1')
    // 1314,1 − 1314 = +0,1; 0,1 von 0,5 sind 20 %.
    await expect(zeile(page, 1)).toContainText('Bestanden')
    await expect(zeile(page, 2)).toContainText('+0,1')
    await expect(zeile(page, 2)).toContainText('20 % der Grenze')
    await expect(feld(page, 'vorgefunden2')).toHaveValue('1314,1')
    await gesichert(page)
  })

  test('Verbindung weg und Seite neu geladen: kein Messwert geht verloren', async ({ page }) => {
    const [pm, n] = [await schraube(), await normal()]
    await begonnen(page, pm, n)
    await tippe(page, '20')
    await gesichert(page)
    const sperre = `**${P}/kalibrierungen/*/protokoll`
    await page.route(sperre, (r) => r.abort())
    await tippe(page, '0,001', '10,301')
    await expect(page.getByText('Keine Verbindung zum Server.')).toBeVisible()
    page.on('dialog', (d) => void d.accept())
    await page.reload()
    await expect(feld(page, 'vorgefunden2')).toHaveValue('10,301')
    await page.unroute(sperre)
    await page.getByRole('button', { name: 'Jetzt senden' }).or(page.getByText('alles gesichert')).first().click()
    await gesichert(page)
    await expect(zeile(page, 2)).toContainText('+0,001')
    await page.reload()
    await expect(feld(page, 'vorgefunden1')).toHaveValue('0,001')
    await expect(feld(page, 'vorgefunden3')).toBeFocused()
  })

  test('zwei Tablets am selben Protokoll: Konflikt, neu laden, der eigene Wert bleibt', async ({ page, context }) => {
    const [pm, n] = [await schraube(), await normal()]
    await begonnen(page, pm, n)
    await tippe(page, '20')
    await gesichert(page)
    const zweites = await context.newPage()
    await zweites.goto(`/#/messprotokoll/${pm}`)
    await expect(feld(zweites, 'vorgefunden1')).toBeFocused()
    await tippe(zweites, '0,002')
    await gesichert(zweites)
    await feld(page, 'vorgefunden2').click()
    await tippe(page, '10,299')
    await expect(page.getByText('Das Protokoll ist inzwischen geändert worden.')).toBeVisible()
    await page.getByRole('button', { name: 'Neu laden' }).click()
    await expect(feld(page, 'vorgefunden1')).toHaveValue('0,002')
    await expect(zeile(page, 2)).toContainText('-0,001')
    await gesichert(page)
  })
})

test.describe('Meister', () => {
  test.use({ rolle: 'meister' })
  test('gibt zur Bewertung; Durchgefallenes ist sofort gesperrt, abschließen kann nur der Beauftragte', async ({ page }) => {
    const [pm, n] = [await schraube(), await normal()]
    await begonnen(page, pm, n)
    await tippe(page, '20', '0', '10,31', '25')
    await expect(zeile(page, 2)).toContainText('Nicht bestanden')
    await expect(page.getByRole('button', { name: 'Abschließen' })).toHaveCount(0)
    await page.locator('#mp-rueckwirkung').fill('Keine Teile seither')
    await page.getByRole('button', { name: 'Zur Bewertung geben' }).click()
    await expect(page.getByText('Wartet auf die Bewertung')).toBeVisible()
    expect((await lies(pm)).einsetzbar).toBe(false)
    await expect(page.getByText(/bleibt gesperrt, bis die Kalibrierung bestanden und abgeschlossen ist/)).toBeVisible()
    // Mit Handschuhen: Felder und Knöpfe mindestens 56 px hoch, nichts ragt über den Rand.
    await page.getByRole('button', { name: 'Weiter messen' }).click()
    await expect(page.getByRole('button', { name: 'Zur Bewertung geben' })).toBeVisible()
    for (const ziel of [feld(page, 'vorgefunden1'), page.getByRole('button', { name: 'Zur Bewertung geben' }), page.getByRole('button', { name: 'Justiert', exact: true }), page.getByRole('button', { name: 'Verwerfen' })]) expect((await ziel.boundingBox())?.height).toBeGreaterThanOrEqual(56)
    expect(await page.locator('main').evaluate((el) => el.scrollWidth - el.clientWidth)).toBe(0)
  })
  test('die Startseite zeigt „Kalibrieren“ und passt ohne Scrollen', async ({ page }) => {
    await page.setViewportSize({ width: 1707, height: 960 })
    await page.goto('/#/')
    await expect(funktion(page, 'PM11')).toBeInViewport({ ratio: 1 })
    expect(await page.locator('main').evaluate((el) => el.scrollHeight - el.clientHeight)).toBe(0)
  })
})

test.describe('Meister verwirft', () => {
  test.use({ rolle: 'meister' })
  test('Nachbessern hebt die Sperre nicht auf; Durchgefallenes verwerfen sperrt, ohne Sperre nur mit Grund', async ({ page }) => {
    const [pm, n] = [await schraube(), await normal()]
    await begonnen(page, pm, n)
    await tippe(page, '20', '0', '10,31', '25')
    await expect(zeile(page, 2)).toContainText('Nicht bestanden')
    await page.getByRole('button', { name: 'Verwerfen' }).click()
    const frage = page.getByRole('dialog')
    const knoepfe = frage.getByRole('button')
    await expect(knoepfe).toHaveCount(3)
    for (const k of await knoepfe.all()) expect((await k.boundingBox())?.height).toBeGreaterThanOrEqual(56)
    await frage.getByRole('button', { name: 'Nicht sperren …' }).click()
    await expect(frage.getByLabel(/^Warum nicht sperren/)).toBeFocused()
    await page.keyboard.type('Falsch abgelesen')
    await page.keyboard.press('Enter')
    await expect(page.getByText('Protokoll verworfen.')).toBeVisible()
    expect(await lies(pm)).toMatchObject({ status: 'Frei', vorgaenge: [{ status: 'Storniert', stornogrund: 'Falsch abgelesen' }, {}] })

    await scanne(page, pm)
    await expect(page.getByRole('heading', { name: 'Dann das Normal scannen' })).toBeVisible()
    await scanne(page, n)
    await expect(feld(page, 'temperatur')).toBeFocused()
    // „±“ am Nullpunkt: zuerst die Zahl, dann das Vorzeichen; danach zuerst das Vorzeichen.
    await tippe(page, '20')
    await page.keyboard.type('0,001')
    const vorzeichen = page.getByRole('button', { name: 'Vorzeichen wechseln, Messpunkt 1' })
    expect((await vorzeichen.boundingBox())?.height).toBeGreaterThanOrEqual(56)
    await vorzeichen.click()
    await page.keyboard.press('Enter')
    await expect(zeile(page, 1)).toContainText('-0,001')
    await feld(page, 'vorgefunden1').fill('')
    await vorzeichen.click()
    await tippe(page, '0,002', '10,31', '25')
    await expect(zeile(page, 1)).toContainText('-0,002')
    await expect(zeile(page, 2)).toContainText('Nicht bestanden')
    await page.locator('#mp-rueckwirkung').fill('Keine Teile seither')
    await page.getByRole('button', { name: 'Zur Bewertung geben' }).click()
    await page.getByRole('button', { name: 'Weiter messen' }).click()
    await expect(feld(page, 'vorgefunden2')).toBeEditable()
    await feld(page, 'vorgefunden2').click()
    await tippe(page, '10,3')
    await expect(zeile(page, 2)).toContainText('Bestanden')
    await page.getByRole('button', { name: 'Zur Bewertung geben' }).click()
    await expect(page.getByText('Wartet auf die Bewertung')).toBeVisible()
    await expect(page.getByText(/bleibt gesperrt, bis die Kalibrierung bestanden und abgeschlossen ist/)).toBeVisible()
    expect((await lies(pm)).status).toBe('Gesperrt')
  })
  test('Rückfragen sind mit Handschuhen zu treffen', async ({ page }) => {
    const [pm, n] = [await schraube(), await normal()]
    await begonnen(page, pm, n)
    await page.getByRole('button', { name: 'Verwerfen' }).click()
    const frage = page.getByRole('alertdialog')
    for (const name of ['Abbrechen', 'Verwerfen']) expect((await frage.getByRole('button', { name }).boundingBox())?.height).toBeGreaterThanOrEqual(56)
    await frage.getByRole('button', { name: 'Verwerfen' }).click()
    await expect(page.getByText('Protokoll verworfen.')).toBeVisible()
  })
})

test.describe('Werkstatt', () => {
  test.use({ rolle: 'werker', viewport: { width: 1707, height: 960 } })
  test('kalibriert nicht: keine Funktion, kein Knopf, kein Zugang über die Adresse', async ({ page }) => {
    await page.goto('/#/')
    await expect(funktion(page, 'PM05')).toBeVisible()
    await expect(funktion(page, 'PM11')).toHaveCount(0)
    await page.goto('/#/pruefmittel/PM-00001')
    await expect(page.getByRole('heading', { level: 1, name: /^PM-00001 / })).toBeVisible()
    await expect(page.getByRole('link', { name: 'Kalibrieren', exact: true })).toHaveCount(0)
    await page.goto('/#/messprotokoll/PM-00001')
    await expect(page.getByRole('heading', { level: 1, name: 'Kalibrieren' })).toHaveCount(0)
  })
})
