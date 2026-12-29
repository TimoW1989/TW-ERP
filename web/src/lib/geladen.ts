import { useEffect, useState } from 'react'
import type { Ich } from './api'

/** Was eine Fläche der Startseite geladen hat; `neu` versucht es noch einmal. */
export interface Geladen<T> { wert: T | null; fehler: boolean; neu: () => void }

/** Lädt einmal je Benutzer. `lade` muss außerhalb der Komponente stehen, sonst fragt jedes Zeichnen neu. */
export function useGeladen<T>(lade: (signal: AbortSignal, ich: Ich) => Promise<T>, ich: Ich): Geladen<T> {
  const [stand, setStand] = useState<{ wert: T | null; fehler: boolean }>({ wert: null, fehler: false })
  const [versuch, setVersuch] = useState(0)
  useEffect(() => {
    const ctrl = new AbortController()
    lade(ctrl.signal, ich).then(
      (wert) => { if (!ctrl.signal.aborted) setStand({ wert, fehler: false }) },
      () => { if (!ctrl.signal.aborted) setStand({ wert: null, fehler: true }) })
    return () => ctrl.abort()
  }, [lade, ich, versuch])
  return { ...stand, neu: () => { setStand({ wert: null, fehler: false }); setVersuch((v) => v + 1) } }
}
