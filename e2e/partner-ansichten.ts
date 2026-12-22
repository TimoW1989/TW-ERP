import { expect, type Page } from '@playwright/test'

// Ansichten des Moduls Partner für axe (a11y.spec) und Visual (partner.visual); nur Demodaten, nichts wird gesichert.
type Thema = 'light' | 'dark'
const oeffne = async (p: Page, t: Thema, hash: string) => {
  await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t)
  await p.goto(`/#/${hash}`)
}
const partner = async (p: Page, t: Thema, nummer: string) => {
  await oeffne(p, t, `partner/${nummer}`)
  await expect(p.getByRole('heading', { level: 1, name: new RegExp(`^${nummer} `) })).toBeVisible()
  await expect(p.getByRole('table', { name: 'Änderungen' }).or(p.getByText('Noch keine Änderungen protokolliert.'))).toBeVisible()
}

export const PARTNERANSICHTEN: { name: string; titel: string; open: (p: Page, t: Thema) => Promise<void> }[] = [
  // Nur Demopartner: Tests legen nebenher eigene an.
  { name: 'liste', titel: 'Liste (BP02)', open: async (p, t) => { await oeffne(p, t, 'partner?suche=demo&gesperrte=ja'); await expect(p.getByRole('link', { name: '100008', exact: true })).toBeVisible() } },
  { name: 'anlegen', titel: 'Anlegen mit Dublettenhinweis (BP01)', open: async (p, t) => { await oeffne(p, t, 'partner-anlegen'); await p.locator('#bn-name').fill('Demo Verzinkerei Sued'); await expect(p.getByText('Gibt es schon?')).toBeVisible() } },
  { name: 'kunde', titel: 'Kunde mit Vorgaben (BP02)', open: (p, t) => partner(p, t, '100001') },
  { name: 'gesperrt', titel: 'Kunde mit Auftragssperre (BP02)', open: (p, t) => partner(p, t, '100002') },
  { name: 'fremdbearbeiter', titel: 'Fremdbearbeiter (BP02)', open: (p, t) => partner(p, t, '100005') },
  { name: 'adresse', titel: 'Adressdialog', open: async (p, t) => { await partner(p, t, '100001'); await p.getByRole('button', { name: 'Adresse 2 ändern' }).click(); await expect(p.getByRole('dialog', { name: 'Adresse 2 ändern' })).toBeVisible() } },
  { name: 'vorgabe', titel: 'Vorgabedialog', open: async (p, t) => { await partner(p, t, '100001'); await p.getByRole('button', { name: 'Vorgabe hinzufügen' }).click(); await expect(p.getByRole('dialog', { name: 'Vorgabe hinzufügen' })).toContainText('Wird geprüft in') } },
  { name: 'partnerwahl', titel: 'Partnerwahl an der Charge (MSC3)', open: async (p, t) => { await oeffne(p, t, 'charge-anzeigen/26-000006'); await p.getByLabel('Für Kunden prüfen').fill('demo'); await expect(p.getByRole('option', { name: /100001/ })).toBeVisible() } },
  { name: 'bedingungen', titel: 'Bedingungen (OBB8)', open: async (p, t) => { await oeffne(p, t, 'bedingungen'); await expect(p.getByRole('cell', { name: 'N30', exact: true })).toBeVisible() } },
]
