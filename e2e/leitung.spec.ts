import type { APIRequestContext, Page } from '@playwright/test'
import { alsAdmin, expect, listenzeilen, mitDatenbank, OHNE_DB, openLaunchpad, tcodeFeld, test, testnummer } from './fixtures'
import { stelleFristen } from './leitung-ansichten'

// Leitungsübersicht, Belegnummern im Befehlsfeld und Hilfe (F1), in den Rollen Administrator, Arbeitsvorbereitung und Vertrieb.
const B = '/api/ressourcen/betriebsmittel'
const N = '/api/kalkulation/anfragen'

test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

const befehl = async (page: Page, eingabe: string) => { await tcodeFeld(page).fill(eingabe); await tcodeFeld(page).press('Enter') }
const uebersicht = (page: Page) => page.getByRole('region', { name: 'Fristen im Betrieb' })

/** Vorrichtung, deren Frist vorbei ist: Der Wächter legt der Arbeitsvorbereitung eine überfällige Aufgabe an. */
async function ueberfaellig(request: APIRequestContext, name: string) {
  const res = await request.post(B, { data: { bezeichnung: name, art: 'Vorrichtung', status: 'Verfuegbar', eigentum: 'Eigen', faelligAm: '2026-01-07', version: 0 } })
  expect(res.status(), await res.text()).toBe(201)
  const m = (await res.json()) as { id: string; nummer: string }
  await expect.poll(async () => (await listenzeilen(request, `/api/vorgang/aufgaben?sicht=Alle&nummern=${m.nummer}`)).length, { timeout: 15_000 }).toBe(1)
  return m
}

test.describe('Administrator', () => {
  test('Startseite passt bei 1707×960 auch mit Fristen und eigenen Aufgaben ohne Scrollen', async ({ page, request }, info) => {
    const m = await ueberfaellig(request, `Startseite ${testnummer(info)}`)
    try {
      // Eigene Aufgaben hat der Demo-Administrator nur, wenn ein anderer Test ihm gerade eine gibt: Hier stehen immer welche.
      await page.route('**/api/vorgang/aufgaben?*', async (r) => r.fulfill({ response: await request.get('/api/vorgang/aufgaben?sicht=Alle&groesse=3') }))
      await openLaunchpad(page)
      await expect(uebersicht(page).getByRole('link', { name: /^Aufgaben, Arbeitsvorbereitung/ })).toBeVisible()
      await expect(page.getByRole('navigation', { name: 'Meine Aufgaben' })).toBeVisible()
      await expect(page.getByRole('button', { name: /^Angebote nachfassen/ })).toBeVisible()
      await expect(page.getByRole('button', { name: /^Module/ })).toBeInViewport({ ratio: 1 })
      expect(await page.locator('main').evaluate((el) => el.scrollHeight - el.clientHeight)).toBe(0)
    } finally {
      await request.delete(`${B}/${m.id}`)
    }
  })

  test('Startseite passt auch beim Systemverwalter mit Fristen, eigenen Aufgaben und „Zuletzt bearbeitet“', async ({ page, request }) => {
    // Der Demo-Administrator sieht „Mandanten“ und „Update“ nicht; hier ist er für die Anzeige Systemverwalter.
    await page.route('**/api/system/ich', async (r) => {
      const ich = (await (await r.fetch()).json()) as { benutzer: object; berechtigungen: string[] }
      await r.fulfill({ json: { ...ich, benutzer: { ...ich.benutzer, systemverwalter: true }, berechtigungen: [...ich.berechtigungen, 'system.update.ausfuehren'] } })
    })
    await page.route('**/api/vorgang/aufgaben?*', async (r) => r.fulfill({ response: await request.get('/api/vorgang/aufgaben?sicht=Alle&groesse=3') }))
    await stelleFristen(page)
    await page.goto('/#/artikel/50000005')
    await expect(page.getByRole('heading', { level: 1, name: /50000005/ })).toBeVisible()
    await page.goto('/#/')
    await expect(uebersicht(page).getByRole('listitem')).toHaveCount(3)
    await expect(page.getByRole('navigation', { name: 'Meine Aufgaben' })).toBeVisible()
    await expect(page.getByRole('navigation', { name: 'Zuletzt bearbeitet' }).getByRole('link', { name: /50000005/ })).toBeVisible()
    await expect(page.getByRole('button', { name: /^Mandanten/ })).toBeVisible()
    await expect(page.getByRole('button', { name: /^Update/ })).toBeInViewport({ ratio: 1 })
    expect(await page.locator('main').evaluate((el) => el.scrollHeight - el.clientHeight)).toBe(0)
  })

  test('Übersicht: jede Zahl öffnet genau ihre Zeilen, „bei“ lässt sich wegnehmen', async ({ page, request }, info) => {
    const m = await ueberfaellig(request, `Leitung ${testnummer(info)}`)
    try {
      await openLaunchpad(page)
      const link = uebersicht(page).getByRole('link', { name: /^Aufgaben, Arbeitsvorbereitung: \d+ überfällig$/ })
      const zahl = Number(/\d+/.exec((await link.getAttribute('aria-label')) ?? '')?.[0])
      expect(zahl).toBeGreaterThan(0)
      await link.click()
      await expect(page).toHaveURL(/#\/aufgaben\?sicht=Alle&faellig=Ueberfaellig&bei=Arbeitsvorbereitung$/)
      await expect(page.locator('#au-faellig')).toContainText('überfällig')
      const zeilen = page.getByRole('table', { name: 'Aufgabenliste' }).locator('tbody tr')
      await expect(zeilen.filter({ hasText: m.nummer })).toBeVisible()
      // Andere Tests legen nebenher Betriebsmittel an: Es zählt, dass jede Zeile überfällig ist und dort liegt.
      for (const text of await zeilen.allInnerTexts()) { expect(text).toContain('überfällig'); expect(text).toContain('Arbeitsvorbereitung') }
      await page.getByRole('button', { name: 'Filter „bei Arbeitsvorbereitung“ entfernen' }).click()
      await expect(page).toHaveURL(/#\/aufgaben\?sicht=Alle&faellig=Ueberfaellig$/)
      await page.goBack()
      await expect(uebersicht(page)).toBeVisible()
    } finally {
      await request.delete(`${B}/${m.id}`)
    }
  })

  test('Meine Aufgaben: selbst nichts zu tun, aber bei anderen ist etwas überfällig', async ({ page, request }, info) => {
    const m = await ueberfaellig(request, `Andere ${testnummer(info)}`)
    try {
      // Der Demo-Administrator hat eigene Aufgaben nur aus Eskalationen; die Liste „Ich“ ist für den Test leer.
      await page.route('**/api/vorgang/aufgaben?*sicht=Meine*', (r) => r.fulfill({ json: { zeilen: [], treffer: 0, gesamt: 0, seite: 1, groesse: 100 } }))
      await page.goto('/#/aufgaben')
      await page.getByRole('link', { name: /^Bei anderen (ist|sind) \d+ Aufgaben? überfällig$/ }).click()
      await expect(page).toHaveURL(/sicht=Alle&faellig=Ueberfaellig$/)
      await expect(page.getByRole('row', { name: new RegExp(m.nummer) })).toBeVisible()
    } finally {
      await request.delete(`${B}/${m.id}`)
    }
  })

  test('Befehlsfeld: Artikel direkt, gleiche Nummer zur Auswahl, T-Code geht vor, Unbekanntes benannt', async ({ page, request }) => {
    await openLaunchpad(page)
    await befehl(page, '50000005')
    await expect(page).toHaveURL(/#\/artikel\/50000005$/)
    await expect(tcodeFeld(page)).toHaveValue('')

    const partner = (await listenzeilen<{ nummer: string }>(request, '/api/partner?groesse=1'))[0]?.nummer ?? ''
    await befehl(page, partner)
    await expect(page).toHaveURL(new RegExp(`#/partner/${partner}$`))
    const kalkulation = (await listenzeilen<{ nummer: number }>(request, '/api/kalkulation?groesse=1'))[0]?.nummer ?? 0
    await befehl(page, `${kalkulation}/1`)
    await expect(page).toHaveURL(new RegExp(`#/kalkulationen/${kalkulation}/1$`))

    // Gleiche Nummer in zwei Bereichen gibt es in den Demodaten nicht: Die Antwort ist gestellt.
    await page.route('**/api/system/nummern?nummer=4711', (r) => r.fulfill({ json: [{ art: 'Artikel', bezeichnung: '4711 Halteplatte', transaktion: 'MM03 50000005' }, { art: 'Kalkulation', bezeichnung: '4711 Buchse', transaktion: `KA02 ${kalkulation}` }] }))
    await befehl(page, '4711')
    const wahl = page.getByRole('dialog', { name: 'Was soll mit 4711 geöffnet werden?' })
    await expect(wahl.getByRole('button', { name: 'Artikel 4711 Halteplatte' })).toBeFocused()
    await page.keyboard.press('Escape')
    await expect(wahl).toBeHidden()
    await expect(tcodeFeld(page)).toHaveValue('4711')
    await tcodeFeld(page).press('Enter')
    await expect(wahl.getByRole('button', { name: 'Artikel 4711 Halteplatte' })).toBeFocused()
    await page.keyboard.press('Tab')
    await page.keyboard.press('Enter')
    await expect(page).toHaveURL(new RegExp(`#/kalkulationen/${kalkulation}$`))

    let gefragt = 0
    await page.route('**/api/system/nummern?*', (r) => { gefragt++; return r.fallback() })
    await befehl(page, 'mm03')
    await expect(page).toHaveURL(/#\/artikel$/)
    expect(gefragt).toBe(0)
    await befehl(page, '99999999')
    await expect(page.locator('#tcode-error')).toContainText('„99999999“ gibt es nicht, weder als Transaktion noch als Nummer.')
  })

  test('F1 hält Eingaben und Fokus, die Suche versteht Alltagssprache, Esc schließt nur die Hilfe', async ({ page }) => {
    await page.goto('/#/anfrage-anlegen')
    const feld = page.locator('#an-kundenreferenz')
    await feld.fill('BE-4711')
    await page.keyboard.press('F1')
    const hilfe = page.getByRole('dialog', { name: 'Hilfe: Anfrage anlegen (KA21)' })
    await expect(hilfe).toBeVisible()
    await expect(hilfe).toHaveAccessibleDescription(/Kundenanfrage mit ihren Teilen/)
    await expect(hilfe.getByRole('searchbox')).toBeFocused()
    await page.keyboard.press('Escape')
    await expect(hilfe).toBeHidden()
    await expect(feld).toBeFocused()
    await expect(feld).toHaveValue('BE-4711')

    // Aus der Hilfe heraus verlässt man eine Seite mit Eingaben erst nach der Rückfrage.
    await page.getByRole('button', { name: 'Hilfe zu dieser Seite' }).click()
    await hilfe.getByRole('searchbox').fill('Angebot schreiben')
    await expect(hilfe.getByRole('region', { name: 'Anwendungen' }).getByRole('link').first()).toHaveText('VA21 Angebot anlegen')
    await hilfe.getByRole('searchbox').press('Enter')
    await page.getByRole('alertdialog').getByRole('button', { name: /verwerfen|verlassen/i }).click()
    await expect(page).toHaveURL(/#\/angebot-anlegen$/)
  })

  test('F1 öffnet auch über einem Dialog und verschluckt die Taste des Browsers', async ({ page }) => {
    await openLaunchpad(page)
    await page.evaluate(() => { window.addEventListener('keydown', (e) => { if (e.key === 'F1') document.documentElement.dataset.f1 = String(e.defaultPrevented) }) })
    await page.keyboard.press('F1')
    await expect(page.locator('html')).toHaveAttribute('data-f1', 'true')
    await expect(page.getByRole('dialog', { name: 'Hilfe: Startseite' })).toBeVisible()
  })
})

test.describe('Vertrieb', () => {
  test.use({ rolle: 'vertrieb' })

  test('keine Übersicht, Anfrage per Nummer, Fälligkeit in KA22, Hilfe nur zu Erlaubtem', async ({ page, request }, info) => {
    const res = await request.post(N, { data: { kopf: { kunde: `Leitung ${testnummer(info)}`, eingang: '2026-01-02', angebotsfrist: '2026-01-07' }, zeilen: [] } })
    expect(res.status(), await res.text()).toBe(201)
    const { nummer } = ((await res.json()) as { anfrage: { nummer: number } }).anfrage
    try {
      let gefragt = 0
      await page.route('**/api/vorgang/leitung', (r) => { gefragt++; return r.fallback() })
      await openLaunchpad(page)
      await page.waitForLoadState('networkidle')
      await expect(uebersicht(page)).toHaveCount(0)
      expect(gefragt).toBe(0)

      await befehl(page, String(nummer))
      await expect(page).toHaveURL(new RegExp(`#/anfragen/${nummer}$`))
      await page.goto('/#/anfragen?faellig=Ueberfaellig')
      await expect(page.getByRole('row', { name: new RegExp(String(nummer)) })).toBeVisible()
      await page.goto('/#/anfragen?faellig=Heute')
      await expect(page.getByRole('row', { name: new RegExp(String(nummer)) })).toHaveCount(0)

      await page.keyboard.press('F1')
      const hilfe = page.getByRole('dialog', { name: /^Hilfe: / })
      await hilfe.getByRole('searchbox').fill('Rechte vergeben')
      await expect(hilfe.getByText('Nichts gefunden. Ein anderes Wort versuchen.')).toBeVisible()
    } finally {
      await alsAdmin(async (admin) => { await admin.delete(`${N}/${((await (await admin.get(`${N}/${nummer}`)).json()) as { id: string }).id}`) })
    }
  })
})

test.describe('Werker', () => {
  test.use({ rolle: 'werker' })

  test('ohne Leserecht dieselbe Meldung wie bei einer Nummer, die es nicht gibt', async ({ page }) => {
    const kalkulation = await alsAdmin(async (admin) => String((await listenzeilen<{ nummer: number }>(admin, '/api/kalkulation?groesse=1'))[0]?.nummer))
    await page.goto('/#/')
    for (const nummer of [kalkulation, '99999999']) {
      await befehl(page, nummer)
      await expect(page.locator('#tcode-error')).toContainText(`„${nummer}“ gibt es nicht, weder als Transaktion noch als Nummer.`)
    }
  })
})
