import { randomUUID } from 'node:crypto'
import type { APIRequestContext, Browser, Page } from '@playwright/test'
import { ANLEGERECHTE, erwarteteCodes, FUNKTIONSRECHTE } from '../web/src/testdaten/funktionsrechte'
import { ROLLEN, type Rollenname } from './anmeldung-zustand'
import { expect, funktion, mitDatenbank, OHNE_DB, openLaunchpad, tcodeFeld, test } from './fixtures'
import { stelleFristen } from './leitung-ansichten'

// Startseite (Welle 18): „Heute“, „Häufig“ und „Alle Funktionen“ je Rolle; Maße nach Leitplanke B13.
const main = (page: Page) => page.locator('main')
const scrollt = (page: Page) => main(page).evaluate((el) => el.scrollHeight - el.clientHeight)
/** Freie Höhe unter dem Verzeichnis bis zum gewohnten Rand, in Zeilen des Verzeichnisses. */
const reserve = (page: Page) => main(page).evaluate((el) => {
  const rand = parseFloat(getComputedStyle(el.querySelector('.tw-start')!).paddingBottom)
  const zeile = el.querySelector('.tw-verz-gruppe > ul .tw-fn')?.getBoundingClientRect().height ?? 28
  return Math.floor((el.getBoundingClientRect().bottom - rand - el.querySelector('.tw-verz')!.getBoundingClientRect().bottom) / zeile * 10) / 10
})
/** Unterkante des Bereichs, der tiefer endet: „Häufig“, in der Werkstatt „Heute“. */
const untenBis = (page: Page) => page.evaluate(() => Math.max(...['.tw-heute', '.tw-haeufig'].map((s) => document.querySelector(s)?.getBoundingClientRect().bottom ?? 0)) - window.innerHeight)

/** Voll belegt: drei lange Aufgaben, Fristen (wo erlaubt) und drei gemerkte Objekte, gleich was andere Tests gerade anlegen. */
async function volleStartseite(page: Page) {
  await stelleFristen(page)
  const aufgabe = (n: number) => ({ id: `a${n}`, typ: 'material.freigabe.offen', typBezeichnung: 'Kalibrierung veranlassen', schluessel: `5000000${n}`, objekt: `5000000${n} Führungsleiste mit besonders langer Bezeichnung für die Presse ${n}`, transaktion: `MM05 5000000${n}`, text: null, vomSystem: true, rolle: 'Arbeitsvorbereitung', zustaendig: null, meine: true, frist: '2026-01-04T14:00:00Z', ueberfaellig: true, status: 'Offen', wiedervorlageAm: null, eskalationsstufe: 0, eskalationsRolle: null, erstelltAm: '2025-12-22T08:00:00Z', erledigtAm: null, erledigtVon: null, version: 1 })
  await page.route('**/api/vorgang/aufgaben?*', (r) => r.fulfill({ json: { zeilen: [1, 2, 3].map(aufgabe), treffer: 12, gesamt: 12, seite: 1, groesse: 3 } }))
}

for (const rolle of Object.keys(ROLLEN) as Rollenname[]) test.describe(`Startseite als ${rolle}`, () => {
  test.use({ rolle })

  test('zeigt genau, was die Rechte erlauben, und passt nach B13', async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    const ich = (await (await request.get('/api/system/ich')).json()) as { berechtigungen: string[]; benutzer: { systemverwalter: boolean } }
    await volleStartseite(page)
    await openLaunchpad(page)
    expect(await codes(page)).toEqual(erwarteteCodes(FUNKTIONSRECHTE, ich.berechtigungen, ich.benutzer.systemverwalter))
    const plus = await page.locator('.tw-verz .tw-neu').evaluateAll((alle) => alle.map((a) => /, (\w+)$/.exec(a.getAttribute('aria-label') ?? '')?.[1] ?? '').sort())
    expect(plus).toEqual(erwarteteCodes(ANLEGERECHTE, ich.berechtigungen, false))
    expect(await page.locator('.tw-haeufig .tw-tile').count()).toBeLessThanOrEqual(8)
    // Der ganze Weg steht in jeder Kachel auch im Verzeichnis: Fehlt eine aus Platzmangel, geht nichts verloren.
    for (const c of await page.locator('.tw-haeufig .tw-tile').evaluateAll((k) => k.map((x) => (x as HTMLElement).dataset.tcode ?? ''))) await expect(funktion(page, c)).toHaveCount(1)

    for (const [width, height] of [[2000, 1100], [1707, 960], [1366, 768], [1024, 768], [800, 1000], [400, 800]] as const) {
      await page.setViewportSize({ width, height })
      await page.waitForLoadState('networkidle')
      const wo = `${width}×${height}`
      await expect.poll(() => untenBis(page), `„Heute“ und „Häufig“ ohne Scrollen, ${wo}`).toBeLessThanOrEqual(0)
      if (width >= 1707) expect(await scrollt(page), `ganze Seite ohne Scrollen, ${wo}`).toBe(0)
      if (width === 1366) expect(await scrollt(page), `ganze Seite ohne Scrollen, ${wo}`).toBe(0)
      if (width === 1366 || width === 1707) expect(await reserve(page), `Platz für eine weitere Funktion, ${wo}`).toBeGreaterThanOrEqual(1)
      expect(await main(page).evaluate((el) => el.scrollWidth - el.clientWidth), `kein waagerechtes Scrollen, ${wo}`).toBe(0)
      const breiten = await page.locator('.tw-heute, .tw-haeufig .tw-tiles, .tw-verz').evaluateAll((b) => b.map((x) => { const r = x.getBoundingClientRect(); return `${Math.round(r.left)}–${Math.round(r.right)}` }))
      expect(new Set(breiten).size, `alle Bereiche gleich breit, ${wo}: ${breiten.join(' ')}`).toBe(1)
      const gekuerzt = await page.locator('.tw-fn-titel:visible, .tw-haeufig .tw-tile-title:visible').evaluateAll((t) => t.filter((x) => x.scrollWidth > x.clientWidth + 1).map((x) => x.textContent))
      expect(gekuerzt, `Namen ganz zu lesen, ${wo}`).toEqual([])
    }
  })
})

for (const rolle of Object.keys(ROLLEN) as Rollenname[]) test.describe(`Startseite als ${rolle} mit dem Finger`, () => {
  test.use({ rolle, hasTouch: true, isMobile: true, viewport: { width: 1707, height: 960 } })
  test('1707×960: ganz ohne Scrollen, mit Platz für eine weitere Funktion', async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    await volleStartseite(page)
    await openLaunchpad(page)
    await page.waitForLoadState('networkidle')
    expect(await scrollt(page)).toBe(0)
    expect(await reserve(page)).toBeGreaterThanOrEqual(1)
    const gekuerzt = await page.locator('.tw-verz h3:visible, .tw-fn-titel:visible').evaluateAll((t) => t.filter((x) => x.scrollWidth > x.clientWidth + 1 || x.getBoundingClientRect().height > 44).map((x) => x.textContent))
    expect(gekuerzt, 'Namen und Überschriften ganz und in einer Zeile').toEqual([])
  })
})

test('Eine lange Gruppe steht nur geteilt da, wo sie sonst nicht passt; die Fortsetzung heißt „weiter“', async ({ page }) => {
  const ueberschriften = page.locator('.tw-verz h3')
  await openLaunchpad(page)
  await expect(ueberschriften).toHaveCount(7)
  await page.setViewportSize({ width: 1366, height: 768 })
  await expect(ueberschriften.filter({ hasText: 'weiter' })).toHaveText(['Fertigung und Kapazität, weiter', 'Werkzeuge und Prüfmittel, weiter', 'Material und Partner, weiter'])
  // Jede Funktion genau einmal, in derselben Reihenfolge wie ungeteilt.
  const geteilt = await page.locator('.tw-verz .tw-fn-code').allTextContents()
  await page.setViewportSize({ width: 1707, height: 960 })
  await expect(ueberschriften).toHaveCount(7)
  expect(geteilt).toEqual(await page.locator('.tw-verz .tw-fn-code').allTextContents())
})

test.describe('Werkstatt am Tablet und Telefon', () => {
  test.use({ rolle: 'werker', hasTouch: true, isMobile: true, viewport: { width: 400, height: 800 } })
  test('„Rückmelden“ steht groß ganz oben, jedes Ziel ist mindestens 44 px hoch', async ({ page }) => {
    await openLaunchpad(page)
    await page.waitForLoadState('networkidle')
    const kacheln = page.locator('.tw-haeufig .tw-tile')
    const erste = await kacheln.first().boundingBox()
    await expect(kacheln.first()).toContainText('Rückmelden')
    expect(erste!.width).toBeGreaterThan(350)
    expect(erste!.y + erste!.height).toBeLessThan(250)
    await page.locator('.tw-verz summary').first().click()
    const klein = await main(page).locator('a:visible, button:visible, summary:visible').evaluateAll((z) => z.map((x) => { const r = (x.closest('.tw-tile') ?? x).getBoundingClientRect(); return { name: x.textContent, h: Math.round(r.height), w: Math.round(r.width) } }).filter((x) => x.h < 44 || x.w < 44))
    expect(klein).toEqual([])
    await kacheln.first().tap()
    await expect(page).toHaveURL(/#\/rueckmelden$/)
  })
})

for (const touch of [false, true]) test.describe(touch ? 'mit dem Finger' : 'mit der Maus', () => {
  test.use({ hasTouch: touch, isMobile: touch, expectedConsoleErrors: [/status of 500/] })
  for (const [width, height] of [[1707, 960], [1366, 768], [800, 1280], [400, 800]] as const) {
    test(`Nichts springt: Alles steht vor dem Laden, danach und bei Fehlern an derselben Stelle, ${width}×${height}`, async ({ page, request }) => {
      test.skip(!(await mitDatenbank(request)), OHNE_DB)
      await page.setViewportSize({ width, height })
      const lage = () => page.locator('.tw-heute, .tw-haeufig, .tw-verz').evaluateAll((b) => b.map((x) => { const r = x.getBoundingClientRect(); return [r.top, r.height] }))
      const fristen = page.getByRole('region', { name: 'Fristen im Betrieb' }).getByRole('listitem')
      await volleStartseite(page)
      let los = () => undefined as void
      const warte = new Promise<void>((r) => { los = r })
      await page.route(/\/api\/(?!system)/, async (r) => { await warte; await r.fallback() })
      await openLaunchpad(page)
      const vorher = await lage()
      await expect(fristen).toHaveCount(0)
      los()
      await expect(fristen).toHaveCount(3)
      await page.waitForLoadState('networkidle')
      expect(await lage(), 'geladen').toEqual(vorher)
      if (width >= 1707) expect(await scrollt(page), 'ganze Seite ohne Scrollen').toBe(0)
      await page.route(/\/api\/(?!system)/, (r) => r.fulfill({ status: 500, json: {} }))
      await page.reload()
      await expect(page.getByRole('button', { name: 'Zahlen erneut laden' })).toBeVisible()
      await expect(page.getByRole('button', { name: 'Fristen im Betrieb erneut laden' })).toBeVisible()
      expect(await lage(), 'gescheitert').toEqual(vorher)
    })
  }
})

test('„Zuletzt bearbeitet“: sechs Einträge zweispaltig in der breiten Karte, sonst drei, auf dem Telefon zwei; gleich hoch', async ({ page }) => {
  for (const hash of ['artikel/20000001', 'artikel/20000002', 'artikel/20000003', 'artikel/20000004', 'arbeitsplaetze/2101', 'werkstoffe/1.0503']) {
    await page.goto(`/#/${hash}`)
    await expect(page.locator('h1')).toContainText(hash.split('/')[1] ?? '')
  }
  await openLaunchpad(page)
  const karte = page.getByRole('navigation', { name: 'Zuletzt bearbeitet' })
  await expect(karte.getByRole('listitem').first()).toBeVisible()
  for (const [width, anzahl, spalten] of [[2560, 6, 2], [1920, 6, 2], [1366, 3, 1], [800, 6, 2], [400, 2, 1]] as const) {
    await page.setViewportSize({ width, height: 1000 })
    const lage = await karte.locator('li:visible').evaluateAll((z) => z.map((x) => { const r = x.getBoundingClientRect(); return { x: Math.round(r.left), unten: r.bottom } }))
    expect(lage.length, `Einträge bei ${width}`).toBe(anzahl)
    expect(new Set(lage.map((l) => l.x)).size, `Spalten bei ${width}`).toBe(spalten)
    const inhalt = (await karte.locator('.tw-heute-inhalt').boundingBox())!
    expect(Math.max(...lage.map((l) => l.unten)), `innerhalb des Platzes bei ${width}`).toBeLessThanOrEqual(inhalt.y + inhalt.height + 0.5)
  }
})

/** Eigene Rolle mit den genannten Rechten (samt Voraussetzungen) und ein Benutzer dazu, angemeldet in einem eigenen Browserkontext. */
async function eigeneRolle(browser: Browser, admin: APIRequestContext, rechte: string[]) {
  const katalog = (await (await admin.get('/api/system/berechtigungen')).json()) as { schluessel: string; voraussetzt: string[] }[]
  const mitVoraussetzungen = (alle: string[]) => {
    const menge = new Set(alle)
    for (const s of menge) for (const v of katalog.find((k) => k.schluessel === s)?.voraussetzt ?? []) menge.add(v)
    return [...menge]
  }
  const kennung = randomUUID().slice(0, 8)
  const daten = (r: string[], version: number) => ({ data: { name: `E2E Start ${kennung}`, beschreibung: '', berechtigungen: mitVoraussetzungen(r), version } })
  const angelegt = await admin.post('/api/system/rollen', daten(rechte, 0))
  expect(angelegt.status(), await angelegt.text()).toBe(201)
  let rolle = (await angelegt.json()) as { id: string; version: number }
  const anmeldename = `e2e.start.${kennung}`
  const neu = await admin.post('/api/system/benutzer', { data: { anmeldename, name: 'E2E Startseite', startpasswort: 'Start-Passwort-2027', aktiv: true, mandanten: [{ nummer: '900', rollen: [rolle.id] }], version: 0 } })
  expect(neu.status(), await neu.text()).toBe(201)
  const ctx = await browser.newContext({ storageState: { cookies: [], origins: [] }, extraHTTPHeaders: { 'X-TW-Anfrage': '1' } })
  expect((await ctx.request.post('/api/system/anmeldung', { data: { anmeldename, passwort: 'Start-Passwort-2027' } })).ok()).toBe(true)
  expect((await ctx.request.post('/api/system/ich/passwort', { data: { alt: 'Start-Passwort-2027', neu: 'mein eigenes Passwort 2027' } })).ok()).toBe(true)
  return {
    page: await ctx.newPage(),
    setze: async (r: string[]) => {
      const antwort = await admin.put(`/api/system/rollen/${rolle.id}`, daten(r, rolle.version))
      expect(antwort.ok(), await antwort.text()).toBe(true)
      rolle = (await antwort.json()) as typeof rolle
    },
    // Angemeldete Benutzer werden nicht gelöscht, sondern deaktiviert.
    raeumeAuf: async () => {
      await ctx.close()
      const { id, version } = (await neu.json()) as { id: string; version: number }
      const b = (await (await admin.get(`/api/system/benutzer/${id}`)).json()) as { version: number } | undefined
      await admin.put(`/api/system/benutzer/${id}`, { data: { anmeldename, name: 'E2E Startseite', aktiv: false, mandanten: [{ nummer: '900', rollen: [] }], version: b?.version ?? version } })
      await admin.delete(`/api/system/rollen/${rolle.id}?version=${rolle.version}`)
    },
  }
}
const codes = async (page: Page) => (await page.locator('.tw-verz .tw-fn-code').allTextContents()).sort()

test('Selbst gebaute Rolle: ohne Rechte, mit einem, nach dem Entzug im Betrieb; nie bleibt ein Ladefehler stehen', async ({ browser, request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
  const r = await eigeneRolle(browser, request, [])
  try {
    const { page } = r
    await openLaunchpad(page)
    expect(await codes(page)).toEqual(['SU3'])
    await expect(page.getByRole('heading', { name: 'Häufig' })).toHaveCount(0)
    await r.setze(['kalkulation.anfrage.sehen', 'material.artikel.sehen'])
    await page.reload()
    await expect(funktion(page, 'KA22')).toBeVisible()
    await page.waitForLoadState('networkidle')
    expect(await codes(page)).toEqual(['KA03', 'KA14', 'KA22', 'MM03', 'OMB1', 'SU3'])

    // Recht weg, während jemand arbeitet: Beim nächsten Besuch der Startseite ist die Funktion verschwunden, auch aus dem Befehlsfeld.
    await page.goto('/#/artikel')
    await expect(page.getByRole('heading', { level: 1 })).toContainText('Artikel')
    await r.setze(['material.artikel.sehen'])
    await page.goto('/#/')
    await expect(funktion(page, 'KA22')).toHaveCount(0)
    await expect(funktion(page, 'MM03')).toHaveCount(1)
    await expect(page.getByText('Nicht alle Zahlen geladen')).toHaveCount(0)
    await tcodeFeld(page).fill('anfrage')
    await expect(page.getByRole('option')).toHaveCount(0)
  } finally {
    await r.raeumeAuf()
  }
})

test('Andere Firma: Der Beleg geht nicht mit, eine Seite ohne Nummer schon; die neue Firma beginnt mit einer leeren, vollständigen Startseite', async ({ page, request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
  // Demobenutzer legen keine Mandanten an: Die zweite Firma und ihr leerer Bestand kommen hier als Antwort des Servers.
  const ich = (await (await request.get('/api/system/ich')).json()) as { mandant: { nummer: string } }
  const neu = { nummer: '100', name: 'Neue Firma mit einem recht langen Namen', istDemo: false, gesperrt: false }
  let aktiv = ich.mandant
  await page.route('**/api/system/ich', (r) => r.fulfill({ json: { ...ich, mandant: aktiv, mandanten: [ich.mandant, neu] } }))
  await page.route('**/api/system/ich/mandant', (r) => { aktiv = aktiv === neu ? ich.mandant : neu; return r.fulfill({ json: { ...ich, mandant: aktiv } }) })
  await page.route(/\/api\/(?!system)/, (r) => (aktiv === neu ? r.fulfill({ json: { zeilen: [], treffer: 0, gesamt: 0, offen: 0, inArbeit: 0, freizugeben: 0, zahlen: {}, seite: 1, groesse: 1 } }) : r.fallback()))
  const wechsle = async (nummer: string) => { await page.locator('.tw-shell-user summary').click(); await page.getByRole('button', { name: new RegExp(`Mandant wechseln: ${nummer}`) }).click(); await expect(page.getByText(new RegExp(`^Mandant ${nummer} · `)).first()).toBeVisible() }
  await page.goto('/#/artikel/50000005')
  await expect(page.locator('h1')).toContainText('50000005')
  await wechsle('100')
  await expect(page).toHaveURL(/#\/$/)
  await expect(page.getByRole('navigation', { name: 'Zuletzt bearbeitet' })).toContainText('Hier steht, was Sie zuletzt geöffnet haben.')
  await expect(page.getByRole('navigation', { name: 'Meine Aufgaben' })).toContainText('Nichts offen.')
  await expect(funktion(page, 'KA22')).toBeVisible()
  await expect(page.getByText(/Nicht alle Zahlen geladen|Nicht geladen/)).toHaveCount(0)
  await page.goto('/#/module')
  await expect(page.locator('h1')).toContainText('Module')
  await wechsle(ich.mandant.nummer)
  await expect(page).toHaveURL(/#\/module$/)
  await page.goto('/#/')
  await expect(page.getByRole('navigation', { name: 'Zuletzt bearbeitet' }).getByRole('link')).toHaveText([/50000005/])
})

test('„Einrichten“ bleibt offen, auch nach dem Neuladen; andere Gruppen springen dabei nicht', async ({ page }) => {
  await openLaunchpad(page)
  const preise = page.getByRole('region', { name: 'Preise', exact: true })
  const lage = () => page.locator('.tw-verz h3').evaluateAll((h) => h.map((x) => Math.round(x.getBoundingClientRect().left)))
  const vorher = await lage()
  await preise.getByText('Einrichten').click()
  await expect(funktion(page, 'OVK1')).toBeVisible()
  expect(await lage()).toEqual(vorher)
  await page.reload()
  await expect(funktion(page, 'OVK1')).toBeVisible()
  await expect(funktion(page, 'KA11')).toBeHidden()
  await funktion(page, 'OVK1').click()
  await expect(page).toHaveURL(/#\/preisregeln$/)
})

test.describe('Fehler beim Laden', () => {
  test.use({ expectedConsoleErrors: [/status of 500/] })
  test('Zahlen und Fristen fehlen: Die Seite sagt es, alles bleibt erreichbar', async ({ page, request }) => {
    test.skip(!(await mitDatenbank(request)), OHNE_DB)
    let kaputt = true
    await page.route(/\/api\/(kalkulation|vorgang\/leitung)/, (r) => (kaputt ? r.fulfill({ status: 500, json: {} }) : r.fallback()))
    await openLaunchpad(page)
    await expect(page.getByRole('button', { name: 'Fristen im Betrieb erneut laden' })).toBeVisible()
    await expect(funktion(page, 'KA22')).toBeVisible()
    kaputt = false
    await page.getByRole('button', { name: 'Zahlen erneut laden' }).click()
    await expect(page.getByRole('button', { name: 'Zahlen erneut laden' })).toHaveCount(0)
    await expect(page.locator('.tw-tile[data-tcode="KA03"]')).toContainText('in Arbeit')
  })
})

test('Tastatur: Tab erreicht Kachel und „+“, Pfeile gehen durch das Verzeichnis, der Fokus ist zu sehen', async ({ page }) => {
  await openLaunchpad(page)
  const haeufig = page.getByRole('region', { name: 'Häufig' })
  await haeufig.getByRole('link', { name: 'Anfragen', exact: true }).focus()
  await page.keyboard.press('Tab')
  await expect(haeufig.getByRole('link', { name: 'Anfrage anlegen, KA21' })).toBeFocused()
  await funktion(page, 'KA22').focus()
  await page.keyboard.press('ArrowDown')
  await expect(funktion(page, 'KA03')).toBeFocused()
  expect(await funktion(page, 'KA03').evaluate((el) => getComputedStyle(el).outlineStyle)).toBe('solid')
  await page.keyboard.press('Enter')
  await expect(page).toHaveURL(/#\/kalkulationen$/)
})
