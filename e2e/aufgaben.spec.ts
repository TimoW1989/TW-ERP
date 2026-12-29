import type { APIRequestContext, Page } from '@playwright/test'
import { bestaetige, expect, FP, listenzeilen, mitDatenbank, OHNE_DB, tcodeFeld, test, testnummer, waehle } from './fixtures'

// Aufgaben (SBWP) und Automatiken (SM36): der Wächter des Hosts läuft wie im Betrieb. Jeder Test arbeitet an einem eigenen Betriebsmittel.
const B = `${FP}/betriebsmittel`
const AUFGABEN = '/api/vorgang/aufgaben'

test.beforeEach(async ({ request }) => {
  test.skip(!(await mitDatenbank(request)), OHNE_DB)
})

const tag = (tage: number) => { const d = new Date(); d.setDate(d.getDate() + tage); return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}` }

interface Mittel { id: string; nummer: string; version: number }
async function mittelAnlegen(request: APIRequestContext, bezeichnung: string, faelligAm: string): Promise<Mittel> {
  const res = await request.post(B, { data: { bezeichnung, art: 'Vorrichtung', status: 'Verfuegbar', eigentum: 'Eigen', faelligAm, version: 0 } })
  expect(res.status(), await res.text()).toBe(201)
  return (await res.json()) as Mittel
}
async function mittelLoeschen(request: APIRequestContext, m: Mittel) {
  await request.delete(`${B}/${m.id}`)
}
/** Wartet, bis der Hintergrunddienst nachgezogen hat. */
const aufgabeDa = (request: APIRequestContext, nummer: string, da: boolean) =>
  expect.poll(async () => (await listenzeilen(request, `${AUFGABEN}?nummern=${nummer}&sicht=Gruppe`)).length, { timeout: 15_000 }).toBe(da ? 1 : 0)
const zeile = (page: Page, nummer: string) => page.getByRole('table', { name: 'Aufgabenliste' }).getByRole('row', { name: new RegExp(nummer) })

test.describe('als Arbeitsvorbereitung', () => {
  test.use({ rolle: 'av' })

  test('Startseite, Zähler und SBWP führen zum Objekt; die nächste Prüffrist erledigt die Aufgabe', async ({ page, request }, info) => {
    const m = await mittelAnlegen(request, `Lehre ${testnummer(info)}`, tag(-20))
    try {
      await aufgabeDa(request, m.nummer, true)
      await page.goto('/#/')
      const vorrat = page.getByRole('navigation', { name: 'Meine Aufgaben' })
      await expect(vorrat.getByRole('listitem').first()).toContainText('überfällig')
      await page.getByRole('link', { name: /^Meine Aufgaben, \d+ offen, davon \d+ überfällig$/ }).click()
      await expect(page).toHaveURL(/#\/aufgaben$/)
      await expect(page.getByRole('navigation', { name: 'Pfad' })).toContainText('Aufgaben')

      await page.getByLabel('Suche').fill(m.nummer)
      await expect(zeile(page, m.nummer)).toContainText('Prüfung veranlassen')
      await expect(zeile(page, m.nummer)).toContainText('überfällig')
      await page.getByLabel('Suche').press('Enter')
      const karte = page.getByRole('region', { name: new RegExp(`^Prüfung veranlassen: ${m.nummer}`) })
      await expect(karte.getByText(/Erledigt sich selbst, sobald am Betriebsmittel die nächste Frist eingetragen ist/)).toBeVisible()
      await karte.getByRole('button', { name: 'Änderungsprotokoll' }).click()
      await expect(karte.getByRole('table', { name: 'Änderungen' })).toContainText('System: An Prüffristen erinnern')
      await karte.getByRole('link', { name: 'Öffnen (CF02)' }).click()

      await expect(page).toHaveURL(new RegExp(`#/betriebsmittel/${m.nummer}$`))
      await page.locator('#cf-faelligAm').fill(tag(365))
      await page.keyboard.press('Control+s')
      await expect(page.getByText(/gesichert\.$/)).toBeVisible()
      await aufgabeDa(request, m.nummer, false)

      await page.goto('/#/aufgaben?stand=Abgeschlossen&sicht=Gruppe')
      await page.getByLabel('Suche').fill(m.nummer)
      await expect(zeile(page, m.nummer)).toContainText('erledigt')
      await expect(zeile(page, m.nummer)).toContainText('System')
    } finally {
      await mittelLoeschen(request, m)
    }
  })

  test('annehmen, kommentieren, zurückstellen und wieder finden, von Hand erledigen und wieder öffnen', async ({ page, request }, info) => {
    const m = await mittelAnlegen(request, `Lehre ${testnummer(info)}`, tag(10))
    try {
      await aufgabeDa(request, m.nummer, true)
      await tcodeOeffnen(page, 'SBWP')
      await page.getByLabel('Suche').fill(m.nummer)
      await zeile(page, m.nummer).getByRole('button', { name: /^Mehr zu/ }).click()
      const karte = page.getByRole('region', { name: new RegExp(m.nummer) })
      await karte.getByRole('button', { name: 'Annehmen' }).click()
      await expect(page.getByText('Angenommen.')).toBeVisible()
      await expect(zeile(page, m.nummer)).toContainText('Demo Arbeitsvorbereitung')
      await expect(zeile(page, m.nummer)).toContainText('in Arbeit')

      await karte.getByRole('button', { name: 'Kommentieren' }).click()
      await karte.getByRole('textbox', { name: 'Kommentar' }).fill('Termin beim Kalibrierdienst angefragt')
      await karte.getByRole('textbox', { name: 'Kommentar' }).press('Enter')
      await expect(karte.getByRole('table', { name: 'Verlauf' })).toContainText('Termin beim Kalibrierdienst angefragt')

      await karte.getByRole('button', { name: 'Zurückstellen' }).click()
      const form = karte.getByRole('form', { name: 'Zurückstellen' })
      await form.getByLabel('Wiedervorlage am').fill(tag(7))
      await form.getByLabel('Begründung').fill('Dienst kommt nächste Woche')
      await form.getByRole('button', { name: 'Zurückstellen' }).click()
      await expect(page.getByText('Keine Aufgabe passt zur Suche.')).toBeVisible()
      await waehle(page.getByLabel('Stand'), 'Zurueckgestellt')
      await expect(zeile(page, m.nummer)).toContainText('zurückgestellt bis')

      // Die Mitte der Zeile kann auf der verlinkten Nummer liegen.
      await zeile(page, m.nummer).getByRole('button', { name: /^Mehr zu/ }).click()
      await karte.getByRole('button', { name: 'Von Hand erledigen' }).click()
      const erledigen = karte.getByRole('form', { name: 'Erledigen' })
      await erledigen.getByRole('button', { name: 'Erledigen' }).click()
      await expect(erledigen.getByLabel('Begründung')).toBeFocused()
      await erledigen.getByLabel('Begründung').fill('Wird ausgemustert')
      await erledigen.getByRole('button', { name: 'Erledigen' }).click()
      await waehle(page.getByLabel('Stand'), 'Abgeschlossen')
      await zeile(page, m.nummer).click()
      await expect(karte.getByRole('table', { name: 'Verlauf' })).toContainText('Wird ausgemustert')
      await karte.getByRole('button', { name: 'Wieder öffnen' }).click()
      await expect(page.getByText('Wieder geöffnet.', { exact: true })).toBeVisible()
    } finally {
      await mittelLoeschen(request, m)
    }
  })

  test('SM36 ist der Verwaltung vorbehalten', async ({ page }) => {
    await page.goto('/#/automatiken')
    await expect(page.getByRole('heading', { name: 'Keine Berechtigung' })).toBeVisible()
    await expect(page.getByText('system.automatik.sehen')).toBeVisible()
  })
})

test.describe('als Vertrieb', () => {
  test.use({ rolle: 'vertrieb' })
  test('sieht die Aufgaben der Arbeitsvorbereitung nicht, „Alle Rollen“ steht nicht zur Wahl', async ({ page, request }) => {
    await page.goto('/#/aufgaben')
    // Das abgelaufene Kundenblatt der Demodaten meldet sich beim Vertrieb, ohne einen Preis zu nennen; Aufgaben der AV nie.
    await expect(page.getByText(/500002 Kundenpreise Vorjahr/).first()).toBeVisible()
    await expect(page.getByRole('main').getByText('€')).toHaveCount(0)
    await expect(page.getByText('Artikel freigeben')).toHaveCount(0)
    await page.getByLabel('Zuständig').click()
    await expect(page.getByRole('option')).toHaveCount(2)
    expect((await request.get(`${AUFGABEN}?sicht=Alle`)).status()).toBe(403)
  })
})

test('SM36: Automatik aus- und einschalten, Vorgaben sichern mit Fehler am Feld', async ({ page, request }) => {
  // Reste eines abgebrochenen Laufs: wieder die Vorgabe.
  const vorher = (await (await request.get('/api/vorgang/einstellungen')).json()) as { typen: { typ: string; fristStunden: number }[] }
  expect((await request.put('/api/vorgang/einstellungen', { data: { ...vorher, typen: vorher.typen.map((t) => ({ ...t, fristStunden: 16 })) } })).status()).toBe(200)
  await tcodeOeffnen(page, 'SM36')
  const liste = page.getByRole('table', { name: 'Automatikliste' })
  await expect(liste.getByRole('row', { name: /^(Offene Freigaben melden|An Prüffristen erinnern)/ })).toHaveCount(2)
  await liste.getByRole('button', { name: 'Offene Freigaben melden ausschalten' }).click()
  await bestaetige(page, '„Offene Freigaben melden“ ausschalten?', 'Ausschalten')
  await expect(liste.getByRole('row', { name: /^Offene Freigaben melden/ })).toContainText('aus')
  await liste.getByRole('button', { name: 'Offene Freigaben melden einschalten' }).click()
  await expect(liste.getByRole('button', { name: 'Offene Freigaben melden ausschalten' })).toBeVisible()

  const frist = page.getByRole('textbox', { name: 'Frist Artikel freigeben' })
  await frist.fill('')
  await page.keyboard.press('Control+s')
  await expect(frist).toBeFocused()
  await expect(page.getByText('Ganze Arbeitsstunden eingeben.')).toBeVisible()
  await frist.fill('24')
  await page.keyboard.press('Control+s')
  await expect(page.getByText('Vorgaben gesichert.')).toBeVisible()
  await expect(page.getByRole('table', { name: 'Änderungen' })).toContainText('Arbeitsstunden')
  await frist.fill('16')
  await page.keyboard.press('Control+s')
  await expect(page.getByRole('table', { name: 'Änderungen' }).getByText('demo.admin').nth(1)).toBeVisible()
})

async function tcodeOeffnen(page: Page, code: string) {
  await page.goto('/#/')
  await tcodeFeld(page).fill(`/n${code}`)
  await tcodeFeld(page).press('Enter')
}
