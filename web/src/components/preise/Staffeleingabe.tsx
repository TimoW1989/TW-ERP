import { jeEingabe, neueStufe, PREISBASIS, STUFEN_MAX, type StufeFormular, type ZeileFormular } from '../../lib/preise'

/** Preis einer Stufe. */
export function Preiseingabe({ z, stufe, label, spalte, fehler, onAendern }: { z: ZeileFormular; stufe: StufeFormular; label: string; spalte: string; fehler: boolean; onAendern: (teil: Partial<ZeileFormular>) => void }) {
  return (
    <input className="tw-input-cell tw-input-end" inputMode="decimal" autoComplete="off" data-spalte={spalte} aria-label={label} aria-invalid={fehler || undefined} value={stufe.preis}
      onChange={(e) => { const wert = e.target.value; onAendern({ staffel: z.staffel.map((x) => (x.key === stufe.key ? { ...x, preis: wert } : x)) }) }} />
  )
}

/** Stufen einer Zeile, in Tabelle und Matrix gleich. `ort` macht die Beschriftungen eindeutig, z. B. „Zeile 3“; `onNeu` bekommt die neue Stufe, damit der Fokus dorthin kann. */
export function Staffeleingabe({ z, ort, fehler, onAendern, onNeu }: { z: ZeileFormular; ort: string; fehler: boolean; onAendern: (teil: Partial<ZeileFormular>) => void; onNeu: (s: StufeFormular) => void }) {
  const je = jeEingabe(z.preismenge, z.basis)
  return (
    <div role="group" aria-label={`Staffel, ${ort}`}>
      <p className="tw-label">Staffel{je === PREISBASIS[z.basis] ? '' : ` je ${je}`}, der Preis gilt für die ganze Menge</p>
      <div className="tw-fl-staffel">
        {z.staffel.map((s, n) => (
          <div key={s.key} className="tw-form-row">
            {n === 0 ? <span className="tw-fl-ab">ab 0 {PREISBASIS[z.basis]}: {s.preis || '–'}</span> : (
              <>
                <label className="tw-fl-ab">ab{' '}<input className="tw-input-cell tw-input-end tw-input-xs" inputMode="decimal" autoComplete="off" data-spalte={`ab${s.key}`} aria-label={`Stufe ${n + 1} ab Menge, ${ort}`} aria-invalid={fehler || undefined} value={s.ab}
                  onChange={(e) => { const wert = e.target.value; onAendern({ staffel: z.staffel.map((x) => (x.key === s.key ? { ...x, ab: wert } : x)) }) }} />{` ${PREISBASIS[z.basis]}`}</label>
                <span className="tw-vk-stufenpreis"><Preiseingabe z={z} stufe={s} label={`Preis Stufe ${n + 1}, ${ort}`} spalte={`preis${n}`} fehler={fehler} onAendern={onAendern} /></span>
                <button type="button" className="tw-btn tw-btn-transparent" aria-label={`Stufe ${n + 1} entfernen, ${ort}`} onClick={() => onAendern({ staffel: z.staffel.filter((x) => x.key !== s.key) })}>×</button>
              </>
            )}
          </div>
        ))}
      </div>
      {z.staffel.length < STUFEN_MAX ? <button type="button" className="tw-link" onClick={() => { const s = neueStufe(); onAendern({ staffel: [...z.staffel, s] }); onNeu(s) }}>Stufe hinzufügen</button> : null}
    </div>
  )
}
