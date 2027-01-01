import { useEffect, useRef, useState, type ReactNode } from 'react'
import { deute, getMagazine, type Magazinzeile, type Scanziel } from '../../lib/ruesten'
import { Auswahlliste } from '../Auswahlliste'
import { Kamerascan, kameraMoeglich } from '../fertigung/Kamerascan'
import { scannertext, useScancode, useUmlenken } from './useScan'

/** Kopf der Werkstattseiten: ein Feld für alles, was sich scannen oder eintippen lässt. Gescannt wird überall auf der Seite, das Feld braucht den Fokus nicht. */
export function Scankopf({ titel, label, onZiel, children }: { titel: string; label: string; onZiel: (ziel: Scanziel, getippt: string) => void; children?: ReactNode }) {
  const [text, setText] = useState('')
  const [kamera, setKamera] = useState(false)
  const feld = useRef<HTMLInputElement>(null)
  const nimm = (eingabe: string) => {
    const was = scannertext(eingabe)
    setText('')
    setKamera(false)
    const ziel = deute(was)
    if (ziel) onZiel(ziel, was.trim())
  }
  useUmlenken(() => { setText(''); return feld.current })
  useScancode(nimm)
  return (
    <header className="tw-objhead">
      <h1 className="tw-objhead-title">{titel}</h1>
      <form className="tw-rm-scan" role="search" noValidate onSubmit={(e) => { e.preventDefault(); nimm(text) }}>
        <label htmlFor="rz-code" className="tw-label">{label}</label>
        <div className="tw-rm-scanzeile">
          <input ref={feld} id="rz-code" className="tw-rm-eingabe" autoComplete="off" autoCapitalize="characters" spellCheck={false} maxLength={60} value={text} onChange={(e) => setText(e.target.value)} />
          {kameraMoeglich() ? <button type="button" className="tw-btn tw-rm-knopf" onClick={() => setKamera(true)}>Kamera</button> : null}
        </div>
      </form>
      {children}
      {kamera ? <Kamerascan onCode={nimm} onAbbruch={() => setKamera(false)} /> : null}
    </header>
  )
}

/** Fokus zurück ins Scanfeld: Das nächste Enter bucht nichts, der nächste Scan geht gleich. */
export const scanbereit = (): void => { window.setTimeout(() => document.getElementById('rz-code')?.focus(), 0) }

/** Maschinen mit Magazin; null = noch unterwegs. */
export function useMagazine(stand = 0): readonly Magazinzeile[] | null {
  const [liste, setListe] = useState<readonly Magazinzeile[] | null>(null)
  useEffect(() => {
    const ctrl = new AbortController()
    getMagazine(ctrl.signal).then(setListe, () => { if (!ctrl.signal.aborted) setListe([]) })
    return () => ctrl.abort()
  }, [stand])
  return liste
}

export function Maschinenwahl({ magazine, wert, onWahl }: { magazine: readonly Magazinzeile[] | null; wert: string; onWahl: (nummer: string) => void }) {
  const eintraege = (magazine ?? []).map((m) => ({ wert: m.arbeitsplatz, text: `${m.arbeitsplatz} ${m.bezeichnung ?? ''}`.trim() }))
  return (
    <div className="tw-field tw-rm-platz">
      <label htmlFor="rz-geraet" className="tw-label">Maschine</label>
      <div className="tw-control tw-control-select"><Auswahlliste id="rz-geraet" wirktSofort leer="Bitte wählen" eintraege={wert && !eintraege.some((e) => e.wert === wert) ? [...eintraege, { wert, text: wert }] : eintraege} value={wert} onChange={(e) => onWahl(e.target.value)} /></div>
    </div>
  )
}
