import type { Preisergebnis } from '../../lib/preise'
import { hrefFor } from '../../lib/router'
import { MessageStrip } from '../MessageStrip'
import { StatusBadge } from '../StatusBadge'

/** Woher ein Preis kommt: Marke mit Link zur Liste oder Vereinbarung, Hinweise und einklappbarer Rechenweg. Gedacht auch für Belege, die einen Preis zeigen. */
export function Preisherkunft({ ergebnis }: { ergebnis: Preisergebnis }) {
  const h = ergebnis.preis?.herkunft
  const vereinbart = h?.quelle === 'Vereinbarung'
  return (
    <div className="tw-vk-herkunft">
      {h ? (
        <p>
          <StatusBadge tone={vereinbart || h.quelle.startsWith('Kunde') ? 'positive' : 'neutral'}>{vereinbart ? 'Vereinbarter Preis' : h.quelle.startsWith('Kunde') ? 'Kundenpreis' : 'Standardpreis'}</StatusBadge>{' '}
          <a className="tw-link" href={hrefFor(vereinbart ? { page: 'vereinbarung', nummer: h.liste } : { page: 'preisliste', nummer: h.liste, version: h.version, nurAnzeigen: true })}>{h.text}</a>
        </p>
      ) : null}
      {/* Die Rezyklatwarnung steht schon über dem Preis. */}
      {ergebnis.hinweise.filter((x) => x.art !== 'RezyklatVorgabe' && x.art !== 'AusgangsdickePruefen').map((x) => <MessageStrip key={`${x.art} ${x.text}`} tone={x.warnung ? 'warning' : 'information'} title={x.warnung ? 'Bitte beachten.' : 'Hinweis.'}>{x.text}</MessageStrip>)}
      {ergebnis.rechenweg.length > 0 ? (
        <details className="tw-calc-weg">
          <summary>Rechenweg</summary>
          <table className="tw-table">
            <thead><tr><th scope="col">Schritt</th><th scope="col">Rechnung</th><th scope="col" className="tw-end">Ergebnis</th></tr></thead>
            <tbody>{ergebnis.rechenweg.map((s) => <tr key={s.bezeichnung}><td>{s.bezeichnung}</td><td className="tw-cell-wrap">{s.rechnung}</td><td className="tw-end">{s.ergebnis}</td></tr>)}</tbody>
          </table>
        </details>
      ) : null}
    </div>
  )
}
