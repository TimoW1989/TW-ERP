import { useEffect, useState } from 'react'
import { getAngebotsstandort, type Angebotsstandort } from '../../lib/auftrag'
import { legeAuftragAn } from '../../lib/auftragAnlegen'
import { useDarf } from '../../lib/berechtigungen'
import { hrefFor, type Route } from '../../lib/router'

/** Am angenommenen Angebot je Bestellung: „Auftrag anlegen“ mit einem Klick, danach der Link zum Auftrag. `stand`: Version des Angebots. Ohne das Modul Auftrag oder ohne Recht fehlt er. */
export function Auftragsknopf({ angebot, stand, onOpen, onFehler }: { angebot: string; stand: number; onOpen: (r: Route) => void; onFehler: (e: unknown) => void }) {
  const darf = useDarf()
  const [sehen, anlegen] = [darf('auftrag.auftrag.sehen'), darf('auftrag.auftrag.anlegen')]
  const [standort, setStandort] = useState<Angebotsstandort | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  useEffect(() => {
    if (!sehen) return
    const ctrl = new AbortController()
    getAngebotsstandort(angebot, ctrl.signal).then(setStandort, () => undefined)
    return () => ctrl.abort()
  }, [angebot, sehen, stand])
  if (standort?.nummer !== angebot) return null
  const lege = async (bestellung?: number) => {
    if (laeuft) return
    setLaeuft(true)
    try {
      const ziel = await legeAuftragAn(angebot, bestellung)
      if (ziel) { onOpen(ziel); return }
    } catch (e) { onFehler(e) }
    setLaeuft(false)
  }
  const bestellungen = standort.bestellungen?.length ? standort.bestellungen : [{ nummer: undefined, bestellnummer: null, auftrag: standort.auftrag }]
  return (
    <>
      {bestellungen.map((b) => b.auftrag ? <a key={b.auftrag} className="tw-btn" href={hrefFor({ page: 'auftrag', nummer: b.auftrag })}>{`Auftrag ${b.auftrag}`}</a>
        : anlegen ? <button key={b.nummer ?? 1} type="button" className="tw-btn tw-btn-emphasized" disabled={laeuft} onClick={() => void lege(b.nummer)}>{bestellungen.length > 1 ? `Auftrag anlegen zu ${b.bestellnummer ?? `Bestellung ${b.nummer ?? 1}`}` : 'Auftrag anlegen'}</button> : null)}
    </>
  )
}
