import { formatDate } from '../../lib/datum'
import { feldwert } from '../../lib/format'
import { PUNKTURTEIL, abweichungstext, messtext, nachkommastellen } from '../../lib/messprotokoll'
import { REGEL, mass, type Protokoll, type Vorgang, type Wert } from '../../lib/pruefmittel'
import { hrefFor } from '../../lib/router'
import { Card } from '../Card'
import { StatusBadge } from '../StatusBadge'

/** Messprotokoll als Nachweis (PM13): wogegen, unter welchen Bedingungen und mit welchem Ergebnis je Messpunkt gemessen worden ist. */
export function Protokollkarte({ v, protokoll: p }: { v: Vorgang; protokoll: Protokoll }) {
  const stellen = Math.max(...p.punkte.flatMap((x) => [x.soll, x.vorgefunden?.ist ?? 0, x.hinterlassen?.ist ?? 0]).map(nachkommastellen))
  const mitText = p.punkte.some((x) => x.text)
  const wert = (w: Wert | null) => (w ? (
    <>
      <td className="tw-end">{messtext(w.ist, stellen)}</td><td className="tw-end">{abweichungstext(w.abweichung, stellen)}</td><td className="tw-end tw-nowrap">{`${messtext(w.auslastung)}\u00A0%`}</td>
      <td><StatusBadge tone={PUNKTURTEIL[w.urteil].tone}>{PUNKTURTEIL[w.urteil].text}</StatusBadge></td>
    </>
  ) : <><td className="tw-end">–</td><td /><td /><td /></>)
  const kopf = (nachher: string) => <><th scope="col" className="tw-end">{`Gemessen${nachher}`}</th><th scope="col" className="tw-end">Abweichung</th><th scope="col" className="tw-end">Anteil der Grenze</th><th scope="col">Urteil</th></>
  const angaben: readonly (readonly [string, string | null])[] = [
    ['Temperatur', p.temperatur === null ? null : `${mass(p.temperatur, '°C')}${p.temperaturVon === null && p.temperaturBis === null ? '' : ` (Vorgabe ${[p.temperaturVon, p.temperaturBis].filter((t) => t !== null).map(feldwert).join(' bis ')} °C)`}`],
    ['Luftfeuchte', p.feuchte === null ? null : mass(p.feuchte, '%')], ['Messunsicherheit', p.messunsicherheit === null ? null : mass(p.messunsicherheit, v.einheit)], ['Regel', REGEL[p.regel]], ['Trotzdem bestanden, weil', p.entscheidungsgrund], ['Hinweise', p.hinweise.join(' ') || null],
  ]
  return (
    <Card title="Messprotokoll" id="card-kv-protokoll">
      <div className="tw-tabelle-region" tabIndex={0} role="region" aria-label="Messwerte">
        <table className="tw-table" aria-labelledby="card-kv-protokoll">
          <thead><tr>{mitText ? <th scope="col">Stück oder Stelle</th> : null}<th scope="col" className="tw-end">{`Soll in ${v.einheit ?? ''}`}</th><th scope="col" className="tw-end">Grenze ±</th>{kopf('')}{p.justiert ? kopf(' nach dem Justieren') : null}</tr></thead>
          <tbody>{p.punkte.map((x) => <tr key={x.nr}>{mitText ? <td className="tw-cell-wrap">{x.text}</td> : null}<td className="tw-end">{messtext(x.soll, stellen)}</td><td className="tw-end">{feldwert(x.grenze)}</td>{wert(x.vorgefunden)}{p.justiert ? wert(x.hinterlassen) : null}</tr>)}</tbody>
        </table>
      </div>
      <dl className="tw-va-angaben tw-card-section">
        {p.normale.map((n) => <div key={n.nummer}><dt className="tw-label">Normal</dt><dd data-tag><a className="tw-link tw-mono" href={hrefFor({ page: 'pruefmittel', nummer: n.nummer, nurAnzeigen: true })}>{n.nummer}</a>{` ${n.bezeichnung}, kalibriert am ${formatDate(n.kalibriertAm)}${n.zeugnisnummer ? `, Zeugnis ${n.zeugnisnummer}` : ''}${n.labor ? `, ${n.labor}` : ''} (`}<a className="tw-link" href={hrefFor({ page: 'kalibrierung', nummer: n.kalibrierung })}>{n.kalibrierung}</a>{`)${n.gueltigBis ? `, gültig bis ${formatDate(n.gueltigBis)}` : ''}`}</dd></div>)}
        {angaben.map(([label, text]) => (text ? <div key={label}><dt className="tw-label">{label}</dt><dd>{text}</dd></div> : null))}
      </dl>
    </Card>
  )
}
