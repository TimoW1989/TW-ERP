import { expect, type Page } from '@playwright/test'

// Ansichten der Überführung (BP08, BP09) für axe (a11y.spec) und Visual (ueberfuehrung.visual); nur Demodaten, nichts wird gesichert.
type Thema = 'light' | 'dark'
const oeffne = async (p: Page, t: Thema, hash: string) => {
  await p.addInitScript((x) => window.localStorage.setItem('tw-erp.theme', x), t)
  await p.goto(`/#/${hash}`)
}

/** Neu, vorhanden, zu prüfen und fehlerhaft; dazu eine Spalte mit Personen. */
export const LISTE = [
  'Kundennummer;Firma;Straße;PLZ;Ort;Telefon;Ansprechpartner',
  'V-1;Vorschau Blechbau GmbH;Musterweg 1;1067;Musterstadt;+49 000 5550-1;Erika Beispiel',
  'V-2;Vorschau Zerspanung KG;Musterweg 2;00002;Beispielhausen;+49 000 5550-2;',
  ';Demokunde 10002 GmbH & Co. KG;;00003;Demoheim;;',
  ';Demo Verzinkerei Süd;;00009;Woanders;;',
  'V-5;;;00009;Woanders;;',
].join('\r\n')

export async function waehleDatei(p: Page, inhalt: string | Buffer, name = 'kunden.csv') {
  await p.getByTestId('im-datei').setInputFiles({ name, mimeType: 'text/csv', buffer: typeof inhalt === 'string' ? Buffer.from(inhalt) : inhalt })
}

const zuordnen = async (p: Page, t: Thema) => {
  await oeffne(p, t, 'kunden-zuordnen')
  await expect(p.getByRole('button', { name: /^100001 Demokunde 10001 GmbH zuordnen/ })).toBeVisible()
}

export const UEBERFUEHRUNGSANSICHTEN: { name: string; titel: string; open: (p: Page, t: Thema) => Promise<void> }[] = [
  { name: 'zuordnen', titel: 'Partner zuordnen (BP09)', open: zuordnen },
  {
    name: 'konflikt', titel: 'Vorschau mit Konflikt (BP09)', open: async (p, t) => {
      // Der Konflikt ist nur gespielt: Zwei Demoartikel für ein Teil gibt es im Demomandanten nicht.
      await p.route('**/api/partner/zuordnung/vorschau', async (r) => {
        const v = (await (await r.fetch()).json()) as { ausfuehrbar: number; objekte: number; zeilen: { konflikte: unknown[] }[] }
        const [erste] = v.zeilen
        erste?.konflikte.push({ modul: 'material', objektart: 'Artikel', objekte: ['50000001', '50000002'], grund: 'Zeichnung Z-2041-07: Die Artikel 50000001 und 50000002 wären dann dasselbe Teil desselben Kunden. Einen davon durch den anderen ersetzen.' })
        await r.fulfill({ json: { ...v, ausfuehrbar: v.ausfuehrbar - 1, objekte: 3 } })
      })
      await zuordnen(p, t)
      await p.getByRole('button', { name: /^100001 Demokunde 10001 GmbH zuordnen/ }).click()
      await p.getByRole('button', { name: /^100002 Demokunde 10002 GmbH & Co. KG zuordnen/ }).click()
      await p.getByRole('button', { name: 'Vorschau', exact: true }).click()
      await expect(p.getByRole('button', { name: '50000002 gilt' })).toBeVisible()
    },
  },
  { name: 'einlesen', titel: 'Partner einlesen (BP08)', open: async (p, t) => { await oeffne(p, t, 'partner-einlesen'); await expect(p.getByRole('table', { name: 'Was eingelesen wird' })).toBeVisible() } },
  {
    name: 'einlesen-vorschau', titel: 'Vorschau einer Kundenliste (BP08)', open: async (p, t) => {
      await oeffne(p, t, 'partner-einlesen')
      await waehleDatei(p, LISTE)
      await expect(p.getByText('Der Name fehlt.')).toBeVisible()
      await p.getByRole('button', { name: 'prüfen (1)' }).click()
      await expect(p.getByRole('checkbox', { name: 'Zeile 5 trotzdem anlegen' })).toBeVisible()
    },
  },
]
