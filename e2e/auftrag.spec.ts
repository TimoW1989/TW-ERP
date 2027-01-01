import type { Browser, Page } from '@playwright/test'
import { authDatei } from './anmeldung-zustand'
import { anfrageLoeschen } from './anfrage-ansichten'
import { anfrageZumAnbieten, raeumeAngeboteWeg, VA } from './angebot-ansichten'
import { VO } from './auftrag-ansichten'
import { alsAdmin, bestaetige, expect, mitDatenbank, OHNE_DB, tcodeFeld, test, waehle } from './fixtures'

// Kundenauftrag und Auftragsbestätigung als Vertrieb und Arbeitsvorbereitung, mit gezählten Eingaben und Klicks (Konzept Auftrag, Abschnitt 11). Bestätigte Aufträge bleiben als Nachweis stehen.
test.use({ rolle: 'vertrieb' })
test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

const kennung = () => `VO${Date.now().toString(36).toUpperCase()}${Math.floor(Math.random() * 90 + 10)}`
const summe = (page: Page) => page.locator('.tw-vk-preis strong')
const nummerAus = async (page: Page) => {
  await page.waitForURL(/auftraege\/3\d{6}$/)
  return /(3\d{6})$/.exec(page.url())?.[1] ?? ''
}
const bestellung = { name: 'bestellung.pdf', mimeType: 'application/pdf', buffer: Buffer.from('%PDF-1.4\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n2 0 obj<</Type/Pages/Count 0/Kids[]>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF') }

/** Zählt wie jemand am Schreibtisch: Eine Auswahl aus einer Liste und eine abgelegte Datei sind eine Eingabe. */
function zaehler(page: Page) {
  const z = { felder: 0, klicks: 0 }
  return {
    z,
    fuelle: async (feld: string | RegExp, wert: string) => { z.felder++; await page.getByLabel(feld).fill(wert) },
    nimm: async (feld: string | RegExp, wert: string) => { z.felder++; await waehle(page.getByRole('combobox', { name: feld }), wert) },
    klick: async (knopf: string | RegExp) => { z.klicks++; await page.getByRole('button', { name: knopf }).first().click() },
  }
}
async function alsAv<T>(browser: Browser, page: Page, tun: (av: Page) => Promise<T>): Promise<T> {
  const ctx = await browser.newContext({ storageState: authDatei('av'), locale: 'de-DE', timezoneId: 'Europe/Berlin', baseURL: new URL(page.url()).origin })
  try { return await tun(await ctx.newPage()) } finally { await ctx.close() }
}
const sageZu = async (av: Page, nummer: string) => {
  await av.goto('/#/auftraege')
  await expect(av.getByRole('combobox', { name: 'Wartet auf' })).toContainText('Arbeitsvorbereitung')
  await av.goto(`/#/auftraege/${nummer}`)
  await expect(av.getByRole('button', { name: 'Termine wie vorgeschlagen zusagen' })).toBeVisible()
  await av.keyboard.press('Control+Enter')
  await expect(av.getByText(/Termine? zugesagt\.$/)).toBeVisible()
}
/** Erster Arbeitstag nach so vielen Tagen. An einem freien Tag schlüge das System einen anderen Versandtag vor, und die Bestätigung fragte nach. */
const arbeitstag = (tage: number) => alsAdmin(async (r) => {
  for (let i = tage; ; i++) {
    const tag = new Date(Date.now() + i * 86_400_000).toLocaleDateString('sv-SE', { timeZone: 'Europe/Berlin' })
    const frei = (await (await r.get(`/api/ressourcen/kalender?jahr=${tag.slice(0, 4)}`)).json()) as { datum: string }[]
    if (new Date(tag).getUTCDay() % 6 !== 0 && !frei.some((f) => f.datum === tag)) return tag
  }
})
/** Angebot des Vertriebs beim Kunden, zwei Teile zu je 50 Stück mit 15 Arbeitstagen Lieferzeit; die Artikel sind freigegeben. */
async function angebotBeimKunden(page: Page) {
  const m = await alsAdmin((r) => anfrageZumAnbieten(r, kennung(), 2))
  await page.goto(`/#/anfragen/${m.nummer}`)
  await page.getByRole('button', { name: 'Angebot anlegen' }).click()
  await page.waitForURL(/angebote\/\d{7}/)
  const nummer = /angebote\/(\d{7})/.exec(page.url())?.[1] ?? ''
  for (const p of ['10', '30']) {
    await page.getByRole('button', { name: `Mehr Angaben, Position ${p}` }).click()
    await page.getByLabel(`Lieferzeit (Arbeitstage), Position ${p}`).fill('15')
  }
  await page.keyboard.press('Control+Enter')
  await bestaetige(page, `Angebot ${nummer}/1 ausgeben?`, 'Ausgeben')
  await expect(page.getByText(`Angebot ${nummer}/1 ausgegeben.`)).toBeVisible()
  const artikel = await alsAdmin(async (r) => {
    const a = (await (await r.get(`${VA}/nummer/${nummer}`)).json()) as { id: string; version: number; positionen: { artikel: string | null }[] }
    expect((await r.post(`${VA}/${a.id}/versendet`, { data: { version: a.version, weg: 'EMail' } })).ok()).toBe(true)
    const nummern = [...new Set(a.positionen.flatMap((p) => p.artikel ?? []))]
    for (const n of nummern) {
      const { zeilen } = (await (await r.get(`/api/material/artikel?nummer=${n}`)).json()) as { zeilen: { id: string }[] }
      const pfad = `/api/material/artikel/${zeilen[0]?.id}`
      const x = (await (await r.get(pfad)).json()) as Record<string, unknown>
      const y = (await (await r.put(pfad, { data: { ...x, vorlage: 'drehteil', werkstoff: 'C45', stueckgewichtKg: 0.15, einheiten: [] } })).json()) as { version: number; indizes: { id: string }[] }
      expect((await r.post(`${pfad}/indizes/${y.indizes[0]?.id}/freigeben`, { data: { version: y.version } })).ok()).toBe(true)
      expect((await r.post(`${pfad}/freigeben`, { data: { version: y.version + 1, index: 'A' } })).ok()).toBe(true)
    }
    return nummern
  })
  return { nummer, artikel, anfrage: m.nummer }
}

test('Fall 1 und 2: aus dem Angebot und dasselbe Teil noch einmal ohne Angebot', async ({ page, browser, request }) => {
  test.setTimeout(180_000)
  const q = await angebotBeimKunden(page)
  try {
    const b = kennung()
    await page.reload()
    const eins = zaehler(page)
    await eins.klick('Bestellung …')
    eins.z.felder++
    await page.keyboard.type(b)
    await eins.klick(/^Bestellt$/)
    await expect(page.getByText(`Bestellung zu Angebot ${q.nummer}/1 erfasst.`)).toBeVisible()
    await eins.klick('Auftrag anlegen')
    const nummer = await nummerAus(page)
    await expect(page.getByText(`Auftrag ${nummer} angelegt.`)).toBeVisible()
    const netto = await summe(page).textContent()
    await expect(page.getByRole('button', { name: /Termin zusagen/ }).first()).toBeVisible()
    await alsAv(browser, page, async (av) => {
      await sageZu(av, nummer)
      await expect(av.getByText('Preis EUR')).toHaveCount(0)
    })
    // Der Vertrieb hat die Seite noch offen: Die Zusage der Arbeitsvorbereitung ändert seinen Stand nicht.
    await page.reload()
    await eins.klick(/^Bestätigen/)
    await bestaetige(page, `Auftrag ${nummer} bestätigen?`, 'Bestätigen')
    eins.z.klicks++
    await expect(page.getByText(`Auftrag ${nummer} bestätigt.`)).toBeVisible()
    await eins.klick(/^Versendet$/)
    await expect(page.getByText(`Auftragsbestätigung ${nummer} als versendet gemeldet.`)).toBeVisible()
    await expect(summe(page)).toHaveText(netto ?? '')
    // Ohne PDF der Bestellung kommt eine Rückfrage dazu.
    expect(eins.z).toEqual({ felder: 1, klicks: 6 })

    // Am Angebot führt derselbe Knopf jetzt zum Auftrag.
    await page.goto(`/#/angebote/${q.nummer}/1`)
    await page.getByRole('button', { name: new RegExp(`Auftrag ${nummer}`) }).or(page.getByRole('link', { name: new RegExp(`Auftrag ${nummer}`) })).first().click()
    await page.waitForURL(new RegExp(`auftraege/${nummer}`))

    // Fall 2: Wiederholteil per Mail. Der Preis kommt aus dem gültigen Angebot.
    await page.goto('/#/auftrag-anlegen')
    const zwei = zaehler(page)
    await zwei.fuelle('Kunde', '100001')
    await page.getByRole('option', { name: /100001/ }).click()
    await zwei.fuelle(/^Bestellnummer/, `${b}-W`)
    await zwei.fuelle('Artikel, neue Position 1', q.artikel[0] ?? '')
    await zwei.fuelle('Menge, neue Position 1', '50')
    await zwei.fuelle('Wunschtermin, neue Position 1', await arbeitstag(60))
    await page.getByTestId('vo-datei-dateien').setInputFiles(bestellung)
    await expect(page.getByText(new RegExp(`^Preis: Angebot ${q.nummer}/1`))).toBeVisible()
    await zwei.klick(/^Anlegen und bestätigen/)
    const wieder = await nummerAus(page)
    await expect(page.getByText(`Auftrag ${wieder} angelegt, noch nicht bestätigt.`)).toBeVisible()
    await expect(page.getByRole('link', { name: /bestellung\.pdf/ }).or(page.getByText('bestellung.pdf')).first()).toBeVisible()
    await alsAv(browser, page, (av) => sageZu(av, wieder))
    await page.reload()
    await zwei.klick(/^Bestätigen/)
    await expect(page.getByText(`Auftrag ${wieder} bestätigt.`)).toBeVisible()
    await zwei.klick(/^Versendet$/)
    await expect(page.getByText(`Auftragsbestätigung ${wieder} als versendet gemeldet.`)).toBeVisible()
    expect(zwei.z).toEqual({ felder: 5, klicks: 3 })

    // Der Kunde ruft an und will die Ware früher: Der alte Termin gilt, bis die Arbeitsvorbereitung zusagt und der Vertrieb bestätigt.
    await page.reload()
    const drei = zaehler(page)
    await drei.klick('Ändern')
    await drei.fuelle('Wunschtermin, Position 10', await arbeitstag(30))
    await drei.klick(/^Änderung vorlegen/)
    await expect(page.getByText('Änderung gesichert.')).toBeVisible()
    await alsAv(browser, page, async (av) => {
      await av.goto(`/#/auftraege/${wieder}`)
      const beiAv = zaehler(av)
      await beiAv.klick('Stand und Termine melden')
      await expect(av.getByText('Stand und Termine gemeldet.')).toBeVisible()
      expect(beiAv.z).toEqual({ felder: 0, klicks: 1 })
    })
    await page.reload()
    await expect(page.getByText('Änderung offen')).toBeVisible()
    await drei.klick(/^Änderung bestätigen/)
    await expect(page.getByText('Änderung bestätigt.')).toBeVisible()
    await drei.klick(/^Versendet$/)
    await expect(page.getByText(`Auftragsbestätigung ${wieder} als versendet gemeldet.`)).toBeVisible()
    expect(drei.z).toEqual({ felder: 1, klicks: 4 })
    const a = (await (await request.get(`${VO}/${wieder}`)).json()) as { bestaetigungen: { beleg: { dokument: string } }[] }
    expect((await request.get(`/api/dms/dokumente/${a.bestaetigungen[0]?.beleg.dokument}/versionen/1/inhalt`)).headers()['content-type']).toContain('pdf')
  } finally {
    await alsAdmin(async (r) => { await raeumeAngeboteWeg(r, q.anfrage); await anfrageLoeschen(r, q.anfrage).catch(() => undefined) })
  }
})

test('Fall 3: drei Zuschnitte am Telefon bestätigt der Vertrieb allein', async ({ page }) => {
  // Bei jedem Lauf eine andere Menge: Dieselbe Bestellung noch einmal am selben Tag ergäbe zu Recht eine Rückfrage.
  const letzte = 4 + Math.floor(Math.random() * 900)
  await page.goto('/#/auftrag-anlegen/100001')
  const { z, fuelle, nimm, klick } = zaehler(page)
  z.felder++ // Kunde, auf der Seite davor gewählt
  await nimm('Bestellt', 'Telefonisch')
  await fuelle(/^Besteller/, 'Erika Beispiel')
  // Die leere Artikelzeile stört nicht: Sie zählt nicht als Position.
  for (const [i, laenge, menge] of [[2, '1000', '2'], [3, '500', '1'], [4, '500', String(letzte)]] as const) {
    await page.getByRole('button', { name: 'Zuschnitt', exact: true }).click()
    z.klicks++
    const name = `neue Position ${i}`
    if (i === 2) {
      await nimm(`Werkstoff, ${name}`, 'PE1000')
      await nimm(`Sorte, ${name}`, 'REIN')
      await nimm(`Oberfläche, ${name}`, 'Gehobelt')
      await fuelle(`Dicke (mm), ${name}`, '20')
    }
    await fuelle(`Länge (mm), ${name}`, laenge)
    await fuelle(`Breite (mm), ${name}`, '625')
    await fuelle(`Menge, ${name}`, menge)
  }
  // 1,0 × 0,625 × 0,02 m × 930 kg/m³ = 11,625 kg × 6,50 = 75,56; halb so lang 37,78. Mit 4 Stück: 2 × 75,56 + 37,78 + 4 × 37,78 = 340,02.
  const erwartet = (34_002 + (letzte - 4) * 3_778) / 100
  await expect(summe(page)).toHaveText(`${erwartet.toLocaleString('de-DE', { minimumFractionDigits: 2 })}\u00a0€`)
  await klick(/^Anlegen und bestätigen/)
  const nummer = await nummerAus(page)
  await expect(page.getByText(`Auftrag ${nummer} angelegt und bestätigt.`)).toBeVisible()
  await klick(/^Versendet$/)
  await expect(page.getByText(`Auftragsbestätigung ${nummer} als versendet gemeldet.`)).toBeVisible()
  // Drei Klicks legen die Zeilen an, zwei bestätigen und melden den Versand.
  expect(z).toEqual({ felder: 16, klicks: 5 })
})

test('Fall 4: Der Preis der Bestellung weicht ab', async ({ page, browser, request }) => {
  // 1,0 × 0,625 × 0,02 m × 930 kg/m³ = 11,625 kg × 6,50 = 75,56 je Stück, 4 Stück 302,24. Der Kunde schreibt 70,00: 4 × 5,56 = 22,24 weniger, 5,56 / 75,56 = 7,36 %.
  const a = (await (await request.post(VO, { data: { partner: '100001', bestellnummer: kennung(), positionen: [{ art: 'Zuschnitt', werkstoff: 'PE1000', sorte: 'REIN', oberflaeche: 'Gehobelt', laengeMm: 1000, breiteMm: 625, staerkeMm: 20, menge: 4, einheit: 'STK' }] } })).json()) as { nummer: string }
  await page.goto(`/#/auftraege/${a.nummer}`)
  const { z, fuelle, klick } = zaehler(page)
  await klick('Bestellung weicht ab, Position 10')
  await expect(page.getByLabel(/^Laut Bestellung/)).toBeFocused()
  await fuelle(/^Laut Bestellung/, '70,00')
  await klick('Übernehmen')
  await expect(page.getByText('-22,24 EUR')).toBeVisible()
  await expect(page.getByText('-7,36\u00a0%')).toBeVisible()
  await expect(summe(page)).toHaveText('280,00\u00a0€')
  // Über 5 %: eine zweite Person. Der Vertrieb gibt den eigenen Preis nicht selbst frei.
  await expect(page.getByText(/Position 10: 7,36.% unter dem gefundenen Preis/).first()).toBeVisible()
  await expect(page.getByRole('button', { name: 'Freigeben', exact: true })).toHaveCount(0)
  await alsAv(browser, page, async (av) => {
    await av.goto(`/#/auftraege/${a.nummer}`)
    await expect(av.getByRole('heading', { level: 1, name: new RegExp(`^Auftrag ${a.nummer}`) })).toBeVisible()
    await expect(av.locator('main')).not.toContainText(/70,00|75,56|7,36|22,24|280,00/)
  })
  // Eine Entscheidung später doch anders: ein Klick, der alte Preis gilt wieder.
  await klick('Unser Wert bleibt: Preis, Position 10')
  await expect(summe(page)).toHaveText('302,24\u00a0€')
  await klick(/^Bestätigen/)
  await bestaetige(page, `Auftrag ${a.nummer} bestätigen?`, 'Bestätigen')
  z.klicks++
  await expect(page.getByText(`Auftrag ${a.nummer} bestätigt.`)).toBeVisible()
  // Öffnen, übernehmen, umentscheiden, bestätigen und die Rückfrage zur fehlenden Datei.
  expect(z).toEqual({ felder: 1, klicks: 5 })
  // Was in der PDF steht, prüfen die Tests von Druck und Datenbank; hier zählt, dass der Beleg mit unserem Wert entsteht und die Abweichung als Nachweis bleibt.
  const x = (await (await request.get(`${VO}/${a.nummer}`)).json()) as { netto: number; abweichungen: { lautZahl: number; unserZahl: number; entscheidung: string }[]; bestaetigungen: { beleg: { dokument: string } }[] }
  expect(x.netto).toBe(302.24)
  expect(x.abweichungen).toMatchObject([{ lautZahl: 70, unserZahl: 75.56, entscheidung: 'UnserWertBleibt' }])
  expect((await request.get(`/api/dms/dokumente/${x.bestaetigungen[0]?.beleg.dokument}/versionen/1/inhalt`)).headers()['content-type']).toContain('pdf')
})

test('Unbekanntes Teil: Artikel aus der Position anlegen, zurück im Auftrag ist er zugeordnet; das Kopffeld findet ihn', async ({ page, browser, request }) => {
  const zeichnung = `Z-${kennung()}`
  const a = (await (await request.post(VO, { data: { partner: '100001', bestellnummer: kennung(), positionen: [{ art: 'Frei', bezeichnung: 'Klemmbock lang', zeichnungsnummer: zeichnung, index: 'B', werkstoff: 'EN AW-6082', menge: 3, einheit: 'STK', vonHand: true, preis: 40, preiseinheit: 1, preisgrund: 'Laut Bestellung' }] } })).json()) as { nummer: string }
  await page.goto('/#/')
  await alsAv(browser, page, async (av) => {
    await av.goto(`/#/auftraege/${a.nummer}`)
    await av.getByRole('link', { name: /^Neuen Artikel anlegen/ }).click()
    await expect(av.locator('#ve-zeichnungsnummer')).toHaveValue(zeichnung)
    await expect(av.locator('#ve-index')).toHaveValue('B')
    await waehle(av.getByRole('combobox', { name: /^Verfahren/ }), 'fraesteil')
    await av.keyboard.press('Control+s')
    await av.getByRole('link', { name: `Zurück zum Auftrag ${a.nummer}` }).click()
    await expect(av.getByRole('link', { name: /^Neuen Artikel anlegen/ })).toHaveCount(0)
  })
  const x = (await (await request.get(`${VO}/${a.nummer}`)).json()) as { positionen: { artikel: string | null; index: string | null }[] }
  expect(x.positionen[0]?.artikel).toMatch(/^\d{8}$/)
  expect(x.positionen[0]?.index).toBe('B')

  await tcodeFeld(page).fill(`VA05 ${zeichnung.replace('-', '')}`)
  await tcodeFeld(page).press('Enter')
  await expect(page).toHaveURL(/#\/auftraege\?suche=/)
  await expect(page.getByRole('link', { name: a.nummer, exact: true })).toBeVisible()
  await tcodeFeld(page).fill(zeichnung)
  await tcodeFeld(page).press('Enter')
  await expect(page).toHaveURL(new RegExp(`auftraege/${a.nummer}$`))
})

test.describe('Freigabe', () => {
  test.use({ rolle: 'admin' })
  test('Zurückgeben mit Grund, erneut vorlegen', async ({ page, browser }) => {
    const ctx = await browser.newContext({ storageState: authDatei('vertrieb'), baseURL: new URL(test.info().project.use.baseURL ?? '').origin, locale: 'de-DE' })
    try {
      const vertrieb = await ctx.newPage()
      const a = (await (await ctx.request.post(VO, { headers: { 'X-TW-Anfrage': '1' }, data: { partner: '100001', bestellnummer: kennung(), positionen: [{ art: 'Zuschnitt', werkstoff: 'PE1000', sorte: 'REIN', oberflaeche: 'Gehobelt', laengeMm: 1000, breiteMm: 625, staerkeMm: 20, menge: 4, einheit: 'STK', vonHand: true, preis: 60, preiseinheit: 1, preisgrund: 'Zusage' }] } })).json()) as { nummer: string; freigabepflichtig: boolean }
      expect(a.freigabepflichtig).toBe(true)
      await page.goto(`/#/auftraege/${a.nummer}`)
      await page.getByRole('button', { name: 'Zurückgeben …' }).click()
      await page.getByLabel(/^Was muss sich ändern\?/).fill('Bitte höchstens 5 % Nachlass')
      await page.getByRole('button', { name: 'Zurückgeben', exact: true }).click()
      await expect(page.getByText(`Auftrag ${a.nummer} zurückgegeben.`)).toBeVisible()
      await vertrieb.goto(`/#/auftraege/${a.nummer}`)
      await expect(vertrieb.getByText('Bitte höchstens 5 % Nachlass').first()).toBeVisible()
      await vertrieb.getByRole('button', { name: 'Erneut vorlegen', exact: true }).click()
      await expect(vertrieb.getByText(`Auftrag ${a.nummer} erneut vorgelegt.`)).toBeVisible()
      await page.reload()
      await page.getByRole('button', { name: 'Freigeben', exact: true }).click()
      await bestaetige(page, `Auftrag ${a.nummer} freigeben?`, 'Freigeben')
      await expect(page.getByText(`Auftrag ${a.nummer} freigegeben.`)).toBeVisible()
      await expect(page.getByRole('button', { name: 'Zurückgeben …' })).toHaveCount(0)
    } finally { await ctx.close() }
  })
})

test.describe('Konflikt', () => {
  test.use({ expectedConsoleErrors: [/409/] })
  test('VA02: Vertrieb und Arbeitsvorbereitung zugleich; ein überholter Stand heißt „Neu laden“', async ({ page, request }) => {
    const a = (await (await request.post(VO, { data: { partner: '100001', bestellnummer: kennung(), positionen: [{ art: 'Zuschnitt', werkstoff: 'PE1000', sorte: 'REIN', oberflaeche: 'Gehobelt', laengeMm: 1000, breiteMm: 625, staerkeMm: 20, menge: 4, einheit: 'STK' }] } })).json()) as { nummer: string; version: number }
    await page.goto(`/#/auftraege/${a.nummer}`)
    await page.getByLabel('Menge, Position 10').fill('5')
    const stand = (await (await request.get(`${VO}/${a.nummer}`)).json()) as Record<string, unknown>
    expect((await request.put(`${VO}/${a.nummer}`, { data: { ...stand, lieferbedingung: 'Ab Werk' } })).ok()).toBe(true)
    await page.keyboard.press('Control+s')
    await page.getByRole('button', { name: 'Neu laden' }).click()
    await expect(page.getByLabel('Menge, Position 10')).toHaveValue('4')
    await expect(page.getByLabel('Lieferbedingung')).toHaveValue('Ab Werk')

    // Tastatur: Einfg legt eine Zeile an, F2 klappt auf, Esc fragt vor dem Verwerfen, F3 führt zur Liste.
    await page.getByLabel('Menge, Position 10').press('Insert')
    await expect(page.getByLabel('Artikel, neue Position 2')).toBeFocused()
    await page.getByLabel('Menge, Position 10').press('F2')
    await expect(page.getByLabel('Position in der Bestellung, Position 10')).toBeVisible()
    await page.getByLabel('Menge, Position 10').press('Escape')
    await bestaetige(page, 'Änderungen zurücknehmen?', 'Zurücknehmen')
    await expect(page.getByLabel('Artikel, neue Position 2')).toHaveCount(0)
    await page.getByRole('button', { name: 'Löschen …' }).click()
    await bestaetige(page, `Auftrag ${a.nummer} löschen?`)
    await expect(page.getByText(`Auftrag ${a.nummer} gelöscht.`)).toBeVisible()
  })
})

test.describe('Rollen', () => {
  test.use({ rolle: 'lesen' })
  test('Nur Lesen: kein Preis, kein Knopf zum Ändern, kein Anlegen', async ({ page }) => {
    await page.goto('/#/auftraege/3000001')
    await expect(page.getByRole('heading', { level: 1, name: /^Auftrag 3000001/ })).toBeVisible()
    await expect(page.getByText('Preis EUR')).toHaveCount(0)
    for (const name of [/^Bestätigen/, /^Sichern/, /Termine/, /Löschen/, /^Freigeben$/]) await expect(page.getByRole('button', { name })).toHaveCount(0)
    await page.goto('/#/auftraege')
    await expect(page.getByRole('button', { name: 'Auftrag anlegen' })).toHaveCount(0)
  })
})
