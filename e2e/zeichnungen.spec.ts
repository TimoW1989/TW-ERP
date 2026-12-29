import { readFile } from 'node:fs/promises'
import type { APIRequestContext, Page } from '@playwright/test'
import { AN, anfrageLoeschen, anfragePerApi, leseMappe, type Position } from './anfrage-ansichten'
import { artikelLoeschen, bestaetige, expect, mitDatenbank, OHNE_DB, test, testnummer, waehle } from './fixtures'
import { datei, schriftfeld, STEP } from './zeichnungsdateien'

// Zeichnungen auslesen (Paket A5) mit dem echten Leseprozess: Anfrage nur aus Dateien, Bestätigen mit wenigen Tasten, Fehler je Datei, MM05.
let nichtHier: string | null = null
test.beforeAll(async ({ request }) => {
  if (!(await mitDatenbank(request))) { nichtHier = OHNE_DB; return }
  // Unter Linux kann der Schutz des Leseprozesses fehlen; dann ist hier nichts zu prüfen, und das soll im Bericht stehen.
  const r = await request.post('/api/dms/dokumente', { data: { modul: 'dms', objektart: 'Eingang', schluessel: crypto.randomUUID(), dateiname: 'probe.pdf', bloecke: [schriftfeld({ Zeichnungsnummer: 'P-1' }).toString('base64')] } })
  const { id } = (await r.json()) as { id: string }
  const lesung = (await (await request.post(`/api/dms/dokumente/${id}/versionen/1/auslesen`, { data: {} })).json()) as { stand: string; meldung: string }
  if (lesung.stand === 'NichtVerfuegbar') nichtHier = `Auslesen auf diesem System: ${lesung.meldung}`
})
test.beforeEach(() => { test.skip(nichtHier !== null, nichtHier ?? '') })

const zeile = (page: Page, nr: number) => page.locator('.tw-an-teile tbody tr[data-key]').nth(nr - 1)
const feld = (page: Page, name: string, nr: number) => page.getByLabel(`${name}, Zeile ${nr}`, { exact: true })
const waehleDateien = (page: Page, dateien: { name: string; mimeType: string; buffer: Buffer }[]) => page.getByTestId('an-dateien-dateien').setInputFiles(dateien)
const amIndex = async (request: APIRequestContext, p: Position | undefined) =>
  ((await (await request.get(`/api/dms/dokumente?modul=material&objektart=Artikelindex&schluessel=${p?.artikel}/${p?.index}`)).json()) as { dokumente: { dateiname: string }[] }).dokumente.map((d) => d.dateiname).sort()

test.use({ rolle: 'vertrieb' })

test('Anfrage nur aus Dateien: Kunde, eine Taste für den fehlenden Index, übernehmen; alles hängt am Artikelindex', async ({ page, request }, info) => {
  const kennung = testnummer(info)
  let nummer = 0
  try {
    await page.goto('/#/anfrage-anlegen')
    await expect(page.locator('#an-kunde')).toBeFocused()
    await page.keyboard.type(`Demokunde ${kennung}`)
    await waehleDateien(page, [
      await datei('02-lagerbolzen.pdf'), datei('Bolzen-Modell.stp', STEP('MA-4711-02')), datei('ohne.pdf', schriftfeld({ Zeichnungsnummer: 'OI-7700-01', Index: '-', Benennung: 'Flansch', Werkstoff: '1.4301' })),
      datei('Anschreiben.eml', Buffer.from('From: kunde@example.org\nSubject: Anfrage\n\nBitte anbieten.')),
    ])
    await expect(page.locator('.tw-an-neu')).toHaveCount(2)
    // PDF und Modell sind ein Teil; die Reihenfolge der Dateien bleibt.
    await expect(feld(page, 'Zeichnung', 1)).toHaveValue('MA-4711-02')
    await expect(feld(page, 'Index', 1)).toHaveValue('A')
    await expect(feld(page, 'Bezeichnung', 1)).toHaveValue('Lagerbolzen')
    await expect(feld(page, 'Werkstoff', 1)).toHaveValue('42CrMo4+QT')
    await expect(zeile(page, 1).getByRole('button', { name: /^Datei/ })).toHaveCount(2)
    // „Index offen“ steht nicht von selbst da, und ohne Entscheidung geht es nicht weiter.
    await expect(feld(page, 'Index', 2)).toHaveValue('')
    await expect(page.getByText('Ein Teil hat keinen Index.')).toBeVisible()
    await page.keyboard.press('Control+s')
    await expect(page.getByText('Zeile 2: Auf der Zeichnung steht kein Index.')).toBeVisible()
    await expect(feld(page, 'Index', 2)).toBeFocused()
    await page.locator('#an-kunde').focus()

    await page.keyboard.press('F7')
    await expect(feld(page, 'Index', 2)).toBeFocused()
    await expect(page.locator('.tw-an-blatt-feld')).toContainText('Das Indexfeld der Zeichnung ist leer.')
    await page.keyboard.press('F4')
    await expect(feld(page, 'Index', 2)).toHaveValue('offen')

    // Der Rahmen steht auf dem Blatt an der Stelle des Felds.
    await feld(page, 'Zeichnung', 1).focus()
    await expect(page.getByRole('img', { name: 'Zeichnung 02-lagerbolzen.pdf, Seite 1' })).toBeVisible()
    await expect(page.getByTestId('fundstelle')).toBeInViewport()

    await page.keyboard.press('Control+Enter')
    await expect(page.getByRole('status').filter({ hasText: '2 Positionen angelegt. 3 Dateien hängen am Artikel.' })).toBeVisible()
    await expect(page).toHaveURL(/#\/anfragen\/\d+$/)
    nummer = Number(/\d+$/.exec(page.url())?.[0])
    await expect(page.getByRole('region', { name: 'Unterlagen der Anfrage' })).toContainText('Anschreiben.eml')
    const m = await leseMappe(request, nummer)
    expect(m.positionen.map((p) => p.index)).toEqual(['A', 'offen'])
    expect(await amIndex(request, m.positionen[0])).toEqual(['02-lagerbolzen.pdf', 'Bolzen-Modell.stp'])
    expect(await amIndex(request, m.positionen[1])).toEqual(['ohne.pdf'])

    // Dieselbe Zeichnung unter anderem Namen: die vorhandene Position, keine zweite.
    await waehleDateien(page, [{ ...(await datei('02-lagerbolzen.pdf')), name: 'Kopie von Bolzen.pdf', buffer: Buffer.concat([await readFile('e2e/dateien/02-lagerbolzen.pdf'), Buffer.from('\n%2')]) }])
    await expect(zeile(page, 1)).toContainText('schon in der Anfrage')
    await page.keyboard.press('Control+Enter')
    await expect(page.getByRole('status').filter({ hasText: 'Eine Datei hängt am Artikel.' })).toBeVisible()
    expect((await leseMappe(request, nummer)).positionen).toHaveLength(2)
    expect(await amIndex(request, m.positionen[0])).toContain('Kopie von Bolzen.pdf')
  } finally {
    if (nummer) await anfrageLoeschen(request, nummer)
  }
})

test('Brief ohne Schriftfeld: wird Unterlage der Anfrage und hält das Sichern nicht auf', async ({ page, request }, info) => {
  const kennung = testnummer(info)
  let nummer = 0
  try {
    await page.goto('/#/anfrage-anlegen')
    await page.locator('#an-kunde').fill(`Demokunde ${kennung}`)
    await waehleDateien(page, [datei('Anschreiben.pdf', schriftfeld({})), await datei('02-lagerbolzen.pdf')])
    await expect(page.locator('.tw-an-neu')).toHaveCount(1)
    await expect(page.getByRole('row', { name: /Anschreiben\.pdf/ })).toContainText('Das ist keine Zeichnung. Als Unterlage zur Anfrage ablegen?')
    await page.keyboard.press('Control+s')
    await expect(page.getByRole('region', { name: 'Unterlagen der Anfrage' })).toContainText('Anschreiben.pdf')
    nummer = Number(/\d+$/.exec(page.url())?.[0])
    expect((await leseMappe(request, nummer)).positionen).toHaveLength(1)
    await expect(page.locator('#card-an-dateien')).toHaveCount(0)
  } finally {
    if (nummer) await anfrageLoeschen(request, nummer)
  }
})

test('1280 px: das Blatt steht unter der aktiven Zeile, folgt ihr und lässt sich zuklappen', async ({ page }, info) => {
  await page.setViewportSize({ width: 1280, height: 800 })
  await page.goto('/#/anfrage-anlegen')
  await page.locator('#an-kunde').fill(`Demokunde ${testnummer(info)}`)
  await waehleDateien(page, [await datei('02-lagerbolzen.pdf'), await datei('03-halteplatte.pdf')])
  await expect(page.locator('.tw-an-neu')).toHaveCount(2)
  const unter = page.locator('tr.tw-an-blattzeile')
  await expect(unter).toHaveCount(1)
  // Mit der Maus in die andere Zeile: Das Feld bekommt den Klick, erst danach wandert das Blatt.
  await feld(page, 'Bezeichnung', 2).click()
  await expect(feld(page, 'Bezeichnung', 2)).toBeFocused()
  await expect(page.locator('tr[data-key]').nth(1).locator('+ tr.tw-an-blattzeile')).toBeVisible()
  await expect(page.getByRole('img', { name: /^Zeichnung 03-halteplatte/ })).toBeVisible()
  await page.getByRole('button', { name: 'Zeichnung zuklappen' }).click()
  await expect(page.getByRole('img', { name: /^Zeichnung / })).toHaveCount(0)
  await feld(page, 'Bezeichnung', 2).press('ArrowUp')
  await expect(feld(page, 'Bezeichnung', 1)).toBeFocused()
  await expect(page.getByRole('button', { name: 'Zeichnung zeigen' })).toBeVisible()
})

test.describe('Auslesen scheitert', () => {
  test.use({ expectedConsoleErrors: [/status of 500/] })
  test('an einer Datei: Zeile aus dem Dateinamen, die übrigen sind gelesen, übernehmen geht', async ({ page, request }, info) => {
    const kennung = testnummer(info)
    let nummer = 0
    try {
      let erste = true
      await page.route('**/auslesen', async (r) => {
        if (!erste) return r.continue()
        erste = false
        return r.fulfill({ status: 500, json: { title: 'Fehler', detail: 'Auslesen gestört.' } })
      })
      await page.goto('/#/anfrage-anlegen')
      await page.locator('#an-kunde').fill(`Demokunde ${kennung}`)
      await waehleDateien(page, [datei('ST-100_C.pdf', schriftfeld({ Zeichnungsnummer: 'ST-100' }))])
      await expect(feld(page, 'Zeichnung', 1)).toHaveValue('ST-100')
      await waehleDateien(page, [await datei('03-halteplatte.pdf')])
      await expect(feld(page, 'Zeichnung', 2)).toHaveValue('10023456')
      await expect(feld(page, 'Index', 1)).toHaveValue('C')
      await expect(zeile(page, 1)).toContainText('Auslesen gestört.')
      await feld(page, 'Bezeichnung', 1).fill('Welle')
      await page.locator('#an-sichern').click()
      await expect(page.getByRole('status').filter({ hasText: '2 Positionen angelegt. 2 Dateien hängen am Artikel.' })).toBeVisible()
      nummer = Number(/\d+$/.exec(page.url())?.[0])
    } finally {
      if (nummer) await anfrageLoeschen(request, nummer)
    }
  })
})

test('ausgeschaltet bleibt alles bedienbar', async ({ page, request }, info) => {
  // Die Antwort des Servers bei ausgeschalteter Automatik; den Schalter selbst prüft AuslesenDatenbankTests, hier liefen sonst andere Tests hinein.
  await page.route('**/auslesen', (r) => r.fulfill({ json: { stand: 'NichtVerfuegbar', meldung: 'Das Auslesen von Zeichnungen ist ausgeschaltet.', seiten: 0, felder: [], gewichtKg: null, step: null, hinweise: [] } }))
  const kennung = testnummer(info)
  const m = await anfragePerApi(request, kennung)
  try {
    await page.goto(`/#/anfragen/${m.nummer}`)
    await waehleDateien(page, [datei(`${kennung}-02.pdf`, schriftfeld({ Zeichnungsnummer: 'X' }))])
    // Der Dateiname nennt Position 2, samt ihrem Index.
    await expect(feld(page, 'Zeichnung', 6)).toHaveValue(`${kennung}-02`)
    await expect(feld(page, 'Index', 6)).toHaveValue('A')
    await expect(zeile(page, 1)).toContainText('schon in der Anfrage')
    await expect(zeile(page, 1)).toContainText('ist ausgeschaltet')
    await expect(page.getByRole('img', { name: /^Zeichnung / })).toBeVisible()
    await page.keyboard.press('Control+Enter')
    await expect(page.getByText('Eine Datei hängt am Artikel.')).toBeVisible()
  } finally {
    await anfrageLoeschen(request, m.nummer)
  }
})

test('Verwerfen und Weglassen lassen nichts im Eingang zurück und nichts anlegen', async ({ page, request }, info) => {
  const kennung = testnummer(info)
  const geloescht: string[] = []
  page.on('response', (r) => { if (r.request().method() === 'DELETE' && r.url().includes('/api/dms/eingang/')) geloescht.push(String(r.status())) })
  await page.goto('/#/anfrage-anlegen')
  await page.locator('#an-kunde').fill(`Demokunde ${kennung}`)
  await waehleDateien(page, [await datei('02-lagerbolzen.pdf'), await datei('03-halteplatte.pdf'), datei('dritte.pdf', schriftfeld({ Zeichnungsnummer: 'D-3', Index: 'A' }))])
  await expect(page.locator('.tw-an-neu')).toHaveCount(3)
  await page.getByRole('button', { name: 'Zeile 1 herausnehmen' }).click()
  await expect.poll(() => geloescht.length).toBe(1)
  await page.getByRole('button', { name: /^Datei dritte\.pdf/ }).click()
  await page.getByRole('menuitem', { name: 'Weglassen' }).click()
  await expect(page.locator('.tw-an-neu')).toHaveCount(1)
  await page.getByRole('button', { name: 'Verwerfen' }).click()
  await bestaetige(page, 'Nicht Gesichertes verwerfen?', 'Verwerfen')
  await expect.poll(() => geloescht).toEqual(['204', '204', '204'])
  await expect(page.locator('.tw-an-neu')).toHaveCount(0)
  expect(((await (await request.get(`${AN}?suche=${kennung}`)).json()) as { treffer: number }).treffer).toBe(0)
})

test('eine Zeichnung, die während des Übernehmens dazukommt, bleibt zum Übernehmen stehen', async ({ page, request }, info) => {
  const m = await anfragePerApi(request, testnummer(info), {}, [])
  try {
    let weiter = () => {}
    const gehalten = new Promise<void>((f) => { weiter = f })
    await page.route(`**/anfragen/${m.id}/positionen`, async (r) => { await gehalten; await r.continue() })
    await page.goto(`/#/anfragen/${m.nummer}`)
    await waehleDateien(page, [await datei('02-lagerbolzen.pdf')])
    // Während des Lesens hält das Sichern an.
    await expect(feld(page, 'Index', 1)).toHaveValue('A')
    const gesendet = page.waitForRequest((r) => r.method() === 'POST' && r.url().endsWith(`/anfragen/${m.id}/positionen`))
    await page.locator('#an-sichern').click()
    // Erst wenn das Sichern unterwegs ist, kommt die zweite Zeichnung „währenddessen“.
    await gesendet
    await waehleDateien(page, [await datei('03-halteplatte.pdf')])
    await expect(feld(page, 'Zeichnung', 2)).toHaveValue('10023456')
    weiter()
    await expect(page.getByText('Eine Position angelegt. Eine Datei hängt am Artikel.')).toBeVisible()
    await expect(feld(page, 'Zeichnung', 2)).toHaveValue('10023456')
    await page.keyboard.press('Control+Enter')
    await expect.poll(async () => (await leseMappe(request, m.nummer)).positionen.length).toBe(2)
    // Die Position steht einen Augenblick früher da als ihre Datei.
    await expect.poll(async () => amIndex(request, (await leseMappe(request, m.nummer)).positionen[1])).toEqual(['03-halteplatte.pdf'])
  } finally {
    await anfrageLoeschen(request, m.nummer)
  }
})

test('MM05 liest eine einzelne Zeichnung und füllt nur leere Felder', async ({ page, request }, info) => {
  const kennung = testnummer(info)
  let artikel = ''
  try {
    await page.goto('/#/vorartikel')
    await expect(page.locator('#va-suche')).toBeFocused()
    await page.keyboard.press('Insert')
    await page.locator('#ve-kunde').fill(`Demokunde ${kennung}`)
    await page.locator('#ve-bezeichnung').fill('Eigener Name')
    await page.getByTestId('ve-dateien-dateien').setInputFiles([await datei('02-lagerbolzen.pdf')])
    await expect(page.locator('#ve-zeichnungsnummer')).toHaveValue('MA-4711-02')
    await expect(page.locator('#ve-index')).toHaveValue('A')
    await expect(page.locator('#ve-gewichtKg')).toHaveValue('0,777')
    await expect(page.locator('#ve-bezeichnung')).toHaveValue('Eigener Name')
    // Was abweicht, steht zur Wahl.
    await page.getByRole('button', { name: 'Bezeichnung: Lagerbolzen übernehmen' }).click()
    await expect(page.locator('#ve-bezeichnung')).toHaveValue('Lagerbolzen')
    await waehle(page.locator('#ve-vorlage'), 'drehteil')
    await page.keyboard.press('Control+s')
    const meldung = page.getByRole('status').filter({ hasText: '02-lagerbolzen.pdf abgelegt.' })
    await expect(meldung).toBeVisible()
    artikel = /5\d{7}/.exec(await meldung.innerText())?.[0] ?? ''
    expect(await amIndex(request, { artikel, index: 'A' } as Position)).toEqual(['02-lagerbolzen.pdf'])
    await expect(page.locator('#ve-zeichnungsnummer')).toHaveValue('')
  } finally {
    if (artikel) await artikelLoeschen(request, artikel)
  }
})
