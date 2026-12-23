// Vorschau des Artikels vom Server: rechnet und prüft bei jeder Eingabe wie beim Sichern (MM01, MM02, Freigabe).
import { fehlertext } from './api'
import { useCallback, useEffect, useState } from 'react'
import { vorschauArtikel, type ArtikelEingabe, type ArtikelVorschau } from './material'

const PAUSE_MS = 250
const ohneAntwort = (e: unknown): ArtikelVorschau => ({
  fehler: { vorschau: fehlertext(e) }, basiseinheit: null, einheiten: [], dichteWirksam: 0, bezeichnungsvorschlag: null, rezyklat: null, chargenpflichtig: false, sorteBekannt: null, dubletten: [],
})

/**
 * `vorschau` = letzte Antwort, `aktuell` = sie gehört zur jetzigen Eingabe, `hole()` wartet auf die Antwort zur jetzigen
 * Eingabe (vor „Weiter“ und „Sichern“), `frischAuf()` fragt neu, wenn der Server inzwischen mehr weiß. `id` prüft wie beim Ändern dieses Artikels, `freigabe` wie bei der Freigabe zum Auftrag.
 */
export function useArtikelvorschau(eingabe: ArtikelEingabe, { id = null, aktiv, freigabe = false }: { id?: string | null; aktiv: boolean; freigabe?: boolean }) {
  // Die Eingabe entsteht bei jedem Rendern neu; verglichen wird ihr Inhalt.
  const schluessel = JSON.stringify([eingabe, id, freigabe])
  const [stand, setStand] = useState<{ schluessel: string; vorschau: ArtikelVorschau } | null>(null)
  const frage = useCallback(async (signal?: AbortSignal) => {
    const [e, artikel, frei] = JSON.parse(schluessel) as [ArtikelEingabe, string | null, boolean]
    const vorschau = await vorschauArtikel(e, artikel, signal, frei)
    setStand({ schluessel, vorschau })
    return vorschau
  }, [schluessel])
  useEffect(() => {
    if (!aktiv) return
    const ctrl = new AbortController()
    const t = window.setTimeout(() => {
      frage(ctrl.signal).catch((e: unknown) => { if (!ctrl.signal.aborted) setStand({ schluessel, vorschau: ohneAntwort(e) }) })
    }, PAUSE_MS)
    return () => { window.clearTimeout(t); ctrl.abort() }
  }, [aktiv, frage, schluessel])
  const aktuell = stand?.schluessel === schluessel
  return { vorschau: stand?.vorschau ?? null, aktuell, hole: async () => (aktuell && stand ? stand.vorschau : frage()), frischAuf: () => { frage().catch(() => undefined) } }
}
