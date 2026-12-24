import { expect, type Page } from '@playwright/test'
import { waehle } from './fixtures'

// Ansichten Presszeiten (OP4P) für axe (a11y.spec) und Visual (pressen.visual). Die Antworten sind vorgegeben: Pressen gehören nicht zum
// Grundbestand der Demo, und angelegte Pressen änderten Kapazität und Listen anderer Tests. Alle Zeiten sind Beispiele.
type Thema = 'light' | 'dark'
const presse = (nummer: string, kurz: string, etagen: number, dickeBisMm: number) => ({ nummer, bezeichnung: `Plattenpresse ${kurz} (Beispiel)`, gesperrt: false, etagen, dickeVonMm: 10, dickeBisMm })
const PRESSEN = [presse('5101', '12 × 2', 2, 100), presse('5201', '6 × 2', 2, 100), presse('5301', '4 × 2', 1, 200)]
const jePlatte = (minuten: number, nummern: string[]) => PRESSEN.filter((p) => nummern.includes(p.nummer)).map((p) => ({ presse: p.nummer, bezeichnung: p.bezeichnung, etagen: p.etagen, minuten: minuten / p.etagen }))
const zeile = (id: string, p: string | null, von: number, bis: number, t: [number, number, number, number, number]) => ({
  id, werkstoff: 'PE1000', werkstoffBezeichnung: 'PE-UHMW', presse: p, presseBezeichnung: PRESSEN.find((x) => x.nummer === p)?.bezeichnung ?? null, dickeVonMm: von, dickeBisMm: bis,
  vorbereitungMin: t[0], heizenMin: t[1], haltenMin: t[2], kuehlenMin: t[3], entnahmeMin: t[4], zyklusMin: t[1] + t[2] + t[3] + t[4], vorbereitungBestimmt: false,
  jePlatte: jePlatte(t[1] + t[2] + t[3] + t[4], p ? [p] : ['5101', '5201', '5301']), bemerkung: 'Beispiel, kein Richtwert', version: 1, geaendertAm: '2026-12-24T08:00:00Z',
})
const STAMM = {
  zeilen: [zeile('a', null, 10, 50, [10, 20, 10, 20, 10]), zeile('b', null, 50.1, 100, [10, 40, 20, 40, 10]), zeile('c', '5301', 120, 200, [10, 80, 40, 80, 10])],
  luecken: [{ werkstoff: 'PE1000', presse: '5301', bezeichnung: 'Plattenpresse 4 × 2 (Beispiel)', bereiche: [{ vonMm: 100.1, bisMm: 119.9 }] }],
  werkstoffe: [{ nummer: 'PE1000', bezeichnung: 'PE-UHMW' }], pressen: PRESSEN, hobelzugabeMm: 2,
}
const zuDick = (p: (typeof PRESSEN)[number]) => ({ presse: p.nummer, bezeichnung: p.bezeichnung, geeignet: false, gruende: ['Zu dick: Rohdicke 122 mm, die Presse geht bis 100 mm.'], formen: [], etagen: p.etagen, zyklusMin: null, jePlatteMin: null, vorbereitungMin: null, zeitGiltFuerAlle: false, bemerkung: null })
const AUSKUNFT = {
  rohdickeMm: 122, rohdickeBisMm: null, hobelzugabeMm: 2,
  pressen: [zuDick(PRESSEN[0]!), zuDick(PRESSEN[1]!), { presse: '5301', bezeichnung: PRESSEN[2]!.bezeichnung, geeignet: true, gruende: [], formen: [{ nummer: 'BM-00012', bezeichnung: 'Pressform 4 × 2 (Beispiel)', laengeMm: 4100, breiteMm: 2080 }], etagen: 1, zyklusMin: 210, jePlatteMin: 210, vorbereitungMin: 10, zeitGiltFuerAlle: false, bemerkung: 'Beispiel, kein Richtwert' }],
}

export const oeffnePresszeiten = async (p: Page, t: Thema = 'light') => {
  await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t)
  await p.goto('/#/presszeiten')
  await expect(p.getByRole('heading', { level: 1, name: 'Presszeiten' })).toBeVisible()
}
const mitVorgaben = async (p: Page, t: Thema) => {
  await p.route('**/api/ressourcen/presszeiten', (r) => r.fulfill({ json: STAMM }))
  await p.route('**/api/ressourcen/presszeiten/auskunft?*', (r) => r.fulfill({ json: AUSKUNFT }))
  await oeffnePresszeiten(p, t)
  await expect(p.getByText('Für diese Rohdicken fehlt eine Zeit.')).toBeVisible()
}

export const PRESSENANSICHTEN: { name: string; titel: string; open: (p: Page, t: Thema) => Promise<void> }[] = [
  { name: 'zeiten', titel: 'Presszeiten mit Lücke (OP4P)', open: mitVorgaben },
  { name: 'auskunft', titel: 'Welche Presse kann das? (OP4P)', open: async (p, t) => {
    await mitVorgaben(p, t)
    await waehle(p.locator('#pw-werkstoff'), 'PE1000')
    await p.locator('#pw-dicke').fill('120')
    await p.getByRole('checkbox', { name: /^Gehobelt/ }).check()
    await p.getByRole('button', { name: 'Pressen prüfen' }).click()
    await expect(p.getByText(/^Rohdicke mindestens 122 mm/)).toBeVisible()
  } },
]
