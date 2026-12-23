import type { Page } from '@playwright/test'
import { expect, KA_ALTE_ZUERST, listenzeilen, openKalkulationBearbeiten } from './fixtures'

// Ansichten für axe und Visual: Demobaugruppe „Halter geschweißt, verzinkt“, mit offenem Teil, ihr Teil „Rippe“ und der Kostenbaustein.
async function oeffne(p: Page, t: 'light' | 'dark', name: string) {
  const l = await listenzeilen<{ nummer: number; bezeichnung: string }>(p.request, KA_ALTE_ZUERST)
  await openKalkulationBearbeiten(p, l.find((k) => k.bezeichnung.startsWith(name))?.nummer ?? 0, t)
}
const ruhe = async (p: Page) => {
  await p.mouse.move(0, 0)
  await p.waitForLoadState('networkidle')
  await p.evaluate(() => document.fonts.ready)
}

export const BAUGRUPPENANSICHTEN: readonly { name: string; datei: string; hoehe?: number; open: (p: Page, t: 'light' | 'dark') => Promise<void> }[] = [
  { name: 'Baugruppe', datei: 'baugruppe', hoehe: 1500, open: async (p, t) => {
    await oeffne(p, t, 'Halter geschweißt')
    await expect(p.getByRole('table', { name: 'Teile der Baugruppe' }).locator('tfoot')).toContainText('380,01')
    await ruhe(p)
  } },
  { name: 'Baugruppe mit leerer Zeile und Suche', datei: 'baugruppe-suche', open: async (p, t) => {
    await oeffne(p, t, 'Halter geschweißt')
    await p.getByRole('button', { name: 'Teil hinzufügen', exact: true }).click()
    await p.keyboard.type('Welle')
    await expect(p.getByRole('option', { name: /Welle Ø40/ })).toBeVisible()
    await ruhe(p)
  } },
  { name: 'Teil einer Baugruppe (Verwendung)', datei: 'baugruppe-teil', hoehe: 1700, open: async (p, t) => {
    await oeffne(p, t, 'Rippe 6 mm')
    await expect(p.getByRole('table', { name: 'Verwendet in Baugruppen' })).toBeVisible()
    await ruhe(p)
  } },
  { name: 'Kostenbaustein Pulverbeschichtung', datei: 'kostenbaustein', open: async (p, t) => {
    await oeffne(p, t, 'Konsole 3 mm')
    await p.getByRole('button', { name: 'Nebenwerte 0010' }).click()
    await p.getByRole('button', { name: /^Pulverbeschichtung rechnen/ }).click()
    const d = p.getByRole('dialog', { name: 'Pulverbeschichtung, Arbeitsgang 0010' })
    await d.getByRole('textbox', { name: /^Oberfläche je Teil/ }).fill('0,12')
    await d.getByRole('textbox', { name: /^Pulverpreis/ }).fill('6,5')
    await d.getByRole('textbox', { name: /^Takt je Gehänge/ }).fill('4')
    await d.getByRole('textbox', { name: /^Teile je Gehänge/ }).fill('6')
    await expect(d.getByRole('status')).toContainText('te 0,6667 min')
    await ruhe(p)
  } },
]
