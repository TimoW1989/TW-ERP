import type { Page } from '@playwright/test'
import { artikelLoeschen, bisAngaben, expect, mitDatenbank, OHNE_DB, openLaunchpad, tcodeFeld, test, testnummer, waehle, waehleVorlage, waehleWerkstoff, weiter } from './fixtures'

// Geführte Artikelanlage (Paket N3) gegen den Host mit Datenbank, Demomandant 900: jede Artikelart einmal bis zur vergebenen
// Nummer, zwei Durchläufe nur mit der Tastatur, Wechsel und Kopie, Freigabe eines Vorartikels. Angelegtes wird gelöscht.
const MAT = '/api/material'

test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

const schritt = (page: Page) => page.locator('.tw-schritte [aria-current="step"]')
const vorschau = (page: Page) => page.getByRole('table', { name: 'Artikel (Vorschau)' })
/** Nach dem Anlegen trägt die Überschrift die Nummer. */
async function angelegt(page: Page, ziffer: string): Promise<string> {
  const titel = page.getByRole('heading', { level: 1, name: new RegExp(`^${ziffer}\\d{7} `) })
  await expect(titel).toBeVisible()
  const nummer = /^\d{8}/.exec(await titel.innerText())?.[0] ?? ''
  await expect(page.getByText(`Artikel ${nummer} angelegt.`)).toBeVisible()
  return nummer
}
interface Gesichert { nummer: string; bezeichnung: string; vorlage: string; rezyklat: string; chargenpflichtig: boolean; einkaufseinheit: string | null; herstellerTeilenummer: string | null; kantenausfuehrung: string | null; stueckgewichtKg: number | null; indizes: { index: string; status: string }[] }

test.describe('Jede Artikelart bis zur Nummer', () => {
  test.use({ rolle: 'av' })

  /** Je Art: Weg bis zu den Angaben, dort die Felder; erwartet werden Bezeichnung und was gesichert wurde. */
  const DURCHLAEUFE: { ziffer: string; name: string; bis: (p: Page) => Promise<void>; angaben: (p: Page, kennung: string) => Promise<void>; bezeichnung: RegExp; gewicht?: string; gesichert: Partial<Gesichert> }[] = [
    {
      ziffer: '1', name: 'Rohstoff: Granulat im Sack', bis: async (p) => {
        await waehleVorlage(p, 'Rohstoff', 'granulat')
        await weiter(p, 'Werkstoff')
        await waehleWerkstoff(p, 'PP-H')
        // Mehrere übliche Farben: erst nach der Wahl geht es weiter.
        await waehle(p.locator('#mm-sorte'), 'REIN')
        await p.keyboard.press('Control+Enter')
        await expect(p.locator('#mm-farbe-msg')).toContainText('Die Farbe fehlt')
        await waehle(p.locator('#mm-farbe'), 'natur')
        await weiter(p, 'Angaben')
      },
      angaben: async (p, kennung) => {
        await waehle(p.locator('#mm-gebinde'), 'SACK')
        await p.locator('#mm-gebindeinhalt').fill('25')
        await p.locator('#mm-herstellerTeilenummer').fill(`H-${kennung}`)
      },
      bezeichnung: /^Granulat PP-H natur REIN$/, gesichert: { vorlage: 'granulat', rezyklat: 'Neuware', chargenpflichtig: true, einkaufseinheit: 'SACK' },
    },
    {
      ziffer: '2', name: 'Halbzeug: Rundstahl', bis: (p) => bisAngaben(p, 'Halbzeug', 'stange', 'C45'),
      angaben: async (p) => { await p.locator('#mm-mass1').fill('41,5'); await p.locator('#mm-laenge').fill('3000') },
      // π/4 · 41,5² · 7,85 ÷ 1 000 = 10,6183 kg/m
      bezeichnung: /^Rundstahl Ø 41,5 C45$/, gewicht: '10,6183', gesichert: { vorlage: 'stange', chargenpflichtig: false, einkaufseinheit: 'KG' },
    },
    {
      ziffer: '3', name: 'Eigenhalbzeug: Pressplatte Rezyklat', bis: (p) => bisAngaben(p, 'Eigenhalbzeug', 'pressplatte', 'PE 1000', 'Schwarz'),
      angaben: async (p) => { await p.locator('#mm-mass1').fill('20'); await p.locator('#mm-laenge').fill('2000'); await p.locator('#mm-breite').fill('1000') },
      // 2000 × 1000 × 20 mm = 40 000 cm³ × 0,93 = 37,2 kg
      bezeichnung: /^Platte PE 1000 schwarz \(Rezyklat\) 20 mm, 2000 × 1000$/, gewicht: '37,2', gesichert: { vorlage: 'pressplatte', rezyklat: 'Rezyklat', chargenpflichtig: true },
    },
    {
      ziffer: '4', name: 'Standardzuschnitt: von der Platte', bis: (p) => bisAngaben(p, 'Standardzuschnitt', 'zuschnitt'),
      angaben: async (p) => {
        await p.locator('#mm-ausgangsartikel').fill('30000003')
        await p.locator('#mm-laenge').fill('505')
        await p.locator('#mm-breite').fill('305')
        await p.locator('#mm-dickentoleranzMm').fill('0,3')
        await waehle(p.locator('#mm-kantenausfuehrung'), 'Gefast')
      },
      bezeichnung: /^Zuschnitt PE 1000 schwarz \(Rezyklat\) 20 × 505 × 305$/, gewicht: '2,8649', gesichert: { vorlage: 'zuschnitt', rezyklat: 'Rezyklat', kantenausfuehrung: 'Gefast' },
    },
    {
      ziffer: '5', name: 'Fertigteil: Drehteil mit Zeichnung', bis: (p) => bisAngaben(p, 'Fertigteil', 'drehteil', 'C45'),
      angaben: async (p, kennung) => {
        await p.locator('#mm-zeichnungsnummer').fill(`Z-${kennung}`)
        await p.locator('#mm-zeichnungsindex').fill('B')
        await p.locator('#mm-kunde').fill(`Demokunde ${kennung}`)
        await p.locator('#mm-kundenSachnummer').fill('4711-220')
        await p.locator('#mm-stueckgewichtKg').fill('1,05')
        await p.locator('#mm-bezeichnung').fill('E2E Achse')
      },
      bezeichnung: /^E2E Achse$/, gewicht: '1,05', gesichert: { vorlage: 'drehteil', stueckgewichtKg: 1.05, chargenpflichtig: false },
    },
    {
      ziffer: '6', name: 'Baugruppe: ohne Werkstoff', bis: (p) => bisAngaben(p, 'Baugruppe', 'montagebaugruppe', ''),
      angaben: async (p, kennung) => { await p.locator('#mm-zeichnungsnummer').fill(`BG-${kennung}`); await p.locator('#mm-zeichnungsindex').fill('0'); await p.locator('#mm-bezeichnung').fill('E2E Einheit') },
      bezeichnung: /^E2E Einheit$/, gesichert: { vorlage: 'montagebaugruppe' },
    },
    {
      ziffer: '7', name: 'Handelsware: mit Karton und Hersteller-Teilenummer', bis: (p) => bisAngaben(p, 'Handelsware', 'handelsware', ''),
      angaben: async (p, kennung) => {
        await waehle(p.locator('#mm-gebinde'), 'KARTON')
        await p.locator('#mm-gebindeinhalt').fill('200')
        await p.locator('#mm-herstellerTeilenummer').fill(`HW-${kennung}`)
        await p.locator('#mm-bezeichnung').fill(`E2E Ring ${kennung}`)
      },
      bezeichnung: /^E2E Ring /, gesichert: { vorlage: 'handelsware', einkaufseinheit: 'KARTON' },
    },
    {
      ziffer: '8', name: 'Hilfsstoff: Betriebsstoff in Litern', bis: (p) => bisAngaben(p, 'Hilfsstoff', 'betriebsstoff', ''),
      angaben: async (p, kennung) => {
        await waehle(p.locator('#mm-basiseinheit'), 'L')
        await expect(p.locator('#mm-lagereinheit')).toHaveValue(/^l /)
        await p.locator('#mm-bezeichnung').fill(`E2E Schneidöl ${kennung}`)
      },
      bezeichnung: /^E2E Schneidöl /, gesichert: { vorlage: 'betriebsstoff', chargenpflichtig: false },
    },
    {
      ziffer: '9', name: 'Dienstleistung: nur Bezeichnung und Einheit', bis: (p) => bisAngaben(p, 'Dienstleistung', 'fremdleistung'),
      angaben: async (p, kennung) => {
        await expect(p.locator('#mm-lagereinheit')).toHaveCount(0)
        await waehle(p.locator('#mm-basiseinheit'), 'KG')
        await p.locator('#mm-bezeichnung').fill(`E2E Härten ${kennung}`)
      },
      bezeichnung: /^E2E Härten /, gesichert: { vorlage: 'fremdleistung', chargenpflichtig: false },
    },
  ]

  for (const d of DURCHLAEUFE) {
    test(`${d.ziffer} ${d.name}`, async ({ page, request }, info) => {
      const kennung = testnummer(info)
      let nummer = ''
      try {
        await page.goto('/#/artikel-anlegen')
        await expect(page.getByRole('list', { name: 'Artikelart' }).getByRole('button')).toHaveCount(9)
        await d.bis(page)
        await expect(vorschau(page)).toContainText(`${d.ziffer}xxxxxxx`)
        await d.angaben(page, kennung)
        await expect(page.locator('#mm-bezeichnung')).toHaveValue(d.bezeichnung)
        // Das Gewicht steht sofort im Kopf, nicht erst nach dem Sichern.
        if (d.gewicht) await expect(page.getByRole('group', { name: /^1 .* \(Lager\)$/ })).toContainText(d.gewicht)
        await weiter(page, 'Zusammenfassung')
        await expect(page.getByRole('table', { name: 'Art und Bezeichnung' })).toContainText('wird beim Sichern vergeben')
        await page.getByRole('button', { name: /^Artikel anlegen/ }).click()
        nummer = await angelegt(page, d.ziffer)
        await expect(page.getByRole('button', { name: 'Weiteren Artikel anlegen' })).toBeFocused()
        const [a] = (await (await request.get(`${MAT}/artikel?nummer=${nummer}`)).json()) as Gesichert[]
        expect(a).toMatchObject(d.gesichert)
        expect(a?.bezeichnung).toMatch(d.bezeichnung)
        // Die AV darf Indizes freigeben: der erste ist es gleich.
        if (d.ziffer === '5') expect(a?.indizes).toMatchObject([{ index: 'B', status: 'Freigegeben' }])
      } finally {
        if (nummer) await artikelLoeschen(request, nummer)
      }
    })
  }

  test('Nur Tastatur: Platte vom Transaktionscode bis zur Nummer', async ({ page, request }) => {
    let nummer = ''
    try {
      await openLaunchpad(page)
      await tcodeFeld(page).focus()
      await page.keyboard.type('/nMM01')
      await page.keyboard.press('Enter')
      await expect(page.getByRole('heading', { name: 'Was möchten Sie anlegen?' })).toBeVisible()
      await page.keyboard.press('3')
      await expect(page.getByRole('button', { name: 'Pressplatte' })).toBeFocused()
      await page.keyboard.press('Enter')
      await weiter(page, 'Werkstoff')
      await expect(page.getByRole('status').filter({ hasText: 'Schritt 2 von 4: Werkstoff' })).toHaveCount(1)
      await expect(page.locator('#aa-werkstoffsuche')).toBeFocused()
      await page.keyboard.type('pe 500')
      await page.keyboard.press('Enter')
      await expect(page.locator('#mm-sorte')).toBeFocused()
      await page.keyboard.type('confetti')
      await page.keyboard.press('Enter')
      await expect(page.locator('#mm-sorte')).toHaveValue('Confetti-Bunt')
      await expect(page.locator('#mm-farbe')).toHaveValue('bunt')
      await weiter(page, 'Angaben')
      await expect(page.locator('#mm-mass1')).toBeFocused()
      for (const mass of ['33', '2100', '1050']) {
        await page.keyboard.type(mass)
        await page.keyboard.press('Tab')
      }
      // 2100 × 1050 × 33 × 0,95 ÷ 10⁶ = 69,1268 kg
      await expect(page.getByRole('group', { name: '1 Stk (Lager)' })).toContainText('69,1268')
      await weiter(page, 'Zusammenfassung')
      await page.keyboard.press('Control+Enter')
      nummer = await angelegt(page, '3')
      await expect(page.getByRole('heading', { level: 1 })).toContainText('Platte PE 500 Confetti-Bunt (Rezyklat) 33 mm, 2100 × 1050')
      // Enter auf dem vorgewählten Knopf beginnt den nächsten gleicher Art.
      await page.keyboard.press('Enter')
      await expect(schritt(page)).toContainText('Werkstoff')
      await expect(page.locator('#aa-werkstoffsuche')).toBeFocused()
      // F3 ohne Eingaben: keine Rückfrage.
      await page.keyboard.press('F3')
      await expect(page).toHaveURL(/#\/artikel$/)
    } finally {
      if (nummer) await artikelLoeschen(request, nummer)
    }
  })

  test('Tasten vor dem Ende des Ladens gehen nicht verloren', async ({ page }) => {
    // Die Kacheln brauchen die Vorlagen vom Server; wer den Code kennt, tippt schon vorher weiter.
    await page.route('**/api/material/artikelvorlagen', async (r) => { await new Promise((f) => { setTimeout(f, 700) }); await r.continue() })
    await page.goto('/#/artikel-anlegen')
    await expect(page.getByRole('heading', { name: 'Was möchten Sie anlegen?' })).toBeVisible()
    await expect(page.locator('[data-art]')).toHaveCount(0)
    await page.keyboard.press('3')
    await page.keyboard.press('Enter')
    await expect(page.locator('[data-vorlage="pressplatte"]')).toHaveAttribute('aria-pressed', 'true')
    await expect(page.locator('[data-vorlage="pressplatte"]')).toBeFocused()
    await weiter(page, 'Werkstoff')
  })

  test('Nur Tastatur: Drehteil, Strg+S legt schon aus den Angaben an', async ({ page, request }, info) => {
    const kennung = testnummer(info)
    let nummer = ''
    try {
      await page.goto('/#/artikel-anlegen')
      await expect(page.getByRole('list', { name: 'Artikelart' })).toBeVisible()
      await page.keyboard.press('5')
      await expect(page.getByRole('button', { name: 'Drehteil' })).toBeFocused()
      await page.keyboard.press('Enter')
      await weiter(page, 'Werkstoff')
      // Mehrere Treffer: mit den Pfeilen in die Liste, Enter wählt.
      await page.keyboard.type('stahl')
      await page.keyboard.press('ArrowDown')
      await page.keyboard.press('ArrowDown')
      await expect(page.getByRole('button', { name: /^Werkstoff 1\.0503 C45/ })).toBeFocused()
      await page.keyboard.press('Enter')
      await expect(page.getByRole('button', { name: /^Weiter/ })).toBeFocused()
      await page.keyboard.press('Enter')
      await expect(schritt(page)).toContainText('Angaben')
      await expect(page.locator('#mm-zeichnungsnummer')).toBeFocused()
      for (const wert of [`ZT-${kennung}`, 'A', `Demokunde ${kennung}`, '77-1', '0,42']) {
        await page.keyboard.type(wert)
        await page.keyboard.press('Tab')
      }
      await expect(page.locator('#mm-bezeichnung')).toBeFocused()
      await page.keyboard.type('E2E Bolzen')
      await expect(page.getByRole('button', { name: /^Gleich anlegen/ })).toBeVisible()
      await page.keyboard.press('Control+s')
      nummer = await angelegt(page, '5')
    } finally {
      if (nummer) await artikelLoeschen(request, nummer)
    }
  })

  test('Zurück verliert nichts, Wechsel der Art sagt, was wegfällt; Abbruch verbraucht keine Nummer', async ({ page, request }) => {
    const naechste = async () => ((await (await request.get(`${MAT}/artikel/naechste-nummer?art=Rohstoff`)).json()) as { nummer: string }).nummer
    const rohstoffe = async () => ((await (await request.get(`${MAT}/artikel?art=Rohstoff&auswahl=Alle`)).json()) as { nummer: string }[]).length
    await page.goto('/#/artikel-anlegen')
    await bisAngaben(page, 'Rohstoff', 'granulat', 'PE 1000', 'REIN')
    await page.locator('#mm-herstellerTeilenummer').fill('4711')
    const [vorher, anzahl] = [await naechste(), await rohstoffe()]
    await page.getByRole('button', { name: 'Zurück' }).click()
    await expect(page.locator('#mm-sorte')).toHaveValue('REIN')
    await page.getByRole('button', { name: 'Zurück' }).click()
    await expect(page.locator('[data-vorlage="granulat"]')).toHaveAttribute('aria-pressed', 'true')
    await waehleVorlage(page, 'Eigenhalbzeug', 'pressplatte')
    await expect(page.getByText('Hersteller-Teilenummer verworfen, alles andere bleibt.')).toBeVisible()
    await weiter(page, 'Werkstoff')
    await expect(page.locator('#mm-sorte')).toHaveValue('REIN')
    await page.keyboard.press('F3')
    await page.getByRole('alertdialog', { name: 'Ungesicherte Änderungen' }).getByRole('button', { name: 'Verlassen ohne Sichern' }).click()
    await expect(page).toHaveURL(/#\/artikel$/)
    // Andere Tests legen gleichzeitig Rohstoffe an: verglichen wird nur, wenn keiner dazukam.
    if ((await rohstoffe()) === anzahl) expect(Number(await naechste())).toBeGreaterThanOrEqual(Number(vorher))
  })

  test('Liste fragt nach der Art, Filter und Transaktionscode wählen vor; Kopie warnt vor der Dublette', async ({ page }) => {
    await page.goto('/#/artikel')
    await page.getByRole('button', { name: 'Artikel anlegen' }).click()
    await expect(page.getByRole('heading', { name: 'Was möchten Sie anlegen?' })).toBeVisible()
    await expect(page.locator('[data-art][aria-pressed="true"]')).toHaveCount(0)
    await page.goto('/#/artikel')
    await waehle(page.locator('#mm-artfilter'), 'Halbzeug')
    await page.getByRole('button', { name: 'Artikel anlegen' }).click()
    await expect(page.locator('[data-art="Halbzeug"]')).toHaveAttribute('aria-pressed', 'true')
    await tcodeFeld(page).fill('/nMM01 rohr')
    await tcodeFeld(page).press('Enter')
    await expect(schritt(page)).toContainText('Werkstoff')
    await expect(page.getByText('Rohr', { exact: true })).toBeVisible()

    await page.goto('/#/artikel/30000001')
    await page.getByRole('button', { name: 'Als Vorlage kopieren' }).click()
    await expect(page.getByText('Kopie von 30000001.')).toBeVisible()
    await expect(schritt(page)).toContainText('Angaben')
    await expect(page.locator('#mm-bezeichnung')).toHaveValue('Platte PE 1000 natur REIN 20 mm, 3050 × 1250')
    const hinweis = page.getByRole('status').filter({ hasText: 'Den Artikel gibt es vielleicht schon.' })
    await expect(hinweis.getByRole('link', { name: /^30000001/ })).toHaveAttribute('target', '_blank')
    await page.locator('#mm-mass1').fill('21,5')
    await expect(hinweis).toHaveCount(0)
    await expect(page.locator('#mm-bezeichnung')).toHaveValue('Platte PE 1000 natur REIN 21,5 mm, 3050 × 1250')
    // Überschrieben bleibt sie stehen, auch wenn sich die Maße ändern.
    await page.locator('#mm-bezeichnung').fill('Sonderplatte')
    await page.locator('#mm-mass1').fill('22')
    await expect(page.locator('#mm-bezeichnung-msg')).toHaveText('Von Hand und damit fest. Vorschlag: Platte PE 1000 natur REIN 22 mm, 3050 × 1250')
    await expect(page.locator('#mm-bezeichnung')).toHaveValue('Sonderplatte')
  })

  test('Kein Seitenscrollen für Schritt 1 bei 1707 × 960, kein waagerechtes Scrollen bei 1024 px', async ({ page }) => {
    await page.goto('/#/artikel-anlegen')
    await waehleVorlage(page, 'Fertigteil', 'drehteil')
    const masse = () => page.locator('main:not([hidden])').evaluate((m) => ({ hoch: m.scrollHeight - m.clientHeight, breit: m.scrollWidth - m.clientWidth }))
    expect(await masse()).toEqual({ hoch: 0, breit: 0 })
    // Alle neun Titel stehen in ihrer Kachel auf gleicher Höhe.
    const versatz = await page.locator('.tw-tiles-art .tw-tile').evaluateAll((k) => k.map((x) => Math.round((x.querySelector('.tw-tile-title')?.getBoundingClientRect().top ?? 0) - x.getBoundingClientRect().top)))
    expect(new Set(versatz).size).toBe(1)
    await page.setViewportSize({ width: 1024, height: 768 })
    for (const s of ['Werkstoff', 'Angaben'] as const) {
      expect((await masse()).breit).toBe(0)
      await weiter(page, s)
      if (s === 'Werkstoff') await waehleWerkstoff(page, 'C45')
    }
    expect((await masse()).breit).toBe(0)
  })
})

test.describe('Sortenstamm', () => {
  test.use({ rolle: 'av', expectedConsoleErrors: [/status of 400/] })

  test('Werkstoff ohne Sorten: REIN ist gleich Neuware; MW02 belegt den Haken vor und lässt ihn ändern', async ({ page, request }, info) => {
    const nr = `K${testnummer(info)}`
    const w = (await (await request.post(`${MAT}/werkstoffe`, { data: { nummer: nr, bezeichnung: nr, art: 'Kunststoff', dichteGcm3: 0.9, version: 0 } })).json()) as { id: string }
    let nummer = ''
    try {
      await page.goto('/#/artikel-anlegen/granulat')
      await waehleWerkstoff(page, nr)
      await expect(page.getByText('REIN heißt Neuware ohne Rezyklatanteil.')).toBeVisible()
      await page.locator('#mm-sorte').fill('Schwarz')
      await expect(page.locator('#aa-rezyklat')).toHaveValue('Rezyklat')
      await page.locator('#mm-sorte').fill('REIN')
      await expect(page.locator('#mm-sorte-msg')).toHaveText('Neuware nach dem Namen; noch nicht im Sortenstamm')
      await expect(page.locator('#aa-rezyklat')).toHaveValue('Neuware')
      await page.locator('#mm-farbe').fill('natur')
      await page.keyboard.press('Control+s')
      nummer = await angelegt(page, '1')
      expect(((await (await request.get(`${MAT}/artikel?nummer=${nummer}`)).json()) as Gesichert[])[0]?.rezyklat).toBe('Neuware')

      await page.goto(`/#/werkstoffe/${nr}`)
      const zeilen = page.getByRole('table', { name: 'Sorten' })
      await page.getByRole('button', { name: 'Sorte hinzufügen' }).click()
      await page.keyboard.type('REIN')
      await expect(zeilen.getByRole('checkbox', { name: 'REIN ist Neuware' })).toBeChecked()
      await page.getByRole('button', { name: 'Sorte hinzufügen' }).click()
      await page.keyboard.type('Blau')
      const blau = zeilen.getByRole('checkbox', { name: 'Blau ist Neuware' })
      await expect(blau).not.toBeChecked()
      await blau.check()
      await page.keyboard.press('Control+s')
      await expect(page.getByText(`Werkstoff ${nr} gesichert.`)).toBeVisible()
      await expect(blau).toBeChecked()
    } finally {
      if (nummer) await artikelLoeschen(request, nummer)
      await request.delete(`${MAT}/werkstoffe/${w.id}`)
    }
  })

  test('unbekannte Sorte ist Rezyklat, bis MW02 sie als Neuware kennzeichnet', async ({ page, request }, info) => {
    const sorte = `S ${testnummer(info)}`
    const werkstoff = async () => ((await (await request.get(`${MAT}/werkstoffe?nummer=PET`)).json()) as { id: string; sorten: { bezeichnung: string }[] }[])[0]
    try {
      await page.goto('/#/artikel-anlegen/platte-zukauf')
      await waehleWerkstoff(page, 'PET')
      await page.locator('#mm-sorte').fill(sorte)
      await expect(page.locator('#mm-sorte-msg')).toContainText('Neu für PET: zählt als Rezyklat')
      await expect(page.locator('#aa-rezyklat')).toHaveValue('Rezyklat')

      await page.goto('/#/werkstoffe/PET')
      await page.getByRole('button', { name: 'Verlassen ohne Sichern' }).click()
      await page.getByRole('button', { name: 'Sorte hinzufügen' }).click()
      await page.keyboard.type(sorte)
      await page.getByRole('checkbox', { name: `${sorte} ist Neuware` }).check()
      await page.getByRole('textbox', { name: `${sorte} Farben` }).fill('weiß; creme')
      await page.keyboard.press('Control+s')
      await expect(page.getByText('Werkstoff PET gesichert.')).toBeVisible()
      await expect(page.getByRole('table', { name: 'Änderungen' })).toContainText(`Sorte ${sorte}`)

      await page.goto('/#/artikel-anlegen/platte-zukauf')
      await waehleWerkstoff(page, 'PET')
      await waehle(page.locator('#mm-sorte'), sorte)
      await expect(page.locator('#mm-sorte-msg')).toHaveText('Neuware laut Sortenstamm')
      await expect(page.locator('#aa-rezyklat')).toHaveValue('Neuware')
      await page.locator('#mm-farbe').click()
      await expect(page.getByRole('option')).toHaveText(['weiß', 'creme'])
    } finally {
      const w = await werkstoff()
      if (w) await request.put(`${MAT}/werkstoffe/${w.id}`, { data: { ...w, sorten: w.sorten.filter((s) => s.bezeichnung !== sorte) } })
    }
  })
})

test.describe('Vorartikel geführt freigeben', () => {
  test.use({ rolle: 'av' })

  test('aus MM05 zum ersten fehlenden Schritt, zwischensichern, Artikel und Index in einem Schritt', async ({ page, request }, info) => {
    const kennung = testnummer(info)
    const neu = await request.post(`${MAT}/vorartikel`, { data: { kunde: `Demokunde ${kennung}`, zeichnungsnummer: `GF-${kennung}`, index: 'C', bezeichnung: 'E2E Deckel', vorlage: 'drehteil' } })
    const nummer = ((await neu.json()) as { artikel: string }).artikel
    try {
      await page.goto('/#/vorartikel')
      await page.locator('#va-suche').fill(kennung)
      // Enter öffnet den einzigen Treffer: erst wenn die Suche geantwortet hat.
      await expect(page.getByRole('table', { name: 'Vorartikelliste' }).locator('tbody tr')).toHaveCount(1)
      await page.keyboard.press('Enter')
      await expect(page.getByRole('heading', { level: 1, name: `Vorartikel ${nummer} freigeben` })).toBeVisible()
      // Es fehlt der Werkstoff: dort beginnt es, Art und Zeichnung sind schon da.
      await expect(schritt(page)).toContainText('Werkstoff')
      await expect(page.locator('#aa-werkstoffsuche')).toBeFocused()
      await page.keyboard.type('c45')
      await page.keyboard.press('Enter')
      await page.keyboard.press('Control+s')
      await expect(page.getByText(`Vorartikel ${nummer} gesichert.`)).toBeVisible()
      await page.reload()
      // Nach dem Neuladen fehlt nur noch das Gewicht.
      await expect(page.locator('#mm-stueckgewichtKg')).toBeFocused()
      await expect(page.locator('#mm-zeichnungsnummer')).toHaveValue(`GF-${kennung}`)
      await page.keyboard.type('0,8')
      await weiter(page, 'Zusammenfassung')
      await expect(page.getByText('Index C wird mit freigegeben.')).toBeVisible()
      await page.keyboard.press('Control+Enter')
      await expect(page.getByText(`Artikel ${nummer} freigegeben.`)).toBeVisible()
      const [a] = (await (await request.get(`${MAT}/artikel?nummer=${nummer}`)).json()) as (Gesichert & { status: string; zeichnungsindex: string })[]
      expect(a).toMatchObject({ status: 'Freigegeben', zeichnungsindex: 'C', stueckgewichtKg: 0.8, indizes: [{ index: 'C', status: 'Freigegeben' }] })
      await page.getByRole('button', { name: 'Zur Arbeitsliste' }).first().click()
      await expect(page).toHaveURL(/#\/vorartikel$/)
    } finally {
      await artikelLoeschen(request, nummer)
    }
  })
})

test.describe('ohne Recht', () => {
  test.use({ rolle: 'vertrieb' })

  test('Vertrieb: keine Kachel, Direktaufruf und Transaktionscode abgewiesen', async ({ page }) => {
    await openLaunchpad(page)
    await expect(page.getByRole('button', { name: /MM01/ })).toHaveCount(0)
    await page.goto('/#/artikel-anlegen')
    await expect(page.getByRole('heading', { name: 'Keine Berechtigung' })).toBeVisible()
    await page.goto('/#/vorartikel/50000004')
    await expect(page.getByText('material.artikel.freigeben')).toBeVisible()
  })
})
