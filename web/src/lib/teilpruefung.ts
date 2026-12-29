import { useCallback, useEffect, useMemo, useState } from 'react'
import { fehlertext } from './api'
import { istOhneZeichnung } from './vorartikel'
import { pruefeZeilen, type Listenpruefung, type Zeilenpruefung } from './anfragen'
import { gefuellt, type Teilzeile } from './teile'

const PRUEFPAUSE_MS = 300

export interface Teilpruefung {
  /** Letzte Prüfung je Zeile, auch während die nächste läuft. */
  je: ReadonlyMap<number, Zeilenpruefung & { ersteNr: number | null }>
  /** Ergebnis zum Stand der Eingaben; null, solange noch geprüft wird. */
  aktuell: Listenpruefung | null
  /** Der Server war nicht erreichbar oder nimmt die Liste nicht an. */
  fehler: string | null
  /** Sofort prüfen, z. B. vor dem Sichern. */
  pruefeJetzt: (volle: readonly Teilzeile[]) => Promise<Listenpruefung>
}

/**
 * Noch nicht gesicherte Zeilen vom Server prüfen lassen, nach einer kurzen Pause beim Tippen. Geprüft und gezählt werden nur ausgefüllte Zeilen; dabei
 * entsteht nichts.
 */
/** „Ohne Zeichnung“ gibt es nur ohne Datei: Liegt eine da, fehlt die Nummer, die darauf steht. */
export function mitDateien(zeilen: readonly Teilzeile[], pruefung: Listenpruefung): Listenpruefung {
  let fehlt = 0
  const je = pruefung.zeilen.map((p, i) => {
    if (!zeilen[i]?.dateien?.length || !istOhneZeichnung(p.index) || zeilen[i].werte.zeichnungsnummer?.trim()) return p
    if (p.befund === 'Neu') fehlt++
    return { ...p, befund: 'Fehler' as const, fehler: { ...p.fehler, zeichnungsnummer: 'Die Zeichnungsnummer fehlt.' } }
  })
  return { ...pruefung, zeilen: je, neu: pruefung.neu - fehlt, fehler: pruefung.fehler + fehlt }
}

export function useTeilpruefung({ anfrage, kunde, partner, zeilen, ersteNr }: { anfrage: string | null; kunde: string; partner: string | null; zeilen: readonly Teilzeile[]; ersteNr: number }): Teilpruefung {
  const [stand, setStand] = useState<{ zu: readonly Teilzeile[]; frage: string; pruefung: Listenpruefung } | null>(null)
  const [fehler, setFehler] = useState<string | null>(null)
  const volle = useMemo(() => gefuellt(zeilen), [zeilen])
  const frage = JSON.stringify([anfrage, kunde, partner, ersteNr])
  /** Ein anderer Zustand der leeren Zeile ist keine neue Frage. */
  const gleich = stand !== null && stand.frage === frage && stand.zu.length === volle.length && stand.zu.every((z, i) => z.werte === volle[i]?.werte && z.key === volle[i].key)
  const pruefeJetzt = useCallback(async (zu: readonly Teilzeile[]) => {
    const pruefung = mitDateien(zu, await pruefeZeilen(anfrage, kunde, partner, zu.map((z) => z.werte)))
    setStand({ zu, frage, pruefung })
    setFehler(null)
    return pruefung
  }, [anfrage, kunde, partner, frage])
  const erste = stand === null
  useEffect(() => {
    if (volle.length === 0 || gleich) return
    const ctrl = new AbortController()
    const t = window.setTimeout(() => {
      pruefeZeilen(anfrage, kunde, partner, volle.map((z) => z.werte), ctrl.signal).then(
        (pruefung) => { if (!ctrl.signal.aborted) { setStand({ zu: volle, frage, pruefung: mitDateien(volle, pruefung) }); setFehler(null) } },
        (e: unknown) => { if (!ctrl.signal.aborted) setFehler(fehlertext(e)) },
      )
    }, erste ? 0 : PRUEFPAUSE_MS)
    return () => { window.clearTimeout(t); ctrl.abort() }
  }, [anfrage, kunde, partner, frage, volle, gleich, erste])
  const je = useMemo(() => {
    const nummern = new Map(zeilen.map((z, i) => [z.key, ersteNr + i]))
    return new Map((stand?.zu ?? []).flatMap((z, i) => {
      const p = stand?.pruefung.zeilen[i]
      const vorbild = p?.erste == null ? undefined : stand?.zu[p.erste]
      return p ? [[z.key, { ...p, ersteNr: vorbild ? nummern.get(vorbild.key) ?? null : null }] as const] : []
    }))
    // Die Nummern ändern sich nur mit den Zeilen, und dann kommt eine neue Prüfung.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [stand])
  return { je, aktuell: volle.length === 0 ? null : gleich ? stand.pruefung : null, fehler: volle.length === 0 ? null : fehler, pruefeJetzt }
}
