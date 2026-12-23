import { request as neueAnfrage, type APIRequestContext, type Page } from '@playwright/test'
import { BASE_URL } from '../playwright.shared'
import { authDatei } from './anmeldung-zustand'
import { artikelLoeschen, expect, KA, listenzeilen, waehle } from './fixtures'
import { BLAETTER, mitFesterLesung } from './zeichnungsdateien'

// Anfragemappe für E2E, axe und Visual: Mappen über die Schnittstelle anlegen, in jeden Stand bringen, wegräumen.

export const AN = `${KA}/anfragen`
export interface Position { id: string; position: number; version: number; artikel: string; index: string; status: string; kalkulation: number | null; vorgabe: { staffelmengen: number[]; hauptmenge: number; preiseinheit: number } ; bezeichnung: string }
export interface Mappe { id: string; nummer: number; version: number; positionen: Position[] }

/** Teileliste wie aus einer Tabelle: Überschriften, Tabulator, ein Teil ohne Index. */
export const liste = (kennung: string, teile: readonly (readonly string[])[] = TEILE) =>
  [['Pos.', 'Zeichnungs-Nr.', 'Index', 'Benennung', 'Werkstoff', 'Gewicht'], ...teile.map((t, i) => [String(i + 1), `${kennung}-${t[0]}`, ...t.slice(1)])].map((z) => z.join('\t')).join('\r\n')
export const TEILE = [
  ['01', 'B', 'Passbuchse Ø 40 × 25', 'C45 (1.0503)', '0,150 kg'], ['02', 'A', 'Lagerbolzen Ø 30 × 140', '42CrMo4+QT', '0,777 kg'], ['03', '03', 'Halteplatte 120 × 80 × 15', 'EN AW-6082 T6', '0,64 kg'],
  ['04', '', 'Flansch Ø 120', '1.4301', ''], ['05', 'C', 'Abdeckblech 2 mm', 'S235JR', '1,41 kg'],
] as const

async function sende<T>(request: APIRequestContext, methode: 'post' | 'put' | 'get', url: string, data?: unknown): Promise<T> {
  const r = await request[methode](url, data === undefined ? {} : { data, headers: { 'X-TW-Anfrage': '1' } })
  expect(r.ok(), `${methode} ${url}: ${r.status()} ${await r.text()}`).toBe(true)
  return (await r.json()) as T
}

export async function anfragePerApi(request: APIRequestContext, kennung: string, kopf: Record<string, unknown> = {}, teile: readonly (readonly string[])[] = TEILE): Promise<Mappe> {
  const zeilen = teile.map(([nr, index, bezeichnung, werkstoff, gewicht]) => ({ zeichnungsnummer: `${kennung}-${nr}`, index, bezeichnung, werkstoff, gewicht }))
  return (await sende<{ anfrage: Mappe }>(request, 'post', AN, { kopf: { kunde: `Demokunde ${kennung}`, staffelmengen: [10, 50, 200], hauptmenge: 50, ...kopf }, zeilen })).anfrage
}
export const leseMappe = (request: APIRequestContext, nummer: number) => sende<Mappe>(request, 'get', `${AN}/${nummer}`)
const pos = (m: Mappe, nr: number): Position => { const p = m.positionen.find((x) => x.position === nr); if (!p) throw new Error(`Position ${nr} fehlt`); return p }
export const aktion = async (request: APIRequestContext, m: Mappe, art: string, nr: number, mehr: Record<string, unknown> = {}) => {
  const p = pos(await leseMappe(request, m.nummer), nr)
  return sende<Mappe>(request, 'post', `${AN}/${m.id}/positionen/aktion`, { aktion: art, positionen: [{ id: p.id, version: p.version }], ...mehr })
}
export async function kalkuliere(request: APIRequestContext, m: Mappe, nr: number, { fertig = true, frei = false }: { fertig?: boolean; frei?: boolean } = {}): Promise<number> {
  const p = pos(await leseMappe(request, m.nummer), nr)
  const k = await sende<{ id: string; nummer: number; version: number }>(request, 'post', `${KA}?anfrageposition=${p.id}`, {
    bezeichnung: p.bezeichnung, losgroesse: p.vorgabe.hauptmenge, staffelmengen: p.vorgabe.staffelmengen, preiseinheit: p.vorgabe.preiseinheit, materialeinzelkostenJeStueck: 1.2 * nr, saetze: [],
    einmalkosten: nr === 1 ? [{ art: 'Vorrichtung', bezeichnung: 'Spanndorn', betragEuro: 180, verrechnung: 'Separat' }] : [],
    arbeitsgaenge: [{ nummer: '0010', bezeichnung: 'Drehen', ruestzeitMin: 30, stueckzeitMin: 2.5, maschinensatzEuro: 45, lohnsatzEuro: 38 }], teil: { artikel: p.artikel, index: p.index },
  })
  if (frei) await sende(request, 'post', `${KA}/${k.id}/freigeben`, { version: k.version })
  else if (fertig) await aktion(request, m, 'Kalkuliert', nr)
  return k.nummer
}

/** Vorartikel löschen darf der Vertrieb nicht: Mit seinen Rechten blieben sie still liegen und füllten die Listen der anderen Tests. */
async function teileLoeschen(artikel: readonly string[]) {
  const admin = await neueAnfrage.newContext({ baseURL: BASE_URL, storageState: authDatei('admin'), extraHTTPHeaders: { 'X-TW-Anfrage': '1' } })
  for (const a of artikel) await artikelLoeschen(admin, a)
  await admin.dispose()
}

/** Wegräumen, soweit es geht: Freigegebenes bleibt als Nachweis. */
export async function anfrageLoeschen(request: APIRequestContext, nummer: number) {
  const antwort = await request.get(`${AN}/${nummer}`)
  if (!antwort.ok()) return
  const m = (await antwort.json()) as Mappe
  for (const p of m.positionen) {
    if (p.kalkulation !== null) for (const k of await listenzeilen<{ id: string }>(request, `${KA}?nummer=${p.kalkulation}`)) await request.delete(`${KA}/${k.id}`)
    const neu = pos(await leseMappe(request, nummer), p.position)
    if (neu.status === 'NichtMachbar') await aktion(request, m, 'Oeffnen', p.position)
    await request.post(`${AN}/${m.id}/positionen/aktion`, { data: { aktion: 'Entfernen', positionen: [{ id: neu.id, version: pos(await leseMappe(request, nummer), p.position).version }] } })
  }
  await teileLoeschen(m.positionen.map((p) => p.artikel))
  if ((await request.delete(`${AN}/${m.id}`)).ok()) return
  // Mit freigegebener Kalkulation bleibt die Mappe: abschließen, dann lassen sich die Teile archivieren und füllen keine Listen.
  const rest = await leseMappe(request, nummer)
  await request.post(`${AN}/${m.id}/abschluss`, { data: { version: rest.version, status: 'Angeboten' } })
  await teileLoeschen(rest.positionen.map((p) => p.artikel))
}

/** Mappe mit jedem Stand: freigegeben, kalkuliert, Rückfrage mit Text, Index offen, nicht machbar. */
export async function bunteAnfrage(request: APIRequestContext, kennung: string, kopf: Record<string, unknown> = {}): Promise<Mappe> {
  const m = await anfragePerApi(request, kennung, { kundenreferenz: 'RFQ-2611', angebotsfrist: '2099-01-08', ...kopf }, [...TEILE, ['06', 'A', 'Zahnrad m2 z40', '16MnCr5', '0,42 kg']])
  await kalkuliere(request, m, 1, { frei: true })
  await kalkuliere(request, m, 2)
  await aktion(request, m, 'Rueckfrage', 3, { grund: 'Mass', text: 'Bohrbild ohne Toleranz' })
  await aktion(request, m, 'NichtMachbar', 6, { grund: 'Verfahren', text: 'Verzahnen' })
  return leseMappe(request, m.nummer)
}

export async function fuegeEin(page: Page, text: string) {
  // Wie Strg+V: ein Ereignis mit Text, ohne die Zwischenablage des Rechners anzufassen.
  await page.evaluate((t) => {
    const daten = new DataTransfer()
    daten.setData('text/plain', t)
    ;(document.activeElement ?? document.body).dispatchEvent(new ClipboardEvent('paste', { clipboardData: daten, bubbles: true, cancelable: true }))
  }, text)
}

const thema = (p: Page, t: 'light' | 'dark') => p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t)

/** Ansichten für axe und Visual; `m` ist eine bunte Anfrage. */
export const ANFRAGEANSICHTEN: readonly { name: string; datei: string; open: (p: Page, t: 'light' | 'dark', m: () => Promise<Mappe>) => Promise<void> }[] = [
  { name: 'Anfragen', datei: 'anfragen', open: async (p, t, m) => { await m(); await thema(p, t); await p.goto('/#/anfragen'); await expect(p.getByRole('table', { name: 'Anfrageliste' }).getByRole('row').nth(1)).toBeVisible() } },
  { name: 'Anfrage', datei: 'anfrage', open: async (p, t, m) => { const { nummer } = await m(); await thema(p, t); await p.goto(`/#/anfragen/${nummer}`); await expect(p.getByText('Rückfrage: Maß oder Toleranz unklar')).toBeVisible() } },
  { name: 'Anfrage anlegen mit Vorschau', datei: 'anfrage-vorschau', open: async (p, t) => {
    await thema(p, t)
    await p.goto('/#/anfrage-anlegen')
    await p.locator('#an-kunde').fill('Demokunde 10001')
    await fuegeEin(p, `${liste('4711', [...TEILE, ['06', 'A', '', '16MnCr5', 'schwer']])}`)
    await expect(p.getByText('Noch nicht übernehmbar.')).toBeVisible()
    await p.locator('.tw-an-vorschau-kopf summary').click()
  } },
  { name: 'Anfrage aus Zeichnungen', datei: 'anfrage-zeichnungen', open: async (p, t) => {
    await thema(p, t)
    const dateien = await mitFesterLesung(p, BLAETTER)
    await p.goto('/#/anfrage-anlegen')
    await p.locator('#an-kunde').fill('Demokunde 10001')
    await p.getByTestId('an-dateien-dateien').setInputFiles(dateien)
    await expect(p.getByRole('heading', { name: 'Vorschau: 4 Zeilen' })).toBeVisible()
    await expect(p.getByText('2 Teile haben keinen Index.')).toBeVisible()
    await p.getByLabel('Index, Zeile 2', { exact: true }).focus()
    await expect(p.getByTestId('fundstelle')).toBeInViewport()
  } },
  { name: 'Vorartikel aus einer Zeichnung', datei: 'vorartikel-zeichnung', open: async (p, t) => {
    await thema(p, t)
    const dateien = await mitFesterLesung(p, BLAETTER.slice(1, 2))
    await p.goto('/#/vorartikel')
    await expect(p.locator('#va-suche')).toBeFocused()
    await p.keyboard.press('Insert')
    await p.locator('#ve-kunde').fill('Demokunde 10001')
    await p.getByTestId('ve-dateien-dateien').setInputFiles(dateien)
    await expect(p.locator('#ve-zeichnungsnummer')).toHaveValue('ZB-1001-02')
    await p.locator('#ve-index').focus()
    await expect(p.getByTestId('fundstelle')).toBeInViewport()
  } },
  { name: 'Position mit Rückfragedialog', datei: 'anfrage-rueckfrage', open: async (p, t, m) => {
    const { nummer } = await m()
    await thema(p, t)
    await p.goto(`/#/anfragen/${nummer}`)
    await p.getByRole('button', { name: 'Befehle zu Position 5' }).click()
    await p.getByRole('menuitem', { name: 'Rückfrage an den Vertrieb' }).click()
    await expect(p.locator('#an-grundtext')).toBeVisible()
  } },
  { name: 'Position mit Angaben', datei: 'anfrage-angaben', open: async (p, t, m) => {
    const { nummer } = await m()
    await thema(p, t)
    await p.goto(`/#/anfragen/${nummer}`)
    await p.getByRole('button', { name: 'Befehle zu Position 5' }).click()
    await p.getByRole('menuitem', { name: 'Angaben und Mengen' }).click()
    await expect(p.getByRole('dialog').getByRole('table')).toBeVisible()
  } },
  { name: 'Kalkulation einer Position', datei: 'anfrage-position', open: async (p, t, m) => { const { nummer } = await m(); await thema(p, t); await p.goto(`/#/anfragen/${nummer}/2`); await expect(p.getByRole('group', { name: `Position 2 der Anfrage ${nummer}` })).toBeVisible(); await expect(p.getByRole('group', { name: '50 Stk', exact: true })).toContainText('€') } },
  { name: 'Schnellkalkulation mit Ähnlichteilen', datei: 'schnellkalkulation-neu', open: async (p, t, m) => {
    const { nummer } = await m()
    await thema(p, t)
    await p.goto(`/#/anfragen/${nummer}/5`)
    await expect(p.getByRole('list', { name: 'Ähnlichteile' })).toBeVisible()
    await expect(p.getByText('Zu Index C ist keine Zeichnung abgelegt.')).toBeVisible()
  } },
  { name: 'Schnellkalkulation mit Fremdleistung', datei: 'schnellkalkulation', open: async (p, t, m) => {
    const { nummer } = await m()
    await thema(p, t)
    await p.addInitScript(() => window.localStorage.setItem('tw-erp.zeichnung-daneben', 'aus'))
    await p.goto(`/#/anfragen/${nummer}/5`)
    await waehle(p.getByRole('combobox', { name: 'Arbeitsgangfolge' }), { text: 'Drehteil, verzinkt' })
    await p.keyboard.press('F7')
    await expect(p.getByText(/^Günstigster von 2 gültigen Preisen/)).toBeVisible()
    await p.getByRole('textbox', { name: 'Stückzeit 0010' }).focus()
  } },
  { name: 'Sammeländerung mit Vorschau', datei: 'anfrage-sammel', open: async (p, t, m) => {
    const { nummer } = await m()
    await thema(p, t)
    await p.goto(`/#/anfragen/${nummer}`)
    await p.getByRole('checkbox', { name: 'Alle auswählen' }).check()
    await p.getByRole('button', { name: 'Mengen, Schema, Preisstand ändern …' }).click()
    await p.locator('#sa-staffel').fill('25 100 400')
    await p.locator('#sa-hauptmenge').fill('100')
    await p.keyboard.press('Enter')
    await expect(p.getByRole('dialog').getByRole('status')).toBeVisible()
  } },
  { name: 'Preise Fremdleistungen (KA12)', datei: 'fremdleistungen', open: async (p, t) => { await thema(p, t); await p.goto('/#/fremdleistungen'); await p.getByRole('button', { name: /^Verzinken/ }).click(); await expect(p.getByText('ab 500 kg: 0,65 €')).toBeVisible() } },
  { name: 'Preis einer Fremdleistung', datei: 'fremdleistungspreis', open: async (p, t) => {
    await thema(p, t)
    await p.goto('/#/fremdleistungen')
    await p.getByRole('button', { name: /^Verzinken/ }).click()
    await p.getByRole('button', { name: 'Preis Demo Verzinkerei ändern' }).click()
    await expect(p.getByRole('dialog').getByRole('textbox', { name: 'Preis Staffel 3' })).toBeVisible()
  } },
  { name: 'Arbeitsgangfolgen (KA14)', datei: 'arbeitsgangfolgen', open: async (p, t) => { await thema(p, t); await p.goto('/#/arbeitsgangfolgen'); await p.getByRole('button', { name: /^Drehteil, verzinkt/ }).click(); await expect(p.getByRole('combobox', { name: 'Fremdleistung 0030' })).toHaveText('Verzinken') } },
  { name: 'Staffelübersicht', datei: 'anfrage-staffel', open: async (p, t, m) => { const { nummer } = await m(); await thema(p, t); await p.goto(`/#/anfragen/${nummer}/staffel`); await expect(p.getByText('Noch nicht vollständig.')).toBeVisible() } },
]
