import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import type { APIRequestContext, Locator, Page } from '@playwright/test'
import { artikelLoeschen, demoKalkulation, expect, listenzeilen, mitDatenbank, OHNE_DB, openKalkulationBearbeiten, test, testnummer, waehle } from './fixtures'

// Dokumente (Modul dms) am Zeichnungsindex (MM02/MM03/MM05) und an der Kalkulation (KA02), Demomandant 900. Die beiden Zeichnungen
// sind frei erfunden.
const ORDNER = path.join(path.dirname(fileURLToPath(import.meta.url)), 'dateien')
const PLATTE = path.join(ORDNER, '03-halteplatte.pdf')
const BOLZEN = path.join(ORDNER, '02-lagerbolzen.pdf')

test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

const karte = (page: Page) => page.locator('.tw-card').filter({ has: page.locator('#card-dokumente') })
const zeile = (page: Page, name: string) => page.getByRole('list', { name: 'Dokumente', exact: true }).getByRole('listitem').filter({ hasText: name }).first()

/** Dateien wie aus dem Dateimanager loslassen bzw. einfügen (Browser erlauben das nur über erzeugte Ereignisse). */
async function uebergib(ziel: Locator, art: 'drop' | 'paste', dateien: { name: string; inhalt: Buffer; typ?: string }[]) {
  const daten = await ziel.page().evaluateHandle((l) => {
    const d = new DataTransfer()
    for (const { name, b64, typ } of l) d.items.add(new File([Uint8Array.from(atob(b64), (z) => z.charCodeAt(0))], name, { type: typ }))
    return d
  }, dateien.map((d) => ({ name: d.name, b64: d.inhalt.toString('base64'), typ: d.typ ?? '' })))
  if (art === 'drop') for (const typ of ['dragenter', 'dragover', 'drop']) await ziel.dispatchEvent(typ, { dataTransfer: daten })
  else await ziel.evaluate((e, clipboardData) => e.dispatchEvent(new ClipboardEvent('paste', { clipboardData, bubbles: true, cancelable: true })), daten)
}

async function vorartikel(request: APIRequestContext, kennung: string): Promise<string> {
  const r = await request.post('/api/material/vorartikel', { data: { kunde: `Demokunde ${kennung}`, zeichnungsnummer: `DMS-${kennung}`, index: 'A', bezeichnung: 'E2E Halteplatte', vorlage: 'fraesteil' } })
  expect(r.status()).toBe(201)
  return ((await r.json()) as { artikel: string }).artikel
}

test.describe('als Vertrieb', () => {
  test.use({ rolle: 'vertrieb' })

  test('MM05: Teil samt Zeichnung in einem Zug erfassen', async ({ page, browser }, info) => {
    const kennung = testnummer(info)
    let nummer = ''
    try {
      await page.goto('/#/vorartikel')
      await expect(page.locator('#va-suche')).toBeFocused()
      await page.keyboard.press('Insert')
      await expect(page.locator('#ve-kunde')).toBeFocused()
      // Erst mit den erlaubten Endungen sagt schon das Ablegen, was nicht angenommen wird; sonst sagt es das Anlegen.
      await expect(page.getByTestId('ve-dateien-dateien')).toHaveAttribute('accept', /\.pdf/)
      await uebergib(page.getByTestId('ve-dateien'), 'drop', [{ name: 'Halteplatte.pdf', inhalt: fs.readFileSync(PLATTE) }, { name: 'virus.exe', inhalt: Buffer.from('MZ') }])
      await expect(page.getByRole('list', { name: 'Dateien zum Teil' }).getByRole('listitem')).toHaveCount(1)
      await expect(page.getByText('virus.exe: Dateien mit der Endung .exe werden nicht angenommen.')).toBeVisible()
      await page.locator('#ve-kunde').fill(`Demokunde ${kennung}`)
      await page.locator('#ve-zeichnungsnummer').fill(`DMS-${kennung}`)
      await page.locator('#ve-index').fill('03')
      await waehle(page.locator('#ve-vorlage'), 'fraesteil')
      await page.locator('#ve-bezeichnung').fill('E2E Halteplatte')
      await page.keyboard.press('Control+s')
      const meldung = page.getByRole('status').filter({ hasText: /Vorartikel 5\d{7} angelegt/ })
      await expect(meldung).toContainText('Halteplatte.pdf abgelegt.')
      nummer = /5\d{7}/.exec(await meldung.innerText())?.[0] ?? ''
      await expect(page.getByRole('list', { name: 'Dateien zum Teil' })).toHaveCount(0)

      await meldung.getByRole('link', { name: 'Artikel öffnen' }).click()
      await expect(page.getByRole('heading', { name: 'Dokumente zu Index 03' })).toBeVisible()
      await expect(zeile(page, 'Halteplatte.pdf')).toContainText('Version 1 · 33 KB')
      // Der Vertrieb legt ab, entfernt aber nicht.
      await expect(karte(page).getByRole('button', { name: 'Neue Version von Halteplatte.pdf' })).toBeVisible()
      await expect(karte(page).getByRole('button', { name: /entfernen/ })).toHaveCount(0)
      // Aus der Arbeitsliste führt sein Weg in die Anzeige (MM03); eine neue Fassung legt er auch dort ab.
      await page.goto('/#/vorartikel')
      await page.locator('#va-suche').fill(kennung)
      await page.getByRole('link', { name: nummer, exact: true }).click()
      await expect(page.locator('.tw-objhead-sub')).toContainText('MM03')
      await uebergib(zeile(page, 'Halteplatte.pdf'), 'drop', [{ name: 'Halteplatte neu.pdf', inhalt: fs.readFileSync(BOLZEN) }])
      await expect(karte(page).getByText('Halteplatte neu.pdf ist jetzt Version 2.')).toBeVisible()
    } finally {
      const admin = await browser.newContext({ storageState: 'test-results/.auth/admin.json', baseURL: info.project.use.baseURL, extraHTTPHeaders: { 'X-TW-Anfrage': '1' } })
      if (nummer) await artikelLoeschen(admin.request, nummer)
      await admin.close()
    }
  })

  test('KA02: weder Karte noch Zähler, der Server nennt die Dokumente nicht (Einkaufspreise)', async ({ page, request }) => {
    const nummer = await demoKalkulation(request)
    await openKalkulationBearbeiten(page, nummer)
    await expect(karte(page)).toHaveCount(0)
    await expect(page.getByRole('button', { name: /^Dokumente/ })).toHaveCount(0)
    expect((await request.get(`/api/dms/dokumente?modul=kalkulation&objektart=Kalkulation&schluessel=${nummer}`)).status()).toBe(404)
  })
})

test.describe('als Arbeitsvorbereitung', () => {
  test.use({ rolle: 'av', expectedConsoleErrors: [/status of 400/] })

  test('mehrere Dateien, neue Version, Einfügen, Ansicht, Art, Freigabe schreibt fest, Entfernen', async ({ page, request }, info) => {
    const nr = await vorartikel(request, testnummer(info))
    try {
      await page.goto(`/#/artikel/${nr}`)
      const k = karte(page)
      await expect(k.getByText('Noch keine Dokumente.')).toBeVisible()
      // Mehrere auf einmal; eine passt nicht und hält die anderen nicht auf.
      await uebergib(page.getByTestId('dokumente'), 'drop', [
        { name: 'Halteplatte.pdf', inhalt: fs.readFileSync(PLATTE) }, { name: 'Halteplatte.stp', inhalt: Buffer.from('ISO-10303-21;\nHEADER;\n') },
        { name: 'falsch.pdf', inhalt: Buffer.from('<html><script>alert(1)</script>') }, { name: 'Anfrage.eml', inhalt: Buffer.from('From: kunde\r\nSubject: Anfrage\r\n\r\nBitte anbieten.') },
      ])
      await expect(k.getByText('Eine Datei nicht abgelegt.')).toBeVisible()
      await expect(k.getByText(/falsch\.pdf: Der Inhalt passt nicht zur Endung \.pdf\. 3 Dokumente abgelegt\./)).toBeVisible()
      await expect(k.getByRole('combobox', { name: 'Dokumentart Halteplatte.stp' })).toContainText('STEP')
      await expect(k.getByRole('combobox', { name: 'Dokumentart Anfrage.eml' })).toContainText('E-Mail')

      // Neue Version über den Knopf, auch mit anderem Dateinamen; die alte bleibt erreichbar.
      const wahl = page.waitForEvent('filechooser')
      await k.getByRole('button', { name: 'Neue Version von Halteplatte.pdf' }).click()
      await (await wahl).setFiles(BOLZEN)
      await expect(k.getByText('02-lagerbolzen.pdf ist jetzt Version 2.')).toBeVisible()
      await zeile(page, '02-lagerbolzen.pdf').getByText('Eine frühere Version').click()
      await expect(zeile(page, '02-lagerbolzen.pdf').getByText('Halteplatte.pdf · 33 KB')).toBeVisible()

      // Bildschirmfoto einfügen; Tabellenzellen mit Bild daneben sind Text und werden nicht abgelegt.
      const png = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==', 'base64')
      await uebergib(page.locator('body'), 'paste', [{ name: 'image.png', inhalt: png, typ: 'image/png' }])
      await expect(k.getByText(/Einfügung .*\.png abgelegt\./)).toBeVisible()
      await zeile(page, 'Einfügung').getByRole('button', { name: /^Einfügung.*png$/ }).click()
      const dialog = page.getByRole('dialog', { name: /^Einfügung.*Version 1$/ })
      await expect(dialog.getByRole('img')).toHaveJSProperty('naturalWidth', 1)
      await page.keyboard.press('Escape')
      await expect(dialog).toBeHidden()
      await waehle(k.getByRole('combobox', { name: /^Dokumentart Einfügung/ }), 'Zeugnis')
      await expect(k.getByText(/Einfügung .* ist jetzt Zeugnis\./)).toBeVisible()

      // Index freigeben: ab jetzt nur mit Grund.
      await page.getByRole('button', { name: 'Index A freigeben' }).click()
      await expect(page.getByText('Index A freigegeben.')).toBeVisible()
      await expect(k.getByText(/^Index A ist freigegeben: Zeichnung und STEP sind festgeschrieben\./)).toBeVisible()
      await uebergib(zeile(page, '02-lagerbolzen.pdf'), 'drop', [{ name: 'Halteplatte-neu.pdf', inhalt: fs.readFileSync(PLATTE) }])
      const frage = page.getByRole('alertdialog', { name: 'Freigegebene Zeichnung ersetzen?' })
      await frage.getByRole('textbox', { name: 'Grund' }).fill('falsche Datei abgelegt')
      await frage.getByRole('button', { name: 'Ersetzen' }).click()
      await expect(k.getByText('Halteplatte-neu.pdf ist jetzt Version 3.')).toBeVisible()
      await expect(zeile(page, 'Halteplatte-neu.pdf')).toContainText('Ersetzt: falsche Datei abgelegt')

      await k.getByRole('button', { name: 'Anfrage.eml entfernen' }).click()
      const weg = page.getByRole('alertdialog', { name: 'Anfrage.eml entfernen?' })
      await weg.getByRole('textbox', { name: 'Grund' }).fill('gehört zur Kalkulation')
      await weg.getByRole('button', { name: 'Entfernen' }).click()
      await expect(k.getByText('Anfrage.eml entfernt.')).toBeVisible()
      await k.getByRole('checkbox', { name: 'Entfernte anzeigen' }).check()
      await expect(zeile(page, 'Anfrage.eml')).toContainText('gehört zur Kalkulation')

      // Neuer Index beginnt leer, der alte behält seinen Stand; MM03 zeigt den aktuellen und nimmt nichts an.
      await page.locator('#ix-index').fill('B')
      await page.locator('#ix-aenderungsgrund').fill('Bohrung größer')
      await page.getByRole('button', { name: 'Neuer Index' }).click()
      await expect(page.getByRole('heading', { name: 'Dokumente zu Index B' })).toBeVisible()
      await expect(k.getByText('Noch keine Dokumente.')).toBeVisible()
      await page.goto(`/#/artikel-anzeigen/${nr}`)
      await expect(page.getByRole('heading', { name: 'Dokumente zu Index A' })).toBeVisible()
      await expect(zeile(page, 'Halteplatte-neu.pdf')).toBeVisible()
      await expect(page.getByTestId('dokumente')).toHaveCount(0)
    } finally {
      await artikelLoeschen(request, nr)
    }
  })

  test('große Datei über Kestrel, danach neben der Fläche losgelassen: die Seite bleibt', async ({ page, request }, info) => {
    const nr = await vorartikel(request, testnummer(info))
    try {
      await page.goto(`/#/artikel/${nr}`)
      const k = karte(page)
      await expect(k.getByText('Noch keine Dokumente.')).toBeVisible()
      const gross = Buffer.alloc(35 * 1024 * 1024, 'x')
      gross.write('%PDF-1.7\n')
      const datei = info.outputPath('gross.pdf')
      fs.writeFileSync(datei, gross)
      await page.getByTestId('dokumente-dateien').setInputFiles(datei)
      await expect(k.getByText('gross.pdf abgelegt.')).toBeVisible({ timeout: 40_000 })
      await expect(zeile(page, 'gross.pdf')).toContainText('35,0 MB')
      const [d] = ((await (await request.get(`/api/dms/dokumente?modul=material&objektart=Artikelindex&schluessel=${nr}%2FA`)).json()) as { dokumente: { id: string }[] }).dokumente
      expect((await (await request.get(`/api/dms/dokumente/${d?.id ?? ''}/versionen/1/inhalt`)).body()).equals(gross)).toBe(true)

      const verhindert = await page.evaluate(() => {
        const dataTransfer = new DataTransfer()
        dataTransfer.items.add(new File(['x'], 'x.pdf'))
        return !document.querySelector('h1')?.dispatchEvent(new DragEvent('drop', { dataTransfer, bubbles: true, cancelable: true }))
      })
      expect(verhindert).toBe(true)
      await expect(zeile(page, 'x.pdf')).toHaveCount(0)
    } finally {
      await artikelLoeschen(request, nr)
    }
  })

  test('Freigabe aus MM05: die Zeichnung steht neben den Angaben', async ({ page, request }, info) => {
    const nr = await vorartikel(request, testnummer(info))
    try {
      await page.goto(`/#/vorartikel/${nr}`)
      await expect(page.getByRole('heading', { name: 'Dokumente zu Index A' })).toBeVisible()
      await page.getByTestId('dokumente-dateien').setInputFiles([PLATTE, BOLZEN])
      await expect(karte(page).getByText('2 Dokumente abgelegt.')).toBeVisible()
    } finally {
      await artikelLoeschen(request, nr)
    }
  })
})

test.describe('als Kalkulator', () => {
  test.use({ rolle: 'kalkulator' })

  test('KA02: Anfrage ablegen, ungesicherte Eingaben bleiben, dieselbe Datei nur einmal', async ({ page, request }) => {
    const beispiel = (await (await request.get('/api/kalkulation/beispiel/auftrag')).json()) as object
    const k = (await (await request.post('/api/kalkulation', { data: { ...beispiel, bezeichnung: 'E2E Dokumente' } })).json()) as { id: string; nummer: number }
    try {
      await openKalkulationBearbeiten(page, k.nummer)
      await page.getByRole('textbox', { name: /^Bezeichnung/ }).first().fill('E2E Dokumente geändert')
      await page.getByTestId('dokumente-dateien').setInputFiles(PLATTE)
      await expect(karte(page).getByText('03-halteplatte.pdf abgelegt.')).toBeVisible()
      await page.getByTestId('dokumente-dateien').setInputFiles(PLATTE)
      await expect(karte(page).getByText('03-halteplatte.pdf liegt hier schon, nichts geändert.')).toBeVisible()
      await expect(page.getByRole('textbox', { name: /^Bezeichnung/ }).first()).toHaveValue('E2E Dokumente geändert')
    } finally {
      const [z] = await listenzeilen<{ id: string }>(request, `/api/kalkulation?nummer=${k.nummer}`)
      if (z) await request.delete(`/api/kalkulation/${z.id}`)
    }
  })
})
