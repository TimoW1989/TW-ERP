import { readFile } from 'node:fs/promises'
import type { APIRequestContext, Page } from '@playwright/test'

// Erfundene Zeichnungen für die Tests des Auslesens: kleine PDF mit Schriftfeld aus Beschriftung und Wert, STEP mit einem Produktnamen.

type Upload = { name: string; mimeType: string; buffer: Buffer }
/** Mit Inhalt: Datei im Speicher; ohne: gleichnamige aus e2e/dateien. */
export function datei(name: string): Promise<Upload>
export function datei(name: string, inhalt: Buffer): Upload
export function datei(name: string, inhalt?: Buffer): Upload | Promise<Upload> {
  const mit = (buffer: Buffer): Upload => ({ name, mimeType: 'application/octet-stream', buffer })
  return inhalt ? mit(inhalt) : readFile(`e2e/dateien/${name}`).then(mit)
}

/** Einseitiges PDF (A4 quer) mit einem Schriftfeld unten rechts, je Angabe ein Kasten. */
export function schriftfeld(angaben: Record<string, string>): Buffer {
  const zeilen = Object.entries(angaben).map(([name, wert], i) => {
    const y = 40 + 34 * i
    return `0.8 w 560 ${y} 240 34 re S BT /F 6 Tf 564 ${y + 25} Td (${name}) Tj ET BT /F 12 Tf 566 ${y + 7} Td (${wert}) Tj ET`
  })
  return pdf(842, 595, ['1 w 40 40 760 515 re S', '2 w 180 250 200 160 re S', ...zeilen].join('\n'))
}

/**
 * Liest einmal vor allen Tests (global-setup.ts) mit eigener Frist: Der erste Leseprozess nach dem Start lädt alles frisch. Taten das vier Worker zugleich in ihrem
 * ersten Test, riss dessen Grenze von 10 s zufällig. Das Blatt hat so wenig Text, dass auch die Texterkennung läuft: Deren erster Start dauert unter macOS allein so lange. Unter Linux kann außerdem der Schutz des Leseprozesses fehlen; dann überspringen sich die Tests mit Grund.
 */
export async function leserVorbereiten(request: APIRequestContext) {
  const schluessel = crypto.randomUUID()
  const r = await request.post('/api/dms/dokumente', { data: { modul: 'dms', objektart: 'Eingang', schluessel, dateiname: 'probe.pdf', bloecke: [schriftfeld({ Massstab: '1:10' }).toString('base64')] } })
  if (!r.ok()) throw new Error(`Probe für das Auslesen: ${r.status()} ${await r.text()}`)
  const { id } = (await r.json()) as { id: string }
  const lesung = (await (await request.post(`/api/dms/dokumente/${id}/versionen/1/auslesen`, { data: {}, timeout: 90_000 })).json()) as { stand: string; meldung: string }
  process.env.TW_E2E_OHNE_LESER = lesung.stand === 'NichtVerfuegbar' ? `Auslesen auf diesem System: ${lesung.meldung}` : ''
  await request.delete(`/api/dms/eingang/${schluessel}`)
}
/** Warum hier nichts ausgelesen werden kann; null, wenn es geht. */
export const leserFehlt = () => process.env.TW_E2E_OHNE_LESER || null

const SPALTEN = [40, 80, 190, 240, 400, 500]
/** Brief (A4 hoch) mit Text und einer Tabelle ohne Linien darunter. */
export function brief(text: readonly string[], tabelle: readonly (readonly string[])[]): Buffer {
  const wort = (x: number, y: number, t: string) => `BT /F 10 Tf ${x} ${y} Td (${t}) Tj ET`
  return pdf(595, 842, [
    ...text.map((t, i) => wort(40, 780 - 16 * i, t)),
    ...tabelle.flatMap((z, i) => z.map((t, s) => (t ? wort(SPALTEN[s] ?? 0, 740 - 16 * (text.length + i), t) : ''))),
  ].join('\n'))
}

function pdf(breite: number, hoehe: number, inhalt: string): Buffer {
  return Buffer.from([
    '%PDF-1.4', '1 0 obj', '<< /Type /Catalog /Pages 2 0 R >>', 'endobj', '2 0 obj', '<< /Type /Pages /Kids [3 0 R] /Count 1 >>', 'endobj', '3 0 obj',
    `<< /Type /Page /Parent 2 0 R /MediaBox [0 0 ${breite} ${hoehe}] /Contents 4 0 R /Resources << /Font << /F << /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >> >> >> >>`, 'endobj',
    '4 0 obj', `<< /Length ${inhalt.length} >>`, 'stream', inhalt, 'endstream', 'endobj', 'trailer', '<< /Size 5 /Root 1 0 R >>', '%%EOF', '',
  ].join('\n'), 'latin1')
}

export const STEP = (produkt: string): Buffer => Buffer.from(`ISO-10303-21;
HEADER;
FILE_DESCRIPTION((''),'2;1');
FILE_NAME('${produkt}.stp','2026-12-01T10:00:00',(''),(''),'','','');
FILE_SCHEMA(('AP214_AUTOMOTIVE_DESIGN'));
ENDSEC;
DATA;
#1=( LENGTH_UNIT() NAMED_UNIT(*) SI_UNIT(.MILLI.,.METRE.) );
#2=PRODUCT('${produkt}','','',(#3));
ENDSEC;
END-ISO-10303-21;
`)

type Stufe = 'Sicher' | 'Wahrscheinlich' | 'Unsicher'
const FELDER = ['Zeichnungsnummer', 'Index', 'Benennung', 'Werkstoff', 'Gewicht', 'Oberflaeche', 'Allgemeintoleranz', 'Massstab']
/** Zeichnung für axe und Visual mit fester Lesung: je Angabe Wert und Stufe. Hochgeladen und als Bild gerechnet wird sie wirklich. */
export interface Blatt { name: string; angaben: Record<string, { wert: string; stufe?: Stufe; hinweis?: string } | null>; meldung?: string }

export async function mitFesterLesung(page: Page, blaetter: readonly Blatt[]): Promise<Upload[]> {
  const namen = new Map<string, string>()
  await page.route('**/api/dms/dokumente', async (r) => {
    const antwort = await r.fetch()
    if (r.request().method() === 'POST') { const d = (await antwort.json()) as { id: string; dateiname: string }; namen.set(d.id, d.dateiname) }
    return r.fulfill({ response: antwort })
  })
  await page.route('**/auslesen', (r) => {
    const b = blaetter.find((x) => x.name === namen.get(/dokumente\/([^/]+)/.exec(r.request().url())?.[1] ?? ''))
    const namenliste = Object.keys(b?.angaben ?? {})
    const felder = FELDER.map((feld) => {
      const a = b?.angaben[feld]
      const i = namenliste.indexOf(feld)
      if (!a) return { feld, stand: a === null ? 'LeerAufZeichnung' : 'NichtGefunden', vorschlag: null, weitere: [] }
      const fundstelle = { seite: 1, x: 564 / 842, y: (595 - 40 - 34 * i - 18) / 595, breite: (a.wert.length * 7 + 4) / 842, hoehe: 14 / 595 }
      return { feld, stand: 'Gelesen', vorschlag: { wert: a.wert, verlaesslichkeit: a.stufe ?? 'Sicher', herkunft: 'Text', fundstelle, hinweis: a.hinweis ?? null }, weitere: [] }
    })
    return r.fulfill({ json: b?.meldung ? { stand: 'Fehlgeschlagen', meldung: b.meldung, seiten: 0, felder: [], gewichtKg: null, step: null, hinweise: [] } : { stand: 'Gelesen', meldung: null, seiten: 1, felder, gewichtKg: 0.15, step: null, hinweise: [] } })
  })
  return blaetter.map((b) => datei(b.name, schriftfeld(Object.fromEntries(Object.entries(b.angaben).map(([k, a]) => [k, a?.wert ?? ''])))))
}

/** Sicher, vom Scan mit Unsicherem, ohne Index, nicht gelesen: jede Lage einmal. */
export const BLAETTER: readonly Blatt[] = [
  { name: 'ZB-1001-01_B.pdf', angaben: { Zeichnungsnummer: { wert: 'ZB-1001-01' }, Index: { wert: 'B' }, Benennung: { wert: 'Distanzbuchse' }, Werkstoff: { wert: 'C45 (1.0503)' }, Gewicht: { wert: '0,150 kg' }, Allgemeintoleranz: { wert: 'ISO 2768-mK' } } },
  { name: 'Scan 0815.pdf', angaben: { Zeichnungsnummer: { wert: 'ZB-1001-02', stufe: 'Wahrscheinlich', hinweis: 'Aus einem Scan gelesen.' }, Index: { wert: 'C', stufe: 'Unsicher', hinweis: 'Einzelnes Zeichen, schlecht lesbar.' }, Benennung: { wert: 'Halteplatte', stufe: 'Wahrscheinlich', hinweis: 'Aus einem Scan gelesen.' }, Werkstoff: { wert: 'EN AW-6082 T6', stufe: 'Wahrscheinlich', hinweis: 'Aus einem Scan gelesen.' } } },
  { name: 'Flansch.pdf', angaben: { Zeichnungsnummer: { wert: 'ZB-1001-03' }, Index: null, Benennung: { wert: 'Flansch' }, Werkstoff: { wert: '1.4301' } } },
  { name: 'ZB-1001-04_A.pdf', angaben: { Massstab: { wert: '1:2' } }, meldung: 'Das Auslesen hat zu lange gedauert. Bitte die Angaben von Hand erfassen.' },
]
