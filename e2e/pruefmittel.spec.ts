import type { Page } from '@playwright/test'
import { alsAdmin, expect, mitDatenbank, OHNE_DB, tcodeFeld, test, waehle } from './fixtures'

// Prüfmittel: anlegen, sperren, kalibrieren, übersteuern, mit gezählten Klicks (Konzept Prüfmittel). Jeder Test legt eigene an; sie bleiben stehen.
test.beforeEach(async ({ request }) => { test.skip(!(await mitDatenbank(request)), OHNE_DB) })

const P = '/api/pruefmittel'
const kennung = () => `PT${Date.now().toString(36).toUpperCase()}${Math.floor(Math.random() * 90 + 10)}`
interface Mittel { nummer: string; version: number; status: string; einsetzbar: boolean; faelligAm: string | null; vorgaenge: { nummer: string; version: number }[] }
const PDF = { name: 'zeugnis.pdf', mimeType: 'application/pdf', buffer: Buffer.from('%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF') }

/** Messschieber über die Schnittstelle; `kalibriertAm` trägt gleich eine bestandene Erstprüfung ein. */
const angelegt = (seriennummer: string, kalibriertAm?: string) => alsAdmin(async (r) => {
  const res = await r.post(`${P}/pruefmittel`, { data: { bezeichnung: `Messschieber ${seriennummer}`, typ: 'MESSSCHIEBER', klasse: 'Ueberwacht', seriennummer, eigentum: 'Eigen', weg: 'Intern', intervallMonate: 12, einheit: 'mm', messbereichVon: 0, messbereichBis: 150, fehlergrenzeFest: 0.03, version: 0 } })
  expect(res.ok(), await res.text()).toBe(true)
  const m = (await res.json()) as Mittel
  if (!kalibriertAm) return m
  const k = await r.post(`${P}/pruefmittel/${m.nummer}/kalibrierungen`, { data: { version: m.version, art: 'Erstpruefung', weg: 'Intern', datum: kalibriertAm, pruefer: 'Prüfer A', vorgefunden: 'Bestanden', groessteAbweichung: 0.01, abschliessen: true } })
  expect(k.ok(), await k.text()).toBe(true)
  return ((await k.json()) as { pruefmittel: Mittel }).pruefmittel
})
/** Zählt Klicks auf der Seite; ein zweiter Aufruf beginnt von vorn. */
async function klickzaehler(page: Page) {
  await page.evaluate(() => { const w = window as unknown as { klicks?: number }; if (w.klicks === undefined) window.addEventListener('pointerdown', () => { w.klicks = (w.klicks ?? 0) + 1 }, true); w.klicks = 0 })
  return () => page.evaluate(() => (window as unknown as { klicks: number }).klicks)
}
const heute = () => { const d = new Date(); return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}` }

test.describe('Prüfmittelbeauftragter', () => {
  // Ohne Aussage zu den Teilen lehnt der Server ab.
  test.use({ rolle: 'pruefmittel', expectedConsoleErrors: [/status of 400 .*kalibrierungen/] })
  test('anlegen mit Etikett: 3 Klicks und die Seriennummer; danach kalibrieren und frei', async ({ page, request }) => {
    const serie = kennung()
    await page.goto('/#/pruefmittel-anlegen')
    await expect(page.locator('#pm-typ')).toBeEnabled()
    await page.evaluate(() => { const w = window as unknown as { fenster: { location: { href: string }; close: () => void }; open: unknown }; w.fenster = { location: { href: '' }, close: () => undefined }; w.open = () => w.fenster })
    const klicks = await klickzaehler(page)
    await page.locator('#pm-typ').click()
    await page.getByRole('option', { name: /^Messschieber/ }).first().click()
    await page.getByLabel('Seriennummer', { exact: true }).fill(serie)
    await page.locator('input[type=file]').setInputFiles(PDF)
    await expect(page.locator('#pm-intervallMonate')).toHaveValue('12')
    await page.getByRole('button', { name: /^Sichern und Etikett drucken/ }).click()
    await expect(page.getByText(/^Prüfmittel PM-\d+ angelegt\.$/)).toBeVisible()
    expect(await klicks()).toBe(3)
    const adresse = await page.evaluate(() => (window as unknown as { fenster: { location: { href: string } } }).fenster.location.href)
    expect((await (await request.get(adresse)).body()).subarray(0, 4).toString()).toBe('%PDF')
    await expect(page.getByText('Nicht benutzen.')).toBeVisible()
    await expect(page.getByRole('link', { name: /zeugnis\.pdf/ }).first()).toBeVisible()

    // Größte Abweichung und Ergebnis, mehr ist nicht einzutragen.
    const beim = await klickzaehler(page)
    await page.getByRole('button', { name: 'Kalibrierung eintragen' }).click()
    await expect(page.locator('#kv-groessteAbweichung')).toBeFocused()
    await page.keyboard.type('0,01')
    if ((await page.locator('#kv-pruefer').inputValue()) === '') await page.locator('#kv-pruefer').fill('Prüfer A')
    await page.getByRole('group', { name: /vorgefunden/ }).getByLabel('Bestanden', { exact: true }).check()
    await page.getByRole('button', { name: /^Bewerten und abschließen/ }).click()
    await expect(page.getByText(/^Kalibrierung KV-\S+ abgeschlossen\.$/)).toBeVisible()
    expect(await beim()).toBe(3)
    await expect(page.getByText('Nicht benutzen.')).toHaveCount(0)
  })

  test('„nicht bestanden“ verlangt die Antwort zu den Teilen; Storno rechnet zurück', async ({ page }) => {
    const m = await angelegt(kennung(), heute())
    await page.goto(`/#/pruefmittel/${m.nummer}`)
    await page.getByRole('button', { name: 'Kalibrierung eintragen' }).click()
    await page.locator('#kv-groessteAbweichung').fill('0,08')
    await page.locator('#kv-pruefer').fill('Prüfer A')
    await page.getByRole('group', { name: /vorgefunden/ }).getByLabel('Nicht bestanden').check()
    await page.getByRole('group', { name: /hinterlassen/ }).getByLabel('Nicht bestanden').check()
    await page.keyboard.press('Control+s')
    await expect(page.locator('#kv-rueckwirkung')).toBeFocused()
    await page.keyboard.type('Zwei Teile nachgemessen, in Ordnung')
    await page.keyboard.press('Control+s')
    await expect(page.getByText('Nicht benutzen.')).toBeVisible()
    await page.getByRole('link', { name: /^Kalibrierung KV-/ }).first().click()
    await page.getByRole('button', { name: 'Stornieren' }).click()
    await page.getByRole('alertdialog').getByRole('textbox').fill('Falsches Gerät')
    await page.getByRole('alertdialog').getByRole('button', { name: 'Stornieren' }).click()
    await expect(page.getByText('Storniert.', { exact: true })).toBeVisible()
    await page.keyboard.press('F3')
    await expect(page.getByRole('heading', { level: 1, name: new RegExp(m.nummer) })).toBeVisible()
    await expect(page.getByText('Nicht benutzen.')).toHaveCount(0)
  })

  test('Etiketten für mehrere aus der Liste, Schalter und Suche in der Adresse', async ({ page, request }) => {
    const serie = kennung()
    await angelegt(`${serie}-1`)
    await angelegt(`${serie}-2`)
    await page.goto('/#/')
    await tcodeFeld(page).fill(`PM05 ${serie}`)
    await tcodeFeld(page).press('Enter')
    await expect(page.getByRole('checkbox', { name: /^Prüfmittel PM-\d+ auswählen$/ })).toHaveCount(2)
    await page.getByRole('button', { name: /^Ungeprüft/ }).click()
    await expect(page).toHaveURL(/zustand=Ungeprueft/)
    await page.getByRole('checkbox', { name: 'Alle dieser Seite auswählen' }).check()
    const adresse = await page.getByRole('link', { name: '2 Etiketten drucken' }).getAttribute('href')
    expect((await (await request.get(adresse ?? '')).body()).subarray(0, 4).toString()).toBe('%PDF')
  })

  test('was während des Sicherns getippt wird, bleibt stehen', async ({ page }) => {
    const m = await angelegt(kennung())
    await page.goto(`/#/pruefmittel/${m.nummer}`)
    const lagerort = page.locator('#pm-standort')
    await lagerort.fill('Messraum')
    let weiter = () => undefined as void
    const halt = new Promise<void>((r) => { weiter = r })
    await page.route(`**${P}/pruefmittel/${m.nummer}`, async (r) => { if (r.request().method() === 'PUT') await halt; await r.continue() })
    await page.keyboard.press('Control+s')
    await lagerort.fill('Messraum, Schublade 3')
    weiter()
    await expect(page.getByText(`Prüfmittel ${m.nummer} gesichert.`)).toBeVisible()
    await expect(lagerort).toHaveValue('Messraum, Schublade 3')
    await page.keyboard.press('Control+s')
    await expect.poll(() => alsAdmin(async (r) => ((await (await r.get(`${P}/pruefmittel/${m.nummer}`)).json()) as { standort: string }).standort)).toBe('Messraum, Schublade 3')
  })
})

test.describe('Werkstatt', () => {
  test.use({ rolle: 'werker' })
  test('gescannt und gesperrt: 2 Klicks, 0 Felder, keine Kosten', async ({ page }) => {
    const m = await angelegt(kennung(), heute())
    await page.goto('/#/')
    await tcodeFeld(page).fill(m.nummer)
    await tcodeFeld(page).press('Enter')
    await expect(page.getByRole('heading', { level: 1, name: new RegExp(m.nummer) })).toBeVisible()
    // Mindestens 15 mm, auch mit Handschuhen zu treffen.
    expect((await page.getByRole('button', { name: 'Sperren', exact: true }).boundingBox())?.height).toBeGreaterThanOrEqual(56)
    const klicks = await klickzaehler(page)
    await page.getByRole('button', { name: 'Sperren', exact: true }).click()
    await page.getByRole('button', { name: 'Heruntergefallen' }).click()
    await expect(page.getByText(`${m.nummer} ist gesperrt.`)).toBeVisible()
    expect(await klicks()).toBe(2)
    await expect(page.getByText('Nicht benutzen.')).toBeVisible()
    await expect(page.locator('main')).not.toContainText('€')
    await expect(page.getByRole('button', { name: 'Frist übersteuern' })).toHaveCount(0)
  })

  // Auf dem schmalen Gerät fehlt das Kopffeld; gescannt wird in die Suche der Liste. Der Scanner schickt Enter, bevor die Treffer da sind.
  test('schmales Gerät: in die Liste gescannt öffnet genau dieses Prüfmittel', async ({ page }) => {
    const m = await angelegt(kennung(), heute())
    await page.setViewportSize({ width: 400, height: 800 })
    await page.goto('/#/pruefmittel')
    await expect(page.getByRole('link', { name: 'PM-00001', exact: true })).toBeVisible()
    await expect(page.locator('#pm-suche')).toBeFocused()
    await page.keyboard.type(m.nummer)
    await page.keyboard.press('Enter')
    await expect(page.getByRole('heading', { level: 1, name: new RegExp(`^${m.nummer} `) })).toBeVisible()
    await expect(page.getByRole('button', { name: 'Sperren', exact: true })).toBeInViewport()
  })
})

test.describe('Meister', () => {
  test.use({ rolle: 'meister' })
  test('überfälliges mit Grund weiter benutzen, höchstens 14 Tage', async ({ page }) => {
    const m = await angelegt(kennung(), '2024-01-15')
    expect(m.faelligAm).toBe('2025-01-31')
    await page.goto(`/#/pruefmittel/${m.nummer}`)
    await expect(page.getByText('Nicht benutzen.')).toBeVisible()
    await page.getByRole('button', { name: 'Frist übersteuern' }).click()
    const dialog = page.getByRole('dialog')
    await dialog.getByRole('button', { name: 'Übersteuern' }).click()
    await expect(dialog.getByRole('alert')).toBeVisible()
    await dialog.getByLabel('Grund').fill('Auftrag muss heute fertig werden')
    await dialog.getByRole('button', { name: 'Übersteuern' }).click()
    await expect(page.getByText(/darf bis .* benutzt werden\.$/)).toBeVisible()
    await expect(page.getByText('Nicht benutzen.')).toHaveCount(0)
  })
})
test('Typ belegt die Vorgaben', async ({ page }) => {
  await page.goto('/#/pruefmittel-anlegen')
  await expect(page.locator('#pm-typ')).toBeEnabled()
  await waehle(page.locator('#pm-typ'), 'MESSSCHIEBER')
  await expect(page.locator('#pm-bezeichnung')).toHaveValue(/^Messschieber/)
})
test('Esc im Dialog „Sperren“ lässt alles stehen', async ({ page }) => {
  await page.goto('/#/pruefmittel/PM-00003')
  await page.getByRole('button', { name: 'Sperren', exact: true }).click()
  await page.keyboard.press('Escape')
  await expect(page.getByRole('dialog')).toHaveCount(0)
  await expect(page.getByText('Nicht benutzen.')).toHaveCount(0)
})
for (const rolle of ['pruefmittel', 'meister', 'werker', 'lesen'] as const) {
  test.describe(`Startseite als ${rolle}`, () => {
    test.use({ rolle })
    test('zeigt die Kachel und passt ohne Scrollen', async ({ page }) => {
      await page.goto('/#/')
      await expect(page.getByRole('button', { name: /^Prüfmittel/ })).toBeInViewport({ ratio: 1 })
      expect(await page.locator('main').evaluate((el) => el.scrollHeight - el.clientHeight)).toBe(0)
    })
  })
}
test.describe('Arbeitsvorbereitung', () => {
  test.use({ rolle: 'av' })
  test('kommt aus der Liste der Betriebsmittel; die Startseite passt ohne Scrollen', async ({ page }) => {
    await page.goto('/#/')
    await expect(page.getByRole('button', { name: /^Betriebsmittel/ })).toBeInViewport({ ratio: 1 })
    expect(await page.locator('main').evaluate((el) => el.scrollHeight - el.clientHeight)).toBe(0)
    await page.goto('/#/betriebsmittel-anzeigen')
    await page.getByRole('link', { name: 'Prüfmittel', exact: true }).click()
    await expect(page.getByRole('heading', { level: 1, name: 'Prüfmittel und Fälligkeit' })).toBeVisible()
  })
})
