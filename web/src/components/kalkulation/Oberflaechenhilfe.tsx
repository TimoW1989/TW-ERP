import { useEffect, useState } from 'react'
import { fehlertext } from '../../lib/api'
import { parseNumber } from '../../lib/format'
import { feldwert } from '../../lib/kalkulationFormular'
import { berechneOberflaeche, type Oberflaechenergebnis } from '../../lib/kalkulationsteil'
import { Auswahlliste } from '../Auswahlliste'

const FELDER = {
  Quader: [['laenge', 'Länge'], ['breite', 'Breite'], ['hoehe', 'Höhe']],
  Rund: [['durchmesser', 'Durchmesser'], ['laenge', 'Länge'], ['innendurchmesser', 'Innen-Ø']],
} as const
type Feld = (typeof FELDER)[keyof typeof FELDER][number][0]

/** Rechenhilfe: Oberfläche des Teils in m² aus Maßen (Quader, Rund); gerechnet am Server, übernommen mit einem Knopf. */
export function Oberflaechenhilfe({ onUebernehmen }: { onUebernehmen: (m2: string) => void }) {
  const [form, setForm] = useState<keyof typeof FELDER>('Quader')
  const [werte, setWerte] = useState<Readonly<Partial<Record<Feld, string>>>>({})
  const [ergebnis, setErgebnis] = useState<Oberflaechenergebnis | null>(null)
  const zahl = (f: Feld) => { const n = parseNumber(werte[f]?.trim() ? werte[f] : 'x'); return Number.isNaN(n) ? null : n }
  const masse = JSON.stringify({ form, laenge: zahl('laenge'), breite: zahl('breite'), hoehe: zahl('hoehe'), durchmesser: zahl('durchmesser'), innendurchmesser: zahl('innendurchmesser') })
  const voll = FELDER[form].every(([f]) => f === 'innendurchmesser' || zahl(f) !== null)
  useEffect(() => {
    if (!voll) return
    const ctrl = new AbortController()
    const t = window.setTimeout(() => {
      berechneOberflaeche(JSON.parse(masse) as Parameters<typeof berechneOberflaeche>[0], ctrl.signal).then(setErgebnis, (e: unknown) => { if (!ctrl.signal.aborted) setErgebnis({ oberflaecheM2: null, rechenweg: null, fehler: fehlertext(e) }) })
    }, 250)
    return () => { window.clearTimeout(t); ctrl.abort() }
  }, [masse, voll])
  const m2 = voll ? (ergebnis?.oberflaecheM2 ?? null) : null
  return (
    <div className="tw-subfields" role="group" aria-label="Oberfläche aus Maßen">
      <span className="tw-subfield">Oberfläche aus Maßen
        <Auswahlliste zelle aria-label="Form für die Oberfläche" value={form} onChange={(e) => setForm(e.target.value as keyof typeof FELDER)} eintraege={[{ wert: 'Quader', text: 'Quader' }, { wert: 'Rund', text: 'Rund' }]} />
      </span>
      {FELDER[form].map(([f, text]) => (
        <label key={f} className="tw-subfield">{text}
          <input className="tw-input-cell tw-input-xs tw-input-end" inputMode="decimal" autoComplete="off" aria-label={`${text} in mm`} placeholder={f === 'innendurchmesser' ? 'voll' : undefined} value={werte[f] ?? ''} onChange={(e) => { const t = e.target.value; setWerte((w) => ({ ...w, [f]: t })) }} />
          mm
        </label>
      ))}
      <span className="tw-subfield" role="status">{!voll ? '' : m2 !== null ? ergebnis?.rechenweg : ergebnis?.fehler}</span>
      <button type="button" className="tw-btn" disabled={m2 === null} onClick={() => onUebernehmen(feldwert(m2))}>Oberfläche übernehmen</button>
    </div>
  )
}
