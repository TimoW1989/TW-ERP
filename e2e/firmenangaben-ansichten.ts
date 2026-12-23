import { expect, type Page } from '@playwright/test'

// Ansichten der Firmendaten (OX02) für axe (a11y.spec) und Visual (firmenangaben.visual); nur Demodaten, nichts wird gesichert.
const oeffne = async (p: Page, t: 'light' | 'dark') => {
  await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t)
  // Wie viele Änderungen es schon gibt, hängt von anderen Tests ab.
  await p.route('**/api/druck/firma/aenderungen', (r) => r.fulfill({ json: [] }))
  await p.route('**/api/druck/bankverbindungen/aenderungen', (r) => r.fulfill({ json: [] }))
  await p.goto('/#/firmendaten')
  await expect(p.locator('#fd-firma')).not.toHaveValue('')
  await expect(p.getByRole('cell', { name: 'Musterbank (erfunden) Standard' })).toBeVisible()
  // Ob gerade etwas fehlt, hängt davon ab, was belegvorlagen.spec zugleich prüft.
  await expect(p.getByRole('list', { name: 'Pflichtangaben Angebot' })).toBeVisible()
}
const waehle = async (p: Page, feld: string, eintrag: string) => {
  await p.locator(feld).click()
  await p.getByRole('option', { name: eintrag, exact: true }).click()
}

export const FIRMENDATENANSICHTEN: { name: string; titel: string; open: (p: Page, t: 'light' | 'dark') => Promise<void> }[] = [
  { name: 'seite', titel: 'Firmendaten (OX02)', open: oeffne },
  {
    name: 'luecken', titel: 'GmbH & Co. KG mit offenen Punkten und geänderter Bank', open: async (p, t) => {
      await p.route('**/api/druck/pruefliste', async (r) => {
        const liste = (await (await r.fetch()).json()) as { punkte: { feld: string | null; erfuellt: boolean | null }[] }[]
        await r.fulfill({ json: liste.map((b) => ({ ...b, punkte: b.punkte.map((x) => (x.feld === 'sitz' ? { ...x, erfuellt: false } : x)) })) })
      })
      await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t)
      await p.route('**/api/druck/firma/aenderungen', (r) => r.fulfill({ json: [] }))
      // Feste Uhr: Der Hinweis nennt Tag und Zeit.
      await p.clock.setFixedTime('2026-12-23T10:00:00Z')
      await p.route('**/api/druck/bankverbindungen/aenderungen', (r) => r.fulfill({ json: [{ id: 'x', zeit: '2026-12-22T09:00:00Z', modul: 'druck', benutzer: 'demo', objektart: 'Bankverbindung', objektschluessel: 'x', aktion: 'Geändert', verborgen: 0, felder: [{ feld: 'Iban', alt: 'DE09000000000000000001', neu: 'DE79000000000000000002' }] }] }))
      await p.goto('/#/firmendaten')
      await expect(p.getByText(/^1 Pflichtangabe fehlt/)).toBeVisible()
      await expect(p.getByText('Bankverbindung geändert: Gelöschte Bankverbindung.')).toBeVisible()
      await waehle(p, '#fd-rechtsform', 'GmbH & Co. KG')
      await expect(p.locator('#fd-komplFirma')).toBeVisible()
    },
  },
  {
    name: 'bankdialog', titel: 'Bankverbindung ändern', open: async (p, t) => {
      await oeffne(p, t)
      await p.getByRole('button', { name: /^Musterbank .* ändern$/ }).click()
      await expect(p.getByRole('dialog', { name: /^Bankverbindung Musterbank/ })).toBeVisible()
    },
  },
]
