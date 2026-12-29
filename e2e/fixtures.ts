import { test as base, expect, request as playwrightRequest, type APIRequestContext, type Locator, type Page, type TestInfo } from '@playwright/test'
import { authDatei, type Rollenname } from './anmeldung-zustand'
import { BASE_URL } from '../playwright.shared'

// Gemeinsames Fixture: jeder Test scheitert bei Konsolenfehlern oder unbehandelten Seitenfehlern.
// Erwartete Meldungen (z. B. der 400 einer absichtlich ungültigen Eingabe) per test.use({ expectedConsoleErrors: [/…/] }).
// Angemeldet als Demobenutzer der Rolle (Standard admin, sonst test.use({ rolle: 'vertrieb' })); `request` sendet
// dieselbe Sitzung und den CSRF-Kopf X-TW-Anfrage wie die Oberfläche.
export const test = base.extend<{ consoleGuard: void; expectedConsoleErrors: RegExp[]; rolle: Rollenname }>({
  rolle: ['admin', { option: true }],
  storageState: async ({ rolle }, use) => { await use(authDatei(rolle)) },
  request: async ({ playwright, baseURL, storageState }, use) => {
    const ctx = await playwright.request.newContext({ baseURL, storageState, extraHTTPHeaders: { 'X-TW-Anfrage': '1' } })
    await use(ctx)
    await ctx.dispose()
  },
  expectedConsoleErrors: [[], { option: true }],
  consoleGuard: [
    async ({ page, expectedConsoleErrors }, use) => {
      const errors: string[] = []
      // Die Meldung zu einer gescheiterten Anfrage nennt die Adresse nicht im Text; ohne sie ist ein seltener 404 nicht zu finden.
      page.on('console', (m) => { if (m.type() === 'error') errors.push(`console: ${m.text()}${m.location().url ? ` (${m.location().url})` : ''}`) })
      page.on('pageerror', (e) => errors.push(`pageerror: ${e.message}`))
      // Das Protokoll liest kurz nach jedem Sichern nach, die Dokumente eines Objekts beim Zurückkehren auf die Seite. Räumt der Test das Objekt in diesem Augenblick weg, antwortet es mit 404. Das zählt
      // nicht, wenn derselbe Weg in diesem Test schon geantwortet hat; ein Protokoll, das es gar nicht gibt, fällt weiter auf.
      const weg = (url: string) => (/^[^?]*\/aenderungen(?=\?|$)|^[^?]*\/api\/dms\/dokumente\?.*$/.exec(url)?.[0] ?? '').replace(/[0-9a-f]{8}-[0-9a-f-]{27}/g, '{id}')
      const gelesen = new Set<string>()
      page.on('response', (r) => { if (r.ok()) gelesen.add(weg(r.url())) })
      const weggeraeumt = (e: string) => {
        const url = /status of 404 .* \((\S+)\)$/.exec(e)?.[1]
        return url !== undefined && weg(url) !== '' && gelesen.has(weg(url))
      }
      await use()
      expect(errors.filter((e) => !weggeraeumt(e) && !expectedConsoleErrors.some((re) => re.test(e))), 'Konsolenfehler oder Seitenfehler').toEqual([])
    },
    { auto: true },
  ],
})
export { expect }

/** Vorbereiten und Aufräumen mit der Administrator-Sitzung, wenn die Rolle des Tests das nicht darf. */
export async function alsAdmin<T>(f: (admin: APIRequestContext) => Promise<T>): Promise<T> {
  const admin = await playwrightRequest.newContext({ baseURL: BASE_URL, storageState: authDatei('admin'), extraHTTPHeaders: { 'X-TW-Anfrage': '1' } })
  try {
    return await f(admin)
  } finally {
    await admin.dispose()
  }
}

/** Zeilen einer seitenweisen Liste (Artikel, Vorartikel, Chargen, Kalkulationen) über die Schnittstelle. */
export async function listenzeilen<T>(request: APIRequestContext, url: string): Promise<T[]> {
  return ((await (await request.get(url)).json()) as { zeilen: T[] }).zeilen
}

export async function openLaunchpad(page: Page, theme: 'light' | 'dark' = 'light') {
  await page.addInitScript((t) => { if (!window.localStorage.getItem('tw-erp.theme')) window.localStorage.setItem('tw-erp.theme', t) }, theme)
  await page.goto('/#/')
  await expect(page.getByRole('heading', { level: 1, name: 'Startseite' })).toBeVisible()
  await expect(page.getByRole('heading', { level: 2, name: 'Alle Funktionen' })).toBeVisible()
}

/** Zeile im Verzeichnis „Alle Funktionen“, auch unter zugeklapptem „Einrichten“: `toHaveCount(0)` heißt, dass es sie wirklich nicht gibt. */
export const funktion = (page: Page, tcode: string): Locator => page.locator(`.tw-verz .tw-fn-link:has(.tw-fn-code:text-is("${tcode}"))`)

/** Funktion über das Verzeichnis öffnen; „Einrichten“ ihrer Gruppe klappt vorher auf. */
export async function oeffneFunktion(page: Page, tcode: string) {
  const zeile = funktion(page, tcode)
  await expect(zeile).toHaveCount(1)
  if (!(await zeile.isVisible())) await page.locator('.tw-verz details').filter({ has: page.locator(`.tw-fn-code:text-is("${tcode}")`) }).locator('summary').click()
  await zeile.click()
}

/** Wert (oder sichtbaren Text) in einer Auswahlliste wählen: öffnen, Eintrag anklicken. Ersetzt selectOption der nativen Auswahl. */
export async function waehle(feld: Locator, wert: string | { text: string }) {
  await feld.click()
  // Lädt die Seite ihre Auswahl noch, steht die Liste erst mit den Einträgen da (vorher kein aria-controls).
  await expect(feld).toHaveAttribute('aria-expanded', 'true')
  const liste = feld.page().locator(`[id="${await feld.getAttribute('aria-controls')}"]`)
  await (typeof wert === 'string' ? liste.locator(`[role="option"][data-wert="${wert}"]`) : liste.getByRole('option', { name: wert.text, exact: true })).click()
  await expect(feld).toHaveAttribute('aria-expanded', 'false')
}

/** MM01, Schritt 1: Kachel der Artikelart und Vorlage wählen (eine einzige Vorlage wählt sich mit der Art). */
export async function waehleVorlage(page: Page, art: string, vorlage: string) {
  await page.locator(`[data-art="${art}"]`).click()
  const knopf = page.locator(`[data-vorlage="${vorlage}"]`)
  if ((await knopf.getAttribute('aria-pressed')) !== 'true') await knopf.click()
  await expect(knopf).toHaveAttribute('aria-pressed', 'true')
}

/** Geführte Anlage: Strg+Enter, danach steht der genannte Schritt offen. */
export async function weiter(page: Page, schritt: 'Werkstoff' | 'Angaben' | 'Zusammenfassung') {
  await page.keyboard.press('Control+Enter')
  await expect(page.locator('.tw-schritte [aria-current="step"]')).toContainText(schritt)
}

/** Schritt 2: Werkstoff über Nummer oder Kurznamen suchen und mit Enter wählen. */
export async function waehleWerkstoff(page: Page, eingabe: string) {
  await page.locator('#aa-werkstoffsuche').fill(eingabe)
  await page.locator('#aa-werkstoffsuche').press('Enter')
  await expect(page.locator('#aa-werkstoff-aendern')).toBeVisible()
}

/** MM01 bis zu den Angaben: Art, Vorlage und – falls gefragt – Werkstoff, Sorte und Farbe. */
export async function bisAngaben(page: Page, art: string, vorlage: string, werkstoff?: string, sorte?: string) {
  await waehleVorlage(page, art, vorlage)
  if (werkstoff !== undefined) {
    await weiter(page, 'Werkstoff')
    if (werkstoff) await waehleWerkstoff(page, werkstoff)
    if (sorte) await waehle(page.locator('#mm-sorte'), sorte)
  }
  await weiter(page, 'Angaben')
}

/**
 * MM05 mit einer bekannten Demozeichnung (Vorartikel 50000005, ohnehin der jüngste) und anderen Angaben: zeigt die Abweichungen.
 * Ändert nur den Zeitpunkt der letzten Anfrage.
 */
export async function openAbweichung(page: Page) {
  await page.goto('/#/vorartikel')
  await expect(page.getByRole('link', { name: '50000005', exact: true })).toBeVisible()
  await page.getByRole('button', { name: /^Vorartikel erfassen/ }).click()
  await page.locator('#ve-kunde').fill('Demokunde 10002')
  await page.locator('#ve-zeichnungsnummer').fill('hp 0815')
  await page.locator('#ve-index').fill('B')
  await waehle(page.locator('#ve-vorlage'), 'drehteil')
  await page.locator('#ve-bezeichnung').fill('Halteplatte AlMgSi1 120 × 80 × 15')
  await page.locator('#ve-kundenSachnummer').fill('4500-23')
  await page.locator('#ve-werkstoff').fill('C45 (1.0503)')
  await page.keyboard.press('Control+s')
  await expect(page.getByRole('table', { name: 'Anfrage weicht von Artikel 50000005 ab' })).toBeVisible()
}

/** Artikel per API anlegen; die Nummer vergibt das System. */
export async function artikelPerApi(request: APIRequestContext, daten: Record<string, unknown>): Promise<string> {
  const res = await request.post('/api/material/artikel', { data: { basiseinheit: 'STK', version: 0, ...daten } })
  expect(res.status(), await res.text()).toBe(201)
  return ((await res.json()) as { nummer: string }).nummer
}

/**
 * Artikel zur Nummer wegräumen (nach dem Test), falls vorhanden: löschen, und wo der Löschschutz greift (freigegeben, erneut
 * angefragt), archivieren. Archivierte sind überall ausgeblendet, bis der Demomandant zurückgesetzt wird.
 */
export async function artikelLoeschen(request: APIRequestContext, nummer: string) {
  const [a] = await listenzeilen<{ id: string; version: number }>(request, `/api/material/artikel?nummer=${encodeURIComponent(nummer)}`)
  if (a && (await request.delete(`/api/material/artikel/${a.id}`)).status() === 409) await request.post('/api/material/vorartikel/archivieren', { data: { artikel: [{ id: a.id, version: a.version }] } })
}

/** Befehl aus einem Menüknopf ausführen („Element hinzufügen“). */
export async function waehleMenue(bereich: Page | Locator, knopf: string, wert: string) {
  await bereich.getByRole('button', { name: knopf }).click()
  await bereich.getByRole('menu', { name: knopf }).locator(`[data-wert="${wert}"]`).click()
}

/** Eigene Rückfrage (statt confirm) mit dem genannten Knopf bestätigen. */
export async function bestaetige(page: Page, titel: string | RegExp, knopf = 'Löschen') {
  const frage = page.getByRole('alertdialog', { name: titel })
  await expect(frage.getByRole('button', { name: 'Abbrechen' })).toBeFocused()
  await frage.getByRole('button', { name: knopf, exact: true }).click()
  await expect(frage).toBeHidden()
}

export async function openKalkulation(page: Page, theme: 'light' | 'dark' = 'light') {
  await page.addInitScript((t) => { if (!window.localStorage.getItem('tw-erp.theme')) window.localStorage.setItem('tw-erp.theme', t) }, theme)
  // KA01 mit dem Beispielteil als Vorlage (ohne Datenbank rechenbar).
  await page.goto('/#/kalkulation/beispiel')
  await expect(verkaufspreis(page)).toContainText('25,03 €')
  await expect(page.getByRole('table', { name: 'Staffelpreise' }).getByRole('row')).toHaveCount(6)
}

/**
 * Anmeldeseite unabhängig vom Host-Zustand: /api/system (normal, eingerichtet) und /api/system/ich (401) vorgetäuscht,
 * damit sie auch im Gast-Modus ohne Datenbank und mit nicht eingerichteter Datenbank gleich aussieht.
 */
export async function openAnmeldung(page: Page, theme: 'light' | 'dark' = 'light', system: Record<string, unknown> = {}) {
  await page.addInitScript((t) => { if (!window.localStorage.getItem('tw-erp.theme')) window.localStorage.setItem('tw-erp.theme', t) }, theme)
  await page.route('**/api/system', (r) => r.fulfill({ json: { produkt: 'TW-ERP', version: '0.1.0', anmeldung: 'normal', einrichtungNoetig: false, ...system } }))
  await page.route('**/api/system/ich', (r) => r.fulfill({ status: 401, contentType: 'application/problem+json', body: JSON.stringify({ title: 'Nicht angemeldet', status: 401, detail: 'Bitte anmelden.' }) }))
  await page.goto('/#/')
  await expect(page.getByRole('heading', { name: 'Anmelden' })).toBeVisible()
}
export const ANONYM = { cookies: [], origins: [] }

/** /api/system einer Dev-Installation mit eingetragener Prod-Partnerumgebung (Umgebungswahl der Anmeldung). */
export const DEV_MIT_PARTNER = {
  version: '2026.12.1',
  umgebung: 'dev',
  umgebungName: 'DEV',
  partner: { kennung: 'prod', name: 'PROD', adresse: 'http://twerp.localhost:5100/' },
}

/** Kennzahl „Verkaufspreis je Stück“ bzw. „je 100 Stk“ (Belegwert je Preiseinheit). */
export const verkaufspreis = (page: Page) => page.getByRole('group', { name: /^Verkaufspreis je / })
export const losgroesse = (page: Page) => page.getByRole('textbox', { name: 'Losgröße' })
export const tcodeFeld = (page: Page) => page.getByRole('combobox', { name: 'Transaktionscode' })

/** Euro-Betrag aus "1.234,56 €" lesen. */
export function euro(text: string): number {
  return Number(text.replace(/[^\d,-]/g, '').replace(',', '.'))
}

// ---------- Ressourcen (braucht die Datenbank; ohne Verbindung antwortet die API 503) ----------

export const FP = '/api/ressourcen'

/** true, wenn der Host mit Datenbank läuft. Ohne Datenbank (z. B. CI ohne Postgres-Dienst) werden die Tests übersprungen. */
export async function mitDatenbank(request: APIRequestContext): Promise<boolean> {
  return (await request.get(`${FP}/gruppen`)).status() !== 503
}
export const OHNE_DB = 'Host ohne Datenbank (ConnectionStrings:TwErp fehlt) – Arbeitsplatz-Tests übersprungen'

export async function openArbeitsplaetze(page: Page, theme: 'light' | 'dark' = 'light') {
  await page.addInitScript((t) => { if (!window.localStorage.getItem('tw-erp.theme')) window.localStorage.setItem('tw-erp.theme', t) }, theme)
  await page.goto('/#/arbeitsplaetze')
  await expect(page.getByRole('link', { name: '3101' })).toBeVisible()
}

export async function openArbeitsplatz(page: Page, nummer: string, theme: 'light' | 'dark' = 'light') {
  await page.addInitScript((t) => { if (!window.localStorage.getItem('tw-erp.theme')) window.localStorage.setItem('tw-erp.theme', t) }, theme)
  await page.goto(`/#/arbeitsplaetze/${nummer}`)
  await expect(page.getByRole('heading', { level: 1, name: new RegExp(`^${nummer} `) })).toBeVisible()
  await expect(page.getByRole('table', { name: 'Kapazitätsvorschau' })).toBeVisible()
}

/** Eindeutige Nummer je Test (parallele Worker, wiederholte Läufe). */
export function testnummer(info: TestInfo): string {
  return `E${Date.now().toString(36).slice(-5)}${info.workerIndex}${info.retry}`.toUpperCase()
}

/** Legt per API einen Arbeitsplatz in Gruppe BLE mit 2-Schicht an. */
export async function arbeitsplatzPerApi(request: APIRequestContext, nummer: string) {
  const gruppen = (await (await request.get(`${FP}/gruppen`)).json()) as { id: string; nummer: string }[]
  const modelle = (await (await request.get(`${FP}/schichtmodelle`)).json()) as { id: string; name: string }[]
  const res = await request.post(`${FP}/arbeitsplaetze`, {
    data: {
      nummer, bezeichnung: `E2E ${nummer}`, gruppeId: gruppen.find((g) => g.nummer === 'BLE')?.id, kostenstelle: '3200',
      maschinenstundensatzEuro: 58, lohnstundensatzEuro: 37, plaetze: 1, nutzungsgradProzent: 80,
      schichtmodellId: modelle.find((m) => m.name === '2-Schicht Mo–Fr')?.id, gesperrt: false, version: 0,
    },
  })
  expect(res.status()).toBe(201)
  return (await res.json()) as Record<string, unknown> & { id: string; version: number }
}

/** Arbeitsplatz zur Nummer löschen (Aufräumen nach dem Test), falls vorhanden. */
export async function arbeitsplatzLoeschen(request: APIRequestContext, nummer: string) {
  const [a] = (await (await request.get(`${FP}/arbeitsplaetze?nummer=${encodeURIComponent(nummer)}`)).json()) as { id: string }[]
  if (a) await request.delete(`${FP}/arbeitsplaetze/${a.id}`)
}

// ---------- Gespeicherte Kalkulationen (KA01/KA02/KA03, brauchen die Datenbank) ----------

export const KA = '/api/kalkulation'
/** Die Demokalkulationen haben die kleinsten Nummern und stehen so immer auf der ersten Seite. */
export const KA_ALTE_ZUERST = `${KA}?sortierung=nummer`

export async function openKalkulationen(page: Page, theme: 'light' | 'dark' = 'light') {
  await page.addInitScript((t) => { if (!window.localStorage.getItem('tw-erp.theme')) window.localStorage.setItem('tw-erp.theme', t) }, theme)
  await page.goto('/#/kalkulationen')
  await expect(page.getByRole('table', { name: 'Kalkulationsliste' }).getByRole('row', { name: /Konsole 3 mm/ })).toBeVisible()
}

/** KA01: bewusst ohne Artikel kalkulieren (Tests, die kein Zeichnungsteil brauchen). */
export const ohneArtikel = (page: Page) => page.getByRole('checkbox', { name: 'Ohne Artikel' }).check()

/** Zeichnungsteil als Vorartikel über die Schnittstelle; `kennung` macht die Zeichnung eindeutig. */
export async function vorartikelPerApi(request: APIRequestContext, kennung: string, daten: Record<string, unknown> = {}): Promise<string> {
  const r = await request.post('/api/material/vorartikel', { data: { kunde: `Demokunde ${kennung}`, zeichnungsnummer: `ZN-${kennung}`, index: 'A', bezeichnung: 'E2E Teil', vorlage: 'fraesteil', werkstoff: 'PE1000', ...daten }, headers: { 'X-TW-Anfrage': '1' } })
  expect(r.status(), await r.text()).toBe(201)
  return ((await r.json()) as { artikel: string }).artikel
}

/** Heutigen Materialpreis je kg eines Werkstoffs setzen (als Kalkulator oder Administrator, VK16); null löscht alle seine Preise. */
export async function materialpreis(request: APIRequestContext, werkstoff: string, preis: number | null) {
  const url = '/api/preise/einsatz'
  const lies = async (stand = '') => (await listenzeilen<{ id: string; werkstoff: string | null; form: string | null; stand: string; preis: number; version: number }>(request, `${url}?suche=${encodeURIComponent(werkstoff)}${stand}`)).filter((x) => x.werkstoff === werkstoff)
  const alle = await lies()
  if (preis === null) {
    // Abgelöste zuerst, sonst gälten sie wieder.
    for (const x of [...await lies('&stand=Abgeloest'), ...alle]) expect((await request.delete(`${url}/${x.id}?version=${x.version}`)).status()).toBe(204)
    return
  }
  const z = alle.find((x) => x.form === null && x.stand === 'Gueltig')
  if (z?.preis === preis) return
  const r = z ? await request.put(`${url}/${z.id}`, { data: { preis, einheit: 'KG', version: z.version } }) : await request.post(url, { data: { werkstoff, preis } })
  expect(r.ok(), await r.text()).toBe(true)
}

/** Nummer der Demo-Kalkulation „Konsole 3 mm“. */
export async function demoKalkulation(request: APIRequestContext): Promise<number> {
  const liste = await listenzeilen<{ nummer: number; bezeichnung: string }>(request, KA_ALTE_ZUERST)
  const demo = liste.find((k) => k.bezeichnung.startsWith('Konsole 3 mm'))
  expect(demo).toBeTruthy()
  return demo?.nummer ?? 0
}

export async function openKalkulationBearbeiten(page: Page, nummer: number, theme: 'light' | 'dark' = 'light') {
  await page.addInitScript((t) => { if (!window.localStorage.getItem('tw-erp.theme')) window.localStorage.setItem('tw-erp.theme', t) }, theme)
  await page.goto(`/#/kalkulationen/${nummer}`)
  await expect(page.getByRole('heading', { level: 1, name: new RegExp(`^${nummer} `) })).toBeVisible()
  await expect(verkaufspreis(page)).not.toContainText('–')
}

/** Nummer der Demo-Welle (Kalkulation mit Detailkalkulation am Arbeitsgang 0010). */
export async function demoWelle(request: APIRequestContext): Promise<number> {
  const liste = await listenzeilen<{ nummer: number; bezeichnung: string }>(request, KA_ALTE_ZUERST)
  const welle = liste.find((k) => k.bezeichnung.startsWith('Welle Ø40'))
  expect(welle).toBeTruthy()
  return welle?.nummer ?? 0
}

/** Detaildialog des Arbeitsgangs öffnen (Schaltfläche „Detail“) und warten, bis te gerechnet ist. */
export async function openDetail(page: Page, ag: string) {
  await page.getByRole('button', { name: new RegExp(`Detail\\s*Arbeitsgang ${ag}$`) }).click()
  const dialog = page.getByRole('dialog', { name: new RegExp(`^Detailkalkulation Arbeitsgang ${ag}`) })
  await expect(dialog).toBeVisible()
  return dialog
}

/** Werkstoffgruppe und Schneidstoff im Kopf wählen (beides ist Pflicht und nie vorbelegt). */
export async function drehkopf(dialog: Locator, gruppe = 'P2', schneidstoff = 'HM') {
  await waehle(dialog.getByRole('combobox', { name: 'Werkstoffgruppe' }), gruppe)
  await waehle(dialog.getByRole('combobox', { name: 'Schneidstoff' }), schneidstoff)
}

/** Neues Drehdetail an einem Arbeitsgang ohne Arbeitsplatz: erst die Technologie, dann der Kopf. */
export async function neuesDrehdetail(page: Page, ag: string) {
  await page.getByRole('combobox', { name: `Arbeitsplatz ${ag}` }).fill('')
  const dialog = await openDetail(page, ag)
  await dialog.getByRole('group', { name: 'Technologie' }).getByRole('button', { name: 'Drehen' }).click()
  await drehkopf(dialog)
  return dialog
}

/** Neues Fräsdetail ohne Arbeitsplatz: Aluminium, Hartmetall, Rohteil 200 × 80 × 15 im Schraubstock. */
export async function neuesFraesdetail(page: Page, ag: string) {
  await page.getByRole('combobox', { name: `Arbeitsplatz ${ag}` }).fill('')
  const dialog = await openDetail(page, ag)
  await dialog.getByRole('group', { name: 'Technologie' }).getByRole('button', { name: 'Fräsen' }).click()
  await drehkopf(dialog, 'N1')
  for (const [name, wert] of [['Rohteil L', '200'], ['Rohteil B', '80'], ['Rohteil H', '15']] as const) await dialog.getByRole('textbox', { name }).fill(wert)
  await waehle(dialog.getByRole('combobox', { name: 'Spannmittel' }), 'SB')
  return dialog
}

/** Kalkulation zur Nummer löschen (Aufräumen nach dem Test), falls vorhanden. */
export async function kalkulationLoeschen(request: APIRequestContext, nummer: number) {
  const [k] = await listenzeilen<{ id: string }>(request, `${KA}?nummer=${nummer}`)
  if (k) await request.delete(`${KA}/${k.id}`)
}
