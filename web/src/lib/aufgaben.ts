// Aufgaben (SBWP): Arbeitsvorrat der eigenen Rollen, Zähler der Kopfleiste und Aktionen. Was jemand sieht, entscheidet der Server
// nach dem Leserecht am Objekt; hier wird nichts nachgefiltert.
import { useEffect, useState } from 'react'
import { anfrage, beiSchreiben, type Aenderung, type Ich } from './api'
import { darf } from './benutzer'
import { formatDate, isoDate, WOCHENTAGE } from './datum'
import { listenUrl, type Listenseite } from './listenseite'
import { routeForTcode, type Route } from './router'

const BASIS = '/api/vorgang/aufgaben'
export const AUFGABEN_SEHEN = 'vorgang.aufgabe.sehen'
export const AUFGABEN_BEARBEITEN = 'vorgang.aufgabe.bearbeiten'

export type Aufgabenstatus = 'Offen' | 'InArbeit' | 'Zurueckgestellt' | 'Erledigt' | 'Zurueckgezogen'
export type Aufgabensicht = 'Meine' | 'Gruppe' | 'Alle'
export type Aufgabenstand = 'Offen' | 'Zurueckgestellt' | 'Abgeschlossen'

export interface Aufgabe {
  id: string
  typ: string
  typBezeichnung: string
  schluessel: string
  /** null: das Objekt gibt es nicht mehr oder dieser Benutzer darf es nicht sehen; leer: von Hand angelegt, ohne Objekt. */
  objekt: string | null
  /** Öffnet das Objekt, z. B. „MM05 50000005“. */
  transaktion: string | null
  text: string | null
  vomSystem: boolean
  rolle: string
  zustaendig: string | null
  meine: boolean
  frist: string
  /** Bis wann der Kunde es braucht; danach ist die Liste geordnet. */
  bedarf?: string | null
  ueberfaellig: boolean
  status: Aufgabenstatus
  wiedervorlageAm: string | null
  eskalationsstufe: number
  eskalationsRolle: string | null
  erstelltAm: string
  erledigtAm: string | null
  erledigtVon: string | null
  version: number
  /** Die Rückfrage dahinter: Beantwortet und gelesen wird sie, nicht die Aufgabe. */
  rueckfrage?: string | null
  /** Gehört jemandem, den der Benutzer gerade vertritt. */
  vertretung?: boolean
}
export interface Verlaufszeile { id: string; zeit: string; art: string; wer: string; vomSystem: boolean; text: string | null }
export interface Aufgabendetail { aufgabe: Aufgabe; erledigtSichSobald: string | null; bearbeitbar: boolean; verlauf: Verlaufszeile[] }
export interface Empfaenger { rollen: string[]; personen: { id: string; name: string; rollen: string[] }[] }
export type Aufgabenaktion = 'annehmen' | 'weitergeben' | 'zurueckstellen' | 'erledigen' | 'oeffnen' | 'kommentar'
export interface Aktionseingabe { version: number; kommentar?: string; bis?: string; rolle?: string; person?: string }

export const aufgabenUrl = (p: { suche?: string; sicht?: string; stand?: string; faellig?: string; bei?: string; sortierung?: string; seite?: number; groesse?: number }) => listenUrl(BASIS, p)
export const getAufgaben = (p: Parameters<typeof aufgabenUrl>[0], signal?: AbortSignal) => anfrage<Listenseite<Aufgabe>>('GET', aufgabenUrl(p), undefined, signal)
export const getAufgabe = (id: string, signal?: AbortSignal) => anfrage<Aufgabendetail>('GET', `${BASIS}/${id}`, undefined, signal)
export const getAufgabenAenderungen = (id: string, signal?: AbortSignal) => anfrage<Aenderung[]>('GET', `${BASIS}/${id}/aenderungen`, undefined, signal)
export const getEmpfaenger = (id: string, signal?: AbortSignal) => anfrage<Empfaenger>('GET', `${BASIS}/${id}/empfaenger`, undefined, signal)
export async function aufgabenaktion(id: string, aktion: Aufgabenaktion, e: Aktionseingabe): Promise<Aufgabendetail> {
  const r = await anfrage<Aufgabendetail>('POST', `${BASIS}/${id}/${aktion}`, e)
  aufgabenGeaendert()
  return r
}

export interface Handaufgabe { text: string; rolle?: string; person?: string; frist?: string; modul?: string; objektart?: string; schluessel?: string }
/** Wem sich eine Aufgabe geben lässt; am Objekt nur, wer es sehen darf. */
export const getHandempfaenger = (o: { modul?: string; objektart?: string }, signal?: AbortSignal) => anfrage<Empfaenger>('GET', listenUrl(`${BASIS}/empfaenger`, o), undefined, signal)
export async function legeAufgabeAn(eingabe: string, e: Handaufgabe): Promise<Aufgabendetail> {
  const r = await anfrage<Aufgabendetail>('POST', BASIS, { eingabe, ...e })
  aufgabenGeaendert()
  return r
}

// ---------- Vertretung ----------

const VERTRETUNGEN = '/api/vorgang/vertretungen'
export interface Vertretung { id: string; personId: string; person: string; vertreterId: string; vertreter: string; von: string; bis: string; laeuft: boolean; aenderbar: boolean; version: number }
export interface Vertretungsblatt { ich: string; fuerAndere: boolean; personen: Empfaenger['personen']; vertretungen: Vertretung[] }
export const getVertretungen = (signal?: AbortSignal) => anfrage<Vertretungsblatt>('GET', VERTRETUNGEN, undefined, signal)
export const legeVertretungAn = (e: { von: string; bis: string; vertreter: string; person?: string }) => anfrage<unknown>('POST', VERTRETUNGEN, e)
export const beendeVertretung = (v: Vertretung) => anfrage<unknown>('DELETE', `${VERTRETUNGEN}/${v.id}?version=${v.version}`)

export const STATUS_TEXT: Readonly<Record<Aufgabenstatus, string>> = { Offen: 'offen', InArbeit: 'in Arbeit', Zurueckgestellt: 'zurückgestellt', Erledigt: 'erledigt', Zurueckgezogen: 'zurückgezogen' }
export const VERLAUF_TEXT: Readonly<Record<string, string>> = {
  Angelegt: 'Angelegt', Angenommen: 'Angenommen', Weitergegeben: 'Weitergegeben', Zurueckgestellt: 'Zurückgestellt', Kommentar: 'Kommentar',
  Erledigt: 'Erledigt', Geoeffnet: 'Wieder geöffnet', Eskaliert: 'Eskaliert', Zurueckgezogen: 'Zurückgezogen',
}

/** Seite zum Objekt; null ohne Link (Objekt weg, Seite in dieser Version unbekannt). */
export const aufgabenziel = (a: Pick<Aufgabe, 'transaktion'>): Route | null => (a.transaktion ? routeForTcode(a.transaktion) : null)

const uhr = (d: Date) => `${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`

/** Frist, wie man sie sagt: „heute, 15:00“, „morgen, 09:30“, „Mo 28.12., 14:00“, weiter weg oder vorbei mit Jahr. */
export function fristText(iso: string, jetzt: Date = new Date()): string {
  const d = new Date(iso)
  const mittag = (x: Date) => new Date(x.getFullYear(), x.getMonth(), x.getDate(), 12).getTime()
  const tage = Math.round((mittag(d) - mittag(jetzt)) / 86_400_000)
  if (tage === 0) return `heute, ${uhr(d)}`
  if (tage === 1) return `morgen, ${uhr(d)}`
  if (tage === -1) return `gestern, ${uhr(d)}`
  const datum = formatDate(isoDate(d))
  return tage > 1 && tage < 7 ? `${WOCHENTAGE[(d.getDay() + 6) % 7] ?? ''} ${datum.slice(0, 6)}, ${uhr(d)}` : datum
}

/** Wer die Aufgabe hat: Person, sonst die Rolle; nach einer Eskalation auch die Rolle darüber. */
export const zustaendigText = (a: Pick<Aufgabe, 'rolle' | 'zustaendig' | 'eskalationsRolle'>): string => `${a.zustaendig ?? a.rolle}${a.eskalationsRolle ? `, auch ${a.eskalationsRolle}` : ''}`

// ---------- Zähler ----------

export interface Aufgabenzaehler { offen: number; ueberfaellig: number }
const GEAENDERT = 'tw-erp:aufgaben'
const ABSTAND_MS = 60_000
/** So lange braucht der Wächter nach dem Sichern eines Objekts höchstens, bis dessen Aufgabe nachgezogen ist. */
const NACHZIEHEN_MS = 2_000
/** Nach einer eigenen Aktion: Zähler und Startseite sofort neu laden. */
export const aufgabenGeaendert = () => { window.dispatchEvent(new Event(GEAENDERT)) }

/** Ohne Datenbank (Gast) gibt es keine Aufgaben und nichts abzufragen. */
export const hatAufgaben = (ich: Ich | null): ich is Ich => ich !== null && ich.art !== 'gast' && darf(ich, AUFGABEN_SEHEN)

/**
 * Zähler für die Kopfleiste: bei jedem Seitenwechsel (`seite`), kurz nach jedem Sichern (die Freigabe eines Artikels erledigt seine
 * Aufgabe), sofort nach einer Aktion an einer Aufgabe und jede Minute, solange der Tab sichtbar ist.
 */
export function useAufgabenzaehler(aktiv: boolean, seite: string): Aufgabenzaehler | null {
  const [zaehler, setZaehler] = useState<Aufgabenzaehler | null>(null)
  useEffect(() => {
    if (!aktiv) return
    const ctrl = new AbortController()
    // Ein Fehler (Neustart, abgelaufene Sitzung) hat eigene Meldungen; die letzte Zahl bleibt stehen.
    const frage = () => { anfrage<Aufgabenzaehler>('GET', `${BASIS}/zaehler`, undefined, ctrl.signal).then((z) => { if (!ctrl.signal.aborted) setZaehler(z) }, () => undefined) }
    const sichtbar = () => { if (!document.hidden) frage() }
    frage()
    let nach: number | undefined
    const geschrieben = beiSchreiben(() => { window.clearTimeout(nach); nach = window.setTimeout(frage, NACHZIEHEN_MS) })
    const t = window.setInterval(sichtbar, ABSTAND_MS)
    window.addEventListener(GEAENDERT, frage)
    document.addEventListener('visibilitychange', sichtbar)
    return () => {
      ctrl.abort()
      window.clearInterval(t)
      window.clearTimeout(nach)
      geschrieben()
      window.removeEventListener(GEAENDERT, frage)
      document.removeEventListener('visibilitychange', sichtbar)
    }
  }, [aktiv, seite])
  return aktiv ? zaehler : null
}
