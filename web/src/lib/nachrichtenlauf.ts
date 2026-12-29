import { useCallback, useEffect, useRef, useState } from 'react'
import { fehlertext } from './api'
import { liesSchriftstueck, type Textantwort } from './anfragetext'
import { kennung } from './zeichnungslauf'
import { legeInEingang, verwirf } from './zeichnungen'

export interface Nachricht { id: string; datei: File; antwort: Textantwort | null; anhaenge: File[]; meldung: string | null }
interface Lauf { id: string; datei: File }

const LESEZEIT_MS = 120_000
/** Kein Anhang läuft über seinen Namen: Der Inhalt geht denselben Weg wie jede abgelegte Datei. */
const holeAnhang = async (v: { id: string; version: number }, nummer: number, name: string, signal: AbortSignal): Promise<File> => {
  const r = await fetch(`/api/dms/dokumente/${v.id}/versionen/${v.version}/anhang/${nummer}`, { credentials: 'same-origin', signal })
  if (!r.ok) throw new Error(`${name} ließ sich nicht aus der Mail holen.`)
  // Fester Zeitstempel: Dieselbe Mail noch einmal ergibt dieselben Dateien.
  return new File([await r.blob()], name, { lastModified: 0 })
}

/**
 * Mails und Anschreiben nacheinander in den Eingang legen, lesen und ihre Anhänge holen; danach ist der Eingang wieder leer. `beiGelesen` bekommt jede Datei
 * einmal, auch wenn nichts gelesen wurde: Die Datei bleibt dann Unterlage und die Meldung sagt, warum.
 */
export function useNachrichtenlauf() {
  const [offen, setOffen] = useState<readonly Lauf[]>([])
  const reihe = useRef<{ wartend: Lauf[]; aktiv: boolean; laeufe: Map<string, AbortController> }>({ wartend: [], aktiv: false, laeufe: new Map() })
  const melde = useRef<(n: Nachricht) => void>(() => undefined)
  useEffect(() => {
    const r = reihe.current
    return () => { r.wartend.length = 0; for (const ctrl of r.laeufe.values()) ctrl.abort(); r.laeufe.clear() }
  }, [])

  const verarbeite = useCallback(async ({ id, datei }: Lauf) => {
    const ctrl = reihe.current.laeufe.get(id)
    if (!ctrl) return
    const frist = AbortSignal.timeout(LESEZEIT_MS)
    const signal = AbortSignal.any([ctrl.signal, frist])
    const n: Nachricht = { id, datei, antwort: null, anhaenge: [], meldung: null }
    try {
      const verweis = await legeInEingang(id, datei)
      const antwort = await liesSchriftstueck(verweis, datei.name, signal)
      n.antwort = antwort
      n.meldung = antwort.meldung
      const fehlt: string[] = []
      for (const a of antwort.anhaenge) {
        if (a.eingebettet || a.hindernis) continue
        try { n.anhaenge.push(await holeAnhang(verweis, a.nummer, a.dateiname, signal)) } catch (e) { if (signal.aborted) throw e; fehlt.push(a.dateiname) }
      }
      if (fehlt.length > 0) n.antwort = { ...antwort, hinweise: [...antwort.hinweise, `Nicht aus der Mail geholt: ${fehlt.join(', ')}. Bitte von Hand ablegen.`] }
    } catch (e) {
      n.meldung = frist.aborted ? 'Das Auslesen hat zu lange gedauert. Bitte die Angaben von Hand erfassen.' : fehlertext(e)
    } finally {
      void verwirf(id).catch(() => undefined)
    }
    if (ctrl.signal.aborted) return
    reihe.current.laeufe.delete(id)
    setOffen((l) => l.filter((x) => x.id !== id))
    melde.current(n)
  }, [])

  const nimm = useCallback((dateien: readonly File[]) => {
    const r = reihe.current
    const neu = dateien.map((datei) => ({ id: kennung(), datei }))
    for (const l of neu) { r.laeufe.set(l.id, new AbortController()); r.wartend.push(l) }
    setOffen((l) => [...l, ...neu])
    if (r.aktiv) return
    r.aktiv = true
    void (async () => { for (let l = r.wartend.shift(); l; l = r.wartend.shift()) await verarbeite(l); r.aktiv = false })()
  }, [verarbeite])

  const entferne = useCallback((ids: readonly string[]) => {
    const r = reihe.current
    r.wartend = r.wartend.filter((l) => !ids.includes(l.id))
    for (const id of ids) { r.laeufe.get(id)?.abort(); r.laeufe.delete(id) }
    setOffen((l) => l.filter((x) => !ids.includes(x.id)))
  }, [])

  /** Wer das Ergebnis bekommt; nach jedem Zeichnen neu setzen, damit es den Stand der Seite kennt. */
  const beiGelesen = useCallback((f: (n: Nachricht) => void) => { melde.current = f }, [])

  return { offen, nimm, entferne, beiGelesen }
}
