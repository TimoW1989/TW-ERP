import type { Versionsangaben, Versionszeile } from '../../lib/api'
import { formatTag } from '../../lib/datum'
import { formatCurrency, formatNumber } from '../../lib/format'
import { VERSIONSSTATUS, VERSIONSTON } from '../../lib/kalkulationsteil'
import { hrefFor } from '../../lib/router'
import { Card } from '../Card'
import { StatusBadge } from '../StatusBadge'

const jeStueck = (v: Versionszeile, menge: number) => { const s = v.staffel.find((x) => x.losgroesse === menge); return s ? s.preisJePreiseinheit / v.preiseinheit : null }

/** Versionen der Kalkulation und die Staffelpreise der gezeigten neben ihrer Vorgängerin (je Stück, damit verschiedene Preiseinheiten vergleichbar sind). */
export function Versionskarte({ nummer, fassung }: { nummer: number; fassung: Versionsangaben }) {
  const { versionen, versionsnummer } = fassung
  const gezeigt = versionen.find((v) => v.versionsnummer === versionsnummer)
  const davor = versionen.find((v) => v.versionsnummer < versionsnummer && v.status !== 'Verworfen')
  const mengen = gezeigt && davor ? [...new Set([...gezeigt.staffel, ...davor.staffel].map((s) => s.losgroesse))].sort((a, b) => a - b) : []
  return (
    <Card title="Versionen" id="card-versionen">
      <table className="tw-table" aria-labelledby="card-versionen">
        <thead><tr><th scope="col">Version</th><th scope="col">Status</th><th scope="col">Grund</th><th scope="col" className="tw-end">Stand</th></tr></thead>
        <tbody>
          {versionen.map((v) => {
            const hier = v.versionsnummer === versionsnummer
            return (
              <tr key={v.id} className={hier ? 'tw-row-selected' : undefined} aria-current={hier ? 'true' : undefined}>
                <td className="tw-mono">{hier ? `${nummer}/${v.versionsnummer}` : <a className="tw-link" href={hrefFor({ page: 'kalkulation-bearbeiten', nummer, version: v.versionsnummer })}>{`${nummer}/${v.versionsnummer}`}</a>}</td>
                <td><StatusBadge tone={VERSIONSTON[v.status]}>{VERSIONSSTATUS[v.status]}</StatusBadge></td>
                <td className="tw-cell-wrap">{[v.aenderungsgrund ?? 'Erste Version', v.verwerfungsgrund ? `verworfen: ${v.verwerfungsgrund}` : null].filter(Boolean).join('; ')}</td>
                <td className="tw-end">{v.freigegebenAm ? `${formatTag(v.freigegebenAm)}${v.freigegebenVon ? ` ${v.freigegebenVon}` : ''}` : formatTag(v.geaendertAm)}</td>
              </tr>
            )
          })}
        </tbody>
      </table>
      {gezeigt && davor ? (
        <table className="tw-table" aria-label="Staffelpreise im Vergleich">
          <thead><tr><th scope="col" className="tw-end">Menge Stk</th><th scope="col" className="tw-end">{`${nummer}/${davor.versionsnummer} je Stk`}</th><th scope="col" className="tw-end">{`${nummer}/${gezeigt.versionsnummer} je Stk`}</th><th scope="col" className="tw-end">Änderung</th></tr></thead>
          <tbody>
            {mengen.map((m) => {
              const [alt, neu] = [jeStueck(davor, m), jeStueck(gezeigt, m)]
              return (
                <tr key={m}>
                  <td className="tw-end">{formatNumber(m, 0)}</td>
                  <td className="tw-end">{alt === null ? '–' : formatCurrency(alt)}</td>
                  <td className="tw-end">{neu === null ? '–' : formatCurrency(neu)}</td>
                  <td className="tw-end">{alt === null || neu === null || alt === 0 ? '–' : `${neu >= alt ? '+' : '−'}${formatNumber(Math.abs((neu / alt - 1) * 100), 1)} %`}</td>
                </tr>
              )
            })}
          </tbody>
        </table>
      ) : null}
    </Card>
  )
}
