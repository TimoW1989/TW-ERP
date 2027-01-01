import type { Page } from '@playwright/test'
import { expect } from './fixtures'

// Werkzeuge in den Demodaten: WK-000001 Fräser Ø 12 am Meldebestand, WK-000002 zum Schleifen, T-10001 mit Halter, WL-00001 freigegeben, WL-00002 in Arbeit.
type Oeffnen = (p: Page, theme: 'light' | 'dark') => Promise<void>
const auf = async (p: Page, theme: string, hash: string) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), theme); await p.goto(`/#/${hash}`) }
const satz = async (p: Page, theme: string, hash: string, nummer: string) => { await auf(p, theme, `${hash}/${nummer}`); await expect(p.getByRole('heading', { level: 1, name: new RegExp(`^${nummer} `) })).toBeVisible() }

export const WERKZEUGANSICHTEN: { name: string; titel: string; open: Oeffnen }[] = [
  { name: 'bestand', titel: 'Bestand und Suche (WZ05)', open: async (p, t) => { await auf(p, t, 'werkzeugbestand'); await expect(p.getByRole('link', { name: 'WK-000001', exact: true })).toBeVisible() } },
  { name: 'anlegen', titel: 'Komponente anlegen mit fehlenden Angaben (WZ01)', open: async (p, t) => {
    await auf(p, t, 'werkzeugkomponente-anlegen')
    await expect(p.locator('#wz-klasse')).toBeEnabled()
    await p.getByRole('button', { name: /^Sichern/ }).click()
    await expect(p.locator('#wz-klasse')).toHaveAttribute('aria-invalid', 'true')
  } },
  { name: 'komponente', titel: 'Komponente (WZ02)', open: async (p, t) => { await satz(p, t, 'werkzeugbestand', 'WK-000001'); await expect(p.locator('#wz-bezeichnung')).toBeVisible() } },
  { name: 'anzeigen', titel: 'Komponente anzeigen (WZ03)', open: async (p, t) => { await satz(p, t, 'werkzeugbestand-anzeigen', 'WK-000001') } },
  { name: 'entnehmen', titel: 'Entnehmen (WZ03)', open: async (p, t) => { await satz(p, t, 'werkzeugbestand-anzeigen', 'WK-000001'); await p.getByRole('group', { name: 'Buchen' }).getByRole('button', { name: 'Entnehmen' }).click(); await expect(p.getByRole('dialog')).toBeVisible() } },
  { name: 'komplett', titel: 'Komplettwerkzeug (WZ12)', open: async (p, t) => { await satz(p, t, 'komplettwerkzeuge', 'T-10001'); await expect(p.locator('#kw-bezeichnung')).toBeVisible() } },
  { name: 'komplettliste', titel: 'Komplettwerkzeuge (WZ13)', open: async (p, t) => { await auf(p, t, 'komplettwerkzeuge-anzeigen'); await expect(p.getByRole('link', { name: 'T-10001', exact: true })).toBeVisible() } },
  { name: 'listen', titel: 'Werkzeuglisten (WZ22)', open: async (p, t) => { await auf(p, t, 'werkzeuglisten'); await expect(p.getByRole('link', { name: 'WL-00001', exact: true })).toBeVisible() } },
  { name: 'liste', titel: 'Werkzeugliste mit Bedarf (WZ23)', open: async (p, t) => { await satz(p, t, 'werkzeuglisten-anzeigen', 'WL-00001'); await p.getByLabel('Losgröße').fill('80'); await expect(p.getByRole('list', { name: 'Bedarf für 80 Stück' })).toBeVisible() } },
  { name: 'liste-aendern', titel: 'Werkzeugliste in Arbeit (WZ22)', open: async (p, t) => { await satz(p, t, 'werkzeuglisten', 'WL-00002'); await expect(p.locator('#wl-programm')).toBeVisible() } },
  { name: 'bestellen', titel: 'Bestellvorschläge (WZ51)', open: async (p, t) => { await auf(p, t, 'werkzeuge-bestellen'); await expect(p.getByLabel('Menge WK-000001')).toBeVisible() } },
  { name: 'einlesen', titel: 'Tabelle einfügen', open: async (p, t) => {
    await auf(p, t, 'werkzeugkomponenten-einlesen')
    await p.locator('#we-text').fill('Klasse\tBezeichnung\tBestellnummer\tDC\tPreis\tBestand\nVHM-Bohrer\tSpiralbohrer\tSB-85\t8,5\t12,40\t\nFräser\tSchlichten\tSF-12\t12\t38\t\nWendeplatte\tCNMG 120408\tCN-08\t\t7,90\t-1')
    await expect(p.getByLabel('Klasse „Fräser“ ist')).toBeVisible()
  } },
  { name: 'einstellen', titel: 'Einstellen (OWZ1)', open: async (p, t) => { await auf(p, t, 'werkzeuge-einstellen'); await expect(p.getByRole('rowheader', { name: /^Schrank 1/ })).toBeVisible() } },
  { name: 'klasse', titel: 'Klasse ändern (OWZ1)', open: async (p, t) => { await auf(p, t, 'werkzeuge-einstellen'); await p.getByRole('button', { name: 'Schaftfräser ändern', exact: true }).click(); await expect(p.getByRole('dialog')).toBeVisible() } },
]
