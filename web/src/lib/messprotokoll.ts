// Messprotokoll am Tablet (PM11): Aufrufe, Eingaben und das Sichern im Hintergrund. Abweichung, Auslastung und Urteil rechnet nur der Server.
import { anfrage, ApiError, fehlertext, ungewiss } from './api'
import type { Punkturteil, Vorgangsausgabe } from './pruefmittel'
import type { BadgeTone } from '../components/StatusBadge'

const API = '/api/pruefmittel'
const vorgang = (nummer: string) => `${API}/kalibrierungen/${encodeURIComponent(nummer)}`

export type Schritt = 'Messen' | 'Einreichen' | 'Abschliessen'
/** Angefangenes Protokoll. */
export interface Protokollzeile { vorgang: string; pruefmittel: string; bezeichnung: string; von: string; am: string; gemessen: number; punkte: number }

export const getProtokolle = (signal?: AbortSignal) => anfrage<Protokollzeile[]>('GET', `${API}/protokolle`, undefined, signal)
/** Beginnt das Protokoll oder setzt das angefangene fort. */
export const beginneProtokoll = (pruefmittel: string, normal: string) => anfrage<Vorgangsausgabe>('POST', `${API}/pruefmittel/${encodeURIComponent(pruefmittel)}/protokoll`, { normal })
export const sichereProtokoll = (nummer: string, eingabe: object) => anfrage<Vorgangsausgabe>('PUT', `${vorgang(nummer)}/protokoll`, eingabe)
export const nimmNormal = (nummer: string, normal: string) => anfrage<Vorgangsausgabe>('POST', `${vorgang(nummer)}/normale`, { nummer: normal })
export const entferneNormal = (nummer: string, normal: string) => anfrage<Vorgangsausgabe>('DELETE', `${vorgang(nummer)}/normale/${encodeURIComponent(normal)}`)
/** Was mit einem durchgefallenen Prüfmittel geschieht; ohne Sperre verlangt der Server einen Grund. */
export type Entscheidung = { sperren: true } | { sperren: false; grund: string }
export const verwirfProtokoll = (nummer: string, version: number, entscheidung?: Entscheidung) => anfrage<Vorgangsausgabe>('POST', `${vorgang(nummer)}/verwerfen`, { version, ...entscheidung })

export const PUNKTURTEIL: Readonly<Record<Punkturteil, { text: string; tone: BadgeTone }>> = { Bestanden: { text: 'Bestanden', tone: 'positive' }, NichtEindeutig: { text: 'Nicht eindeutig', tone: 'warning' }, NichtBestanden: { text: 'Nicht bestanden', tone: 'negative' } }

// ---- Scannen ----

/** Etikett eines Prüfmittels, wenn das zuletzt Getippte damit endet („PMPM-00001“, übernommene „PMBM-00007“). Ein Scanner mit amerikanischer Belegung schickt „ß“ statt „-“. */
export const scanPruefmittel = (getippt: string): string | null => /PM((?:PM|BM)-\d{5,})$/i.exec(getippt.replace(/ß/g, '-'))?.[1]?.toUpperCase() ?? null
/** Nummer aus einem Scan oder einer Eingabe von Hand. */
export const pruefmittelnummer = (text: string): string => { const t = text.trim().replace(/ß(?=\d)/g, '-'); return /^PM[^-]/i.test(t) ? t.slice(2) : /^[a-z]{2}-\d+$/i.test(t) ? t.toUpperCase() : t }

// ---- Zahlen ----

/**
 * Messwert mit Komma. Ein Punkt wird nie gedeutet: „25.001“ könnte fünfundzwanzig Millimeter oder fünfundzwanzigtausend heißen.
 * null = leer, NaN = keine Zahl.
 */
export function messzahl(text: string): number | null {
  const t = text.trim().replace(/−/g, '-')
  if (!t) return null
  return /^[+-]?(?:\d+(?:,\d+)?|,\d+)$/.test(t) ? Number(t.replace(',', '.')) : Number.NaN
}
/** Wechselt das Vorzeichen einer Eingabe, auch einer halben oder leeren; viele Zifferntastaturen haben kein Minus. */
export function vorzeichen(text: string): string {
  const t = text.trim().replace(/^−/, '-')
  return t.startsWith('-') ? t.slice(1) : `-${t.replace(/^\+/, '')}`
}
export function messmeldung(text: string): string {
  const t = text.trim()
  return /^[+-]?\d+\.\d+$/.test(t) ? `Bitte Komma verwenden: ${t.replace('.', ',')}.` : `„${t}“ ist keine Zahl.`
}
/** Gemessener Wert oder Vorgabe dafür aus einem Feld; null = leer oder falsch, dann steht die Meldung in `fehler`. Vorbelegt wird so ein Feld mit `messtext`. */
export function liesMass(text: string, feld: string, fehler: Partial<Record<string, string>>): number | null {
  const n = messzahl(text)
  if (!Number.isNaN(n)) return n
  fehler[feld] = messmeldung(text)
  return null
}
/** Ohne Tausenderpunkt und mit mindestens so vielen Stellen, wie das Gerät anzeigt: „25,000“. */
export function messtext(n: number | null | undefined, stellen = 0): string {
  if (n === null || n === undefined) return ''
  // Nicht `String(n)`: Aus 0,0000005 würde „5e-7“.
  const [ganz = '', nach = ''] = n.toLocaleString('en-US', { useGrouping: false, maximumFractionDigits: 12 }).split('.')
  const voll = nach.padEnd(stellen, '0')
  return voll ? `${ganz},${voll}` : ganz
}
export const abweichungstext = (n: number, stellen: number): string => `${n > 0 ? '+' : ''}${messtext(n, stellen)}`
/** Nachkommastellen, die eine Zahl braucht: 0,001 → 3. */
export const nachkommastellen = (n: number | null): number => (n === null ? 0 : (String(n).split('.')[1] ?? '').length)

/** „18 bis 22 °C“; leer ohne Vorgabe. */
export const temperaturvorgabe = (von: number | null, bis: number | null): string => (von === null && bis === null ? '' : von === null ? `bis ${messtext(bis)} °C` : bis === null ? `ab ${messtext(von)} °C` : `${messtext(von)} bis ${messtext(bis)} °C`)

// ---- Eingaben ----

/** Alle Felder als Text; die Messwerte heißen wie in den Fehlern des Servers `vorgefunden1`, `hinterlassen1`. */
export type Messform = Readonly<Record<string, string>>
export type Feldfehler = Readonly<Record<string, string>>
/** Nur hier geführt, bis jemand abschließt: Der Server kennt eine Entscheidung erst mit dem Urteil. */
const ERST_BEIM_ABSCHLUSS = 'entscheidungsgrund'
const istZahl = (feld: string) => /^(temperatur|feuchte|messunsicherheit|vorgefunden\d+|hinterlassen\d+)$/.test(feld)
const istMesswert = (feld: string) => /^(vorgefunden|hinterlassen)\d+$/.test(feld)

export function formAus(a: Vorgangsausgabe, stellen: number): Messform {
  const p = a.protokoll
  if (!p) return {}
  return {
    art: a.vorgang.art, pruefer: a.vorgang.pruefer ?? '', temperatur: messtext(p.temperatur), feuchte: messtext(p.feuchte), messunsicherheit: messtext(p.messunsicherheit), justiert: p.justiert ? 'ja' : '', rueckwirkung: a.vorgang.rueckwirkung ?? '', entscheidungsgrund: p.entscheidungsgrund ?? '', bemerkung: a.vorgang.bemerkung ?? '',
    ...Object.fromEntries(p.punkte.flatMap((x) => [[`vorgefunden${x.nr}`, messtext(x.vorgefunden?.ist, stellen)], [`hinterlassen${x.nr}`, messtext(x.hinterlassen?.ist, stellen)]])),
  }
}
/** Eingabe für den Server. Was keine Zahl ist, bleibt draußen: Dort gilt weiter der gesicherte Wert. */
export function zuEingabe(form: Messform, stand: Messform, version: number, schritt: Schritt): { eingabe: object; fehler: Feldfehler } {
  const fehler: Record<string, string> = {}
  const text = (k: string) => form[k]?.trim() || null
  const zahl = (k: string) => {
    const n = messzahl(form[k] ?? '')
    if (!Number.isNaN(n)) return n
    fehler[k] = messmeldung(form[k] ?? '')
    return messzahl(stand[k] ?? '')
  }
  const justiert = form.justiert === 'ja'
  const nummern = Object.keys(stand).filter((k) => k.startsWith('vorgefunden')).map((k) => Number(k.slice('vorgefunden'.length)))
  return {
    eingabe: {
      version, schritt, art: form.art, pruefer: text('pruefer'), temperatur: zahl('temperatur'), feuchte: zahl('feuchte'), messunsicherheit: zahl('messunsicherheit'), justiert, rueckwirkung: text('rueckwirkung'), bemerkung: text('bemerkung'), entscheidungsgrund: schritt === 'Abschliessen' ? text(ERST_BEIM_ABSCHLUSS) : null,
      werte: nummern.map((nr) => ({ nr, vorgefunden: zahl(`vorgefunden${nr}`), hinterlassen: justiert ? zahl(`hinterlassen${nr}`) : null })),
    },
    fehler,
  }
}

/** Ungesicherte Eingaben: je Feld der Wert, auf dem sie beruhen, und der eigene. */
export type Eigenes = Readonly<Record<string, readonly [alt: string, eigen: string]>>
export const eigenes = (form: Messform, stand: Messform): Eigenes => Object.fromEntries(Object.keys(stand).filter((k) => form[k] !== stand[k]).map((k) => [k, [stand[k] ?? '', form[k] ?? '']]))
/** Setzt eigene Eingaben in einen neueren Stand ein. Hat dort inzwischen jemand anderes etwas eingetragen, gilt das; das Feld steht in `verdraengt`. */
export function setzeEin(neu: Messform, eigen: Eigenes): { form: Messform; verdraengt: string[] } {
  const form: Record<string, string> = { ...neu }
  const verdraengt: string[] = []
  for (const [k, [alt, wert]] of Object.entries(eigen)) {
    if (!(k in neu) || neu[k] === wert) continue
    if (neu[k] === alt) form[k] = wert
    else verdraengt.push(k)
  }
  return { form, verdraengt }
}

const ablage = (nummer: string) => `tw-erp.messprotokoll.${nummer}`
function lege(nummer: string, eigen: Eigenes) {
  try {
    if (Object.keys(eigen).length === 0) localStorage.removeItem(ablage(nummer))
    else localStorage.setItem(ablage(nummer), JSON.stringify(eigen))
  } catch { /* Ohne Speicher im Browser bleibt das Sichern am Server. */ }
}
function hole(nummer: string): Eigenes {
  try { return JSON.parse(localStorage.getItem(ablage(nummer)) ?? '{}') as Eigenes } catch { return {} }
}

// ---- Sitzung ----

export interface Sitzungsstand {
  a: Vorgangsausgabe
  form: Messform
  /** Zuletzt vom Server bestätigt. */
  stand: Messform
  fehler: Feldfehler
  laeuft: boolean
  /** Der Server antwortet nicht; gesendet wird weiter, bis er es tut. */
  ohneVerbindung: boolean
  /** Jemand anderes hat dasselbe Protokoll geändert. */
  konflikt: boolean
  ablehnung: string | null
  verdraengt: readonly string[]
}
interface Sendung { eingabe: object; form: Messform; fehler: Feldfehler; schritt: Schritt; vorAbschluss: boolean }
interface Auftrag { tue: () => Promise<Vorgangsausgabe>; fertig: () => void; schlecht: (e: unknown) => void }
type Sender = (nummer: string, eingabe: object) => Promise<Vorgangsausgabe>
const WIEDERHOLEN_MS = 4000

/**
 * Ein offenes Protokoll auf diesem Gerät. Jeder Wert geht beim Verlassen seines Felds hinaus, eine Anfrage nach der anderen. Bleibt die Antwort aus, geht zuerst
 * genau dieselbe Sendung noch einmal hinaus: Der Server erkennt sie, falls sie doch angekommen war. Ungesichertes liegt zusätzlich im Browser und übersteht Neuladen und Absturz.
 */
export class Messsitzung {
  /** Zuletzt geöffnete Sitzung je Vorgang. Eine verlassene sendet ihren Rest noch, aber nur, solange niemand dasselbe Protokoll wieder offen hat. */
  static readonly #offene = new Map<string, Messsitzung>()
  #s: Sitzungsstand
  readonly #stellen: number
  readonly #sende: Sender
  readonly #spaeter: (tun: () => void) => void
  readonly #hoerer = new Set<() => void>()
  #offen: Sendung | null = null
  #auftraege: Auftrag[] = []
  #abschluss: Schritt | null = null
  /** Feld, in dem gerade getippt wird: Eine halbe Zahl geht nicht hinaus, auch wenn gerade eine andere Antwort kommt. */
  #tippt: string | null = null

  constructor(a: Vorgangsausgabe, stellen: number, sende: Sender = sichereProtokoll, spaeter: (tun: () => void) => void = (tun) => { setTimeout(tun, WIEDERHOLEN_MS) }) {
    this.#stellen = stellen
    this.#sende = sende
    this.#spaeter = spaeter
    const stand = formAus(a, stellen)
    const { form, verdraengt } = this.#inArbeit(a) ? setzeEin(stand, hole(a.vorgang.nummer)) : { form: stand, verdraengt: [] }
    this.#s = { a, form, stand, fehler: {}, laeuft: false, ohneVerbindung: false, konflikt: false, ablehnung: null, verdraengt }
    Messsitzung.#offene.set(this.nummer, this)
  }

  readonly abonniere = (h: () => void) => { this.#hoerer.add(h); return () => { this.#hoerer.delete(h) } }
  readonly stand = (): Sitzungsstand => this.#s
  get nummer() { return this.#s.a.vorgang.nummer }
  /** Eingaben, die der Server noch nicht hat. */
  get ungesichert() { return Object.keys(eigenes(this.#s.form, this.#s.stand)).some((k) => k !== ERST_BEIM_ABSCHLUSS) }

  get #abgeloest() { return Messsitzung.#offene.get(this.nummer) !== this }
  #inArbeit = (a: Vorgangsausgabe) => a.vorgang.status === 'InArbeit'
  #setze(teil: Partial<Sitzungsstand>) {
    this.#s = { ...this.#s, ...teil }
    if (this.#abgeloest) return
    if (this.#inArbeit(this.#s.a)) lege(this.nummer, eigenes(this.#s.form, this.#s.stand))
    else lege(this.nummer, {})
    this.#hoerer.forEach((h) => h())
  }

  /** Tippen; hinaus geht es erst beim Verlassen. */
  setze(feld: string, text: string) {
    this.#tippt = feld
    const { [feld]: _, ...fehler } = this.#s.fehler
    this.#setze({ form: { ...this.#s.form, [feld]: text }, fehler, ablehnung: null })
  }
  /** Feld verlassen: Zahl in die Schreibweise des Geräts bringen und sichern. */
  verlasse(feld: string) {
    if (this.#tippt === feld) this.#tippt = null
    const text = this.#s.form[feld] ?? ''
    const n = istZahl(feld) ? messzahl(text) : null
    if (istZahl(feld) && Number.isNaN(n)) { this.#setze({ fehler: { ...this.#s.fehler, [feld]: messmeldung(text) } }); return }
    const glatt = istZahl(feld) ? messtext(n, istMesswert(feld) ? this.#stellen : 0) : text.trim()
    if (glatt !== text) this.#setze({ form: { ...this.#s.form, [feld]: glatt } })
    void this.#laufe()
  }
  aendere(feld: string, wert: string) { this.setze(feld, wert); this.#tippt = null; void this.#laufe() }
  /** Ohne Justage gibt es keine zweite Spalte. */
  justiere(ja: boolean) {
    const leer = Object.fromEntries(Object.keys(this.#s.form).filter((k) => k.startsWith('hinterlassen')).map((k) => [k, '']))
    this.#setze({ form: { ...this.#s.form, ...leer, justiert: ja ? 'ja' : '' }, fehler: {}, ablehnung: null })
    void this.#laufe()
  }
  /** Einreichen, abschließen oder nach dem Einreichen weiter messen. */
  schliesse(schritt: Schritt) {
    const falsch = Object.keys(this.#s.fehler).filter((k) => istZahl(k))
    if (falsch.length > 0) { this.#setze({ ablehnung: 'Bitte zuerst die markierten Felder berichtigen.' }); return }
    this.#abschluss = schritt
    this.#tippt = null
    this.#setze({ fehler: {}, ablehnung: null })
    void this.#laufe()
  }
  /** Weiterer Schritt am selben Protokoll, z. B. ein Normal dazu; er reiht sich ein, damit er keinem Messwert die Version wegnimmt. */
  tue(was: () => Promise<Vorgangsausgabe>): Promise<void> {
    return new Promise((fertig, schlecht) => { this.#auftraege.push({ tue: was, fertig, schlecht }); void this.#laufe() })
  }
  /** Stand des Servers nach einem Konflikt; eigene Eingaben bleiben, wo dort noch derselbe Wert steht. */
  ladeNeu(a: Vorgangsausgabe) {
    this.#offen = null
    this.#abschluss = null
    const stand = formAus(a, this.#stellen)
    const { form, verdraengt } = this.#inArbeit(a) ? setzeEin(stand, eigenes(this.#s.form, this.#s.stand)) : { form: stand, verdraengt: Object.keys(eigenes(this.#s.form, this.#s.stand)) }
    this.#setze({ a, form, stand, fehler: {}, konflikt: false, ablehnung: null, verdraengt })
    void this.#laufe()
  }
  quittiere() { this.#setze({ ablehnung: null, verdraengt: [] }) }
  /** Nach dem Öffnen und sobald das Gerät wieder Netz hat. */
  readonly weiter = () => { void this.#laufe() }

  #naechste(): Sendung | null {
    const { form, stand, fehler, a } = this.#s
    const unbeurteilt = this.#inArbeit(a) && Object.keys(eigenes(form, stand)).some((k) => istZahl(k) || k === 'justiert')
    // Niemand schließt ab, ohne das Urteil zum letzten Wert gesehen zu haben: Es kommt zuerst, und nur ein gutes geht gleich weiter.
    const schritt = this.#abschluss && !unbeurteilt ? this.#abschluss : 'Messen'
    if (!this.#abschluss && (!this.#inArbeit(a) || !Object.keys(eigenes(form, stand)).some((k) => k !== ERST_BEIM_ABSCHLUSS && k !== this.#tippt && !fehler[k]))) return null
    // Vom Server schon einmal abgelehnt: draußen lassen, bis jemand das Feld ändert.
    const sendbar = Object.fromEntries(Object.keys(form).map((k) => [k, (fehler[k] || k === this.#tippt ? stand[k] : form[k]) ?? '']))
    const { eingabe, fehler: neu } = zuEingabe(sendbar, stand, a.vorgang.version, schritt)
    if (Object.keys(neu).length > 0) { this.#setze({ fehler: { ...fehler, ...neu } }); if (!this.#abschluss) return this.#naechste(); this.#abschluss = null; return null }
    return { eingabe, form: sendbar, fehler, schritt, vorAbschluss: this.#abschluss !== null && unbeurteilt }
  }

  #uebernimm(a: Vorgangsausgabe, gesendet: Sendung | null) {
    const { form, stand: vorher, fehler } = this.#s
    const stand = formAus(a, this.#stellen)
    // Was seit dem Senden getippt worden ist, bleibt.
    const behalten = (k: string) => (k === ERST_BEIM_ABSCHLUSS && a.vorgang.status !== 'Abgeschlossen') || (gesendet ? form[k] !== gesendet.form[k] : form[k] !== vorher[k])
    this.#setze({ a, stand, form: Object.fromEntries(Object.keys(stand).map((k) => [k, (behalten(k) ? form[k] : stand[k]) ?? ''])), fehler: a.vorgang.status === 'InArbeit' ? fehler : {}, ohneVerbindung: false })
  }

  async #laufe() {
    if (this.#s.laeuft || this.#s.konflikt || this.#abgeloest) return
    this.#setze({ laeuft: true })
    let nochmal = false
    while (!this.#s.konflikt && !this.#abgeloest) {
      const auftrag = this.#offen ? undefined : this.#auftraege[0]
      const sendung = auftrag ? null : (this.#offen ?? this.#naechste())
      if (!auftrag && !sendung) break
      this.#offen = sendung
      try {
        const a = auftrag ? await auftrag.tue() : await this.#sende(this.nummer, (sendung as Sendung).eingabe)
        this.#offen = null
        if (sendung && sendung.schritt === this.#abschluss && !sendung.vorAbschluss) this.#abschluss = null
        this.#uebernimm(a, sendung)
        if (auftrag) { this.#auftraege.shift(); auftrag.fertig() }
        if (sendung?.vorAbschluss) this.#haltAn(a)
      } catch (e) {
        if (ungewiss(e)) { this.#setze({ ohneVerbindung: true }); nochmal = true; break }
        this.#offen = null
        if (auftrag) { this.#auftraege.shift(); auftrag.schlecht(e); continue }
        if (!this.#lehneAb(e, sendung as Sendung)) break
      }
    }
    this.#setze({ laeuft: false })
    if (nochmal) this.#spaeter(() => void this.#laufe())
  }

  #haltAn(a: Vorgangsausgabe) {
    const p = a.protokoll
    if (!p || (p.fehlt.length === 0 && (p.justiert ? p.hinterlassen : p.vorgefunden) === 'Bestanden')) return
    this.#abschluss = null
    this.#setze({ ablehnung: p.fehlt.join(' ') || 'Der letzte Wert ist nicht bestanden. Bitte das Ergebnis ansehen und dann noch einmal antippen.' })
  }

  /** true: ohne die abgelehnten Felder weitermachen. */
  #lehneAb(e: unknown, sendung: Sendung): boolean {
    this.#abschluss = null
    if (e instanceof ApiError && e.status === 409 && e.aktuelleVersion !== null) { this.#setze({ konflikt: true }); return false }
    const felder = e instanceof ApiError ? e.fields : {}
    const texte = Object.values(felder)
    const eigen = Object.fromEntries(Object.entries(felder).filter(([k]) => k in this.#s.form))
    const messen = sendung.schritt === 'Messen'
    // Beim Messen steht die Meldung am Feld; beim Abschließen auch oben, das Feld kann weit weg sein.
    this.#setze({ fehler: { ...this.#s.fehler, ...eigen }, ablehnung: messen && Object.keys(eigen).length === texte.length && texte.length > 0 ? null : texte.join(' ') || fehlertext(e) })
    return messen && Object.keys(eigen).some((k) => !sendung.fehler[k])
  }
}
