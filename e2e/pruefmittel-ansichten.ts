import type { Page } from '@playwright/test'
import { expect } from './fixtures'

// Prüfmittel in den Demodaten: PM-00001 überfällig, PM-00004 gesperrt, PM-00005 ungeprüft, PM-00006 Hilfsmittel, PM-00003 ausgegeben, PM-00008 hat ein Messprotokoll und wartet auf die Bewertung, PM-00009 ist beim Labor.
type Oeffnen = (p: Page, theme: 'light' | 'dark') => Promise<void>
const auf = async (p: Page, theme: string, hash: string) => { await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), theme); await p.goto(`/#/${hash}`) }
const satz = async (p: Page, theme: string, nummer: string, anzeigen = false) => { await auf(p, theme, `pruefmittel${anzeigen ? '-anzeigen' : ''}/${nummer}`); await expect(p.getByRole('heading', { level: 1, name: new RegExp(`^${nummer} `) })).toBeVisible() }

export const PRUEFMITTELANSICHTEN: { name: string; titel: string; open: Oeffnen }[] = [
  { name: 'liste', titel: 'Fälligkeit (PM05)', open: async (p, t) => { await auf(p, t, 'pruefmittel'); await expect(p.getByRole('link', { name: 'PM-00001', exact: true })).toBeVisible() } },
  { name: 'anlegen', titel: 'Anlegen mit fehlenden Angaben (PM01)', open: async (p, t) => {
    await auf(p, t, 'pruefmittel-anlegen')
    await expect(p.locator('#pm-typ')).toBeEnabled()
    await p.getByRole('button', { name: 'Nur sichern' }).click()
    await expect(p.locator('#pm-typ')).toHaveAttribute('aria-invalid', 'true')
  } },
  { name: 'ueberfaellig', titel: 'Überfällig (PM02)', open: async (p, t) => { await satz(p, t, 'PM-00001'); await expect(p.getByText('Nicht benutzen.')).toBeVisible() } },
  { name: 'kalibrieren', titel: 'Kalibrierung eintragen (PM02)', open: async (p, t) => {
    await satz(p, t, 'PM-00001')
    await p.getByRole('button', { name: 'Kalibrierung eintragen' }).click()
    await p.getByRole('group', { name: /vorgefunden/ }).getByLabel('Nicht bestanden').check()
    await p.getByRole('button', { name: /^Bewerten und abschließen/ }).click()
    await expect(p.locator('#kv-rueckwirkung')).toHaveAttribute('aria-invalid', 'true')
  } },
  { name: 'sperren', titel: 'Sperren (PM02)', open: async (p, t) => { await satz(p, t, 'PM-00003'); await p.getByRole('button', { name: 'Sperren', exact: true }).click(); await p.getByRole('button', { name: 'Sonstiges' }).click(); await expect(p.getByLabel(/^Was ist passiert/)).toBeVisible() } },
  { name: 'uebersteuern', titel: 'Frist übersteuern (PM02)', open: async (p, t) => { await satz(p, t, 'PM-00001'); await p.getByRole('button', { name: 'Frist übersteuern' }).click(); await expect(p.getByRole('dialog')).toBeVisible() } },
  { name: 'anzeigen', titel: 'Gesperrt anzeigen (PM03)', open: async (p, t) => { await satz(p, t, 'PM-00004', true) } },
  { name: 'bewerten', titel: 'Kalibrierung bewerten (PM13)', open: async (p, t) => {
    await satz(p, t, 'PM-00008', true)
    await p.getByRole('link', { name: /^Kalibrierung KV-/ }).first().click()
    await expect(p.getByRole('region', { name: 'Messwerte' })).toBeVisible()
  } },
  { name: 'messpunkte', titel: 'Messpunkte und Normale (PM02)', open: async (p, t) => {
    await satz(p, t, 'PM-00002')
    await p.getByText('Normale, Regel und Umgebung').click()
    await expect(p.locator('#pm-regel')).toBeVisible()
    await p.locator('#pm-messpunkte').scrollIntoViewIfNeeded()
  } },
  { name: 'messprotokoll', titel: 'Kalibrieren, Einstieg (PM11)', open: async (p, t) => { await auf(p, t, 'messprotokoll'); await expect(p.getByRole('heading', { name: 'Angefangen' })).toBeVisible() } },
  { name: 'vorbereiten', titel: 'Kalibrieren vorbereiten (PM11)', open: async (p, t) => { await auf(p, t, 'messprotokoll/PM-00002'); await expect(p.getByRole('heading', { name: 'Dann das Normal scannen' })).toBeVisible() } },
  { name: 'messen', titel: 'Messwerte bewerten (PM11)', open: async (p, t) => { await auf(p, t, 'messprotokoll/PM-00008'); await expect(p.getByRole('list', { name: 'Messpunkte' })).toBeVisible() } },
  { name: 'nachweis', titel: 'Nachweis einer Kalibrierung (PM13)', open: async (p, t) => {
    await satz(p, t, 'PM-00003', true)
    await p.getByRole('link', { name: /^Kalibrierung KV-/ }).first().click()
    await expect(p.getByRole('region', { name: 'Ergebnis' })).toBeVisible()
  } },
  { name: 'ausgabe', titel: 'Wer hat was (PM21)', open: async (p, t) => { await auf(p, t, 'pruefmittel-ausgabe'); await expect(p.getByRole('button', { name: 'Zurück: PM-00003' })).toBeVisible() } },
  { name: 'abgewiesen', titel: 'Gesperrtes wird nicht ausgegeben (PM21)', open: async (p, t) => {
    await auf(p, t, 'pruefmittel-ausgabe')
    await expect(p.locator('#pa-an')).toHaveValue(/./)
    await p.locator('#pa-code').fill('PM-00004')
    await p.locator('#pa-code').press('Enter')
    await expect(p.locator('.tw-message-negative')).toContainText('Gesperrt')
  } },
  { name: 'sendungen', titel: 'Sendungen (PM31)', open: async (p, t) => { await auf(p, t, 'sendungen'); await expect(p.getByRole('table', { name: 'Sendungen' }).getByRole('link', { name: /^PS-/ }).first()).toBeVisible() } },
  { name: 'sendung', titel: 'Sendung unterwegs (PM31)', open: async (p, t) => {
    await satz(p, t, 'PM-00009', true)
    await p.getByRole('link', { name: 'Sendung öffnen' }).click()
    await expect(p.getByRole('heading', { name: 'Zeugnisse' })).toBeVisible()
  } },
  { name: 'kosten', titel: 'Kosten der Kalibrierungen (PM31)', open: async (p, t) => { await auf(p, t, 'pruefmittel-kosten'); await expect(p.getByRole('link', { name: 'PM-00007', exact: true })).toBeVisible() } },
  { name: 'einstellen', titel: 'Einstellen (OPM1)', open: async (p, t) => { await auf(p, t, 'pruefmittel-einstellen'); await expect(p.getByRole('row', { name: /^Messschieber/ }).first()).toBeVisible() } },
  { name: 'typ', titel: 'Typ ändern (OPM1)', open: async (p, t) => { await auf(p, t, 'pruefmittel-einstellen'); await p.getByRole('button', { name: /^Messschieber.* ändern$/ }).first().click(); await expect(p.getByRole('dialog')).toBeVisible() } },
]
