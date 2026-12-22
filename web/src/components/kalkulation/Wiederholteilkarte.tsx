import { formatTag } from '../../lib/datum'
import { formatCurrency, formatNumber } from '../../lib/format'
import { alterText, VERSIONSSTATUS, type Wiederholteil } from '../../lib/kalkulationsteil'
import { hrefFor } from '../../lib/router'
import { Card } from '../Card'

/** Bekanntes Teil: letzte Kalkulation mit Alter, Preisen damals und heute und allem, was sich geändert hat; Übernahme mit einem Knopf. */
export function Wiederholteilkarte({ teil: w, onUebernehmen, onVerwerfen }: { teil: Wiederholteil; onUebernehmen: () => void; onVerwerfen: () => void }) {
  const je = w.preiseinheit === 1 ? 'Stk' : `${formatNumber(w.preiseinheit, 0)} Stk`
  return (
    <Card title="Dieses Teil ist schon kalkuliert" id="card-wiederholteil" className="tw-wiederholteil" actions={(
      <span className="tw-form-row">
        <button type="button" className="tw-btn tw-btn-emphasized" onClick={onUebernehmen}>Mit heutigen Werten übernehmen</button>
        <button type="button" className="tw-btn tw-btn-transparent" onClick={onVerwerfen}>Neu kalkulieren</button>
      </span>
    )}>
      <p>
        <a className="tw-link" href={hrefFor({ page: 'kalkulation-bearbeiten', nummer: w.nummer, version: w.versionsnummer })} target="_blank" rel="noreferrer">{`Kalkulation ${w.nummer}/${w.versionsnummer}`}</a>
        {`, ${VERSIONSSTATUS[w.status].toLowerCase()}, Index ${w.index ?? '–'}, Stand ${formatTag(w.stand)} (${alterText(w.alterTage)})${w.weitere > 0 ? `; ${w.weitere} weitere zu diesem Teil` : ''}.`}
      </p>
      <div className="tw-wiederholteil-raster">
        <table className="tw-table" aria-label="Preise damals und heute">
          <thead><tr><th scope="col" className="tw-end">Menge Stk</th><th scope="col" className="tw-end">{`Damals je ${je}`}</th><th scope="col" className="tw-end">{`Heute je ${je}`}</th></tr></thead>
          <tbody>
            {w.staffel.map((s) => (
              <tr key={s.losgroesse}>
                <td className="tw-end">{formatNumber(s.losgroesse, 0)}</td>
                <td className="tw-end">{formatCurrency(s.preisJePreiseinheit)}</td>
                <td className="tw-end">{s.preisHeute === null ? '–' : formatCurrency(s.preisHeute)}</td>
              </tr>
            ))}
          </tbody>
        </table>
        {w.abweichungen.length > 0
          ? <ul className="tw-caption" aria-label="Abweichungen seit damals">{w.abweichungen.map((a) => <li key={a}>{a}</li>)}</ul>
          : <p className="tw-caption">Sätze, Richtpreise und Schema sind unverändert.</p>}
      </div>
    </Card>
  )
}
