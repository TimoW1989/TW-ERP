import { useEffect, useState } from 'react'
import { anfrage } from '../../lib/api'
import { hrefFor, routeForTcode } from '../../lib/router'

interface Verwendung { beleg: string; index: string; stand: string; transaktion: string | null }

/**
 * Offene Vorgänge anderer Module (z. B. Kalkulationen) mit einem älteren Index als dem neuesten: Vorstufe zum Änderungsdienst (F6).
 * Zeigt nichts, solange alle auf dem neuesten Stand arbeiten.
 */
export function Indexverwendung({ artikelId, indizes, stand }: { artikelId: string; indizes: readonly { index: string; status: string; erstelltAm: string }[]; stand: number }) {
  const [offen, setOffen] = useState<Verwendung[]>([])
  const mehrere = indizes.length > 1
  useEffect(() => {
    if (!mehrere) return
    const ctrl = new AbortController()
    anfrage<Verwendung[]>('GET', `/api/material/artikel/${artikelId}/indizes/verwendung`, undefined, ctrl.signal).then((l) => { if (!ctrl.signal.aborted) setOffen(l) }, () => undefined)
    return () => ctrl.abort()
    // stand (Version des Artikels) lädt nach jeder Indexaktion neu.
  }, [artikelId, mehrere, stand])
  const neuester = indizes.filter((i) => i.status !== 'Gesperrt').reduce<string | null>((n, i) => (n === null || i.erstelltAm > (indizes.find((x) => x.index === n)?.erstelltAm ?? '') ? i.index : n), null)
  const alt = mehrere ? offen.filter((v) => v.index !== neuester) : []
  if (alt.length === 0) return null
  return (
    <div className="tw-card-note">
      <p className="tw-label">{`Offene Vorgänge mit älterem Index als ${neuester}`}</p>
      <ul className="tw-caption" aria-label="Offene Vorgänge mit älterem Index">
        {alt.map((v) => {
          const ziel = v.transaktion ? routeForTcode(v.transaktion) : null
          return <li key={v.beleg}>{ziel ? <a className="tw-link" href={hrefFor(ziel)}>{v.beleg}</a> : v.beleg}{`: Index ${v.index}, ${v.stand}`}</li>
        })}
      </ul>
    </div>
  )
}
