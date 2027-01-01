import { useEffect, useEffectEvent, useRef, useState, type RefObject } from 'react'
import { pruefmittelnummer, scanPruefmittel } from '../../lib/messprotokoll'
import { Kamerascan, kameraMoeglich } from '../fertigung/Kamerascan'
import { useScan } from '../werkzeuge/useScan'

/**
 * Großes Feld für das Etikett eines Prüfmittels, mit Scanner, Kamera oder von Hand. Ein Scan gilt auf der ganzen Seite, gleich wo der Fokus steht.
 * Scans laufen nacheinander, der nächste erst mit dem Stand, den der vorige hinterlassen hat.
 */
export function Scanfeld({ id, label, onNummer, feld, fokus = true }: { id: string; label: string; onNummer: (nummer: string) => Promise<unknown> | void; feld?: RefObject<HTMLInputElement | null>; /** Beim Öffnen gleich hierher. */ fokus?: boolean }) {
  const [code, setCode] = useState('')
  const [kamera, setKamera] = useState(false)
  const eigen = useRef<HTMLInputElement>(null)
  const ziel = feld ?? eigen
  const [reihe, setReihe] = useState<readonly { nummer: string }[]>([])
  const verarbeite = useEffectEvent(async (nummer: string) => { await onNummer(nummer) })
  const naechster = reihe[0]
  useEffect(() => {
    if (naechster) void verarbeite(naechster.nummer).finally(() => setReihe((alt) => alt.slice(1)))
  }, [naechster])
  const gescannt = (roh: string) => {
    const nummer = pruefmittelnummer(roh)
    setCode('')
    setKamera(false)
    if (nummer) setReihe((alt) => [...alt, { nummer }])
  }
  useScan(gescannt, scanPruefmittel)
  useEffect(() => { if (fokus) ziel.current?.focus() }, [fokus, ziel])
  return (
    <>
      <form className="tw-rm-scan" role="search" noValidate onSubmit={(e) => { e.preventDefault(); gescannt(code) }}>
        <label htmlFor={id} className="tw-label">{label}</label>
        <div className="tw-rm-scanzeile">
          <input ref={ziel} id={id} className="tw-rm-eingabe" autoComplete="off" autoCapitalize="characters" spellCheck={false} maxLength={60} value={code} onChange={(e) => setCode(e.target.value)} />
          {kameraMoeglich() ? <button type="button" className="tw-btn tw-rm-knopf" onClick={() => setKamera(true)}>Kamera</button> : null}
        </div>
      </form>
      {kamera ? <Kamerascan onCode={gescannt} onAbbruch={() => setKamera(false)} /> : null}
    </>
  )
}
