// Lesbarer Name des geöffneten Objekts für die Pfadanzeige. Nur Seiten, deren Adresse eine technische Id trägt
// (Benutzer, Rolle, Schema), melden ihn; bei allen anderen steht die Nummer schon in der Adresse.
import { useEffect, useSyncExternalStore } from 'react'

let aktuell: string | null = null
const hoerer = new Set<() => void>()
const setze = (name: string | null) => { aktuell = name; hoerer.forEach((h) => h()) }

export function useObjektname(name: string | null | undefined) {
  useEffect(() => {
    setze(name || null)
    return () => setze(null)
  }, [name])
}

export const useGemeldeterName = (): string | null =>
  useSyncExternalStore((h) => { hoerer.add(h); return () => { hoerer.delete(h) } }, () => aktuell)
