// Dokumente (Modul dms) an einem Objekt: auflisten, ablegen, neue Version, Art, entfernen. Wer was darf, sagt der Server je Objekt.
import { anfrage, ApiError } from './api'
import { formatNumber } from './format'

const DMS = '/api/dms'

/** Neutraler Verweis auf das Objekt; Schlüssel fachlich, z. B. „50000001/B“ oder „1000“. */
export interface Objektbezug { modul: string; objektart: string; schluessel: string }

export const indexbezug = (artikel: string, index: string): Objektbezug => ({ modul: 'material', objektart: 'Artikelindex', schluessel: `${artikel}/${index}` })
export const kalkulationsbezug = (nummer: number): Objektbezug => ({ modul: 'kalkulation', objektart: 'Kalkulation', schluessel: String(nummer) })

export const partnerbezug = (nummer: string): Objektbezug => ({ modul: 'partner', objektart: 'Partner', schluessel: nummer })
/** Alle Versionen einer Preisliste teilen sich die Dokumente. */
export const preislistenbezug = (nummer: string): Objektbezug => ({ modul: 'preise', objektart: 'Preisliste', schluessel: nummer })

export type Dokumentart = 'Zeichnung' | 'Step' | 'Zeugnis' | 'EMail' | 'Sonstiges' | 'Angebot' | 'Bestellung' | 'Auftragsbestaetigung' | 'Reklamationsbericht'
export const DOKUMENTART: Readonly<Record<Dokumentart, string>> = { Zeichnung: 'Zeichnung', Step: 'STEP', Zeugnis: 'Zeugnis', EMail: 'E-Mail', Sonstiges: 'Sonstiges', Angebot: 'Angebot', Bestellung: 'Bestellung', Auftragsbestaetigung: 'Auftragsbestätigung', Reklamationsbericht: '8D-Bericht' }
/** Ausgegebene Belege legt nur das System ab; danach ändert, ersetzt oder entfernt sie niemand mehr. */
export const istBeleg = (art: Dokumentart) => art === 'Angebot' || art === 'Auftragsbestaetigung' || art === 'Reklamationsbericht'

export interface Dokumentversion {
  nummer: number
  dateiname: string
  groesse: number
  /** Im Browser anzeigbar (PDF, Bild), sonst nur herunterladen. */
  ansicht: boolean
  abgelegtAm: string
  abgelegtVon: string
  grund: string | null
}
export interface Dokument {
  id: string
  art: Dokumentart
  dateiname: string
  /** Für Ändern, Entfernen und neue Version (Konflikterkennung). */
  stand: number
  versionen: Dokumentversion[]
  entfernt: { am: string; von: string; grund: string | null } | null
}
export interface Dokumentliste {
  objekt: { bezeichnung: string; darfAblegen: boolean; darfEntfernen: boolean; /** z. B. „Index B ist freigegeben“ */ festgeschrieben: string | null; darfFestesAendern: boolean }
  dokumente: Dokument[]
}
export interface Dokumentstamm { maxMegabyte: number; endungen: string[] }
export interface Ablageantwort { befund: 'Angelegt' | 'NeueVersion' | 'Vorhanden'; id: string; art: Dokumentart; version: number; dateiname: string }

export const getDokumente = (o: Objektbezug, entfernte = false, signal?: AbortSignal) =>
  anfrage<Dokumentliste>('GET', `${DMS}/dokumente?${new URLSearchParams({ ...o, ...(entfernte ? { entfernte: 'true' } : {}) }).toString()}`, undefined, signal)
export const getDokumentstamm = (signal?: AbortSignal) => anfrage<Dokumentstamm>('GET', `${DMS}/stamm`, undefined, signal)
export const updateDokumentart = (d: Dokument, art: Dokumentart, grund: string | null = null) => anfrage<Dokument>('PUT', `${DMS}/dokumente/${d.id}`, { art, stand: d.stand, grund })
export const entferneDokument = (d: Dokument, grund: string) => anfrage<Dokument>('POST', `${DMS}/dokumente/${d.id}/entfernen`, { stand: d.stand, grund })
export const inhaltUrl = (id: string, version: number, ansicht = false) => `${DMS}/dokumente/${id}/versionen/${version}/inhalt${ansicht ? '?ansicht=true' : ''}`

/** Block, den der Server auf einmal liest; größere lehnt er ab. */
export const BLOCK = 128 * 1024

/** Dateiinhalt als Base64, ohne den Vorspann der Daten-URL. */
export const alsBase64 = (teil: Blob) => new Promise<string>((fertig, fehler) => {
  const leser = new FileReader()
  leser.onload = () => { const s = String(leser.result); fertig(s.slice(s.indexOf(',') + 1)) }
  leser.onerror = () => fehler(new ApiError(0, 'nicht lesbar (Ordner, gesperrt oder inzwischen verschoben)'))
  leser.readAsDataURL(teil)
})

/** Anfrage zum Ablegen: Angaben zuerst, dann der Inhalt in Blöcken – so prüft der Server Rechte und Typ, bevor er alles empfängt. */
export async function ablageinhalt(o: Objektbezug, datei: File, zusatz: { dokument?: string; stand?: number; grund?: string; art?: Dokumentart } = {}): Promise<Blob> {
  const teile: string[] = [JSON.stringify({ ...o, dateiname: datei.name, ...zusatz }).slice(0, -1), ',"bloecke":[']
  for (let i = 0; i < datei.size; i += BLOCK) teile.push(`${i ? ',' : ''}"${await alsBase64(datei.slice(i, i + BLOCK))}"`)
  return new Blob([...teile, ']}'], { type: 'application/json' })
}

export const lege = async (o: Objektbezug, datei: File, ziel: Dokument | null = null, grund: string | null = null, art: Dokumentart | null = null) =>
  anfrage<Ablageantwort>('POST', `${DMS}/dokumente`, await ablageinhalt(o, datei, { ...(ziel ? { dokument: ziel.id, stand: ziel.stand } : {}), ...(grund ? { grund } : {}), ...(art && !ziel ? { art } : {}) }))

/** Was sich vor dem Übertragen sagen lässt; geprüft wird am Server. */
export function vorpruefung(datei: Pick<File, 'name' | 'size'>, stamm: Dokumentstamm | null): string | null {
  if (!stamm) return null
  const endung = /\.[^.]+$/.exec(datei.name)?.[0].toLowerCase() ?? ''
  if (!stamm.endungen.includes(endung)) return `${datei.name}: ${endung ? `Dateien mit der Endung ${endung}` : 'Dateien ohne Endung'} werden nicht angenommen.`
  if (datei.size === 0) return `${datei.name} ist leer.`
  if (datei.size > stamm.maxMegabyte * 1024 * 1024) return `${datei.name} ist größer als ${stamm.maxMegabyte} MB.`
  return null
}

/** „52 KB“, „3,4 MB“. */
export function groesseText(bytes: number): string {
  if (bytes < 1024) return `${bytes} Byte`
  const kb = bytes / 1024
  return kb < 1000 ? `${formatNumber(Math.round(kb), 0)} KB` : `${formatNumber(kb / 1024, 1)} MB`
}

/**
 * Dateien aus der Zwischenablage. Mit Text dabei (Zellen aus einer Tabelle, Absätze) ist die Datei nur ein Abbild davon: dann gilt der Text.
 * Bildschirmfotos heißen immer „image.png“ und bekämen sonst lauter Versionen desselben Dokuments; sie erhalten Datum und Uhrzeit.
 */
export function ausZwischenablage(daten: Pick<DataTransfer, 'files' | 'types'> | null, jetzt = new Date()): File[] {
  if (!daten || daten.types.includes('text/plain')) return []
  const zwei = (n: number) => String(n).padStart(2, '0')
  const zeit = `${jetzt.getFullYear()}-${zwei(jetzt.getMonth() + 1)}-${zwei(jetzt.getDate())} ${zwei(jetzt.getHours())}-${zwei(jetzt.getMinutes())}-${zwei(jetzt.getSeconds())}`
  return [...daten.files].map((f, i) => (/^image\.(png|jpe?g)$/i.test(f.name) ? new File([f], `Einfügung ${zeit}${i ? ` ${i + 1}` : ''}${f.name.slice(5)}`, { type: f.type }) : f))
}

export interface Ablagebilanz { angelegt: string[]; versionen: string[]; vorhanden: string[]; fehler: string[] }
export const leereBilanz = (): Ablagebilanz => ({ angelegt: [], versionen: [], vorhanden: [], fehler: [] })

/** Meldung nach dem Ablegen; Fehler stehen vorn. */
export function bilanzText(b: Ablagebilanz): { tone: 'positive' | 'information' | 'warning' | 'negative'; title: string; text: string } {
  const erfolg = [
    b.angelegt.length === 1 ? `${b.angelegt[0]} abgelegt.` : b.angelegt.length ? `${b.angelegt.length} Dokumente abgelegt.` : '',
    ...b.versionen.map((v) => `${v}.`),
    b.vorhanden.length === 1 ? `${b.vorhanden[0]} liegt hier schon, nichts geändert.` : b.vorhanden.length ? `${b.vorhanden.length} Dateien liegen hier schon.` : '',
  ].filter(Boolean)
  if (b.fehler.length) return { tone: erfolg.length ? 'warning' : 'negative', title: b.fehler.length === 1 ? 'Eine Datei nicht abgelegt.' : `${b.fehler.length} Dateien nicht abgelegt.`, text: [...b.fehler, ...erfolg].join(' ') }
  return { tone: b.angelegt.length + b.versionen.length ? 'positive' : 'information', title: erfolg[0] ?? '', text: erfolg.slice(1).join(' ') }
}

/**
 * Dateien nacheinander ablegen. Verlangt der Server eine Begründung (freigegebener Index), fragt `frageGrund` einmal für alle;
 * null = abgebrochen. Ein Fehler hält die übrigen Dateien nicht auf.
 */
export async function legeAlle(o: Objektbezug, dateien: readonly File[], { ziel = null, stamm = null, art = null, frageGrund, onFortschritt }: {
  ziel?: Dokument | null
  stamm?: Dokumentstamm | null
  /** Dokumentart der neuen Dateien; ohne Angabe schließt der Server aus dem Dateinamen. */
  art?: Dokumentart | null
  frageGrund?: (text: string) => Promise<string | null>
  onFortschritt?: (nr: number, name: string) => void
} = {}): Promise<Ablagebilanz> {
  const bilanz = leereBilanz()
  let grund: string | null = null
  for (const [i, datei] of dateien.entries()) {
    onFortschritt?.(i + 1, datei.name)
    const vorab = vorpruefung(datei, stamm)
    if (vorab) { bilanz.fehler.push(vorab); continue }
    try {
      let r: Ablageantwort
      try {
        r = await lege(o, datei, ziel, grund, art)
      } catch (e) {
        if (!(e instanceof ApiError) || !e.fields.grund || grund || !frageGrund) throw e
        grund = await frageGrund(e.fields.grund)
        if (grund === null) { bilanz.fehler.push(`${datei.name}: abgebrochen.`); continue }
        r = await lege(o, datei, ziel, grund, art)
      }
      if (r.befund === 'Vorhanden') bilanz.vorhanden.push(r.dateiname)
      else if (r.befund === 'NeueVersion') bilanz.versionen.push(`${r.dateiname} ist jetzt Version ${r.version}`)
      else bilanz.angelegt.push(r.dateiname)
    } catch (e) {
      if (!(e instanceof ApiError)) throw e
      bilanz.fehler.push(e.message.startsWith(datei.name) ? e.message : `${datei.name}: ${e.message}`)
    }
  }
  return bilanz
}
