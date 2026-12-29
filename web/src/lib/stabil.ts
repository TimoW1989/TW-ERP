import { useCallback, useLayoutEffect, useRef } from 'react'

/** Funktion mit fester Kennung, die immer den neuesten Stand sieht: für Zeilen, die nur bei eigenen Änderungen neu zeichnen. Nicht während des Zeichnens aufrufen. */
export function useStabil<A extends unknown[], R>(f: (...a: A) => R): (...a: A) => R {
  const stand = useRef(f)
  useLayoutEffect(() => { stand.current = f })
  return useCallback((...a: A) => stand.current(...a), [])
}
