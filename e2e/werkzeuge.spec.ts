import type { Page } from '@playwright/test'
import { alsAdmin, expect, mitDatenbank, OHNE_DB, tcodeFeld, test, waehle, funktion } from './fixtures'
import { WERKZEUGANSICHTEN } from './werkzeuge-ansichten'

// Werkzeuge: anlegen, buchen, bestellen, Werkzeugliste, mit gezählten Klicks (Konzept Werkzeuge, Stufe 1). Jeder Test legt eigene an; sie bleiben stehen.
test.beforeEach(async ({ request }) => { test.skip(!(await mitDatenbank(request)), OHNE_DB) })

const W = '/api/werkzeuge'
const kennung = () => `WT${Date.now().toString(36).toUpperCase()}${Math.floor(Math.random() * 90 + 10)}`
interface Teil { nummer: string; version: number; bestandNeu: number; bestellt: number }
const platz = () => alsAdmin(async (r) => ((await (await r.get(`${W}/lagerorte`)).json()) as { id: string; pfad: string; art: string; gesperrt: boolean }[]).find((l) => l.art === 'Fach' && !l.gesperrt) as { id: string; pfad: string })
const angelegt = async (name: string, mehr: object = {}) => {
  const ort = await platz()
  return alsAdmin(async (r) => {
    const res = await r.post(`${W}/komponenten`, { data: { bezeichnung: `Fräser ${name}`, klasse: 'SCHAFTFRAESER', hersteller: 'Muster', bestellnummer: name, packung: 1, merkmale: [{ kuerzel: 'DC', zahl: 12, text: null }], bestand: 5, lagerortId: ort.id, ...mehr } })
    expect(res.ok(), await res.text()).toBe(true)
    return (await res.json()) as Teil
  })
}
const lies = (nummer: string) => alsAdmin(async (r) => (await (await r.get(`${W}/komponenten/${nummer}`)).json()) as Teil)
async function klickzaehler(page: Page) {
  await page.evaluate(() => { const w = window as unknown as { klicks?: number }; if (w.klicks === undefined) window.addEventListener('pointerdown', () => { w.klicks = (w.klicks ?? 0) + 1 }, true); w.klicks = 0 })
  return () => page.evaluate(() => (window as unknown as { klicks: number }).klicks)
}
const kopf = (page: Page, nummer: string) => expect(page.getByRole('heading', { level: 1, name: new RegExp(`^${nummer} `) })).toBeVisible()

test.describe('Werkstatt', () => {
  test.use({ rolle: 'werker' })
  test('schmales Gerät: Fach gescannt, entnommen mit 2 Klicks; zurückgeben mit 2; kein Preis', async ({ page }) => {
    const k = await angelegt(kennung())
    await page.setViewportSize({ width: 400, height: 800 })
    await page.goto('/#/werkzeugbestand')
    await expect(page.getByRole('heading', { level: 1, name: 'Werkzeugbestand' })).toBeVisible()
    await page.keyboard.type(`WK${k.nummer}`)
    await page.keyboard.press('Enter')
    await kopf(page, k.nummer)
    const knopf = page.getByRole('button', { name: 'Entnehmen', exact: true })
    expect((await knopf.boundingBox())?.height).toBeGreaterThanOrEqual(56)
    const klicks = await klickzaehler(page)
    await knopf.click()
    await expect(page.locator('#wz-b-menge')).toBeFocused()
    await page.getByRole('dialog').getByRole('button', { name: 'Entnehmen' }).click()
    await expect(page.getByText('1 Stück entnommen.')).toBeVisible()
    expect(await klicks()).toBe(2)
    expect((await lies(k.nummer)).bestandNeu).toBe(4)

    const zurueck = await klickzaehler(page)
    await page.getByRole('button', { name: 'Zurückgeben', exact: true }).click()
    await page.getByRole('dialog').getByRole('button', { name: 'Zurückgeben' }).click()
    await expect(page.getByText('1 Stück zurückgegeben.')).toBeVisible()
    expect(await zurueck()).toBe(2)
    // Zurück kommt es gebraucht, die neuen werden nicht mehr.
    expect((await lies(k.nummer)).bestandNeu).toBe(4)
    await expect(page.locator('main')).not.toContainText('€')
    expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(0)
  })

  test('im Buchungsfenster ein anderes Fach gescannt: nichts gebucht, das andere Werkzeug geht auf', async ({ page }) => {
    const [a, b] = [await angelegt(kennung()), await angelegt(kennung())]
    await page.goto(`/#/werkzeugbestand-anzeigen/${a.nummer}`)
    await page.getByRole('button', { name: 'Entnehmen', exact: true }).click()
    await expect(page.locator('#wz-b-menge')).toBeFocused()
    await page.keyboard.type(`WK${b.nummer}`)
    await page.keyboard.press('Enter')
    await kopf(page, b.nummer)
    await expect(page.getByRole('dialog')).toHaveCount(0)
    expect([(await lies(a.nummer)).bestandNeu, (await lies(b.nummer)).bestandNeu]).toEqual([5, 5])
  })

  test('vertan: eigene Buchung zurücknehmen stellt den Bestand wieder her', async ({ page }) => {
    const k = await angelegt(kennung())
    await page.goto(`/#/werkzeugbestand-anzeigen/${k.nummer}`)
    await page.getByRole('button', { name: 'Entnehmen', exact: true }).click()
    await page.locator('#wz-b-menge').fill('3')
    await page.keyboard.press('Enter')
    await expect(page.getByText('3 Stück entnommen.')).toBeVisible()
    await page.getByRole('button', { name: /^Entnahme .* zurücknehmen$/ }).click()
    await page.getByRole('alertdialog').getByRole('button', { name: 'Zurücknehmen' }).click()
    await expect(page.getByText('Zurückgenommen.', { exact: true })).toBeVisible()
    await expect(page.getByRole('button', { name: /^Entnahme .* zurücknehmen$/ })).toHaveCount(0)
    expect((await lies(k.nummer)).bestandNeu).toBe(5)
  })
})

test.describe('Werkzeugverwalter', () => {
  test.use({ rolle: 'werkzeug', permissions: ['clipboard-read', 'clipboard-write'], expectedConsoleErrors: [/status of 409 .*\/api\/werkzeuge\//] })
  test('anlegen mit Platz und Bestand: 5 Klicks, 3 Felder; Etikett kommt als PDF', async ({ page, request }) => {
    const nr = kennung()
    await page.goto('/#/werkzeugkomponente-anlegen')
    await expect(page.locator('#wz-klasse')).toBeEnabled()
    const klicks = await klickzaehler(page)
    await page.locator('#wz-klasse').click()
    await page.getByRole('option', { name: 'Schaftfräser', exact: true }).click()
    await expect(page.locator('#wz-bezeichnung')).toHaveValue('Schaftfräser')
    await page.locator('#wz-m-DC').fill('12')
    await page.locator('#wz-bestellnummer').fill(nr)
    await page.locator('#wz-bestand').fill('4')
    await page.locator('#wz-lagerortId').click()
    await page.getByRole('option', { name: /Fach/ }).first().click()
    await page.getByRole('button', { name: /^Sichern/ }).click()
    await expect(page.getByText(/^WK-\d+ Schaftfräser angelegt\.$/)).toBeVisible()
    expect(await klicks()).toBe(5)
    await expect(page.getByText('4 Stück').first()).toBeVisible()
    const adresse = await page.getByRole('link', { name: 'Etikett drucken' }).getAttribute('href')
    expect((await (await request.get(adresse ?? '')).body()).subarray(0, 4).toString()).toBe('%PDF')
  })

  test('zwei Benutzer: der zweite behält seine Eingaben und lädt neu', async ({ page }) => {
    const k = await angelegt(kennung())
    await page.goto(`/#/werkzeugbestand/${k.nummer}`)
    await page.locator('#wz-bemerkung').fill('Meine Notiz')
    await alsAdmin(async (r) => {
      const { bestand: _, ...jetzt } = (await (await r.get(`${W}/komponenten/${k.nummer}`)).json()) as Record<string, unknown>
      const res = await r.put(`${W}/komponenten/${k.nummer}`, { data: { ...jetzt, schneidstoff: 'HSS-E' } })
      expect(res.ok(), await res.text()).toBe(true)
    })
    await page.keyboard.press('Control+s')
    await expect(page.getByText('Nicht gesichert.')).toBeVisible()
    await expect(page.locator('#wz-bemerkung')).toHaveValue('Meine Notiz')
    await page.getByRole('button', { name: 'Neu laden' }).click()
    await expect(page.locator('#wz-schneidstoff')).toHaveValue('HSS-E')
    await expect(page.locator('#wz-bemerkung')).toHaveValue('')
  })

  test('nachbestellen: 2 Klicks je Lieferant, kopiert Bestellnummer und Menge; Einlagern schließt es ab', async ({ page }) => {
    const nr = kennung()
    const k = await angelegt(nr, { lieferant: `Händler ${nr}`, packung: 10, meldebestand: 6, hoechstbestand: 20 })
    await page.goto('/#/werkzeuge-bestellen')
    const karte = page.getByRole('region', { name: `Händler ${nr}` })
    // 20 − 5 = 15, auf volle Packungen 20.
    await expect(karte.getByLabel(`Menge ${k.nummer}`)).toHaveValue('20')
    const klicks = await klickzaehler(page)
    await karte.getByRole('button', { name: 'Für den Shop kopieren' }).click()
    await expect(page.getByText(/^Eine Zeile kopiert/)).toBeVisible()
    expect(await page.evaluate(() => navigator.clipboard.readText())).toBe(`${nr}\t20`)
    await karte.getByRole('button', { name: 'Als bestellt merken' }).click()
    await expect(page.getByText('Ein Werkzeug als bestellt gemerkt.')).toBeVisible()
    expect(await klicks()).toBe(2)
    await expect(karte).toHaveCount(0)
    await page.getByRole('button', { name: 'Schon bestellt' }).click()
    await expect(karte.getByRole('link', { name: new RegExp(k.nummer) })).toBeVisible()

    await page.goto(`/#/werkzeugbestand/${k.nummer}`)
    await page.getByRole('button', { name: 'Einlagern', exact: true }).click()
    await expect(page.locator('#wz-b-menge')).toHaveValue('20')
    await page.keyboard.press('Enter')
    await expect(page.getByText('20 Stück eingelagert.')).toBeVisible()
    expect(await lies(k.nummer)).toMatchObject({ bestandNeu: 25, bestellt: 0 })
  })

  test('eingefügte Tabelle: Fehler auslassen, zweimal eingefügt legt nichts doppelt an', async ({ page }) => {
    const nr = kennung()
    const tabelle = `Klasse\tBezeichnung\tHersteller\tBestellnummer\tDC\nBohrer\tBohrer ${nr}\tMuster\t${nr}-1\t8,5\nBohrer\tBohrer ${nr}\tMuster\t${nr}-2\t1.250\n`
    await page.goto('/#/werkzeugkomponenten-einlesen')
    await page.locator('#we-text').fill(tabelle)
    await page.getByRole('checkbox', { name: 'Zeile mit Fehler auslassen' }).check()
    await page.getByRole('button', { name: 'Eine Komponente anlegen' }).click()
    await expect(page.getByText('Eine Komponente angelegt.')).toBeVisible()
    await page.goto('/#/werkzeugkomponenten-einlesen')
    await page.locator('#we-text').fill(tabelle)
    await expect(page.getByText(/^Gibt es schon: WK-/)).toBeVisible()
    await expect(page.getByRole('button', { name: /anlegen$/ })).toBeDisabled()
  })

  test('eingefügte Tabelle: „Fräser“ einmal beantworten, gilt für alle Zeilen', async ({ page }) => {
    const nr = kennung()
    await page.goto('/#/werkzeugkomponenten-einlesen')
    await page.locator('#we-text').fill(`Klasse\tBezeichnung\tBestellnummer\nFräser\tFräser A ${nr}\t${nr}-1\nFräser\tFräser B ${nr}\t${nr}-2\nWendeplatte\tPlatte ${nr}\t${nr}-3`)
    await expect(page.getByText('Klasse: „Fräser“ kann Schaftfräser oder Planfräser sein. Bitte oben wählen.')).toHaveCount(2)
    await page.getByLabel('Klasse „Fräser“ ist').click()
    // Was gemeint sein kann, steht zuerst.
    await expect(page.getByRole('option').filter({ hasText: /\S/ })).toContainText(['Schaftfräser', 'Planfräser'])
    await page.getByRole('option', { name: 'Planfräser' }).click()
    await page.getByRole('button', { name: '3 Komponenten anlegen' }).click()
    await expect(page.getByText('3 Komponenten angelegt.')).toBeVisible()
  })

  test('Werkzeugliste: anlegen, freigeben, neue Version verwerfen; der Bedarf stimmt', async ({ page }) => {
    const nr = kennung()
    await page.goto('/#/werkzeugliste-anlegen')
    await waehle(page.locator('#wl-arbeitsplatz'), '2201')
    await page.locator('#wl-programm').fill(nr)
    await page.getByLabel('Komplettwerkzeug 1').fill('T-10001')
    await page.getByLabel(/, Zeile 1$/).fill('2,4')
    await page.keyboard.press('Control+s')
    await expect(page.getByText(/^Werkzeugliste WL-\d+ angelegt\.$/)).toBeVisible()
    await page.getByRole('button', { name: 'Freigeben' }).click()
    await expect(page.getByText('Version 1 ist freigegeben.')).toBeVisible()
    // 80 × 2,4 = 192 min; eines hält 60 min: 4 Stück.
    await page.getByLabel('Losgröße').fill('80')
    await expect(page.getByRole('list', { name: 'Bedarf für 80 Stück' })).toContainText('4\u00A0×')
    await page.getByRole('button', { name: 'Ändern (neue Version)' }).click()
    await expect(page.getByText(/^Neue Version in Arbeit/)).toBeVisible()
    await page.getByRole('button', { name: 'Version verwerfen' }).click()
    await page.getByRole('alertdialog').getByRole('button', { name: 'Verwerfen' }).click()
    await expect(page.getByText('Version 2 verworfen.')).toBeVisible()
    await expect(page.getByRole('button', { name: 'Ändern (neue Version)' })).toBeVisible()
  })

  test('Kopffeld kennt die Nummern, und die Startseite führt hin', async ({ page }) => {
    await page.goto('/#/')
    await expect(funktion(page, 'WZ51')).toBeVisible()
    await tcodeFeld(page).fill('T-10001')
    await tcodeFeld(page).press('Enter')
    await kopf(page, 'T-10001')
    await tcodeFeld(page).fill('WL-00001')
    await tcodeFeld(page).press('Enter')
    await kopf(page, 'WL-00001')
  })
})

test.describe('Breiten', () => {
  test.use({ expectedConsoleErrors: [/status of 400 .*\/api\/werkzeuge\//] })
  for (const { titel, open } of WERKZEUGANSICHTEN) {
    for (const width of [400, 800, 1280]) {
      test(`${titel}: bei ${width} px ragt nichts seitlich heraus`, async ({ page }) => {
        await page.setViewportSize({ width, height: width === 1280 ? 800 : 1280 })
        await open(page, 'light')
        await page.waitForLoadState('networkidle')
        expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(0)
      })
    }
  }
  test('bei 400 px wird ein langer Name umbrochen, nichts ist abgeschnitten', async ({ page }) => {
    const lang = `Hochleistungsvollhartmetallschaftfräserungekürzt ${Date.now()}`
    const nummer = await alsAdmin(async (r) => {
      const res = await r.post('/api/werkzeuge/komponenten', { data: { bezeichnung: lang, klasse: 'SCHAFTFRAESER', hersteller: 'Werkzeugmanufaktur Musterstadt', bestellnummer: `LANG${Date.now()}ABCDEFGHIJKLMNOPQRSTUVWXYZ`, packung: 1, merkmale: [{ kuerzel: 'DC', zahl: 12, text: null }] } })
      expect(res.ok(), await res.text()).toBe(true)
      return ((await res.json()) as { nummer: string }).nummer
    })
    await page.setViewportSize({ width: 400, height: 1280 })
    // Der Rand schneidet ab, die Seite selbst wird dabei nicht breiter: Darum zählt der rechte Rand des Textes.
    const zuBreit = (wo: string) => page.locator(wo).evaluateAll((alle) => alle.filter((e) => { const r = document.createRange(); r.selectNodeContents(e); return r.getBoundingClientRect().right > window.innerWidth }).map((e) => e.textContent))
    await page.goto(`/#/werkzeugbestand-anzeigen/${nummer}`)
    await expect(page.getByRole('heading', { level: 1 })).toContainText(lang)
    await expect(page.getByRole('heading', { name: 'Angaben' })).toBeVisible()
    expect(await zuBreit('h1, dd')).toEqual([])
    await page.goto('/#/werkzeugbestand?suche=gibtesnicht')
    await expect(page.getByText('Kein Werkzeug passt zu Suche und Filter.')).toBeVisible()
    expect(await zuBreit('td')).toEqual([])
  })
})
