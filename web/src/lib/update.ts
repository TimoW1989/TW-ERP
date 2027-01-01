// Update über die Oberfläche (SPAM) unter /api/system/update: Seite des Systemverwalters und Hinweis an alle Angemeldeten.
import { useEffect, useRef, useState } from 'react'
import { anfrage, ApiError } from './api'

const U = '/api/system/update'

export type Laufstatus = 'geplant' | 'beauftragt' | 'erfolgreich' | 'rueckfall' | 'abgelehnt' | 'unveraendert' | 'abgebrochen' | 'verfallen'
export type Schritt = 'holen' | 'sichern' | 'stoppen' | 'migrieren' | 'starten' | 'pruefen' | 'rueckfall'

export interface Updatelauf {
  id: string
  von: string
  auf: string
  benutzer: string
  angelegtAm: string
  faelligAm: string
  status: Laufstatus
  schritt: Schritt | null
  beendetAm: string | null
  grund: string | null
}
/** sperrgrund: Klartext, warum sich die Version hier nicht einspielen lässt (z. B. lief noch nicht in Dev). */
export interface Updateversion { version: string; datum: string | null; kandidat: boolean; aenderungen: string[]; sperrgrund: string | null }
/** Nächtliche Sicherung: `zuletzt` = letzte gute, null = noch keine. */
export interface Sicherung { zuletzt: string | null; warnung: 'fehlt' | 'gescheitert' | 'zuAlt' | null }
/** Öffentliches Zertifikat, mit dem Browser TW-ERP erreichen. */
export interface Zertifikat { gueltigBis: string; warnung: 'ueberfaellig' | 'abgelaufen' | null }
export interface Updateseite {
  jetzt: string
  umgebung: 'prod' | 'dev' | null
  installiert: string
  dienst: 'bereit' | 'antwortetNicht' | 'fehlt' | 'nichtUnterstuetzt' | 'keineInstallation'
  dienstversion: string | null
  stoerung: string | null
  einrichtungsbefehl: string | null
  startsperre: string | null
  umgebungen: { kennung: 'prod' | 'dev'; aktiv: string | null; vorher: string | null }[]
  geprueft: string | null
  pruefversuch: string | null
  prueffehler: string | null
  /** Nur neuere als die installierte, neueste zuerst. */
  versionen: Updateversion[]
  lauf: Updatelauf | null
  protokoll: Updatelauf[]
  taeglichPruefen: boolean
  vorlaufMinuten: number
  /** null: nichts bekannt (Windows, älterer oder stummer Betriebsdienst). */
  sicherung: Sicherung | null
  /** null: nichts bekannt oder kein öffentliches Zertifikat. */
  zertifikat: Zertifikat | null
}
export interface HinweisLauf { status: 'geplant' | 'beauftragt'; auf: string; faelligAm: string; schritt: Schritt | null }
export interface Hinweis { jetzt: string; version: string; lauf: HinweisLauf | null; /** Nur bei einer Warnung und nur für Systemverwalter mit dem Recht für Updates. */ sicherung: Sicherung | null; /** Ebenso. */ zertifikat: Zertifikat | null }

export const getUpdateseite = (signal?: AbortSignal) => anfrage<Updateseite>('GET', U, undefined, signal)
export const getHinweis = (signal?: AbortSignal) => anfrage<Hinweis>('GET', `${U}/hinweis`, undefined, signal)
export const updateStarten = (e: { version: string; vorlaufMinuten: number; passwort: string }) => anfrage<Updatelauf>('POST', U, e)
export const updateAbbrechen = () => anfrage<void>('POST', `${U}/abbrechen`)
export const versionenPruefen = () => anfrage<void>('POST', `${U}/pruefen`)
export const einstellungenSichern = (e: { taeglichPruefen: boolean; vorlaufMinuten: number }) => anfrage<void>('PUT', `${U}/einstellungen`, e)

export const VORLAUF_MAX = 120

export const SCHRITTE: readonly { schritt: Schritt; text: string }[] = [
  { schritt: 'holen', text: 'Paket laden und Prüfsumme vergleichen' },
  { schritt: 'sichern', text: 'Datenbank sichern' },
  { schritt: 'stoppen', text: 'TW-ERP anhalten' },
  { schritt: 'migrieren', text: 'Datenbank anpassen' },
  { schritt: 'starten', text: 'Neue Version starten' },
  { schritt: 'pruefen', text: 'Prüfen, ob alles läuft' },
]

export const ERGEBNIS: Record<Laufstatus, { text: string; ton: 'neutral' | 'information' | 'positive' | 'warning' | 'negative' }> = {
  geplant: { text: 'Geplant', ton: 'information' },
  beauftragt: { text: 'Läuft', ton: 'information' },
  erfolgreich: { text: 'Erfolgreich', ton: 'positive' },
  rueckfall: { text: 'Zurückgesetzt', ton: 'negative' },
  abgelehnt: { text: 'Abgelehnt', ton: 'warning' },
  unveraendert: { text: 'Nicht eingespielt', ton: 'warning' },
  abgebrochen: { text: 'Abgebrochen', ton: 'neutral' },
  verfallen: { text: 'Nicht gestartet', ton: 'warning' },
}

const ZEIT = new Intl.DateTimeFormat('de-DE', { dateStyle: 'short', timeStyle: 'short' })
export const zeit = (iso: string | null) => (iso ? ZEIT.format(new Date(iso)) : '–')

const SICHERUNGSWARNUNG = {
  fehlt: 'Es gibt noch keine nächtliche Sicherung.',
  gescheitert: 'Die nächtliche Sicherung ist gescheitert.',
  zuAlt: 'Die nächtliche Sicherung ist ausgefallen.',
} as const

/** Warnung zur nächtlichen Sicherung in Klartext; null, wenn es nichts zu warnen gibt. */
export function sicherungswarnung(s: Sicherung | null | undefined): { titel: string; text: string } | null {
  if (!s?.warnung) return null
  return { titel: SICHERUNGSWARNUNG[s.warnung], text: s.zuletzt ? `Die letzte gute ist vom ${zeit(s.zuletzt)}.` : s.warnung === 'fehlt' ? '' : 'Eine gute gibt es noch nicht.' }
}

/** Warnung zum Zertifikat in Klartext, bevor Browser warnen; null, wenn es nichts zu warnen gibt. */
export function zertifikatwarnung(z: Zertifikat | null | undefined): { titel: string; text: string } | null {
  if (!z?.warnung) return null
  return z.warnung === 'abgelaufen'
    ? { titel: 'Das Zertifikat ist abgelaufen.', text: `Es galt bis ${zeit(z.gueltigBis)}. Browser warnen vor der Verbindung oder öffnen TW-ERP nicht mehr.` }
    : { titel: 'Das Zertifikat läuft bald ab.', text: `Es gilt noch bis ${zeit(z.gueltigBis)}, die Verlängerung ist überfällig. Danach warnen Browser vor der Verbindung.` }
}

/** „in 5 Minuten“; ändert sich höchstens einmal je Minute, damit Vorleseprogramme nicht dauernd sprechen. */
export function restzeit(faelligAm: string, jetzt: number): string {
  const minuten = Math.ceil((Date.parse(faelligAm) - jetzt) / 60_000)
  if (minuten <= 0) return 'gleich'
  // Ab 60 s Rest: die angefangene Minute zählt noch voll, darunter „weniger als eine“.
  if (Date.parse(faelligAm) - jetzt < 60_000) return 'in weniger als einer Minute'
  return minuten === 1 ? 'in einer Minute' : `in ${minuten} Minuten`
}

/** Ab der Sicherung gingen neue Eingaben bei einem Rückfall verloren: Seite sperren. Beim Laden des Pakets darf noch gesichert werden. */
export const sperrt = (lauf: HinweisLauf | null) => lauf?.status === 'beauftragt' && lauf.schritt !== null && lauf.schritt !== 'holen'

/**
 * Was der Benutzer sieht. `getrennt`: der Server antwortet nicht, obwohl ein Update läuft (Neustart). `neu`: es läuft eine andere
 * Version als beim Laden der Seite. `zurueck`: das Update ist vorbei, die Version gleich geblieben.
 */
export type Anzeige =
  | { art: 'keine' }
  | { art: 'geplant'; lauf: HinweisLauf }
  | { art: 'beginnt'; lauf: HinweisLauf }
  | { art: 'gesperrt'; lauf: HinweisLauf; getrennt: boolean; seit: number }
  | { art: 'neu'; version: string }
  | { art: 'zurueck'; auf: string }

/** Nächste Anzeige aus einer Antwort; null = Server nicht erreichbar. */
export function naechste(alt: Anzeige, antwort: Hinweis | null, geladen: string, jetzt: number): Anzeige {
  if (!antwort) {
    if (alt.art === 'gesperrt') return alt.getrennt ? alt : { ...alt, getrennt: true }
    // Zwischen zwei Abfragen kann das Anhalten schon geschehen sein.
    if (alt.art === 'beginnt' || (alt.art === 'geplant' && Date.parse(alt.lauf.faelligAm) <= jetzt)) return { art: 'gesperrt', lauf: { ...alt.lauf, status: 'beauftragt' }, getrennt: true, seit: jetzt }
    return alt
  }
  const { lauf } = antwort
  if (lauf && sperrt(lauf)) return { art: 'gesperrt', lauf, getrennt: false, seit: alt.art === 'gesperrt' ? alt.seit : jetzt }
  if (lauf) return { art: lauf.status === 'geplant' ? 'geplant' : 'beginnt', lauf }
  if (antwort.version !== geladen) return { art: 'neu', version: antwort.version }
  if (alt.art === 'gesperrt' || alt.art === 'beginnt') return { art: 'zurueck', auf: alt.lauf.auf }
  return alt.art === 'zurueck' ? alt : { art: 'keine' }
}

/** Abstand bis zur nächsten Abfrage in ms. */
export function abstand(anzeige: Anzeige, jetzt: number): number {
  switch (anzeige.art) {
    case 'gesperrt':
    case 'beginnt': return 1_500
    case 'geplant': return Math.min(10_000, Math.max(1_500, Date.parse(anzeige.lauf.faelligAm) - jetzt))
    default: return 20_000
  }
}

const NEU_FRAGEN = 'tw-erp:updatehinweis'
/** Hinweis sofort neu abfragen (nach Starten oder Abbrechen auf derselben Seite). */
export const hinweisAktualisieren = () => { window.dispatchEvent(new Event(NEU_FRAGEN)) }

/** Fragt den Hinweis regelmäßig ab. `geladen` = Version, mit der diese Seite geladen wurde; `uhr` = Abweichung zur Serverzeit. */
export function useUpdatehinweis(geladen: string): { anzeige: Anzeige; uhr: number; sicherung: Sicherung | null; zertifikat: Zertifikat | null; schliessen: () => void } {
  const [sicherung, setSicherung] = useState<Sicherung | null>(null)
  const [zertifikat, setZertifikat] = useState<Zertifikat | null>(null)
  const [anzeige, setAnzeige] = useState<Anzeige>({ art: 'keine' })
  const [uhr, setUhr] = useState(0)
  const stand = useRef(anzeige)
  const erste = useRef(geladen)
  useEffect(() => {
    const ctrl = new AbortController()
    let zeit: ReturnType<typeof setTimeout> | undefined
    const setze = (neu: Anzeige) => { stand.current = neu; setAnzeige(neu) }
    const frage = async () => {
      let antwort: Hinweis | null = null
      let unklar = false
      try {
        antwort = await getHinweis(ctrl.signal)
        setUhr(Date.parse(antwort.jetzt) - Date.now())
        setSicherung(antwort.sicherung)
        setZertifikat(antwort.zertifikat)
      } catch (e) {
        // 0 = keine Verbindung, 502–504 = Proxy vor dem angehaltenen Server; alles andere sagt nichts über das Update.
        unklar = !(e instanceof ApiError && (e.status === 0 || (e.status >= 502 && e.status <= 504)))
      }
      if (ctrl.signal.aborted) return
      if (!unklar) setze(naechste(stand.current, antwort, erste.current, Date.now()))
      clearTimeout(zeit)
      zeit = setTimeout(() => void frage(), abstand(stand.current, Date.now()))
    }
    void frage()
    const sofort = () => { clearTimeout(zeit); void frage() }
    window.addEventListener(NEU_FRAGEN, sofort)
    return () => { ctrl.abort(); clearTimeout(zeit); window.removeEventListener(NEU_FRAGEN, sofort) }
  }, [])
  return { anzeige, uhr, sicherung, zertifikat, schliessen: () => { stand.current = { art: 'keine' }; setAnzeige({ art: 'keine' }) } }
}

/** Uhrzeit, die im angegebenen Abstand weiterläuft (Countdown). */
export function useJetzt(aktiv: boolean, abstandMs = 1_000): number {
  const [jetzt, setJetzt] = useState(() => Date.now())
  useEffect(() => {
    if (!aktiv) return
    const t = setInterval(() => setJetzt(Date.now()), abstandMs)
    return () => clearInterval(t)
  }, [aktiv, abstandMs])
  return jetzt
}
