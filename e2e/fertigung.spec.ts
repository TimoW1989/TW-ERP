import AxeBuilder from '@axe-core/playwright'
import type { APIRequestContext, Page } from '@playwright/test'
import { VO } from './auftrag-ansichten'
import { laeuft, festeFertigung, scanne } from './fertigung-ansichten'
import { authDatei } from './anmeldung-zustand'
import { alsAdmin, expect, mitDatenbank, OHNE_DB, test, waehle } from './fixtures'

// Fertigung: vom freigegebenen Auftrag bis zur letzten Rückmeldung, mit gezählten Klicks (Konzept Fertigung, Abschnitt 10). Jeder Test legt eigene Lageraufträge an; sie bleiben stehen.
test.beforeEach(async ({ request }) => { test.skip(!(await mitDatenbank(request)), OHNE_DB) })

const F = '/api/fertigung'
const kennung = () => `FT${Date.now().toString(36).toUpperCase()}${Math.floor(Math.random() * 90 + 10)}`
interface Auftrag { nummer: string; version: number; status: string; arbeitsgaenge: { id: string; version: number; status: string; mengen: { gut: number; ausschuss: number } }[] }
const lies = async (r: APIRequestContext, nummer: string) => (await (await r.get(`${F}/auftraege/${nummer}`)).json()) as Auftrag
/** Lagerauftrag mit zwei Arbeitsgängen über die Schnittstelle. */
const angelegt = (bezeichnung: string, menge = 10) => alsAdmin(async (r) => {
  const a = (await (await r.post(`${F}/auftraege`, { data: { art: 'Lager', bezeichnung, menge } })).json()) as Auftrag
  const gang = (name: string, ruestzeitMin: number) => ({ bezeichnung: name, arbeitsplatz: '2101', ruestzeitMin, stueckzeitMin: 2, teileJeEinheit: 1, bedienanteil: 1 })
  const s = await r.put(`${F}/auftraege/${a.nummer}`, { data: { version: a.version, menge, einstellteile: 0, ausschussProzent: 0, arbeitsgaenge: [gang('Drehen', 10), gang('Entgraten', 0)] } })
  expect(s.ok(), await s.text()).toBe(true)
  return (await s.json()) as Auftrag
})
const freigegeben = async (bezeichnung: string, menge = 10) => {
  const a = await angelegt(bezeichnung, menge)
  await alsAdmin(async (r) => { expect((await r.post(`${F}/auftraege/freigeben`, { data: { auftraege: [{ nummer: a.nummer, version: a.version }] } })).ok()).toBe(true) })
  return a.nummer
}
/** Bestätigter Kundenauftrag, dessen Fertigungsaufträge abgebrochen sind: Er steht wie einer von vor dem Update in der Liste „Ohne Fertigungsauftrag“. */
const ohneFertigungsauftrag = (stueck: number[]) => alsAdmin(async (r) => {
  const positionen = stueck.map((menge) => ({ art: 'Zuschnitt', werkstoff: 'PE1000', sorte: 'REIN', oberflaeche: 'Gehobelt', laengeMm: 1000, breiteMm: 625, staerkeMm: 20, menge, einheit: 'STK' }))
  const a = (await (await r.post(VO, { data: { partner: '100001', bestellnummer: kennung(), positionen } })).json()) as { nummer: string; version: number }
  const b = await r.post(`${VO}/${a.nummer}/bestaetigen`, { data: { version: a.version, entspricht: true } })
  expect(b.ok(), await b.text()).toBe(true)
  const da = async () => ((await (await r.get(`${F}/kundenauftraege/${a.nummer}`)).json()) as { positionen: { fertigungsauftraege: string[] }[] }).positionen.flatMap((p) => p.fertigungsauftraege)
  await expect.poll(async () => (await da()).length, { timeout: 30_000 }).toBe(stueck.length)
  for (const n of await da()) expect((await r.post(`${F}/auftraege/${n}/abbrechen`, { data: { version: (await lies(r, n)).version, grund: 'Test' } })).ok()).toBe(true)
  return a.nummer
})
/** Zählt Klicks auf der Seite. */
async function klickzaehler(page: Page) {
  await page.evaluate(() => { const w = window as unknown as { klicks: number }; w.klicks = 0; window.addEventListener('pointerdown', () => { w.klicks++ }, true) })
  return () => page.evaluate(() => (window as unknown as { klicks: number }).klicks)
}

/** Barrierefreiheit der ganzen Seite. Ausgenommen ist ein einziger Fund: Am Handy beschriftet die Kopfleiste von UI5 ihren Inhaltsbereich, gibt ihm aber keine Rolle (docs/BACKLOG.md, Rahmen). */
async function ohneVerstoss(page: Page) {
  const { violations } = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze()
  expect(violations.flatMap((v) => v.nodes.filter((n) => !(v.id === 'aria-prohibited-attr' && n.html.includes('ui5-shellbar-content-items'))).map((n) => `${v.id}: ${n.html}`))).toEqual([])
}

test.describe('Mehr oder weniger als bestellt', () => {
  test.use({ rolle: 'av', expectedConsoleErrors: [/status of 409/] })
  test('am Handy: geänderte Bestellung fällt am Feld auf, bewusst mehr steht in CO01, CO02 und CO05', async ({ page }) => {
    const nummer = await ohneFertigungsauftrag([10])
    await page.setViewportSize({ width: 400, height: 800 })
    // Die Seite steht mit 9 Stück offen, der Server kennt schon 10.
    let alt = true
    await page.route(`**${F}/kundenauftraege/${nummer}`, async (r) => {
      const antwort = await r.fetch()
      const json = (await antwort.json()) as { positionen: { menge: number; rest: number }[] }
      await r.fulfill({ response: antwort, json: alt ? { ...json, positionen: json.positionen.map((p) => ({ ...p, menge: 9, rest: 9 })) } : json })
      alt = false
    })
    const zeigen = async () => {
      await page.goto('/#/fertigungsauftrag-anlegen')
      await page.getByLabel('Nummer des Kundenauftrags').fill(nummer)
      await page.getByRole('button', { name: 'Positionen zeigen' }).click()
    }
    const ohneSchieben = async (name: string) => {
      const b = await page.getByRole('button', { name }).boundingBox()
      expect(b && b.x >= 0 && b.x + b.width <= 400).toBe(true)
    }
    const menge = page.getByLabel('Menge für Position 10')
    await zeigen()
    await ohneSchieben('Anlegen für Position 10')
    await page.getByRole('button', { name: 'Anlegen für Position 10' }).click()
    await expect(page.getByText(/10 statt 9 Stück\. Es fehlen noch 10\./)).toBeVisible()
    await expect(menge).toBeFocused()
    await expect(menge).toHaveValue('10')
    await menge.fill('6')
    await page.keyboard.press('Enter')
    await expect(page.getByText('4 St weniger eingeplant als bestellt.')).toBeVisible()

    await zeigen()
    await ohneSchieben('Weiteren anlegen für Position 10')
    await page.getByRole('button', { name: 'Weiteren anlegen für Position 10' }).click()
    await expect(menge).toHaveValue('4')
    await menge.fill('12')
    await page.keyboard.press('Enter')
    await expect(page.getByText('8 St mehr eingeplant als bestellt.')).toBeVisible()
    await ohneVerstoss(page)
    await zeigen()
    await expect(page.getByRole('table').getByText('8 St mehr eingeplant als bestellt')).toHaveCount(1)
    await ohneVerstoss(page)

    await page.goto(`/#/fertigungsauftraege?ansicht=ohne&suche=${nummer}`)
    await page.getByRole('button', { name: /^Menge weicht ab/ }).click()
    await expect(page.getByRole('row', { name: new RegExp(nummer) })).toContainText('8 St mehr eingeplant als bestellt')
    await ohneVerstoss(page)
    await page.setViewportSize({ width: 1280, height: 800 })
    await expect(page.getByRole('row', { name: new RegExp(nummer) })).toContainText('8 St mehr eingeplant als bestellt')
    await ohneVerstoss(page)
  })
})

test.describe('Arbeitsvorbereitung', () => {
  test.use({ rolle: 'av' })
  test('sechs Aufträge freigeben und Karten drucken: 2 Klicks, 0 Felder', async ({ page, request }) => {
    const name = kennung()
    for (let i = 0; i < 6; i++) await angelegt(`Prüfteil ${name}`)
    await page.goto(`/#/fertigungsauftraege?suche=${name}`)
    await expect(page.getByRole('checkbox', { name: /^Fertigungsauftrag \d+ auswählen$/ })).toHaveCount(6)
    // Das PDF selbst öffnet der Browser; hier zählt seine Adresse.
    await page.evaluate(() => { const w = window as unknown as { fenster: { location: { href: string }; close: () => void }; open: unknown }; w.fenster = { location: { href: '' }, close: () => undefined }; w.open = () => w.fenster })
    const klicks = await klickzaehler(page)
    await page.getByRole('checkbox', { name: 'Alle freigebbaren auswählen' }).click()
    await page.getByRole('button', { name: '6 freigeben und Karten drucken' }).click()
    await expect(page.getByText('6 Fertigungsaufträge freigegeben.')).toBeVisible()
    expect(await klicks()).toBe(2)
    const adresse = await page.evaluate(() => (window as unknown as { fenster: { location: { href: string } } }).fenster.location.href)
    const pdf = await request.get(adresse)
    expect(pdf.headers()['content-type']).toContain('pdf')
    expect((await pdf.body()).subarray(0, 4).toString()).toBe('%PDF')
    await expect(page.locator('main')).not.toContainText('€')
  })

  test('Kundenaufträge ohne Fertigungsauftrag: alle eines Auftrags anlegen in 3 Klicks, ausblenden und zurück in 5', async ({ page }) => {
    const [nummer, papier] = [await ohneFertigungsauftrag([4, 6, 8]), await ohneFertigungsauftrag([2])]
    await page.goto('/#/fertigungsauftraege')
    const klicks = await klickzaehler(page)
    await page.getByRole('link', { name: 'Ohne Fertigungsauftrag' }).click()
    await expect(page.getByRole('heading', { name: 'Kundenaufträge ohne Fertigungsauftrag' })).toBeVisible()
    const suche = page.getByPlaceholder('Teil, Kunde oder Kundenauftrag')
    const waehlbar = page.getByRole('checkbox', { name: /^Position \d+\/\d+ auswählen$/ })
    await suche.fill(nummer)
    await expect(waehlbar).toHaveCount(3)
    await page.getByRole('checkbox', { name: 'Alle auf dieser Seite auswählen' }).click()
    await page.getByRole('button', { name: 'Fertigungsaufträge anlegen (3)' }).click()
    await expect(page.getByText('3 Fertigungsaufträge angelegt.')).toBeVisible()
    expect(await klicks()).toBe(3)
    const ergebnis = page.getByRole('status').filter({ hasText: 'Fertigungsaufträge angelegt' })
    await expect(ergebnis.getByRole('link', { name: /^\d{7}$/ })).toHaveCount(3)
    await expect(waehlbar).toHaveCount(0)
    expect((await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze()).violations.map((v) => v.id)).toEqual([])

    // Läuft mit Papier: ausblenden, nachsehen, zurücknehmen.
    await suche.fill(papier)
    await waehlbar.click()
    await page.getByRole('button', { name: 'Kein Fertigungsauftrag nötig' }).click()
    await expect(page.getByText('1 Position ausgeblendet.')).toBeVisible()
    await expect(waehlbar).toHaveCount(0)
    await page.getByRole('button', { name: /^Ausgeblendet/ }).click()
    await expect(page.getByRole('row', { name: new RegExp(papier) })).toContainText('Demo')
    await waehlbar.click()
    await page.getByRole('button', { name: 'Wieder in die Liste' }).click()
    await expect(page.getByText('1 Position wieder in der Liste.')).toBeVisible()
    expect(await klicks()).toBe(8)
    await page.getByRole('button', { name: /^Fehlt/ }).click()
    await expect(waehlbar).toHaveCount(1)
    // Der Weg zurück führt in die Aufträge.
    await page.getByRole('link', { name: 'Fertigungsaufträge', exact: true }).click()
    await expect(page.getByRole('heading', { name: 'Fertigungsaufträge', exact: true })).toBeVisible()
  })

  test('Auftrag ohne Arbeitsplan: aus dem letzten Auftrag des Teils übernehmen in 2 Klicks, nichts tippen', async ({ page, request }) => {
    // Die Demoachse hat eine Kalkulation; ohne sie entstünde der Auftrag so leer wie hier.
    const neu = (gaenge: object[]) => alsAdmin(async (r) => {
      const a = (await (await r.post(`${F}/auftraege`, { data: { art: 'Lager', artikel: '50000002', index: 'A', menge: 7 } })).json()) as Auftrag
      const s = await r.put(`${F}/auftraege/${a.nummer}`, { data: { version: a.version, menge: 7, einstellteile: 0, ausschussProzent: 0, arbeitsgaenge: gaenge } })
      expect(s.ok(), await s.text()).toBe(true)
      return (await s.json()) as Auftrag
    })
    const name = `Drehen ${kennung()}`
    const vorlage = await neu([{ bezeichnung: name, arbeitsplatz: '2101', ruestzeitMin: 25, stueckzeitMin: 1.75, teileJeEinheit: 1, bedienanteil: 1, programm: 'O4711' }])
    await alsAdmin(async (r) => { const f = await r.post(`${F}/auftraege/freigeben`, { data: { auftraege: [{ nummer: vorlage.nummer, version: vorlage.version }] } }); expect(((await f.json()) as { abgelehnt: unknown[] }).abgelehnt).toEqual([]) })
    const { nummer } = await neu([])
    await page.goto(`/#/fertigungsauftraege/${nummer}`)
    await expect(page.getByText('Es gibt noch keinen Arbeitsgang. Ohne ihn lässt sich der Auftrag nicht freigeben.')).toBeVisible()
    const klicks = await klickzaehler(page)
    await page.getByRole('button', { name: 'Arbeitsplan übernehmen aus …' }).click()
    await expect(page.getByRole('dialog')).toContainText(`${vorlage.nummer}, Index A, 1 Arbeitsgang`)
    await page.getByRole('button', { name: 'Übernehmen', exact: true }).click()
    await expect(page.getByText(`Arbeitsplan aus ${vorlage.nummer} übernommen.`)).toBeVisible()
    await expect(page.getByLabel('Bezeichnung, Arbeitsgang 0010')).toHaveValue(name)
    expect(await klicks()).toBe(2)
    expect((await lies(request, nummer)).status).toBe('Angelegt')
  })

  test('ändern nach der Freigabe macht die Karte ungültig, der Grund steht im Protokoll', async ({ page }) => {
    const nummer = await freigegeben(`Prüfteil ${kennung()}`)
    await page.goto(`/#/fertigungsauftraege/${nummer}`)
    await expect(page.getByText(/^Eine Karte gilt/)).toBeVisible()
    await page.getByLabel('Menge', { exact: true }).fill('12')
    await page.getByLabel(/^Warum ändert sich/).fill('Lager braucht zwei mehr')
    await page.keyboard.press('Control+s')
    await expect(page.getByText('Gesichert.')).toBeVisible()
    await expect(page.getByText('Keine Karte gilt mehr. Bitte neu drucken.')).toBeVisible()
  })
})

test.describe('Werkstatt', () => {
  test.use({ rolle: 'werker', expectedConsoleErrors: [/status of 503 .*rueckmeldungen/] })
  test('Arbeitsgang ohne Abweichung: 2 Scans, 2 Klicks; mit Ausschuss 2 Klicks mehr', async ({ page, request }) => {
    const teil = `Prüfteil ${kennung()}`
    const nummer = await freigegeben(teil)
    await page.goto('/#/rueckmelden')
    await expect(page.getByLabel('Karte scannen oder Nummer eintippen')).toBeFocused()
    const klicks = await klickzaehler(page)
    // Der Scanner tippt den Code und schließt mit Enter, gleich wo der Fokus steht.
    const scan = async () => { await page.keyboard.type(`FA${nummer}-01`); await page.keyboard.press('Enter'); await expect(page.getByRole('heading', { name: teil })).toBeVisible() }
    await scan()
    await page.getByRole('button', { name: 'Start', exact: true }).click()
    await expect(page.getByText(`${nummer}: Gestartet.`)).toBeVisible()
    await scan()
    await page.getByRole('button', { name: 'Fertig', exact: true }).click()
    await expect(page.getByText(`${nummer}: Fertig gemeldet: 10 gut.`)).toBeVisible()
    expect(await klicks()).toBe(2)

    await scan()
    await page.getByRole('button', { name: 'Start', exact: true }).click()
    await expect(page.getByText(`${nummer}: Gestartet.`)).toBeVisible()
    await scan()
    await page.getByRole('button', { name: 'Abweichung' }).click()
    await page.keyboard.type('2')
    await page.locator('.tw-rm-knoepfe button').first().click()
    await expect(page.getByLabel('Gut')).toHaveValue('8')
    await expect(page.getByText('2 fehlen', { exact: true })).toBeVisible()
    await page.getByRole('button', { name: 'Fertig', exact: true }).click()
    await expect(page.getByText(`${nummer}: Fertig gemeldet: 8 gut, 2 Ausschuss.`)).toBeVisible()
    expect(await klicks()).toBe(6)
    const a = await lies(request, nummer)
    expect([a.status, ...a.arbeitsgaenge.map((g) => `${g.mengen.gut}/${g.mengen.ausschuss}`)]).toEqual(['Fertig', '10/0', '8/2'])
  })

  test('nur mit Scanner und Eingabetaste: ein zweites Enter bucht nichts', async ({ page, request }) => {
    const teil = `Prüfteil ${kennung()}`
    const nummer = await freigegeben(teil)
    await page.goto('/#/rueckmelden')
    await expect(page.getByLabel('Karte scannen oder Nummer eintippen')).toBeFocused()
    await page.keyboard.type(`FA${nummer}-01`)
    await page.keyboard.press('Enter')
    await expect(page.getByRole('button', { name: 'Start', exact: true })).toBeFocused()
    await page.keyboard.press('Enter')
    await expect(page.getByText(`${nummer}: Gestartet.`)).toBeVisible()
    await expect(page.getByLabel('Karte scannen oder Nummer eintippen')).toBeFocused()
    await page.keyboard.press('Enter')
    expect((await lies(request, nummer)).arbeitsgaenge.map((g) => g.status)).toEqual(['Laeuft', 'Offen'])
  })

  test('Schichtende: gleich nach der Platzwahl scannen, getippte Mengen vor dem Unterbrechen mit einem Klick melden', async ({ page, request }) => {
    const teil = `Prüfteil ${kennung()}`
    const nummer = await freigegeben(teil)
    await page.setViewportSize({ width: 800, height: 1280 })
    await page.goto('/#/rueckmelden')
    await waehle(page.locator('#rm-platz'), '2101')
    // Der Fokus steht noch auf der Auswahl.
    await page.keyboard.type(`FA${nummer}-01`)
    await page.keyboard.press('Enter')
    await expect(page.getByRole('heading', { name: teil })).toBeVisible()
    await page.getByRole('button', { name: 'Start', exact: true }).click()
    await expect(page.getByText(`${nummer}: Gestartet.`)).toBeVisible()
    await page.getByLabel('Gut').fill('4')
    await page.getByRole('button', { name: 'Unterbrechen' }).click()
    await expect(page.getByText('4 gut. Das Unterbrechen meldet keine Stückzahl.')).toBeVisible()
    await page.getByRole('button', { name: 'Als Teilmenge melden' }).click()
    await expect(page.getByText(`${nummer}: Teilmenge gebucht.`)).toBeVisible()
    await page.getByRole('button', { name: 'Unterbrechen' }).click()
    await expect(page.getByText('Noch nicht gemeldet.')).toHaveCount(0)
    await page.locator('.tw-rm-knoepfe button').first().click()
    await expect(page.getByText(`${nummer}: Unterbrochen.`)).toBeVisible()
    expect((await lies(request, nummer)).arbeitsgaenge.map((g) => `${g.status} ${g.mengen.gut}`)).toEqual(['Unterbrochen 4', 'Offen 0'])
    // Wie in der Werkzeugausgabe geschrieben: genau dieser Arbeitsgang.
    await page.keyboard.type(`${nummer}/0020`)
    await page.keyboard.press('Enter')
    await expect(page.getByRole('heading', { name: '0020 Entgraten' })).toBeVisible()
  })

  test('nächste Karte vor dem Melden: der Scan geht durch, ein Klick führt zurück, die Zahlen stehen wieder im Feld', async ({ page, request }) => {
    const [alt, neu] = [`Prüfteil ${kennung()}`, `Prüfteil ${kennung()}`]
    const [nummer, naechste] = [await freigegeben(alt), await freigegeben(neu)]
    await page.setViewportSize({ width: 800, height: 1280 })
    await page.goto('/#/rueckmelden')
    await expect(page.getByLabel('Karte scannen oder Nummer eintippen')).toBeFocused()
    const scan = async (n: string, teil: string) => { await page.keyboard.type(`FA${n}-01`); await page.keyboard.press('Enter'); await expect(page.getByRole('heading', { name: teil })).toBeVisible() }
    await scan(nummer, alt)
    await page.getByRole('button', { name: 'Start', exact: true }).click()
    await expect(page.getByText(`${nummer}: Gestartet.`)).toBeVisible()
    await page.getByLabel('Gut').fill('4')
    const klicks = await klickzaehler(page)
    await scan(naechste, neu)
    await expect(page.getByText(`${nummer}: nicht gemeldet, 4 gut.`)).toBeVisible()
    // Die neue Karte ist sofort dran: Die Eingabetaste startet sie.
    await expect(page.getByRole('button', { name: 'Start', exact: true })).toBeFocused()
    await ohneVerstoss(page)
    await page.getByRole('button', { name: 'Zurück zum Auftrag' }).click()
    await expect(page.getByRole('heading', { name: alt })).toBeVisible()
    await expect(page.getByLabel('Gut')).toHaveValue('4')
    await page.getByRole('button', { name: 'Teilmenge, läuft weiter' }).click()
    await expect(page.getByText(`${nummer}: Teilmenge gebucht.`)).toBeVisible()
    expect(await klicks()).toBe(2)
    expect((await lies(request, nummer)).arbeitsgaenge[0]?.mengen.gut).toBe(4)
  })

  test('Netzabbruch: die Meldung kam an, noch einmal gesendet zählt sie einmal', async ({ page, request }) => {
    const nummer = await freigegeben(`Prüfteil ${kennung()}`)
    await page.goto('/#/rueckmelden')
    let abbrechen = true
    await page.route(`**${F}/rueckmeldungen`, async (r) => {
      if (!abbrechen) return r.fallback()
      abbrechen = false
      await r.fetch()
      return r.fulfill({ status: 503, json: { title: 'weg', status: 503 } })
    })
    await scanne(page, nummer)
    await page.getByRole('button', { name: 'Start', exact: true }).click()
    await page.getByRole('button', { name: 'Noch einmal senden' }).click()
    await expect(page.getByText('Die Meldung war schon angekommen und zählt nur einmal.')).toBeVisible()
    const a = await lies(request, nummer)
    expect(a.arbeitsgaenge[0]?.status).toBe('Laeuft')
    expect(await alsAdmin(async (r) => ((await (await r.get(`${F}/auftraege/${nummer}/meldungen`)).json()) as unknown[]).length)).toBe(1)
  })

  test('Tasten sind mit Handschuhen zu treffen, höchstens sechs je Schritt; weder Kunde noch Preis', async ({ page }) => {
    await page.setViewportSize({ width: 1280, height: 800 })
    await festeFertigung(page, 'light', laeuft)
    await page.goto('/#/rueckmelden')
    await scanne(page, '4000001')
    const tasten = page.locator('.tw-rm-knoepfe > *').filter({ visible: true })
    expect(await tasten.count()).toBeLessThanOrEqual(6)
    // 15 mm sind bei 96 dpi 57 px.
    for (const t of await tasten.all()) { const b = await t.boundingBox(); expect(Math.min(b?.width ?? 0, b?.height ?? 0)).toBeGreaterThanOrEqual(57) }
    await expect(page.locator('main')).not.toContainText(/Demokunde|3000003|€/)
    expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true)
  })
})

test.describe('Meister', () => {
  test.use({ rolle: 'meister' })
  test('am Tablet hochkant bleiben die Arbeitsgänge lesbar', async ({ page }) => {
    const nummer = await freigegeben(`Prüfteil ${kennung()}`)
    await page.setViewportSize({ width: 800, height: 1280 })
    await page.goto(`/#/fertigungsauftraege/${nummer}`)
    const zelle = page.getByRole('table', { name: 'Arbeitsgänge' }).getByRole('cell', { name: 'Entgraten', exact: true })
    await expect(zelle).toBeVisible()
    // Zwei Zeilen: die zweite trägt der Name des Arbeitsplatzes daneben.
    expect((await zelle.boundingBox())!.height).toBeLessThan(60)
  })

  test('Halt sperrt das Gerät, eine falsche Menge wird berichtigt', async ({ page }) => {
    const nummer = await freigegeben(`Prüfteil ${kennung()}`)
    await page.goto('/#/rueckmelden')
    for (const taste of ['Start', 'Fertig']) { await scanne(page, nummer); await page.getByRole('button', { name: taste, exact: true }).click(); await expect(page.getByText(new RegExp(`^${nummer}: ${taste === 'Start' ? 'Gestartet' : 'Fertig gemeldet'}`))).toBeVisible() }
    await page.goto(`/#/fertigungsauftraege/${nummer}`)
    await page.getByRole('button', { name: 'Berichtigen …' }).click()
    const dialog = page.getByRole('dialog')
    await dialog.getByLabel('Stück Gut').fill('9')
    await dialog.getByLabel(/^Warum ist die Meldung falsch/).fill('Verzählt')
    await dialog.getByRole('button', { name: 'Berichtigen' }).click()
    await expect(page.getByText('Meldung berichtigt.')).toBeVisible()
    await expect(page.getByRole('table', { name: 'Rückmeldungen' })).toContainText('9 gut')
    await expect(page.getByRole('table', { name: 'Rückmeldungen' })).toContainText('zurückgenommen')
    await page.getByRole('button', { name: 'Anhalten …' }).click()
    await page.getByRole('alertdialog').getByRole('textbox').fill('Zeichnung wird geklärt')
    await page.getByRole('alertdialog').getByRole('button', { name: 'Anhalten' }).click()
    await expect(page.getByText('Der Auftrag ist angehalten.')).toBeVisible()
    await page.goto('/#/rueckmelden')
    await scanne(page, nummer)
    await expect(page.getByText('Zeichnung wird geklärt')).toBeVisible()
    await expect(page.getByRole('button', { name: 'Start', exact: true })).toBeDisabled()
  })
})

test.describe('Vertrieb', () => {
  test.use({ rolle: 'vertrieb' })
  test('sieht am Kundenauftrag den Stand der Fertigung und im Fertigungsauftrag weder Zeiten noch Tasten', async ({ page }) => {
    await page.goto('/#/auftraege/3000003')
    await expect(page.getByRole('heading', { name: 'Stand der Fertigung' })).toBeVisible()
    await page.goto('/#/fertigungsauftraege-anzeigen/4000001')
    await expect(page.getByRole('heading', { name: 'Arbeitsgänge' })).toBeVisible()
    await expect(page.getByRole('link', { name: /^Auftrag 3000003/ })).toBeVisible()
    await expect(page.locator('main')).not.toContainText(/Rüstzeit|Soll für|€/)
    for (const name of [/^Sichern/, /^Freigeben/, /^Anhalten/, /^Abbrechen/]) await expect(page.getByRole('button', { name })).toHaveCount(0)
  })
})

// Fertigung Paket 2: Charge scannen, Rest zurück, verfolgen. 27 Achsen zu je einem Zuschnitt von 2,85 kg.
const CHARGEN = '/api/material/chargen'
interface Material { zugeordnetKg: number; einsaetze: { art: string; charge: string; restcharge: string | null }[] }
const zugang = (nummer: string) => alsAdmin(async (r) => {
  const z = await r.post(CHARGEN, { data: { nummer, artikel: '20000001', stufe: 'Zukauf', menge: 200, einheit: 'KG', schmelze: `S-${nummer}` } })
  expect(z.ok(), await z.text()).toBe(true)
})
const achsen = (charge: string, menge = 27) => alsAdmin(async (r) => {
  await zugang(charge)
  const a = (await (await r.post(`${F}/auftraege`, { data: { art: 'Lager', artikel: '50000002', index: 'A', menge } })).json()) as Auftrag
  const gang = (bezeichnung: string) => ({ bezeichnung, arbeitsplatz: '2101', ruestzeitMin: 0, stueckzeitMin: 2, teileJeEinheit: 1, bedienanteil: 1 })
  const material = [{ bezeichnung: 'Rundstahl Ø 40 C45', artikel: '20000001', werkstoff: '1.0503', masse: 'Ø 40 × 123', teileJeZuschnitt: 1, kgJeZuschnitt: 2.85, mengeJeTeil: 0, einheit: 'STK', verschnittProzent: 0 }]
  const s = await r.put(`${F}/auftraege/${a.nummer}`, { data: { version: a.version, menge, einstellteile: 0, ausschussProzent: 0, arbeitsgaenge: [gang('Drehen'), gang('Entgraten')], material } })
  expect(s.ok(), await s.text()).toBe(true)
  const { version } = (await s.json()) as Auftrag
  const f = (await (await r.post(`${F}/auftraege/freigeben`, { data: { auftraege: [{ nummer: a.nummer, version }] } })).json()) as { freigegeben: string[] }
  expect(f.freigegeben).toEqual([a.nummer])
  return a.nummer
})
const material = async (r: APIRequestContext, nummer: string) => ((await lies(r, nummer)) as Auftrag & { material: Material[] }).material[0]!
/** Aufkleber öffnen sich in einem eigenen Fenster; hier zählt nur ihre Adresse. */
const ohneFenster = (page: Page) => page.evaluate(() => { const w = window as unknown as { fenster: { location: { href: string }; close: () => void }; open: unknown }; w.fenster = { location: { href: '' }, close: () => undefined }; w.open = () => w.fenster })
const scanner = async (page: Page, code: string) => { await page.keyboard.type(code); await page.keyboard.press('Enter') }

test.describe('Material von Hand ergänzt', () => {
  test.use({ rolle: 'av' })
  test('der in CO02 gewählte Artikel lässt am Gerät die Charge zu', async ({ page, browser }) => {
    const charge = kennung()
    await zugang(charge)
    const { nummer } = await angelegt('Bolzen mit Material von Hand')
    await page.goto(`/#/fertigungsauftraege/${nummer}`)
    await page.getByRole('button', { name: 'Material anfügen' }).click()
    await expect(page.getByRole('combobox', { name: 'Artikel, Zeile 1' })).toBeFocused()
    await page.keyboard.type('20000001')
    await page.keyboard.press('Tab')
    await expect(page.getByLabel('Material, Zeile 1')).toHaveValue('Rundstahl Ø 40 C45')
    await page.getByLabel('Menge je Teil, Zeile 1').fill('2,5')
    await page.getByRole('button', { name: /^Sichern/ }).click()
    await expect(page.getByText('Gesichert.')).toBeVisible()
    await alsAdmin(async (r) => { expect((await r.post(`${F}/auftraege/freigeben`, { data: { auftraege: [{ nummer, version: (await lies(r, nummer)).version }] } })).ok()).toBe(true) })
    const geraet = await browser.newContext({ storageState: authDatei('werker') })
    const w = await geraet.newPage()
    await w.goto('/#/rueckmelden')
    await expect(w.getByLabel('Karte scannen oder Nummer eintippen')).toBeFocused()
    await scanner(w, `FA${nummer}-01`)
    await expect(w.getByText('Charge fehlt')).toBeVisible()
    await scanner(w, `CH${charge}`)
    // 10 Stück zu 2,5 kg
    await expect(w.getByText(`${nummer}: Charge ${charge} zugeordnet: 25 kg.`)).toBeVisible()
    await geraet.close()
  })
})

test.describe('Material am Gerät', () => {
  test.use({ rolle: 'werker', expectedConsoleErrors: [/status of (400|409)/] })
  test('Material scannen kostet keinen Klick; mit 4 Ausschuss und Rest zurück: 5 Klicks, 2 Zahlen', async ({ page, request }) => {
    const charge = kennung()
    const nummer = await achsen(charge)
    await page.goto('/#/rueckmelden')
    await expect(page.getByLabel('Karte scannen oder Nummer eintippen')).toBeFocused()
    await ohneFenster(page)
    const klicks = await klickzaehler(page)
    await scanner(page, `FA${nummer}-01`)
    await expect(page.getByText('Charge fehlt')).toBeVisible()
    await scanner(page, `CH${charge}`)
    await expect(page.getByText(`${nummer}: Charge ${charge} zugeordnet: 27 Zuschnitte, 76,95 kg.`)).toBeVisible()
    await page.getByRole('button', { name: 'Start', exact: true }).click()
    await expect(page.getByText(`${nummer}: Gestartet.`)).toBeVisible()
    expect(await klicks()).toBe(1)

    await scanner(page, `FA${nummer}-01`)
    await expect(page.getByRole('button', { name: 'Fertig', exact: true })).toBeFocused()
    await page.getByRole('button', { name: 'Abweichung' }).click()
    await page.keyboard.type('4')
    await page.locator('.tw-rm-knoepfe button').first().click()
    await expect(page.getByLabel('Gut')).toHaveValue('23')
    await page.getByRole('button', { name: 'Rest zurück' }).click()
    await expect(page.getByLabel('Länge in mm')).toBeFocused()
    await page.keyboard.type('1200')
    await page.getByRole('button', { name: 'Zurücklegen und Aufkleber drucken' }).click()
    await expect(page.getByText(/^\d{7}: Reststück \S+ angelegt/)).toBeVisible()
    // Was vor dem Rest eingetragen war, steht noch da.
    await expect(page.getByLabel('Gut')).toHaveValue('23')
    await expect(page.getByText('Aufkleber fehlt')).toHaveCount(0)
    await page.getByRole('button', { name: 'Fertig', exact: true }).click()
    await expect(page.getByText(`${nummer}: Fertig gemeldet: 23 gut, 4 Ausschuss.`)).toBeVisible()
    expect(await klicks()).toBe(6)
    const adresse = await page.evaluate(() => (window as unknown as { fenster: { location: { href: string } } }).fenster.location.href)
    expect((await (await request.get(adresse)).body()).subarray(0, 4).toString()).toBe('%PDF')
    const m = await material(request, nummer)
    expect([m.zugeordnetKg, ...m.einsaetze.map((e) => e.art)]).toEqual([76.95, 'Einsatz', 'Rest'])
  })

  test('der Scan bucht nie in ein Mengenfeld, ohne Karte gar nicht, und nach der Charge lässt sich nur mit Charge melden', async ({ page, request }) => {
    const charge = kennung()
    const nummer = await achsen(charge)
    await page.goto('/#/rueckmelden')
    await expect(page.getByLabel('Karte scannen oder Nummer eintippen')).toBeFocused()
    await scanner(page, `CH${charge}`)
    await expect(page.getByText('Bitte zuerst die Auftragskarte scannen.')).toBeVisible()
    await scanne(page, `FA${nummer}-01`)
    await page.getByRole('button', { name: 'Start', exact: true }).click()
    await expect(page.getByText(`${nummer}: Gestartet.`)).toBeVisible()
    await page.getByLabel('Gut').fill('12')
    await page.getByRole('button', { name: 'Teilmenge, läuft weiter' }).click()
    await expect(page.getByText('Nicht gebucht.')).toBeVisible()
    await expect(page.getByLabel('Gut')).toHaveValue('12')
    await page.getByLabel('Gut').focus()
    await scanner(page, `CH${charge}`)
    await expect(page.getByText(`${nummer}: Charge ${charge} zugeordnet: 27 Zuschnitte, 76,95 kg.`)).toBeVisible()
    await expect(page.getByLabel('Gut')).toHaveValue('12')
    await page.getByRole('button', { name: 'Teilmenge, läuft weiter' }).click()
    await expect(page.getByText(`${nummer}: Teilmenge gebucht.`)).toBeVisible()
    expect((await lies(request, nummer)).arbeitsgaenge[0]?.mengen.gut).toBe(12)
  })
})

test.describe('Sperre und Verfolgung', () => {
  test.use({ rolle: 'meister' })
  test('gesperrte Charge hält den Auftrag an; MB56 nennt ihn', async ({ page, browser, request }) => {
    const charge = kennung()
    const nummer = await achsen(charge)
    await alsAdmin(async (r) => {
      const z = await r.post(`${F}/auftraege/${nummer}/material`, { data: { schluessel: crypto.randomUUID(), charge } })
      expect(z.ok(), await z.text()).toBe(true)
    })
    // Sperren wie ein Mensch, in MSC2: Eine schon eingesetzte Charge muss sich sperren lassen.
    const buero = await browser.newPage({ storageState: authDatei('admin') })
    await buero.goto(`/#/chargen?suche=${charge}`)
    await buero.getByRole('link', { name: charge }).click()
    await waehle(buero.locator('#msc-status'), 'Gesperrt')
    await buero.locator('#msc-sperrgrund').fill('Härte zu hoch')
    await buero.keyboard.press('Control+s')
    await expect(buero.getByText(`Charge ${charge} gesichert.`)).toBeVisible()
    await buero.close()
    await expect.poll(async () => ((await lies(request, nummer)) as Auftrag & { halte: unknown[] }).halte.length, { timeout: 30_000 }).toBe(1)
    await page.goto('/#/rueckmelden')
    await scanne(page, `FA${nummer}-01`)
    await expect(page.getByText(`Charge ${charge} ist gesperrt: Härte zu hoch`)).toBeVisible()
    await expect(page.getByRole('button', { name: 'Start', exact: true })).toBeDisabled()
    await page.goto(`/#/fertigungsauftraege/${nummer}`)
    await expect(page.getByRole('link', { name: 'Sperrkarte drucken' })).toBeVisible()
    await page.goto(`/#/verwendung/${charge}`)
    await expect(page.getByRole('table', { name: 'In der Fertigung' }).getByRole('link', { name: nummer })).toBeVisible()
  })

  test('Charge tauschen mitten im Los: Die fertigen Teile behalten ihre, MB56 zeigt beide', async ({ page, request }) => {
    const [alt, neu] = [kennung(), `${kennung()}B`]
    const nummer = await achsen(alt)
    await zugang(neu)
    await page.goto('/#/rueckmelden')
    await scanne(page, `FA${nummer}-01`)
    await scanner(page, `CH${alt}`)
    await expect(page.getByText(`${nummer}: Charge ${alt} zugeordnet: 27 Zuschnitte, 76,95 kg.`)).toBeVisible()
    await page.getByRole('button', { name: 'Start', exact: true }).click()
    await expect(page.getByText(`${nummer}: Gestartet.`)).toBeVisible()
    await page.getByLabel('Gut').fill('10')
    await page.getByRole('button', { name: 'Teilmenge, läuft weiter' }).click()
    await expect(page.getByText(`${nummer}: Teilmenge gebucht.`)).toBeVisible()

    await page.getByText('Material ändern').click()
    await page.getByRole('button', { name: `${alt} zurücknehmen` }).click()
    const frage = page.getByRole('alertdialog', { name: `Teile aus Charge ${alt}` })
    await expect(frage).toContainText('Schon gemeldete Stück: 10.')
    const befund = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze()
    expect(befund.violations.filter((v) => v.impact === 'critical' || v.impact === 'serious')).toEqual([])
    await frage.getByLabel(`Stück aus Charge ${alt}`).fill('11')
    await page.keyboard.press('Enter')
    await expect(frage.getByText('Bitte eine ganze Zahl von 0 bis 10.')).toBeVisible()
    await frage.getByLabel(`Stück aus Charge ${alt}`).fill('10')
    await page.keyboard.press('Enter')
    await page.getByLabel(/^Grund/).fill('Stange war krumm')
    await page.keyboard.press('Enter')
    await expect(page.getByText(/Zurückgenommen bis auf 28,5 kg für 10 Stück\./)).toBeVisible()
    await scanne(page, `FA${nummer}-01`)
    await scanner(page, `CH${neu}`)
    await expect(page.getByText(`${nummer}: Charge ${neu} zugeordnet: 17 Zuschnitte, 48,45 kg.`)).toBeVisible()
    expect((await material(request, nummer)).zugeordnetKg).toBe(76.95)
    for (const [charge, kg] of [[alt, '28,5'], [neu, '48,45']] as const) {
      await page.goto(`/#/verwendung/${charge}`)
      await expect(page.getByRole('table', { name: 'In der Fertigung' }).getByRole('row').filter({ hasText: nummer })).toContainText(kg)
    }
  })
})
