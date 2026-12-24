import { useEffect } from 'react'

/** Auf Papier immer hell: Das dunkle Thema druckte helle Schrift auf Weiß, auch über Strg+P. */
export function useHellDrucken() {
  useEffect(() => {
    const wurzel = document.documentElement
    let vorher: string | undefined
    const hell = () => { vorher = wurzel.dataset.theme; wurzel.dataset.theme = 'light' }
    const zurueck = () => { if (vorher) wurzel.dataset.theme = vorher }
    window.addEventListener('beforeprint', hell)
    window.addEventListener('afterprint', zurueck)
    return () => { window.removeEventListener('beforeprint', hell); window.removeEventListener('afterprint', zurueck) }
  }, [])
}
