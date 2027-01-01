import type { Page } from '@playwright/test'
import { expect, listenzeilen } from './fixtures'

// Qualität in den Demodaten, in der Reihenfolge der Nummern: erster Befund Ausschuss (entschieden), zweiter offen (Oberfläche, 6 Stück), dritter wartet auf die Sonderfreigabe, vierter vom Kunden mit der ersten Reklamation.
type Thema = 'light' | 'dark'
type Oeffnen = (p: Page, theme: Thema) => Promise<void>
const auf = async (p: Page, t: string, hash: string) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t); await p.goto(`/#/${hash}`) }
/** Die Nummern tragen das Jahr der Demodaten, deshalb über die Liste. */
export const demobefund = async (p: Page, n: number) => (await listenzeilen<{ nummer: string }>(p.request, '/api/qualitaet/befunde?zustand=Alle&sortierung=nummer'))[n - 1]?.nummer ?? ''
export const demoreklamation = async (p: Page) => (await listenzeilen<{ nummer: string }>(p.request, '/api/qualitaet/reklamationen?zustand=Alle&sortierung=nummer'))[0]?.nummer ?? ''
const befund = async (p: Page, t: Thema, n: number, anzeigen = false) => { const nummer = await demobefund(p, n); await auf(p, t, `befunde${anzeigen ? '-anzeigen' : ''}/${nummer}`); await expect(p.getByRole('heading', { level: 1, name: `Befund ${nummer}` })).toBeVisible(); await expect(p.getByRole('region', { name: 'Was ist los' })).toBeVisible() }
const reklamation = async (p: Page, t: Thema) => { const nummer = await demoreklamation(p); await auf(p, t, `reklamationen/${nummer}`); await expect(p.getByRole('heading', { level: 1, name: `Reklamation ${nummer}` })).toBeVisible(); await expect(p.getByRole('region', { name: 'Maßnahmen' })).toBeVisible() }
const melden = async (p: Page, t: Thema, hash = 'befund-melden') => { await auf(p, t, hash); await expect(p.getByRole('button', { name: 'Oberfläche beschädigt' })).toBeVisible() }

export const QUALITAETSANSICHTEN: { name: string; titel: string; open: Oeffnen }[] = [
  { name: 'befunde', titel: 'Befunde (QM05)', open: async (p, t) => { await auf(p, t, 'qualitaet'); await p.getByRole('button', { name: 'Alle', exact: true }).click(); await expect(p.getByRole('table', { name: 'Befunde' }).getByRole('link', { name: /^QB-/ }).first()).toBeVisible() } },
  { name: 'reklamationen', titel: 'Reklamationen (QM05)', open: async (p, t) => { await auf(p, t, 'reklamationen'); await expect(p.getByRole('table', { name: 'Reklamationen' }).getByRole('link', { name: /^QR-/ }).first()).toBeVisible() } },
  { name: 'massnahmen', titel: 'Maßnahmen (QM05)', open: async (p, t) => { await auf(p, t, 'massnahmen'); await p.getByRole('button', { name: 'Alle', exact: true }).click(); await expect(p.getByRole('table', { name: 'Maßnahmen' }).getByRole('link').first()).toBeVisible() } },
  { name: 'melden', titel: 'Befund melden, Grund fehlt (QM01)', open: async (p, t) => {
    await melden(p, t, 'befund-melden/4000001')
    await expect(p.locator('.tw-qm-gefunden')).toBeVisible()
    await p.getByRole('button', { name: 'Melden', exact: true }).click()
    await expect(p.getByText('Bitte antippen, was nicht in Ordnung ist.')).toBeVisible()
  } },
  { name: 'kunde', titel: 'Reklamation des Kunden erfassen (QM01)', open: async (p, t) => {
    await melden(p, t)
    await p.getByRole('radio', { name: 'Kunde beanstandet' }).check()
    await expect(p.getByRole('region', { name: 'Kunde' })).toBeVisible()
  } },
  { name: 'entscheiden', titel: 'Entscheiden, Ausschuss (QM02)', open: async (p, t) => { await befund(p, t, 2); await p.getByRole('button', { name: 'Ausschuss', exact: true }).click(); await expect(p.getByRole('group', { name: 'Ausschuss: Grund antippen' })).toBeVisible() } },
  { name: 'sonderfreigabe', titel: 'Sonderfreigabe ohne Auflage (QM02)', open: async (p, t) => { await befund(p, t, 2); await p.getByRole('button', { name: 'Sonderfreigabe', exact: true }).click(); await p.getByRole('button', { name: /^(Freigabe beantragen|Freigeben)$/ }).click(); await expect(p.locator('#qb-auflage')).toHaveAttribute('aria-invalid', 'true') } },
  { name: 'freigeben', titel: 'Beantragte Sonderfreigabe (QM02)', open: async (p, t) => { await befund(p, t, 3); await expect(p.getByRole('region', { name: 'Entschieden' }).getByRole('button', { name: 'Ablehnen' })).toBeVisible() } },
  { name: 'anzeigen', titel: 'Entschiedener Befund (QM03)', open: async (p, t) => { await befund(p, t, 1, true) } },
  { name: 'reklamieren', titel: 'Aus dem Befund reklamieren (QM02)', open: async (p, t) => { await befund(p, t, 2); await p.getByRole('button', { name: 'Reklamieren' }).click(); await p.getByRole('radio', { name: 'An den Lieferanten' }).check(); await expect(p.getByLabel(/^Lieferant/)).toBeVisible() } },
  { name: 'reklamation', titel: 'Reklamation (QM02)', open: async (p, t) => { await reklamation(p, t) } },
  { name: 'massnahme', titel: 'Maßnahme hinzufügen (QM02)', open: async (p, t) => { await reklamation(p, t); await p.getByRole('button', { name: 'Maßnahme hinzufügen' }).click(); await expect(p.getByRole('dialog')).toBeVisible() } },
  { name: 'abschliessen', titel: 'Abschließen, es fehlt noch etwas (QM02)', open: async (p, t) => { await reklamation(p, t); await p.getByRole('button', { name: /^Abschließen/ }).click(); await expect(p.getByRole('dialog').getByText('Es fehlt noch etwas.')).toBeVisible() } },
  { name: 'einstellen', titel: 'Fehlerkatalog (OQM1)', open: async (p, t) => { await auf(p, t, 'qualitaet-einstellen'); await expect(p.getByRole('table', { name: 'Fehlerkatalog' }).getByRole('textbox').first()).toBeVisible() } },
]
