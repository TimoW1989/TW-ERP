import { expect, type Page } from '@playwright/test'

// Ansichten der Belegvorlagen (OVT1) für axe (a11y.spec) und Visual (belegvorlagen.visual); nur Demodaten, nichts wird gesichert.
const oeffne = async (p: Page, t: 'light' | 'dark') => {
  await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t)
  // Wie viele Änderungen es schon gibt, hängt von anderen Tests ab.
  await p.route('**/api/druck/briefkopf/aenderungen', (r) => r.fulfill({ json: [] }))
  await p.goto('/#/belegvorlagen')
  await expect(p.locator('#bv-zusatz')).not.toHaveValue('')
  await expect(p.getByRole('cell', { name: 'ANG-FREIMASS', exact: true })).toBeVisible()
  await expect(p.getByRole('img', { name: 'Logo Demologo.png' })).toBeVisible()
}

export const BELEGVORLAGENANSICHTEN: { name: string; titel: string; open: (p: Page, t: 'light' | 'dark') => Promise<void> }[] = [
  { name: 'seite', titel: 'Briefkopf und Textbausteine (OVT1)', open: oeffne },
  {
    name: 'textdialog', titel: 'Textbaustein ändern', open: async (p, t) => {
      await oeffne(p, t)
      await p.getByRole('button', { name: 'ANG-FUSS Deutsch ändern' }).click()
      await expect(p.getByRole('dialog', { name: 'ANG-FUSS ändern' })).toContainText('{GueltigBis}')
    },
  },
]
