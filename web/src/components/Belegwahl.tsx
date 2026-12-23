import type { Nummerntreffer } from '../lib/nummern'
import { Dialog } from './Dialog'

/** Dieselbe Nummer in mehreren Bereichen: welcher Beleg gemeint ist, mit Art und Bezeichnung. */
export function Belegwahl({ nummer, treffer, onWahl, onAbbruch }: { nummer: string; treffer: readonly Nummerntreffer[]; onWahl: (t: Nummerntreffer) => void; onAbbruch: () => void }) {
  return (
    <Dialog id="belegwahl" titel={`Was soll mit ${nummer} geöffnet werden?`} onAbbruch={onAbbruch} formular>
      <ul className="tw-belegwahl">
        {treffer.map((t, i) => (
          <li key={t.transaktion}>
            <button type="button" className="tw-btn" data-startfokus={i === 0 ? true : undefined} onClick={() => onWahl(t)}><strong>{t.art}</strong><span className="tw-zuletzt-text">{t.bezeichnung}</span></button>
          </li>
        ))}
      </ul>
      <div className="tw-frage-aktionen"><button type="button" className="tw-btn tw-btn-transparent" onClick={onAbbruch}>Abbrechen</button></div>
    </Dialog>
  )
}
