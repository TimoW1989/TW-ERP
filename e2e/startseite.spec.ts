import type { Page } from '@playwright/test'
import { ANLEGERECHTE, erwarteteCodes, FUNKTIONSRECHTE } from '../web/src/testdaten/funktionsrechte'
import { ROLLEN, type Rollenname } from './anmeldung-zustand'
import { expect, funktion, mitDatenbank, OHNE_DB, openLaunchpad, test } from './fixtures'
import { stelleFristen } from './leitung-ansichten'

// Startseite (Welle 18): „Heute“, „Häufig“ und „Alle Funktionen“ je Rolle; Maße nach Leitplanke B13.
const main = (page: Page) => page.locator('main')
const scrollt = (page: Page) => main(page).evaluate((el) => el.scrollHeight - el.clientHeight)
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
    const codes = async (s: string) => (await page.locator(s).allTextContents()).sort()
    expect(await codes('.tw-verz .tw-fn-code')).toEqual(erwarteteCodes(FUNKTIONSRECHTE, ich.berechtigungen, ich.benutzer.systemverwalter))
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
      if (width === 1366 && rolle !== 'system') expect(await scrollt(page), `ganze Seite ohne Scrollen, ${wo}`).toBe(0)
      expect(await main(page).evaluate((el) => el.scrollWidth - el.clientWidth), `kein waagerechtes Scrollen, ${wo}`).toBe(0)
      const breiten = await page.locator('.tw-heute, .tw-haeufig .tw-tiles, .tw-verz').evaluateAll((b) => b.map((x) => { const r = x.getBoundingClientRect(); return `${Math.round(r.left)}–${Math.round(r.right)}` }))
      expect(new Set(breiten).size, `alle Bereiche gleich breit, ${wo}: ${breiten.join(' ')}`).toBe(1)
      const gekuerzt = await page.locator('.tw-fn-titel:visible, .tw-haeufig .tw-tile-title:visible').evaluateAll((t) => t.filter((x) => x.scrollWidth > x.clientWidth + 1).map((x) => x.textContent))
      expect(gekuerzt, `Namen ganz zu lesen, ${wo}`).toEqual([])
    }
  })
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

test('Nichts springt: „Häufig“ und „Alle Funktionen“ stehen vor und nach dem Laden an derselben Stelle', async ({ page, request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
  await volleStartseite(page)
  let los = () => undefined as void
  const warte = new Promise<void>((r) => { los = r })
  await page.route(/\/api\/(?!system)/, async (r) => { await warte; await r.fallback() })
  await openLaunchpad(page)
  const lage = () => page.locator('.tw-heute, .tw-haeufig, .tw-verz').evaluateAll((b) => b.map((x) => { const r = x.getBoundingClientRect(); return [r.top, r.height] }))
  const vorher = await lage()
  await expect(page.getByRole('region', { name: 'Fristen im Betrieb' }).getByRole('listitem')).toHaveCount(0)
  los()
  await expect(page.getByRole('region', { name: 'Fristen im Betrieb' }).getByRole('listitem')).toHaveCount(3)
  await page.waitForLoadState('networkidle')
  expect(await lage()).toEqual(vorher)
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
