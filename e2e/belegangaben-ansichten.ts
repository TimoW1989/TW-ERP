import { expect, type Page } from '@playwright/test'
import { waehle } from './fixtures'

// Ansichten der Belegangaben (OMB1) für axe (a11y.spec) und Visual (belegvorlagen.visual). Sie sichern nichts.
type Thema = 'light' | 'dark'
export const oeffneBelegangaben = async (p: Page, t: Thema = 'light') => {
  await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t)
  await p.goto('/#/belegangaben')
  await expect(p.locator('.tw-ob-muster')).toContainText('Zuschnitt')
}

export const BELEGANGABENANSICHTEN: { name: string; titel: string; open: (p: Page, t: Thema) => Promise<void> }[] = [
  { name: 'zuschnitt', titel: 'Belegangaben Zuschnitt (OMB1)', open: oeffneBelegangaben },
  { name: 'geaendert', titel: 'Belegangaben mit eigener Stufe, englisch (OMB1)', open: async (p, t) => {
    await oeffneBelegangaben(p, t)
    await waehle(p.getByRole('combobox', { name: 'Fläche, Angebot', exact: true }), 'Entfaellt')
    await waehle(p.locator('#ob-sprache'), 'en')
    await expect(p.getByText('nicht gesichert', { exact: true })).toBeVisible()
    await expect(p.locator('.tw-ob-muster')).toContainText('edges')
  } },
]
