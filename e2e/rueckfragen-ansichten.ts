import { expect, type Page } from '@playwright/test'
import type { Rollenname } from './anmeldung-zustand'
import { oeffneAuftrag } from './auftrag-ansichten'
import { festeFertigung, scanne } from './fertigung-ansichten'

// Rückfragen für E2E, axe und Visual. Grundlage sind die zwei Demofragen: „Termin vorziehen“ am Auftrag 3000003 und die Frage aus der Werkstatt am Fertigungsauftrag 4000001.
// Nummern und Tage kommen fest aus der Antwort, damit die Bilder nicht mit dem Kalender wandern.
type Json = Record<string, unknown>
interface Frage extends Json { nummer: string; datum: string | null; entscheidungsdatum: string | null; beantwortetAm: string | null; frist: string | null; verlauf: (Json & { datum: string | null })[] }

const UM = '2027-01-12T07:20:00Z'
const FRIST = '2027-01-12T12:00:00Z'
const TAG = '2027-02-09'
export const festeFrage = (r: Frage): Frage => ({
  ...r, nummer: r.nummer.replace(/^RF-\d{4}/, 'RF-2027'), erstelltAm: UM, frist: r.frist && FRIST, ueberfaellig: false, datum: r.datum && TAG, entscheidungsdatum: r.entscheidungsdatum && TAG, beantwortetAm: r.beantwortetAm && UM,
  verlauf: r.verlauf.map((b) => ({ ...b, zeit: UM, datum: b.datum && TAG })),
})

/** Feste Tage in Karte, Dialog und am Gerät; `aendere` zeigt einen anderen Stand derselben Frage. */
export async function festeRueckfragen(p: Page, aendere: (r: Frage) => Json = () => ({})) {
  const anders = (r: Frage) => { const x = festeFrage(r); return { ...x, ...aendere(x) } }
  await p.route((u) => /^\/api\/vorgang\/rueckfragen(\/[0-9a-f-]{36})?$/.test(u.pathname), async (r) => {
    if (r.request().method() !== 'GET') return r.fallback()
    const antwort = await r.fetch()
    if (!antwort.ok()) return r.fulfill({ response: antwort })
    const json = (await antwort.json()) as Frage | (Json & { typen: Json[]; rueckfragen: Frage[] })
    return r.fulfill({ response: antwort, json: 'typen' in json && Array.isArray(json.rueckfragen) ? { ...json, typen: (json.typen as Json[]).map((t) => ({ ...t, frist: FRIST })), rueckfragen: (json.rueckfragen as Frage[]).map(anders) } : anders(json as Frage) })
  })
}

export const karte = (p: Page) => p.locator('section[aria-labelledby="card-rueckfragen"]')
export const fragen = (p: Page, was: string) => karte(p).getByRole('button', { name: was, exact: true }).click()
export const aufgabe = (p: Page) => p.locator('section[aria-labelledby="card-aufgabe"]')
/** In „Meine Aufgaben“ die Aufgabe zu dieser Rückfrage aufklappen. */
export async function oeffneAufgabe(p: Page, nummer: string) {
  await p.goto('/#/aufgaben')
  await p.getByRole('row').filter({ hasText: nummer }).getByRole('button', { name: /^Ansehen: Aufgabe/ }).click()
  await expect(aufgabe(p).getByText(nummer).first()).toBeVisible()
}

type Thema = 'light' | 'dark'
const beantwortet = (teil: Json) => (r: Frage): Json => ({
  status: 'Beantwortet', frist: null, zustaendig: null, beantwortetVon: 'Demo Arbeitsvorbereitung', beantwortetAm: UM, darf: { uebernehmen: false, antworten: false, nachfragen: false, ergaenzen: false, zurueckziehen: false },
  verlauf: [...r.verlauf, { id: '00000000-0000-0000-0000-0000000000f1', art: 'Beantwortet', wer: 'Demo Arbeitsvorbereitung', zeit: UM, text: teil.antwort ?? null, entscheidung: teil.entscheidung ?? null, datum: teil.entscheidungsdatum ?? null }], ...teil,
})

/** „Meine Aufgaben“ nur mit den zwei Demofragen, mit festen Tagen: Wie viele Aufgaben sonst noch dastehen, hängt am Kalender. */
async function festeAufgaben(p: Page, t: Thema) {
  await p.clock.setFixedTime(new Date('2027-01-12T10:00:00'))
  await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t)
  await festeRueckfragen(p)
  const fest = (a: Json): Json => ({ ...a, frist: FRIST, erstelltAm: UM, ueberfaellig: false, text: String(a.text).replace(/RF-\d{4}/, 'RF-2027').replace(/\d\d\.\d\d\.\d{4}/, '09.02.2027') })
  await p.route(/\/api\/vorgang\/aufgaben\?/, async (r) => {
    const url = new URL(r.request().url())
    url.searchParams.set('groesse', '50')
    const antwort = await r.fetch({ url: url.toString() })
    const liste = (await antwort.json()) as Json & { zeilen: (Json & { rueckfrage?: string; schluessel: string })[] }
    const zeilen = liste.zeilen.filter((a) => a.rueckfrage && ['3000003', '4000001'].includes(a.schluessel)).sort((a, b) => a.schluessel.localeCompare(b.schluessel)).map(fest)
    await r.fulfill({ response: antwort, json: { ...liste, zeilen, treffer: zeilen.length, gesamt: zeilen.length } })
  })
  // Der Zähler am Kopf passt zur gezeigten Liste.
  await p.route('**/api/vorgang/aufgaben/zaehler', (r) => r.fulfill({ json: { offen: 2, ueberfaellig: 0 } }))
  await p.route((u) => /^\/api\/vorgang\/aufgaben\/[0-9a-f-]{36}$/.test(u.pathname), async (r) => {
    const antwort = await r.fetch()
    const d = (await antwort.json()) as { aufgabe: Json; verlauf: Json[] }
    await r.fulfill({ response: antwort, json: { ...d, aufgabe: fest(d.aufgabe), verlauf: d.verlauf.map((v) => ({ ...v, zeit: UM })) } })
  })
  await p.goto('/#/aufgaben')
  await expect(p.getByRole('button', { name: 'Ansehen: Aufgabe 3000003' })).toBeVisible()
}
const geraet = async (p: Page, t: Thema, aendere?: (r: Frage) => Json) => {
  await festeFertigung(p, t)
  if (aendere) {
    await festeRueckfragen(p, aendere)
    // Die Demofrage ist noch offen: Gelesen gemeldet wird nur zum Schein.
    await p.route('**/api/vorgang/rueckfragen/*/gelesen', async (r) => {
      const antwort = await r.fetch({ url: r.request().url().replace(/\/gelesen$/, ''), method: 'GET' })
      const frage = festeFrage((await antwort.json()) as Frage)
      await r.fulfill({ response: antwort, json: { ...frage, ...aendere(frage), neu: false } })
    })
  }
  await p.goto('/#/rueckmelden')
  await scanne(p, '4000001')
}

/** Nichts davon wird gesendet. */
export const RUECKFRAGENANSICHTEN: { name: string; titel: string; rolle: Rollenname; geraet?: boolean; open: (p: Page, t: Thema) => Promise<void> }[] = [
  { name: 'stellen', titel: 'Kundenwunsch am Auftrag schreiben (VA02)', rolle: 'vertrieb', open: async (p, t) => {
    await oeffneAuftrag(p, t, 'auftraege/3000003')
    await fragen(p, 'Kundenwunsch')
    await karte(p).getByRole('button', { name: 'Ändern', exact: true }).click()
    await expect(p.getByLabel('Antwort bis')).toBeVisible()
  } },
  { name: 'vorschlag', titel: 'Gegenvorschlag wartet am Auftrag (VA02)', rolle: 'vertrieb', open: async (p, t) => {
    await oeffneAuftrag(p, t, 'auftraege/3000003', () => ({ terminvorschlaege: [{ rueckfrage: 'RF-2027-0001', termin: '2027-02-10', gegenvorschlag: true, von: 'Demo Arbeitsvorbereitung', am: UM }] }))
    await festeRueckfragen(p, beantwortet({ entscheidung: 'Gegenvorschlag', entscheidungsdatum: '2027-02-10', antwort: 'Einen Tag später geht es.', folge: 'Termin am Auftrag übernehmen' }))
    await p.reload()
    await expect(p.getByText('Gegenvorschlag: 10.02.2027, noch nicht übernommen.')).toBeVisible()
  } },
  { name: 'entscheiden', titel: 'Rückfrage entscheiden (SBWP)', rolle: 'av', open: async (p, t) => {
    await festeAufgaben(p, t)
    await p.getByRole('button', { name: 'Ansehen: Aufgabe 3000003' }).click()
    await expect(aufgabe(p).getByRole('button', { name: 'Gegenvorschlag' })).toBeVisible()
  } },
  { name: 'aufgabe', titel: 'Aufgabe von Hand anlegen (SBWP)', rolle: 'av', open: async (p, t) => {
    await festeAufgaben(p, t)
    await p.getByRole('button', { name: 'Aufgabe anlegen' }).click()
    await expect(p.getByLabel('Was ist zu tun?')).toBeFocused()
  } },
  { name: 'abwesenheit', titel: 'Abwesenheit und Vertretung (SBWP)', rolle: 'av', open: async (p, t) => {
    await p.route('**/api/vorgang/vertretungen', async (r) => {
      const antwort = await r.fetch()
      const blatt = (await antwort.json()) as Json
      await r.fulfill({ response: antwort, json: { ...blatt, vertretungen: [{ id: '00000000-0000-0000-0000-0000000000a1', personId: blatt.ich, person: 'Demo Arbeitsvorbereitung', vertreterId: blatt.ich, vertreter: 'Demo Meister', von: '2027-01-11', bis: '2027-01-15', laeuft: true, aenderbar: true }] } })
    })
    await festeAufgaben(p, t)
    await p.getByRole('button', { name: 'Abwesenheit' }).click()
    await expect(p.getByRole('table', { name: 'Eingetragene Abwesenheiten' })).toBeVisible()
  } },
  { name: 'geraet-frage', titel: 'Frage aus der Werkstatt (CO11)', rolle: 'werker', geraet: true, open: async (p, t) => {
    await geraet(p, t)
    await p.getByRole('button', { name: 'Frage', exact: true }).click()
    await expect(p.getByRole('button', { name: 'Zeichnung unklar' })).toBeVisible()
  } },
  { name: 'geraet-antwort', titel: 'Antwort am Gerät (CO11)', rolle: 'werker', geraet: true, open: async (p, t) => {
    await geraet(p, t, beantwortet({ neu: true, antwort: 'Ja, innen 0,5 × 45° brechen.' }))
    await expect(p.getByText('Ja, innen 0,5 × 45° brechen.')).toBeVisible()
  } },
]
