import { expect, type Page } from '@playwright/test'
import { VA } from './angebot-ansichten'

// Freigabe, Nachfassen, Bestellung und Absage für axe und Visual. Das Demoangebot 2000001 wird nur in der Antwort des Servers in den gewünschten Stand versetzt; geschrieben wird nichts.
type Thema = 'light' | 'dark'
type Json = Record<string, unknown>
interface Position extends Json { nummer: number; art: string; mengen: { menge: number; preis: number; preiseinheit: number; wert: number }[] }

const oeffne = async (p: Page, t: Thema, hash: string) => {
  await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t)
  await p.goto(`/#/${hash}`)
}
/** Die Demodaten hängen am heutigen Tag, die Bilder nicht. */
const FESTE_TAGE = { anfragedatum: '2027-01-08', angebotsdatum: '2027-01-12', gueltigBis: '2027-02-11', geaendertAm: '2027-01-12T08:00:00Z', fusstext: 'Das Angebot ist gültig bis 11.02.2027.' }
const angebotAls = async (p: Page, t: Thema, aendere: (a: Json & { freigabe: Json; positionen: Position[] }) => Json) => {
  await p.route(`**${VA}/nummer/2000001*`, async (r) => {
    const antwort = await r.fetch()
    const a = (await antwort.json()) as Json & { freigabe: Json; positionen: Position[]; versionen: Json[] }
    await r.fulfill({ response: antwort, json: { ...a, ...FESTE_TAGE, versionen: a.versionen.map((v) => ({ ...v, angebotsdatum: '2027-01-12' })), ...aendere(a) } })
  })
  await p.route((u) => u.pathname.endsWith('/annahme'), (r) => r.fulfill({ json: { warnungen: [{ schluessel: 'preis', text: 'Position 10: Die Kalkulation ist seit dem Angebot teurer geworden.', position: 10 }] } }))
  await oeffne(p, t, 'angebote/2000001')
  await expect(p.getByRole('heading', { level: 1, name: /^Angebot 2000001/ })).toBeVisible()
}
/** Bestellt ist das Angebot nur im Bild, der Server kennt es als Entwurf und fände deshalb keins für den Auftrag. */
const ohneAuftrag = (p: Page) => p.route('**/api/auftrag/angebote/*', (r) => r.fulfill({ json: { nummer: '2000001', version: 1, id: '00000000-0000-0000-0000-000000000001', angenommen: true, stand: 'Teilweise angenommen', kunde: 'Demokunde 10001', auftrag: null } }))
const beimKunden = { status: 'Versendet', versandweg: 'EMail', versandempfaenger: 'einkauf@example.com', versendetAm: '2027-01-12T09:00:00Z', nachfassenAm: '2027-01-21', nachfassungen: [{ zeit: '2027-01-15T09:00:00Z', von: 'demo.vertrieb', text: 'Muster ist angekommen, Entscheidung in der nächsten Woche' }] }
const gruende = ['Nachlass 7,2\u00A0% über 5\u00A0%', 'Preisabweichung']
const zeile = (nummer: string, mehr: Json) => ({
  id: nummer, nummer, versionsnummer: 1, kunde: 'Demokunde 10002', partner: '100001', anfrage: null, kundenreferenz: null, status: 'Versendet', angebotsdatum: '2027-01-12', gueltigBis: '2027-02-11', netto: 1654.7, angebotswert: 1654.7, waehrung: 'EUR', betreuer: 'Demo Vertrieb',
  geaendertAm: '2027-01-12T09:00:00Z', versendetAm: '2027-01-12T09:00:00Z', nachfassenAm: '2027-01-21', abgelaufen: false, faellig: false, freigabe: 'Keine', letzteNotiz: null, letzteNotizAm: null, offenerWert: null, ...mehr,
})

const kopiemenge = (menge: number, altpreis: number, preis: number | null, aenderung: number | null, mehr: Json = {}) => ({ menge, einheitText: 'Stk', altpreis, altpreiseinheit: 10, preis, preiseinheit: 10, aenderung, handpreis: null, hinweis: null, ...mehr })
const kopieposition = (nummer: number, bezeichnung: string, mengen: Json[], mehr: Json = {}) => ({ nummer, art: 'Kalkulation', bezeichnung, artikel: `4000000${nummer / 10}`, index: 'B', zeichnungsnummer: null, uebernehmen: true, grund: null, teil: null, hinweise: [], mengen, ...mehr })
const KOPIE = {
  version: 1, schluessel: '00000000-0000-0000-0000-000000000001', art: 'Offene', offeneMoeglich: true, partner: '100001', kunde: 'Demokunde 10001', gleicherKunde: true, sprache: 'de', waehrung: 'EUR', altwaehrung: 'EUR', gueltigBis: '2027-02-20', handpreise: 1, darfHandpreise: true, sperre: null,
  hinweise: ['Offene Positionen sind schon in Angebot 2000012 übernommen.'],
  positionen: [
    kopieposition(10, 'Passbuchse', [kopiemenge(6, 720.8, 790.5, 9.7)], { uebernehmen: false, grund: '4 von 10 sind bestellt' }),
    kopieposition(20, 'Gleitleiste mit langer Bezeichnung für die Zuführung links', [kopiemenge(10, 66.77, 79.91, 19.7), kopiemenge(50, 34.16, 48.37, 41.6, { handpreis: '3 % Nachlass' }), kopiemenge(200, 29.31, 28.4, -3.1)], { hinweise: ['Kalkulation 1000004: Fassung 1 → 2.', 'Lieferzeit 15 statt 10 Arbeitstage.'] }),
    kopieposition(30, 'Montage', [kopiemenge(1, 120, null, null, { hinweis: 'Preis neu angeben.' })], { art: 'Frei', artikel: null, index: null }),
  ],
}

export const ABSCHLUSSANSICHTEN: { name: string; titel: string; open: (p: Page, t: Thema) => Promise<void> }[] = [
  { name: 'freigabe', titel: 'Freigeber entscheidet (VA22)', open: async (p, t) => {
    await angebotAls(p, t, (a) => ({ freigabe: { ...a.freigabe, gruende, sperrt: true, status: 'Angefordert', angefordertVon: 'demo.vertrieb', angefordertAm: '2027-01-12T09:00:00Z', bitte: 'Rahmenkunde, eilt', darfEntscheiden: true } }))
    await expect(p.getByRole('button', { name: 'Freigeben' })).toBeVisible()
  } },
  { name: 'anfordern', titel: 'Freigabe anfordern (VA22)', open: async (p, t) => {
    await angebotAls(p, t, (a) => ({ hinweise: [], freigabe: { ...a.freigabe, gruende, sperrt: true } }))
    await p.getByRole('button', { name: 'Freigabe anfordern' }).click()
    await expect(p.getByLabel(/^Was die Person wissen soll/)).toBeFocused()
  } },
  { name: 'offen', titel: 'Angebot beim Kunden mit Notiz (VA22)', open: async (p, t) => {
    await angebotAls(p, t, () => beimKunden)
    await expect(p.getByText('Muster ist angekommen', { exact: false })).toBeVisible()
  } },
  { name: 'bestellung', titel: 'Bestellung mit Warnung und Rest (VA22)', open: async (p, t) => {
    await p.clock.setFixedTime(new Date('2027-01-20T10:00:00')) // Das Angebot gilt noch, sonst stünde der Rest nicht zur Wahl.
    await angebotAls(p, t, () => beimKunden)
    await p.getByRole('button', { name: 'Bestellung …' }).click()
    await expect(p.getByText('Seit dem Angebot hat sich etwas geändert.')).toBeVisible()
    await p.getByRole('dialog').getByRole('checkbox', { name: /^20 / }).uncheck()
    await expect(p.getByRole('radio', { name: 'Rest noch offen' })).toBeChecked()
  } },
  { name: 'absage', titel: 'Absage (VA22)', open: async (p, t) => {
    await angebotAls(p, t, () => beimKunden)
    await p.getByRole('button', { name: 'Absage …' }).click()
    await expect(p.getByRole('dialog').getByLabel(/Warum bestellt der Kunde nicht/)).toBeVisible()
  } },
  { name: 'bestellt', titel: 'Teilweise bestellt (VA22)', open: async (p, t) => {
    await p.clock.setFixedTime(new Date('2027-01-20T10:00:00')) // Solange das Angebot gilt, lässt sich die Absage zurücknehmen.
    await ohneAuftrag(p)
    await angebotAls(p, t, (a) => ({
      ...beimKunden, status: 'TeilweiseAngenommen', nachfassenAm: null,
      abschluss: { bestellart: 'Schriftlich', bestellnummer: '4500-123', bestelldatum: '2027-01-20', besteller: null, bestellung: null, wert: 916, absagegrund: null, absagetext: null, entscheidung: 'Kulanz, Material liegt da', von: 'demo.vertrieb', am: '2027-01-20T09:00:00Z', interessent: false },
      positionen: a.positionen.map((x, i) => ({ ...x, antwort: i === 0 ? { antwort: 'Bestellt', menge: x.mengen[0]?.menge, preis: x.mengen[0]?.preis, preiseinheit: x.mengen[0]?.preiseinheit, wert: x.mengen[0]?.wert, grund: null, text: null } : { antwort: 'Abgesagt', menge: null, preis: null, preiseinheit: null, wert: null, grund: 'Preis', text: '8 % zu teuer' } })),
    }))
    await expect(p.getByText('Kulanz, Material liegt da')).toBeVisible()
  } },
  { name: 'kopie', titel: 'Kopie nach Teilbestellung: alt gegen neu (VA22)', open: async (p, t) => {
    await ohneAuftrag(p)
    await p.route('**/kopie/vorschau', (r) => r.fulfill({ json: KOPIE }))
    await angebotAls(p, t, () => ({ ...beimKunden, status: 'TeilweiseAngenommen', nachfassenAm: null, restpositionen: true, herkunft: { nummer: '2000009', versionsnummer: 1, art: 'Alles', status: null, kunde: null }, kopien: [{ nummer: '2000012', versionsnummer: 2, art: 'Offene', status: 'Entwurf', kunde: 'Demokunde 10002' }] }))
    await p.getByRole('button', { name: 'Offene Positionen in neues Angebot …' }).click()
    await expect(p.getByRole('dialog').getByText('+41,6', { exact: false })).toBeVisible()
  } },
  { name: 'nachfassen', titel: 'Angebote nachfassen (VA25)', open: async (p, t) => {
    const zeilen = [
      zeile('2000011', { faellig: true, letzteNotiz: 'Muster ist angekommen, Entscheidung in der nächsten Woche' }), zeile('2000012', { netto: null, angebotswert: 6900, nachfassenAm: '2027-02-08' }),
      zeile('2000013', { status: 'Freigegeben', versendetAm: null, nachfassenAm: null }), zeile('2000014', { abgelaufen: true, faellig: true, gueltigBis: '2027-01-08', nachfassenAm: '2027-01-05' }),
    ]
    await p.route(`**${VA}?*`, (r) => r.fulfill({ json: { zeilen, seite: 1, groesse: 50, treffer: 4, gesamt: 4 } }))
    await oeffne(p, t, 'angebote-nachfassen')
    await expect(p.getByRole('link', { name: '2000014/1' })).toBeVisible()
  } },
  { name: 'einstellung', titel: 'Angebote einstellen mit Fehler (OVA2)', open: async (p, t) => {
    await oeffne(p, t, 'angebote-einstellen')
    await expect(p.getByLabel('Angebotswert über')).toHaveValue('10.000,00')
    await p.getByLabel('Nachlass über').fill('viel')
    await p.getByRole('button', { name: 'Einstellungen sichern' }).click()
    await expect(p.getByText('„viel“ ist keine Zahl.')).toBeVisible()
  } },
]
