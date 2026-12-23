import { expect, type Page } from '@playwright/test'
import { waehle } from './fixtures'

// Ansichten der Dublettenprüfung für axe (a11y.spec) und Visual (material.visual). Die Bestandsliste (MM07) kommt aus festen Antworten:
// Der Demobestand hat keine Dubletten, und angelegte Paare hingen an Nummern und Zeitpunkten.
type Thema = 'light' | 'dark'
const oeffne = async (p: Page, t: Thema, hash: string) => {
  await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t)
  await p.goto(`/#/${hash}`)
}
const artikel = (nummer: string, x: Record<string, unknown> = {}) => ({
  id: `00000000-0000-0000-0000-0000${nummer}`, nummer, bezeichnung: 'Sicherungsring DIN 471 20 × 1,2', status: 'Freigegeben', gesperrt: false, artBezeichnung: 'Handelsware', werkstoff: null, sorte: null, farbe: null, masskurz: '',
  hersteller: 'Demoteile', herstellerTeilenummer: 'SR-20', zeichnungsnummer: null, zeichnungsindex: null, kunde: null, dublettengrund: null, erstelltAm: '2026-11-03T08:00:00Z', version: 1, ...x,
})
const paar = (a: string, b: string, sicher: boolean, grund: string, x: Record<string, unknown> = {}) => ({ a, b, sicher, grund, entscheid: null, entscheidgrund: null, entschiedenVon: null, entschiedenAm: null, ...x })
const platte = { bezeichnung: 'Platte PE 1000 natur REIN 20 mm, 3050 × 1250', artBezeichnung: 'Eigenhalbzeug', werkstoff: 'PE 1000', sorte: 'REIN', farbe: 'natur', masskurz: '20 × 3050 × 1250', hersteller: null, herstellerTeilenummer: null }
const OFFEN = [
  { nummer: '30000001', sicher: true, artikel: [artikel('30000001', platte), artikel('30000011', { ...platte, dublettengrund: 'Trotz 30000001: eigene Charge für die Lebensmittelfertigung' }), artikel('30000012', { ...platte, bezeichnung: 'Platte PE 1000 natur REIN 20 mm, 1250 × 3050', masskurz: '20 × 1250 × 3050' })],
    paare: [paar('30000001', '30000011', true, 'gleiche Art, Werkstoff, Sorte, Farbe, Oberfläche und Maße'), paar('30000001', '30000012', false, 'Länge und Breite vertauscht'), paar('30000011', '30000012', false, 'Länge und Breite vertauscht')] },
  { nummer: '50000021', sicher: false, artikel: [
    artikel('50000021', { bezeichnung: 'Flansch', artBezeichnung: 'Fertigteil', hersteller: null, herstellerTeilenummer: null, zeichnungsnummer: 'FL-100-1', zeichnungsindex: 'A', kunde: 'Demokunde 10001' }),
    artikel('50000022', { bezeichnung: 'Flansch gedreht', artBezeichnung: 'Fertigteil', hersteller: null, herstellerTeilenummer: null, zeichnungsnummer: 'FL 100 1', zeichnungsindex: 'B', kunde: 'Demokunde 10001', gesperrt: true })],
    paare: [paar('50000021', '50000022', false, 'Zeichnungsnummer anders geschrieben')] },
]
const ENTSCHIEDEN = [{ nummer: '70000001', sicher: true, artikel: [artikel('70000001'), artikel('70000002')], paare: [paar('70000001', '70000002', true, 'gleicher Hersteller und gleiche Teilenummer', { entscheid: 'e1', entscheidgrund: 'andere Verpackung', entschiedenVon: 'demo.av', entschiedenAm: '2026-11-04T08:00:00Z' })] }]

const liste = async (p: Page, t: Thema) => {
  await p.route(/\/api\/material\/dubletten\?/, (r) => {
    const zeilen = r.request().url().includes('ansicht=KeinDuplikat') ? ENTSCHIEDEN : OFFEN
    return r.fulfill({ json: { zeilen, treffer: zeilen.length, gesamt: zeilen.length, seite: 1, groesse: 50, offenePaare: 4, keinDuplikat: 1, inArbeit: 0 } })
  })
  await p.route(/\/api\/material\/dubletten\/verwendung/, (r) => r.fulfill({ json: { nummer: '30000011', belege: ['Kalkulation 1000012, Position 0010', 'Preisliste 500000'], weitereBelege: 0, chargen: 2, zuschnitte: ['40000001'] } }))
  await oeffne(p, t, 'dubletten')
  await expect(p.getByRole('heading', { level: 2, name: /^30000001/ })).toBeVisible()
}

export const DUBLETTENANSICHTEN: { name: string; titel: string; open: (p: Page, t: Thema) => Promise<void> }[] = [
  { name: 'anlage-sicher', titel: 'Anlage hält beim sicheren Treffer an (MM01)', open: async (p, t) => {
    await oeffne(p, t, 'artikel-anlegen/30000001')
    await expect(p.getByText('Den Artikel gibt es schon.')).toBeVisible()
    await p.keyboard.press('Control+s')
    await expect(p.locator('#mm-dublettengrund')).toBeFocused()
  } },
  { name: 'anlage-mitgebracht', titel: 'Vorhandener Artikel mit den Eingaben der Anlage (MM02)', open: async (p, t) => {
    await oeffne(p, t, 'artikel-anlegen/30000001')
    await p.getByRole('button', { name: '30000001 verwenden' }).click()
    await expect(p.getByText('Vorhandener Artikel statt eines neuen.')).toBeVisible()
    await expect(p.getByRole('group', { name: '1 Stk (Lager)' })).toContainText('70,9125') // die Vorschau rechnet nach
  } },
  { name: 'liste', titel: 'Mögliche Dubletten (MM07)', open: liste },
  { name: 'ersetzen', titel: 'Ersetzen mit Verwendung (MM07)', open: async (p, t) => { await liste(p, t); await p.getByRole('button', { name: '30000001 gilt, 30000011 sperren' }).click(); await expect(p.getByRole('alertdialog')).toContainText('2 Chargen') } },
  { name: 'entschieden', titel: 'Kein Duplikat (MM07)', open: async (p, t) => { await liste(p, t); await waehle(p.locator('#du-ansicht'), 'KeinDuplikat'); await expect(p.getByText(/Kein Duplikat: andere Verpackung/)).toBeVisible() } },
]
