import { expect, type Page } from '@playwright/test'
import { festeRueckfragen } from './rueckfragen-ansichten'

// Fertigung für axe und Bilder: Die Demoaufträge 4000001 bis 4000003, es wird nichts gesichert. Die Demodaten hängen am heutigen Tag, die Bilder nicht: Tage und Stunden kommen fest aus der Antwort.
type Thema = 'light' | 'dark'
type Json = Record<string, unknown>
interface Auftrag extends Json { nummer: string; arbeitsgaenge: Json[]; karten: Json[]; material: (Json & { einsaetze: Json[] })[] }

const F = '/api/fertigung'
const TAG = '2027-01-12'
const TERMIN = '2027-01-26'
/** 4000003 ist vier Tage über den Termin. */
const endtermin = (nummer: string) => (nummer === '4000003' ? { endtermin: '2027-01-08', ueberfaellig: true } : { endtermin: TERMIN, ueberfaellig: false })
const UM = `${TAG}T07:30:00Z`

const fest = (a: Auftrag): Auftrag => ({ ...a, planquellen: [], endtermin: TERMIN, freigegebenAm: a.freigegebenAm && UM, karten: a.karten.map((k) => ({ ...k, gedrucktAm: UM })), arbeitsgaenge: a.arbeitsgaenge.map((g) => ({ ...g, laeuftSeit: g.laeuftSeit && UM })), material: a.material.map((m) => ({ ...m, einsaetze: m.einsaetze.map((e) => ({ ...e, zeit: UM })) })) })
/** Der erste Arbeitsgang wird gerade gerüstet. */
export const laeuft = (a: Auftrag): Json => ({ status: 'InArbeit', zeichnung: { dokument: '00000000-0000-0000-0000-000000000000', version: 1, dateiname: 'zeichnung.pdf' }, arbeitsgaenge: a.arbeitsgaenge.map((g, i) => (i === 0 ? { ...g, status: 'Laeuft', phase: 'Ruesten', laeuftSeit: UM } : g)) })

/** Rundstahl mit Charge und einem Rest, dessen Aufkleber noch fehlt. */
const EINSATZ: Json = { id: '00000000-0000-0000-0000-0000000000e1', art: 'Einsatz', charge: '26-000013', menge: 52, einheit: 'STK', masseKg: 16.43, restcharge: null, masse: null, zeit: UM, grund: null, schmelze: 'S-26-04417', lieferantenCharge: 'L-88213', zeugnisse: ['3.1'], sperre: null, restart: 'stange', resteinheit: 'M', restBreiteMm: null, restDickeMm: null, aufkleberFehlt: false }
const REST: Json = { ...EINSATZ, id: '00000000-0000-0000-0000-0000000000e2', art: 'Rest', menge: 1.2, einheit: 'M', masseKg: 11.84, restcharge: '26-000099', masse: '1200 mm', aufkleberFehlt: true }
const mitRest = (a: Auftrag): Json => ({ ...laeuft(a), material: a.material.map((m, i) => (i === 0 ? { ...m, chargenpflichtig: true, einsaetze: [EINSATZ, REST] } : m)) })

const fehlt = (auftrag: string, auftragsposition: number, bezeichnung: string, artikel: string | null, menge: number, rest: number, termin: string | null, halt = false): Json =>
  ({ auftrag, auftragsposition, kunde: 'Demokunde 10001', artikel, index: artikel && 'A', bezeichnung, menge, rest, einheit: 'STK', termin, halt, ausgeblendetVon: null, ausgeblendetAm: null, abweichung: 0, fertigungsauftraege: [] })
const FEHLEN = [fehlt('3000001', 20, 'Lagerbuchse POM-C Ø 40/25 × 30', '50000001', 100, 60, '2027-01-08'), fehlt('3000001', 10, 'Achse C45 Ø 38 × 120', '50000002', 20, 20, TERMIN, true), fehlt('3000002', 10, 'Zuschnitt PE 1000', null, 4, 4, null)]

export async function festeFertigung(p: Page, t: Thema, aendere: (a: Auftrag) => Json = () => ({})) {
  const anders = (a: Auftrag) => { const x = fest(a); return { ...x, ...aendere(x) } }
  await p.clock.setFixedTime(new Date(`${TAG}T10:00:00`))
  await festeRueckfragen(p)
  await p.addInitScript((x) => { window.localStorage.setItem('tw-erp.theme', x); window.localStorage.setItem('tw-erp.rueckmelden.arbeitsplatz', '2101') }, t)
  await p.route((u) => u.pathname.startsWith(`${F}/`), async (r) => {
    if (r.request().method() !== 'GET' || r.request().url().includes('.pdf')) return r.fallback()
    const antwort = await r.fetch()
    if (!antwort.ok()) return r.fulfill({ response: antwort })
    const weg = new URL(r.request().url()).pathname.slice(F.length)
    const json = (await antwort.json()) as unknown
    if (/^\/auftraege\/\d+$/.test(weg)) return r.fulfill({ response: antwort, json: anders(json as Auftrag) })
    if (weg.startsWith('/scan/')) return r.fulfill({ response: antwort, json: { ...(json as Json), fertigungsauftrag: anders((json as { fertigungsauftrag: Auftrag }).fertigungsauftrag) } })
    if (weg === '/auftraege') {
      const demo = (json as { zeilen: (Json & { nummer: string })[] }).zeilen.filter((z) => /^400000[123]$/.test(z.nummer)).map((z) => ({ ...z, ...endtermin(z.nummer) }))
      return r.fulfill({ response: antwort, json: { ...(json as Json), zeilen: demo, treffer: demo.length, gesamt: 3, zahlen: { Angelegt: 1, Freigegeben: 1, InArbeit: 1, Fertig: 0, Ueberfaellig: 1, Halt: 0, Kundenaenderung: 0, Index: 0 } } })
    }
    // Die Demo hat keine Lücke; andere Tests lassen welche stehen. Hier immer dieselben drei.
    if (weg === '/ohne-auftrag') return r.fulfill({ response: antwort, json: { zeilen: FEHLEN, treffer: 3, gesamt: 3, seite: 1, groesse: 100, offen: 3, frei: 1, ausgeblendet: 2, abweichend: 1 } })
    if (weg === '/vorrat') return r.fulfill({ response: antwort, json: { ...(json as Json), zeilen: (json as { zeilen: (Json & { nummer: string })[] }).zeilen.filter((z) => /^400000[123]$/.test(z.nummer)).map((z) => ({ ...z, ...endtermin(z.nummer), laeuftSeit: z.laeuftSeit && UM })) } })
    if (weg.endsWith('/meldungen')) return r.fulfill({ response: antwort, json: (json as Json[]).map((m) => ({ ...m, zeit: UM })) })
    return r.fulfill({ response: antwort, json })
  })
}
export async function scanne(p: Page, code: string) {
  await p.getByLabel('Karte scannen oder Nummer eintippen').fill(code)
  await p.keyboard.press('Enter')
  await expect(p.locator('.tw-rm-titel')).toBeVisible()
}
const auf = async (p: Page, t: Thema, hash: string, aendere?: (a: Auftrag) => Json) => { await festeFertigung(p, t, aendere); await p.goto(`/#/${hash}`) }

export const FERTIGUNGSANSICHTEN: { name: string; titel: string; open: (p: Page, t: Thema) => Promise<void> }[] = [
  { name: 'liste', titel: 'Fertigungsaufträge (CO05)', open: async (p, t) => { await auf(p, t, 'fertigungsauftraege'); await expect(p.getByRole('link', { name: '4000002', exact: true })).toBeVisible() } },
  { name: 'ohne', titel: 'Kundenaufträge ohne Fertigungsauftrag (CO05)', open: async (p, t) => {
    await auf(p, t, 'fertigungsauftraege?ansicht=ohne')
    await p.getByRole('checkbox', { name: 'Position 3000001/20 auswählen' }).check()
    await expect(p.getByRole('button', { name: 'Fertigungsaufträge anlegen (1)' })).toBeEnabled()
  } },
  { name: 'anlegen', titel: 'Fertigungsauftrag anlegen (CO01)', open: async (p, t) => {
    await auf(p, t, 'fertigungsauftrag-anlegen')
    await p.getByLabel('Nummer des Kundenauftrags').fill('3000003')
    await p.getByRole('button', { name: 'Positionen zeigen' }).click()
    await expect(p.getByRole('table', { name: 'Positionen des Auftrags 3000003' })).toBeVisible()
    // Der Termin des Demoauftrags wandert mit dem Kalender.
    await p.getByRole('cell', { name: /^\d\d\.\d\d\.\d{4}$/ }).evaluateAll((alle) => { for (const x of alle) x.textContent = 'TT.MM.JJJJ' })
  } },
  { name: 'angelegt', titel: 'Fertigungsauftrag vor der Freigabe (CO02)', open: async (p, t) => { await auf(p, t, 'fertigungsauftraege/4000002'); await expect(p.getByRole('heading', { name: 'Vor der Freigabe' })).toBeVisible() } },
  { name: 'plan', titel: 'Arbeitsplan eines früheren Auftrags übernehmen (CO02)', open: async (p, t) => {
    await auf(p, t, 'fertigungsauftraege/4000002', () => ({ planquellen: [{ nummer: '4000009', index: 'Z', freigegebenAm: UM, arbeitsgaenge: 4 }] }))
    await p.getByRole('button', { name: 'Arbeitsplan übernehmen aus …' }).click()
    await expect(p.getByText(/^Anderer Zeichnungsindex/)).toBeVisible()
  } },
  { name: 'arbeit', titel: 'Fertigungsauftrag mit Halt und Kundenänderung (CO02)', open: async (p, t) => {
    await auf(p, t, 'fertigungsauftraege/4000001', () => ({ halte: [{ grund: 'Kunde prüft die Zeichnung', seit: UM, vonHand: true }], wunsch: { menge: 40 } }))
    await expect(p.getByRole('table', { name: 'Rückmeldungen' })).toBeVisible()
  } },
  { name: 'vorrat', titel: 'Arbeitsvorrat am Gerät (CO11)', open: async (p, t) => { await auf(p, t, 'rueckmelden'); await expect(p.getByRole('heading', { name: 'Als Nächstes an 2101' })).toBeVisible(); await expect(p.getByRole('button', { name: /4000003/ })).toBeVisible() } },
  { name: 'melden', titel: 'Laufender Arbeitsgang (CO11)', open: async (p, t) => { await auf(p, t, 'rueckmelden', laeuft); await scanne(p, '4000003'); await expect(p.getByRole('button', { name: 'Fertig', exact: true })).toBeFocused() } },
  { name: 'liegen', titel: 'Nächste Karte, Mengen nicht gemeldet (CO11)', open: async (p, t) => {
    await auf(p, t, 'rueckmelden', laeuft)
    await scanne(p, '4000003')
    await p.getByLabel('Gut').fill('40')
    await scanne(p, '4000001')
    await expect(p.getByRole('button', { name: 'Zurück zum Auftrag' })).toBeVisible()
  } },
  { name: 'abweichung', titel: 'Abweichung (CO11)', open: async (p, t) => { await auf(p, t, 'rueckmelden', laeuft); await scanne(p, '4000003'); await p.getByRole('button', { name: 'Abweichung' }).click(); await expect(p.getByText('Grund antippen:')).toBeVisible() } },
  { name: 'fehlen', titel: 'Fertig mit Fehlmenge (CO11)', open: async (p, t) => {
    await auf(p, t, 'rueckmelden', laeuft)
    await scanne(p, '4000003')
    await p.getByLabel('Gut').fill('90')
    await expect(p.getByText(/^\d+ fehlen$/)).toBeVisible()
  } },
  { name: 'fehlmenge', titel: 'Fehlmenge entscheiden (CO02)', open: async (p, t) => {
    await auf(p, t, 'fertigungsauftraege/4000001', (a) => ({ status: 'Fertig', fehlmenge: 3, arbeitsgaenge: a.arbeitsgaenge.map((g) => ({ ...g, status: 'Fertig', phase: null, laeuftSeit: null })) }))
    await expect(p.getByText(/^3 von .* fehlen\.$/)).toBeVisible()
  } },
  { name: 'material', titel: 'Material mit Rest ohne Aufkleber (CO11)', open: async (p, t) => { await auf(p, t, 'rueckmelden', mitRest); await scanne(p, '4000003'); await expect(p.getByRole('link', { name: 'Aufkleber drucken' })).toBeVisible(); await p.getByText('Material ändern').click() } },
  { name: 'rest', titel: 'Rest zurück (CO11)', open: async (p, t) => { await auf(p, t, 'rueckmelden', mitRest); await scanne(p, '4000003'); await p.getByRole('button', { name: 'Rest zurück' }).click(); await expect(p.getByLabel('Länge in mm')).toBeFocused() } },
  { name: 'charge', titel: 'Charge eintippen (CO11)', open: async (p, t) => {
    await auf(p, t, 'rueckmelden', (a) => ({ ...laeuft(a), materialhinweis: 'Noch keine Charge zugeordnet: Rundstahl. Bitte den Aufkleber am Material scannen.' }))
    await scanne(p, '4000003')
    await p.getByText('Material zuordnen').click()
    await p.getByRole('button', { name: 'Charge eintippen' }).click()
    await expect(p.getByLabel('Chargennummer')).toBeFocused()
  } },
  { name: 'index', titel: 'Neuer Zeichnungsindex und Chargen im Einsatz (CO02)', open: async (p, t) => {
    await auf(p, t, 'fertigungsauftraege/4000001', (a) => ({ ...mitRest(a), neuerIndex: 'B', index: 'A', indexGesperrt: true, schonGemeldet: 52, fertigungslos: '26-000098', halte: [{ grund: 'Zeichnungsindex A ist gesperrt.', seit: UM, vonHand: false }] }))
    await expect(p.getByRole('button', { name: 'Auf B umstellen' })).toBeVisible()
    await expect(p.getByRole('table', { name: 'Chargen im Einsatz' })).toBeVisible()
  } },
  { name: 'nachweis', titel: 'Charge in der Fertigung (MB56)', open: async (p, t) => {
    await festeFertigung(p, t)
    await p.route((u) => u.pathname === `${F}/chargen/26-000013/verfolgung`, (r) => r.fulfill({ json: { charge: '26-000013', entstanden: null, reste: ['26-000099'], auftraege: [
      { nummer: '4000001', status: 'InArbeit', artikel: null, index: null, bezeichnung: 'Distanzbuchse', charge: '26-000013', masseKg: 16.432, menge: 50, gut: 0, fertigungslos: null, kunde: 'Demokunde 10001', auftrag: '3000003', auftragsposition: 10 },
      { nummer: '4000009', status: 'Fertig', artikel: '50000002', index: 'A', bezeichnung: 'Achse C45 Ø 38 × 120', charge: '26-000099', masseKg: 11.4, menge: 4, gut: 4, fertigungslos: '26-000098', kunde: null, auftrag: null, auftragsposition: null },
    ] } }))
    await p.goto('/#/verwendung/26-000013')
    await expect(p.getByRole('table', { name: 'In der Fertigung' })).toContainText('26-000099')
  } },
  { name: 'einstellen', titel: 'Fertigung einstellen (OCO1)', open: async (p, t) => { await auf(p, t, 'fertigung-einstellen'); await expect(p.getByRole('region', { name: 'Gründe' })).toContainText('Ausschuss') } },
]
