import { expect, type Page } from '@playwright/test'
import { waehle } from './fixtures'

// Ansichten der Verkaufspreise für axe (a11y.spec) und Visual (preise.visual); nur Demolisten 500000–500002, nichts wird gesichert.
type Thema = 'light' | 'dark'
const oeffne = async (p: Page, t: Thema, hash: string) => {
  await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t)
  await p.goto(`/#/${hash}`)
}
const auskunft = async (p: Page, t: Thema, kunde: string, menge: string) => {
  await oeffne(p, t, 'preisauskunft')
  await p.getByLabel('Kunde').fill(kunde)
  await p.getByRole('option', { name: new RegExp(kunde) }).click()
  await p.getByRole('combobox', { name: /^Artikel/ }).fill('30000001')
  await p.keyboard.press('Tab')
  await expect(p.getByLabel('Einheit')).toBeEnabled()
  await waehle(p.getByLabel('Einheit'), 'KG')
  await p.getByLabel('Menge').fill(menge)
  // Fester Tag: Mit „heute“ sähe das Bild jeden Tag anders aus.
  await p.getByLabel('Stichtag').fill('2027-03-15')
  await expect(p.locator('.tw-vk-preis')).toBeVisible()
  await expect(p.locator('.tw-vk-ergebnis')).toHaveAttribute('aria-busy', 'false')
}

export const PREISANSICHTEN: { name: string; titel: string; open: (p: Page, t: Thema) => Promise<void> }[] = [
  { name: 'listen', titel: 'Preislisten (VK12)', open: async (p, t) => { await oeffne(p, t, 'preislisten?suche=demo'); await expect(p.getByRole('link', { name: '500002/1', exact: true })).toBeVisible() } },
  { name: 'anzeigen', titel: 'Freigegebene Liste (VK13)', open: async (p, t) => { await oeffne(p, t, 'preislisten-anzeigen/500000'); await expect(p.getByText('Sicherungsring')).toBeVisible() } },
  { name: 'auskunft', titel: 'Preisauskunft mit Kundenpreis (VK33)', open: async (p, t) => { await auskunft(p, t, '100001', '99'); await p.getByText('Rechenweg').click(); await expect(p.getByRole('cell', { name: 'Positionswert' })).toBeVisible() } },
  { name: 'abgelaufen', titel: 'Preisauskunft mit abgelaufenem Kundenblatt', open: async (p, t) => { await auskunft(p, t, '100002', '99'); await expect(p.getByText(/seit 30\.06\.2026 abgelaufen/)).toBeVisible() } },
  { name: 'anlegen', titel: 'Preisliste anlegen mit Staffel und Fehlern (VK11)', open: async (p, t) => {
    await oeffne(p, t, 'preisliste-anlegen')
    await p.getByLabel('Bezeichnung').fill('Platten 2027')
    await p.getByLabel('Gültig ab').fill('2027-01-01')
    await p.getByRole('button', { name: 'Preisgruppe hinzufügen' }).click()
    await p.getByLabel('Werkstoff, Zeile 1').fill('PE1000')
    await p.keyboard.press('Tab')
    await waehle(p.getByRole('combobox', { name: 'Sorte, Zeile 1' }), 'REIN')
    await p.getByLabel('Dicke von, Zeile 1').fill('20')
    await p.getByLabel('Dicke bis, Zeile 1').fill('30')
    await p.getByLabel('Preis, Zeile 1').fill('6,80')
    await p.getByRole('button', { name: '+ Stufe, Zeile 1' }).click()
    await p.getByLabel('Stufe 2 ab Menge, Zeile 1').fill('100')
    await p.getByLabel('Preis Stufe 2, Zeile 1').fill('6,20')
    await p.getByRole('button', { name: 'Artikel hinzufügen' }).click()
    await p.getByRole('combobox', { name: 'Artikel, Zeile 2' }).fill('40000001')
    await p.keyboard.press('Tab')
    await p.keyboard.press('Control+s')
    await expect(p.getByText('Der Preis fehlt.', { exact: true })).toBeVisible()
  } },
  { name: 'einstellung', titel: 'Einstellungen der Preisfindung', open: async (p, t) => { await oeffne(p, t, 'preislisten?suche=demo'); await p.getByRole('button', { name: 'Einstellungen' }).click(); await expect(p.getByRole('dialog').getByRole('button', { name: 'Sichern' })).toBeEnabled() } },
]
