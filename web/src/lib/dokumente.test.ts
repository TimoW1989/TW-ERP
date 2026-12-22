// @vitest-environment jsdom
import { afterEach, describe, expect, it, vi } from 'vitest'
import { ablageinhalt, ausZwischenablage, bilanzText, BLOCK, groesseText, indexbezug, leereBilanz, legeAlle, vorpruefung, type Dokument } from './dokumente'

afterEach(() => vi.unstubAllGlobals())

const O = indexbezug('50000001', 'B')
const datei = (name: string, inhalt: BlobPart = 'x', type = '') => new File([inhalt], name, { type })
const lies = (b: Blob) => new Promise<string>((ok) => { const r = new FileReader(); r.onload = () => ok(String(r.result)); r.readAsText(b) })
const antwort = (status: number, inhalt: unknown) => new Response(JSON.stringify(inhalt), { status, headers: { 'Content-Type': 'application/json' } })

describe('Ablage', () => {
  it('Angaben zuerst, Inhalt in Blöcken, die zusammen genau die Datei ergeben', async () => {
    const bytes = Uint8Array.from({ length: BLOCK * 2 + 5 }, (_, i) => (i * 7) % 256)
    const text = await lies(await ablageinhalt(O, datei('a"b.pdf', bytes), { stand: 3 }))
    expect(text.indexOf('bloecke')).toBeGreaterThan(text.indexOf('dateiname'))
    const { bloecke, ...kopf } = JSON.parse(text) as { bloecke: string[] }
    expect(kopf).toEqual({ modul: 'material', objektart: 'Artikelindex', schluessel: '50000001/B', dateiname: 'a"b.pdf', stand: 3 })
    expect(bloecke).toHaveLength(3)
    expect(Uint8Array.from(bloecke.map((b) => atob(b)).join(''), (z) => z.charCodeAt(0))).toEqual(bytes)
  })

  it('mehrere Dateien: Fehler halten die übrigen nicht auf, der Grund wird einmal gefragt', async () => {
    const gesendet: { dateiname: string; grund?: string; dokument?: string }[] = []
    vi.stubGlobal('fetch', vi.fn(async (_: string, init: RequestInit) => {
      const e = JSON.parse(await lies(init.body as Blob)) as (typeof gesendet)[number]
      gesendet.push(e)
      if (e.dateiname === 'kaputt.pdf') return antwort(400, { detail: 'kaputt.pdf: Der Inhalt passt nicht zur Endung .pdf.', errors: { datei: ['x'] } })
      if (!e.grund) return antwort(400, { detail: 'Index B ist freigegeben: nur mit Begründung.', errors: { grund: ['Index B ist freigegeben: nur mit Begründung.'] } })
      return antwort(200, { befund: 'NeueVersion', id: 'd', art: 'Zeichnung', version: 2, dateiname: e.dateiname })
    }))
    const frageGrund = vi.fn(() => Promise.resolve('Scan unleserlich'))
    const b = await legeAlle(O, [datei('a.pdf'), datei('kaputt.pdf'), datei('c.pdf'), datei('d.exe')], { stamm: { maxMegabyte: 1, endungen: ['.pdf'] }, frageGrund })
    expect(frageGrund).toHaveBeenCalledTimes(1)
    expect(gesendet.map((g) => [g.dateiname, g.grund])).toEqual([['a.pdf', undefined], ['a.pdf', 'Scan unleserlich'], ['kaputt.pdf', 'Scan unleserlich'], ['c.pdf', 'Scan unleserlich']])
    expect(b.versionen).toEqual(['a.pdf ist jetzt Version 2', 'c.pdf ist jetzt Version 2'])
    expect(b.fehler).toEqual(['kaputt.pdf: Der Inhalt passt nicht zur Endung .pdf.', 'd.exe: Dateien mit der Endung .exe werden nicht angenommen.'])
    expect(bilanzText(b)).toMatchObject({ tone: 'warning', title: '2 Dateien nicht abgelegt.' })
  })

  it('neue Version nennt Dokument und Stand; abgebrochene Begründung legt nichts ab', async () => {
    const koerper: unknown[] = []
    vi.stubGlobal('fetch', vi.fn(async (_: string, init: RequestInit) => { koerper.push(JSON.parse(await lies(init.body as Blob))); return antwort(400, { detail: 'Grund?', errors: { grund: ['Grund?'] } }) }))
    const b = await legeAlle(O, [datei('neu.pdf')], { ziel: { id: 'd1', stand: 4 } as Dokument, frageGrund: () => Promise.resolve(null) })
    expect(koerper).toEqual([expect.objectContaining({ dokument: 'd1', stand: 4 })])
    expect(bilanzText(b)).toEqual({ tone: 'negative', title: 'Eine Datei nicht abgelegt.', text: 'neu.pdf: abgebrochen.' })
  })
})

describe('Vorprüfung, Zwischenablage, Texte', () => {
  it('Endung, leer, zu groß', () => {
    const stamm = { maxMegabyte: 1, endungen: ['.pdf'] }
    expect(vorpruefung({ name: 'A.PDF', size: 1024 * 1024 }, stamm)).toBeNull()
    expect(vorpruefung({ name: 'A.pdf', size: 1024 * 1024 + 1 }, stamm)).toContain('größer als 1 MB')
    expect(vorpruefung({ name: 'A.pdf', size: 0 }, stamm)).toContain('leer')
    expect(vorpruefung({ name: 'ohne', size: 1 }, stamm)).toContain('ohne Endung')
    expect(vorpruefung({ name: 'x.exe', size: 1 }, null)).toBeNull()
  })

  it('Bildschirmfotos bekommen einen eigenen Namen, Text mit Abbild bleibt Text', () => {
    const jetzt = new Date(2026, 11, 22, 9, 5, 7)
    const daten = (types: string[], ...files: File[]) => ({ types, files: files as unknown as FileList })
    expect(ausZwischenablage(daten(['Files'], datei('image.png'), datei('Plan.pdf')), jetzt).map((f) => f.name)).toEqual(['Einfügung 2026-12-22 09-05-07.png', 'Plan.pdf'])
    expect(ausZwischenablage(daten(['text/plain', 'text/html', 'Files'], datei('image.png')))).toEqual([])
    expect(ausZwischenablage(null)).toEqual([])
  })

  it('Größe und Bilanz', () => {
    expect([12, 2048, 33 * 1024, 5 * 1024 * 1024].map(groesseText)).toEqual(['12 Byte', '2 KB', '33 KB', '5,0 MB'])
    expect(bilanzText({ ...leereBilanz(), angelegt: ['a.pdf'] })).toEqual({ tone: 'positive', title: 'a.pdf abgelegt.', text: '' })
    expect(bilanzText({ ...leereBilanz(), vorhanden: ['a.pdf'] })).toMatchObject({ tone: 'information', title: 'a.pdf liegt hier schon, nichts geändert.' })
  })
})
