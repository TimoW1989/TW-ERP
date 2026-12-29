import { useCallback, useEffect, useMemo, useState } from 'react'
import type { Ich } from '../../lib/api'
import type { Funktion, Zaehler } from '../../lib/funktionen'

export interface Zaehlerstand { von: (tcode: string) => Zaehler | null; fehler: boolean; neu: () => void }

/** Zahlen an Kachel und Verzeichnis: je Funktion eine Abfrage. Fehlt eine Zahl, sagt es die Seite, sonst läse sich das wie „nichts zu tun“. */
export function useZaehler(ich: Ich, funktionen: readonly Funktion[]): Zaehlerstand {
  const [werte, setWerte] = useState<Readonly<Record<string, Zaehler | null>>>({})
  const [fehler, setFehler] = useState(false)
  const [versuch, setVersuch] = useState(0)
  useEffect(() => {
    const ctrl = new AbortController()
    for (const f of funktionen) {
      f.zaehler?.(ctrl.signal, ich).then(
        (z) => { if (!ctrl.signal.aborted) setWerte((w) => ({ ...w, [f.tcode]: z })) },
        () => { if (!ctrl.signal.aborted) setFehler(true) })
    }
    return () => ctrl.abort()
  }, [ich, funktionen, versuch])
  const von = useCallback((tcode: string) => werte[tcode] ?? null, [werte])
  return useMemo(() => ({ von, fehler, neu: () => { setFehler(false); setVersuch((v) => v + 1) } }), [von, fehler])
}
