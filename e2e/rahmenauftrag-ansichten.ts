import { expect, type Page } from '@playwright/test'
import { festeTage, fuelleZuschnitt, LAUFZEIT, oeffneAuftrag, RAHMENZEILE } from './auftrag-ansichten'

// Rahmen und Abruf für axe und Visual, am Demorahmen 3000004: 1.200 vereinbart, 850 abgerufen, 350 übrig. Nichts wird gesichert.
type Thema = 'light' | 'dark'
type Json = Record<string, unknown>
const rahmen = async (p: Page, t: Thema, aendere?: (r: Json) => Json) => {
  await oeffneAuftrag(p, t, 'rahmen/3000004', aendere && ((a) => ({ rahmen: { ...a.rahmen, ...aendere(a.rahmen ?? {}) } })))
  await expect(p.getByRole('table', { name: 'Rest je Ware' })).toBeVisible()
}

export const RAHMENAUFTRAGSANSICHTEN: { name: string; titel: string; open: (p: Page, t: Thema) => Promise<void> }[] = [
  { name: 'liste', titel: 'Rahmen mit Rest und Laufzeit (VA42)', open: async (p, t) => {
    await oeffneAuftrag(p, t, 'rahmen?suche=Demo-Rahmen')
    await expect(p.getByRole('link', { name: '3000004', exact: true })).toBeVisible()
  } },
  { name: 'rahmen', titel: 'Rahmen mit Abruf (VA42)', open: (p, t) => rahmen(p, t) },
  { name: 'auslaufend', titel: 'Rahmen läuft aus, zwei Waren (VA42)', open: async (p, t) => {
    await rahmen(p, t, (r) => {
      const erste = (r.positionen as Json[])[0] ?? {}
      return { laeuftAus: true, bis: '2027-01-31', verlaengern: '2028-01-31', positionen: [erste, { ...erste, position: 20, artikel: '50000002', index: 'A', zeichnungsnummer: 'Z-2041-12', bezeichnung: 'Gleitleiste mit langer Bezeichnung für die Zuführung links', menge: 600, abgerufen: 650, geliefert: 600, rest: -50 }] }
    })
    await expect(p.getByRole('button', { name: 'Verlängern' })).toBeVisible()
  } },
  { name: 'anlegen', titel: 'Neuer Rahmen (VA41)', open: async (p, t) => {
    await p.route('**/api/auftrag/kunden/100001/zuletzt', (r) => r.fulfill({ json: [] }))
    await oeffneAuftrag(p, t, 'rahmen-anlegen/100001')
    await p.getByLabel('Bestellnummer').fill('R-2027-01')
    await p.getByRole('button', { name: 'neue Position 1 entfernen' }).click()
    await p.getByRole('button', { name: 'Zuschnitt', exact: true }).click()
    await fuelleZuschnitt(p, 'neue Position 1', '1000', '625', '1200')
    await p.getByLabel('Mindestabrufmenge, neue Position 1').fill('100')
    await expect(p.locator('.tw-vo-zeilen')).not.toHaveAttribute('aria-busy', 'true')
    await expect(p.locator('.tw-vk-preis strong')).toContainText('€')
  } },
  { name: 'abruf', titel: 'Abruf über dem Rest, Grund fehlt (VA01)', open: async (p, t) => {
    await oeffneAuftrag(p, t, 'abruf-anlegen/3000004')
    await expect(p.getByLabel('Menge, Position 10')).toBeFocused()
    await p.getByLabel('Menge, Position 10').fill('400')
    await expect(p.getByLabel(/^Grund für diesen Abruf/)).toBeVisible()
    await expect(p.locator('.tw-vo-zeilen')).not.toHaveAttribute('aria-busy', 'true')
  } },
  { name: 'hinweis', titel: 'Neuer Auftrag, für den Artikel läuft ein Rahmen (VA01)', open: async (p, t) => {
    await festeTage(p)
    await p.route((u) => u.pathname === '/api/auftrag/rahmen', (r) => r.fulfill({ json: [RAHMENZEILE, { ...RAHMENZEILE, rahmen: '3000008', artikel: '50000001', index: 'A', zeichnungsnummer: 'Z-2041-07', bezeichnung: 'Lagerbuchse', rest: 720, laufzeitBis: LAUFZEIT.bis }] }))
    await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t)
    await p.route('**/api/auftrag/kunden/100001/zuletzt', (r) => r.fulfill({ json: [] }))
    await p.goto('/#/auftrag-anlegen/100001')
    await p.getByRole('combobox', { name: 'Artikel, neue Position 1' }).fill('50000001')
    await p.keyboard.press('Escape')
    await expect(p.getByText('Für 50000001 läuft der Rahmen 3000008.')).toBeVisible()
    await expect(p.locator('.tw-vo-zeilen')).not.toHaveAttribute('aria-busy', 'true')
  } },
]
