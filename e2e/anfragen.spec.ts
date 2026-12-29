import { readFile } from 'node:fs/promises'
import type { Page } from '@playwright/test'
import { aktion, AN, anfrageLoeschen, anfragePerApi, bunteAnfrage, fuegeEin, kalkuliere, leseMappe, liste, TEILE } from './anfrage-ansichten'
import { authDatei } from './anmeldung-zustand'
import { datei, schriftfeld } from './zeichnungsdateien'
import { artikelLoeschen, bestaetige, expect, mitDatenbank, OHNE_DB, tcodeFeld, test, testnummer, vorartikelPerApi, waehle } from './fixtures'

// Anfragemappe (KA21–KA23) gegen den Host mit Datenbank, Demomandant 900. Jede Mappe trägt einen eigenen Kunden und wird am Ende weggeräumt.
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

const zeile = (page: Page, nr: number) => page.locator(`[data-position="${nr}"]`)
/** Hält einen Abruf an, bis der Test ihn mit `auf` weiterlässt. */
const schranke = () => { let auf = () => {}; const offen = new Promise<void>((r) => { auf = r }); return { offen, auf } }
const nummerAus = async (page: Page) => Number(/1\d{6}/.exec(await page.getByRole('heading', { level: 1 }).innerText())?.[0])
const befehl = async (page: Page, nr: number, name: string | RegExp) => {
  await page.getByRole('button', { name: `Befehle zu Position ${nr}` }).click()
  await page.getByRole('menuitem', { name }).click()
}

test.describe('Vertrieb', () => {
  test.use({ rolle: 'vertrieb', expectedConsoleErrors: [/status of 400/] })

  test('KA21: Liste einfügen und mit zwei Tasten übernehmen; zweimal einfügen ändert nichts', async ({ page, request }, info) => {
    const kennung = testnummer(info)
    let nummer = 0
    try {
      await page.goto('/#/')
      await tcodeFeld(page).fill('/nKA21')
      await tcodeFeld(page).press('Enter')
      await expect(page.locator('#an-kunde')).toBeFocused()
      await page.keyboard.type(`Demokunde ${kennung}`)
      await page.keyboard.press('Tab')
      await page.keyboard.type('RFQ-1')
      await page.locator('#an-staffel').fill('10 50 200')
      await fuegeEin(page, liste(kennung))
      const vorschau = page.getByRole('region', { name: 'Vorschau: 5 Zeilen' })
      await expect(vorschau.locator('.tw-card-head [role="status"]')).toHaveText('5 neu')
      await expect(vorschau.getByText('Spalten: 5 von 6 zugeordnet (Tabulator, mit Überschriften)')).toBeVisible()
      await expect(vorschau.getByText('Index offen: wird als Rückfrage angelegt')).toBeVisible()
      await page.keyboard.press('Control+Enter')

      await expect(page.getByRole('status').filter({ hasText: '5 Positionen angelegt.' })).toBeVisible()
      nummer = await nummerAus(page)
      await expect(page).toHaveURL(new RegExp(`#/anfragen/${nummer}$`))
      await expect(zeile(page, 1)).toContainText('Drehteil')
      await expect(zeile(page, 3)).toContainText('Frästeil')
      await expect(zeile(page, 4)).toContainText('Index offen')
      await expect(zeile(page, 4)).toContainText('Rückfrage: Index fehlt auf der Zeichnung')

      // Dieselbe Liste noch einmal: alles schon da, nichts zu übernehmen.
      await fuegeEin(page, liste(kennung))
      await expect(page.getByText('5 übersprungen')).toBeVisible()
      await expect(page.locator('#an-uebernehmen')).toBeDisabled()
      await page.getByRole('button', { name: 'Verwerfen' }).click()

      // Eine Zeile von Hand: Einfg, tippen, Enter, übernehmen.
      await page.keyboard.press('Insert')
      await page.keyboard.type(`${kennung}-77`)
      await page.keyboard.press('Tab')
      await page.keyboard.type('A')
      await page.keyboard.press('Tab')
      await page.keyboard.type('Welle')
      await page.keyboard.press('Enter')
      await expect(page.getByRole('region', { name: 'Vorschau: 1 Zeile' }).locator('.tw-card-head [role="status"]')).toHaveText('1 neu')
      await page.keyboard.press('Control+Enter')
      await expect(zeile(page, 6)).toContainText('Welle')
    } finally {
      if (nummer) await anfrageLoeschen(request, nummer)
    }
  })

  test('KA21: Teile eintippen; nichts entsteht nebenbei, und die Vorschau sagt vorher, was kommt', async ({ page }, info) => {
    const kennung = testnummer(info)
    await page.goto('/#/anfrage-anlegen')
    await page.locator('#an-kunde').fill(`Demokunde ${kennung}`)
    const feld = page.getByLabel('Zeilen eintippen oder aus Tabelle oder CSV einfügen')
    await feld.click()
    await page.keyboard.type('1, 2, 3, 4')
    await expect(feld).toHaveValue('1, 2, 3, 4')
    await expect(page.getByRole('heading', { name: /^Vorschau/ })).toHaveCount(0)
    await page.keyboard.press('Control+Enter')
    await expect(page.getByRole('region', { name: 'Vorschau: 1 Zeile' })).toContainText('Die Zeilen bestehen nur aus Zahlen.')
    await expect(feld).toHaveValue('')
    await page.getByRole('button', { name: 'Verwerfen' }).click()

    await feld.click()
    await page.keyboard.type(`${kennung}-1; A; Buchse; C45; 100`)
    await page.keyboard.press('Enter')
    await page.keyboard.type(`${kennung}-2; B; Bolzen; C45; 50`)
    await page.keyboard.press('Control+Enter')
    const vorschau = page.getByRole('region', { name: 'Vorschau: 2 Zeilen' })
    await expect(vorschau).toContainText('Es entstehen 2 Positionen: 2 neue Vorartikel.')
    await expect(vorschau.getByLabel('Zeichnung, Zeile 2', { exact: true })).toHaveValue(`${kennung}-2`)
    await expect(vorschau.getByLabel('Bezeichnung, Zeile 2', { exact: true })).toHaveValue('Bolzen')
    await expect(page.locator('#an-uebernehmen')).toBeEnabled()
  })

  test('Fehler stehen an der Zeile, bis dahin ist nichts angelegt; Spalten lassen sich umordnen', async ({ page, request }, info) => {
    const kennung = testnummer(info)
    let nummer = 0
    try {
      await page.goto('/#/anfrage-anlegen')
      await page.locator('#an-kunde').fill(`Demokunde ${kennung}`)
      // Ohne Überschriften und in fremder Reihenfolge; die zweite Zeile hat ein unlesbares Gewicht.
      await fuegeEin(page, `Buchse\t${kennung}-1\tA\t1,5 kg\nBolzen\t${kennung}-2\tB\tschwer`)
      const vorschau = page.getByRole('region', { name: 'Vorschau: 2 Zeilen' })
      await vorschau.locator('summary').click()
      await waehle(vorschau.getByLabel('Spalte 4'), 'Gewicht')
      await expect(vorschau.getByText('„schwer“ ist kein Gewicht (z. B. 1,41 kg).')).toBeVisible()
      await expect(vorschau.locator('.tw-card-head [role="status"]')).toHaveText('1 neu, 1 mit Fehler')
      await expect(page.locator('#an-uebernehmen')).toBeDisabled()
      await page.keyboard.press('Control+Enter')
      expect(((await (await request.get(`${AN}?suche=${kennung}`)).json()) as { treffer: number }).treffer).toBe(0)

      await vorschau.getByLabel('Gewicht, Zeile 2').fill('0,8')
      await expect(vorschau.locator('.tw-card-head [role="status"]')).toHaveText('2 neu')
      // Pfeil und Enter führen in dieselbe Spalte der nächsten Zeile.
      await vorschau.getByLabel('Bezeichnung, Zeile 1').press('ArrowDown')
      await expect(vorschau.getByLabel('Bezeichnung, Zeile 2', { exact: true })).toBeFocused()
      await page.locator('#an-uebernehmen').click()
      await expect(zeile(page, 2)).toContainText('Bolzen')
      nummer = await nummerAus(page)
    } finally {
      if (nummer) await anfrageLoeschen(request, nummer)
    }
  })

  test('40 Positionen in einem Zug', async ({ page, request }, info) => {
    const kennung = testnummer(info)
    let nummer = 0
    try {
      await page.goto('/#/anfrage-anlegen')
      await page.locator('#an-kunde').fill(`Demokunde ${kennung}`)
      await fuegeEin(page, liste(kennung, Array.from({ length: 40 }, (_, i) => [String(i + 1).padStart(3, '0'), 'A', `Buchse ${i + 1}`, 'S235JR', ''])))
      await expect(page.getByRole('region', { name: 'Vorschau: 40 Zeilen' }).locator('.tw-card-head [role="status"]')).toHaveText('40 neu')
      const start = Date.now()
      await page.keyboard.press('Control+Enter')
      await expect(zeile(page, 40)).toBeVisible()
      expect(Date.now() - start).toBeLessThan(8_000)
      nummer = await nummerAus(page)
      expect(new Set((await leseMappe(request, nummer)).positionen.map((p) => p.artikel)).size).toBe(40)
    } finally {
      if (nummer) await anfrageLoeschen(request, nummer)
    }
  })

  test('Zeichnungen nach Dateinamen zuordnen, Index nachreichen, Rückfrage beantworten', async ({ page, request, playwright, baseURL }, info) => {
    const kennung = testnummer(info)
    const m = await anfragePerApi(request, kennung)
    const kalkulator = await playwright.request.newContext({ baseURL, storageState: authDatei('kalkulator'), extraHTTPHeaders: { 'X-TW-Anfrage': '1' } })
    try {
      await aktion(kalkulator, m, 'Rueckfrage', 2, { grund: 'Mass', text: 'Passung am Ø 20?' })
      await page.goto(`/#/anfragen/${m.nummer}`)
      // Die Zeichnung trägt eine andere Nummer als ihr Dateiname: Der Widerspruch ist markiert, F4 nimmt die Position.
      const zeichnung = { ...(await datei('02-lagerbolzen.pdf')), name: `${kennung}-01_B.pdf` }
      await page.getByTestId('an-dateien-dateien').setInputFiles([zeichnung, datei('plan.pdf', schriftfeld({ Massstab: '1:10' }))])
      const vorschau = page.getByRole('region', { name: 'Vorschau: 2 Zeilen' })
      const nr = vorschau.getByLabel('Zeichnung, Zeile 1', { exact: true })
      await expect(nr).toHaveValue('MA-4711-02')
      await nr.focus()
      await expect(page.locator('.tw-an-blatt-feld')).toContainText(`Der Dateiname nennt Position 1 (${kennung}-01).`)
      await nr.press('F4')
      await expect(nr).toHaveValue(`${kennung}-01`)
      await vorschau.getByLabel('Index, Zeile 1', { exact: true }).fill('B')
      await expect(vorschau.getByText('schon in der Anfrage')).toBeVisible()
      // Der Plan gehört zu keinem Teil.
      await vorschau.getByRole('button', { name: /^Datei plan\.pdf/ }).click()
      await page.getByRole('menuitem', { name: /von Hand zuordnen/ }).click()
      await expect(page.locator('#an-uebernehmen')).toBeEnabled()
      await page.keyboard.press('Control+Enter')
      await expect(page.getByText('Eine Datei hängt am Artikel.')).toBeVisible()
      const dateien = page.getByRole('region', { name: '1 Datei zuordnen' })
      await expect(dateien.getByRole('button', { name: 'Ablegen' })).toBeDisabled()
      await waehle(dateien.getByRole('combobox', { name: 'Ziel für plan.pdf' }), 'anfrage')
      await dateien.getByRole('button', { name: 'Ablegen' }).click()
      await expect(page.getByText('plan.pdf abgelegt.')).toBeVisible()
      await expect(page.getByRole('region', { name: 'Unterlagen der Anfrage' })).toContainText('plan.pdf')
      const p1 = m.positionen[0]
      const dokumente = (await (await request.get(`/api/dms/dokumente?modul=material&objektart=Artikelindex&schluessel=${p1?.artikel}/${p1?.index}`)).json()) as { dokumente: { dateiname: string }[] }
      expect(dokumente.dokumente.map((d) => d.dateiname)).toEqual([`${kennung}-01_B.pdf`])

      await befehl(page, 4, 'Index nachreichen')
      await page.getByRole('dialog').getByLabel('Index').fill('D')
      await page.keyboard.press('Enter')
      await expect(zeile(page, 4)).toContainText('Antwort von Demo Vertrieb: Index D')
      await expect(zeile(page, 4)).not.toContainText('Index offen')
      await befehl(page, 2, 'Rückfrage beantworten')
      await page.getByRole('dialog').getByLabel('Antwort').fill('h6')
      await page.getByRole('dialog').getByRole('button', { name: 'Antworten' }).click()
      await expect(zeile(page, 2)).toContainText('Antwort von Demo Vertrieb: h6')
      await expect(page.getByRole('group', { name: 'Offene Rückfragen' })).toContainText('0')
    } finally {
      await anfrageLoeschen(kalkulator, m.nummer)
      await kalkulator.dispose()
    }
  })

  test('Weggelassen und übernommen, bevor das Bild da ist: kein Abruf ins Leere, keine Meldung über ein fehlendes Bild', async ({ page, request }, info) => {
    const kennung = testnummer(info)
    let nummer = 0
    try {
      await page.goto('/#/anfrage-anlegen')
      await page.locator('#an-kunde').fill(`Demokunde ${kennung}`)
      // Langsamer Server: Jedes Bild wird erst nach dem nächsten Schritt geholt, dann liegt die Datei nicht mehr im Eingang.
      let weiter = schranke()
      const abgebrochen: string[] = []
      page.on('requestfailed', (r) => { if (r.url().includes('/seite/')) abgebrochen.push(r.url()) })
      await page.route('**/seite/*', async (r) => { await weiter.offen; await r.continue().catch(() => undefined) })
      const zeichnung = (nr: string) => datei(`${kennung}-${nr}.pdf`, schriftfeld({ Zeichnungsnummer: `${kennung}-${nr}`, Index: 'A', Benennung: 'Bolzen', Werkstoff: 'S235JR' }))
      const abruf = () => page.waitForRequest('**/seite/*')
      const eingang = page.getByTestId('an-dateien-dateien')
      const erstes = abruf()
      await eingang.setInputFiles([zeichnung('01')])
      await erstes
      const geloescht = page.waitForResponse((r) => r.request().method() === 'DELETE' && r.url().includes('/eingang/'))
      await page.getByRole('button', { name: 'Verwerfen' }).click()
      await geloescht
      weiter.auf()
      await expect.poll(() => abgebrochen.length).toBe(1)

      weiter = schranke()
      const zweites = abruf()
      await eingang.setInputFiles([zeichnung('02')])
      await zweites
      await expect(page.getByRole('region', { name: 'Vorschau: 1 Zeile' }).locator('.tw-card-head [role="status"]')).toHaveText('1 neu')
      // Die Antwort auf das Anlegen bleibt aus, bis das Bild hätte kommen müssen: So lange steht die Vorschau noch da.
      const angelegt = schranke()
      await page.route('**/api/kalkulation/anfragen', async (r) => {
        if (r.request().method() !== 'POST') return r.fallback()
        const antwort = await r.fetch()
        weiter.auf()
        await angelegt.offen
        return r.fulfill({ response: antwort })
      })
      await page.keyboard.press('Control+s')
      await expect.poll(() => abgebrochen.length).toBe(2)
      await expect(page.getByText('gibt es kein Bild')).toHaveCount(0)
      angelegt.auf()
      await expect(page.getByText('Eine Datei hängt am Artikel.')).toBeVisible()
      nummer = await nummerAus(page)
    } finally {
      if (nummer) await anfrageLoeschen(request, nummer)
    }
  })

  test('Vertrieb kalkuliert nicht: keine Befehle dafür, Zeile öffnet die Angaben; Staffelübersicht ohne Kosten', async ({ page, playwright, baseURL }, info) => {
    const kalkulator = await playwright.request.newContext({ baseURL, storageState: authDatei('kalkulator'), extraHTTPHeaders: { 'X-TW-Anfrage': '1' } })
    const m = await bunteAnfrage(kalkulator, testnummer(info))
    try {
      await page.goto(`/#/anfragen/${m.nummer}`)
      await expect(zeile(page, 6)).toContainText('Nicht machbar: Verfahren nicht im Haus: Verzahnen')
      await expect(page.getByRole('button', { name: /^Kalkulieren ab/ })).toHaveCount(0)
      await page.getByRole('button', { name: 'Befehle zu Position 3' }).click()
      await expect(page.getByRole('menuitem')).toHaveText(['Rückfrage beantworten', 'Angaben und Mengen', 'Aus der Anfrage entfernen'])
      await page.keyboard.press('Escape')
      await zeile(page, 5).getByText('Abdeckblech').click()
      const dialog = page.getByRole('dialog', { name: /^Position 5:/ })
      await dialog.getByLabel('Eigene Staffelmengen').fill('25 100')
      await dialog.getByLabel('Unsere Lieferzeit').fill('15')
      await dialog.getByRole('button', { name: 'Sichern' }).click()
      await expect(zeile(page, 5)).toContainText('Eigene Vorgabe: 25 / 100 Stk')

      await page.getByRole('link', { name: 'Staffelübersicht' }).click()
      const tabelle = page.getByRole('table', { name: 'Preise je Menge' })
      await expect(tabelle.getByRole('columnheader')).toHaveText(['Pos.', 'Zeichnung, Index', 'Bezeichnung', 'Status', 'je Stk', '10 Stk', '25 Stk', '50 Stk', '100 Stk', '200 Stk', 'Einmalkosten', 'Termin'])
      await expect(tabelle.getByRole('row').nth(1)).toContainText('Spanndorn')
      await expect(page.getByText(/Herstellkosten|Selbstkosten/)).toHaveCount(0)
      const laden = page.waitForEvent('download')
      await page.getByRole('link', { name: 'Als CSV speichern' }).click()
      const csv = await readFile(await (await laden).path(), 'utf8')
      expect(csv.split('\r\n')[0]).toContain('Preis in € bei 10 Stk;Preis in € bei 25 Stk')
      expect(csv).toContain('nicht machbar')
      await page.keyboard.press('F3')
      await expect(page.getByRole('heading', { level: 1, name: new RegExp(`^Anfrage ${m.nummer}`) })).toBeVisible()
    } finally {
      await anfrageLoeschen(kalkulator, m.nummer)
      await kalkulator.dispose()
    }
  })

  test('Abschluss mit Grund, danach nur Anzeige; wieder öffnen', async ({ page, request }, info) => {
    const m = await anfragePerApi(request, testnummer(info), {}, TEILE.slice(0, 1))
    try {
      await page.goto(`/#/anfragen/${m.nummer}`)
      await page.getByRole('button', { name: 'Abschließen' }).click()
      await page.getByRole('menuitem', { name: 'Von uns abgelehnt …' }).click()
      const dialog = page.getByRole('dialog')
      await dialog.getByRole('button', { name: 'Ablehnen' }).click()
      await expect(dialog.getByText('Einen Grund wählen.')).toBeVisible()
      await waehle(dialog.locator('#an-grund'), 'Kapazitaet')
      await dialog.getByRole('button', { name: 'Ablehnen' }).click()
      // Der Hinweis der Seite, nicht das Feld im noch offenen Dialog und nicht die Zeile im Änderungsprotokoll.
      await expect(page.getByRole('status').filter({ hasText: 'Abgelehnt am' })).toContainText('Keine Kapazität')
      await expect(dialog).toHaveCount(0)
      await expect(page.locator('#an-liste')).toHaveCount(0)
      await page.getByRole('button', { name: 'Wieder öffnen' }).click()
      await expect(page.locator('#an-liste')).toBeVisible()
    } finally {
      await anfrageLoeschen(request, m.nummer)
    }
  })

  test('MM05 kennt die Zeichnung schon beim Tippen und nennt ihren Preis', async ({ page, playwright, baseURL }, info) => {
    const kennung = testnummer(info)
    const kalkulator = await playwright.request.newContext({ baseURL, storageState: authDatei('kalkulator'), extraHTTPHeaders: { 'X-TW-Anfrage': '1' } })
    const m = await anfragePerApi(kalkulator, kennung, {}, TEILE.slice(0, 1))
    try {
      await kalkuliere(kalkulator, m, 1)
      await page.goto('/#/vorartikel')
      await expect(page.locator('#va-suche')).toBeFocused()
      await page.keyboard.press('Insert')
      await page.locator('#ve-kunde').fill(`Demokunde ${kennung}`)
      await page.locator('#ve-zeichnungsnummer').fill(`${kennung} 01`.toLowerCase())
      await expect(page.getByText(`Zeichnung schon bekannt: Artikel ${m.positionen[0]?.artikel} Passbuchse Ø 40 × 25.`)).toBeVisible()
      await expect(page.getByText(/Schon kalkuliert: \d+\/1 Index B, nicht freigegeben, von heute, [\d,.]+ € je Stk bei 50 Stk/)).toBeVisible()
      await expect(page.locator('#ve-bezeichnung')).toHaveValue('Passbuchse Ø 40 × 25')
      await expect(page.locator('#ve-vorlage')).toHaveText(/Drehteil/)
      await page.locator('#ve-index').fill('C')
      await page.keyboard.press('Control+s')
      await expect(page.getByRole('status').filter({ hasText: 'Index C ist als neuer Index ergänzt' })).toContainText('Index B ist schon kalkuliert')
    } finally {
      await anfrageLoeschen(kalkulator, m.nummer)
      await kalkulator.dispose()
    }
  })

  test('MM05: „Index offen“ erfassen und nachreichen', async ({ page, request }, info) => {
    const nummer = await vorartikelPerApi(request, testnummer(info), { index: 'offen' })
    try {
      await page.goto(`/#/vorartikel?suche=${nummer}`)
      const z = page.getByRole('table', { name: 'Vorartikelliste' }).getByRole('row').filter({ hasText: nummer })
      await expect(z).toContainText('Index offen')
      await z.getByRole('button', { name: `Index nachreichen, Artikel ${nummer}` }).click()
      await page.getByRole('alertdialog').getByLabel('Index').fill('B')
      await page.keyboard.press('Enter')
      await expect(z).toContainText('B in Arbeit')
    } finally {
      await artikelLoeschen(request, nummer)
    }
  })
})

test.describe('Kalkulation', () => {
  test.use({ rolle: 'kalkulator', expectedConsoleErrors: [/status of 409/] })

  test('F8 und Strg+Enter führen durch die Positionen, F3 zurück zur Anfrage', async ({ page, request }, info) => {
    const m = await anfragePerApi(request, testnummer(info), {}, TEILE.slice(0, 3))
    try {
      await page.goto(`/#/anfragen/${m.nummer}`)
      await expect(zeile(page, 3)).toBeVisible()
      await page.keyboard.press('F8')
      for (const [i, nr] of [1, 2].entries()) {
        await expect(page.getByRole('group', { name: `Position ${nr} der Anfrage ${m.nummer}` })).toContainText(`noch ${3 - i} offen`)
        // Teil, Mengen und Gewicht stehen schon da.
        await expect(page.locator('#ka-artikel')).toHaveValue(m.positionen[i]?.artikel ?? '')
        await expect(page.locator('#losgroesse')).toHaveValue('50')
        await expect(page.locator('#ka-staffel')).toHaveValue('10 50 200')
        await expect(page.getByRole('textbox', { name: 'Fertiggewicht je Stück' })).toHaveValue(/^0,\d+$/)
        await page.getByRole('textbox', { name: 'Material je Stück' }).fill('2,50')
        const ag = page.getByRole('table', { name: 'Arbeitsgänge' })
        await ag.locator('[data-spalte~="platz"]').first().fill('3101')
        await expect(ag.getByRole('textbox', { name: /^Bezeichnung|Arbeitsgang/ }).first()).not.toHaveValue('')
        await ag.locator('[data-spalte~="te"]').first().fill('1,5')
        await page.keyboard.press('Control+Enter')
      }
      await expect(page.getByRole('group', { name: `Position 3 der Anfrage ${m.nummer}` })).toBeVisible()
      await page.keyboard.press('Alt+ArrowUp')
      await expect(page.getByRole('group', { name: `Position 2 der Anfrage ${m.nummer}` })).toContainText('kalkuliert')
      await page.keyboard.press('F3')
      await expect(page.getByRole('group', { name: 'Kalkuliert' })).toContainText('2 / 3')
      await expect(zeile(page, 1)).toContainText('Demo Kalkulator')
      await page.getByRole('checkbox', { name: 'nur meine (2)' }).check()
      await expect(zeile(page, 3)).toHaveCount(0)
    } finally {
      await anfrageLoeschen(request, m.nummer)
    }
  })

  test('Fremde Position ist schreibgeschützt, bis sie übernommen ist; der Kollege überschreibt nichts', async ({ page, browser, request, playwright, baseURL }, info) => {
    const m = await anfragePerApi(request, testnummer(info), {}, TEILE.slice(0, 2))
    const avApi = await playwright.request.newContext({ baseURL, storageState: authDatei('av'), extraHTTPHeaders: { 'X-TW-Anfrage': '1' } })
    const avKontext = await browser.newContext({ storageState: authDatei('av'), locale: 'de-DE', baseURL })
    try {
      const nummer = await kalkuliere(avApi, m, 1, { fertig: false })
      const av = await avKontext.newPage()
      await av.goto(`/#/anfragen/${m.nummer}/1`)
      await av.getByRole('textbox', { name: 'Material je Stück' }).fill('9,99')

      await page.goto(`/#/anfragen/${m.nummer}/1`)
      await expect(page.getByText(/Diese Position bearbeitet Demo Arbeitsvorbereitung/)).toBeVisible()
      await expect(page.locator('#losgroesse')).toBeDisabled()
      await page.getByRole('button', { name: 'Übernehmen', exact: true }).click()
      await expect(page.locator('#losgroesse')).toBeEnabled()
      await page.getByRole('textbox', { name: 'Material je Stück' }).fill('3,33')
      await page.keyboard.press('Control+s')
      await expect(page.getByText(`Kalkulation ${nummer} gesichert.`)).toBeVisible()

      await av.keyboard.press('Control+s')
      await expect(av.getByRole('main').getByRole('alert')).toContainText('Neu laden')
      await expect(page.getByRole('textbox', { name: 'Material je Stück' })).toHaveValue('3,33')
    } finally {
      await avKontext.close()
      await avApi.dispose()
      await anfrageLoeschen(request, m.nummer)
    }
  })

  test('Bekanntes Teil mit neuem Index: neue Version statt neuer Nummer, mit den Mengen der Anfrage', async ({ page, request }, info) => {
    const kennung = testnummer(info)
    const alt = await anfragePerApi(request, kennung, {}, TEILE.slice(0, 1))
    const nummer = await kalkuliere(request, alt, 1, { frei: true })
    const neu = await anfragePerApi(request, kennung, { staffelmengen: [5, 25], hauptmenge: 25 }, [['01', 'C', 'Passbuchse Ø 40 × 25', 'C45 (1.0503)', '0,150 kg']])
    try {
      await page.goto(`/#/anfragen/${neu.nummer}`)
      await expect(zeile(page, 1)).toContainText(`Index B ist schon kalkuliert: ${nummer}/1, freigegeben`)
      await zeile(page, 1).getByText('Passbuchse').click()
      await page.getByRole('button', { name: `Neue Version von ${nummer}` }).click()
      await expect(page.getByText(`Version ${nummer}/2 angelegt.`)).toBeVisible()
      await expect(page.locator('#losgroesse')).toHaveValue('25')
      await expect(page).toHaveURL(new RegExp(`#/anfragen/${neu.nummer}/1$`))
      expect((await leseMappe(request, neu.nummer)).positionen[0]).toMatchObject({ kalkulation: nummer, status: 'InArbeit', index: 'C' })
    } finally {
      await anfrageLoeschen(request, neu.nummer)
      await anfrageLoeschen(request, alt.nummer)
    }
  })

  test('Kopf gleichzeitig geändert: Meldung mit „Neu laden“, Position entfernen fragt nach', async ({ page, request }, info) => {
    const m = await anfragePerApi(request, testnummer(info), {}, TEILE.slice(0, 2))
    try {
      await page.goto(`/#/anfragen/${m.nummer}`)
      await page.locator('#an-staffel').fill('10 100')
      const kopf = { kunde: `Demokunde ${m.nummer}` }
      const kunde = ((await (await request.get(`${AN}/${m.nummer}`)).json()) as { kunde: string }).kunde
      expect((await request.put(`${AN}/${m.id}`, { data: { version: m.version, kopf: { ...kopf, kunde, kundenreferenz: 'Kollege' } } })).ok()).toBe(true)
      await page.keyboard.press('Control+s')
      await expect(page.getByRole('main').getByRole('alert')).toContainText('Nicht gesichert.')
      await page.getByRole('button', { name: 'Neu laden' }).click()
      await expect(page.getByText('Kundenreferenz Kollege')).toBeVisible()
      await befehl(page, 2, 'Aus der Anfrage entfernen')
      await bestaetige(page, 'Position 2 entfernen?', 'Entfernen')
      await expect(zeile(page, 2)).toHaveCount(0)
    } finally {
      await anfrageLoeschen(request, m.nummer)
      const zweite = m.positionen[1]
      if (zweite) await artikelLoeschen(request, zweite.artikel)
    }
  })

  for (const breite of [1024, 1280, 1707]) {
    test(`kein Überlauf der Seite bei ${breite} px`, async ({ page, request }, info) => {
      const m = await anfragePerApi(request, testnummer(info))
      try {
        await page.setViewportSize({ width: breite, height: 960 })
        for (const pfad of [`anfragen/${m.nummer}`, `anfragen/${m.nummer}/1`, `anfragen/${m.nummer}/staffel`, 'anfragen', 'anfrage-anlegen']) {
          await page.goto(`/#/${pfad}`)
          await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
          if (pfad === 'anfrage-anlegen') await fuegeEin(page, liste('X'))
          // Einmal mit der Liste, einmal mit einer Zeichnung daneben.
          if (pfad === `anfragen/${m.nummer}`) {
            await page.getByTestId('an-dateien-dateien').setInputFiles([await datei('02-lagerbolzen.pdf')])
            await expect(page.getByRole('heading', { name: 'Vorschau: 1 Zeile' })).toBeVisible()
          }
          await page.waitForLoadState('networkidle')
          expect(await page.evaluate(() => { const m = document.querySelector('.tw-main') ?? document.documentElement; return m.scrollWidth - m.clientWidth }), pfad).toBeLessThanOrEqual(0)
          if (pfad === `anfragen/${m.nummer}`) await page.getByRole('button', { name: 'Verwerfen' }).click()
        }
      } finally {
        await anfrageLoeschen(request, m.nummer)
      }
    })
  }
})

test.describe('nur lesen', () => {
  test.use({ rolle: 'lesen' })
  test('KA23 zeigt die Anfrage ohne Befehle; KA21 ist gesperrt', async ({ page, playwright, baseURL }, info) => {
    const vertrieb = await playwright.request.newContext({ baseURL, storageState: authDatei('vertrieb'), extraHTTPHeaders: { 'X-TW-Anfrage': '1' } })
    const m = await anfragePerApi(vertrieb, testnummer(info), {}, TEILE.slice(0, 2))
    try {
      await page.goto(`/#/t/KA23/${m.nummer}`)
      await expect(zeile(page, 1)).toBeVisible()
      await expect(page.getByRole('button', { name: /^Befehle zu/ })).toHaveCount(0)
      await expect(page.locator('#an-liste')).toHaveCount(0)
      await page.goto('/#/anfrage-anlegen')
      await expect(page.getByText('kalkulation.anfrage.aendern')).toBeVisible()
    } finally {
      await anfrageLoeschen(vertrieb, m.nummer)
      await vertrieb.dispose()
    }
  })
})
