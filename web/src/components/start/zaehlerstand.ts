import { useCallback, useEffect, useMemo, useState } from 'react'
import { ApiError, type Ich } from '../../lib/api'
import type { Funktion, Zaehler } from '../../lib/funktionen'

export interface Zaehlerstand { von: (tcode: string) => Zaehler | null; fehler: boolean; neu: () => void }

/** Zahlen an Kachel und Verzeichnis: je Funktion eine Abfrage. Fehlt eine Zahl, sagt es die Seite, sonst läse sich das wie „nichts zu tun“. */
export function useZaehler(ich: Ich, funktionen: readonly Funktion[]): Zaehlerstand {
  const [werte, setWerte] = useState<Readonly<Record<string, Zaehler | null>>>({})
  const [versuch, setVersuch] = useState(0)
  /** Ein Ladelauf; mit anderen Rechten oder „Erneut laden“ beginnt ein neuer, der Fehler des alten gilt dann nicht mehr. */
  const lauf = useMemo(() => ({ ich, funktionen, versuch }), [ich, funktionen, versuch])
  const [gescheitert, setGescheitert] = useState<object | null>(null)
  const fehler = gescheitert === lauf
  useEffect(() => {
    const ctrl = new AbortController()
    for (const f of lauf.funktionen) {
      f.zaehler?.(ctrl.signal, lauf.ich).then(
        (z) => { if (!ctrl.signal.aborted) setWerte((w) => ({ ...w, [f.tcode]: z })) },
        // 403: Das Recht ist inzwischen weg, noch einmal laden hülfe nicht. App.tsx holt die Rechte neu, dann verschwindet die Funktion.
        (e: unknown) => { if (!ctrl.signal.aborted && !(e instanceof ApiError && e.status === 403)) setGescheitert(lauf) })
    }
    return () => ctrl.abort()
  }, [lauf])
  const von = useCallback((tcode: string) => werte[tcode] ?? null, [werte])
  return useMemo(() => ({ von, fehler, neu: () => setVersuch((v) => v + 1) }), [von, fehler])
}
