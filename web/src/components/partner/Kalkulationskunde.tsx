import { useEffect, useState } from 'react'
import type { TeilFormular } from '../../lib/kalkulationFormular'
import { getKalkulationskunde, type Kalkulationskunde as Kunde } from '../../lib/ueberfuehrung'
import { Partnermarke } from './Partnermarke'

/** Partner zum Kunden der Kalkulation: gerade gewählt, sonst der gespeicherte, solange der Name derselbe ist. */
export function Kalkulationskunde({ gespeichert, teil }: { gespeichert: { nummer: number; version: number } | null; teil: TeilFormular }) {
  const [stand, setStand] = useState<Kunde | null>(null)
  const nummer = gespeichert?.nummer
  const version = gespeichert?.version
  useEffect(() => {
    if (nummer === undefined) return
    const ctrl = new AbortController()
    getKalkulationskunde(nummer, ctrl.signal).then((k) => { if (!ctrl.signal.aborted) setStand(k) }, () => undefined)
    return () => ctrl.abort()
  }, [nummer, version])
  const partner = teil.partner ?? (stand?.nummer === nummer && stand?.kunde === teil.kunde.trim() ? stand.partner : null)
  // Vor dem ersten Sichern und während des Ladens nichts behaupten.
  if (!partner && (nummer === undefined || stand?.nummer !== nummer || stand.kunde !== teil.kunde.trim())) return null
  return <div className="tw-kalkulationskunde tw-kopf-hinweis"><span className="tw-caption">Kunde:</span><Partnermarke nummer={partner} text={teil.kunde} artikel={teil.artikel || undefined} /></div>
}
