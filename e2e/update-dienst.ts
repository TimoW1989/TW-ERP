import { readFileSync } from 'node:fs'
import { expect, type Page, type Route } from '@playwright/test'

// Simulierter Betriebsdienst für die Oberfläche: spielt /api/system/update samt Neustart des Hosts nach. Der E2E-Host ist keine
// eingerichtete Installation, und ein echter Hinweis beträfe alle gleichzeitig laufenden Tests. Den echten Weg über die Dateien
// prüfen BetriebsdienstTests (Dienst) und UpdateDatenbankTests (Host).

/** Status und Felder der echten Antworten; dass der Host so antwortet, prüft UpdateDatenbankTests mit derselben Datei. */
const ANTWORTEN = JSON.parse(readFileSync('tests/updateantworten.json', 'utf8')) as { name: string; status: number; felder: string[] | null }[]
const antworteWie = (r: Route, name: string, inhalt?: object | null) => {
  const wie = ANTWORTEN.find((a) => a.name === name)
  if (!wie) throw new Error(`Antwort ${name} fehlt in tests/updateantworten.json`)
  expect(inhalt ? Object.keys(inhalt).sort() : null, `Felder der Antwort „${name}“`).toEqual(wie.felder?.toSorted() ?? null)
  return r.fulfill(inhalt ? { status: wie.status, json: inhalt } : { status: wie.status })
}

const ALT = '2026.12.14'
const NEU = '2026.12.15'
const MIN = 60_000

type Lauf = { id: string; von: string; auf: string; benutzer: string; angelegtAm: string; faelligAm: string; status: string; schritt: string | null; beendetAm: string | null; grund: string | null }

export interface Dienstoptionen { umgebung?: 'prod' | 'dev'; inDevGelaufen?: boolean; dienst?: 'bereit' | 'fehlt' | 'antwortetNicht'; ohneInternet?: boolean; jetzt?: string }

export class Updatedienst {
  version = ALT
  /** Host antwortet (false = Neustart). */
  erreichbar = true
  lauf: Lauf | null = null
  protokoll: Lauf[] = []
  einstellungen = { taeglichPruefen: true, vorlaufMinuten: 5 }
  startanfragen: unknown[] = []
  /** Wie unter Windows: ohne Auskunft. */
  sicherung: { zuletzt: string | null; warnung: string | null } | null = null
  /** Nur mit öffentlichem Zertifikat. */
  zertifikat: { gueltigBis: string; warnung: string | null } | null = null
  private geprueft = 0
  private readonly o: Required<Omit<Dienstoptionen, 'jetzt'>> & { jetzt?: string }

  constructor(o: Dienstoptionen = {}) {
    this.o = { umgebung: 'dev', inDevGelaufen: false, dienst: 'bereit', ohneInternet: false, ...o }
  }

  private jetzt() { return this.o.jetzt ?? new Date().toISOString() }

  async einrichten(page: Page) {
    const { umgebung } = this.o
    await page.route('**/api/system', async (r) => {
      if (!this.erreichbar) return r.abort('connectionrefused')
      return r.fulfill({ json: { produkt: 'TW-ERP', version: this.version, umgebung, umgebungName: umgebung.toUpperCase(), partner: null, anmeldung: 'normal', einrichtungNoetig: false } })
    })
    // Demo-Administrator zum Systemverwalter machen (nur für die Anzeige; der Server prüft selbst).
    await page.route('**/api/system/ich', async (r) => {
      const res = await r.fetch()
      const ich = (await res.json()) as { benutzer: Record<string, unknown>; berechtigungen: string[] }
      return r.fulfill({ response: res, json: { ...ich, benutzer: { ...ich.benutzer, systemverwalter: true }, berechtigungen: [...new Set([...ich.berechtigungen, 'system.update.ausfuehren'])] } })
    })
    await page.route('**/api/system/update**', (r) => this.antworte(r))
    await page.route('**/api/system/update/**', (r) => this.antworte(r))
  }

  private async antworte(r: Route) {
    if (!this.erreichbar) return r.abort('connectionrefused')
    const pfad = new URL(r.request().url()).pathname.replace('/api/system/update', '')
    const methode = r.request().method()
    if (methode === 'GET' && pfad === '/hinweis') {
      const l = this.lauf
      return antworteWie(r, 'hinweis', { jetzt: this.jetzt(), version: this.version, lauf: l && { status: l.status, auf: l.auf, faelligAm: l.faelligAm, schritt: l.schritt }, sicherung: this.sicherung?.warnung && !l ? this.sicherung : null, zertifikat: this.zertifikat?.warnung && !l ? this.zertifikat : null })
    }
    if (methode === 'GET') return antworteWie(r, 'seite', this.seite())
    expect(r.request().headers()['x-tw-anfrage']).toBe('1')
    if (pfad === '/pruefen') { this.geprueft++; return antworteWie(r, 'pruefen') }
    if (pfad === '/abbrechen') { this.beende('abgebrochen', 'Abgebrochen von chef.'); return antworteWie(r, 'abbrechen') }
    if (pfad === '/einstellungen') { this.einstellungen = r.request().postDataJSON() as typeof this.einstellungen; return antworteWie(r, 'einstellungen') }
    const e = r.request().postDataJSON() as { version: string; vorlaufMinuten: number; passwort: string }
    this.startanfragen.push(e)
    if (e.passwort !== 'richtig') return r.fulfill({ status: 400, contentType: 'application/problem+json', body: JSON.stringify({ title: 'Update nicht gestartet', status: 400, errors: { passwort: ['Passwort falsch, oder das Konto ist nach mehreren Fehlversuchen gesperrt.'] } }) })
    this.plane(e.vorlaufMinuten)
    return antworteWie(r, 'starten', this.lauf)
  }

  plane(minuten: number) {
    const jetzt = Date.parse(this.jetzt())
    this.lauf = { id: 'l1', von: this.version, auf: NEU, benutzer: 'chef', angelegtAm: this.jetzt(), faelligAm: new Date(jetzt + minuten * MIN).toISOString(), status: 'geplant', schritt: null, beendetAm: null, grund: null }
  }

  /** Die feste Uhr des Dienstes vorstellen. */
  vergeht(sekunden: number) { this.o.jetzt = new Date(Date.parse(this.jetzt()) + sekunden * 1000).toISOString() }

  schritt(schritt: string) { this.lauf = { ...this.lauf!, status: 'beauftragt', schritt } }

  beende(status: string, grund: string | null = null) {
    this.protokoll = [{ ...this.lauf!, status, grund, beendetAm: this.jetzt() }, ...this.protokoll]
    if (status === 'erfolgreich') this.version = this.lauf!.auf
    this.lauf = null
  }

  private seite() {
    const { umgebung, inDevGelaufen, dienst, ohneInternet } = this.o
    const da = dienst !== 'fehlt'
    const zeit = this.geprueft ? this.jetzt() : '2026-12-22T17:30:00Z'
    return {
      jetzt: this.jetzt(), umgebung, installiert: this.version, dienst, dienstversion: da ? ALT : null, stoerung: null, startsperre: null,
      einrichtungsbefehl: da ? null : `& "C:\\TW-ERP\\${umgebung}\\aktuell\\twerp-betrieb.exe" einrichten --umgebung ${umgebung}`,
      umgebungen: da ? [{ kennung: 'dev', aktiv: umgebung === 'dev' ? this.version : inDevGelaufen ? NEU : ALT, vorher: '2026.12.13' }, { kennung: 'prod', aktiv: umgebung === 'prod' ? this.version : ALT, vorher: '2026.12.13' }] : [],
      geprueft: da ? '2026-12-22T17:30:00Z' : null, pruefversuch: da ? zeit : null, prueffehler: ohneInternet ? 'Keine Verbindung zur Bezugsquelle. Internetverbindung, Proxy und Firewall dieses Rechners prüfen.' : null,
      versionen: da && this.version !== NEU ? [
        { version: NEU, datum: '2026-12-22T17:00:00Z', kandidat: true, aenderungen: ['Update über die Oberfläche', 'Vorartikel: Abweichungen, Sperrgrund, Berichtigen'],
          sperrgrund: umgebung === 'prod' && !inDevGelaufen ? `Version ${NEU} lief auf diesem Rechner noch nicht erfolgreich in der Entwicklungsumgebung. Erst dort einspielen und prüfen, dann hier.` : null },
      ] : [],
      lauf: this.lauf, protokoll: this.protokoll, ...this.einstellungen, sicherung: this.sicherung, zertifikat: this.zertifikat,
    }
  }
}

export async function openUpdate(page: Page, dienst: Updatedienst, theme: 'light' | 'dark' = 'light') {
  await page.addInitScript((t) => window.localStorage.setItem('tw-erp.theme', t), theme)
  await dienst.einrichten(page)
  await page.goto('/#/update')
  await expect(page.getByRole('heading', { level: 1, name: 'Update' })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Versionen' })).toBeVisible()
}

/** Update starten über den Dialog. */
export async function starteUpdate(page: Page, vorlauf: string, passwort: string) {
  await page.getByRole('button', { name: `${NEU} einspielen …` }).click()
  const dialog = page.getByRole('alertdialog')
  await dialog.getByLabel(/^Vorlauf/).fill(vorlauf)
  await dialog.getByLabel(/^Ihr Passwort/).fill(passwort)
  await dialog.getByRole('button', { name: 'Update starten' }).click()
  return dialog
}

/** Feste Zeit für Bilder und Barrierefreiheit. */
const FEST = '2026-12-22T18:00:00.000Z'

/** Ansichten der Seite für axe und die Bilder; jede steht still. */
export const UPDATEANSICHTEN: { name: string; titel: string; open: (page: Page, theme: 'light' | 'dark') => Promise<void> }[] = [
  { name: 'verfuegbar', titel: 'neue Version, letztes Update gescheitert', open: async (page, theme) => {
    const dienst = new Updatedienst({ jetzt: FEST })
    dienst.plane(0)
    dienst.beende('rueckfall', 'Health-Check nach 60 s nicht grün')
    await openUpdate(page, dienst, theme)
    await page.getByText('2 Änderungen').click()
  } },
  { name: 'vorlauf', titel: 'Vorlauf mit Hinweis', open: async (page, theme) => {
    const dienst = new Updatedienst({ jetzt: FEST })
    dienst.plane(5)
    // Genau auf der Minutengrenze entschieden Millisekunden zwischen „5“ und „6 Minuten“.
    dienst.vergeht(10)
    await openUpdate(page, dienst, theme)
    await expect(page.getByText('Update in 5 Minuten, bitte sichern.')).toBeVisible()
  } },
  { name: 'start', titel: 'Start mit Passwort, Fehler am Feld', open: async (page, theme) => {
    await openUpdate(page, new Updatedienst({ jetzt: FEST }), theme)
    await page.getByRole('button', { name: `${NEU} einspielen …` }).click()
    await page.getByRole('alertdialog').getByRole('button', { name: 'Update starten' }).click()
    await expect(page.getByText('Passwort angeben.')).toBeVisible()
  } },
  { name: 'laeuft', titel: 'Sperre während des Updates', open: async (page, theme) => {
    const dienst = new Updatedienst({ jetzt: FEST })
    dienst.plane(0)
    dienst.schritt('migrieren')
    await openUpdate(page, dienst, theme)
    await expect(page.getByRole('dialog', { name: 'TW-ERP wird aktualisiert' })).toBeVisible()
  } },
  { name: 'prod-gesperrt', titel: 'Prod gesperrt, ohne Internet', open: async (page, theme) => {
    await openUpdate(page, new Updatedienst({ jetzt: FEST, umgebung: 'prod', ohneInternet: true }), theme)
    await expect(page.getByText(/^Gesperrt:/)).toBeVisible()
  } },
  { name: 'einrichtung', titel: 'einmalige Einrichtung', open: async (page, theme) => {
    await openUpdate(page, new Updatedienst({ jetzt: FEST, umgebung: 'prod', dienst: 'fehlt' }), theme)
    await expect(page.getByLabel('Einrichtungsbefehl')).toBeVisible()
  } },
]

/** Warnungen zur nächtlichen Sicherung und zum Zertifikat, nur für axe: dieselben Bausteine wie in den Bildern oben. */
export const SICHERUNGSANSICHT: (typeof UPDATEANSICHTEN)[number] = {
  name: 'sicherung', titel: 'Update (SPAM): nächtliche Sicherung ausgefallen, Zertifikat läuft ab', open: async (page, theme) => {
    const dienst = new Updatedienst({ jetzt: FEST, umgebung: 'prod' })
    dienst.sicherung = { zuletzt: '2026-12-20T00:10:00Z', warnung: 'zuAlt' }
    dienst.zertifikat = { gueltigBis: '2027-01-02T08:00:00Z', warnung: 'ueberfaellig' }
    await openUpdate(page, dienst, theme)
    await expect(page.getByText('Die nächtliche Sicherung ist ausgefallen.')).toBeVisible()
    await expect(page.getByText('Das Zertifikat läuft bald ab.')).toBeVisible()
  },
}
