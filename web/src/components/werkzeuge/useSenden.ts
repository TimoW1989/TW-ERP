import { useRef, useState } from 'react'
import { ApiError, fehlertext, ungewiss } from '../../lib/api'
import { neuerSchluessel } from '../../lib/fertigung'
import type { Feldfehler } from '../../lib/werkzeuge'

export interface Senden {
  laeuft: boolean
  /** Meldungen je Feld; was zu keinem Feld gehört, steht unter `alles`. */
  fehler: Feldfehler
  setzeFehler: (f: Feldfehler) => void
  /** Der Server hat Zweifel; mit `bestaetigt` noch einmal gesendet gilt die Eingabe. */
  warnung: string | null
  sende: <T>(inhalt: unknown, tun: (schluessel: string) => Promise<T>, danach: (ergebnis: T) => void, abgelehnt?: (e: unknown) => void) => Promise<void>
}

/** Eine Buchung absenden: Dieselbe Eingabe behält ihren Schlüssel, auch wenn die Antwort ausblieb – der Server bucht sie nur einmal. */
export function useSenden(): Senden {
  const [laeuft, setLaeuft] = useState(false)
  const [fehler, setFehler] = useState<Feldfehler>({})
  const [warnung, setWarnung] = useState<string | null>(null)
  const unterwegs = useRef(false)
  const gesendet = useRef<{ inhalt: string; schluessel: string } | null>(null)
  const sende: Senden['sende'] = async (inhalt, tun, danach, abgelehnt) => {
    if (unterwegs.current) return
    unterwegs.current = true
    const text = JSON.stringify(inhalt)
    if (gesendet.current?.inhalt !== text) gesendet.current = { inhalt: text, schluessel: neuerSchluessel() }
    setLaeuft(true)
    setFehler({})
    setWarnung(null)
    try {
      const ergebnis = await tun(gesendet.current.schluessel)
      gesendet.current = null
      danach(ergebnis)
    } catch (e) {
      if (ungewiss(e)) setFehler({ alles: 'Keine Antwort vom Server. Bitte noch einmal drücken, es wird nur einmal gebucht.' })
      else {
        if (e instanceof ApiError && e.warnungen.length > 0) setWarnung(e.warnungen.join(' '))
        else setFehler(e instanceof ApiError && Object.keys(e.fields).length > 0 ? e.fields : { alles: fehlertext(e) })
        abgelehnt?.(e)
      }
    } finally {
      unterwegs.current = false
      setLaeuft(false)
    }
  }
  return { laeuft, fehler, setzeFehler: setFehler, warnung, sende }
}

/** Feldmeldungen, die kein Feld der Maske zeigt, als ein Satz. */
export const uebrige = (fehler: Feldfehler, ...gezeigt: readonly string[]): string => Object.entries(fehler).filter(([k]) => !gezeigt.includes(k)).map(([, v]) => v).filter(Boolean).join(' ')
