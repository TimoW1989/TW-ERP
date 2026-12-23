import type { Page } from '@playwright/test'
import { expect, openLaunchpad } from './fixtures'

// Startseite der Leitung und Hilfe für axe und Bilder. Die Zahlen hingen sonst vom Wochentag und von anderen Tests ab: gestellt.
const z = (bei: string | null, ueberfaellig: number, heute: number, woche: number) => ({ bei, ueberfaellig, heute, woche })

export async function stelleFristen(p: Page) {
  await p.route('**/api/vorgang/leitung', (r) => r.fulfill({ json: { heute: '2026-12-23', wochenende: '2026-12-27', zeilen: [
    { bezeichnung: 'Aufgaben', transaktion: 'SBWP', bei: [z('Arbeitsvorbereitung', 3, 1, 2), z('Demo Kalkulation', 1, 0, 1), z('Vertrieb', 0, 0, 2), z('Kalkulator', 0, 0, 1)] },
    { bezeichnung: 'Anfragen', transaktion: 'KA22', bei: [z('Demo Kalkulation', 2, 1, 3), z(null, 1, 0, 0)] },
  ] } }))
  await p.route('**/api/angebot/angebote?*gueltigBis*', (r) => r.fulfill({ json: { zeilen: ['2026-12-18', '2026-12-23', '2026-12-24'].map((gueltigBis) => ({ gueltigBis })), treffer: 3, gesamt: 3, seite: 1, groesse: 200 } }))
}

export async function openLeitung(p: Page, t: 'light' | 'dark') {
  await stelleFristen(p)
  await openLaunchpad(p, t)
  await expect(p.getByRole('region', { name: 'Fristen im Betrieb' }).getByRole('listitem')).toHaveCount(3)
}

export async function openHilfe(p: Page, t: 'light' | 'dark') {
  await openLeitung(p, t)
  await p.goto('/#/anfrage-anlegen')
  await expect(p.getByRole('heading', { level: 1, name: 'Anfrage anlegen' })).toBeVisible()
  await p.keyboard.press('F1')
  await expect(p.getByRole('dialog', { name: 'Hilfe: Anfrage anlegen (KA21)' })).toBeVisible()
}

export const LEITUNGSANSICHTEN: readonly { name: string; open: (p: Page, t: 'light' | 'dark') => Promise<void> }[] = [
  { name: 'Startseite mit Fristen im Betrieb', open: openLeitung },
  { name: 'Hilfe (F1)', open: openHilfe },
  { name: 'Aufgaben mit Filter aus der Übersicht', open: async (p, t) => { await openLaunchpad(p, t); await p.goto('/#/aufgaben?sicht=Alle&faellig=Ueberfaellig&bei=Arbeitsvorbereitung'); await expect(p.getByRole('button', { name: 'Filter „bei Arbeitsvorbereitung“ entfernen' })).toBeVisible() } },
]
