import { useEffect, useState } from 'react'
import { getGleicheReferenz, type Referenztreffer } from '../../lib/anfragen'
import { hrefFor } from '../../lib/router'

/** Unter der Kundenreferenz: Dieser Kunde hat sie schon einmal genannt, vielleicht liegt die Anfrage bereits vor. Hinweis, keine Sperre. */
export function Referenzhinweis({ kunde, partner, referenz, ausser }: { kunde: string; partner: string | null; referenz: string; ausser: string | null }) {
  const [stand, setStand] = useState<{ frage: string; treffer: Referenztreffer[] } | null>(null)
  const frage = JSON.stringify([kunde.trim(), partner, referenz.trim(), ausser])
  const fragen = Boolean((kunde.trim() || partner) && referenz.trim())
  useEffect(() => {
    if (!fragen) return
    const [k, p, r, a] = JSON.parse(frage) as [string, string | null, string, string | null]
    const ctrl = new AbortController()
    // Nur ein Hinweis: Ohne Antwort bleibt das Feld, wie es ist.
    const uhr = window.setTimeout(() => { getGleicheReferenz({ kunde: k, partner: p, referenz: r, ausser: a }, ctrl.signal).then((t) => { if (!ctrl.signal.aborted) setStand({ frage, treffer: t }) }, () => undefined) }, 300)
    return () => { window.clearTimeout(uhr); ctrl.abort() }
  }, [frage, fragen])
  const treffer = fragen && stand?.frage === frage ? stand.treffer : []
  return (
    <div className="tw-partnermarke" role="status">
      {treffer.length > 0 ? (
        <p className="tw-partnermarke-warnung">
          Schon vorhanden:{' '}
          {treffer.map((t, i) => <span key={t.nummer}>{i > 0 ? ', ' : ''}<a className="tw-link" href={hrefFor({ page: 'anfrage', nummer: t.nummer })} target="_blank" rel="noreferrer">{`Anfrage ${t.nummer}`}</a></span>)}
        </p>
      ) : null}
    </div>
  )
}
