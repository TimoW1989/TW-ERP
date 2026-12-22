// Feste Auswahllisten des Partnerstamms: einmal je Sitzung laden, alle Bausteine nutzen dieselbe Antwort.
import { useEffect, useState } from 'react'
import { getPartnerstamm, type Partnerstamm } from './partner'

let geladen: Promise<Partnerstamm> | null = null

export function usePartnerstamm(): Partnerstamm | null {
  const [stamm, setStamm] = useState<Partnerstamm | null>(null)
  useEffect(() => {
    let da = true
    geladen ??= getPartnerstamm()
    geladen.then((s) => { if (da) setStamm(s) }, () => { geladen = null })
    return () => { da = false }
  }, [])
  return stamm
}
