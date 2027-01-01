import AxeBuilder from '@axe-core/playwright'
import type { APIRequestContext, Browser, Page } from '@playwright/test'
import { authDatei, type Rollenname } from './anmeldung-zustand'
import { scanne } from './fertigung-ansichten'
import { alsAdmin, expect, funktion, mitDatenbank, OHNE_DB, openLaunchpad, tcodeFeld, test, waehle } from './fixtures'

// Qualität: vom Fund bis zum Entscheid und von der Beanstandung bis zum 8D-Bericht, mit gezählten Klicks (Konzept Qualität). Jeder Test legt eigene Aufträge an; sie bleiben stehen.
test.beforeEach(async ({ request }) => { test.skip(!(await mitDatenbank(request)), OHNE_DB) })

const F = '/api/fertigung'
const Q = '/api/qualitaet'
const kennung = () => `QT${Date.now().toString(36).toUpperCase()}${Math.floor(Math.random() * 90 + 10)}`
interface Gang { id: string; version: number; mengen: { gut: number; ausschuss: number; nacharbeit: number; klaerung: number } }
interface Auftrag { nummer: string; version: number; arbeitsgaenge: Gang[] }
const lies = async (r: APIRequestContext, nummer: string) => (await (await r.get(`${F}/auftraege/${nummer}`)).json()) as Auftrag
const mengen = async (nummer: string) => alsAdmin(async (r) => { const m = (await lies(r, nummer)).arbeitsgaenge[0]!.mengen; return `${m.gut} gut, ${m.ausschuss} Ausschuss, ${m.nacharbeit} Nacharbeit, ${m.klaerung} Klärung` })

/** Freigegebener Lagerauftrag über zehn Stück; `zeilen` meldet den ersten Arbeitsgang gleich fertig. */
const auftrag = (bezeichnung: string, ...zeilen: { topf: string; menge: number; grund?: string }[]) => alsAdmin(async (r) => {
  const gut = async (antwort: { ok(): boolean; text(): Promise<string> }) => { expect(antwort.ok(), await antwort.text()).toBe(true) }
  const a = (await (await r.post(`${F}/auftraege`, { data: { art: 'Lager', bezeichnung, menge: 10 } })).json()) as Auftrag
  const gang = (name: string) => ({ bezeichnung: name, arbeitsplatz: '2101', ruestzeitMin: 10, stueckzeitMin: 2, teileJeEinheit: 1, bedienanteil: 1 })
  const s = await r.put(`${F}/auftraege/${a.nummer}`, { data: { version: a.version, menge: 10, einstellteile: 0, ausschussProzent: 0, arbeitsgaenge: [gang('Drehen'), gang('Entgraten')] } })
  await gut(s)
  await gut(await r.post(`${F}/auftraege/freigeben`, { data: { auftraege: [{ nummer: a.nummer, version: ((await s.json()) as Auftrag).version }] } }))
  for (const art of zeilen.length > 0 ? ['Start', 'Fertig'] : []) {
    const g = (await lies(r, a.nummer)).arbeitsgaenge[0]!
    await gut(await r.post(`${F}/rueckmeldungen`, { data: { schluessel: crypto.randomUUID(), arbeitsgang: g.id, stand: g.version, art, zeilen: art === 'Fertig' ? zeilen : [] } }))
  }
  return a.nummer
})
/** Der Befund entsteht aus der Rückmeldung im Hintergrund. */
const befundZu = async (nummer: string) => {
  let gefunden = ''
  await expect.poll(async () => { gefunden = await alsAdmin(async (r) => ((await (await r.get(`${Q}/befunde?zustand=Alle&fertigungsauftrag=${nummer}`)).json()) as { zeilen: { nummer: string }[] }).zeilen[0]?.nummer ?? ''); return gefunden }, { timeout: 30_000 }).not.toBe('')
  return gefunden
}
async function klickzaehler(page: Page) {
  await page.evaluate(() => { const w = window as unknown as { klicks?: number }; if (w.klicks === undefined) window.addEventListener('pointerdown', () => { w.klicks = (w.klicks ?? 0) + 1 }, true); w.klicks = 0 })
  return () => page.evaluate(() => (window as unknown as { klicks: number }).klicks)
}
async function ohneVerstoss(page: Page) {
  const { violations } = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze()
  expect(violations.flatMap((v) => v.nodes.filter((n) => !(v.id === 'aria-prohibited-attr' && n.html.includes('ui5-shellbar-content-items'))).map((n) => `${v.id}: ${n.html}`))).toEqual([])
}
const als = async (browser: Browser, page: Page, rolle: Rollenname) => {
  const ctx = await browser.newContext({ storageState: authDatei(rolle), locale: 'de-DE', timezoneId: 'Europe/Berlin', baseURL: new URL(page.url()).origin })
  return { seite: await ctx.newPage(), zu: () => ctx.close() }
}

test.describe('Werker am Gerät', () => {
  test.use({ rolle: 'werker', hasTouch: true, viewport: { width: 800, height: 1280 } })
  test('Befund melden: ein Scan, 2 Klicks, nichts tippen; danach steht die Seite für den nächsten bereit', async ({ page }) => {
    const teil = `Prüfteil ${kennung()}`
    const nummer = await auftrag(teil)
    await openLaunchpad(page)
    // Entscheiden ist Sache des Meisters: Die Liste steht hier nicht.
    await expect(funktion(page, 'QM05')).toHaveCount(0)
    await funktion(page, 'QM01').click()
    await expect(page.getByRole('button', { name: 'Oberfläche beschädigt' })).toBeVisible()
    await expect(page.getByRole('radio')).toHaveCount(0)
    const klicks = await klickzaehler(page)
    await page.keyboard.type(`FA${nummer}-02`)
    await page.keyboard.press('Enter')
    await expect(page.getByText(teil)).toBeVisible()
    await page.getByRole('button', { name: 'Oberfläche beschädigt' }).click()
    await ohneVerstoss(page)
    await page.getByRole('button', { name: 'Melden', exact: true }).click()
    await expect(page.getByText(/^Befund QB-\d{4}-\d+ ist gemeldet\.$/)).toBeVisible()
    expect(await klicks()).toBe(2)
    await expect(page.getByLabel('Auftragskarte scannen oder Nummer tippen')).toHaveValue('')
    const klein = await page.locator('.tw-card :is(button, input, textarea):visible').evaluateAll((z) => z.filter((x) => (x.closest('.tw-control, .tw-auswahl-zelle') ?? x).getBoundingClientRect().height < 44).map((x) => x.textContent || x.id))
    expect(klein).toEqual([])
  })

  test('Frage und schlechtes Teil am selben Auftrag: Beides kommt an, und die Karte am Gerät bleibt bedienbar', async ({ page }) => {
    const nummer = await auftrag(`Prüfteil ${kennung()}`)
    await page.goto('/#/rueckmelden')
    await scanne(page, nummer)
    await page.getByRole('button', { name: 'Frage', exact: true }).click()
    await page.getByRole('button', { name: 'Zeichnung unklar' }).click()
    await expect(page.getByText('Frage gesendet.')).toBeVisible()
    await page.getByRole('button', { name: /^Start/ }).click()
    await expect(page.getByText('Gestartet.')).toBeVisible()
    await page.getByRole('button', { name: 'Störung', exact: true }).click()
    await page.getByRole('button', { name: 'Teil oder Material nicht in Ordnung' }).click()
    await expect(page.getByText('Störung gemeldet.').first()).toBeVisible()
    const qb = await befundZu(nummer)
    const offen = await alsAdmin(async (r) => (await (await r.get(`${Q}/befunde/${qb}`)).json()) as { herkunft: string; status: string; fertigungsauftrag: string })
    expect(offen).toMatchObject({ herkunft: 'Stoerung', status: 'Offen', fertigungsauftrag: nummer })
    await page.reload()
    await scanne(page, nummer)
    await expect(page.getByText('Fragen zum Auftrag (1)')).toBeVisible()
    await ohneVerstoss(page)
  })
})

test.describe('Meister', () => {
  test.use({ rolle: 'meister' })
  test('„Unklar“ aus der Rückmeldung entscheiden: in Ordnung 1 Klick, Ausschuss 2; die Mengen stimmen in der Fertigung', async ({ page }) => {
    const nummer = await auftrag(`Prüfteil ${kennung()}`, { topf: 'Gut', menge: 4 }, { topf: 'Klaerung', menge: 6, grund: 'K_PRUEFEN' })
    const qb = await befundZu(nummer)
    await openLaunchpad(page)
    await tcodeFeld(page).fill(`QM02 ${qb}`)
    await tcodeFeld(page).press('Enter')
    await expect(page.getByRole('heading', { level: 1, name: `Befund ${qb}` })).toBeVisible()
    await expect(page.getByLabel('Stück', { exact: true })).toHaveValue('6')
    await page.getByLabel('Stück', { exact: true }).fill('4')
    const klicks = await klickzaehler(page)
    await page.getByRole('button', { name: 'In Ordnung', exact: true }).click()
    await expect(page.getByText('4 St: In Ordnung.')).toBeVisible()
    expect(await klicks()).toBe(1)
    expect(await mengen(nummer)).toBe('8 gut, 0 Ausschuss, 0 Nacharbeit, 2 Klärung')

    await expect(page.getByLabel('Stück', { exact: true })).toHaveValue('2')
    await page.getByRole('button', { name: 'Ausschuss', exact: true }).click()
    await page.getByRole('group', { name: 'Ausschuss: Grund antippen' }).getByRole('button', { name: 'Maß nicht eingehalten' }).click()
    await expect(page.getByText('2 St: Ausschuss.')).toBeVisible()
    expect(await klicks()).toBe(3)
    expect(await mengen(nummer)).toBe('8 gut, 2 Ausschuss, 0 Nacharbeit, 0 Klärung')
    await expect(page.locator('.tw-objhead').getByText('Entschieden', { exact: true })).toBeVisible()
    await ohneVerstoss(page)
  })

  test('Sonderfreigabe: beantragen 2 Klicks und ein Satz; eine zweite Person gibt aus ihrer Aufgabe mit 1 Klick frei', async ({ page, browser }) => {
    const nummer = await auftrag(`Prüfteil ${kennung()}`, { topf: 'Gut', menge: 7 }, { topf: 'Klaerung', menge: 3, grund: 'K_PRUEFEN' })
    const qb = await befundZu(nummer)
    await page.goto(`/#/befunde/${qb}`)
    await expect(page.getByRole('button', { name: 'Sonderfreigabe', exact: true })).toBeVisible()
    const klicks = await klickzaehler(page)
    await page.getByRole('button', { name: 'Sonderfreigabe', exact: true }).click()
    await page.keyboard.press('Tab')
    await page.getByLabel(/^Abweichung und Auflage/).fill('Bohrung 0,02 zu groß, nur für Ersatzteile')
    await page.getByRole('button', { name: 'Freigabe beantragen' }).click()
    await expect(page.getByText('3 St: Sonderfreigabe ist beantragt.')).toBeVisible()
    expect(await klicks()).toBe(2)
    await expect(page.getByRole('button', { name: 'Freigeben', exact: true })).toHaveCount(0)
    expect(await mengen(nummer)).toBe('7 gut, 0 Ausschuss, 0 Nacharbeit, 3 Klärung')

    const q = await als(browser, page, 'qualitaet')
    // Die Aufgabe entsteht im Hintergrund.
    await expect.poll(async () => await (await q.seite.request.get('/api/vorgang/aufgaben')).text(), { timeout: 30_000 }).toContain(qb)
    await q.seite.goto('/#/aufgaben')
    const aufgabe = q.seite.getByRole('row').filter({ hasText: qb })
    await aufgabe.getByRole('link').first().click()
    await expect(q.seite.getByRole('heading', { level: 1, name: `Befund ${qb}` })).toBeVisible()
    await q.seite.getByRole('button', { name: 'Freigeben', exact: true }).click()
    await expect(q.seite.getByText('Sonderfreigabe erteilt.')).toBeVisible()
    await q.zu()
    expect(await mengen(nummer)).toBe('10 gut, 0 Ausschuss, 0 Nacharbeit, 0 Klärung')
  })

  test('Auftrag anhalten sperrt das Melden, weiterlaufen lassen gibt es frei; die Sperrkarte ist ein PDF', async ({ page, request }) => {
    const nummer = await auftrag(`Prüfteil ${kennung()}`, { topf: 'Gut', menge: 9 }, { topf: 'Klaerung', menge: 1, grund: 'K_PRUEFEN' })
    const qb = await befundZu(nummer)
    await page.goto(`/#/befunde/${qb}`)
    await page.getByRole('button', { name: 'Auftrag anhalten' }).click()
    await expect(page.getByText('Der Auftrag ist angehalten.')).toBeVisible()
    const halt = async () => ((await (await request.get(`${F}/auftraege/${nummer}`)).json()) as { halte: unknown[] }).halte.length
    await expect.poll(halt).toBeGreaterThan(0)
    const karte = await page.getByRole('link', { name: 'Sperrkarte drucken' }).getAttribute('href')
    expect((await (await request.get(karte!)).body()).subarray(0, 4).toString()).toBe('%PDF')
    await page.getByRole('button', { name: 'Auftrag weiterlaufen lassen' }).click()
    await page.getByRole('alertdialog').getByRole('button', { name: 'Weiterlaufen lassen' }).click()
    await expect(page.getByText('Der Auftrag läuft weiter.')).toBeVisible()
    await expect.poll(halt).toBe(0)
  })
})

test.describe('Qualität', () => {
  test.use({ rolle: 'qualitaet', expectedConsoleErrors: [/status of 400 .*\/api\/qualitaet\//] })
  test('Reklamation des Kunden vom Erfassen bis zum Abschluss mit 8D-Bericht', async ({ page, request }) => {
    const zeichen = `Rekla ${kennung()}`
    await page.goto('/#/befund-melden')
    const klicks = await klickzaehler(page)
    await page.getByRole('radio', { name: 'Kunde beanstandet' }).check()
    await waehle(page.getByRole('combobox', { name: 'Kunde' }), '100001')
    await page.getByLabel('Deren Reklamationsnummer').fill(zeichen)
    await page.getByRole('button', { name: 'Maß nicht eingehalten' }).click()
    await page.getByRole('button', { name: 'Reklamation anlegen' }).click()
    await expect(page.getByRole('heading', { level: 1, name: /^Reklamation QR-\d{4}-\d+$/ })).toBeVisible()
    expect(await klicks()).toBeLessThanOrEqual(5)
    await expect(page.getByLabel('Reklamationsnummer des Kunden')).toHaveValue(zeichen)
    const nummer = ((await page.getByRole('heading', { level: 1 }).textContent()) ?? '').replace('Reklamation ', '')

    await page.getByRole('button', { name: 'Maßnahme hinzufügen' }).click()
    const dialog = page.getByRole('dialog')
    await dialog.getByLabel(/^Was ist zu tun/).fill('Spannmittel tauschen')
    await waehle(dialog.getByRole('combobox', { name: 'Wozu' }), { text: 'Abstellmaßnahme' })
    await waehle(dialog.getByRole('combobox', { name: 'Wer' }), { text: 'Demo Qualität' })
    const heute = await page.evaluate(() => { const d = new Date(); return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}` })
    await dialog.getByLabel(/^Bis/).fill(heute)
    await expect(dialog.getByLabel('Wirkung prüfen ab')).not.toHaveValue('')
    await dialog.getByLabel('Wirkung prüfen ab').fill('')
    await dialog.getByRole('button', { name: 'Sichern' }).click()
    await expect(page.getByText('Maßnahme angelegt.')).toBeVisible()

    // Wer sie erledigt, tut das mit einem Klick; die Ursache geht beim Abschließen mit.
    await page.getByRole('button', { name: 'Maßnahme 1 erledigt' }).click()
    await expect(page.getByText('Maßnahme 1 ist erledigt.')).toBeVisible()
    await page.getByRole('textbox', { name: 'Ursache' }).fill('Spannmittel war verschlissen')
    await ohneVerstoss(page)
    await page.getByRole('button', { name: /^Abschließen/ }).click()
    await dialog.getByLabel(/^Antwort/).fill('Ersatz ist geliefert')
    await dialog.getByRole('button', { name: 'Abschließen' }).click()
    await expect(page.getByText('Die Reklamation ist abgeschlossen.')).toBeVisible()

    await page.evaluate(() => { const w = window as unknown as { fenster: { location: { href: string }; close: () => void }; open: unknown }; w.fenster = { location: { href: '' }, close: () => undefined }; w.open = () => w.fenster })
    await page.getByRole('button', { name: '8D-Bericht ausgeben' }).click()
    await expect(page.getByText('8D-Bericht ist abgelegt.')).toBeVisible()
    const adresse = await page.evaluate(() => (window as unknown as { fenster: { location: { href: string } } }).fenster.location.href)
    expect((await (await request.get(adresse)).body()).subarray(0, 4).toString()).toBe('%PDF')
    await expect(page.getByRole('region', { name: '8D-Bericht' }).getByRole('link', { name: 'Version 1' })).toBeVisible()
    await page.keyboard.press('F3')
    await page.getByRole('button', { name: 'Abgeschlossen', exact: true }).click()
    await expect(page.getByRole('link', { name: nummer })).toBeVisible()
  })

  test('aus dem Befund an den Lieferanten: 2 Klicks und die Firma', async ({ page }) => {
    const nummer = await auftrag(`Prüfteil ${kennung()}`, { topf: 'Gut', menge: 8 }, { topf: 'Ausschuss', menge: 2, grund: 'MATERIAL' })
    const qb = await befundZu(nummer)
    await page.goto(`/#/befunde/${qb}`)
    await page.getByRole('button', { name: 'Reklamieren' }).click()
    const dialog = page.getByRole('dialog')
    await dialog.getByRole('radio', { name: 'An den Lieferanten' }).check()
    const firma = dialog.getByRole('combobox', { name: 'Lieferant' })
    await firma.click()
    await page.getByRole('option').first().click()
    await dialog.getByRole('button', { name: 'Anlegen' }).click()
    await expect(page.getByRole('heading', { level: 1, name: /^Reklamation QR-/ })).toBeVisible()
    await expect(page.getByRole('region', { name: 'Worum es geht' }).getByRole('link', { name: qb })).toBeVisible()
  })

  test('Fehlerkatalog: Ein neuer Grund steht am Gerät zur Wahl, gesperrt nicht mehr', async ({ page }) => {
    const grund = `Riefen ${kennung()}`
    await page.goto('/#/qualitaet-einstellen')
    await page.getByLabel('Neuer Grund').fill(grund)
    await page.getByRole('button', { name: 'Hinzufügen' }).click()
    await expect(page.getByText(`„${grund}“ steht jetzt zur Wahl.`)).toBeVisible()
    const amGeraet = () => alsAdmin(async (r) => ((await (await r.get(`${F}/gruende`)).json()) as { bezeichnung: string; gesperrt: boolean }[]).some((g) => g.bezeichnung === grund && !g.gesperrt))
    expect(await amGeraet()).toBe(true)
    await page.getByRole('button', { name: `${grund} sperren` }).click()
    await expect(page.getByText('Der Grund ist gesperrt.')).toBeVisible()
    expect(await amGeraet()).toBe(false)
  })
})

test.describe('Nur lesen', () => {
  test.use({ rolle: 'lesen' })
  test('sieht Befunde und Reklamationen, aber weder Kosten noch Aktionen', async ({ page }) => {
    await page.goto('/#/reklamationen')
    await page.getByRole('button', { name: 'Alle', exact: true }).click()
    const tabelle = page.getByRole('table', { name: 'Reklamationen' })
    await expect(tabelle.getByRole('link', { name: /^QR-/ }).first()).toBeVisible()
    await expect(tabelle.getByRole('columnheader', { name: 'Kosten' })).toHaveCount(0)
    await expect(page.getByRole('link', { name: 'Erfassen' })).toHaveCount(0)
    await tabelle.getByRole('link', { name: /^QR-/ }).last().click()
    await expect(page.getByRole('region', { name: 'Maßnahmen' })).toBeVisible()
    await expect(page.getByText('€')).toHaveCount(0)
    for (const name of [/^Sichern/, /^Abschließen/, 'Maßnahme hinzufügen', '8D-Bericht ausgeben']) await expect(page.getByRole('button', { name })).toHaveCount(0)
    await ohneVerstoss(page)
  })
})
