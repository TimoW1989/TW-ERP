import { ANGABEN, type Nachkalkulationsvergleich } from '../../lib/anfragen'
import { formatDate, formatTag } from '../../lib/datum'
import { formatCurrency, formatNumber } from '../../lib/format'
import { hrefFor } from '../../lib/router'
import { Card } from '../Card'

/**
 * Angefragt gegen kalkuliert nebeneinander, mit den Preisen je Menge (je Stück, damit verschiedene Preiseinheiten vergleichbar sind). Ändern sich nur Mengen und
 * ist nichts zu prüfen, ist „Übernehmen und freigeben“ der Hauptknopf.
 */
export function Nachkalkulationskarte({ vergleich: v, sperre, darfFreigeben, onUebernehmen }: {
  vergleich: Nachkalkulationsvergleich
  /** Warum gerade nicht übernommen werden kann; null = geht. */
  sperre: string | null
  darfFreigeben: boolean
  onUebernehmen: (v: Nachkalkulationsvergleich, freigeben: boolean) => void
}) {
  const g = v.grundlage
  const neueFassung = g.status === 'Freigegeben'
  const direkt = darfFreigeben && v.nurMengen && v.pruefen.length === 0
  const gesperrt = sperre !== null || v.hindernis !== null
  const jeStueck = (preis: number | null, preiseinheit: number) => (preis === null ? null : preis / preiseinheit)
  const angefragt = [v.von ? `Angefragt von ${v.von}${v.am ? ` am ${formatTag(v.am)}` : ''}` : 'Vom Vertrieb geändert, eine Nachkalkulation ist nicht angefragt', v.bis ? `Frist ${formatDate(v.bis)}` : null].filter(Boolean).join(', ')
  return (
    <Card title={v.offen ? 'Neue Angaben vom Vertrieb' : 'Nachkalkulation: bisher und neu'} id="card-nachkalkulation" className="tw-wiederholteil" actions={v.offen ? (
      <span className="tw-form-row">
        {direkt ? <button type="button" className="tw-btn tw-btn-emphasized" disabled={gesperrt} onClick={() => onUebernehmen(v, true)}>Übernehmen und freigeben …</button> : null}
        <button type="button" className={direkt ? 'tw-btn' : 'tw-btn tw-btn-emphasized'} disabled={gesperrt} onClick={() => onUebernehmen(v, false)}>{neueFassung ? 'Neue Fassung anlegen' : 'In die Kalkulation übernehmen'}</button>
      </span>
    ) : undefined}>
      <p>
        {`${angefragt}. `}
        {v.offen ? neueFassung ? `Version ${g.nummer}/${g.versionsnummer} bleibt gültig, bis die neue frei ist.` : `Version ${g.nummer}/${g.versionsnummer} ist in Arbeit und rechnet noch mit den alten Angaben.` : null}
        {!v.offen && v.altVersion !== g.versionsnummer ? <><a className="tw-link" href={hrefFor({ page: 'kalkulation-bearbeiten', nummer: g.nummer, version: v.altVersion })} target="_blank" rel="noreferrer">{`Version ${g.nummer}/${v.altVersion}`}</a>{' gilt, bis diese frei ist.'}</> : null}
      </p>
      {sperre && v.offen ? <p className="tw-caption">{sperre}</p> : null}
      {v.hindernis ? <p className="tw-an-warnung">{v.hindernis}</p> : null}
      <div className="tw-wiederholteil-raster">
        <table className="tw-table" aria-label="Preise bisher und neu">
          <thead><tr><th scope="col" className="tw-end">Menge Stk</th><th scope="col" className="tw-end">Bisher je Stk</th><th scope="col" className="tw-end">Neu je Stk</th></tr></thead>
          <tbody>
            {v.preise.map((p) => {
              const [alt, neu] = [jeStueck(p.alt, v.altPreiseinheit), jeStueck(p.neu, v.neuPreiseinheit)]
              return (
                <tr key={p.menge}>
                  <td className="tw-end">{formatNumber(p.menge, 0)}</td>
                  <td className="tw-end">{alt === null ? '–' : formatCurrency(alt)}</td>
                  <td className="tw-end">{neu === null ? '–' : formatCurrency(neu)}</td>
                </tr>
              )
            })}
          </tbody>
        </table>
        <div>
          <table className="tw-table" aria-label="Angaben bisher und neu">
            <thead><tr><th scope="col">Angabe</th><th scope="col">Bisher</th><th scope="col">Neu</th></tr></thead>
            <tbody>
              {v.aenderungen.map((a) => <tr key={a.was}><th scope="row">{ANGABEN[a.was]}</th><td className="tw-cell-wrap">{a.alt}</td><td className="tw-cell-wrap">{a.neu}</td></tr>)}
            </tbody>
          </table>
          {v.pruefen.length > 0
            ? <ul className="tw-nk-pruefen" aria-label="Zu prüfen">{v.pruefen.map((x) => <li key={x}>{x}</li>)}</ul>
            : v.nurMengen ? <p className="tw-caption">Nur Rüstkosten und Material verteilen sich anders; Arbeitsgänge, Zeiten und Sätze bleiben.</p> : null}
        </div>
      </div>
    </Card>
  )
}
