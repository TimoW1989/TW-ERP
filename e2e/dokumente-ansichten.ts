import { crc32, deflateSync } from 'node:zlib'
import type { Page } from '@playwright/test'
import { demoKalkulation, expect, openKalkulationBearbeiten, waehle } from './fixtures'

// Ansichten der Dokumente mit festen Antworten (Zeiten, Namen, Größen), gemeinsam für axe und Visual. Gegen den echten Host prüft
// dokumente.spec.ts.
const v = (nummer: number, dateiname: string, groesse: number, ansicht: boolean, von: string, grund: string | null = null) => ({ nummer, dateiname, groesse, ansicht, abgelegtAm: '2026-12-22T09:30:00Z', abgelegtVon: von, grund })
const DOKUMENTE = [
  { id: '00000000-0000-4000-8000-000000000001', art: 'Zeichnung', dateiname: 'Lagerbuchse_B.pdf', stand: 3, entfernt: null, versionen: [v(2, 'Lagerbuchse_B.pdf', 34_022, true, 'demo.av', 'Scan war unleserlich'), v(1, 'Lagerbuchse_B.pdf', 101_885, true, 'demo.vertrieb')] },
  { id: '00000000-0000-4000-8000-000000000002', art: 'Step', dateiname: 'Lagerbuchse_B.stp', stand: 1, entfernt: null, versionen: [v(1, 'Lagerbuchse_B.stp', 3_565_158, false, 'demo.vertrieb')] },
  { id: '00000000-0000-4000-8000-000000000003', art: 'Sonstiges', dateiname: 'Foto Einbaulage mit einem ziemlich langen Dateinamen vom Telefon.jpg', stand: 1, entfernt: null, versionen: [v(1, 'Foto Einbaulage mit einem ziemlich langen Dateinamen vom Telefon.jpg', 812_000, true, 'demo.vertrieb')] },
  { id: '00000000-0000-4000-8000-000000000004', art: 'EMail', dateiname: 'AW Anfrage.msg', stand: 2, entfernt: { am: '2026-12-22T10:00:00Z', von: 'demo.av', grund: 'gehört zur Kalkulation' }, versionen: [v(1, 'AW Anfrage.msg', 48_640, false, 'demo.vertrieb')] },
]
/** Bild 600 × 400 mit hellem Teil auf dunklem Grund: groß genug, dass Lage und Rand der Ansicht zu sehen sind. */
const BILD = (() => {
  const block = (typ: string, daten: Buffer) => {
    const inhalt = Buffer.concat([Buffer.from(typ), daten])
    const rahmen = Buffer.alloc(8)
    rahmen.writeUInt32BE(daten.length, 0)
    rahmen.writeUInt32BE(crc32(inhalt), 4)
    return Buffer.concat([rahmen.subarray(0, 4), inhalt, rahmen.subarray(4)])
  }
  const [breite, hoehe] = [600, 400]
  const kopf = Buffer.from([0, 0, 0, 0, 0, 0, 0, 0, 8, 0, 0, 0, 0])
  kopf.writeUInt32BE(breite, 0)
  kopf.writeUInt32BE(hoehe, 4)
  const punkte = Buffer.alloc((breite + 1) * hoehe, 90)
  for (let y = 0; y < hoehe; y++) {
    punkte[y * (breite + 1)] = 0
    if (y >= 120 && y < 280) punkte.fill(210, y * (breite + 1) + 101, y * (breite + 1) + 501)
  }
  return Buffer.concat([Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), block('IHDR', kopf), block('IDAT', deflateSync(punkte)), block('IEND', Buffer.alloc(0))])
})()

async function vorbereiten(p: Page, thema: string, objekt: { festgeschrieben: string | null }) {
  await p.addInitScript((t) => window.localStorage.setItem('tw-erp.theme', t), thema)
  await p.route('**/api/dms/dokumente?**', (r) => {
    const entfernte = new URL(r.request().url()).searchParams.get('entfernte') === 'true'
    return r.fulfill({ json: { objekt: { bezeichnung: 'x', darfAblegen: true, darfEntfernen: true, darfFestesAendern: true, ...objekt }, dokumente: DOKUMENTE.filter((d) => entfernte || !d.entfernt) } })
  })
  await p.route('**/inhalt?ansicht=true', (r) => r.fulfill({ contentType: 'image/png', body: BILD }))
}
const karte = (p: Page) => p.locator('.tw-card').filter({ has: p.locator('#card-dokumente') })
const oeffne = async (p: Page, thema: string) => {
  await vorbereiten(p, thema, { festgeschrieben: 'Index B ist freigegeben' })
  await p.goto('/#/artikel/50000001')
  // MM02 beginnt beim Index in Arbeit (C); gezeigt wird der freigegebene.
  await waehle(karte(p).getByRole('combobox', { name: 'Index der Dokumente' }), 'B')
  await expect(p.getByText(/Zeichnung und STEP sind festgeschrieben/)).toBeVisible()
}

export const DOKUMENTANSICHTEN: { name: string; titel: string; open: (p: Page, thema: 'light' | 'dark') => Promise<void>; bild: (p: Page) => ReturnType<typeof karte> }[] = [
  { name: 'karte', titel: 'Karte am freigegebenen Index, Entfernte und frühere Version offen', bild: karte, open: async (p, t) => {
    await oeffne(p, t)
    await karte(p).getByRole('checkbox', { name: 'Entfernte anzeigen' }).check()
    await expect(karte(p).getByText('gehört zur Kalkulation')).toBeVisible()
    await karte(p).getByText('Eine frühere Version').click()
  } },
  { name: 'ansicht', titel: 'Bild ansehen', bild: (p) => p.getByRole('dialog'), open: async (p, t) => {
    await oeffne(p, t)
    await karte(p).getByRole('button', { name: /^Foto .*jpg$/ }).click()
    await expect(p.getByRole('dialog').getByRole('img')).toHaveJSProperty('naturalWidth', 600)
  } },
  { name: 'kalkulation', titel: 'Karte an der Kalkulation (schmale Spalte)', bild: karte, open: async (p, t) => {
    await vorbereiten(p, t, { festgeschrieben: null })
    await openKalkulationBearbeiten(p, await demoKalkulation(p.request), t)
    await p.getByRole('button', { name: 'Dokumente (3)' }).click()
  } },
]
