import { expect, type Page } from '@playwright/test'
import { waehle } from './fixtures'
import { festeRueckfragen } from './rueckfragen-ansichten'

// Aufträge für E2E, axe und Visual. Die Ansichten nutzen die Demoaufträge 3000001 bis 3000003 und sichern nichts. Die Demodaten hängen am heutigen Tag, die Bilder nicht:
// Uhr und Tage kommen fest aus der Antwort.
export const VO = '/api/auftrag/auftraege'
type Thema = 'light' | 'dark'
type Json = Record<string, unknown>
interface Einteilung extends Json { bestaetigterTermin: string | null }
interface Rahmen extends Json { abrufe: Json[] }
interface Antwort extends Json { rahmen: Rahmen | null; abruf: Json | null; positionen: (Json & { einteilung: Einteilung | null; einteilungen: Einteilung[] })[]; bestaetigungen: Json[] }

const TAG = '2027-01-12'
const festerTermin = (t: Einteilung): Einteilung => ({ ...t, wunschtermin: '2027-02-16', fruehester: '2027-02-02', vorschlag: '2027-02-16', bestaetigterTermin: t.bestaetigterTermin && '2027-02-16', hinweis: null })
export const LAUFZEIT = { von: '2026-11-10', bis: '2027-11-10' }
const fest = (a: Antwort): Antwort => ({
  ...a, freigabeAm: a.freigabeAm && `${TAG}T08:00:00Z`, abruf: a.abruf && { ...a.abruf, ...LAUFZEIT }, rahmen: a.rahmen && { ...a.rahmen, ...LAUFZEIT, verlaengern: '2028-11-10', abrufe: a.rahmen.abrufe.map((x) => ({ ...x, eingang: '2026-11-30', wunschtermin: '2026-12-18', termin: '2026-12-18' })) },
  bestelldatum: TAG, eingang: TAG, geaendertAm: `${TAG}T08:00:00Z`, bestaetigungen: a.bestaetigungen.map((b) => ({ ...b, datum: TAG, ausgegebenAm: `${TAG}T09:00:00Z`, versendetAm: b.versendetAm ? `${TAG}T09:30:00Z` : null })),
  positionen: a.positionen.map((p) => ({ ...p, einteilung: p.einteilung && festerTermin(p.einteilung), einteilungen: p.einteilungen.map(festerTermin) })),
})

export const RAHMENZEILE: Json = {
  rahmen: '3000004', position: 10, partner: '100001', kunde: 'Demokunde 10001', bestellnummer: 'Demo-Rahmen 77', artikel: null, index: null, zeichnungsnummer: null, bezeichnung: 'Zuschnitt PE 1000', menge: 1200, rest: 350, einheitText: 'Stk',
  laufzeitBis: LAUFZEIT.bis, status: 'Bestaetigt', halt: false,
}

export async function festeTage(p: Page, aendere: (a: Antwort) => Json = () => ({})) {
  await p.clock.setFixedTime(new Date(`${TAG}T10:00:00`))
  await festeRueckfragen(p)
  await p.route((u) => /\/api\/auftrag\/auftraege\/(\d{7}|rechnen)(\/rechnen)?$/.test(u.pathname), async (r) => {
    // Für den Server läge der feste Tag in der Zukunft; er bekommt den heutigen.
    const heute = new Date().toLocaleDateString('sv-SE', { timeZone: 'Europe/Berlin' })
    const antwort = await r.fetch({ postData: r.request().postData()?.replaceAll(TAG, heute) })
    if (!antwort.ok()) return r.fulfill({ response: antwort })
    const a = fest((await antwort.json()) as Antwort)
    return r.fulfill({ response: antwort, json: { ...a, ...aendere(a) } })
  })
  await p.route((u) => u.pathname === VO, async (r) => {
    if (r.request().method() !== 'GET') return r.fallback()
    const antwort = await r.fetch()
    const l = (await antwort.json()) as { zeilen: Json[] }
    return r.fulfill({ response: antwort, json: { ...l, zeilen: l.zeilen.map((z) => ({ ...z, laufzeitBis: z.laufzeitBis && LAUFZEIT.bis, eingang: TAG, wunschtermin: '2027-02-16', termin: z.termin && '2027-02-16', terminBis: z.termin && '2027-02-16', wunschterminBis: '2027-02-16', einzeltermine: [], geaendertAm: `${TAG}T08:00:00Z` })) } })
  })
  // Laufende Rahmen nur in VA01; am Kunden stehen sie in den Ansichten, die sie zeigen sollen.
  await p.route((u) => u.pathname === '/api/auftrag/rahmen', (r) => r.fulfill({ json: r.request().url().includes('partner=') ? [] : [RAHMENZEILE] }))
  await p.route('**/api/auftrag/terminlast', (r) => r.fulfill({ json: Array.from({ length: 12 }, (_, i) => ({ woche: 2 + i, montag: new Date(Date.UTC(2027, 0, 11 + 7 * i)).toISOString().slice(0, 10), termine: [1, 4, 7, 3, 0, 5, 2, 0, 0, 1, 0, 0][i] })) }))
}
export async function oeffneAuftrag(p: Page, t: Thema, hash: string, aendere?: (a: Antwort) => Json) {
  await festeTage(p, aendere)
  await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t)
  await p.goto(`/#/${hash}`)
}
const auftrag = async (p: Page, t: Thema, nummer: string, aendere?: (a: Antwort) => Json) => {
  await oeffneAuftrag(p, t, `auftraege/${nummer}`, aendere)
  await expect(p.getByRole('heading', { level: 1, name: new RegExp(`^Auftrag ${nummer}`) })).toBeVisible()
}
/** Zuschnitt PE 1000 in der Zeile `name`: die fünf Angaben, die am Telefon kommen. */
export async function fuelleZuschnitt(p: Page, name: string, laenge: string, breite: string, menge: string, stoff = true) {
  if (stoff) {
    for (const [feld, wert] of [['Werkstoff', 'PE1000'], ['Sorte', 'REIN'], ['Oberfläche', 'Gehobelt']] as const) await waehle(p.getByRole('combobox', { name: `${feld}, ${name}` }), wert)
    await p.getByLabel(`Dicke (mm), ${name}`).fill('20')
  }
  await p.getByLabel(`Länge (mm), ${name}`).fill(laenge)
  await p.getByLabel(`Breite (mm), ${name}`).fill(breite)
  await p.getByLabel(`Menge, ${name}`, { exact: true }).fill(menge)
}

const AM = `${TAG}T08:20:00Z`
/** Offene Änderung zum Demoauftrag: Position 10 mit anderer Menge zum alten Preis und früherem Termin. */
const antrag = (a: Antwort, teil: Json = {}): Json => {
  const erste = a.positionen[0] as Antwort['positionen'][number]
  const teile = erste.einteilungen.map((t) => ({ ...t, menge: 2, wunschtermin: '2027-02-09', bestaetigterTermin: null, vorschlag: '2027-02-09' }))
  return {
    nummer: 1, ausloeser: 'Kunde', grund: a.netto == null ? null : 'Anruf am Vormittag', von: 'Demo Vertrieb', am: AM, wartetAuf: 'Arbeitsvorbereitung', brauchtStand: true, fertigungsstand: null, standVon: null, standAm: null, storno: false,
    positionen: [{ position: { ...erste, menge: 2, einteilungen: teile, einteilung: teile[0], fundpreis: 80.1 }, neu: false, preisBleibt: true, preisfrage: true, vonHand: false, storno: null }],
    vergleich: [
      { position: 10, merkmal: 'Menge', bezeichnung: null, alt: { menge: erste.menge, einheit: erste.einheit }, neu: { menge: 2, einheit: erste.einheit } },
      { position: 10, merkmal: 'Termin', bezeichnung: null, alt: { tag: '2027-02-16' }, neu: { tag: '2027-02-09' } },
      // Wer keine Preise sieht, bekommt die Zeile nicht.
      ...(a.netto == null ? [] : [{ position: null, merkmal: 'Netto', bezeichnung: null, alt: { betrag: a.netto }, neu: { betrag: 250 } }]),
    ],
    netto: 250, freigabepflichtig: true, freigabegruende: ['Position 10: 5,67\u00A0% unter dem gefundenen Preis'], darfFreigeben: false, freigabeVon: null, freigabeAm: null, darfBestaetigen: false,
    offen: [
      { bei: 'Arbeitsvorbereitung', text: 'Die Arbeitsvorbereitung nennt den Stand der Fertigung und den Termin.', position: null, feld: 'stand', sprungziel: null },
      { bei: 'Freigabe', text: 'Die Preise überschreiten die Grenzen; eine zweite Person muss freigeben.', position: null, feld: 'freigabe', sprungziel: null },
    ],
    hinweise: ['Beispiel: Was schon gefertigt ist, lässt sich als neue Position „Stornokosten“ vereinbaren.'], ...teil,
  }
}

const lieferung = (teil: Json): Json => ({
  position: 10, einteilung: 1, verzug: 0, kunde: 'Demokunde 10001', partner: '100001', bestellnummer: '4500-0815', artikel: '50000001', index: 'A', zeichnungsnummer: 'Z-2041-07', bezeichnung: 'Lagerbuchse', menge: 300, geliefert: 0, offen: 300, einheitText: 'Stk',
  wunschtermin: null, halt: false, aenderung: false, betreuer: 'Demo Vertrieb', wert: 4140, waehrung: 'EUR', ...teil,
})
const LIEFERUNGEN = [
  lieferung({ auftrag: '3000003', termin: '2027-01-06', verzug: 4, geliefert: 250, offen: 50, wert: 690 }),
  lieferung({ auftrag: '3000004', termin: '2027-01-11', verzug: 1, kunde: 'Demokunde 10003 mit einem langen Namen für den Umbruch', partner: '100003', bestellnummer: null, bezeichnung: 'Gleitleiste mit langer Bezeichnung für die Zuführung links', halt: true }),
  lieferung({ auftrag: '3000005', termin: '2027-01-14', wunschtermin: '2027-01-13', aenderung: true, position: 20, artikel: null, index: null, zeichnungsnummer: null, bezeichnung: 'Zuschnitt PE 1000', menge: 4, offen: 4, wert: 302.24 }),
]
/** Der Server lässt Beträge ohne Preisrecht weg; hier entscheidet die Ansicht. */
const rueckstand = (preise: boolean): Json => {
  const wert = (betrag: number) => (preise ? { wert: [{ waehrung: 'EUR', betrag }] } : {})
  const kunde = (partner: string, name: string, verzug: number, betrag: number) => ({ partner, kunde: name, lieferungen: 1, auftraege: 1, aeltester: '2027-01-06', verzug, ...wert(betrag) })
  return { stichtag: TAG, lieferungen: 2, verzug: 4, ...wert(4830), kunden: [kunde('100001', 'Demokunde 10001', 4, 690), kunde('100003', 'Demokunde 10003 mit einem langen Namen für den Umbruch', 1, 4140)], kundenGesamt: 2, termintreue: 88, treueAlle: 41, treueTage: 90 }
}
export async function oeffneVersandtermine(p: Page, t: Thema, preise = true) {
  await p.route((u) => u.pathname === '/api/auftrag/termine', (r) => r.fulfill({ json: { zeilen: LIEFERUNGEN.map((z) => (preise ? z : { ...z, wert: undefined })), treffer: 3, gesamt: 3, seite: 1, groesse: 50 } }))
  await p.route('**/api/auftrag/termine/rueckstand', (r) => r.fulfill({ json: rueckstand(preise) }))
  await oeffneAuftrag(p, t, 'versandtermine')
  await expect(p.getByRole('list', { name: 'Rückstand je Kunde' })).toBeVisible()
  await expect(p.getByRole('link', { name: '3000005', exact: true })).toBeVisible()
}

export const AUFTRAGSANSICHTEN: { name: string; titel: string; open: (p: Page, t: Thema) => Promise<void> }[] = [
  { name: 'liste', titel: 'Offene Aufträge (VA05)', open: async (p, t) => { await oeffneAuftrag(p, t, 'auftraege?suche=100001'); await expect(p.getByRole('link', { name: '3000002', exact: true })).toBeVisible() } },
  { name: 'anlegen', titel: 'Auftrag anlegen (VA01)', open: async (p, t) => {
    await p.route('**/api/auftrag/angebote', (r) => r.fulfill({ json: [
      { nummer: '2000041', version: 2, partner: '100001', kunde: 'Demokunde 10001', bestellnummer: '4500-0815', bestelldatum: '2027-01-11' }, { nummer: '2000038', version: 1, partner: '100003', kunde: 'Demokunde 10003', bestellnummer: null, bestelldatum: '2027-01-08' },
    ] }))
    await oeffneAuftrag(p, t, 'auftrag-anlegen')
    await expect(p.getByRole('button', { name: 'Auftrag anlegen zu Angebot 2000041' })).toBeVisible()
  } },
  { name: 'neu', titel: 'Neuer Auftrag mit Zuschnitt am Telefon (VA01)', open: async (p, t) => {
    await p.route('**/api/auftrag/kunden/100001/zuletzt', async (r) => {
      const antwort = await r.fetch()
      return r.fulfill({ response: antwort, json: ((await antwort.json()) as Json[]).map((x) => ({ ...x, eingang: TAG })) })
    })
    await oeffneAuftrag(p, t, 'auftrag-anlegen/100001')
    await waehle(p.getByRole('combobox', { name: 'Bestellt' }), 'Telefonisch')
    await p.getByLabel(/^Besteller/).fill('Erika Beispiel')
    await p.getByRole('button', { name: 'neue Position 1 entfernen' }).click()
    await p.getByRole('button', { name: 'Zuschnitt', exact: true }).click()
    await fuelleZuschnitt(p, 'neue Position 1', '1000', '625', '2')
    await expect(p.locator('.tw-vk-preis strong')).toContainText('250,00')
    await expect(p.locator('.tw-vo-zeilen')).not.toHaveAttribute('aria-busy', 'true')
  } },
  { name: 'termine', titel: 'Auftrag wartet auf Termine (VA02)', open: async (p, t) => { await auftrag(p, t, '3000001'); await expect(p.getByRole('button', { name: 'Termine wie vorgeschlagen zusagen' })).toBeVisible() } },
  { name: 'fehler', titel: 'Preis von Hand und Fehler (VA02)', open: async (p, t) => {
    await auftrag(p, t, '3000001', (a) => ({ freigabepflichtig: true, wartetAuf: 'Freigabe', darfFreigeben: true, freigabegruende: ['Position 10: 6,45\u00A0% unter dem gefundenen Preis'], positionen: a.positionen.map((x, i) => (i ? x : { ...x, fundpreis: 26.51, abweichungProzent: 6.45 })) }))
    await expect(p.getByRole('button', { name: 'Freigeben', exact: true })).toBeVisible()
    await p.getByLabel('Preis, Position 20', { exact: true }).fill('abc')
    await p.keyboard.press('Control+s')
    await expect(p.getByText('Nicht gesichert.')).toBeVisible()
    await expect(p.getByText(/^Noch nicht gerechnet/)).toBeVisible()
  } },
  { name: 'abgleich', titel: 'Bestellung weicht ab, Klärung offen (VA02)', open: async (p, t) => {
    const am = `${TAG}T08:20:00Z`
    const zeile = { lautBestellung: null, unserWert: null, lautZahl: null, lautJe: 1, unserZahl: null, unserJe: 1, einheit: null, lautTag: null, unserTag: null, betragsdifferenz: null, prozentDifferenz: null, abweichungsgrund: null, von: 'Demo Vertrieb', am }
    const punkt = { tag: null, menge: null, tage: null, vermerk: null, antwort: null, von: 'Demo AV', am, antwortVon: null, antwortAm: null, version: 1 }
    await auftrag(p, t, '3000001', (a) => ({
      abweichungen: [
        { ...zeile, id: 'a1', position: 10, merkmal: 'Preis', lautZahl: 23.5, unserZahl: 24.8, betragsdifferenz: -26, prozentDifferenz: -5.24, entscheidung: 'UnserWertBleibt', abweichungsgrund: 'Preis aus dem Angebot' },
        { ...zeile, id: 'a2', position: 20, merkmal: 'Index', lautBestellung: 'B', unserWert: 'A', entscheidung: 'Offen' },
        { ...zeile, id: null, position: 20, merkmal: 'Termin', lautTag: '2027-02-16', unserTag: '2027-02-19', entscheidung: 'UnserWertBleibt', von: null, am: null },
      ],
      positionen: a.positionen.map((x, i) => ({ ...x, klaerung: i ? [{ ...punkt, art: 'Rueckfrage', bei: 'Vertrieb', erledigt: false, vermerk: 'Ist die Bohrung durchgehend?' }] : [{ ...punkt, art: 'Fremdleistung', bei: 'Arbeitsvorbereitung', erledigt: true, tage: 5, vermerk: 'Härten' }] })),
    }))
    await p.getByRole('button', { name: 'Bestellung weicht ab, Position 20' }).click()
    await expect(p.getByLabel(/^Laut Bestellung/)).toBeFocused()
  } },
  { name: 'zuordnen', titel: 'Artikel zuordnen, anderes Teil gegenübergestellt (VA02)', open: async (p, t) => {
    await p.route('**/api/auftrag/auftraege/3000001/artikelvorschlaege?*', (r) => r.fulfill({ json: r.request().url().includes('artikel=')
      ? [{ nummer: '50000002', bezeichnung: 'Achse C45 Ø 38 × 120', zeichnungsnummer: 'Z-2041-12', index: 'A', werkstoff: 'C45', status: 'Aktiv', unterschiede: [{ merkmal: 'Zeichnung', bestellt: 'DEMO-1002', artikel: 'Z-2041-12' }, { merkmal: 'Werkstoff', bestellt: 'EN AW-6082', artikel: 'C45' }] }]
      : [{ nummer: '50000007', bezeichnung: 'Halteplatte', zeichnungsnummer: 'DEMO-1002', index: 'A', werkstoff: 'EN AW-6082', status: 'Aktiv', unterschiede: [] }] }))
    await auftrag(p, t, '3000001', (a) => ({ positionen: a.positionen.map((x, i) => (i ? x : { ...x, angebotsposition: 10, artikel: null, index: null, ohneArtikel: true, bezeichnung: 'Halteplatte', zeichnungsnummer: 'DEMO-1002', werkstoff: 'EN AW-6082' })) }))
    await expect(p.getByRole('button', { name: 'Artikel 50000007 zuordnen, Position 10' })).toBeVisible()
    await p.getByRole('combobox', { name: 'Artikel, Position 10' }).fill('50000002')
    await expect(p.getByRole('table', { name: 'Artikel 50000002 weicht ab' })).toBeVisible()
    await p.keyboard.press('Escape')
  } },
  { name: 'bestaetigt', titel: 'Bestätigter Auftrag (VA03)', open: async (p, t) => {
    await auftrag(p, t, '3000003', (a) => ({ bestaetigungen: a.bestaetigungen.map((b) => ({ ...b, beleg: { dokument: '00000000-0000-0000-0000-000000000001', version: 1, demobeleg: true }, versendetAm: null })), wartetAuf: 'Vertrieb' }))
    await expect(p.getByRole('button', { name: 'Versendet' })).toBeVisible()
  } },
  { name: 'aendern', titel: 'Bestätigten Auftrag ändern, Vergleich und Preisfrage (VA02)', open: async (p, t) => {
    await auftrag(p, t, '3000003')
    await p.route('**/api/auftrag/auftraege/3000003/aenderung/rechnen', async (r) => {
      const a = fest((await (await r.fetch({ url: r.request().url().replace('/aenderung/rechnen', ''), method: 'GET' })).json()) as Antwort)
      return r.fulfill({ json: antrag(a, { nummer: 0, am: null }) })
    })
    await p.getByRole('button', { name: 'Ändern' }).click()
    await p.getByLabel('Menge, Position 10').fill('2')
    await expect(p.getByRole('table', { name: 'Was sich ändert' })).toBeVisible()
    await p.getByRole('button', { name: 'Mehr Angaben, Position 10' }).click()
    await p.getByRole('button', { name: 'In Teillieferungen aufteilen, Position 10' }).click()
    await p.getByLabel('Menge, 1. Teillieferung, Position 10').fill('1')
    await expect(p.getByRole('table', { name: 'Änderung' })).not.toHaveAttribute('aria-busy', 'true')
  } },
  { name: 'antrag', titel: 'Änderung wartet auf Stand und Freigabe (VA02)', open: async (p, t) => {
    await auftrag(p, t, '3000003', (a) => ({ aenderung: antrag(a) }))
    await expect(p.getByRole('heading', { name: 'Änderung, noch nicht bestätigt' })).toBeVisible()
  } },
  { name: 'teilgeliefert', titel: 'Teilweise geliefert, Halt, Terminverlauf und zweite Version (VA02)', open: async (p, t) => {
    const lieferung = { position: 10, einteilung: 1, menge: 1, datum: TAG, von: 'Demo Vertrieb', am: AM, vermerk: null, ruecknahmegrund: null, zurueckgenommen: false, ruecknehmbar: true }
    await auftrag(p, t, '3000003', (a) => ({
      status: 'Teilgeliefert', lieferungen: [{ ...lieferung, id: 'l2', lieferschein: 'LS-1002' }, { ...lieferung, id: 'l1', lieferschein: 'LS-1001', zurueckgenommen: true, ruecknehmbar: false, ruecknahmegrund: 'Falscher Schein' }],
      positionen: a.positionen.map((x, i) => (i ? { ...x, halt: true, haltgrund: 'Zeichnung in Klärung' } : { ...x, status: 'Teilgeliefert', einteilungen: x.einteilungen.map((y) => ({ ...y, geliefert: 1 })) })),
      terminhistorie: [{ position: 10, einteilung: 1, art: 'Bestaetigt', alt: '2027-02-23', neu: '2027-02-16', grund: 'Vorgezogen', von: 'Demo AV', am: AM }, { position: 10, einteilung: 1, art: 'Wunsch', alt: '2027-02-23', neu: '2027-02-16', grund: null, von: 'Demo Vertrieb', am: AM }],
      pruefung: [{ auftrag: '3000003', kunde: 'Demokunde', partner: '100001', position: 10, bezeichnung: 'Zuschnitt', artikel: null, index: null, termin: '2027-02-16', anlass: 'Kundensperre', merkmal: 'k', text: 'Der Kunde ist gesperrt.', seit: AM }],
      bestaetigungen: [{ ...a.bestaetigungen[0], nummer: 2, art: 'Aenderung', aenderungen: (antrag(a).vergleich as Json[]) }, ...a.bestaetigungen],
    }))
    await expect(p.getByRole('heading', { name: 'Terminverlauf' })).toBeVisible()
    await p.getByText('Geändert gegenüber Version 1').click()
    await p.getByRole('button', { name: 'Lieferung melden' }).click()
    await expect(p.getByLabel('Lieferschein')).toBeFocused()
  } },
  { name: 'versandtermine', titel: 'Versandtermine und Rückstand (VA06)', open: (p, t) => oeffneVersandtermine(p, t) },
  { name: 'wiederholen', titel: 'Auftrag noch einmal bestellen, mit Hinweisen (VA01)', open: async (p, t) => {
    await p.route('**/api/auftrag/kunden/100001/zuletzt', (r) => r.fulfill({ json: [
      { auftrag: '3000003', position: 10, artikel: null, index: null, zeichnungsnummer: null, bezeichnung: 'Zuschnitt PE 1000', masse: 'PE1000 REIN 1000 × 625 × 20 mm', menge: 4, einheitText: 'Stk', eingang: TAG },
      { auftrag: '3000001', position: 20, artikel: '50000002', index: 'A', zeichnungsnummer: 'Z-2041-12', bezeichnung: 'Gleitleiste mit langer Bezeichnung für die Zuführung links', masse: null, menge: 60, einheitText: 'Stk', eingang: TAG }] }))
    await p.route('**/api/auftrag/auftraege/*/vorlage', async (r) => {
      const v = (await (await r.fetch()).json()) as { neu: Antwort }
      return r.fulfill({ json: { ...v, eingang: '2026-06-10', neu: fest(v.neu), hinweise: [{ position: 20, text: 'Werkstoff PE 1000 statt PE 500.', warnung: true }, { position: 10, text: 'Der Text zur Position ist übernommen. Bitte prüfen, ob er noch gilt.', warnung: false }] } })
    })
    await oeffneAuftrag(p, t, 'auftrag-wiederholen/3000002')
    await expect(p.getByRole('list', { name: 'Seitdem geändert' })).toBeVisible()
    await expect(p.locator('.tw-vk-preis strong')).toContainText('€')
    await expect(p.locator('.tw-vo-zeilen')).not.toHaveAttribute('aria-busy', 'true')
  } },
  { name: 'kunde', titel: 'Aufträge am Kunden (BP03)', open: async (p, t) => {
    await p.route((u) => u.pathname === '/api/auftrag/kunden/100001', (r) => r.fulfill({ json: {
      auftraege: 12, offen: 7, ueberfaellig: 1, lieferungen: LIEFERUNGEN, unbestaetigtGesamt: 4, unbestaetigt: [{ nummer: '3000009', bestellnummer: '4500-0920', eingang: '2027-01-11', wunschtermin: '2027-02-16' }], rahmen: [RAHMENZEILE],
      umsatz: [{ waehrung: 'EUR', jahr: 2027, offen: 5132.24, geliefert: 6210, geliefertVorjahr: 48250.5 }] } }))
    await oeffneAuftrag(p, t, 'partner-anzeigen/100001')
    const karte = p.getByRole('region', { name: 'Aufträge' })
    await expect(karte.getByText('Geliefert 2026')).toBeVisible()
    await karte.scrollIntoViewIfNeeded()
  } },
  { name: 'einstellen', titel: 'Aufträge einstellen (OVA1)', open: async (p, t) => { await oeffneAuftrag(p, t, 'auftraege-einstellen'); await expect(p.getByLabel('Zuschnitte', { exact: true })).toHaveValue('5') } },
]
