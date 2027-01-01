// @vitest-environment jsdom
import { afterEach, describe, expect, it, vi } from 'vitest'
import { ApiError } from './api'
import { Messsitzung, abweichungstext, messmeldung, messtext, messzahl, pruefmittelnummer, scanPruefmittel, setzeEin, vorzeichen } from './messprotokoll'
import type { Punkturteil, Vorgangsausgabe, Wert } from './pruefmittel'

afterEach(() => localStorage.clear())

interface Eingabe { version: number; schritt: string; temperatur: number | null; justiert: boolean; entscheidungsgrund: string | null; werte: { nr: number; vorgefunden: number | null; hinterlassen: number | null }[] }
type Werte = Record<number, [ist: number | null, urteil?: Punkturteil]>
/** Stand des Servers mit zwei Messpunkten; Urteile sind hier frei gewählt, gerechnet wird nur am Server. */
function ausgabe(version: number, werte: Werte = {}, teil: Partial<{ status: string; temperatur: number | null; fehlt: string[] }> = {}): Vorgangsausgabe {
  const wert = (nr: number): Wert | null => { const [ist, urteil = 'Bestanden'] = werte[nr] ?? [null]; return ist === null ? null : { ist, abweichung: 0, auslastung: 0, urteil: urteil as Punkturteil, pruefen: false } }
  const urteile = [1, 2].map((nr) => wert(nr)?.urteil).filter((u) => u !== undefined)
  return {
    pruefmittel: 'PM-00002', bezeichnung: 'x', seriennummer: null,
    vorgang: { nummer: 'KV-2027-00001', version, status: teil.status ?? 'InArbeit', art: 'Regel', pruefer: 'A', rueckwirkung: null, bemerkung: null, einheit: 'mm', mitProtokoll: true },
    protokoll: {
      regel: 'Einfach', messunsicherheit: null, temperatur: teil.temperatur ?? null, temperaturVon: 18, temperaturBis: 22, feuchte: null, feuchteBis: null, justiert: false, entscheidungsgrund: null, normale: [], gefordert: [], hinterlassen: null, hinweise: [], fehlt: teil.fehlt ?? [],
      punkte: [1, 2].map((nr) => ({ nr, text: null, soll: nr * 25, grenze: 0.004, vorgefunden: wert(nr), hinterlassen: null })),
      vorgefunden: urteile.includes('NichtBestanden') ? 'NichtBestanden' : urteile.length > 0 ? 'Bestanden' : null,
    },
  } as unknown as Vorgangsausgabe
}
/** Antworten der Reihe nach; die Eingaben stehen in `rufe`. */
function server(...antworten: (Vorgangsausgabe | ApiError | Promise<Vorgangsausgabe>)[]) {
  const rufe: Eingabe[] = []
  const sende = async (_: string, e: object) => {
    rufe.push(e as Eingabe)
    const a = antworten.shift()
    if (a === undefined) throw new Error('Unerwartete Sendung')
    if (a instanceof ApiError) throw a
    return a
  }
  return { rufe, sende }
}
const tippe = (s: Messsitzung, feld: string, text: string) => { s.setze(feld, text); s.verlasse(feld) }
const ruhe = (s: Messsitzung) => vi.waitFor(() => expect(s.stand().laeuft).toBe(false))
const nie = () => undefined

describe('Zahlen am Tablet', () => {
  it.each([['25,001', 25.001], ['  25 ', 25], ['-0,5', -0.5], ['−20', -20], [',5', 0.5], ['+3', 3], ['', null], ['100,03', 100.03]])('„%s“', (text, n) => expect(messzahl(text)).toBe(n))
  it('deutet einen Punkt nie, auch nicht als Tausenderpunkt', () => {
    for (const t of ['25.001', '1.000', '1.000,5', '25,0,1', '2 5', 'x', '-', ',']) expect(messzahl(t)).toBeNaN()
    expect(messmeldung('25.001')).toBe('Bitte Komma verwenden: 25,001.')
  })
  it.each([['0,002', '-0,002'], ['-0,002', '0,002'], ['−5', '5'], ['+5', '-5'], ['', '-'], ['-', ''], [' 0 ', '-0'], ['0.5', '-0.5']])('Vorzeichen von „%s“ gewechselt: „%s“', (vorher, nachher) => expect(vorzeichen(vorher)).toBe(nachher))
  it('zeigt so viele Stellen wie das Gerät und schneidet nie ab', () => {
    expect(messtext(25, 3)).toBe('25,000')
    expect(messtext(25.0015, 3)).toBe('25,0015')
    expect(messtext(1234.5)).toBe('1234,5')
    expect(messtext(0.0000005)).toBe('0,0000005')
    expect(messzahl(messtext(1234.5))).toBe(1234.5)
    expect([abweichungstext(0.005, 3), abweichungstext(-0.001, 3), abweichungstext(0, 3)]).toEqual(['+0,005', '-0,001', '0,000'])
  })
})

describe('Scannen', () => {
  it.each([['PMPM-00001', 'PM-00001'], ['25,00pmpm-00001', 'PM-00001'], ['PMPMß00001', 'PM-00001'], ['PMBM-00007', 'BM-00007'], ['PM-00001', null], ['WKWK-000001', null], ['100,03', null]])('%s', (getippt, nummer) => expect(scanPruefmittel(getippt)).toBe(nummer))
  it.each([['PMPM-00001', 'PM-00001'], [' pm-00001 ', 'PM-00001'], ['PMLehre_7', 'Lehre_7'], ['Lehre_7', 'Lehre_7']])('Nummer aus „%s“', (text, nummer) => expect(pruefmittelnummer(text)).toBe(nummer))
})

describe('Sichern', () => {
  it('sendet beim Verlassen, eins nach dem anderen und mit der neuen Version; Halbgetipptes bleibt da', async () => {
    let antworte = (_: Vorgangsausgabe) => undefined as void
    const { rufe, sende } = server(new Promise((r) => { antworte = r }), ausgabe(3, { 1: [25.001], 2: [50] }))
    const s = new Messsitzung(ausgabe(1), 3, sende, nie)
    s.setze('vorgefunden1', '25,001')
    expect(rufe).toHaveLength(0)
    s.verlasse('vorgefunden1')
    s.setze('vorgefunden2', '5')
    antworte(ausgabe(2, { 1: [25.001] }))
    await ruhe(s)
    expect(rufe).toHaveLength(1)
    expect(s.stand().form).toMatchObject({ vorgefunden1: '25,001', vorgefunden2: '5' })
    tippe(s, 'vorgefunden2', '50')
    await ruhe(s)
    expect(rufe[1]).toMatchObject({ version: 2, schritt: 'Messen', werte: [{ nr: 1, vorgefunden: 25.001 }, { nr: 2, vorgefunden: 50 }] })
    expect(s.stand().form.vorgefunden2).toBe('50,000')
    expect(s.ungesichert).toBe(false)
  })

  it('Halbgetipptes geht auch dann nicht mit, wenn ein anderes Feld gesendet wird', async () => {
    let antworte = (_: Vorgangsausgabe) => undefined as void
    const { rufe, sende } = server(new Promise((r) => { antworte = r }), ausgabe(3, { 1: [25] }, { temperatur: 20 }))
    const s = new Messsitzung(ausgabe(1), 0, sende, nie)
    tippe(s, 'vorgefunden1', '25')
    tippe(s, 'temperatur', '20')
    s.setze('vorgefunden2', '5')
    antworte(ausgabe(2, { 1: [25] }))
    await ruhe(s)
    expect(rufe).toHaveLength(2)
    expect(rufe[1]).toMatchObject({ version: 2, temperatur: 20, werte: [{ vorgefunden: 25 }, { vorgefunden: null }] })
    expect(s.stand().form.vorgefunden2).toBe('5')
  })

  it('Wer ohne Verbindung weiter misst: Auch dann geht zuerst dieselbe Sendung hinaus', async () => {
    const { rufe, sende } = server(new ApiError(0, 'weg'), ausgabe(2, { 1: [25] }), ausgabe(3, { 1: [25], 2: [50] }))
    const s = new Messsitzung(ausgabe(1), 0, sende, nie)
    tippe(s, 'vorgefunden1', '25')
    await vi.waitFor(() => expect(s.stand()).toMatchObject({ ohneVerbindung: true, laeuft: false }))
    // Kam die erste doch an, wäre alles andere mit der alten Version ein Konflikt mit sich selbst.
    tippe(s, 'vorgefunden2', '50')
    await ruhe(s)
    expect(rufe[1]).toEqual(rufe[0])
    expect(rufe[2]).toMatchObject({ version: 2, werte: [{ vorgefunden: 25 }, { vorgefunden: 50 }] })
    expect(s.stand().konflikt).toBe(false)
  })

  it('ohne Antwort geht zuerst dieselbe Sendung noch einmal hinaus, dann das Neue', async () => {
    let nochmal = nie as () => void
    const { rufe, sende } = server(new ApiError(0, 'weg'), ausgabe(2, { 1: [25] }), ausgabe(3, { 1: [25], 2: [50] }))
    const s = new Messsitzung(ausgabe(1), 0, sende, (tun) => { nochmal = tun })
    tippe(s, 'vorgefunden1', '25')
    await vi.waitFor(() => expect(s.stand()).toMatchObject({ ohneVerbindung: true, laeuft: false }))
    s.setze('vorgefunden2', '50')
    expect(localStorage).toHaveLength(1)
    nochmal()
    await ruhe(s)
    expect(rufe[1]).toEqual(rufe[0])
    s.verlasse('vorgefunden2')
    await ruhe(s)
    expect(rufe[2]).toMatchObject({ version: 2, werte: [{ vorgefunden: 25 }, { vorgefunden: 50 }] })
    expect(s.stand().ohneVerbindung).toBe(false)
    expect(localStorage).toHaveLength(0)
  })

  it('Neuladen mitten im Messen: Ungesichertes kommt aus dem Browser zurück und geht hinaus', async () => {
    const erste = new Messsitzung(ausgabe(1), 0, server(new ApiError(0, 'weg')).sende, nie)
    tippe(erste, 'vorgefunden1', '25')
    await vi.waitFor(() => expect(erste.stand().ohneVerbindung).toBe(true))
    const { rufe, sende } = server(ausgabe(2, { 1: [25] }))
    const zweite = new Messsitzung(ausgabe(1), 0, sende, nie)
    expect(zweite.stand().form.vorgefunden1).toBe('25')
    zweite.weiter()
    await ruhe(zweite)
    expect(rufe[0]?.werte[0]?.vorgefunden).toBe(25)
    expect(localStorage).toHaveLength(0)
  })

  it('verlassen und wieder geöffnet: Die alte Sitzung sendet nicht mehr dazwischen und lässt den Speicher in Ruhe', async () => {
    let nochmal = nie as () => void
    const alt = server(new ApiError(0, 'weg'))
    const erste = new Messsitzung(ausgabe(1), 0, alt.sende, (tun) => { nochmal = tun })
    tippe(erste, 'vorgefunden1', '25')
    await vi.waitFor(() => expect(erste.stand()).toMatchObject({ ohneVerbindung: true, laeuft: false }))
    const neu = server(ausgabe(2, { 1: [25] }))
    const zweite = new Messsitzung(ausgabe(1), 0, neu.sende, nie)
    nochmal()
    zweite.weiter()
    await ruhe(zweite)
    expect([alt.rufe.length, neu.rufe.length]).toEqual([1, 1])
    expect(localStorage).toHaveLength(0)
  })

  it('Konflikt: Nach dem Neuladen gilt der fremde Wert, der eigene bleibt, wo dort noch nichts steht', async () => {
    const { rufe, sende } = server(new ApiError(409, 'Inzwischen geändert.', {}, 5), ausgabe(6, { 1: [25.002], 2: [50.001] }))
    const s = new Messsitzung(ausgabe(1), 0, sende, nie)
    s.setze('vorgefunden1', '25,001')
    tippe(s, 'vorgefunden2', '50,001')
    await vi.waitFor(() => expect(s.stand().konflikt).toBe(true))
    s.ladeNeu(ausgabe(5, { 1: [25.002] }))
    expect(s.stand()).toMatchObject({ konflikt: false, verdraengt: ['vorgefunden1'], form: { vorgefunden1: '25,002', vorgefunden2: '50,001' } })
    await ruhe(s)
    expect(rufe[1]).toMatchObject({ version: 5, werte: [{ vorgefunden: 25.002 }, { vorgefunden: 50.001 }] })
  })

  it('was keine Zahl ist oder der Server ablehnt, hält die anderen Werte nicht auf', async () => {
    const { rufe, sende } = server(ausgabe(2, { 2: [50] }), new ApiError(400, 'x', { temperatur: 'Bitte zwischen -20 und 60.' }))
    const s = new Messsitzung(ausgabe(1), 0, sende, nie)
    tippe(s, 'vorgefunden1', '25.001')
    expect(s.stand().fehler.vorgefunden1).toContain('25,001')
    tippe(s, 'vorgefunden2', '50')
    await ruhe(s)
    expect(rufe[0]?.werte).toMatchObject([{ vorgefunden: null }, { vorgefunden: 50 }])
    tippe(s, 'temperatur', '205')
    await ruhe(s)
    expect(rufe).toHaveLength(2)
    expect(s.stand()).toMatchObject({ ablehnung: null, form: { vorgefunden1: '25.001', temperatur: '205' }, fehler: { temperatur: 'Bitte zwischen -20 und 60.' } })
    s.schliesse('Abschliessen')
    expect(rufe).toHaveLength(2)
    expect(s.stand().ablehnung).toContain('markierten Felder')
  })
})

describe('Abschließen', () => {
  it('direkt nach dem letzten Wert: erst das Urteil, bei „bestanden“ gleich weiter', async () => {
    const { rufe, sende } = server(ausgabe(3, { 1: [25], 2: [50] }), ausgabe(4, { 1: [25], 2: [50] }, { status: 'Abgeschlossen' }))
    const s = new Messsitzung(ausgabe(2, { 1: [25] }), 0, sende, nie)
    s.setze('vorgefunden2', '50')
    s.schliesse('Abschliessen')
    await ruhe(s)
    expect(rufe.map((r) => r.schritt)).toEqual(['Messen', 'Abschliessen'])
    expect(s.stand().a.vorgang.status).toBe('Abgeschlossen')
  })
  it('ist der letzte Wert durchgefallen, hält es an und zeigt ihn', async () => {
    const { rufe, sende } = server(ausgabe(3, { 1: [25], 2: [50.005, 'NichtBestanden'] }))
    const s = new Messsitzung(ausgabe(2, { 1: [25] }), 0, sende, nie)
    s.setze('vorgefunden2', '50,005')
    s.schliesse('Abschliessen')
    await ruhe(s)
    expect(rufe).toHaveLength(1)
    expect(s.stand().ablehnung).toContain('nicht bestanden')
  })
  it('doppelt angetippt sendet einmal; die Begründung bleibt beim Messen stehen und geht erst jetzt mit', async () => {
    const { rufe, sende } = server(ausgabe(3, { 1: [25], 2: [50] }, { temperatur: 20 }), ausgabe(4, { 1: [25], 2: [50] }, { status: 'Abgeschlossen' }))
    const s = new Messsitzung(ausgabe(2, { 1: [25], 2: [50] }), 0, sende, nie)
    tippe(s, 'entscheidungsgrund', 'nur grob')
    await ruhe(s)
    expect(rufe).toHaveLength(0)
    tippe(s, 'temperatur', '20')
    await ruhe(s)
    expect(s.stand().form.entscheidungsgrund).toBe('nur grob')
    s.schliesse('Abschliessen')
    s.schliesse('Abschliessen')
    await ruhe(s)
    expect(rufe).toHaveLength(2)
    expect(rufe[1]).toMatchObject({ schritt: 'Abschliessen', entscheidungsgrund: 'nur grob', temperatur: 20 })
  })
})

it('eigene Eingaben in einen neueren Stand: gleich eingetragen ist kein Widerspruch', () =>
  expect(setzeEin({ a: '1', b: '2', c: '3' }, { a: ['', '1'], b: ['2', '5'], c: ['', '4'], weg: ['', 'x'] })).toEqual({ form: { a: '1', b: '5', c: '3' }, verdraengt: ['c'] }))
