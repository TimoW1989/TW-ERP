import type { Nummerntreffer } from '../lib/nummern'
import { Dialog } from './Dialog'

/** Mehrere Treffer: welcher Beleg gemeint ist, mit Art und Bezeichnung. */
export function Belegwahl({ nummer, treffer, wege = [], onWahl, onAbbruch }: { nummer: string; treffer: readonly Nummerntreffer[]; /** Listen mit demselben Suchwort. */ wege?: readonly { text: string; href: string }[]; onWahl: (t: Nummerntreffer) => void; onAbbruch: () => void }) {
  return (
    <Dialog id="belegwahl" titel={`Was soll mit ${nummer} geöffnet werden?`} onAbbruch={onAbbruch} formular>
      <ul className="tw-belegwahl">
        {treffer.map((t, i) => (
          <li key={t.transaktion}>
            <button type="button" className="tw-btn" data-startfokus={i === 0 ? true : undefined} onClick={() => onWahl(t)}><strong>{t.art}</strong><span className="tw-zuletzt-text">{t.bezeichnung}</span></button>
          </li>
        ))}
      </ul>
      {wege.length > 0 ? <p className="tw-caption">Alle Treffer in: {wege.map((w, i) => <span key={w.text}>{i > 0 ? ', ' : ''}<a className="tw-link" href={w.href} onClick={onAbbruch}>{w.text}</a></span>)}</p> : null}
      <div className="tw-frage-aktionen"><button type="button" className="tw-btn tw-btn-transparent" onClick={onAbbruch}>Abbrechen</button></div>
    </Dialog>
  )
}
