import { expect, type Page } from '@playwright/test'
import { ohneArtikel, waehle } from './fixtures'

// Ansichten Verschnittplan (KA31) und Zuschnittvorgaben (OMB2) für axe (a11y.spec) und Visual (verschnitt.visual). Sie sichern nichts und kommen ohne
// Lagerplatten aus, damit andere Tests die Bilder nicht ändern.
type Thema = 'light' | 'dark'
export const oeffneVerschnittplan = async (p: Page, t: Thema = 'light') => {
  await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t)
  await p.goto('/#/verschnittplan')
  await expect(p.getByRole('heading', { level: 1, name: 'Verschnittplan' })).toBeVisible()
}
export const oeffneZuschnittvorgaben = async (p: Page, t: Thema = 'light') => {
  await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t)
  await p.goto('/#/zuschnittvorgaben')
  await expect(p.locator('#zv-fugeMm')).toHaveValue(/\d/)
}
export async function zeile(p: Page, nr: number, laenge: string, breite: string, menge: string) {
  for (const [feld, wert] of [['Länge', laenge], ['Breite', breite], ['Menge', menge]] as const) await p.getByLabel(`${feld}, Zeile ${nr}`, { exact: true }).fill(wert)
}
export async function eigenesFormat(p: Page, nr: number, laenge: string, breite: string, anzahl = '') {
  const knopf = p.getByRole('button', { name: 'Format hinzufügen' })
  if (!(await knopf.isVisible())) await p.getByText('Pressplatte, eigenes Format, Säge, Fuge, Plattendicke').click()
  await knopf.click()
  for (const [feld, wert] of [['Länge', laenge], ['Breite', breite], ['Anzahl', anzahl]] as const) await p.getByLabel(`${feld}, Format ${nr}`, { exact: true }).fill(wert)
}
const mitPlan = async (p: Page, t: Thema) => {
  await oeffneVerschnittplan(p, t)
  await p.locator('#vs-dicke').fill('20')
  await zeile(p, 1, '505', '305', '14')
  await p.getByRole('button', { name: 'Zeile hinzufügen' }).click()
  await zeile(p, 2, '410', '220', '9')
  await eigenesFormat(p, 1, '3050', '1250')
  await eigenesFormat(p, 2, '2050', '1020')
  await expect(p.getByRole('button', { name: 'Plan zeigen: 2.050 × 1.020' })).toBeVisible()
  await expect(p.locator('[aria-busy="true"]')).toHaveCount(0)
}

/** Neue Kalkulation (nicht gesichert): Platte 495 × 295 × 18 mm, zwölf Stück, 30-mm-Platte mit 10 % Verschnitt und 5,00 €/kg von Hand. */
export async function plattenkalkulation(p: Page, t: Thema = 'light') {
  await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t)
  await p.goto('/#/kalkulation')
  await ohneArtikel(p)
  await p.getByRole('textbox', { name: 'Bezeichnung', exact: true }).fill('Halteplatte 495 × 295 × 18')
  await p.getByRole('textbox', { name: 'Losgröße' }).fill('12')
  await p.getByRole('button', { name: 'Material hinzufügen' }).click()
  await p.getByRole('combobox', { name: 'Artikel oder Werkstoff, Material 1' }).fill('PE1000')
  await p.keyboard.press('Tab')
  for (const [feld, wert] of [['Dicke d', '20'], ['Zuschnitt L', '505'], ['Zuschnitt B', '305'], ['Verschnitt in Prozent', '10'], ['Preis', '5,00']] as const) await p.getByRole('textbox', { name: `${feld}, Material 1` }).fill(wert)
  await p.getByRole('combobox', { name: 'Arbeitsplatz 0010' }).fill('3301')
  await p.keyboard.press('Tab')
  await p.getByRole('textbox', { name: 'Stückzeit 0010' }).fill('2')
  await p.getByRole('button', { name: 'mehr Angaben zu Material 1' }).click()
  await p.getByRole('textbox', { name: 'Endstärke nach dem Hobeln, Material 1' }).fill('18')
}
/** „Rohmaß finden“ bis zum fertigen Plan auf 2050 × 1020: danach fehlt nur noch „Übernehmen“. */
export async function rohmassFinden(p: Page) {
  await p.getByRole('button', { name: 'Rohmaß finden für Material 1' }).click()
  await expect(p.getByRole('heading', { level: 1, name: 'Verschnittplan' })).toBeVisible()
  await p.locator('#vs-aufmass').fill('5')
  await eigenesFormat(p, 1, '2050', '1020')
  await p.getByRole('button', { name: 'Plan zeigen: 2.050 × 1.020' }).click()
}
/** Sorte und Farbe der gehobelten 20-mm-Lagerplatten PE1000, damit klar ist, womit aufgefüllt werden darf. */
export async function lagerplattenwahl(p: Page) {
  const platten = (await (await p.request.get('/api/kalkulation/verschnitt/platten?werkstoff=PE1000')).json()) as { dickeMm: number; oberflaeche: string | null; sorte: string | null; farbe: string | null; einordnung: string | null }[]
  const wahl = platten.find((x) => x.dickeMm === 20 && x.oberflaeche === 'Gehobelt')
  if (wahl?.sorte) await waehle(p.locator('#vs-sorte'), wahl.sorte)
  if (wahl?.farbe) await waehle(p.locator('#vs-farbe'), wahl.farbe)
  if (wahl?.einordnung && (await p.locator('#vs-einordnung').count()) > 0) await waehle(p.locator('#vs-einordnung'), wahl.einordnung)
}
const pressplatte = async (p: Page, t: Thema) => {
  await oeffneVerschnittplan(p, t)
  await waehle(p.locator('#vs-werkstoff'), 'PE1000')
  await p.locator('#vs-dicke').fill('20')
  await p.getByRole('checkbox', { name: 'Beide Seiten hobeln' }).check()
  await lagerplattenwahl(p)
  await zeile(p, 1, '1000', '500', '3')
  await eigenesFormat(p, 1, '6140', '2080')
  await p.getByLabel('Pressplatte, Format 1').check()
  await p.getByRole('button', { name: 'Plan zeigen: 6.140 × 2.080' }).click()
  await expect(p.getByRole('table', { name: 'Fürs Lager mitgefertigt' })).toBeVisible()
  await expect(p.locator('[aria-busy="true"]')).toHaveCount(0)
}
const ausAngebot = async (p: Page, t: Thema) => {
  await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t)
  await p.goto('/#/angebote/2000001')
  await expect(p.getByLabel('Preis, Position 10').first()).toBeVisible()
  for (const [nr, dicke] of [[4, '20'], [5, '30']] as const) {
    await p.getByRole('button', { name: 'Zuschnitt', exact: true }).click()
    await p.getByLabel(`Menge, neue Position ${nr}`).fill('12')
    await waehle(p.getByRole('combobox', { name: `Werkstoff, neue Position ${nr}` }), 'PE1000')
    for (const [feld, wert] of [['Länge (mm)', '505'], ['Breite (mm)', '305'], ['Dicke (mm)', dicke]] as const) await p.getByLabel(`${feld}, neue Position ${nr}`).fill(wert)
  }
  await p.getByRole('button', { name: 'Verschnittplan zeigen' }).click()
  await eigenesFormat(p, 1, '2050', '1020')
  await expect(p.getByRole('button', { name: 'Plan zeigen: 2.050 × 1.020' })).toBeVisible()
  await expect(p.locator('[aria-busy="true"]:visible')).toHaveCount(0)
}

export const VERSCHNITTANSICHTEN: { name: string; titel: string; open: (p: Page, t: Thema) => Promise<void> }[] = [
  { name: 'leer', titel: 'Verschnittplan leer (KA31)', open: oeffneVerschnittplan },
  { name: 'plan', titel: 'Verschnittplan mit Vergleich und Zeichnung (KA31)', open: mitPlan },
  { name: 'zeichnung', titel: 'Verschnittplan, Zeichnung und Schnittfolge (KA31)', open: async (p, t) => {
    await mitPlan(p, t)
    await p.getByText(/^Schnittfolge: \d+ Schnitte je Platte$/).first().click()
    await p.getByText(/^Schnittfolge: \d+ Schnitte je Platte$/).first().scrollIntoViewIfNeeded()
  } },
  { name: 'druck', titel: 'Verschnittplan, Druckansicht (KA31)', open: async (p, t) => {
    await mitPlan(p, t)
    await p.getByRole('button', { name: 'Druckansicht' }).click()
    await expect(p.getByRole('article')).toContainText('Schnittfolge')
  } },
  { name: 'pressplatte', titel: 'Pressplatte mit Lagerplatten aufgefüllt (KA31)', open: pressplatte },
  { name: 'pressplatte-zeichnung', titel: 'Pressplatte, Zeichnung mit Spanner und Lagerplatten (KA31)', open: async (p, t) => {
    await pressplatte(p, t)
    await p.getByText(/^Schnittfolge: \d+ Schnitte je Platte$/).first().click()
    await p.getByRole('img', { name: /^Platte A/ }).evaluate((e) => e.scrollIntoView({ block: 'start' }))
  } },
  { name: 'pressplatte-druck', titel: 'Pressplatte, Druckansicht (KA31)', open: async (p, t) => {
    await pressplatte(p, t)
    await p.getByRole('button', { name: 'Druckansicht' }).click()
    await expect(p.getByRole('article')).toContainText('Fürs Lager mitgefertigt')
  } },
  { name: 'fertigteil', titel: 'Rohmaß für Fertigteile, fehlendes Aufmaß (KA31)', open: async (p, t) => {
    await mitPlan(p, t)
    await p.getByRole('button', { name: 'Fertigteile' }).click()
    await expect(p.locator('#vs-aufmass-msg')).toContainText('fehlt')
  } },
  { name: 'ins-angebot', titel: 'Verschnittplan ins Angebot, Rückfrage mit Oberfläche (KA31)', open: async (p, t) => {
    await oeffneVerschnittplan(p, t)
    await waehle(p.locator('#vs-werkstoff'), 'PE1000')
    await p.locator('#vs-dicke').fill('20')
    await zeile(p, 1, '505', '305', '14')
    await eigenesFormat(p, 1, '2050', '1020')
    await p.getByRole('button', { name: 'Ins Angebot' }).click()
    await expect(p.getByRole('alertdialog').getByRole('combobox', { name: 'Oberfläche' })).toBeVisible()
  } },
  { name: 'aus-angebot', titel: 'Verschnittplan aus dem Angebot, zwei Platten (KA31)', open: ausAngebot },
  { name: 'aus-kalkulation', titel: 'Rohmaß finden aus der Kalkulation (KA31)', open: async (p, t) => {
    await plattenkalkulation(p, t)
    await rohmassFinden(p)
    await expect(p.getByRole('button', { name: 'Übernehmen' })).toBeEnabled()
    await p.evaluate(() => { document.querySelector('main')?.scrollTo(0, 0) })
  } },
  { name: 'vorgaben', titel: 'Zuschnittvorgaben (OMB2)', open: oeffneZuschnittvorgaben },
]
