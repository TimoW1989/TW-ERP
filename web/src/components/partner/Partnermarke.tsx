import { useEffect, useState } from 'react'
import { useDarf } from '../../lib/berechtigungen'
import { hrefFor } from '../../lib/router'
import { getPartnerhinweise, type Partnerhinweise } from '../../lib/ueberfuehrung'

/**
 * Unter einem Kundenfeld: Partnernummer mit Weg zum Stamm und was für diesen Kunden zu beachten ist (Sperre, kein Rezyklat). Ohne Nummer steht
 * da, dass der Name nur Text ist; dann wirken weder Sperren noch Vorgaben. Ohne Recht auf Partner nichts.
 */
export function Partnermarke({ nummer, text, artikel, ohneSperre = false }: {
  nummer: string | null | undefined
  /** Kundenname im Feld. */
  text: string
  /** Artikel, gegen dessen Material „kein Rezyklat“ gleich geprüft wird. */
  artikel?: string
  /** Die Seite zeigt die Sperre schon selbst. */
  ohneSperre?: boolean
}) {
  const sehen = useDarf()('partner.stamm.sehen')
  const [stand, setStand] = useState<Partnerhinweise | null>(null)
  useEffect(() => {
    if (!sehen || !nummer) return
    const ctrl = new AbortController()
    // Nur ein Hinweis: Antwortet der Stamm nicht, bleibt die Nummer stehen.
    getPartnerhinweise(nummer, artikel, ctrl.signal).then((h) => { if (!ctrl.signal.aborted) setStand(h ?? null) }, () => undefined)
    return () => ctrl.abort()
  }, [sehen, nummer, artikel])
  if (!sehen || !text.trim()) return null
  if (!nummer) return <p className="tw-caption">Nur Text, keinem Partner zugeordnet</p>
  const meldungen = stand?.nummer === nummer || stand?.meldungen.some((m) => m.art === 'Ersetzt') ? stand.meldungen.filter((m) => !(ohneSperre && m.art === 'Sperre')) : []
  return (
    <div className="tw-partnermarke" role="status">
      <a className="tw-link" href={hrefFor({ page: 'partner', nummer, nurAnzeigen: true })} target="_blank" rel="noreferrer">{`Partner ${nummer}`}</a>
      {meldungen.map((m) => <p key={m.text} className={m.warnung ? 'tw-partnermarke-warnung' : 'tw-caption'}>{m.text}</p>)}
    </div>
  )
}
