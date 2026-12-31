import type { Page } from '@playwright/test'
import { expect } from './fixtures'

// Rüsten in den Demodaten: Magazine an 2101 (12 Plätze) und 2201 (24), Auftrag 4000003 mit Werkzeugliste WL-00003, H-00001 bis H-00005.
type Oeffnen = (p: Page, theme: 'light' | 'dark') => Promise<void>
const auf = async (p: Page, theme: string, hash: string, ueberschrift: string) => {
  await p.addInitScript((x) => { window.localStorage.setItem('tw-erp.theme', x); window.localStorage.setItem('tw-erp.rueckmelden.arbeitsplatz', '2101') }, theme)
  await p.goto(`/#/${hash}`)
  await expect(p.getByRole('heading', { level: 1, name: ueberschrift })).toBeVisible()
}
const liste = async (p: Page, t: string) => { await auf(p, t, 'ruesten/4000003%2F0010', 'Rüsten'); await expect(p.getByRole('heading', { name: 'Fehlt oder reicht nicht' })).toBeVisible() }
const halter = async (p: Page, t: string, nummer: string) => { await auf(p, t, `werkzeugausgabe/${nummer}`, 'Werkzeugausgabe'); await expect(p.locator('#rz-titel')).toBeVisible() }

export const RUESTANSICHTEN: { name: string; titel: string; open: Oeffnen }[] = [
  { name: 'vorrat', titel: 'Aufträge der Maschine (WZ25)', open: async (p, t) => { await auf(p, t, 'ruesten', 'Rüsten'); await expect(p.getByRole('heading', { name: 'Als Nächstes an 2101' })).toBeVisible() } },
  { name: 'liste', titel: 'Rüstliste (WZ25)', open: liste },
  { name: 'einsetzen', titel: 'Einsetzen (WZ25)', open: async (p, t) => { await liste(p, t); await p.getByRole('button', { name: /^H-00004 einsetzen/ }).click(); await expect(p.getByRole('form', { name: 'Einsetzen' }).getByText(/^Frei: /)).toBeVisible() } },
  { name: 'zusammenbauen', titel: 'Zusammenbauen (WZ25)', open: async (p, t) => { await liste(p, t); await p.getByRole('button', { name: 'T-30001 zusammenbauen' }).click(); await expect(p.locator('#rz-laenge')).toBeFocused() } },
  { name: 'maschinen', titel: 'Maschinen (WZ27)', open: async (p, t) => { await auf(p, t, 'werkzeugmagazin', 'Werkzeugmagazin'); await expect(p.getByRole('button', { name: /^2201 / })).toBeVisible() } },
  { name: 'magazin', titel: 'Magazin (WZ27)', open: async (p, t) => { await auf(p, t, 'werkzeugmagazin/2201', 'Werkzeugmagazin'); await expect(p.getByRole('heading', { name: 'Belegte Plätze' })).toBeVisible() } },
  { name: 'ausgabe', titel: 'Halterliste (WZ31)', open: async (p, t) => { await auf(p, t, 'werkzeugausgabe', 'Werkzeugausgabe'); await expect(p.getByText('H-00001', { exact: false }).first()).toBeVisible() } },
  { name: 'halter', titel: 'Halter in der Maschine (WZ31)', open: (p, t) => halter(p, t, 'H-00001') },
  { name: 'verbraucht', titel: 'Verbrauchtes Werkzeug entladen (WZ31)', open: async (p, t) => { await halter(p, t, 'H-00005'); await p.getByRole('button', { name: 'Entladen', exact: true }).click(); await expect(p.getByRole('form', { name: 'Entladen' })).toBeVisible() } },
  { name: 'melden', titel: 'Verschleiß oder Bruch (WZ31)', open: async (p, t) => { await halter(p, t, 'H-00003'); await p.getByRole('button', { name: 'Verschleiß oder Bruch' }).click(); await expect(p.getByRole('button', { name: 'Gebrochen' })).toBeVisible() } },
  { name: 'fach', titel: 'Gescanntes Fach (WZ31)', open: (p, t) => halter(p, t, 'WK-000001') },
]
