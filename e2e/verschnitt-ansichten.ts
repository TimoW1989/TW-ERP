import { expect, type Page } from '@playwright/test'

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
  if (!(await knopf.isVisible())) await p.getByText('Eigenes Format, Säge, Fuge, Plattendicke').click()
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
  { name: 'fertigteil', titel: 'Rohmaß für Fertigteile, fehlendes Aufmaß (KA31)', open: async (p, t) => {
    await mitPlan(p, t)
    await p.getByRole('button', { name: 'Fertigteile' }).click()
    await expect(p.locator('#vs-aufmass-msg')).toContainText('fehlt')
  } },
  { name: 'vorgaben', titel: 'Zuschnittvorgaben (OMB2)', open: oeffneZuschnittvorgaben },
]
