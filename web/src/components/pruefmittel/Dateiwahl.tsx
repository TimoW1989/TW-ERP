import { useEffect, useState } from 'react'
import { useDarf } from '../../lib/berechtigungen'
import { getDokumentstamm, legeAlle, type Dokumentstamm } from '../../lib/dokumente'
import { Card } from '../Card'
import { Dateiannahme } from '../dokumente/Dateiannahme'

/** Zeugnis vormerken, solange es den Satz noch nicht gibt; abgelegt wird es mit dem Sichern. Ohne Ablagerecht fehlt die Karte. */
export function Zeugniswahl({ dateien, setDateien, laeuft }: { dateien: readonly File[]; setDateien: (f: (alt: readonly File[]) => readonly File[]) => void; laeuft: boolean }) {
  const ablegen = useDarf()('dms.dokument.ablegen')
  const [stamm, setStamm] = useState<Dokumentstamm | null>(null)
  useEffect(() => {
    if (!ablegen) return
    const ctrl = new AbortController()
    getDokumentstamm(ctrl.signal).then(setStamm, () => undefined)
    return () => ctrl.abort()
  }, [ablegen])
  if (!ablegen) return null
  return (
    <Card title="Zeugnis" id="card-pm-zeugnis">
      <Dateiannahme id="pm-zeugnis" stamm={stamm} ueberall laeuft={laeuft ? 'Wird abgelegt …' : null} hinweis="Zeugnis hierher ziehen; es wird mit dem Sichern abgelegt" onDateien={(neue) => setDateien((alt) => [...alt, ...neue])}>
        {dateien.length > 0 ? <ul className="tw-list-plain">{dateien.map((d, i) => <li key={`${d.name}${i}`}>{d.name} <button type="button" className="tw-link" aria-label={`${d.name} doch nicht ablegen`} onClick={() => setDateien((alt) => alt.filter((x) => x !== d))}>Entfernen</button></li>)}</ul> : null}
      </Dateiannahme>
    </Card>
  )
}

/** Vorgemerkte Zeugnisse ablegen; was nicht ging, steht im Text, sonst null. Der Satz selbst ist da schon gesichert. */
export async function legeZeugnisseAb(objektart: 'Pruefmittel' | 'Kalibriervorgang', schluessel: string, dateien: readonly File[]): Promise<string | null> {
  if (dateien.length === 0) return null
  const { fehler } = await legeAlle({ modul: 'pruefmittel', objektart, schluessel }, dateien, { art: 'Zeugnis' })
  return fehler.length > 0 ? `Zeugnis nicht abgelegt: ${fehler.join(' ')} Bitte bei den Dokumenten noch einmal ablegen.` : null
}
