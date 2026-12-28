import { useEffect, useState } from 'react'
import { getAngebotsstandort } from '../../lib/auftrag'
import { legeAuftragAn } from '../../lib/auftragAnlegen'
import { useDarf } from '../../lib/berechtigungen'
import { hrefFor, type Route } from '../../lib/router'

/** Am angenommenen Angebot: „Auftrag anlegen“ mit einem Klick, danach der Link zum Auftrag. Ohne das Modul Auftrag oder ohne Recht fehlt er. */
export function Auftragsknopf({ angebot, onOpen, onFehler }: { angebot: string; onOpen: (r: Route) => void; onFehler: (e: unknown) => void }) {
  const darf = useDarf()
  const [sehen, anlegen] = [darf('auftrag.auftrag.sehen'), darf('auftrag.auftrag.anlegen')]
  const [stand, setStand] = useState<{ angebot: string; auftrag: string | null } | null>(null)
  const [laeuft, setLaeuft] = useState(false)
  useEffect(() => {
    if (!sehen) return
    const ctrl = new AbortController()
    getAngebotsstandort(angebot, ctrl.signal).then((s) => setStand({ angebot, auftrag: s.auftrag }), () => undefined)
    return () => ctrl.abort()
  }, [angebot, sehen])
  if (stand?.angebot !== angebot) return null
  if (stand.auftrag) return <a className="tw-btn" href={hrefFor({ page: 'auftrag', nummer: stand.auftrag })}>{`Auftrag ${stand.auftrag}`}</a>
  if (!anlegen) return null
  const lege = async () => {
    if (laeuft) return
    setLaeuft(true)
    try {
      const ziel = await legeAuftragAn(angebot)
      if (ziel) { onOpen(ziel); return }
    } catch (e) { onFehler(e) }
    setLaeuft(false)
  }
  return <button type="button" className="tw-btn tw-btn-emphasized" disabled={laeuft} onClick={() => void lege()}>Auftrag anlegen</button>
}
