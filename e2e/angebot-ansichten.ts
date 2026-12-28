import { expect, type APIRequestContext, type Page } from '@playwright/test'
import { waehle } from './fixtures'
import { anfragePerApi, kalkuliere, type Mappe } from './anfrage-ansichten'

// Angebote für E2E, axe und Visual. Die Ansichten nutzen nur die Demoangebote 2000001 und 2000002 und sichern nichts.
export const VA = '/api/angebot/angebote'
type Thema = 'light' | 'dark'

/** Anfrage des Kunden 100001 mit freigegebenen Teilen; das erste hat separate Einmalkosten. */
export async function anfrageZumAnbieten(request: APIRequestContext, kennung: string, teile = 2, mengen: readonly number[] = [50]): Promise<Mappe> {
  const zeilen = Array.from({ length: teile }, (_, i) => [`0${i + 1}`, 'A', i === 0 ? 'Passbuchse' : `Lagerbolzen ${i}`, 'C45', ''])
  const m = await anfragePerApi(request, kennung, { partner: '100001', kundenreferenz: `RFQ-${kennung}`, staffelmengen: mengen, hauptmenge: 50 }, zeilen)
  for (let i = 1; i <= teile; i++) await kalkuliere(request, m, i, { frei: true })
  return m
}

/** Angebote zu einer Anfrage beiseitelegen: Entwürfe verwerfen; Ausgegebenes bleibt als Nachweis. */
export async function raeumeAngeboteWeg(request: APIRequestContext, anfrage: number) {
  const { zeilen } = (await (await request.get(`${VA}?anfrage=${anfrage}`)).json()) as { zeilen: { id: string; status: string }[] }
  for (const z of zeilen.filter((x) => x.status === 'Entwurf')) {
    const { version } = (await (await request.get(`${VA}/${z.id}`)).json()) as { version: number }
    await request.post(`${VA}/${z.id}/verwerfen`, { data: { version, grund: 'Testende' } })
  }
}

const oeffne = async (p: Page, t: Thema, hash: string) => {
  await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t)
  await p.goto(`/#/${hash}`)
}
const entwurf = async (p: Page, t: Thema, nummer: string) => {
  await oeffne(p, t, `angebote/${nummer}`)
  await expect(p.getByLabel('Preis, Position 10').first()).toBeVisible()
}

export const ANGEBOTSANSICHTEN: { name: string; titel: string; open: (p: Page, t: Thema) => Promise<void> }[] = [
  { name: 'liste', titel: 'Angebote (VA22)', open: async (p, t) => { await oeffne(p, t, 'angebote?suche=demo-anfrage'); await expect(p.getByRole('link', { name: '2000002/1', exact: true })).toBeVisible() } },
  { name: 'entwurf', titel: 'Entwurf mit Summe (VA22)', open: async (p, t) => { await entwurf(p, t, '2000001'); await expect(p.locator('.tw-vk-preis strong')).toHaveText(/^2\.932,35\s€$/) } },
  { name: 'staffel', titel: 'Staffelangebot mit Angaben und Fehler', open: async (p, t) => {
    await entwurf(p, t, '2000002')
    await p.getByRole('button', { name: 'Mehr Angaben, Position 10' }).click()
    await p.getByLabel('Preis, Position 20, Menge 2').fill('abc')
    await p.keyboard.press('Control+s')
    await expect(p.getByText('Nicht gesichert.')).toBeVisible()
    // Bis die Rechnung antwortet, sind die Werte abgeblendet.
    await expect(p.getByText(/^Noch nicht gerechnet/)).toBeVisible()
    await expect(p.locator('.tw-va-zeilen')).not.toHaveAttribute('aria-busy', 'true')
  } },
  { name: 'zuschnitt', titel: 'Zuschnitt mit Alternative (VA22)', open: async (p, t) => {
    await entwurf(p, t, '2000001')
    await p.getByRole('button', { name: 'Zuschnitt', exact: true }).click()
    const wahl = (feld: string) => p.getByRole('combobox', { name: `${feld}, neue Position 4` })
    await p.getByLabel('Menge, neue Position 4').fill('4')
    await waehle(wahl('Werkstoff'), 'PE1000')
    await waehle(wahl('Sorte'), 'REIN')
    for (const [feld, wert] of [['Länge (mm)', '1000'], ['Breite (mm)', '625'], ['Dicke (mm)', '20']] as const) await p.getByLabel(`${feld}, neue Position 4`).fill(wert)
    await waehle(wahl('Oberfläche'), 'Gehobelt')
    await p.getByRole('button', { name: 'Alternative anlegen zu neue Position 4' }).click()
    await waehle(p.getByRole('combobox', { name: 'Oberfläche, neue Position 5' }), 'Pressblank')
    await expect(p.locator('.tw-va-zeilen')).toContainText(/\(\d+,\d\d\)/)
    await expect(p.locator('.tw-va-zeilen')).not.toHaveAttribute('aria-busy', 'true')
  } },
  { name: 'toleranz', titel: 'Andere Dickentoleranz: Platte wählen, beide Preise (VA22)', open: async (p, t) => {
    await entwurf(p, t, '2000001')
    await p.getByRole('button', { name: 'Zuschnitt', exact: true }).click()
    const wahl = (feld: string) => p.getByRole('combobox', { name: `${feld}, neue Position 4` })
    await waehle(wahl('Werkstoff'), 'PE1000')
    await waehle(wahl('Sorte'), 'REIN')
    for (const [feld, wert] of [['Länge (mm)', '1000'], ['Breite (mm)', '625'], ['Dicke (mm)', '20'], ['Dickentoleranz (mm)', '-0/+0,5'], ['Dicke der Platte (mm)', '25']] as const) await p.getByLabel(`${feld}, neue Position 4`).fill(wert)
    await waehle(wahl('Oberfläche'), 'Gehobelt')
    await expect(p.getByRole('button', { name: /^Platte 25 mm: \d/ })).toBeVisible()
    await expect(p.locator('.tw-va-zeilen')).not.toHaveAttribute('aria-busy', 'true')
    await p.locator('.tw-dicke-wahl').evaluate((e) => e.scrollIntoView({ block: 'center' }))
  } },
  { name: 'kalkulation', titel: 'Position aus Kalkulation suchen (VA22)', open: async (p, t) => {
    await entwurf(p, t, '2000001')
    await p.getByRole('button', { name: 'Aus Kalkulation …' }).click()
    await expect(p.getByRole('dialog', { name: 'Position aus Kalkulation' }).getByRole('combobox', { name: 'Kalkulation' })).toBeFocused()
  } },
  { name: 'anzeigen', titel: 'Angebot anzeigen (VA23)', open: async (p, t) => { await oeffne(p, t, 'angebote-anzeigen/2000002'); await expect(p.getByText(/Staffelangebot ohne Summe/)).toBeVisible() } },
  { name: 'anlegen', titel: 'Angebot anlegen (VA21)', open: async (p, t) => { await oeffne(p, t, 'angebot-anlegen'); await expect(p.getByRole('heading', { name: 'Angebot anlegen' })).toBeVisible(); await expect(p.locator('table[aria-busy="false"]')).toBeVisible() } },
]
