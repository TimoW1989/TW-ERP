import AxeBuilder from '@axe-core/playwright'
import type { APIRequestContext, Page } from '@playwright/test'
import { VO } from './auftrag-ansichten'
import { laeuft, festeFertigung, scanne } from './fertigung-ansichten'
import { alsAdmin, expect, mitDatenbank, OHNE_DB, test } from './fixtures'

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
    const tasten = page.locator('.tw-rm-knoepfe > *')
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
