import type { APIRequestContext, Page } from '@playwright/test'
import { aktion, anfrageLoeschen, anfragePerApi, AN, kalkuliere, leseMappe, type Mappe } from './anfrage-ansichten'
import { authDatei } from './anmeldung-zustand'
import { bestaetige, expect, KA, listenzeilen, mitDatenbank, OHNE_DB, test, testnummer, waehle } from './fixtures'
import { datei } from './zeichnungsdateien'

// Schnellkalkulation (KA22, eine Position), Preise für Fremdleistungen (KA12) und Arbeitsgangfolgen (KA14) gegen den Host mit Datenbank, Demomandant 900.
// Die Preise sind mit den erfundenen Demopreisen von Hand gerechnet; die Rechnung steht daneben.
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

const F = `${KA}/fremdleistungen`
const DREI = [['01', 'B', 'Passbuchse Ø40 × 25', 'C45', '0,150 kg', 'brüniert'], ['02', 'A', 'Passbuchse Ø44 × 25', 'C45', '0,160 kg', ''], ['03', 'A', 'Halteplatte 120 × 80 × 15', 'EN AW-6082', '0,64 kg', '']] as const

/** Anfrage mit Oberfläche laut Zeichnung, was `anfragePerApi` nicht kennt. */
async function anfrageMitOberflaeche(request: APIRequestContext, kennung: string, teile: readonly (readonly string[])[] = DREI): Promise<Mappe> {
  const zeilen = teile.map(([nr, index, bezeichnung, werkstoff, gewicht, oberflaeche]) => ({ zeichnungsnummer: `${kennung}-${nr}`, index, bezeichnung, werkstoff, gewicht, oberflaeche }))
  const r = await request.post(AN, { data: { kopf: { kunde: `Demokunde ${kennung}`, staffelmengen: [10, 50, 200], hauptmenge: 50 }, zeilen } })
  expect(r.status(), await r.text()).toBe(201)
  return ((await r.json()) as { anfrage: Mappe }).anfrage
}
const liste = (page: Page, m: Mappe) => page.getByRole('navigation', { name: `Positionen der Anfrage ${m.nummer}` })
const te = (page: Page, nr: string) => page.getByRole('textbox', { name: `Stückzeit ${nr}` })
const preis = (page: Page, menge: string) => page.getByRole('group', { name: menge, exact: true })
const bereit = (page: Page) => expect(page.getByRole('region', { name: 'Arbeitsgänge' }).getByRole('button', { name: 'Übernehmen' })).toBeEnabled()

test.describe('als Kalkulator', () => {
  test.use({ rolle: 'kalkulator', expectedConsoleErrors: [/status of 409/] })

  test('Fünf Teile nur mit der Tastatur: F7, Zeiten, Strg+Enter; Preise live, nichts geht verloren', async ({ page, request }, info) => {
    const m = await anfrageMitOberflaeche(request, testnummer(info), [...DREI, ['04', 'A', 'Lagerbolzen Ø30 × 140', '42CrMo4', '0,777 kg', ''], ['05', 'A', 'Halteplatte 60 × 40 × 10', 'EN AW-6082', '0,06 kg', '']])
    try {
      await page.goto(`/#/anfragen/${m.nummer}`)
      await expect(page.locator('tr[data-position="5"]')).toBeVisible()
      await page.keyboard.press('F8')
      for (const [nr, zeiten] of [[1, ['1,8', '0,3']], [2, ['2', '0,3']], [3, ['5', '2,5', '1']], [4, ['4,2', '0,4']], [5, ['3', '2', '0,5']]] as const) {
        await expect(liste(page, m).locator('[aria-current="page"]')).toContainText(`-0${nr}`)
        await bereit(page)
        await page.keyboard.press('F7')
        await expect(te(page, '0010')).toBeFocused()
        for (const [i, z] of zeiten.entries()) {
          if (i > 0) await page.keyboard.press('Enter')
          await page.keyboard.type(z)
        }
        if (nr === 1) {
          // 2101: (40 + 50 × 1,8) / 60 × 88 = 190,6667; 3301: 50 × 0,3 / 60 × 58 = 14,50; × 1,15 × 1,12 / 0,98 / 50 = 5,3928
          await expect(preis(page, '50 Stk')).toContainText('5,39')
          // 200 Stk: (586,6667 + 58) × 1,314286 / 200 = 4,2364
          await expect(preis(page, '200 Stk')).toContainText('4,24')
        }
        await page.keyboard.press('Control+Enter')
      }
      await expect(page).toHaveURL(new RegExp(`#/anfragen/${m.nummer}$`))
      const danach = await leseMappe(request, m.nummer)
      expect(danach.positionen.map((p) => p.status)).toEqual(['Kalkuliert', 'Kalkuliert', 'Kalkuliert', 'Kalkuliert', 'Kalkuliert'])
      const zeiten = await Promise.all(danach.positionen.map(async (p) => ((await (await request.get(`${KA}/${(await listenzeilen<{ id: string }>(request, `${KA}?nummer=${p.kalkulation}`))[0]?.id}`)).json()) as { auftrag: { arbeitsgaenge: { stueckzeitMin: number }[] } }).auftrag.arbeitsgaenge.map((a) => a.stueckzeitMin)))
      expect(zeiten).toEqual([[1.8, 0.3], [2, 0.3], [5, 2.5, 1], [4.2, 0.4], [3, 2, 0.5]])
      await expect(page.locator('tr[data-position="1"]')).toContainText('5,39')
      await expect(page.locator('tr[data-position="1"]')).toContainText('Zeiten geschätzt')
    } finally {
      await anfrageLoeschen(request, m.nummer)
    }
  })

  test('Oberfläche der Zeichnung bringt den Fremdarbeitsgang mit Preis; von Hand geändert löst er sich von KA12', async ({ page, request }, info) => {
    const m = await anfrageMitOberflaeche(request, testnummer(info))
    try {
      await page.goto(`/#/anfragen/${m.nummer}/1`)
      await bereit(page)
      await page.keyboard.press('F7')
      const hinweis = page.getByText('Laut Zeichnung „brüniert“.')
      await expect(hinweis).toBeVisible()
      await page.getByRole('button', { name: 'Brünieren hinzufügen' }).click()
      await expect(hinweis).toHaveCount(0)
      // 50 × 0,15 kg = 7,5 kg × 2,40 € = 18,00 € < 45,00 € Mindestpreis; + 20,00 € Transport = 65,00 €
      await expect(page.getByText('Einziger gültiger Preis: Demo Galvanik Nord, 65,00 € je Los bei 50 Stk, Mindestpreis greift.')).toBeVisible()
      await expect(page.getByRole('combobox', { name: 'Lieferant 0030' })).toHaveValue('Demo Galvanik Nord')
      await expect(page.getByText(/Preis aus KA12, Stand/)).toBeVisible()
      await page.keyboard.press('Control+s')
      await expect(page.getByText(/Kalkulation \d+ angelegt\./)).toBeVisible()
      await expect(page.getByText(/Preis aus KA12, Stand/)).toBeVisible()

      await page.getByRole('textbox', { name: 'Mindestpreis 0030' }).fill('100')
      await expect(page.getByText('Preis von Hand')).toBeVisible()
      await page.getByRole('button', { name: 'Anderer Preis 0030' }).click()
      await page.getByRole('menuitem', { name: /Demo Galvanik Nord/ }).click()
      await expect(page.getByRole('textbox', { name: 'Mindestpreis 0030' })).toHaveValue('45')
    } finally {
      await anfrageLoeschen(request, m.nummer)
    }
  })

  test('Geänderter Preis in KA12: Stand von damals bleibt, bis ihn jemand übernimmt', async ({ page, request }, info) => {
    const kennung = testnummer(info)
    const art = ((await (await request.post(F, { data: { bezeichnung: `E2E ${kennung}`, suchbegriffe: [] } })).json()) as { kennung: string }).kennung
    const lege = async (preisEuro: number, p?: { id: string; version: number }) => {
      const e = { basis: 'Pauschal', staffel: [{ abMenge: 0, preisEuro }], lieferant: 'E2E Lieferant' }
      const r = await (p ? request.put(`${F}/preise/${p.id}`, { data: { ...e, version: p.version } }) : request.post(`${F}/${art}/preise`, { data: e }))
      return ((await r.json()) as { preise: { id: string; version: number }[] }).preise[0]
    }
    let k: { id: string; nummer: number } | undefined
    try {
      const p = await lege(100)
      const v = (await (await request.post(`${F}/vorschlag`, { data: { art, losgroesse: 10 } })).json()) as { angebote: { fremd: unknown }[] }
      k = (await (await request.post(KA, { data: { bezeichnung: `E2E ${kennung}`, losgroesse: 10, materialeinzelkostenJeStueck: 0, saetze: [], einmalkosten: [], teil: { ohneArtikel: true }, arbeitsgaenge: [{ nummer: '0010', bezeichnung: 'Außer Haus', ruestzeitMin: 0, stueckzeitMin: 0, maschinensatzEuro: 0, fremd: v.angebote[0]?.fremd }] } })).json()) as { id: string; nummer: number }
      await lege(150, p)
      await page.goto(`/#/kalkulationen/${k.nummer}`)
      await expect(page.getByText(`Arbeitsgang 0010: Der Preis für E2E ${kennung} hat sich in KA12 geändert. Gerechnet wird mit dem Stand von damals.`)).toBeVisible()
      // 100 € × 1,10 × 1,15 × 1,12 / 0,98 / 10 = 14,457 €; mit 150 € 21,686 €
      const vk = page.getByRole('group', { name: /^Verkaufspreis je / })
      await expect(vk).toContainText('14,46')
      await page.getByRole('button', { name: 'Heutige Preise übernehmen' }).click()
      await expect(vk).toContainText('21,69')
      await expect(page.getByText('Preis für Fremdleistung prüfen.')).toHaveCount(0)
      await page.keyboard.press('Control+s')
      await expect(page.getByText(`Kalkulation ${k.nummer} gesichert.`)).toBeVisible()
    } finally {
      if (k) await request.delete(`${KA}/${k.id}`)
      await request.delete(`${F}/${art}`)
    }
  })

  test('Ähnlichteil kopieren mit Gründen, zurücknehmen, als Folge anlegen und übernehmen', async ({ page, request }, info) => {
    const kennung = testnummer(info)
    const m = await anfrageMitOberflaeche(request, kennung)
    let folge: string | undefined
    try {
      await kalkuliere(request, m, 1)
      await page.goto(`/#/anfragen/${m.nummer}/2`)
      const eintrag = page.getByRole('list', { name: 'Ähnlichteile' }).getByRole('listitem').filter({ hasText: `${kennung}-01` })
      await expect(eintrag).toContainText('diese Anfrage, Pos. 1')
      await expect(eintrag).toContainText('von 100: gleiches Verfahren, Werkstoff')
      await eintrag.getByRole('button', { name: /kopieren/ }).click()
      await expect(te(page, '0010')).toHaveValue('2,5')
      await expect(page.getByText('geschätzt', { exact: true })).toBeVisible()
      await page.getByRole('button', { name: 'Zurücknehmen' }).click()
      await expect(te(page, '0010')).toHaveValue('')

      await page.keyboard.press('F7')
      await te(page, '0010').fill('7')
      await page.getByRole('button', { name: 'Als Folge anlegen …' }).click()
      await page.getByRole('textbox', { name: 'Bezeichnung' }).last().fill(`E2E ${kennung}`)
      await page.keyboard.press('Enter')
      await expect(page.getByText(`Arbeitsgangfolge „E2E ${kennung}“ angelegt.`)).toBeVisible()
      folge = `E2E ${kennung}`
      // Belegte Zeilen ersetzt F7 nur nach Rückfrage.
      await te(page, '0010').fill('9')
      await page.keyboard.press('F7')
      await bestaetige(page, 'Arbeitsgänge ersetzen?', 'Ersetzen')
      await expect(te(page, '0010')).toHaveValue('7')
    } finally {
      const { folgen } = (await (await request.get(`${KA}/arbeitsgangfolgen`)).json()) as { folgen: { id: string; bezeichnung: string }[] }
      for (const f of folgen.filter((x) => x.bezeichnung === folge)) await request.delete(`${KA}/arbeitsgangfolgen/${f.id}`)
      await anfrageLoeschen(request, m.nummer)
    }
  })

  test('Kopie nimmt Werkstoff und Maße der Position; ein anderer Werkstoff geht nur mit Grund in die Freigabe', async ({ page, request }, info) => {
    const m = await anfrageMitOberflaeche(request, testnummer(info), [['01', 'A', 'Welle abgesetzt Ø58 × 180', 'C45', '3,7 kg', ''], ['02', 'A', 'Welle abgesetzt Ø50 × 140', '42CrMo4', '2,1 kg', '']])
    try {
      const vorlage = m.positionen[0]!
      const fremd = { bezeichnung: 'C45 rund 60', art: 'Zuschnitt', werkstoff: '1.0503', form: 'StangeRund', mass1: 60, laenge: 183, dichteGcm3: 7.85, einheit: 'KG', preisEuro: 1.35, preisherkunft: 'Materialpreis' }
      const r = await request.post(`${KA}?anfrageposition=${vorlage.id}`, { data: { bezeichnung: vorlage.bezeichnung, losgroesse: 50, materialeinzelkostenJeStueck: 0, arbeitsgaenge: [{ nummer: '0010', bezeichnung: 'Drehen', arbeitsplatz: '2101', ruestzeitMin: 30, stueckzeitMin: 4, maschinensatzEuro: 0 }], einmalkosten: [], saetze: [], materialpositionen: [fremd], teil: { artikel: vorlage.artikel, index: vorlage.index } } })
      expect(r.status(), await r.text()).toBe(201)

      await page.goto(`/#/anfragen/${m.nummer}/2`)
      await page.getByRole('list', { name: 'Ähnlichteile' }).getByRole('listitem').filter({ hasText: 'Pos. 1' }).getByRole('button', { name: /kopieren/ }).click()
      const meldung = page.getByRole('status').filter({ hasText: 'kopiert.' })
      await expect(meldung).toContainText('Werkstoff ist 42CrMo4 (1.7225) wie beim Teil, nicht 1.0503')
      await expect(meldung).toContainText('Zuschnitt 50 × 140 ist das Maß des Teils ohne Aufmaß')
      // 42CrMo4 hat in den Demodaten keinen Materialpreis: Der fremde bleibt draußen, der eigene ist einzutragen.
      await expect(meldung).toContainText('ohne Materialpreis, Preis eintragen')
      await page.getByRole('textbox', { name: 'Preis, Material 1' }).fill('1,90')
      await page.keyboard.press('Control+s')
      await expect(page.getByText(/^Kalkulation \d+ angelegt\./)).toBeVisible()
      const lies = async (position: number) => {
        const nummer = (await leseMappe(request, m.nummer)).positionen[position - 1]!.kalkulation
        const id = (await listenzeilen<{ id: string }>(request, `${KA}?nummer=${nummer}`))[0]!.id
        return (await (await request.get(`${KA}/${id}`)).json()) as { id: string; version: number; auftrag: { materialpositionen: { werkstoff: string; mass1: number; laenge: number }[] }; fassung: { status: string } }
      }
      const kopie = await lies(2)
      expect(kopie.auftrag.materialpositionen).toEqual([expect.objectContaining({ werkstoff: '1.7225', mass1: 50, laenge: 140 })])

      // Von außen auf den fremden Werkstoff gestellt: Die Freigabe warnt und fragt nach dem Grund.
      const falsch = await request.put(`${KA}/${kopie.id}`, { data: { version: kopie.version, auftrag: { ...kopie.auftrag, materialpositionen: [fremd] } } })
      expect(falsch.status(), await falsch.text()).toBe(200)
      await page.reload()
      await page.getByRole('button', { name: 'Freigeben', exact: true }).click()
      const frage = page.getByRole('alertdialog', { name: /freigeben\?$/ })
      await expect(frage).toContainText('Vor der Freigabe prüfen')
      await expect(frage).toContainText(/Kalkuliert ist .*1\.0503.*verlangt 42CrMo4 \(1\.7225\)/)
      await frage.getByRole('button', { name: 'Trotzdem freigeben' }).click()
      await expect(frage.getByText('Grund fehlt.')).toBeVisible()
      await frage.getByRole('textbox', { name: 'Grund' }).fill('mit dem Kunden abgestimmt')
      await page.keyboard.press('Enter')
      await expect(page.getByText(/^Kalkulation \d+\/1 freigegeben\./)).toBeVisible()
      expect(await (await request.get(`${KA}/${kopie.id}/aenderungen`)).text()).toContain('mit dem Kunden abgestimmt')
    } finally {
      await anfrageLoeschen(request, m.nummer)
    }
  })

  test('Blättern mit Alt+Pfeil fragt bei Ungesichertem; Zeichnung mit F9, Wahl bleibt beim Blättern', async ({ page, request }, info) => {
    const m = await anfrageMitOberflaeche(request, testnummer(info))
    try {
      const pdf = await datei('02-lagerbolzen.pdf')
      const p = m.positionen[0]
      const r = await request.post('/api/dms/dokumente', { data: { modul: 'material', objektart: 'Artikelindex', schluessel: `${p?.artikel}/${p?.index}`, dateiname: 'blatt.pdf', bloecke: [pdf.buffer.toString('base64')] } })
      expect(r.status(), await r.text()).toBe(201)
      // Das Bild rechnet der Leseprozess, den es nicht auf jedem Rechner gibt: Hier geht es um die Ansicht.
      const png = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==', 'base64')
      await page.route('**/seite/*', (x) => (x.request().url().endsWith('/seite/1') ? x.fulfill({ contentType: 'image/png', body: png }) : x.fulfill({ status: 200, contentType: 'image/png', body: 'kein Bild' })))
      await page.goto(`/#/anfragen/${m.nummer}/1`)
      const blatt = page.getByRole('complementary', { name: 'Zeichnung Index B' })
      await expect(blatt.getByRole('img', { name: 'Zeichnung blatt.pdf, Seite 1' })).toBeVisible()
      await blatt.getByRole('button', { name: 'Nächste Seite' }).click()
      // Seite 2 gibt es nicht: zurück auf Seite 1, weiter geht es nicht mehr.
      await expect(blatt.getByRole('button', { name: 'Nächste Seite' })).toBeDisabled()
      await expect(blatt.getByText('Seite 1', { exact: true })).toBeVisible()

      await page.getByRole('textbox', { name: 'Material je Stück' }).fill('3')
      await page.keyboard.press('Alt+ArrowDown')
      const frage = page.getByRole('alertdialog')
      await expect(frage).toBeVisible()
      await page.keyboard.press('Escape')
      await expect(page.getByRole('textbox', { name: 'Material je Stück' })).toHaveValue('3')
      await page.getByRole('textbox', { name: 'Material je Stück' }).fill('')
      await page.keyboard.press('Alt+ArrowDown')
      await expect(liste(page, m).locator('[aria-current="page"]')).toContainText('-02')
      await expect(page.getByText('Zu Index A ist keine Zeichnung abgelegt.')).toBeVisible()
      await page.keyboard.press('F9')
      await expect(page.getByRole('complementary', { name: /^Zeichnung/ })).toHaveCount(0)
      // Die Position fragt zuletzt nach den Dokumenten ihres Teils. Erst danach wird aufgeräumt, sonst antwortet das gelöschte Objekt mit 404.
      const dokumente = page.waitForResponse((a) => a.url().includes(`objektart=Artikelindex&schluessel=${p?.artikel}`))
      await page.keyboard.press('Alt+ArrowUp')
      await expect(liste(page, m).locator('[aria-current="page"]')).toContainText('-01')
      await expect(blatt).toHaveCount(0)
      expect((await dokumente).status()).toBe(200)
    } finally {
      await anfrageLoeschen(request, m.nummer)
    }
  })

  test('Auswählen und Zuweisen mit der Tastatur; Sammeländerung mit Vorschau lässt fremde Positionen stehen', async ({ page, request, playwright, baseURL }, info) => {
    const m = await anfrageMitOberflaeche(request, testnummer(info))
    const av = await playwright.request.newContext({ baseURL, storageState: authDatei('av'), extraHTTPHeaders: { 'X-TW-Anfrage': '1' } })
    try {
      await kalkuliere(request, m, 1)
      await page.goto(`/#/anfragen/${m.nummer}`)
      const kaestchen = (nr: number) => page.getByRole('checkbox', { name: `Position ${nr} auswählen` })
      await expect(kaestchen(3)).toBeVisible()
      await page.keyboard.press('Control+b')
      await expect(kaestchen(1)).toBeFocused()
      await page.keyboard.press('ArrowDown')
      await page.keyboard.press('Shift+ArrowDown')
      await expect(page.getByText('2 Positionen gewählt')).toBeVisible()
      await page.keyboard.press('Shift+ArrowUp')
      await expect(page.getByText('1 Position gewählt')).toBeVisible()
      await page.keyboard.press('Shift+ArrowDown')
      await page.keyboard.press('Control+b')
      await expect(page.getByRole('combobox', { name: 'Bearbeiter zuweisen' })).toBeFocused()
      await page.keyboard.type('Arbeitsvor')
      await page.keyboard.press('Enter')
      for (const nr of [2, 3]) await expect(page.locator(`tr[data-position="${nr}"]`)).toContainText('Demo Arbeitsvorbereitung')

      await kaestchen(1).focus()
      await page.keyboard.press('Control+a')
      await page.getByRole('button', { name: 'Mengen, Schema, Preisstand ändern …' }).click()
      const dialog = page.getByRole('dialog', { name: '3 Positionen ändern' })
      await dialog.getByRole('textbox', { name: 'Mengen' }).fill('25 100 400')
      await dialog.getByRole('textbox', { name: 'Preis in der Liste bei' }).fill('100')
      await page.keyboard.press('Enter')
      // Pos. 1: Material 1,20 × 1,08, Drehen (30 + n × 2,5) × 83 €/h: 50 Stk 64,80 + 214,42 = 279,22 € → 7,34 €, 100 Stk 129,60 + 387,33 = 516,93 € → 6,79 €; Vorrichtung separat.
      await expect(dialog.getByRole('row', { name: /-01/ })).toContainText('7,34 € bei 50')
      await expect(dialog.getByRole('row', { name: /-01/ })).toContainText('6,79 € bei 100')
      await expect(dialog.getByRole('row', { name: /-02/ })).toContainText('Demo Arbeitsvorbereitung bearbeitet sie.')
      await expect(dialog.getByRole('status')).toHaveText('Eine Position ändert sich, 2 bleiben.')

      // Inzwischen ändert jemand die Position: nichts wird still überschrieben.
      await aktion(av, m, 'Uebernehmen', 1)
      await dialog.getByRole('button', { name: 'Ändern' }).click()
      await expect(dialog.getByRole('alert')).toContainText('hat gerade jemand anderes geändert')
      await aktion(request, m, 'Uebernehmen', 1)
      await dialog.getByRole('button', { name: 'Abbrechen' }).click()
      await page.reload()
      await kaestchen(1).check()
      await page.getByRole('button', { name: 'Mengen, Schema, Preisstand ändern …' }).click()
      const einzeln = page.getByRole('dialog', { name: 'Position 1 ändern' })
      await einzeln.getByRole('textbox', { name: 'Mengen' }).fill('25 100 400')
      await einzeln.getByRole('textbox', { name: 'Preis in der Liste bei' }).fill('100')
      await page.keyboard.press('Enter')
      await expect(einzeln.getByRole('status')).toHaveText('Eine Position ändert sich.')
      await page.keyboard.press('Enter')
      await expect(page.getByText('Eine Position geändert.')).toBeVisible()
      await expect(page.locator('tr[data-position="1"]')).toContainText('6,79')
    } finally {
      await av.dispose()
      await aktion(request, m, 'Uebernehmen', 2).catch(() => undefined)
      await anfrageLoeschen(request, m.nummer)
    }
  })

  test('KA12: Fremdleistung anlegen, Preis mit Staffel sichern, ändern, löschen', async ({ page, request }, info) => {
    const name = `E2E Beizen ${testnummer(info)}`
    try {
      await page.goto('/#/t/KA12')
      await expect(page.getByRole('button', { name: /^Verzinken/ })).toBeVisible()
      await page.getByRole('button', { name: 'Fremdleistung anlegen' }).click()
      await page.getByRole('textbox', { name: 'Bezeichnung' }).last().fill(name)
      await page.keyboard.press('Enter')
      await expect(page.getByRole('region', { name })).toBeVisible()
      await page.keyboard.press('Insert')
      const dialog = page.getByRole('dialog', { name: `Preis für ${name}` })
      await dialog.getByRole('combobox', { name: 'Lieferant' }).fill('E2E Beizerei')
      await page.keyboard.press('Escape')
      await waehle(dialog.getByRole('combobox', { name: 'Abrechnung' }), 'JeKg')
      await dialog.getByRole('textbox', { name: 'Preis Staffel 1' }).fill('1,1')
      await dialog.getByRole('button', { name: 'Stufe hinzufügen' }).click()
      await dialog.getByRole('textbox', { name: 'Staffel 2 ab kg' }).fill('50')
      await dialog.getByRole('button', { name: 'Sichern' }).click()
      await expect(dialog.getByText('Jede Stufe braucht Menge und Preis.')).toBeVisible()
      await dialog.getByRole('textbox', { name: 'Preis Staffel 2' }).fill('0,9')
      await dialog.getByRole('textbox', { name: 'Mindestpreis' }).fill('40')
      await dialog.getByRole('button', { name: 'Sichern' }).click()
      const zeile = page.getByRole('table', { name: 'Preise' }).getByRole('row').filter({ hasText: 'E2E Beizerei' })
      await expect(zeile).toContainText('ab 50 kg: 0,90 €')
      await zeile.getByRole('button', { name: 'Preis E2E Beizerei löschen' }).click()
      await bestaetige(page, 'Preis löschen?')
      await expect(zeile).toHaveCount(0)
      await page.getByRole('region', { name }).getByRole('button', { name: 'Löschen' }).click()
      await bestaetige(page, `${name} löschen?`)
      await expect(page.getByText(`${name} gelöscht.`)).toBeVisible()
    } finally {
      for (const a of ((await (await request.get(F)).json()) as { kennung: string; bezeichnung: string }[]).filter((x) => x.bezeichnung === name)) await request.delete(`${F}/${a.kennung}`)
    }
  })

  test('KA14: Folge anlegen und ändern; zwei Bearbeiter überschreiben sich nicht', async ({ page, request }, info) => {
    const name = `E2E Folge ${testnummer(info)}`
    const suche = async () => ((await (await request.get(`${KA}/arbeitsgangfolgen`)).json()) as { folgen: { id: string; version: number; bezeichnung: string; verfahren: string | null; zeilen: unknown[] }[] }).folgen.find((f) => f.bezeichnung === name)
    try {
      await page.goto('/#/t/KA14')
      await expect(page.getByRole('button', { name: /^Drehteil von der Stange/ })).toBeVisible()
      await page.getByRole('button', { name: 'Folge anlegen' }).click()
      await page.getByRole('textbox', { name: 'Bezeichnung', exact: true }).fill(name)
      await page.getByRole('table', { name: 'Arbeitsgänge' }).locator('[data-spalte~="platz"]').first().fill('2101')
      await expect(page.getByRole('textbox', { name: 'Bezeichnung 0010' })).toHaveValue('Drehen CNC')
      await te(page, '0010').fill('2,5')
      // Folgen tragen keine Sätze.
      await expect(page.getByText('Maschine €/h')).toHaveCount(0)
      await page.keyboard.press('Control+s')
      await expect(page.getByText(`„${name}“ gesichert.`)).toBeVisible()
      const f = await suche()
      expect(f?.zeilen).toMatchObject([{ arbeitsplatz: '2101', stueckzeitMin: 2.5 }])
      await request.put(`${KA}/arbeitsgangfolgen/${f?.id}`, { data: { version: f?.version, folge: { bezeichnung: name, verfahren: 'drehteil', zeilen: f?.zeilen } } })
      await te(page, '0010').fill('9')
      await page.keyboard.press('Control+s')
      await expect(page.getByText('Nicht gesichert.')).toBeVisible()
      await page.getByRole('button', { name: 'Neu laden' }).click()
      await expect(te(page, '0010')).toHaveValue('2,5')
    } finally {
      const f = await suche()
      if (f) await request.delete(`${KA}/arbeitsgangfolgen/${f.id}`)
    }
  })

  test('Vor der Freigabe steht, wie viel geschätzt ist', async ({ page, request }, info) => {
    const m = await anfragePerApi(request, testnummer(info), {}, [['01', 'A', 'Passbuchse', 'C45', '0,1 kg']])
    try {
      await kalkuliere(request, m, 1)
      await page.goto(`/#/anfragen/${m.nummer}/1`)
      await page.getByRole('button', { name: 'Freigeben' }).click()
      await expect(page.getByRole('alertdialog')).toContainText('Zeit geschätzt')
      await page.keyboard.press('Escape')
      // Die Zeichnungen der Position laden noch; nach dem Aufräumen gäbe es sie nicht mehr (404).
      await page.waitForLoadState('networkidle')
    } finally {
      await anfrageLoeschen(request, m.nummer)
    }
  })

  for (const [breite, blatt] of [[1024, true], [1280, true], [1280, false], [1366, true], [1366, false], [1707, true]] as const) {
    test(`kein Überlauf, Bezeichnung lesbar bei ${breite} px ${blatt ? 'mit' : 'ohne'} Zeichnung`, async ({ page, request }, info) => {
      const m = await anfrageMitOberflaeche(request, testnummer(info))
      try {
        await page.setViewportSize({ width: breite, height: 800 })
        await page.addInitScript((x) => window.localStorage.setItem('tw-erp.zeichnung-daneben', x), blatt ? 'an' : 'aus')
        await page.goto(`/#/anfragen/${m.nummer}/1`)
        await bereit(page)
        await page.keyboard.press('F7')
        await expect(te(page, '0010')).toBeFocused()
        expect(await page.evaluate(() => { const x = document.querySelector('.tw-main') ?? document.documentElement; return x.scrollWidth - x.clientWidth })).toBeLessThanOrEqual(0)
        expect((await page.getByRole('textbox', { name: 'Bezeichnung 0010' }).boundingBox())?.width).toBeGreaterThanOrEqual(90)
        // „Entgraten“ steht in einer Zeile, nicht in drei.
        await expect(page.getByRole('textbox', { name: 'Bezeichnung 0020' })).toHaveValue('Entgraten')
        expect((await page.getByRole('textbox', { name: 'Bezeichnung 0020' }).boundingBox())?.height).toBeLessThanOrEqual(32)
        // Wie oben: Die Zeichnungen laden noch.
        await page.waitForLoadState('networkidle')
      } finally {
        await anfrageLoeschen(request, m.nummer)
      }
    })
  }
})

test.describe('als Arbeitsvorbereitung', () => {
  test.use({ rolle: 'av' })

  test('KA12 nur lesen, KA14 pflegen, kein Schemawechsel in der Sammeländerung', async ({ page, request }, info) => {
    await page.goto('/#/kalkulation')
    await expect(page.getByRole('link', { name: 'Arbeitsgangfolgen' })).toBeVisible()
    await page.getByRole('link', { name: 'Preise Fremdleistungen' }).click()
    await expect(page.getByRole('table', { name: 'Preise' }).getByRole('row')).toHaveCount(2)
    await expect(page.getByRole('button', { name: /Preis hinzufügen|Sichern|Ändern/ })).toHaveCount(0)
    await expect(page.getByRole('textbox', { name: 'Bezeichnung' })).toBeDisabled()
    await page.goto('/#/arbeitsgangfolgen')
    await expect(page.getByRole('button', { name: 'Folge anlegen' })).toBeVisible()
    const m = await anfragePerApi(request, testnummer(info), {}, [['01', 'A', 'Passbuchse', 'C45', '0,1 kg']])
    try {
      await page.goto(`/#/anfragen/${m.nummer}`)
      await page.getByRole('checkbox', { name: 'Position 1 auswählen' }).check()
      await page.getByRole('button', { name: 'Mengen, Schema, Preisstand ändern …' }).click()
      await expect(page.getByRole('dialog').getByRole('textbox', { name: 'Mengen' })).toBeFocused()
      await expect(page.getByRole('dialog').getByRole('combobox', { name: 'Kalkulationsschema' })).toHaveCount(0)
    } finally {
      await anfrageLoeschen(request, m.nummer)
    }
  })
})

test.describe('als Vertrieb', () => {
  test.use({ rolle: 'vertrieb' })

  test('KA12 ist gesperrt, Folgen sind lesbar', async ({ page }) => {
    await page.goto('/#/fremdleistungen')
    await expect(page.getByText('kalkulation.fremdleistung.sehen')).toBeVisible()
    await page.goto('/#/arbeitsgangfolgen')
    await expect(page.getByRole('button', { name: /^Drehteil von der Stange/ })).toBeVisible()
    await expect(page.getByRole('button', { name: 'Folge anlegen' })).toHaveCount(0)
  })
})
