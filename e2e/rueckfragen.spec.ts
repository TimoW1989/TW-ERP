import AxeBuilder from '@axe-core/playwright'
import type { Page } from '@playwright/test'
import { authDatei, type Rollenname } from './anmeldung-zustand'
import { anfrageLoeschen, anfragePerApi } from './anfrage-ansichten'
import { VO } from './auftrag-ansichten'
import { scanne } from './fertigung-ansichten'
import { alsAdmin, expect, mitDatenbank, OHNE_DB, test } from './fixtures'
import { aufgabe, fragen, karte, oeffneAufgabe } from './rueckfragen-ansichten'

// Rückfragen zwischen Abteilungen, ganze Abläufe mit gezählten Klicks (docs/welle21-vorgang.md). Jeder Test legt sein eigenes Objekt an; es bleibt stehen.
test.beforeEach(async ({ request }) => { test.skip(!(await mitDatenbank(request)), OHNE_DB) })
const kennung = () => `RF${Date.now().toString(36).toUpperCase()}${Math.floor(Math.random() * 90 + 10)}`
const anzeige = (tag: string) => tag.split('-').reverse().join('.')

async function klickzaehler(page: Page) {
  await page.evaluate(() => { const w = window as unknown as { klicks: number }; w.klicks = 0; window.addEventListener('pointerdown', () => { w.klicks++ }, true) })
  return () => page.evaluate(() => (window as unknown as { klicks: number }).klicks)
}

test.describe('Vertrieb fragt nach einem früheren Termin', () => {
  test.use({ rolle: 'vertrieb' })
  test('zugesagt, übernommen und mit der Nummer der Rückfrage bestätigt', async ({ page, browser }) => {
    test.slow()
    // Position 10 ist früher zugesagt als Position 20: Ihr Tag ist sicher ein Arbeitstag und wird der Wunsch für beide.
    const teil = (lieferzeitAt: number) => ({ art: 'Zuschnitt', werkstoff: 'PE1000', sorte: 'REIN', oberflaeche: 'Gehobelt', laengeMm: 1000, breiteMm: 625, staerkeMm: 20, menge: 4, einheit: 'STK', lieferzeitAt })
    const { nummer, frueher } = await alsAdmin(async (r) => {
      interface Antwort { nummer: string; version: number; positionen: { nummer: number; einteilungen: { nummer: number; version: number; vorschlag: string | null; bestaetigterTermin: string | null }[] }[] }
      const neu = await r.post(VO, { data: { partner: '100001', bestellnummer: kennung(), positionen: [teil(10), teil(30)] } })
      expect(neu.ok(), await neu.text()).toBe(true)
      let a = (await neu.json()) as Antwort
      const offen = a.positionen.flatMap((p) => p.einteilungen.filter((t) => !t.bestaetigterTermin).map((t) => ({ position: p.nummer, einteilung: t.nummer, version: t.version, termin: t.vorschlag })))
      if (offen.length > 0) {
        const z = await r.post(`${VO}/${a.nummer}/termine`, { data: { zusagen: offen } })
        expect(z.ok(), await z.text()).toBe(true)
        a = (await z.json()) as Antwort
      }
      const b = await r.post(`${VO}/${a.nummer}/bestaetigen`, { data: { version: a.version, entspricht: true } })
      expect(b.ok(), await b.text()).toBe(true)
      a = (await b.json()) as Antwort
      const [eins, zwei] = a.positionen.map((p) => p.einteilungen[0]?.bestaetigterTermin ?? '')
      expect(zwei && eins && zwei > eins).toBe(true)
      return { nummer: a.nummer, frueher: eins ?? '' }
    })

    // Fragen: 2 Klicks, der Wunschtermin und der Text.
    await page.goto(`/#/auftraege/${nummer}`)
    await expect(karte(page)).toBeVisible()
    const klicks = await klickzaehler(page)
    await fragen(page, 'Termin vorziehen')
    await page.keyboard.type('Der Kunde baut früher auf.')
    await page.getByLabel(/^Wunschtermin/).fill(frueher)
    await karte(page).getByRole('button', { name: 'Senden' }).click()
    await expect(karte(page).getByText(/^RF-\d{4}-\d{4,} ist bei Arbeitsvorbereitung\.$/)).toBeVisible()
    expect(await klicks()).toBe(2)
    const rf = /RF-\d{4}-\d{4,}/.exec(await karte(page).innerText())?.[0] ?? ''

    // Entscheiden: ein Klick, der Wunschtermin steht schon da.
    const ctx = await browser.newContext({ storageState: authDatei('av' satisfies Rollenname), locale: 'de-DE', timezoneId: 'Europe/Berlin', baseURL: new URL(page.url()).origin })
    try {
      const av = await ctx.newPage()
      await oeffneAufgabe(av, rf)
      const ihre = await klickzaehler(av)
      await expect(av.getByLabel('Termin', { exact: true })).toHaveValue(frueher)
      await aufgabe(av).getByRole('button', { name: 'Zugesagt', exact: true }).click()
      await expect(aufgabe(av).getByText(new RegExp(`^Zugesagt: ${anzeige(frueher)} ·`))).toBeVisible()
      expect(await ihre()).toBe(1)
      await expect(av.getByText('€')).toHaveCount(0)
    } finally { await ctx.close() }

    // Zurück beim Vertrieb: Die Antwort liegt in „Meine Aufgaben“, der Termin am Auftrag ist noch ein Vorschlag.
    await oeffneAufgabe(page, rf)
    await expect(aufgabe(page).getByText(/^Noch zu tun:/)).toBeVisible()
    await page.goto(`/#/auftraege/${nummer}`)
    await expect(async () => {
      await page.reload()
      await expect(page.getByText(`Zugesagt zum ${anzeige(frueher)}, noch nicht übernommen.`)).toBeVisible({ timeout: 3000 })
    }).toPass({ timeout: 30_000 })
    await page.getByRole('button', { name: 'Übernehmen', exact: true }).click()
    await expect(page.getByRole('table', { name: 'Was sich ändert' })).toContainText(anzeige(frueher))
    await page.getByRole('button', { name: /^Änderung bestätigen/ }).click()
    await expect(page.getByText('Änderung bestätigt.')).toBeVisible()
    await expect(page.getByText('noch nicht übernommen.')).toHaveCount(0)

    const nachher = await alsAdmin(async (r) => ((await (await r.get(`${VO}/${nummer}`)).json()) as { positionen: { einteilungen: { bestaetigterTermin: string }[] }[] }).positionen.map((p) => p.einteilungen[0]?.bestaetigterTermin))
    expect(nachher).toEqual([frueher, frueher])
    await page.reload()
    await expect(karte(page).getByText('Frühere Rückfragen (1)')).toBeVisible()
    await page.goto('/#/aufgaben')
    await expect(page.getByRole('heading', { level: 1, name: 'Meine Aufgaben' })).toBeVisible()
    await expect(page.getByRole('row').filter({ hasText: rf })).toHaveCount(0)
  })
})

test.describe('Werker fragt nach der Zeichnung', () => {
  test.use({ rolle: 'werker', viewport: { width: 800, height: 1280 } })
  test('zwei Antipper, die Antwort steht beim nächsten Scan da', async ({ page, browser }) => {
    test.slow()
    const nummer = await alsAdmin(async (r) => {
      const F = '/api/fertigung/auftraege'
      const a = (await (await r.post(F, { data: { art: 'Lager', bezeichnung: `Bolzen ${kennung()}`, menge: 10 } })).json()) as { nummer: string; version: number }
      const s = await r.put(`${F}/${a.nummer}`, { data: { version: a.version, menge: 10, einstellteile: 0, ausschussProzent: 0, arbeitsgaenge: [{ bezeichnung: 'Drehen', arbeitsplatz: '2101', ruestzeitMin: 10, stueckzeitMin: 2, teileJeEinheit: 1, bedienanteil: 1 }] } })
      expect(s.ok(), await s.text()).toBe(true)
      expect((await r.post(`${F}/freigeben`, { data: { auftraege: [{ nummer: a.nummer, version: ((await s.json()) as { version: number }).version }] } })).ok()).toBe(true)
      return a.nummer
    })
    await page.goto('/#/rueckmelden')
    await scanne(page, nummer)
    const klicks = await klickzaehler(page)
    await page.getByRole('button', { name: 'Frage', exact: true }).click()
    const stichwort = page.getByRole('button', { name: 'Zeichnung unklar' })
    // Mit Handschuhen zu treffen.
    expect((await stichwort.boundingBox())?.height).toBeGreaterThanOrEqual(56)
    await stichwort.click()
    await expect(page.getByText('Frage gesendet.')).toBeVisible()
    expect(await klicks()).toBe(2)
    await expect(page.getByText('€')).toHaveCount(0)
    const rf = /RF-\d{4}-\d{4,}/.exec(await page.locator('.tw-listbody').innerText())?.[0] ?? ''

    const als = async (rolle: Rollenname, tun: (p: Page) => Promise<void>) => {
      const ctx = await browser.newContext({ storageState: authDatei(rolle), locale: 'de-DE', timezoneId: 'Europe/Berlin', baseURL: new URL(page.url()).origin })
      try { await tun(await ctx.newPage()) } finally { await ctx.close() }
    }
    await als('av', async (av) => {
      await oeffneAufgabe(av, rf)
      const detail = aufgabe(av)
      await expect(detail.getByText('Arbeitsgang 0010 Drehen. Zeichnung unklar')).toBeVisible()
      await detail.getByRole('textbox', { name: 'Antwort' }).fill('Fase 1 × 45° rundum.')
      await av.keyboard.press('Control+Enter')
      await expect(detail.locator('.tw-of-antwort').getByText('Fase 1 × 45° rundum.')).toBeVisible()
    })
    const gelesen = page.waitForResponse((r) => r.url().endsWith('/gelesen') && r.ok())
    await scanne(page, nummer)
    await expect(page.getByText('Fase 1 × 45° rundum.')).toBeVisible()
    await expect(page.getByText('Antwort auf „Arbeitsgang 0010 Drehen. Zeichnung unklar“')).toBeVisible()
    // Gelesen heißt erledigt: Beim nächsten Scan steht sie eingeklappt.
    await gelesen
    await page.reload()
    await scanne(page, nummer)
    await expect(page.getByText('Fragen zum Auftrag (1)')).toBeVisible()
    await expect(page.getByText('Fase 1 × 45° rundum.')).toBeHidden()
  })
})

test.describe('Kalkulator fragt zur Anfrageposition', () => {
  test.use({ rolle: 'kalkulator' })
  test('im Fenster über der Teileliste, danach steht das Zeichen in der Zeile', async ({ page }) => {
    const m = await alsAdmin((r) => anfragePerApi(r, kennung()))
    try {
      await page.goto(`/#/anfragen/${m.nummer}`)
      await page.getByRole('button', { name: 'Befehle zu Position 2' }).click()
      await page.getByRole('menuitem', { name: 'Technische Klärung …' }).click()
      const dialog = page.getByRole('dialog')
      await expect(dialog.getByRole('textbox', { name: 'Technische Klärung' })).toBeFocused()
      const { violations } = await new AxeBuilder({ page }).include('[role="dialog"]').withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze()
      expect(violations.map((v) => v.id)).toEqual([])
      await page.keyboard.type('Reicht die Spannweite der Maschine?')
      await page.keyboard.press('Control+Enter')
      await expect(dialog.getByText(/^RF-\d{4}-\d{4,} ist bei Arbeitsvorbereitung\.$/)).toBeVisible()
      await page.keyboard.press('Escape')
      await expect(dialog).toHaveCount(0)
      await expect(page.getByRole('row').filter({ has: page.getByRole('button', { name: 'Befehle zu Position 2' }) }).getByRole('button', { name: /Rückfrage/ })).toBeVisible()
    } finally { await alsAdmin((r) => anfrageLoeschen(r, m.nummer)) }
  })
})
