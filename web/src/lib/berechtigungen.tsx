import { createContext, useContext, type ReactNode } from 'react'
import type { Ich } from './api'
import { darf } from './benutzer'

const IchContext = createContext<Ich | null>(null)

/** Stellt den angemeldeten Benutzer (Berechtigungen, Mandant) für die Seiten bereit. */
export function BerechtigungenProvider({ ich, children }: { ich: Ich | null; children: ReactNode }) {
  return <IchContext.Provider value={ich}>{children}</IchContext.Provider>
}

export function useIch(): Ich | null {
  return useContext(IchContext)
}

/** darf('kalkulation.kalkulation.aendern') – in Paket A nur für die Benutzerverwaltung genutzt; der Server prüft immer. */
export function useDarf(): (schluessel: string) => boolean {
  const ich = useContext(IchContext)
  return (schluessel) => darf(ich, schluessel)
}
